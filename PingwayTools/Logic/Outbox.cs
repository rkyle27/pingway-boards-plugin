#nullable disable
using System;
using System.Collections.Generic;

namespace PingwayTools.Logic
{
    /// <summary>One tell as it is sent. World is empty when the game did not say it.</summary>
    public sealed class Tell
    {
        public Tell(string name, string world, string text)
        {
            this.Name = name;
            this.World = world;
            this.Text = text;
        }

        public string Name { get; private set; }

        public string World { get; private set; }

        public string Text { get; private set; }
    }

    /// <summary>One request to the website: a duty pop (Duty) or tells (Tells).</summary>
    public sealed class Request
    {
        /// <summary>The same for every repeat of this request, so nothing is posted twice.</summary>
        public string Id;
        public string Duty;
        public List<Tell> Tells;
    }

    public enum AnswerKind
    {
        Ok,
        Busy,        // the website or Discord is busy: again after RetryAfter seconds
        Network,     // no connection or a broken answer: again a little later
        DmClosed,    // Discord refuses DMs to this person
        NotLinked,   // the link does not exist any more
        NotConfirmed,
        BadCode,
        Invalid,     // the website does not take this request, trying again would not help
    }

    /// <summary>What the website answered.</summary>
    public sealed class Answer
    {
        public AnswerKind Kind;
        public int RetryAfter;
        public int Sent; // tells that are already in Discord
        public string Secret = string.Empty;
        public string Name = string.Empty;
        public string Username = string.Empty;
    }

    /// <summary>
    /// What still has to be sent, and when. Tells wait here until they are in Discord: they are collected for about 2 seconds, sent in
    /// order, and tried again until it works. A duty pop goes out at once and is dropped after 45 seconds, because it is over then.
    /// Only decides, never sends (Sender does that). Safe to use from every thread. No Dalamud types (tested without the game).
    /// </summary>
    public sealed class Outbox
    {
        public const long CollectMs = 2000;
        public const long DutyMs = 45000;
        public const int MaxTells = 20;     // per request, like the website's limits
        public const int MaxChars = 20000;
        public const int MaxText = 8000;
        public const int MaxName = 64;
        public const int MaxWorld = 40;
        public const int MaxDuty = 200;

        private readonly object gate = new object();
        private readonly Func<string> newId;
        private readonly List<Tell> tells = new List<Tell>();
        private long tellsAt;       // when the next tells may be sent
        private int tellFails;      // failed tries in a row
        private Request tellRequest; // made and not finished (also while it waits for the next try)
        private bool tellBusy;      // on its way right now
        private bool single;        // the last request was refused: one tell at a time, to find the one that is the problem

        private Request duty;
        private bool dutyBusy;
        private long dutyUntil;
        private long dutyAt;

        public Outbox(Func<string> newId)
        {
            this.newId = newId;
        }

        /// <summary>Discord refuses DMs: everything waits until a test DM worked (<see cref="Resume"/>).</summary>
        public bool Paused { get; private set; }

        /// <summary>The website can't be reached or is busy, and tells are waiting.</summary>
        public bool Trouble
        {
            get
            {
                lock (this.gate)
                    return this.tellFails > 0 && this.tells.Count > 0;
            }
        }

        /// <summary>Tells the website refused, so they could not be sent.</summary>
        public int Refused { get; private set; }

        public int Waiting
        {
            get
            {
                lock (this.gate)
                    return this.tells.Count;
            }
        }

        public void AddTell(string name, string world, string text, long now)
        {
            name = Cut(name, MaxName);
            world = Cut(world, MaxWorld);
            text = text ?? string.Empty;
            lock (this.gate)
            {
                if (this.tells.Count == 0)
                    this.tellsAt = now + CollectMs;
                do
                {
                    // far longer than the game allows, but nothing is ever cut
                    var part = Cut(text, MaxText);
                    text = text.Substring(part.Length);
                    this.tells.Add(new Tell(name.Length == 0 ? "?" : name, world, part));
                }
                while (text.Length > 0);
            }
        }

        public void AddDuty(string name, long now)
        {
            lock (this.gate)
            {
                this.duty = new Request { Id = this.newId(), Duty = Cut(name, MaxDuty) };
                this.dutyBusy = false;
                this.dutyAt = now;
                this.dutyUntil = now + DutyMs;
            }
        }

        /// <summary>The duty pop to send now, or null.</summary>
        public Request NextDuty(long now)
        {
            lock (this.gate)
            {
                if (this.duty == null || this.dutyBusy)
                    return null;
                if (this.Paused || now >= this.dutyUntil)
                {
                    this.duty = null;
                    return null;
                }

                if (now < this.dutyAt)
                    return null;
                this.dutyBusy = true;
                return this.duty;
            }
        }

        /// <summary>The tells to send now, or null.</summary>
        public Request NextTells(long now)
        {
            lock (this.gate)
            {
                if (this.Paused || this.tellBusy || this.tells.Count == 0 || now < this.tellsAt)
                    return null;
                if (this.tellRequest == null)
                {
                    var list = new List<Tell>();
                    var chars = 0;
                    foreach (var t in this.tells)
                    {
                        if (list.Count > 0 && (this.single || list.Count == MaxTells || chars + t.Text.Length > MaxChars))
                            break;
                        list.Add(t);
                        chars += t.Text.Length;
                    }

                    this.tellRequest = new Request { Id = this.newId(), Tells = list };
                }

                this.tellBusy = true;
                return this.tellRequest;
            }
        }

        /// <summary>The answer to a request from NextDuty / NextTells. True: the link is gone.</summary>
        public bool Done(Request request, Answer answer, long now)
        {
            lock (this.gate)
            {
                // an answer for something that was cleared or replaced meanwhile
                if (request != this.duty && request != this.tellRequest)
                    return false;
                if (answer.Kind == AnswerKind.NotLinked || answer.Kind == AnswerKind.NotConfirmed)
                {
                    this.ClearAll();
                    return true;
                }

                if (answer.Kind == AnswerKind.DmClosed)
                    this.Paused = true;
                if (request == this.duty)
                    this.DutyDone(answer, now);
                else
                    this.TellsDone(answer, now);
                return false;
            }
        }

        /// <summary>A test DM worked: send what waited.</summary>
        public void Resume(long now)
        {
            lock (this.gate)
            {
                this.Paused = false;
                this.tellFails = 0;
                this.tellsAt = now;
            }
        }

        /// <summary>Unlinked: nothing of this may be sent any more.</summary>
        public void Clear()
        {
            lock (this.gate)
                this.ClearAll();
        }

        /// <summary>"Tells" was switched off.</summary>
        public void ClearTells()
        {
            lock (this.gate)
            {
                this.tells.Clear();
                this.tellRequest = null;
                this.tellBusy = false;
                this.tellFails = 0;
                this.single = false;
                this.Refused = 0;
            }
        }

        private void ClearAll()
        {
            this.ClearTells();
            this.duty = null;
            this.dutyBusy = false;
            this.Paused = false;
        }

        private void DutyDone(Answer answer, long now)
        {
            if (answer.Kind == AnswerKind.Busy || answer.Kind == AnswerKind.Network)
            {
                this.dutyBusy = false;
                this.dutyAt = now + (Math.Max(answer.Kind == AnswerKind.Busy ? answer.RetryAfter : 0, 3) * 1000L);
                return;
            }

            this.duty = null;
            this.dutyBusy = false;
        }

        private void TellsDone(Answer answer, long now)
        {
            this.tellBusy = false;
            var count = this.tellRequest.Tells.Count;
            var sent = answer.Kind == AnswerKind.Ok ? count : Math.Max(0, Math.Min(answer.Sent, count));
            if (sent > 0)
            {
                // these are in Discord; the others become a new request
                this.tells.RemoveRange(0, sent);
                this.tellRequest = null;
            }

            switch (answer.Kind)
            {
                case AnswerKind.Ok:
                    this.tellFails = 0;
                    this.single = false;
                    // the next ones: collect again for a moment
                    this.tellsAt = now + (this.tells.Count >= MaxTells ? 0 : CollectMs);
                    break;
                case AnswerKind.Busy:
                case AnswerKind.Network:
                    this.tellFails++;
                    var wait = Math.Min(60, 5 << Math.Min(this.tellFails - 1, 4));
                    this.tellsAt = now + ((answer.Kind == AnswerKind.Busy ? Math.Max(answer.RetryAfter, 1) : wait) * 1000L);
                    break;
                case AnswerKind.DmClosed:
                    break;
                default:
                    // refused: send them one by one; the one that is refused alone can't be sent
                    if (sent == 0 && count == 1)
                    {
                        this.tells.RemoveAt(0);
                        this.Refused++;
                    }

                    this.single = true;
                    this.tellRequest = null;
                    this.tellsAt = now;
                    break;
            }
        }

        // never cuts one character (two halves) in the middle
        private static string Cut(string s, int max)
        {
            if (s == null)
                return string.Empty;
            if (s.Length <= max)
                return s;
            return s.Substring(0, char.IsHighSurrogate(s[max - 1]) ? max - 1 : max);
        }
    }
}
