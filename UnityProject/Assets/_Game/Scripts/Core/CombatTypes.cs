using System;

namespace FixedDuel.Core
{
    public enum Direction { High, Left, Right, Center }
    public enum FighterPhase { Ready, Preparing, Windup, Active, Recovery, Guarding, Parried, HitStun, GuardBroken, Defeated }
    public enum CommandKind { SetDirection, AttackPressed, AttackReleased, GuardPressed, GuardReleased, FeintCancel }
    public enum CombatEventKind { AttackPrepared, AttackCommitted, Feint, Hit, Block, PerfectBlock, GuardBreak, Rejected }

    public readonly struct CombatCommand
    {
        public readonly int Slot;
        public readonly CommandKind Kind;
        public readonly Direction Direction;
        public CombatCommand(int slot, CommandKind kind, Direction direction = Direction.High)
        { Slot = slot; Kind = kind; Direction = direction; }
    }

    public readonly struct CombatEvent
    {
        public readonly int Tick, Actor, Target, AttackId;
        public readonly CombatEventKind Kind;
        public readonly Direction Direction;
        public readonly string Reason;
        public CombatEvent(int tick, CombatEventKind kind, int actor, int target, int attackId,
            Direction direction, string reason = "")
        { Tick = tick; Kind = kind; Actor = actor; Target = target; AttackId = attackId; Direction = direction; Reason = reason; }
    }

    [Serializable]
    public sealed class CombatConfig
    {
        public const int TickRate = 60;
        public const int StaminaScale = 1000;
        public int MaxHealth = 100, MaxStamina = 100, Damage = 20;
        public int AttackCost = 12, BlockCost = 20, PerfectBlockCost = 3, FeintCost = 6;
        public int PreparationTicks = 45, WindupTicks = 18, ActiveTicks = 4, RecoveryTicks = 24;
        public int GuardSwitchTicks = 4, PerfectWindowTicks = 9, PerfectRearmTicks = 18;
        public int ParriedTicks = 18, CounterWindowTicks = 24, CounterWindupTicks = 12;
        public int FeintRecoveryTicks = 6, HitStunTicks = 12, GuardBreakTicks = 36;
        public int RegenDelayTicks = 36, RegenPerSecond = 16, InputBufferTicks = 6;

        public CombatConfig Copy() => (CombatConfig)MemberwiseClone();
        public void Validate()
        {
            if (MaxHealth <= 0 || MaxStamina <= 0 || Damage <= 0 || AttackCost <= 0 || BlockCost <= 0 ||
                PerfectBlockCost <= 0 || FeintCost < 0 || PreparationTicks < 1 || WindupTicks < 1 ||
                ActiveTicks < 1 || RecoveryTicks < 1 || GuardSwitchTicks < 1 || PerfectWindowTicks < 1 ||
                PerfectRearmTicks < PerfectWindowTicks || ParriedTicks < 1 || CounterWindowTicks < 1 ||
                CounterWindupTicks < 1 || FeintRecoveryTicks < 1 || HitStunTicks < 1 || GuardBreakTicks < 1 ||
                RegenDelayTicks < 0 || RegenPerSecond < 0 || InputBufferTicks < 1)
                throw new ArgumentException("Combat timings and costs must be positive and the perfect-block cooldown must cover its window.");
        }
    }

    public readonly struct FighterSnapshot
    {
        public readonly int Slot, Tick, Health, StaminaUnits, PhaseStartedTick, PhaseDuration, AttackId;
        public readonly int GuardStartTick, GuardSwitchUntilTick, CounterUntilTick;
        public readonly FighterPhase Phase;
        public readonly Direction Direction, AttackDirection;
        public readonly bool GuardHeld, AttackHeld;
        public float Stamina => StaminaUnits / (float)CombatConfig.StaminaScale;
        public float PhaseProgress => PhaseDuration > 0
            ? Math.Min(1f, Math.Max(0f, (Tick - PhaseStartedTick) / (float)PhaseDuration)) : 0f;
        public bool GuardSwitching => Phase == FighterPhase.Guarding && Tick < GuardSwitchUntilTick;
        public bool CounterAvailable => Tick < CounterUntilTick;
        internal FighterSnapshot(int slot, int tick, FighterState state)
        {
            Slot = slot; Tick = tick; Health = state.Health; StaminaUnits = state.Stamina;
            Phase = state.Phase; Direction = state.Direction; AttackDirection = state.AttackDirection;
            PhaseStartedTick = state.PhaseStart; PhaseDuration = state.PhaseDuration; AttackId = state.AttackId;
            GuardStartTick = state.GuardStart; GuardSwitchUntilTick = state.GuardSwitchUntil;
            CounterUntilTick = state.CounterUntil; GuardHeld = state.GuardHeld; AttackHeld = state.AttackHeld;
        }
    }

    // Deliberately excludes queued input, stamina, phase progress, deadlines, and future hit ticks.
    public readonly struct PublicFighterObservation
    {
        public readonly int Health;
        public readonly FighterPhase Phase;
        public readonly Direction Direction;
        public PublicFighterObservation(int health, FighterPhase phase, Direction direction)
        { Health = health; Phase = phase; Direction = direction; }
    }

    public readonly struct PublicObservation
    {
        public readonly int ObservedTick;
        public readonly PublicFighterObservation Opponent;
        public readonly bool OwnPerfectBlock;
        public PublicObservation(int tick, PublicFighterObservation opponent, bool ownPerfectBlock = false)
        { ObservedTick = tick; Opponent = opponent; OwnPerfectBlock = ownPerfectBlock; }
    }

    public interface ICombatInputSource
    {
        void Collect(int nextTick, FighterSnapshot own, System.Collections.Generic.List<CombatCommand> output);
        void Reset();
    }

    public static class DirectionMapper
    {
        public static Direction ForDefender(Direction attack)
        {
            switch (attack)
            {
                case Direction.Left: return Direction.Right;
                case Direction.Right: return Direction.Left;
                default: return attack;
            }
        }
    }

    internal sealed class FighterState
    {
        internal int Health, Stamina, RegenRemainder, LastSpend;
        internal FighterPhase Phase;
        internal Direction Direction, AttackDirection;
        internal int PhaseStart, PhaseDuration, AttackId, WindupDuration;
        internal int GuardStart = -1000000, LastGuardEdge = -1000000, GuardSwitchUntil, CounterUntil;
        internal bool GuardHeld, AttackHeld;
        internal bool HasBuffer, BufferReleased;
        internal int BufferExpires;
        internal Direction BufferDirection;
    }
}

