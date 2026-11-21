using System;
using System.Collections.Generic;

namespace FixedDuel.Core
{
    public sealed class CombatSimulation
    {
        private readonly CombatConfig config;
        private readonly FighterState[] fighters = new FighterState[2];
        private readonly List<CombatEvent> events = new List<CombatEvent>(12);
        private int nextAttackId;
        public int Tick { get; private set; }
        public IReadOnlyList<CombatEvent> Events => events;
        public CombatConfig Settings => config.Copy();

        public CombatSimulation(CombatConfig settings)
        { settings.Validate(); config = settings.Copy(); Reset(); }

        public void Reset()
        {
            Tick = 0; nextAttackId = 0; events.Clear();
            for (int i = 0; i < 2; i++)
                fighters[i] = new FighterState { Health = config.MaxHealth,
                    Stamina = config.MaxStamina * CombatConfig.StaminaScale, Phase = FighterPhase.Ready,
                    Direction = Direction.High, AttackDirection = Direction.High, LastSpend = -config.RegenDelayTicks };
        }

        public FighterSnapshot GetFighter(int slot)
        { CheckSlot(slot); return new FighterSnapshot(slot, Tick, fighters[slot]); }

        public PublicObservation ObserveFor(int slot)
        {
            CheckSlot(slot);
            FighterState other = fighters[1 - slot];
            bool perfect = false;
            for (int i = 0; i < events.Count; i++)
                if (events[i].Kind == CombatEventKind.PerfectBlock && events[i].Target == slot) perfect = true;
            Direction visible = other.Phase == FighterPhase.Windup || other.Phase == FighterPhase.Active
                ? other.AttackDirection : other.Direction;
            return new PublicObservation(Tick, new PublicFighterObservation(other.Health, other.Phase, visible), perfect);
        }

        public void FlushInput()
        {
            events.Clear();
            for (int i = 0; i < 2; i++)
            {
                FighterState f = fighters[i];
                f.HasBuffer = false; f.AttackHeld = false; f.GuardHeld = false;
                f.GuardStart = -1000000; f.CounterUntil = 0;
                if (f.Phase == FighterPhase.Guarding) Enter(f, FighterPhase.Ready, 0);
                if (f.Phase == FighterPhase.Preparing) Enter(f, FighterPhase.Recovery, config.FeintRecoveryTicks);
            }
        }

        public void Step(IReadOnlyList<CombatCommand> commands)
        {
            Tick++; events.Clear();
            bool[] strikes = new bool[2];
            for (int slot = 0; slot < 2; slot++) Advance(slot, strikes);

            // Releases retain event order (a quick press+release can be one Tick). Simultaneous
            // guard and new attack, and feint and release, use explicit per-slot priorities.
            for (int slot = 0; slot < 2; slot++)
            {
                bool hasGuardPress = false;
                for (int i = 0; commands != null && i < commands.Count; i++)
                    if (commands[i].Slot == slot)
                    { hasGuardPress |= commands[i].Kind == CommandKind.GuardPressed; }
                // Direction sampled in this input update must be established before committing an attack.
                for (int i = 0; commands != null && i < commands.Count; i++)
                    if (commands[i].Slot == slot && commands[i].Kind == CommandKind.SetDirection) Handle(commands[i]);
                // Try cancellation first; an unaffordable feint must not swallow an attack release.
                bool cancelled = false;
                for (int i = 0; commands != null && i < commands.Count; i++)
                    if (commands[i].Slot == slot && commands[i].Kind == CommandKind.FeintCancel)
                    {
                        FighterPhase before = fighters[slot].Phase;
                        Handle(commands[i]);
                        cancelled |= before == FighterPhase.Preparing && fighters[slot].Phase == FighterPhase.Recovery;
                    }
                for (int i = 0; commands != null && i < commands.Count; i++)
                {
                    CombatCommand c = commands[i];
                    if (c.Slot != slot) continue;
                    if (c.Kind == CommandKind.AttackPressed && hasGuardPress) continue;
                    if (c.Kind == CommandKind.FeintCancel || c.Kind == CommandKind.SetDirection) continue;
                    if (c.Kind == CommandKind.AttackReleased && cancelled) continue;
                    Handle(c);
                }
                ConsumeBuffer(slot);
            }

            FighterSnapshot first = GetFighter(0), second = GetFighter(1);
            Resolution a = strikes[0] ? Resolve(first, second) : default;
            Resolution b = strikes[1] ? Resolve(second, first) : default;
            // Both resolutions use the same pre-hit snapshot, then commit together.
            if (strikes[0]) Apply(0, 1, a);
            if (strikes[1]) Apply(1, 0, b);
            for (int i = 0; i < 2; i++)
            {
                if (fighters[i].Health <= 0) { fighters[i].Health = 0; Enter(fighters[i], FighterPhase.Defeated, 0); }
                Regenerate(fighters[i]);
            }
        }

        private void Advance(int slot, bool[] strikes)
        {
            FighterState f = fighters[slot];
            if (f.PhaseDuration <= 0 || Tick - f.PhaseStart < f.PhaseDuration) return;
            switch (f.Phase)
            {
                case FighterPhase.Preparing: Commit(slot); break;
                case FighterPhase.Windup:
                    Enter(f, FighterPhase.Active, config.ActiveTicks); strikes[slot] = true; break;
                case FighterPhase.Active: Enter(f, FighterPhase.Recovery, config.RecoveryTicks); break;
                case FighterPhase.Recovery:
                case FighterPhase.Parried:
                case FighterPhase.HitStun:
                case FighterPhase.GuardBroken:
                    Enter(f, FighterPhase.Ready, 0);
                    // Holding guard after a stun can restore ordinary guard, never a fresh perfect edge.
                    if (f.GuardHeld) Enter(f, FighterPhase.Guarding, 0);
                    break;
            }
        }

        private void Handle(CombatCommand c)
        {
            if (c.Slot < 0 || c.Slot > 1) return;
            FighterState f = fighters[c.Slot];
            if (f.Phase == FighterPhase.Defeated) return;
            switch (c.Kind)
            {
                case CommandKind.SetDirection:
                    if (!Enum.IsDefined(typeof(Direction), c.Direction)) return;
                    if (f.Phase != FighterPhase.Ready && f.Phase != FighterPhase.Preparing && f.Phase != FighterPhase.Guarding) return;
                    if (f.Direction != c.Direction)
                    {
                        f.Direction = c.Direction;
                        if (f.Phase == FighterPhase.Guarding) f.GuardSwitchUntil = Tick + config.GuardSwitchTicks;
                    }
                    break;
                case CommandKind.GuardPressed:
                    if (f.GuardHeld) return;
                    f.GuardHeld = true;
                    if (f.Phase == FighterPhase.Ready || f.Phase == FighterPhase.Guarding)
                    {
                        Enter(f, FighterPhase.Guarding, 0);
                        if (Tick - f.LastGuardEdge >= config.PerfectRearmTicks)
                        { f.GuardStart = Tick; f.LastGuardEdge = Tick; }
                        else f.GuardStart = -1000000;
                        f.HasBuffer = false;
                    }
                    break;
                case CommandKind.GuardReleased:
                    f.GuardHeld = false;
                    if (f.Phase == FighterPhase.Guarding) Enter(f, FighterPhase.Ready, 0);
                    break;
                case CommandKind.AttackPressed:
                    if (f.AttackHeld) return;
                    f.AttackHeld = true;
                    if (f.Phase == FighterPhase.Ready && !f.GuardHeld) Prepare(c.Slot);
                    else if (f.Phase == FighterPhase.Recovery && !f.GuardHeld && !f.HasBuffer)
                    {
                        f.HasBuffer = true; f.BufferReleased = false; f.BufferDirection = c.Direction;
                        f.BufferExpires = Tick + config.InputBufferTicks;
                    }
                    else Reject(c.Slot, "Action unavailable");
                    break;
                case CommandKind.AttackReleased:
                    f.AttackHeld = false;
                    if (f.HasBuffer) f.BufferReleased = true;
                    if (f.Phase == FighterPhase.Preparing) Commit(c.Slot);
                    break;
                case CommandKind.FeintCancel:
                    if (f.Phase != FighterPhase.Preparing || !Spend(f, config.FeintCost))
                    { Reject(c.Slot, "Feint unavailable"); break; }
                    f.AttackHeld = false; f.HasBuffer = false;
                    Enter(f, FighterPhase.Recovery, config.FeintRecoveryTicks);
                    Add(CombatEventKind.Feint, c.Slot, 1 - c.Slot, f);
                    break;
            }
        }

        private void Prepare(int slot)
        {
            FighterState f = fighters[slot];
            if (!Spend(f, config.AttackCost)) { Reject(slot, "Not enough stamina"); return; }
            f.AttackId = ++nextAttackId;
            f.WindupDuration = Tick < f.CounterUntil ? config.CounterWindupTicks : config.WindupTicks;
            f.CounterUntil = 0;
            Enter(f, FighterPhase.Preparing, config.PreparationTicks);
            Add(CombatEventKind.AttackPrepared, slot, 1 - slot, f);
        }

        private void Commit(int slot)
        {
            FighterState f = fighters[slot]; f.AttackDirection = f.Direction;
            Enter(f, FighterPhase.Windup, f.WindupDuration);
            Add(CombatEventKind.AttackCommitted, slot, 1 - slot, f);
        }

        private void ConsumeBuffer(int slot)
        {
            FighterState f = fighters[slot];
            if (!f.HasBuffer) return;
            if (Tick > f.BufferExpires) { f.HasBuffer = false; return; }
            if (f.Phase != FighterPhase.Ready || f.GuardHeld) return;
            bool released = f.BufferReleased; f.Direction = f.BufferDirection; f.HasBuffer = false;
            Prepare(slot);
            if (released && f.Phase == FighterPhase.Preparing) { f.AttackHeld = false; Commit(slot); }
        }

        private readonly struct Resolution
        {
            internal readonly CombatEventKind Kind;
            internal readonly int Cost;
            internal readonly bool Exhausted;
            internal Resolution(CombatEventKind kind, int cost = 0, bool exhausted = false)
            { Kind = kind; Cost = cost; Exhausted = exhausted; }
        }

        private Resolution Resolve(FighterSnapshot attacker, FighterSnapshot defender)
        {
            bool canGuard = defender.Phase == FighterPhase.Guarding && defender.GuardHeld && !defender.GuardSwitching &&
                DirectionMapper.ForDefender(attacker.AttackDirection) == defender.Direction;
            if (!canGuard) return new Resolution(CombatEventKind.Hit);
            int age = Tick - defender.GuardStartTick;
            bool perfect = age >= 0 && age < config.PerfectWindowTicks;
            int cost = perfect ? config.PerfectBlockCost : config.BlockCost;
            if (defender.StaminaUnits < cost * CombatConfig.StaminaScale)
                return new Resolution(CombatEventKind.GuardBreak);
            return new Resolution(perfect ? CombatEventKind.PerfectBlock : CombatEventKind.Block,
                cost, defender.StaminaUnits == cost * CombatConfig.StaminaScale);
        }

        private void Apply(int actor, int target, Resolution r)
        {
            FighterState a = fighters[actor], d = fighters[target];
            Add(r.Kind, actor, target, a);
            if (r.Kind == CombatEventKind.Hit || r.Kind == CombatEventKind.GuardBreak)
            {
                d.Health -= config.Damage; d.HasBuffer = false; d.CounterUntil = 0;
                d.AttackHeld = false;
                if (r.Kind == CombatEventKind.GuardBreak)
                { d.Stamina = 0; d.LastSpend = Tick; d.GuardHeld = false; Enter(d, FighterPhase.GuardBroken, config.GuardBreakTicks); }
                else Enter(d, FighterPhase.HitStun, config.HitStunTicks);
            }
            else
            {
                Spend(d, r.Cost);
                if (r.Kind == CombatEventKind.PerfectBlock)
                {
                    a.HasBuffer = false; a.AttackHeld = false;
                    Enter(a, FighterPhase.Parried, config.ParriedTicks);
                    d.CounterUntil = Tick + config.CounterWindowTicks;
                }
                if (r.Exhausted)
                { d.GuardHeld = false; Enter(d, FighterPhase.GuardBroken, config.GuardBreakTicks); }
            }
        }

        private bool Spend(FighterState f, int cost)
        {
            int units = cost * CombatConfig.StaminaScale;
            if (f.Stamina < units) return false;
            f.Stamina -= units; f.LastSpend = Tick; return true;
        }

        private void Regenerate(FighterState f)
        {
            if (f.Phase != FighterPhase.Ready || Tick - f.LastSpend < config.RegenDelayTicks) return;
            int total = config.RegenPerSecond * CombatConfig.StaminaScale + f.RegenRemainder;
            f.Stamina = Math.Min(config.MaxStamina * CombatConfig.StaminaScale, f.Stamina + total / CombatConfig.TickRate);
            f.RegenRemainder = total % CombatConfig.TickRate;
        }

        private void Enter(FighterState f, FighterPhase phase, int duration)
        { f.Phase = phase; f.PhaseStart = Tick; f.PhaseDuration = duration; }
        private void Add(CombatEventKind kind, int actor, int target, FighterState f)
        { events.Add(new CombatEvent(Tick, kind, actor, target, f.AttackId, f.AttackDirection)); }
        private void Reject(int slot, string reason)
        { events.Add(new CombatEvent(Tick, CombatEventKind.Rejected, slot, 1 - slot, fighters[slot].AttackId, fighters[slot].Direction, reason)); }
        private static void CheckSlot(int slot)
        { if (slot < 0 || slot > 1) throw new ArgumentOutOfRangeException(nameof(slot)); }
    }
}
