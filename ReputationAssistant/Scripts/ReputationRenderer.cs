// Reputation Assistant - Rendering
// Author: Kawa | License: MIT
//
// Formats the reputation tracker section appended to creature descriptions.
// Supports two layouts: default (outcomes on their own line) and compact (one line per faction).
//
// Color codes: https://wiki.cavesofqud.com/wiki/Modding:Colors_%26_Object_Rendering

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Kawa.ReputationAssistant
{
    internal static class ReputationRenderer
    {
        // ── Display constants ───────────────────────────────────────────

        private static readonly string[] TierLabels =
        {
            "Irrelevant", // 0
            "Low-Threat", // 1
            "Maintain", // 2
            "Don't Reduce", // 3
            "Gain Rep", // 4
            "High Priority", // 5
            "CRITICAL", // 6
        };

        // Escalating visibility: brown → grey → teal → cyan → orange → magenta → red.
        // Not gold: faction names are gold, and a gold tag would run into them.
        private static readonly string[] TierColors = { "w", "y", "c", "C", "O", "M", "R" };

        // A wrapped line loses its indent, so lines stay within the narrowest look popup seen (the 1.2 capture).
        // shortcut: the popup wraps by pixels and fits 78 columns at 1920x1080; measure it if "and N more" cuts lists short.
        private const int PopupWidth = 58;

        // ── Public API ──────────────────────────────────────────────────

        /// <summary>
        /// The whole tracker section: a title naming the creature's factions, a bond warning for a
        /// water-bonded creature, then the kill verdict and the entries. Empty when there is nothing to show.
        /// </summary>
        /// <param name="memberOf">The creature's own factions. Null if it has none; the title then names the mod.</param>
        /// <param name="bonded">Water-bonded: killing it curses you, including with factions that aren't listed.</param>
        /// <param name="ritualDone">The Water Ritual already happened; there's nothing left to project for it.</param>
        internal static string Render(
            List<string> memberOf,
            List<FactionEntry> entries,
            bool bonded,
            bool ritualDone,
            DisplayOptions display
        )
        {
            if ((memberOf is null || memberOf.Count is 0) && entries.Count is 0)
                return string.Empty;

            var sb = new StringBuilder();
            RenderSectionHeader(sb, memberOf, bonded);
            if (entries.Count > 0)
                RenderTracker(sb, entries, bonded, !ritualDone, display);
            return sb.ToString();
        }

        // ── Private rendering ───────────────────────────────────────────

        /// <summary>
        /// The section title, then for a water-bonded creature the warning that killing it curses you.
        /// Ends without a newline; RenderTracker starts each of its lines with one.
        /// </summary>
        private static void RenderSectionHeader(
            StringBuilder sb,
            List<string> memberOf,
            bool bonded
        )
        {
            sb.Append("\n\n{{y|=== ");
            int width;
            if (memberOf is null || memberOf.Count is 0)
            {
                sb.Append("Reputation Assistant");
                width = "=== Reputation Assistant".Length;
            }
            else
            {
                sb.Append("Member of");
                width = AppendNames(
                    sb,
                    memberOf,
                    "=== Member of".Length,
                    " ===".Length,
                    color: null
                );
            }
            sb.Append(" ===}}");
            width += " ===".Length;

            if (bonded)
                // The tag moves to its own line when the title leaves no room for it.
                sb.Append(width + "  water-bonded".Length <= PopupWidth ? "  " : "\n  ")
                    .Append("{{G|water-bonded}}")
                    .Append("\n  {{R|Killing breaks the bond: about ")
                    .Append(ReputationMath.BrokenBondChange.ToString(CultureInfo.InvariantCulture))
                    .Append(" with every faction}}");
        }

        /// <summary>The kill verdict (with outcomes and its option on), then one block per entry.</summary>
        private static void RenderTracker(
            StringBuilder sb,
            List<FactionEntry> entries,
            bool bonded,
            bool showWR,
            DisplayOptions display
        )
        {
            bool verdict = display.ShowOutcomes && display.ShowVerdict;
            if (verdict)
                RenderKillVerdict(sb, entries, bonded);

            bool first = !verdict; // with the verdict on, a blank line follows the title block; without it, the entries follow the title

            foreach (var e in entries)
            {
                int tier = Math.Max(0, Math.Min(e.Importance, 6));

                sb.Append(first ? "\n" : "\n\n");
                first = false;

                RenderEntryHeader(sb, e, tier);

                //   Rep -150  target    0
                sb.Append("\n    Rep {{")
                    .Append(e.IsOnTarget ? "G" : "R")
                    .Append('|')
                    .Append(Pad(e.CurrentRep))
                    .Append("}}  target ")
                    .Append(Pad(e.TargetRep));

                if (!display.ShowOutcomes)
                    continue;

                if (display.Compact)
                    RenderCompactOutcomes(sb, e, showWR);
                else
                    RenderDefaultOutcomes(sb, e, showWR);
            }
        }

        /// <summary>
        /// One line naming each faction a kill hurts, in entry order, so the most important come first.
        ///   Kill hurts: Fellowship of Wardens, villagers of Joppa
        /// </summary>
        private static void RenderKillVerdict(
            StringBuilder sb,
            List<FactionEntry> entries,
            bool bonded
        )
        {
            var hurt = entries.FindAll(e => e.IsKillHurt);
            if (hurt.Count is 0)
            {
                // Bonded, the kill also costs factions not listed here; the bond warning above already says so.
                if (!bonded)
                    sb.Append("\n  {{G|Kill hurts: none}}");
                return;
            }

            // Brown, like the [0/6 Irrelevant] tag, when only Irrelevant factions are hurt.
            sb.Append("\n  {{")
                .Append(hurt.Exists(e => e.Importance > 0) ? "R" : "w")
                .Append("|Kill hurts:}}");
            // One gold span per name: "Chavvah, the Tree of Life" has a comma of its own.
            AppendNames(sb, hurt.ConvertAll(e => e.DisplayName), "  Kill hurts:".Length, 0, "W");
        }

        /// <summary>
        /// Appends " A, B" while the line fits the popup, then " and N more" for the rest; a first name
        /// too long to fit becomes " N factions". Each name keeps room for the suffix that may follow it
        /// and for <paramref name="tail"/>, the text still to come on this line. Returns the line's width.
        /// </summary>
        private static int AppendNames(
            StringBuilder sb,
            List<string> names,
            int width,
            int tail,
            string color
        )
        {
            // rest[i]: the width of names i..end with their separators.
            var rest = new int[names.Count + 1];
            for (int i = names.Count - 1; i >= 0; i--)
                rest[i] = rest[i + 1] + (i is 0 ? 1 : 2) + names[i].Length;

            for (int i = 0; i < names.Count; i++)
            {
                string sep = i is 0 ? " " : ", ";
                int after = names.Count - i - 1;
                bool allFit = width + rest[i] + tail <= PopupWidth;
                if (
                    !allFit
                    && width
                        + sep.Length
                        + names[i].Length
                        + (after > 0 ? More(after).Length : 0)
                        + tail
                        > PopupWidth
                )
                {
                    string summary = i is 0
                        ? " "
                            + names.Count.ToString(CultureInfo.InvariantCulture)
                            + (names.Count is 1 ? " faction" : " factions")
                        : More(names.Count - i);
                    sb.Append(summary);
                    return width + summary.Length;
                }

                sb.Append(sep);
                if (color is null)
                    sb.Append(names[i]);
                else
                    sb.Append("{{").Append(color).Append('|').Append(names[i]).Append("}}");
                width += sep.Length + names[i].Length;
            }
            return width;
        }

        private static string More(int count) =>
            " and " + count.ToString(CultureInfo.InvariantCulture) + " more";

        /// <summary>
        /// Priority tag + faction name.
        ///   [3/6 Don't Reduce] Fellowship of Wardens
        /// </summary>
        private static void RenderEntryHeader(StringBuilder sb, FactionEntry e, int tier)
        {
            string label = e.IsSpecial ? "Special" : TierLabels[tier];
            sb.Append("  {{")
                .Append(TierColors[tier])
                .Append("|[")
                .Append(tier)
                .Append("/6 ")
                .Append(label)
                .Append("]}} ");
            AppendWrappedName(sb, e.DisplayName, "  [0/6 ".Length + label.Length + "] ".Length);
        }

        /// <summary>
        /// Appends a gold faction name, breaking it where the popup would, but keeping an indent.
        /// A word too long for one line is cut.
        /// </summary>
        private static void AppendWrappedName(StringBuilder sb, string name, int width)
        {
            while (width + name.Length > PopupWidth)
            {
                int cut = name.LastIndexOf(' ', PopupWidth - width);
                bool atSpace = cut > 0;
                if (!atSpace)
                    cut = PopupWidth - width;
                sb.Append("{{W|").Append(name, 0, cut).Append("}}\n    ");
                name = name.Substring(atSpace ? cut + 1 : cut);
                width = 4;
            }
            sb.Append("{{W|").Append(name).Append("}}");
        }

        /// <summary>
        /// Compact layout: the outcomes go on the Rep line, results only. Fits the
        /// look popup's 58 columns.
        ///   Rep -150  target    0 │ Ritual  -50 │ Kill -370
        /// </summary>
        private static void RenderCompactOutcomes(StringBuilder sb, FactionEntry e, bool showWR)
        {
            if (showWR)
                sb.Append(" {{K|\u2502}} Ritual {{")
                    .Append(e.IsWRSafe ? "G" : "R")
                    .Append('|')
                    .Append(Pad(e.WRResult))
                    .Append("}}");
            sb.Append(" {{K|\u2502}} Kill {{")
                .Append(e.IsKillSafe ? "G" : "R")
                .Append('|')
                .Append(Pad(e.KillResult))
                .Append("}}");
        }

        /// <summary>
        /// Default layout: the outcomes get a line of their own, change and result.
        ///   Ritual +100 =  -50  │  Kill -220 = -370
        /// </summary>
        private static void RenderDefaultOutcomes(StringBuilder sb, FactionEntry e, bool showWR)
        {
            sb.Append("\n    ");
            if (showWR)
                sb.Append("Ritual ")
                    .Append(SignedPad(e.WRChange))
                    .Append(" = {{")
                    .Append(e.IsWRSafe ? "G" : "R")
                    .Append('|')
                    .Append(Pad(e.WRResult))
                    .Append("}}  {{K|\u2502}}  ");
            sb.Append("Kill ")
                .Append(SignedPad(e.KillChange))
                .Append(" = {{")
                .Append(e.IsKillSafe ? "G" : "R")
                .Append('|')
                .Append(Pad(e.KillResult))
                .Append("}}");
        }

        // ── Formatting helpers ──────────────────────────────────────────

        /// <summary>Right-aligns a number to 4 characters (e.g. "  50", "-600").</summary>
        private static string Pad(int value) =>
            value.ToString(CultureInfo.InvariantCulture).PadLeft(4);

        /// <summary>Right-aligns with explicit sign (e.g. " +50", "-100").</summary>
        private static string SignedPad(int value) =>
            ((value >= 0 ? "+" : "") + value.ToString(CultureInfo.InvariantCulture)).PadLeft(4);
    }
}
