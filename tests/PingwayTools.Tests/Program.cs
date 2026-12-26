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
}
