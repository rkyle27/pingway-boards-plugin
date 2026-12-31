#nullable disable

namespace PingwayTools.Logic
{
    /// <summary>The game's queue states (the same numbers as the game).</summary>
    public enum QueueState
    {
        None = 0,
        Pending = 1,
        Queued = 2,
        Ready = 3,
        Accepted = 4,
        InContent = 5,
    }

    /// <summary>
    /// Follows one queue from the start until it is left or the duty is entered: when the pop-up opens, when it has to close, and whether
    /// the person pressed Yes (a DM for this queue only). Also tells a real queue from Trust, Duty Support and squadron missions.
    /// Called on the game thread. No Dalamud types (tested without the game).
    /// </summary>
    public sealed class QueueWatch
    {
        /// <summary>Content that is ready at once never shows the pop-up.</summary>
        public const long OpenAfterMs = 1000;

        /// <summary>When someone declines, the queue goes on; a gap this short does not end it.</summary>
        public const long GapMs = 1000;

        /// <summary>
        /// (2027-01-01) A pop this soon after registering means the person is still at the PC. Trust pops 0.14 s after it.
        /// </summary>
        public const long InstantMs = 3000;

        /// <summary>The Trust, Duty Support or squadron window was open this short before registering.</summary>
        public const long WindowMs = 5000;

        /// <summary>So long after registering a pop can still be Trust, Duty Support or a squadron mission.</summary>
        public const long NpcMs = 15000;

        private long startedAt;
        private long goneAt = -1;
        private bool shown;
        private long npcSeenAt = -1;
        private bool npcQueue;
        private bool squadronQueue;
        private long squadronSeenAt = -1;

        /// <summary>A queue is running (also while its duty is ready).</summary>
        public bool Active { get; private set; }

        /// <summary>Waiting for the duty: only then the pop-up may be there.</summary>
        public bool Waiting { get; private set; }

        /// <summary>Yes was pressed for this queue.</summary>
        public bool Wanted { get; private set; }

        public void Want()
        {
            if (this.Active)
                this.Wanted = true;
        }

        /// <summary>For the log.</summary>
        public long SecondsInQueue(long now) => this.Active ? (now - this.startedAt) / 1000 : -1;

        /// <returns>True once per queue: now is the time for the pop-up.</returns>
        public bool Update(QueueState state, long now)
        {
            this.Waiting = state == QueueState.Pending || state == QueueState.Queued;
            if (state == QueueState.InContent)
            {
                this.End();
                return false;
            }

            if (state == QueueState.None)
            {
                if (!this.Active)
                    return false;
                if (this.goneAt < 0)
                    this.goneAt = now;
                if (now - this.goneAt >= GapMs)
                    this.End();
                return false;
            }

            this.goneAt = -1;
            if (this.Waiting && !this.Active)
            {
                this.Active = true;
                this.startedAt = now;
                this.npcQueue = Since(this.npcSeenAt, now, WindowMs);
                this.squadronQueue = Since(this.squadronSeenAt, now, WindowMs);
            }

            if (this.shown || state != QueueState.Queued || now - this.startedAt < OpenAfterMs || this.NpcParty(true, now))
                return false;
            this.shown = true;
            return true;
        }

        /// <summary>Left the queue, entered the duty or logged out.</summary>
        public void End()
        {
            this.Active = false;
            this.Waiting = false;
            this.Wanted = false;
            this.shown = false;
            this.goneAt = -1;
        }

        /// <summary>Which windows are open: Trust or Duty Support, and the squadron's command missions. Call it before Update.</summary>
        public void Windows(bool npc, bool squadron, long now)
        {
            if (npc)
                this.npcSeenAt = now;
            if (squadron)
                this.squadronSeenAt = now;
        }

        /// <summary>What pops now was ready right after registering.</summary>
        public bool Instant(long now) => !this.Active || now - this.startedAt < InstantMs;

        /// <summary>What pops now is Trust, Duty Support or a squadron mission. Never true for a queue that has been running for a while.</summary>
        /// <param name="dungeon">Squadron missions are always dungeons.</param>
        public bool NpcParty(bool dungeon, long now)
        {
            if (this.Active)
                return now - this.startedAt <= NpcMs && (this.npcQueue || (dungeon && this.squadronQueue));
            return Since(this.npcSeenAt, now, WindowMs) || (dungeon && Since(this.squadronSeenAt, now, WindowMs));
        }

        private static bool Since(long time, long now, long ms) => time >= 0 && now - time <= ms;
    }
}
