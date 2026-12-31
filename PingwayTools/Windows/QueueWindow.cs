using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using PingwayTools.Logic;

namespace PingwayTools.Windows;

/// <summary>
/// (2027-01-01) A pop-up on queue that says what the queue is for and whether a DM will come, asks "Want a DM for this?" when it
/// would not, and goes away after a set time or when the duty pops.
/// </summary>
public sealed class QueueWindow : Window
{
    private static readonly Vector4 Red = new(1f, 0.45f, 0.45f, 1f);
    private static readonly Vector4 Green = new(0.45f, 0.9f, 0.55f, 1f);

    private readonly Plugin plugin;
    private long closeAt;

    public QueueWindow(Plugin plugin)
        : base("Pingway Tools###pingway-tools-queue", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoFocusOnAppearing)
    {
        this.plugin = plugin;
        this.RespectCloseHotkey = false; // Esc belongs to the game
        this.PositionCondition = ImGuiCond.FirstUseEver; // then where the person moved it
        this.TitleBarButtons.Add(new TitleBarButton
        {
            Icon = FontAwesomeIcon.Cog,
            IconOffset = new Vector2(1.5f, 1f),
            Click = _ => this.plugin.OpenWindow(),
            ShowTooltip = () => ImGui.SetTooltip(this.plugin.Loc.T("pt.q.settings")),
        });
    }

    public void Open()
    {
        var screen = ImGuiHelpers.MainViewport;
        this.Position = screen.Pos + new Vector2((screen.Size.X / 2f) - (160f * ImGuiHelpers.GlobalScale), screen.Size.Y * 0.2f);
        this.closeAt = Environment.TickCount64 + (Math.Max(1, this.plugin.Configuration.QueueWindowSeconds) * 1000L);
        var chime = this.plugin.Configuration.QueueWindowChime;
        this.DisableWindowSounds = chime; // not two sounds at once
        this.IsOpen = true;
        if (chime)
            this.plugin.Chime.Play(this.plugin.Configuration.ChimeVolume);
    }

    // Also runs while the window is closed
    public override void PreOpenCheck()
    {
        if (this.IsOpen && (Environment.TickCount64 >= this.closeAt || !this.plugin.Duties.Waiting || !this.plugin.Link.Linked))
            this.IsOpen = false;
    }

    public override void Draw()
    {
        var loc = this.plugin.Loc;
        var boxes = this.plugin.Configuration.Boxes;
        var items = this.plugin.Duties.Items();
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + (340f * ImGuiHelpers.GlobalScale));

        if (items.Count == 0)
            ImGui.TextUnformatted(loc.T("pt.q.unknown"));
        else if (items.Count == 1)
            ImGui.TextUnformatted(loc.T("pt.q.one", ("duty", items[0].Name)));
        else
            this.DrawList(items);

        var without = items.Where(i => !boxes.Has(i.Kind)).ToList();
        if (this.plugin.Link.Outbox.Paused)
        {
            ImGui.TextColored(Red, loc.T("pt.err.closed")); // Discord refuses DMs, so none would come
        }
        else if (this.plugin.Duties.Wanted || (items.Count > 0 && without.Count == 0))
        {
            ImGui.TextColored(Green, loc.T("pt.q.dm"));
        }
        else
        {
            if (items.Count == 0)
                ImGui.TextUnformatted(loc.T("pt.q.maybe"));
            else if (!boxes.DutyPops)
                ImGui.TextUnformatted(loc.T("pt.q.off", ("box", loc.T("pt.duty"))));
            else if (without.Count < items.Count)
                ImGui.TextUnformatted(loc.T("pt.q.noneFor", ("duties", string.Join(", ", without.Select(i => i.Name)))));
            else
                ImGui.TextUnformatted(loc.T("pt.q.off", ("box", string.Join(", ", without.Select(i => loc.T(BoxKey(i.Kind))).Distinct()))));

            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(loc.T("pt.q.want"));
            ImGui.SameLine();
            if (ImGui.Button(loc.T("pt.q.yes") + "##pt-q-yes"))
                this.plugin.Duties.Want();
        }

        ImGui.PopTextWrapPos();
    }

    private void DrawList(List<QueueItem> items)
    {
        ImGui.TextUnformatted(this.plugin.Loc.T("pt.q.many"));
        foreach (var item in items)
            ImGui.TextUnformatted("- " + item.Name);
    }

    private static string BoxKey(DutyKind kind) => kind switch
    {
        DutyKind.DeepDungeon => "pt.box.deep",
        DutyKind.Extreme => "pt.box.extreme",
        DutyKind.Savage => "pt.box.savage",
        DutyKind.Ultimate => "pt.box.ultimate",
        _ => "pt.duty",
    };
}
