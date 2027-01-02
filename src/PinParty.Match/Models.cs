using System;

namespace PinParty.Match {
    /// <summary>One round as assigned by the website.</summary>
    public sealed class RoundAssignment {
        public string Id, Game, MapId, Character;
        /// <summary>Zero-based position of a built-in map, or -1 when the player opens the map by hand.</summary>
        public int Stage = -1, Slot = -1;
        /// <summary>The player opens the map and picks the character. PinParty only watches.</summary>
        public bool ByHand;
        /// <summary>Names to show the player.</summary>
        public string MapName, CharacterName;
    }

    /// <summary>What the website is told about the current round.</summary>
    public sealed class RoundStatus : IEquatable<RoundStatus> {
        public string Phase = "waiting", Error;
        public int? Score;
        public bool CountingBonuses, Final, MapConfirmed, CharacterConfirmed, Experimental;

        public bool Equals(RoundStatus o) {
            return o != null && Phase == o.Phase && Error == o.Error && Score == o.Score && Final == o.Final && CountingBonuses == o.CountingBonuses &&
                MapConfirmed == o.MapConfirmed && CharacterConfirmed == o.CharacterConfirmed && Experimental == o.Experimental;
        }
        public override bool Equals(object o) { return Equals(o as RoundStatus); }
        public override int GetHashCode() { return (Phase + Error + Score).GetHashCode(); }
        public RoundStatus With(string phase, string error = null) {
            var copy = (RoundStatus)MemberwiseClone();
            copy.Phase = phase; copy.Error = error;
            return copy;
        }
    }
}
