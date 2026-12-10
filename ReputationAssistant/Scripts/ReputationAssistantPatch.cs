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

        // A compiled call instead of a name and type list: if a game update drops this overload,
        // the mod fails to compile instead of the patch silently finding no target.
        private static MethodBase TargetMethod() =>
            SymbolExtensions.GetMethodInfo(
                (Description d) => d.GetLongDescription(default(TextBuilder))
            );

        public static void Postfix(Description __instance, TextBuilder SB)
        {
            try
            {
                if (!OptionEnabled("OptionRAEnabled"))
                    return;

                var creature = Read(__instance.ParentObject);
                if (creature is null)
                    return;

                SB.Append(
                    ReputationRenderer.Render(
                        FactionEntries.MemberOf(creature),
                        FactionEntries.Build(creature),
                        creature.Bonded,
                        creature.RitualDone,
                        new DisplayOptions(
                            showOutcomes: OptionEnabled("OptionRAShowOutcomes"),
                            compact: OptionEnabled("OptionRACompactLayout"),
                            showVerdict: OptionEnabled("OptionRAShowKillVerdict")
                        )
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
                    return;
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
