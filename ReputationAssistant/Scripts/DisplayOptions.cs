// Reputation Assistant - Display Options
// Author: Kawa | License: MIT

namespace Kawa.ReputationAssistant
{
    /// <summary>The player's display options for the tracker.</summary>
    internal readonly struct DisplayOptions
    {
        public readonly bool ShowOutcomes;
        public readonly bool Compact;

        /// <summary>The "Kill hurts:" line; it needs ShowOutcomes too.</summary>
        public readonly bool ShowVerdict;

        public DisplayOptions(bool showOutcomes, bool compact, bool showVerdict)
        {
            ShowOutcomes = showOutcomes;
            Compact = compact;
            ShowVerdict = showVerdict;
        }
    }
}
