// Reputation Assistant - Creature Snapshot
// Author: Kawa | License: MIT
//
// Plain data: ReputationAssistantPatch fills it from the game, the tests by hand.

using System;
using System.Collections.Generic;

namespace Kawa.ReputationAssistant
{
    /// <summary>What the game says about one looked-at creature, read once.</summary>
    internal sealed class CreatureSnapshot
    {
        /// <summary>False when the creature has no GivesRep part: it then only gets a title.</summary>
        internal bool GivesRep;
        internal int RepValue;

        /// <summary>The Water Ritual already happened, so it has nothing left to award.</summary>
        internal bool RitualDone;

        /// <summary>Water-bonded: the kill also breaks the bond.</summary>
        internal bool Bonded;

        /// <summary>Faction ids from GivesRep.GetLovedFactions.</summary>
        internal List<string> Loved = new List<string>();

        /// <summary>GivesRep.relatedFactions: faction id and "love", "friend", "dislike" or "hate".</summary>
        internal List<(string Faction, string Status)> Related = new List<(string, string)>();

        /// <summary>The faction the Water Ritual's primary award goes to. Null if none resolves.</summary>
        internal string RitualPrimary;

        /// <summary>Faction ids of the creature's base allegiance; the ritual gives each of them +RepValue.</summary>
        internal List<string> BaseAllegiance = new List<string>();

        /// <summary>The visible factions behind the ids above. An id missing here is unknown or hidden.</summary>
        internal Dictionary<string, FactionFacts> Factions = new Dictionary<string, FactionFacts>(
            StringComparer.Ordinal
        );

        /// <summary>The creature's current visible memberships, for the section title.</summary>
        internal List<(string DisplayName, int Weight, bool IsPrimary)> Members =
            new List<(string, int, bool)>();
    }
}
