// Reputation Assistant - Faction Facts
// Author: Kawa | License: MIT

namespace Kawa.ReputationAssistant
{
    /// <summary>One visible faction, as the game and the player's settings describe it.</summary>
    internal readonly struct FactionFacts
    {
        public readonly string Name;
        public readonly string DisplayName;
        public readonly int CurrentRep;
        public readonly bool HatesPlayer;
        public readonly int Priority;
        public readonly int Target;

        public FactionFacts(
            string name,
            string displayName,
            int currentRep,
            bool hatesPlayer,
            int priority,
            int target
        )
        {
            Name = name;
            DisplayName = displayName;
            CurrentRep = currentRep;
            HatesPlayer = hatesPlayer;
            Priority = priority;
            Target = target;
        }
    }
}
