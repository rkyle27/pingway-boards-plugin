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

        /// <summary>A pop this soon after registering with NPCs belongs to it.</summary>
        public const long NpcMs = 15000;

        /// <summary>A queue that starts this soon after registering with NPCs is theirs, however long it takes.</summary>
        public const long NpcQueueMs = 5000;

        private long startedAt;
        private long goneAt = -1;
        private bool shown;
        private long npcAt = -1;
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
                this.npcQueue = Since(this.npcAt, now, NpcQueueMs);
                this.squadronQueue = Since(this.squadronSeenAt, now, NpcQueueMs);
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

        /// <summary>The person registered for Trust or Duty Support.</summary>
        public void RegisteredWithNpcs(long now) => this.npcAt = now;

        /// <summary>The window of the squadron's command missions is open or not (they can only be started there).</summary>
        public void SquadronWindow(bool open, long now)
        {
            if (open)
                this.squadronSeenAt = now;
        }

        /// <summary>What pops now is Trust, Duty Support or a squadron mission. A queue that was already running before is never one.</summary>
        /// <param name="dungeon">Squadron missions are always dungeons.</param>
        public bool NpcParty(bool dungeon, long now)
        {
            if (this.Active)
                return this.npcQueue || (dungeon && this.squadronQueue);
            return Since(this.npcAt, now, NpcMs) || (dungeon && Since(this.squadronSeenAt, now, NpcMs));
        }

        private static bool Since(long time, long now, long ms) => time >= 0 && now - time <= ms;
    }
}
