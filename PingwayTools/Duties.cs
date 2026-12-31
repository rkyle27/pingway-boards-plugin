using System;
using System.Collections.Generic;
using Dalamud.Game;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;
using PingwayTools.Logic;
using ContentRoulette = Lumina.Excel.Sheets.ContentRoulette;

namespace PingwayTools;

/// <summary>One duty or roulette the person is in queue for.</summary>
public readonly record struct QueueItem(string Name, DutyKind Kind);

/// <summary>
/// (2027-01-01) Reads the game's queue: which duties are queued, what popped and how it was registered. It only reads and never presses or
/// changes anything in the game. Nothing here sends data: a pop that should become a DM goes to <see cref="Link"/>, like before.
/// </summary>
public sealed unsafe class Duties : IDisposable
{
    private const long CheckEveryMs = 250;

    // Trust and Duty Support use the same duties as the Duty Finder, so their windows are the sign (the names are the game's)
    private const string TrustWindow = "Dawn";
    private const string SupportWindow = "DawnStory";
    private const string SquadronWindow = "GcArmyCapture";

    private readonly Plugin plugin;
    private readonly QueueWatch watch = new();
    private readonly RepeatGuard repeats = new();
    private long nextCheck;

    public Duties(Plugin plugin)
    {
        this.plugin = plugin;
        Plugin.ClientState.CfPop += this.OnPop;
        Plugin.Framework.Update += this.OnUpdate;
    }

    /// <summary>Waiting in a queue right now.</summary>
    public bool Waiting => this.watch.Waiting;

    /// <summary>Yes was pressed for this queue.</summary>
    public bool Wanted => this.watch.Wanted;

    private static long Now => Environment.TickCount64;

    private static bool Alone => Plugin.Party.Length <= 1 && !Plugin.Condition[ConditionFlag.ParticipatingInCrossWorldPartyOrAlliance];

    public void Want() => this.watch.Want();

    public void Dispose()
    {
        Plugin.Framework.Update -= this.OnUpdate;
        Plugin.ClientState.CfPop -= this.OnPop;
    }

    /// <summary>What the person is in queue for. Empty when the game does not say it.</summary>
    public List<QueueItem> Items()
    {
        var items = new List<QueueItem>();
        var finder = ContentsFinder.Instance();
        if (finder == null)
            return items;
        ref var info = ref finder->QueueInfo;
        foreach (ref readonly var entry in info.QueuedEntries)
        {
            if (entry.Id == 0)
                continue;
            if (entry.ContentType == ContentsType.Roulette)
                AddRoulette(items, entry.Id);
            else if (entry.ContentType == ContentsType.Regular && Plugin.Data.GetExcelSheet<ContentFinderCondition>().GetRowOrDefault(entry.Id) is { } duty)
                items.Add(new QueueItem(GameText.DutyName(duty.Name.ExtractText()), KindOf(duty)));
        }

        if (items.Count == 0 && info.QueuedContentRouletteId != 0)
            AddRoulette(items, info.QueuedContentRouletteId);
        return items;
    }

    private static void AddRoulette(List<QueueItem> items, uint id)
    {
        if (Plugin.Data.GetExcelSheet<ContentRoulette>().GetRowOrDefault(id) is { } roulette)
            items.Add(new QueueItem(GameText.DutyName(roulette.Name.ExtractText()), DutyKind.Always));
    }

    // The names in English say what is Savage and what is high-end, whatever language the game runs in
    private static DutyKind KindOf(ContentFinderCondition duty)
    {
        var name = Plugin.Data.GetExcelSheet<ContentFinderCondition>(ClientLanguage.English).GetRowOrDefault(duty.RowId)?.Name.ExtractText();
        var category = Plugin.Data.GetExcelSheet<ContentUICategory>(ClientLanguage.English).GetRowOrDefault(duty.ContentUICategory.RowId)?.Name.ExtractText();
        return DutyRules.KindOf(duty.RowId, duty.ContentType.RowId, duty.ContentMemberType.RowId, duty.IsInDutyFinder, name, category);
    }

    private static bool IsOpen(string addon)
    {
        var window = Plugin.GameGui.GetAddonByName(addon);
        return !window.IsNull && window.IsVisible;
    }

    private void OnUpdate(IFramework framework)
    {
        var now = Now;
        if (now < this.nextCheck)
            return;
        this.nextCheck = now + CheckEveryMs;

        var finder = ContentsFinder.Instance();
        if (!Plugin.ClientState.IsLoggedIn || finder == null)
        {
            this.watch.End();
            return;
        }

        this.watch.Windows(IsOpen(TrustWindow) || IsOpen(SupportWindow), IsOpen(SquadronWindow), now);
        if (!this.watch.Update((QueueState)(byte)finder->QueueInfo.QueueState, now))
            return;
        if (!this.plugin.Link.Linked || !this.plugin.Configuration.ShowQueueWindow)
            return;
        var items = this.Items();
        // only content that never gets a DM: nothing to say about it
        if (items.Count > 0 && items.TrueForAll(i => i.Kind == DutyKind.Never))
            return;
        this.plugin.OpenQueueWindow();
    }

    // Dalamud calls this on another thread; everything here is read on the game thread
    private void OnPop(ContentFinderCondition duty) => _ = Plugin.Framework.RunOnFrameworkThread(() =>
    {
        try
        {
            this.Popped(duty);
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Pingway Tools: error on a duty pop, no DM sent");
        }
    });

    private void Popped(ContentFinderCondition duty)
    {
        this.plugin.CloseQueueWindow();
        if (!this.plugin.Link.Linked)
            return;

        var now = Now;
        var pop = new Pop { Id = duty.RowId, Kind = KindOf(duty), Alone = Alone };
        pop.Instant = this.watch.Instant(now);
        pop.NpcParty = pop.Id != 0 && this.watch.NpcParty(duty.ContentType.RowId == 2, now); // never a roulette
        var finder = ContentsFinder.Instance();
        if (finder != null)
        {
            pop.Explorer = finder->QueueInfo.PoppedContentIsExplorerMode;
            pop.Unrestricted = finder->QueueInfo.PoppedContentIsUnrestrictedParty;
        }

        var answer = DutyRules.Decide(pop, this.plugin.Configuration.Boxes, this.watch.Wanted);
        if (answer == DutyAnswer.Send && !this.repeats.Take(pop.Id, now, this.plugin.Configuration.DutyRepeatSeconds))
            answer = DutyAnswer.Repeat;
        Plugin.Log.Information(
            "Pingway Tools: duty {Id} ({Kind}) popped: {Answer} [seconds in queue {Seconds}, alone {Alone}, yes {Wanted}]",
            pop.Id, pop.Kind, answer, this.watch.SecondsInQueue(now), pop.Alone, this.watch.Wanted);

        // A roulette has no name here; the DM then says "Duty Roulette" (in the person's language)
        if (answer == DutyAnswer.Send)
            this.plugin.Link.DutyPop(GameText.DutyName(duty.Name.ExtractText()));
    }
}
