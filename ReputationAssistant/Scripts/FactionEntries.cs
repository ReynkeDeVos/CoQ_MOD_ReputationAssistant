// Reputation Assistant - Faction Entries
// Author: Kawa | License: MIT
//
// Works out every faction a GivesRep creature affects, the same way the game awards reputation:
//   - Kill: each "Loved by" faction (GetLovedFactions) and each entry of relatedFactions
//   - Water Ritual: each related faction, plus the creature's primary and other own factions
// A faction can show up more than once (say, loved and admired); its changes add up,
// just like in the game. Kill changes use the worst roll of the game's random variance.
// Water Ritual changes are for a plain ritual: no Tactful or social co-processor bonus,
// and no formal-ritual performance, which can raise or lower every award.
// Works for any faction in the game's registry, so villages, Sultan cults, modded and
// DLC factions need no special handling. Hidden factions are left out, as in the
// game's own description.
//
// No game types here: the rules read a CreatureSnapshot, which ReputationAssistantPatch
// fills from the game and the tests build by hand.

using System;
using System.Collections.Generic;

namespace Kawa.ReputationAssistant
{
    internal static class FactionEntries
    {
        // Highest priority first, then alphabetical.
        private static readonly Comparison<FactionEntry> ByPriority = (a, b) =>
        {
            int cmp = b.Importance.CompareTo(a.Importance);
            return cmp is not 0
                ? cmp
                : string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
        };

        /// <summary>One entry per visible faction the kill or the ritual changes, highest priority first.</summary>
        internal static List<FactionEntry> Build(CreatureSnapshot creature)
        {
            var entries = new List<FactionEntry>();
            if (!creature.GivesRep)
                return entries;

            int rep = creature.RepValue;
            int Kill(string status) =>
                ReputationMath.WorstRoll(ReputationMath.KillChange(status, rep));
            var changes = new Dictionary<string, (FactionFacts faction, int wr, int kill)>(
                StringComparer.Ordinal
            );

            void Add(string factionId, int wr, int kill)
            {
                if (factionId is null || !creature.Factions.TryGetValue(factionId, out var faction))
                    return;

                changes.TryGetValue(faction.Name, out var sum);
                changes[faction.Name] = (faction, sum.wr + wr, sum.kill + kill);
            }

            foreach (string loved in creature.Loved)
                Add(loved, 0, Kill("love"));

            foreach (var (faction, status) in creature.Related)
                Add(
                    faction,
                    creature.RitualDone ? 0 : ReputationMath.WaterRitualChange(status, rep),
                    Kill(status)
                );

            // The Water Ritual gives +repValue with the creature's primary faction, then with each other
            // faction it belongs to.
            if (!creature.RitualDone)
            {
                Add(creature.RitualPrimary, rep, 0);
                foreach (string member in creature.BaseAllegiance)
                    if (!string.Equals(member, creature.RitualPrimary, StringComparison.Ordinal))
                        Add(member, rep, 0);
            }

            foreach (var (faction, wr, kill) in changes.Values)
            {
                bool brokenBond = creature.Bonded && !faction.HatesPlayer;
                entries.Add(
                    new FactionEntry(
                        faction.DisplayName,
                        faction.CurrentRep,
                        faction.Target,
                        faction.Priority,
                        isSpecial: faction.Name is "Mechanimists", // the guide rates them outside the tiers
                        wr,
                        brokenBond
                            ? kill + ReputationMath.WorstRoll(ReputationMath.BrokenBondChange)
                            : kill
                    )
                );
            }

            entries.Sort(ByPriority);
            return entries;
        }

        /// <summary>The creature's visible factions for the title: primary first, the rest alphabetical. Null if none.</summary>
        internal static List<string> MemberOf(CreatureSnapshot creature)
        {
            string primary = null;
            var others = new List<string>();

            foreach (var (displayName, weight, isPrimary) in creature.Members)
            {
                if (weight <= 0)
                    continue;

                if (isPrimary)
                    primary = displayName;
                else if (!others.Contains(displayName))
                    others.Add(displayName);
            }

            others.Sort(StringComparer.OrdinalIgnoreCase);
            if (primary is not null)
            {
                others.Remove(primary);
                others.Insert(0, primary);
            }

            return others.Count > 0 ? others : null;
        }
    }
}
