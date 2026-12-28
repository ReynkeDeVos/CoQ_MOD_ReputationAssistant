// Reputation Assistant - Harmony Patch
// Author: Kawa | License: MIT
//
// Postfix-patches Description.GetLongDescription (the look popup) to append
// a reputation tracker for creatures with a GivesRep part: a one-line kill
// verdict, then priority, current/target rep, and Water Ritual / kill projections.
// The section title names the looked-at creature's own factions.
// This file is the only one that reads the creature: it copies what the rules need
// into a CreatureSnapshot, and FactionEntries and ReputationRenderer do the rest.
//
// Reputation mechanics: https://wiki.cavesofqud.com/wiki/Reputation
// Color codes: https://wiki.cavesofqud.com/wiki/Modding:Colors_%26_Object_Rendering

using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using HarmonyLib;
using XRL;
using XRL.UI;
using XRL.World;
using XRL.World.Parts;
using XRL.World.Text;

namespace Kawa.ReputationAssistant
{
    [HarmonyPatch]
    [SuppressMessage(
        "Design",
        "MA0182",
        Justification = "Harmony finds the patch through its attribute."
    )]
    internal static class ReputationAssistantPatch
    {
        private static DateTime s_nextErrorLogAtUtc = DateTime.MinValue;
        private static int s_suppressedErrorCount;

        // Caves of Qud 2.0.213 (the diaspora beta branch the Diaspora DLC needs) replaced
        // GetLongDescription(StringBuilder) with a TextBuilder overload; 2.0.211 (main) only has the
        // StringBuilder one. A compiled call can't name an overload one of them lacks, so both are
        // looked up at runtime, and Prepare skips the patch whose overload this game doesn't have.
        // shortcut: the compile check no longer catches a dropped overload; go back to a compiled call
        // once main has the TextBuilder overload too.
        private static MethodBase LongDescription(Type builder) =>
            AccessTools.Method(
                typeof(Description),
                nameof(Description.GetLongDescription),
                new[] { builder }
            );

        private static bool Prepare()
        {
            bool found = LongDescription(typeof(TextBuilder)) is not null;
            if (!found && LongDescription(typeof(StringBuilder)) is null)
                UnityEngine.Debug.Log(
                    "[ReputationAssistant] Found no Description.GetLongDescription to patch, so the look popup shows no tracker."
                );
            return found;
        }

        private static MethodBase TargetMethod() => LongDescription(typeof(TextBuilder));

        public static void Postfix(Description __instance, TextBuilder SB)
        {
            var section = Section(__instance);
            if (!string.IsNullOrEmpty(section))
                SB.Append(section);
        }

        /// <summary>Caves of Qud 2.0.211, the main branch: the StringBuilder overload.</summary>
        [HarmonyPatch]
        [SuppressMessage(
            "Design",
            "MA0182",
            Justification = "Harmony finds the patch through its attribute."
        )]
        internal static class MainBranch
        {
            private static bool Prepare() =>
                LongDescription(typeof(TextBuilder)) is null
                && LongDescription(typeof(StringBuilder)) is not null;

            private static MethodBase TargetMethod() => LongDescription(typeof(StringBuilder));

            public static void Postfix(Description __instance, StringBuilder SB)
            {
                var section = Section(__instance);
                if (!string.IsNullOrEmpty(section))
                    SB.Append(section);
            }
        }

        /// <summary>The tracker section for the looked-at object. Empty or null if it has none.</summary>
        private static string Section(Description description)
        {
            try
            {
                if (!OptionEnabled("OptionRAEnabled"))
                    return null;

                // The game shows a confused player "???" instead of who this is, so don't give it away.
                if (The.Player?.IsConfused is true)
                    return null;

                var creature = Read(description.ParentObject);
                if (creature is null)
                    return null;

                return ReputationRenderer.Render(
                    FactionEntries.MemberOf(creature),
                    FactionEntries.Build(creature),
                    creature.Bonded,
                    creature.RitualDone,
                    new DisplayOptions(
                        showOutcomes: OptionEnabled("OptionRAShowOutcomes"),
                        compact: OptionEnabled("OptionRACompactLayout"),
                        showVerdict: OptionEnabled("OptionRAShowKillVerdict")
                    )
                );
            }
            catch (Exception ex)
            {
                // Log at most once every 30 seconds so a broken look popup can't flood the log.
                var now = DateTime.UtcNow;
                if (now < s_nextErrorLogAtUtc)
                {
                    s_suppressedErrorCount++;
                    return null;
                }

                string suppressed =
                    s_suppressedErrorCount > 0
                        ? FormattableString.Invariant(
                            $" (suppressed {s_suppressedErrorCount} similar errors)"
                        )
                        : string.Empty;
                s_suppressedErrorCount = 0;
                s_nextErrorLogAtUtc = now.AddSeconds(30);

                UnityEngine.Debug.Log(
                    $"[ReputationAssistant]{suppressed} {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}"
                );
                return null;
            }
        }

        /// <summary>
        /// Reads what the rules in FactionEntries need from the game, and nothing else.
        /// Each lookup copies the game's own: see docs/research-modding-api.md in the dev repo.
        /// Null if the object has no Brain.
        /// </summary>
        private static CreatureSnapshot Read(GameObject creature)
        {
            if (creature?.Brain is null)
                return null;

            var snapshot = new CreatureSnapshot
            {
                RitualDone = creature.HasIntProperty("WaterRitualed"),
            };

            // The title shows current memberships. Some blueprints list a faction by its display name instead of its id.
            string primaryKey = creature.GetPrimaryFaction();
            foreach (var membership in creature.Brain.Allegiance)
            {
                var faction = Factions.GetIfExists(membership.Key)
                    ?? Factions.GetByDisplayName(membership.Key);
                if (faction is not null && faction.Visible)
                    snapshot.Members.Add(
                        (
                            faction.DisplayName,
                            membership.Value,
                            string.Equals(membership.Key, primaryKey, StringComparison.Ordinal)
                        )
                    );
            }

            var givesRep = creature.GetPart<GivesRep>();
            var playerRep = The.Game?.PlayerReputation;
            if (givesRep is null || playerRep is null)
                return snapshot;

            snapshot.GivesRep = true;
            snapshot.RepValue = givesRep.repValue;
            snapshot.Bonded = givesRep.wasParleyed;

            // GetLovedFactions refills one shared list, so read it right away.
            foreach (
                var loved in givesRep.GetLovedFactions(25, VisibleOnly: true, WithoutReason: true)
            )
                snapshot.Loved.Add(loved.Name);

            foreach (var related in givesRep.relatedFactions)
                snapshot.Related.Add((related.faction, related.status));

            // The game resolves the ritual's primary faction by id or display name, once, into the record.
            string primary = creature.GetPart<WaterRitualRecord>()?.faction;
            if (primary is null)
            {
                string key = creature.GetPrimaryFaction(Base: true);
                primary = (Factions.GetIfExists(key) ?? Factions.GetByDisplayName(key))?.Name;
            }
            snapshot.RitualPrimary = primary;

            foreach (var membership in creature.Brain.GetBaseAllegiance())
                snapshot.BaseAllegiance.Add(membership.Key);

            // Award loops look factions up by id only, like the game's.
            void Describe(string id)
            {
                if (id is null || snapshot.Factions.ContainsKey(id))
                    return;

                var faction = Factions.GetIfExists(id);
                if (faction is null || !faction.Visible)
                    return;

                FactionSettings.Get(faction.Name, out int priority, out int target);
                snapshot.Factions[id] = new FactionFacts(
                    faction.Name,
                    faction.DisplayName,
                    playerRep.Get(faction),
                    faction.HatesPlayer,
                    priority,
                    target
                );
            }

            snapshot.Loved.ForEach(Describe);
            snapshot.Related.ForEach(r => Describe(r.Faction));
            Describe(primary);
            snapshot.BaseAllegiance.ForEach(Describe);
            return snapshot;
        }

        private static bool OptionEnabled(string id) =>
            string.Equals(Options.GetOption(id, "Yes"), "Yes", StringComparison.OrdinalIgnoreCase);
    }
}
