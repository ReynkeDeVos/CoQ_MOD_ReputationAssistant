// Reputation Assistant - Harmony Patch
// Author: Kawa | License: MIT
//
// Postfix-patches Description.GetLongDescription (the look popup) to append
// a reputation tracker for creatures with a GivesRep part: a one-line kill
// verdict, then priority, current/target rep, and Water Ritual / kill projections.
// The section title names the looked-at creature's own factions.
//
// Reputation mechanics: https://wiki.cavesofqud.com/wiki/Reputation
// Color codes: https://wiki.cavesofqud.com/wiki/Modding:Colors_%26_Object_Rendering

using System;
using System.Collections.Generic;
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
            if (section is not null)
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
                if (section is not null)
                    SB.Append(section);
            }
        }

        /// <summary>The tracker section for the looked-at object. Null if it has none.</summary>
        private static StringBuilder Section(Description description)
        {
            try
            {
                if (!OptionEnabled("OptionRAEnabled"))
                    return null;

                var creature = description.ParentObject;
                if (creature?.Brain is null)
                    return null;

                List<string> ownFactions = OwnFactionNames(creature);

                var givesRep = creature.GetPart<GivesRep>();
                var playerRep = The.Game?.PlayerReputation;
                bool wrDone = creature.HasIntProperty("WaterRitualed");
                List<FactionEntry> entries =
                    givesRep is not null && playerRep is not null
                        ? FactionEntries.Collect(creature, givesRep, playerRep, wrDone)
                        : null;
                bool hasEntries = entries is not null && entries.Count > 0;

                if (ownFactions is null && !hasEntries)
                    return null;

                bool bonded = givesRep?.wasParleyed is true;
                // The renderer stays on StringBuilder so the tests can run without the game's TextBuilder.
                var sb = new StringBuilder();
                ReputationRenderer.RenderSectionHeader(sb, ownFactions, bonded);

                if (hasEntries)
                    ReputationRenderer.RenderTracker(
                        sb,
                        entries,
                        bonded,
                        showOutcomes: OptionEnabled("OptionRAShowOutcomes"),
                        showWR: !wrDone,
                        compact: OptionEnabled("OptionRACompactLayout"),
                        showVerdict: OptionEnabled("OptionRAShowKillVerdict")
                    );

                return sb;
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

        /// <summary>The creature's visible factions: primary first, the rest alphabetical. Null if none.</summary>
        private static List<string> OwnFactionNames(GameObject creature)
        {
            string primary = null;
            var others = new List<string>();
            string primaryKey = creature.GetPrimaryFaction();

            foreach (var membership in creature.Brain.Allegiance)
            {
                if (membership.Value <= 0)
                    continue;

                // Some blueprints list a faction by its display name instead of its id.
                var faction = Factions.GetIfExists(membership.Key)
                    ?? Factions.GetByDisplayName(membership.Key);
                if (faction is null || !faction.Visible)
                    continue;

                if (string.Equals(membership.Key, primaryKey, StringComparison.Ordinal))
                    primary = faction.DisplayName;
                else if (!others.Contains(faction.DisplayName))
                    others.Add(faction.DisplayName);
            }

            others.Sort(StringComparer.OrdinalIgnoreCase);
            if (primary is not null)
            {
                others.Remove(primary);
                others.Insert(0, primary);
            }

            return others.Count > 0 ? others : null;
        }

        private static bool OptionEnabled(string id) =>
            string.Equals(Options.GetOption(id, "Yes"), "Yes", StringComparison.OrdinalIgnoreCase);
    }
}
