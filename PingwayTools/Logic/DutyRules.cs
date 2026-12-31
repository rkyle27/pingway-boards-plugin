#nullable disable
using System;
using System.Collections.Generic;

namespace PingwayTools.Logic
{
    /// <summary>What a duty is for the DM: never one, always one, or the checkbox that decides.</summary>
    public enum DutyKind
    {
        Never,
        Always,
        DeepDungeon,
        Extreme,
        Savage,
        Ultimate,
    }

    /// <summary>Why a pop is sent or not (also for the log).</summary>
    public enum DutyAnswer
    {
        Send,
        SwitchedOff,    // its checkbox (or "Duty pop") is off and nobody pressed Yes
        Solo,           // content that never gets a DM
        NpcParty,       // Trust, Duty Support or a squadron mission
        Explorer,
        AloneUnrestricted,
        JustRegistered, // alone and ready at once: the person has just clicked and is at the PC
        Repeat,         // the same duty again within the set time
    }

    /// <summary>The checkboxes that decide about duty pops.</summary>
    public sealed class DutyBoxes
    {
        public bool DutyPops = true;
        public bool DeepDungeons;
        public bool Extreme = true;
        public bool Savage = true;
        public bool Ultimate = true;

        public bool Has(DutyKind kind)
        {
            switch (kind)
            {
                case DutyKind.Always: return this.DutyPops;
                case DutyKind.DeepDungeon: return this.DutyPops && this.DeepDungeons;
                case DutyKind.Extreme: return this.DutyPops && this.Extreme;
                case DutyKind.Savage: return this.DutyPops && this.Savage;
                case DutyKind.Ultimate: return this.DutyPops && this.Ultimate;
                default: return false;
            }
        }
    }

    /// <summary>What the game says about a duty that popped.</summary>
    public sealed class Pop
    {
        public uint Id; // ContentFinderCondition, 0 = a roulette
        public DutyKind Kind;
        public bool NpcParty;
        public bool Explorer;
        public bool Unrestricted;
        public bool Alone;
        public bool Instant; // ready right after registering
    }

    /// <summary>
    /// (2027-01-01) Which duties get a DM: solo content never, Deep Dungeons, Extreme, Savage and Ultimate by their checkbox. No Dalamud types here (tested without the game).
    /// </summary>
    public static class DutyRules
    {
        /// <param name="id">Row in the game's ContentFinderCondition list, 0 = a roulette.</param>
        /// <param name="contentType">Its ContentType.</param>
        /// <param name="memberType">Its ContentMemberType (how many people of which kind).</param>
        /// <param name="inDutyFinder">Listed in the Duty Finder.</param>
        /// <param name="englishName">Its name in English, whatever the game's language is.</param>
        /// <param name="englishCategory">Its category in the Duty Finder in English, e.g. "High-end Trials (Dawntrail)".</param>
        public static DutyKind KindOf(uint id, uint contentType, uint memberType, bool inDutyFinder, string englishName, string englishCategory)
        {
            if (id == 0)
                return DutyKind.Always; // roulettes
            var savage = (englishName ?? string.Empty).IndexOf("(Savage)", StringComparison.Ordinal) >= 0;
            switch (contentType)
            {
                case 2:  // dungeons
                case 3:  // guildhests
                case 6:  // PvP
                case 37: // Chaotic
                    return DutyKind.Always;
                case 4:  // trials; Extreme, "The Minstrel's Ballad" and Unreal are the high-end ones
                    return (englishCategory ?? string.Empty).StartsWith("High-end", StringComparison.Ordinal) ? DutyKind.Extreme : DutyKind.Always;
                case 5:  // raids and alliance raids
                    return savage ? DutyKind.Savage : DutyKind.Always;
                case 28:
                    return DutyKind.Ultimate;
                case 30: // Criterion needs a full light party (2 and 31), the variant dungeons don't
                    return memberType == 2 || memberType == 31 ? (savage ? DutyKind.Savage : DutyKind.Always) : DutyKind.Never;
                case 21: // deep dungeons
                case 39: // the Final Verse (Pilgrim's Traverse)
                    return DutyKind.DeepDungeon;
                case 19: // Gold Saucer: only with other players (Verminion 10, Mahjong 11, Triple Triad 13, chocobo races 23, Blunderville 32)
                    return memberType == 10 || memberType == 13 || memberType == 23 || memberType == 32 || (memberType == 11 && inDutyFinder)
                        ? DutyKind.Always
                        : DutyKind.Never;
                default:
                    // Occult Crescent, Eureka, Bozja, Zadnor, Delubrum Reginae, quest battles, Hall of the Novice, Masked Carnivale,
                    // treasure dungeons, Diadem, ocean fishing, seasonal events, the Crucible, and whatever a later patch adds
                    return DutyKind.Never;
            }
        }

        public static DutyAnswer Decide(Pop pop, DutyBoxes boxes, bool wanted)
        {
            if (pop.NpcParty)
                return DutyAnswer.NpcParty;
            if (pop.Explorer)
                return DutyAnswer.Explorer;
            if (pop.Unrestricted && pop.Alone)
                return DutyAnswer.AloneUnrestricted;
            if (pop.Kind == DutyKind.Never)
                return DutyAnswer.Solo;
            if (pop.Instant && pop.Alone)
                return DutyAnswer.JustRegistered;
            return wanted || boxes.Has(pop.Kind) ? DutyAnswer.Send : DutyAnswer.SwitchedOff;
        }
    }

    /// <summary>(2027-01-01) The same duty is not sent again within the set time. Counted from the last DM of that duty.</summary>
    public sealed class RepeatGuard
    {
        private readonly Dictionary<uint, long> sent = new Dictionary<uint, long>();

        /// <summary>True when this duty may be sent now (and remembers it).</summary>
        public bool Take(uint id, long now, int seconds)
        {
            long last;
            if (seconds > 0 && this.sent.TryGetValue(id, out last) && now - last < seconds * 1000L)
                return false;
            this.sent[id] = now;
            return true;
        }
    }
}
