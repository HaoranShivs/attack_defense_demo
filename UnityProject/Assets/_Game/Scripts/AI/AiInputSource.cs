using System;
using System.Collections.Generic;
using FixedDuel.Core;

namespace FixedDuel.AI
{
    [Serializable]
    public sealed class AiConfig
    {
        public int ReactionDelayTicks = 12, DecisionIntervalTicks = 3, JitterTicks = 3;
        public int AttackWaitMin = 6, AttackWaitMax = 18, HoldMin = 6, HoldMax = 15;
        public int LowStamina = 25, Seed = 7361;
        public double DefenseChance = .7, CorrectDirectionChance = .8, FeintChance = .1;
        public AiConfig Copy() => (AiConfig)MemberwiseClone();
        public void Validate()
        {
            if (ReactionDelayTicks < 12 || DecisionIntervalTicks < 1 || JitterTicks < 0 ||
                AttackWaitMin < 1 || AttackWaitMax < AttackWaitMin || HoldMin < 1 || HoldMax < HoldMin ||
                LowStamina < 0 || DefenseChance < 0 || DefenseChance > 1 ||
                CorrectDirectionChance < 0 || CorrectDirectionChance > 1 || FeintChance < 0 || FeintChance > 1)
                throw new ArgumentException("AI must respect at least 12 reaction ticks and valid probability/timing ranges.");
        }
    }

    public readonly struct AiDecisionTrace
    {
        public readonly int ObservedTick, EligibleTick, DecisionTick, SubmittedTick;
        public readonly CommandKind Command;
        public AiDecisionTrace(int observed, int eligible, int decided, int submitted, CommandKind command)
        { ObservedTick = observed; EligibleTick = eligible; DecisionTick = decided; SubmittedTick = submitted; Command = command; }
    }

    public sealed class AiInputSource : ICombatInputSource
    {
        private readonly int slot;
        private readonly AiConfig config;
        private readonly int counterWindowTicks;
        private readonly Queue<PublicObservation> waiting = new Queue<PublicObservation>();
        private readonly List<Scheduled> scheduled = new List<Scheduled>();
        private Random random;
        private PublicObservation latest;
        private bool hasObservation, guardHeld;
        private FighterPhase lastOwnPhase;
        private int nextAttack, nextDefense, lastPerfectObservation = -1;
        public event Action<AiDecisionTrace> DecisionSubmitted;
        public int LatestObservedTick => hasObservation ? latest.ObservedTick : -1;
        public int ReactionTicks => config.ReactionDelayTicks;
        public int PendingCount => waiting.Count + scheduled.Count;

        private sealed class Scheduled
        {
            internal int At, Observed, Decided;
            internal CombatCommand Command;
        }

        public AiInputSource(int slot, AiConfig settings, CombatConfig combatSettings = null)
        {
            if (slot < 0 || slot > 1) throw new ArgumentOutOfRangeException(nameof(slot));
            settings.Validate(); this.slot = slot; config = settings.Copy();
            counterWindowTicks = (combatSettings ?? new CombatConfig()).CounterWindowTicks;
            Reset();
        }

        public void Publish(PublicObservation observation) => waiting.Enqueue(observation);

        public void Reset()
        {
            waiting.Clear(); scheduled.Clear(); random = new Random(config.Seed);
            hasObservation = false; guardHeld = false; lastOwnPhase = FighterPhase.Ready;
            nextAttack = 0; nextDefense = 0; lastPerfectObservation = -1;
        }

        public void Collect(int tick, FighterSnapshot own, List<CombatCommand> output)
        {
            if (own.Phase == FighterPhase.Ready && lastOwnPhase != FighterPhase.Ready)
                nextAttack = Math.Max(nextAttack, tick + random.Next(config.AttackWaitMin, config.AttackWaitMax + 1));
            lastOwnPhase = own.Phase;
            while (waiting.Count > 0 && waiting.Peek().ObservedTick + config.ReactionDelayTicks <= tick)
            {
                PublicObservation incoming = waiting.Dequeue();
                // Preserve a delayed result cue even when several observations mature in a catch-up Tick.
                if (incoming.OwnPerfectBlock) lastPerfectObservation = incoming.ObservedTick;
                latest = incoming; hasObservation = true;
            }
            if (own.Phase == FighterPhase.Defeated) { scheduled.Clear(); return; }
            SubmitDue(tick, output);
            if (!hasObservation || tick % config.DecisionIntervalTicks != 0 || scheduled.Count > 0) return;

            // Reading own resources/phase gates legality only; opponent and counter decisions use delayed cues.
            if (own.Phase == FighterPhase.Preparing || own.Phase == FighterPhase.Windup || own.Phase == FighterPhase.Active ||
                own.Phase == FighterPhase.Recovery || own.Phase == FighterPhase.HitStun || own.Phase == FighterPhase.Parried ||
                own.Phase == FighterPhase.GuardBroken) return;

            int jitter = random.Next(config.JitterTicks + 1);
            int at = tick + jitter;
            if (own.Stamina < config.LowStamina)
            {
                if (guardHeld || own.GuardHeld) Plan(at, tick, CommandKind.GuardReleased);
                nextAttack = tick + config.AttackWaitMax;
                SubmitDue(tick, output); return;
            }

            bool currentCounterCue = lastPerfectObservation >= 0 && own.CounterAvailable &&
                own.CounterUntilTick == lastPerfectObservation + counterWindowTicks;
            if (lastPerfectObservation >= 0 && !currentCounterCue) lastPerfectObservation = -1;
            if (currentCounterCue)
            {
                // Result was already delayed before being exposed; consume the cue once.
                if (guardHeld || own.GuardHeld) Plan(at, tick, CommandKind.GuardReleased, observed: lastPerfectObservation);
                PlanAttack(at, tick, observed: lastPerfectObservation);
                lastPerfectObservation = -1; SubmitDue(tick, output); return;
            }

            bool threat = latest.Opponent.Phase == FighterPhase.Preparing || latest.Opponent.Phase == FighterPhase.Windup;
            if (threat && tick >= nextDefense)
            {
                nextDefense = tick + config.ReactionDelayTicks;
                if (random.NextDouble() < config.DefenseChance)
                {
                    Direction defend = DirectionMapper.ForDefender(latest.Opponent.Direction);
                    if (random.NextDouble() > config.CorrectDirectionChance)
                        defend = (Direction)(((int)defend + random.Next(1, 4)) % 4);
                    Plan(at, tick, CommandKind.SetDirection, defend);
                    if (!guardHeld && !own.GuardHeld) Plan(at, tick, CommandKind.GuardPressed);
                    SubmitDue(tick, output); return;
                }
            }
            if (guardHeld || own.GuardHeld)
            {
                if (!threat) Plan(at, tick, CommandKind.GuardReleased);
                SubmitDue(tick, output); return;
            }
            if (tick < nextAttack) return;
            if (random.NextDouble() < .75) PlanAttack(at, tick);
            else nextAttack = tick + random.Next(config.AttackWaitMin, config.AttackWaitMax + 1);
            SubmitDue(tick, output);
        }

        private void PlanAttack(int at, int decided, int observed = -1)
        {
            Direction direction = (Direction)random.Next(4);
            Plan(at, decided, CommandKind.SetDirection, direction, observed);
            Plan(at, decided, CommandKind.AttackPressed, direction, observed);
            int hold = random.Next(config.HoldMin, config.HoldMax + 1);
            bool feint = random.NextDouble() < config.FeintChance;
            Plan(at + hold, decided, feint ? CommandKind.FeintCancel : CommandKind.AttackReleased, observed: observed);
            if (feint) Plan(at + hold, decided, CommandKind.AttackReleased, observed: observed);
            // Additional waiting never replaces the core recovery.
            nextAttack = at + hold + random.Next(config.AttackWaitMin, config.AttackWaitMax + 1);
        }

        private void Plan(int at, int decided, CommandKind kind, Direction direction = Direction.High, int observed = -1)
        {
            int cue = observed >= 0 ? observed : latest.ObservedTick;
            at = Math.Max(at, cue + config.ReactionDelayTicks);
            scheduled.Add(new Scheduled { At = at, Decided = decided, Observed = cue,
                Command = new CombatCommand(slot, kind, direction) });
        }

        private void SubmitDue(int tick, List<CombatCommand> output)
        {
            for (int i = 0; i < scheduled.Count;)
            {
                Scheduled s = scheduled[i];
                if (s.At > tick) { i++; continue; }
                output.Add(s.Command);
                if (s.Command.Kind == CommandKind.GuardPressed) guardHeld = true;
                if (s.Command.Kind == CommandKind.GuardReleased) guardHeld = false;
                DecisionSubmitted?.Invoke(new AiDecisionTrace(s.Observed, s.Observed + config.ReactionDelayTicks,
                    s.Decided, tick, s.Command.Kind));
                scheduled.RemoveAt(i);
            }
        }
    }
}
