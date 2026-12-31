using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace PingwayTools.Windows;

/// <summary>The main window: link with a code, "is this you?", what is sent, test DM and Unlink.</summary>
public sealed class MainWindow : Window
{
    private static readonly Vector4 Red = new(1f, 0.45f, 0.45f, 1f);
    private static readonly Vector4 Green = new(0.45f, 0.9f, 0.55f, 1f);

    private readonly Plugin plugin;
    private string code = string.Empty;
    private bool unlinkAsked;
    private bool changed;

    public MainWindow(Plugin plugin)
        : base("Pingway Tools###pingway-tools", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse)
    {
        this.plugin = plugin;
    }

    public override void OnClose()
    {
        this.code = string.Empty;
        this.unlinkAsked = false;
    }

    public override void Draw()
    {
        var link = this.plugin.Link;
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + (400f * ImGuiHelpers.GlobalScale));
        if (!link.HasSecret)
            this.DrawCode();
        else if (!link.Linked)
            this.DrawConfirm();
        else
            this.DrawLinked();

        if (link.Busy)
            ImGui.TextDisabled(this.T("pt.working"));
        else if (link.Message.Length > 0)
            ImGui.TextColored(link.MessageIsError ? Red : Green, this.T(link.Message));

        ImGui.Separator();
        ImGui.TextDisabled(this.T("pt.privacy"));
        ImGui.PopTextWrapPos();
    }

    private string T(string key) => this.plugin.Loc.T(key);

    private bool Button(string key)
    {
        ImGui.BeginDisabled(this.plugin.Link.Busy);
        var pressed = ImGui.Button(this.T(key) + "##" + key);
        ImGui.EndDisabled();
        return pressed;
    }

    private void DrawCode()
    {
        ImGui.TextUnformatted(this.T("pt.intro"));
        ImGui.TextUnformatted(this.T("pt.howTo"));
        ImGui.SetNextItemWidth(200f * ImGuiHelpers.GlobalScale);
        ImGui.InputTextWithHint("##pt-code", this.T("pt.code"), ref this.code, 40);
        ImGui.SameLine();
        if (this.Button("pt.link") && this.code.Trim().Length > 0)
        {
            this.plugin.Link.Claim(this.code.Trim());
            this.code = string.Empty;
        }
    }

    private void DrawConfirm()
    {
        ImGui.TextUnformatted(this.plugin.Loc.T("pt.linkedTo", ("name", this.plugin.Configuration.DiscordName)));
        ImGui.TextUnformatted(this.T("pt.isThisYou"));
        if (this.Button("pt.yes"))
            this.plugin.Link.Confirm();
        ImGui.SameLine();
        if (this.Button("pt.no"))
            this.plugin.Link.Unlink();
    }

    // (2027-01-01) checkboxes under "Duty pop", the time for the same duty, and the pop-up on queue
    private void DrawDutySettings(Configuration config)
    {
        ImGui.Indent();
        config.DmDeepDungeons = this.Box("pt.box.deep", config.DmDeepDungeons);
        config.DmExtreme = this.Box("pt.box.extreme", config.DmExtreme);
        config.DmSavage = this.Box("pt.box.savage", config.DmSavage);
        config.DmUltimate = this.Box("pt.box.ultimate", config.DmUltimate);
        config.DutyRepeatSeconds = this.Seconds("pt.repeat", config.DutyRepeatSeconds, 0);
        ImGui.Unindent();
        config.ShowQueueWindow = this.Box("pt.q.show", config.ShowQueueWindow);
        ImGui.Indent();
        config.QueueWindowChime = this.Box("pt.q.chime", config.QueueWindowChime);
        this.DrawChime(config);
        config.QueueWindowSeconds = this.Seconds("pt.q.closeAfter", config.QueueWindowSeconds, 1);
        ImGui.Unindent();
        if (this.changed)
            config.Save();
        this.changed = false;
    }

    private void DrawChime(Configuration config)
    {
        ImGui.Indent();
        var volume = config.ChimeVolume;
        ImGui.SetNextItemWidth(150f * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderInt(this.T("pt.q.volume") + "##pt-q-volume", ref volume, 0, 100, "%d%%", ImGuiSliderFlags.AlwaysClamp))
            config.ChimeVolume = volume;
        this.changed |= ImGui.IsItemDeactivatedAfterEdit(); // saved when the slider is let go
        ImGui.SameLine();
        if (ImGui.Button(this.T("pt.q.testSound") + "##pt-q-test"))
            this.plugin.Chime.Play(config.ChimeVolume);
        ImGui.Unindent();
    }

    private bool Box(string key, bool value)
    {
        this.changed |= ImGui.Checkbox(this.T(key) + "##" + key, ref value);
        return value;
    }

    private int Seconds(string key, int value, int least)
    {
        ImGui.SetNextItemWidth(90f * ImGuiHelpers.GlobalScale);
        this.changed |= ImGui.InputInt(this.T(key) + "##" + key, ref value);
        return Math.Max(least, value);
    }

    private void DrawLinked()
    {
        var config = this.plugin.Configuration;
        var link = this.plugin.Link;
        ImGui.TextUnformatted(this.plugin.Loc.T("pt.linkedTo", ("name", config.DiscordName)));

        var duty = config.SendDutyPops;
        if (ImGui.Checkbox(this.T("pt.duty") + "##pt-duty", ref duty))
        {
            config.SendDutyPops = duty;
            config.Save();
        }

        this.DrawDutySettings(config);

        var tells = config.SendTells;
        if (ImGui.Checkbox(this.T("pt.tells") + "##pt-tells", ref tells))
        {
            config.SendTells = tells;
            config.Save();
            if (!tells)
                link.Outbox.ClearTells();
        }

        if (this.Button("pt.test"))
            link.Test();
        ImGui.SameLine();
        if (this.Button(this.unlinkAsked ? "pt.unlinkAgain" : "pt.unlink"))
        {
            if (this.unlinkAsked)
                link.Unlink();
            this.unlinkAsked = !this.unlinkAsked;
        }

        var outbox = link.Outbox;
        var waiting = outbox.Waiting.ToString(this.plugin.Loc.Culture);
        if (outbox.Paused)
            ImGui.TextColored(Red, this.plugin.Loc.T("pt.paused", ("n", waiting)));
        else if (outbox.Trouble)
            ImGui.TextColored(Red, this.plugin.Loc.T("pt.trouble", ("n", waiting)));
        if (outbox.Refused > 0)
            ImGui.TextColored(Red, this.plugin.Loc.T("pt.refused", ("n", outbox.Refused.ToString(this.plugin.Loc.Culture))));
    }
}
