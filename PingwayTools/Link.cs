using System;
using System.Threading;
using System.Threading.Tasks;
using PingwayTools.Logic;

namespace PingwayTools;

/// <summary>
/// The link to the Pingway account and everything that is sent through it. The window calls the methods here on the game thread;
/// every request runs on another thread, and its result comes back to the game thread before anything is changed or saved.
/// </summary>
public sealed class Link : IDisposable
{
    private readonly Configuration config;
    private readonly ToolsClient client;
    private readonly CancellationTokenSource cts = new();

    public Link(Configuration config, ToolsClient client)
    {
        this.config = config;
        this.client = client;
        _ = Task.Run(this.SendLoopAsync);
    }

    public Outbox Outbox { get; } = new(NewId);

    /// <summary>A button was pressed and its answer is not there yet.</summary>
    public bool Busy { get; private set; }

    /// <summary>The text key of the last result to show, or empty.</summary>
    public string Message { get; private set; } = string.Empty;

    public bool MessageIsError { get; private set; }

    public bool HasSecret => this.config.Secret.Length > 0;

    public bool Linked => this.HasSecret && this.config.Confirmed;

    private static long Now => Environment.TickCount64;

    private static string NewId() => Guid.NewGuid().ToString("N");

    // ---------- the game says something happened ----------
    // (2027-01-01) which pops become a DM is decided in Duties
    public void DutyPop(string duty)
    {
        if (this.Linked)
            this.Outbox.AddDuty(duty, Now);
    }

    public void TellReceived(string name, string world, string text)
    {
        if (this.Linked && this.config.SendTells)
            this.Outbox.AddTell(name, world, text, Now);
    }

    // ---------- buttons ----------
    public void Claim(string code) => this.Run(ct => this.client.ClaimAsync(code, ct), answer =>
    {
        if (answer.Kind != AnswerKind.Ok || answer.Secret.Length == 0)
        {
            this.Show(answer.Kind is AnswerKind.BadCode or AnswerKind.Invalid ? "pt.err.badCode" : "pt.err.network", true);
            return;
        }

        this.config.Secret = answer.Secret;
        this.config.Confirmed = false;
        this.config.DiscordName = answer.Name == answer.Username ? answer.Name : answer.Name + " (" + answer.Username + ")";
        this.config.Save();
    });

    public void Confirm()
    {
        var secret = this.config.Secret;
        this.Run(ct => this.client.SimpleAsync(secret, "confirm", ct), answer =>
        {
            if (answer.Kind == AnswerKind.Ok)
            {
                this.config.Confirmed = true;
                this.config.Save();
            }
            else if (answer.Kind == AnswerKind.NotLinked)
            {
                this.Forget("pt.err.gone", true);
            }
            else
            {
                this.Show("pt.err.network", true);
            }
        });
    }

    /// <summary>"No, that's not me" and "Unlink": this PC forgets the link at once, then the website is told.</summary>
    public void Unlink()
    {
        var secret = this.config.Secret;
        this.Forget(string.Empty, false);
        this.Run(ct => this.client.SimpleAsync(secret, "unlink", ct), answer =>
        {
            if (answer.Kind is AnswerKind.Ok or AnswerKind.NotLinked)
                this.Show("pt.unlinked", false);
            else
                this.Show("pt.unlinkedHere", true);
        });
    }

    public void Test()
    {
        var secret = this.config.Secret;
        this.Run(ct => this.client.TestAsync(secret, NewId(), ct), answer =>
        {
            switch (answer.Kind)
            {
                case AnswerKind.Ok:
                    this.Outbox.Resume(Now);
                    this.Show("pt.testSent", false);
                    break;
                case AnswerKind.DmClosed:
                    this.Show("pt.err.closed", true);
                    break;
                case AnswerKind.NotLinked:
                case AnswerKind.NotConfirmed:
                    this.Forget("pt.err.gone", true);
                    break;
                default:
                    this.Show("pt.err.network", true);
                    break;
            }
        });
    }

    private void Show(string key, bool error)
    {
        this.Message = key;
        this.MessageIsError = error;
    }

    private void Forget(string key, bool error)
    {
        this.Outbox.Clear();
        this.config.Secret = string.Empty;
        this.config.Confirmed = false;
        this.config.DiscordName = string.Empty;
        this.config.Save();
        this.Show(key, error);
    }

    // One button at a time: the request on another thread, its result on the game thread
    private void Run(Func<CancellationToken, Task<Answer>> request, Action<Answer> result)
    {
        if (this.Busy)
            return;
        this.Busy = true;
        this.Show(string.Empty, false);
        var ct = this.cts.Token;
        _ = Task.Run(async () =>
        {
            var answer = new Answer { Kind = AnswerKind.Network };
            try
            {
                answer = await request(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return; // the plugin is closing
            }
            catch (Exception ex)
            {
                Plugin.Log.Error("Pingway Tools: request error ({Type})", ex.GetType().Name);
            }

            this.OnGameThread(() =>
            {
                this.Busy = false;
                result(answer);
            });
        });
    }

    private void OnGameThread(Action action)
    {
        if (!this.cts.IsCancellationRequested)
            _ = Plugin.Framework.RunOnFrameworkThread(action);
    }

    // ---------- sending ----------
    private async Task SendLoopAsync()
    {
        var ct = this.cts.Token;
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                var secret = this.config.Secret;
                if (secret.Length == 0)
                    continue;
                // a duty pop never waits for tells that are on their way
                if (this.Outbox.NextDuty(Now) is { } duty)
                    _ = this.SendAsync(secret, duty, ct);
                if (this.Outbox.NextTells(Now) is { } tells)
                    _ = this.SendAsync(secret, tells, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // the plugin is closing
        }
    }

    private async Task SendAsync(string secret, Request request, CancellationToken ct)
    {
        var answer = new Answer { Kind = AnswerKind.Network };
        try
        {
            answer = await this.client.SendAsync(secret, request, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return; // the plugin is closing
        }
        catch (Exception ex)
        {
            Plugin.Log.Error("Pingway Tools: sending error ({Type})", ex.GetType().Name);
        }

        if (this.Outbox.Done(request, answer, Now))
        {
            // unlinked on the website
            this.OnGameThread(() =>
            {
                if (this.config.Secret == secret)
                    this.Forget("pt.err.gone", true);
            });
        }
    }

    public void Dispose()
    {
        this.cts.Cancel();
        this.cts.Dispose();
    }
}
