using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PingwayTools.Logic;

namespace PingwayTools;

/// <summary>
/// The only network code of the plugin: POST https://pingway.app/api/tools-plugin, nothing else. Always called off the game thread.
/// No cookies, no telemetry. Tells, the code and the key are never written to a log.
/// </summary>
public sealed class ToolsClient : IDisposable
{
    public const string Address = "https://pingway.app/api/tools-plugin";

    // Japanese and accents stay as they are (short requests); the website reads the body as JSON only
    private static readonly JsonSerializerOptions JsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly HttpClient http;
    private readonly string lang;

    /// <param name="version">The plugin version (sent as the program name of the request).</param>
    /// <param name="lang">The game client language (en, fr, de, ja): the DM uses it when no Pingway language is saved.</param>
    public ToolsClient(string version, string lang)
    {
        this.lang = lang;
        this.http = new HttpClient(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false })
        {
            // the website answers within 15 seconds; after 30 the connection is stuck and the request is tried again
            Timeout = TimeSpan.FromSeconds(30),
            MaxResponseContentBufferSize = 64 * 1024,
        };
        this.http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PingwayTools", version));
        this.http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public Task<Answer> ClaimAsync(string code, CancellationToken ct)
        => this.PostAsync(string.Empty, new Dictionary<string, object> { ["action"] = "claim", ["code"] = code }, ct);

    /// <param name="action">confirm or unlink.</param>
    public Task<Answer> SimpleAsync(string secret, string action, CancellationToken ct)
        => this.PostAsync(secret, new Dictionary<string, object> { ["action"] = action }, ct);

    public Task<Answer> TestAsync(string secret, string id, CancellationToken ct)
        => this.PostAsync(secret, new Dictionary<string, object> { ["action"] = "test", ["lang"] = this.lang, ["id"] = id }, ct);

    public Task<Answer> SendAsync(string secret, Request request, CancellationToken ct)
    {
        var body = new Dictionary<string, object> { ["action"] = "send", ["lang"] = this.lang, ["id"] = request.Id };
        if (request.Tells != null)
        {
            var list = new List<Dictionary<string, string>>();
            foreach (var t in request.Tells)
                list.Add(new Dictionary<string, string> { ["name"] = t.Name, ["world"] = t.World, ["text"] = t.Text });
            body["kind"] = "tell";
            body["tells"] = list;
        }
        else
        {
            body["kind"] = "duty";
            body["duty"] = request.Duty;
        }

        return this.PostAsync(secret, body, ct);
    }

    private async Task<Answer> PostAsync(string secret, Dictionary<string, object> body, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, Address);
            req.Content = new StringContent(JsonSerializer.Serialize(body, JsonOptions), Encoding.UTF8, "application/json");
            if (secret.Length > 0)
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
            using var resp = await this.http.SendAsync(req, ct).ConfigureAwait(false);
            var text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return Read(resp.StatusCode, text);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // the plugin is closing
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            Plugin.Log.Debug("Pingway Tools: no answer from pingway.app ({Type})", ex.GetType().Name);
            return new Answer { Kind = AnswerKind.Network };
        }
    }

    private static Answer Read(HttpStatusCode status, string text)
    {
        var answer = new Answer { Kind = AnswerKind.Network };
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return answer;
            answer.Secret = Text(root, "secret");
            answer.Name = Text(root, "name");
            answer.Username = Text(root, "username");
            answer.RetryAfter = Number(root, "retryAfter");
            answer.Sent = Number(root, "sent");
            answer.Kind = status == HttpStatusCode.OK ? AnswerKind.Ok : Text(root, "code") switch
            {
                "busy" => AnswerKind.Busy,
                "dm_closed" => AnswerKind.DmClosed,
                "not_linked" => AnswerKind.NotLinked,
                "not_confirmed" => AnswerKind.NotConfirmed,
                "bad_code" => AnswerKind.BadCode,
                "invalid" => AnswerKind.Invalid,
                _ => status is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge ? AnswerKind.Invalid : AnswerKind.Network,
            };
        }
        catch (JsonException)
        {
            // not an answer of the website (an error page on the way)
        }

        if (answer.Kind != AnswerKind.Ok)
            Plugin.Log.Debug("Pingway Tools: pingway.app answered {Status} ({Kind})", (int)status, answer.Kind.ToString());
        return answer;
    }

    private static string Text(JsonElement root, string name)
        => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;

    private static int Number(JsonElement root, string name)
        => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;

    public void Dispose() => this.http.Dispose();
}
