// Reputation Assistant - Faction Option Keys
// Author: Kawa | License: MIT
//
// The rule that names a faction's sliders in Options.xml. No game types here, so the tests compile it.

using System;

namespace Kawa.ReputationAssistant
{
    internal static partial class FactionSettings
    {
        internal static string OptionKey(string factionName, bool trueKin)
        {
            // The guide rates Putus Templar by the player's genotype.
            if (factionName is "Templar")
                return trueKin ? "Templar_TrueKin" : "Templar_Mutant";

            // Keys spell spaces as '_'. An id that already has '_', or one that would spell a
            // Templar genotype key ("Templar Mutant"), would borrow another faction's sliders.
            string key = factionName.Replace(' ', '_');
            return
                factionName.IndexOf('_', StringComparison.Ordinal) >= 0
                || key.StartsWith("Templar_", StringComparison.Ordinal)
                ? "Other"
                : key;
        }
    }
}
