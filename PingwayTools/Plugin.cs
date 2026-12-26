using System.Linq;
using Dalamud.Game.Chat;
using Dalamud.Game.Command;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using PingwayTools.Logic;
using PingwayTools.Windows;

namespace PingwayTools;

/// <summary>
/// Pingway Tools: when a duty pops or a tell comes in, Pingway sends the person a Discord DM. The plugin only reads these two things
/// and sends them to pingway.app (see ToolsClient), after the person linked it with a code from the website. No game automation.
/// </summary>
public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/ptools";

    private readonly WindowSystem windowSystem = new("PingwayTools");
    private readonly MainWindow mainWindow;
    private readonly ToolsClient client;

    public Plugin()
    {
        this.Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        // the plugin texts follow the game client language (English, French, German, Japanese)
        this.Loc = new Loc(ClientState.ClientLanguage.ToString());
        this.client = new ToolsClient(typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "0.0.0.0", this.Loc.Code);
        this.Link = new Link(this.Configuration, this.client);

        this.mainWindow = new MainWindow(this);
        this.windowSystem.AddWindow(this.mainWindow);

        CommandManager.AddHandler(CommandName, new CommandInfo(this.OnCommand)
        {
            HelpMessage = this.Loc.T("pt.cmd.help"),
        });

        ClientState.CfPop += this.OnDutyPop;
        ChatGui.ChatMessage += this.OnChatMessage;
        PluginInterface.UiBuilder.Draw += this.windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += this.OpenWindow;
        PluginInterface.UiBuilder.OpenConfigUi += this.OpenWindow;
    }

    public Configuration Configuration { get; }

    public Loc Loc { get; }

    public Link Link { get; }

    public void Dispose()
    {
        ClientState.CfPop -= this.OnDutyPop;
        ChatGui.ChatMessage -= this.OnChatMessage;
        PluginInterface.UiBuilder.Draw -= this.windowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= this.OpenWindow;
        PluginInterface.UiBuilder.OpenConfigUi -= this.OpenWindow;
        CommandManager.RemoveHandler(CommandName);

        this.windowSystem.RemoveAllWindows();
        this.Link.Dispose();
        this.client.Dispose();
    }

    private void OnCommand(string command, string args) => this.OpenWindow();

    private void OpenWindow() => this.mainWindow.IsOpen = true;

    // A roulette has no name here; the DM then says "Duty Roulette" (in the person's language)
    private void OnDutyPop(ContentFinderCondition duty) => this.Link.DutyPop(GameText.DutyName(duty.Name.ExtractText()));

    // Only tells that come in; the message itself is not changed
    private void OnChatMessage(IHandleableChatMessage message)
    {
        if (message.LogKind != XivChatType.TellIncoming || !this.Link.Linked || !this.Configuration.SendTells)
            return;
        var player = message.Sender.Payloads.OfType<PlayerPayload>().FirstOrDefault();
        var name = GameText.Clean(player != null ? player.PlayerName : message.Sender.TextValue);
        var world = player?.World.ValueNullable?.Name.ExtractText() ?? string.Empty;
        this.Link.TellReceived(name, GameText.Clean(world), GameText.Clean(message.Message.TextValue));
    }
}
