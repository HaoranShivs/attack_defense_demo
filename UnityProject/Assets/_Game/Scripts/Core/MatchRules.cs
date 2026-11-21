using System;

namespace FixedDuel.Core
{
    public enum RoundOutcome { Undecided, PlayerOne, PlayerTwo, Draw }

    public static class MatchRules
    {
        public static RoundOutcome Evaluate(FighterSnapshot first, FighterSnapshot second, bool timeExpired)
        {
            if (first.Health <= 0 && second.Health <= 0) return RoundOutcome.Draw;
            if (first.Health <= 0) return RoundOutcome.PlayerTwo;
            if (second.Health <= 0) return RoundOutcome.PlayerOne;
            if (!timeExpired) return RoundOutcome.Undecided;
            if (first.Health == second.Health) return RoundOutcome.Draw;
            return first.Health > second.Health ? RoundOutcome.PlayerOne : RoundOutcome.PlayerTwo;
        }
    }

    public sealed class MatchScore
    {
        public int First { get; private set; }
        public int Second { get; private set; }
        public int RoundNumber => First + Second + 1;
        public bool Finished => First >= 2 || Second >= 2;
        public void Record(RoundOutcome result)
        {
            if (Finished || result == RoundOutcome.Undecided) throw new InvalidOperationException("Invalid round result.");
            if (result == RoundOutcome.PlayerOne) First++;
            if (result == RoundOutcome.PlayerTwo) Second++;
        }
        public void Reset() { First = 0; Second = 0; }
    }
}

