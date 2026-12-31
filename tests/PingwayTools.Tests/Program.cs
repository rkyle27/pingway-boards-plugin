#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using PingwayTools.Logic;

// (12/27) Tests of PingwayTools/Logic without the game. Run: dotnet run --project tests/PingwayTools.Tests
public static class Program
{
    private static int passed, failed, nextId;

    private static Outbox New()
    {
        return new Outbox(() => "id" + (++nextId));
    }

    private static Answer A(AnswerKind kind, int sent = 0, int retry = 0)
    {
        return new Answer { Kind = kind, Sent = sent, RetryAfter = retry };
    }

    private static void Same(object want, object got, string what)
    {
        if (Equals(want, got))
        {
            passed++;
            return;
        }

        failed++;
        Console.WriteLine("FAILED " + what + ": want <" + want + ">, got <" + got + ">");
    }

    private static string Texts(Request r)
    {
        return r == null ? "-" : string.Join(",", r.Tells.Select(t => t.Text));
    }

    private static string Duty(Request r)
    {
        return r == null ? "-" : r.Duty;
    }

    public static int Main()
    {
        GameTexts();
        Collecting();
        Retrying();
        HalfSent();
        Closed();
        Unlinked();
        RefusedTells();
        DutyPops();
        LongTells();
        Random();
        DutyKinds();
        Decisions();
        Repeats();
        QueuePopUp();
        QueueYes();
        NpcParties();
        Volumes();
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }

    private static void GameTexts()
    {
        Same("Hi [Hello!] Potion HQ", GameText.Clean("Hi \uE040 Hello! \uE041 \uE0BBPotion \uE03C"), "auto-translate, item link, HQ");
        Same("AZ 09 031 123", GameText.Clean("\uE071\uE08A \uE060\uE069 \uE08F\uE0AE \uE0B1\uE0E2\uE0E3"), "letters and numbers");
        Same("a b\u25A1", GameText.Clean("a\nb\uE0FF"), "line break, unknown symbol");
        Same("\u3088\u308D\u3057\u304F \u2665 \U0001F600", GameText.Clean("\u3088\u308D\u3057\u304F \u2665 \U0001F600"), "other text stays");
        Same(string.Empty, GameText.Clean(null), "nothing");
        Same("The Praetorium", GameText.DutyName("the Praetorium"), "duty name");
        Same(string.Empty, GameText.DutyName(string.Empty), "roulette");
    }

    private static void Collecting()
    {
        var o = New();
        Same("-", Texts(o.NextTells(0)), "nothing to send");
        o.AddTell("A", "W", "1", 1000);
        o.AddTell("B", "", "2", 2500);
        Same("-", Texts(o.NextTells(2999)), "still collecting");
        var r = o.NextTells(3000);
        Same("1,2", Texts(r), "2 seconds in one request");
        o.AddTell("A", "W", "3", 3100);
        Same("-", Texts(o.NextTells(9000)), "one request at a time");
        o.Done(r, A(AnswerKind.Ok), 9000);
        Same(1, o.Waiting, "the new one waits");
        Same("-", Texts(o.NextTells(10999)), "collect again");
        Same("3", Texts(o.NextTells(11000)), "then the next");
        o = New();
        for (var i = 0; i < 45; i++)
            o.AddTell("A", "W", i.ToString(), 0);
        var sizes = new List<int>();
        long now = 2000;
        while (o.Waiting > 0 && now < 60000)
        {
            r = o.NextTells(now);
            if (r != null)
            {
                sizes.Add(r.Tells.Count);
                o.Done(r, A(AnswerKind.Ok), now);
            }

            now += 250;
        }

        Same("20,20,5", string.Join(",", sizes), "at most 20 per request");
    }

    private static void Retrying()
    {
        var o = New();
        o.AddTell("A", "W", "1", 0);
        long now = 2000;
        string id = null;
        var waits = new List<long>();
        for (var i = 0; i < 7; i++)
        {
            var r = o.NextTells(now);
            id = id ?? r.Id;
            Same(id, r.Id, "the same request again");
            o.AddTell("A", "W", "later", now);
            o.Done(r, A(AnswerKind.Network), now);
            Same(true, o.Trouble, "trouble is shown");
            var start = now;
            while (o.NextTells(now) == null)
                now += 1000;
            waits.Add((now - start) / 1000);
            // put it back as "no answer" at the same moment: only the wait was measured
            o.Done(r, A(AnswerKind.Busy, 0, 1), now);
            now += 1000;
        }

        Same("5,20,60,60,60,60,60", string.Join(",", waits), "waits get longer, at most a minute");
        var last = o.NextTells(now);
        Same("1", Texts(last), "never given up");
        o.Done(last, A(AnswerKind.Ok), now);
        Same(7, o.Waiting, "the others are still there");
        Same(false, o.Trouble, "no trouble any more");

        o = New();
        o.AddTell("A", "W", "1", 0);
        o.Done(o.NextTells(2000), A(AnswerKind.Busy, 0, 90), 2000);
        Same("-", Texts(o.NextTells(91999)), "waits as long as it is told");
        Same("1", Texts(o.NextTells(92000)), "then again");
    }

    private static void HalfSent()
    {
        var o = New();
        foreach (var t in new[] { "1", "2", "3" })
            o.AddTell("A", "W", t, 0);
        var r = o.NextTells(2000);
        o.Done(r, A(AnswerKind.Busy, 2, 4), 2000);
        var r2 = o.NextTells(6000);
        Same("3", Texts(r2), "only the rest is sent again");
        Same(false, r.Id == r2.Id, "as a new request");
        o.Done(r2, A(AnswerKind.Ok), 6000);
        Same(0, o.Waiting, "all done");
    }

    private static void Closed()
    {
        var o = New();
        o.AddTell("A", "W", "1", 0);
        o.Done(o.NextTells(2000), A(AnswerKind.DmClosed), 2000);
        Same(true, o.Paused, "paused");
        o.AddTell("A", "W", "2", 5000);
        o.AddDuty("X", 5000);
        Same("-", Texts(o.NextTells(999999)), "no tries while DMs are closed");
        Same("-", Duty(o.NextDuty(5000)), "no duty pop either");
        Same(2, o.Waiting, "tells are kept");
        o.Resume(1000000);
        Same("1", Texts(o.NextTells(1000000)), "after a test DM they go out");
        Same("-", Duty(o.NextDuty(1000000)), "the old duty pop does not");
    }

    private static void Unlinked()
    {
        var o = New();
        o.AddTell("A", "W", "1", 0);
        o.AddDuty("X", 0);
        var r = o.NextTells(2000);
        var d = o.NextDuty(2000);
        Same(true, o.Done(r, A(AnswerKind.NotLinked), 2000), "the link is gone");
        Same(0, o.Waiting, "nothing is kept");
        Same(false, o.Done(d, A(AnswerKind.DmClosed), 2000), "a late answer changes nothing");
        Same(false, o.Paused, "not paused");
        o.AddTell("A", "W", "1", 0);
        r = o.NextTells(2000);
        o.ClearTells();
        o.AddTell("A", "W", "2", 3000);
        o.Done(r, A(AnswerKind.Ok), 3000);
        Same(1, o.Waiting, "switched off and on: the late answer does not remove the new tell");
    }

    private static void RefusedTells()
    {
        var o = New();
        foreach (var t in new[] { "a", "bad", "c", "d" })
            o.AddTell("A", "W", t, 0);
        var sent = new List<string>();
        for (long now = 2000; o.Waiting > 0 && now < 60000; now += 250)
        {
            var r = o.NextTells(now);
            if (r == null)
                continue;
            var bad = r.Tells.Any(t => t.Text == "bad");
            if (!bad)
                sent.AddRange(r.Tells.Select(t => t.Text));
            o.Done(r, A(bad ? AnswerKind.Invalid : AnswerKind.Ok), now);
        }

        Same("a,c,d", string.Join(",", sent), "one refused tell does not hold back the others");
        Same(1, o.Refused, "and it is counted");
    }

    private static void DutyPops()
    {
        var o = New();
        o.AddTell("A", "W", "1", 0);
        o.AddDuty("X", 0);
        var tells = o.NextTells(2000);
        var d = o.NextDuty(2000);
        Same("X", Duty(d), "goes out while tells are on their way");
        Same("-", Duty(o.NextDuty(2000)), "once");
        o.Done(d, A(AnswerKind.Network), 3000);
        Same("-", Duty(o.NextDuty(5999)), "short wait");
        Same("X", Duty(o.NextDuty(6000)), "again");
        o.Done(d, A(AnswerKind.Busy, 0, 60), 7000);
        Same("-", Duty(o.NextDuty(67000)), "over after 45 seconds");
        o.AddDuty("Y", 70000);
        d = o.NextDuty(70000);
        o.AddDuty("Z", 71000);
        Same(false, o.Done(d, A(AnswerKind.Ok), 71500), "old answer");
        Same("Z", Duty(o.NextDuty(71500)), "a new pop is not lost");
        o.Done(tells, A(AnswerKind.Ok), 72000);
        Same(0, o.Waiting, "tells done");
        o.AddDuty(string.Empty, 80000);
        Same(string.Empty, Duty(o.NextDuty(80000)), "roulette without a name");
    }

    private static void LongTells()
    {
        var o = New();
        var text = string.Concat(Enumerable.Repeat("\U0001F600", 9000));
        o.AddTell(new string('n', 80), new string('w', 80), text, 0);
        o.AddTell(string.Empty, null, null, 0);
        var all = new List<Tell>();
        for (long now = 2000; o.Waiting > 0; now += 2000)
        {
            var r = o.NextTells(now);
            Same(true, r.Tells.Sum(t => t.Text.Length) <= Outbox.MaxChars, "request size");
            all.AddRange(r.Tells);
            o.Done(r, A(AnswerKind.Ok), now);
        }

        Same(text, string.Concat(all.Select(t => t.Text)), "nothing cut");
        Same(true, all.All(t => t.Text.Length <= Outbox.MaxText && t.Name.Length <= Outbox.MaxName && t.World.Length <= Outbox.MaxWorld), "within the limits");
        Same(false, all.Any(t => t.Text.Length > 0 && char.IsLowSurrogate(t.Text[0])), "characters stay whole");
        Same("?", all.Last().Name, "a name is always there");
    }

    // 300 random runs with every kind of trouble: every tell arrives, once, in order
    private static void Random()
    {
        for (var seed = 0; seed < 300; seed++)
        {
            var rnd = new System.Random(seed);
            var o = New();
            var discord = new List<string>();
            var added = 0;
            Request flying = null;
            long now = 0;
            while (now < 4000000 && (added < 60 || o.Waiting > 0))
            {
                now += 250;
                if (added < 60 && rnd.Next(4) == 0)
                    o.AddTell("A", "W", (added++).ToString(), now);
                if (o.Paused && rnd.Next(50) == 0)
                    o.Resume(now);
                flying = flying ?? o.NextTells(now);
                if (flying == null || rnd.Next(3) != 0)
                    continue;
                var kind = new[] { AnswerKind.Ok, AnswerKind.Ok, AnswerKind.Busy, AnswerKind.Network, AnswerKind.DmClosed }[rnd.Next(5)];
                var sent = kind == AnswerKind.Ok ? flying.Tells.Count : kind == AnswerKind.Network ? 0 : rnd.Next(flying.Tells.Count);
                discord.AddRange(flying.Tells.Take(sent).Select(t => t.Text));
                o.Done(flying, A(kind, sent, rnd.Next(10)), now);
                flying = null;
            }

            Same(string.Join(",", Enumerable.Range(0, 60)), string.Join(",", discord), "random run " + seed);
        }
    }

    // (2027-01-01) which duties get a DM; the rows are from the game's lists (id, ContentType, ContentMemberType, in the Duty Finder)
    private static void DutyKinds()
    {
        Kind(DutyKind.Always, 0, 0, 0, false, "", "", "roulette");
        Kind(DutyKind.Always, 1, 2, 2, true, "the Thousand Maws of Toto\u2013Rak", "", "dungeon");
        Kind(DutyKind.Always, 42, 3, 2, true, "Basic Training: Enemy Parties", "", "guildhest");
        Kind(DutyKind.Always, 1115, 4, 3, true, "the Unmaking", "Trials (Dawntrail)", "trial");
        Kind(DutyKind.Always, 59, 4, 3, true, "the Bowl of Embers (Hard)", "Trials (A Realm Reborn)", "hard trial");
        Kind(DutyKind.Extreme, 1116, 4, 3, true, "the Unmaking (Extreme)", "High-end Trials (Dawntrail)", "extreme");
        Kind(DutyKind.Extreme, 1062, 4, 3, true, "the Minstrel's Ballad: Necron's Embrace", "High-end Trials (Dawntrail)", "extreme without the word");
        Kind(DutyKind.Extreme, 1118, 4, 3, false, "Shinryu's Domain (Unreal)", "High-end Trials (Dawntrail)", "unreal");
        Kind(DutyKind.Always, 1074, 5, 3, true, "AAC Heavyweight M4", "Normal Raids (Dawntrail)", "raid");
        Kind(DutyKind.Always, 1117, 5, 4, true, "Windurst: The Third Walk", "Alliance Raids (Dawntrail)", "alliance raid");
        Kind(DutyKind.Savage, 1069, 5, 3, false, "AAC Heavyweight M1 (Savage)", "Savage Raids (Dawntrail)", "savage");
        Kind(DutyKind.Ultimate, 280, 28, 3, false, "the Unending Coil of Bahamut (Ultimate)", "", "ultimate");
        Kind(DutyKind.Always, 1010, 37, 33, false, "the Cloud of Darkness (Chaotic)", "", "chaotic");
        Kind(DutyKind.Always, 878, 30, 31, false, "Another Sil'dihn Subterrane", "", "criterion");
        Kind(DutyKind.Savage, 879, 30, 2, false, "Another Sil'dihn Subterrane (Savage)", "", "criterion savage");
        Kind(DutyKind.Never, 868, 30, 11, false, "the Sil'dihn Subterrane", "", "variant dungeon");
        Kind(DutyKind.Never, 1084, 30, 34, false, "The Merchant's Tale (Advanced)", "", "variant dungeon, advanced");
        Kind(DutyKind.DeepDungeon, 174, 21, 11, false, "the Palace of the Dead (Floors 1-10)", "", "deep dungeon");
        Kind(DutyKind.DeepDungeon, 1063, 39, 11, false, "the Final Verse (Quantum)", "", "the Final Verse");
        Kind(DutyKind.Always, 127, 6, 7, true, "the Borderland Ruins (Secure)", "", "PvP");
        Kind(DutyKind.Always, 643, 19, 11, true, "Novice Mahjong (Full Ranked Match)", "", "Mahjong");
        Kind(DutyKind.Always, 497, 19, 23, false, "Chocobo Race: Sagolii Road", "", "chocobo race");
        Kind(DutyKind.Always, 958, 19, 32, false, "Blunderville", "", "Blunderville");
        Kind(DutyKind.Never, 1095, 19, 11, false, "Keybound Brawler", "", "Gold Saucer, not in the Duty Finder");
        Kind(DutyKind.Never, 640, 19, 1, false, "Air Force One", "", "GATE");
        Kind(DutyKind.Never, 576, 19, 1, true, "LoVM: Master Battle", "", "Verminion alone");
        Kind(DutyKind.Never, 1018, 38, 35, false, "the Occult Crescent: South Horn", "", "Occult Crescent");
        Kind(DutyKind.Never, 1114, 38, 36, false, "the Occult Crescent: North Horn - The Forked Tower: Magic (Extreme)", "", "Forked Tower");
        Kind(DutyKind.Never, 283, 26, 19, false, "the Forbidden Land, Eureka Anemos", "", "Eureka");
        Kind(DutyKind.Never, 735, 29, 12, false, "the Bozjan Southern Front", "", "Bozja");
        Kind(DutyKind.Never, 761, 29, 28, false, "Delubrum Reginae (Savage)", "", "Delubrum Reginae");
        Kind(DutyKind.Never, 167, 7, 1, false, "a Spectacle for the Ages", "", "quest battle");
        Kind(DutyKind.Never, 610, 27, 1, false, "All's Well That Starts Well", "", "Masked Carnivale");
        Kind(DutyKind.Never, 721, 16, 25, false, "Ocean Fishing", "", "ocean fishing");
        Kind(DutyKind.Never, 9999, 99, 3, true, "something new", null, "new content");
    }

    private static void Kind(DutyKind want, uint id, uint type, uint members, bool finder, string name, string category, string what)
    {
        Same(want, DutyRules.KindOf(id, type, members, finder, name, category), what);
    }

    private static void Decisions()
    {
        var start = new DutyBoxes();
        Same(DutyAnswer.Send, DutyRules.Decide(new Pop { Kind = DutyKind.Always }, start, false), "a normal duty");
        Same(DutyAnswer.SwitchedOff, DutyRules.Decide(new Pop { Kind = DutyKind.DeepDungeon }, start, false), "deep dungeons are off at the start");
        foreach (var k in new[] { DutyKind.Extreme, DutyKind.Savage, DutyKind.Ultimate })
            Same(DutyAnswer.Send, DutyRules.Decide(new Pop { Kind = k }, start, false), k + " is on at the start");
        var off = new DutyBoxes { Savage = false };
        Same(DutyAnswer.SwitchedOff, DutyRules.Decide(new Pop { Kind = DutyKind.Savage }, off, false), "savage off");
        Same(DutyAnswer.Send, DutyRules.Decide(new Pop { Kind = DutyKind.Savage }, off, true), "savage off, but Yes");
        Same(DutyAnswer.Send, DutyRules.Decide(new Pop { Kind = DutyKind.Extreme }, off, false), "the others stay");
        var none = new DutyBoxes { DutyPops = false };
        Same(DutyAnswer.SwitchedOff, DutyRules.Decide(new Pop { Kind = DutyKind.Always }, none, false), "duty pop off");
        Same(DutyAnswer.SwitchedOff, DutyRules.Decide(new Pop { Kind = DutyKind.Ultimate }, none, false), "duty pop off counts for all");
        Same(DutyAnswer.Send, DutyRules.Decide(new Pop { Kind = DutyKind.Always }, none, true), "duty pop off, but Yes");
        Same(DutyAnswer.Solo, DutyRules.Decide(new Pop { Kind = DutyKind.Never }, start, false), "Occult Crescent");
        Same(DutyAnswer.NpcParty, DutyRules.Decide(new Pop { Kind = DutyKind.Always, NpcParty = true }, start, false), "Trust");
        Same(DutyAnswer.Explorer, DutyRules.Decide(new Pop { Kind = DutyKind.Always, Explorer = true }, start, false), "explorer mode");
        Same(DutyAnswer.AloneUnrestricted, DutyRules.Decide(new Pop { Kind = DutyKind.Extreme, Unrestricted = true, Alone = true }, start, false), "unrestricted alone");
        Same(DutyAnswer.Send, DutyRules.Decide(new Pop { Kind = DutyKind.Extreme, Unrestricted = true }, start, false), "unrestricted with friends");
        Same(DutyAnswer.Send, DutyRules.Decide(new Pop { Kind = DutyKind.Always, Alone = true }, start, false), "alone in the normal queue");
        Same(DutyAnswer.JustRegistered, DutyRules.Decide(new Pop { Kind = DutyKind.Always, Alone = true, Instant = true }, start, false), "alone and ready at once");
        Same(DutyAnswer.Send, DutyRules.Decide(new Pop { Kind = DutyKind.Always, Instant = true }, start, false), "ready at once in a party");
    }

    private static void Repeats()
    {
        var r = new RepeatGuard();
        Same(true, r.Take(5, 1000, 30), "first");
        Same(false, r.Take(5, 1100, 30), "at once again");
        Same(true, r.Take(6, 1200, 30), "another duty");
        Same(false, r.Take(5, 30999, 30), "just before 30 seconds");
        Same(true, r.Take(5, 31000, 30), "after 30 seconds since the last DM");
        Same(false, r.Take(5, 60999, 30), "counted from the new DM");
        Same(true, r.Take(5, 61000, 0), "0 = always");
        Same(true, r.Take(5, 61000, 0), "0 = always, again");
        Same(true, r.Take(0, 61000, 30), "roulette");
        Same(false, r.Take(0, 62000, 30), "roulette again");
    }

    private static int Run(QueueWatch w, QueueState state, long from, long to)
    {
        var opened = 0;
        for (var t = from; t < to; t += 250)
            opened += w.Update(state, t) ? 1 : 0;
        return opened;
    }

    private static void QueuePopUp()
    {
        var w = new QueueWatch();
        Same(0, Run(w, QueueState.None, 0, 5000), "no queue");
        Same(0, Run(w, QueueState.Pending, 5000, 5500), "registering");
        Same(1, Run(w, QueueState.Queued, 5500, 60000), "opens once");
        Same(true, w.Waiting, "may stay open");
        Same(0, Run(w, QueueState.Ready, 60000, 70000), "ready");
        Same(false, w.Waiting, "closes when the duty pops");
        Same(0, Run(w, QueueState.Queued, 70000, 90000), "someone declined: not again for the same queue");
        Same(0, Run(w, QueueState.None, 90000, 92000), "left");
        Same(false, w.Active, "over");
        Same(1, Run(w, QueueState.Queued, 92000, 95000), "a new queue");
        w = new QueueWatch();
        Same(0, Run(w, QueueState.Pending, 0, 500) + Run(w, QueueState.Queued, 500, 750) + Run(w, QueueState.Ready, 750, 9000), "ready at once: no pop-up");
    }

    private static void QueueYes()
    {
        var w = new QueueWatch();
        w.Want();
        Same(false, w.Wanted, "no queue, no Yes");
        Run(w, QueueState.Queued, 0, 5000);
        w.Want();
        Run(w, QueueState.Ready, 5000, 20000);
        Same(true, w.Wanted, "still there when it pops");
        w.Update(QueueState.None, 20000);
        Run(w, QueueState.Queued, 20250, 30000);
        Same(true, w.Wanted, "someone declined, the queue goes on");
        Run(w, QueueState.Accepted, 30000, 31000);
        Same(true, w.Wanted, "accepted, the others not yet");
        w.Update(QueueState.InContent, 31000);
        Same(false, w.Wanted, "forgotten in the duty");
        Run(w, QueueState.Queued, 40000, 42000);
        Same(false, w.Wanted, "not for the next queue");
        w.Want();
        Run(w, QueueState.None, 42000, 44000);
        Run(w, QueueState.Queued, 44000, 46000);
        Same(false, w.Wanted, "forgotten after leaving");
        w.Want();
        w.End();
        Same(false, w.Wanted, "logged out");
    }

    private static void NpcParties()
    {
        // (2027-01-01) Trust as in the log of the game: registered, ready 0.14 s later, alone
        var w = new QueueWatch();
        Same(true, w.Instant(100), "ready without a queue that was seen");
        w.Update(QueueState.Queued, 1000);
        Same(true, w.Instant(1140), "Trust");
        Same(false, w.NpcParty(true, 1140), "its window was not seen");
        Same(true, w.Instant(3999), "just before 3 seconds");
        Same(false, w.Instant(4000), "3 seconds");
        w.Update(QueueState.Ready, 60000);
        w.Update(QueueState.Queued, 70000);
        Same(false, w.Instant(70500), "someone declined: the queue is not a new one");

        w = new QueueWatch();
        w.Windows(true, false, 1000);
        Same(true, w.NpcParty(true, 2000), "Trust or Duty Support without a queue");
        Same(true, w.NpcParty(false, 2000), "also trials");
        Same(false, w.NpcParty(true, 6001), "window closed long before");
        Same(0, Run(w, QueueState.Queued, 2000, 10000), "slow server: no pop-up");
        Same(true, w.NpcParty(true, 10000), "slow server");
        Same(1, Run(w, QueueState.Queued, 10000, 30000), "a normal queue with the window open gets its pop-up");
        Same(false, w.NpcParty(true, 30000), "and its DM");

        w = new QueueWatch();
        Run(w, QueueState.Queued, 0, 60000);
        w.Windows(true, true, 60000);
        Same(false, w.NpcParty(true, 60500), "looked at the windows while in queue");

        w = new QueueWatch();
        w.Windows(false, true, 1000);
        w.Update(QueueState.Queued, 1500);
        Same(true, w.NpcParty(true, 2000), "squadron mission");
        Same(false, w.NpcParty(false, 2000), "squadron missions are dungeons");
    }

    private static void Volumes()
    {
        // "RIFF" + length + "WAVE", another part of odd length first, then the sound: 1000, -1000, 32767, -32768
        var head = new byte[] { 82, 73, 70, 70, 0, 0, 0, 0, 87, 65, 86, 69, 76, 73, 83, 84, 3, 0, 0, 0, 1, 2, 3, 0, 100, 97, 116, 97, 8, 0, 0, 0 };
        var file = head.Concat(new short[] { 1000, -1000, 32767, -32768 }.SelectMany(BitConverter.GetBytes)).ToArray();
        Func<float, string> at = v => string.Join(",", Enumerable.Range(0, 4).Select(i => BitConverter.ToInt16(Wav.AtVolume(file, v), head.Length + (i * 2))));
        Same("1000,-1000,32767,-32768", at(1f), "full volume");
        Same("500,-500,16383,-16384", at(.5f), "half");
        Same("0,0,0,0", at(0f), "silent");
        Same("1000,-1000,32767,-32768", at(5f), "never louder than the file");
        Same(true, Wav.AtVolume(file, .5f).Take(head.Length).SequenceEqual(head), "only the sound changes");
        Same(null, Wav.AtVolume(new byte[40], 1f), "not a sound");
        Same(null, Wav.AtVolume(null, 1f), "nothing");
    }
}
