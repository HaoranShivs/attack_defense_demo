using System;
using System.Collections.Generic;
using System.Linq;
using FixedDuel.Core;
using FixedDuel.AI;

namespace FixedDuel.Tests
{
    public readonly struct RegressionCase
    {
        public readonly string Name;
        public readonly Action Run;
        public RegressionCase(string name, Action run) { Name = name; Run = run; }
    }

    public static class RegressionSuite
    {
        private static CombatCommand C(int slot, CommandKind kind, Direction dir = Direction.High) => new CombatCommand(slot, kind, dir);
        private static void Equal<T>(T expected, T actual, string message = "")
        { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{message}: expected {expected}, got {actual}"); }
        private static void True(bool value, string message)
        { if (!value) throw new Exception(message); }
        private static void To(CombatSimulation sim, int tick)
        { while (sim.Tick < tick) sim.Step(Array.Empty<CombatCommand>()); }
        private static CombatSimulation Attack(Direction dir = Direction.High, CombatConfig config = null)
        {
            var sim = new CombatSimulation(config ?? new CombatConfig());
            sim.Step(new[] { C(0, CommandKind.SetDirection, dir), C(0, CommandKind.AttackPressed), C(0, CommandKind.AttackReleased) });
            return sim;
        }
        public static IEnumerable<RegressionCase> Cases()
        {
            yield return new RegressionCase("Directions mirror in both perspectives", () =>
            {
                Equal(Direction.Right, DirectionMapper.ForDefender(Direction.Left));
                Equal(Direction.Left, DirectionMapper.ForDefender(Direction.Right));
                Equal(Direction.High, DirectionMapper.ForDefender(Direction.High));
                Equal(Direction.Center, DirectionMapper.ForDefender(Direction.Center));
                foreach (Direction d in Enum.GetValues(typeof(Direction))) Equal(d, DirectionMapper.ForDefender(DirectionMapper.ForDefender(d)));
            });
            yield return new RegressionCase("All four attacks commit once after full windup", () =>
            {
                foreach (Direction d in Enum.GetValues(typeof(Direction)))
                {
                    var sim = Attack(d); Equal(FighterPhase.Windup, sim.GetFighter(0).Phase);
                    To(sim, 18); Equal(100, sim.GetFighter(1).Health);
                    To(sim, 19); Equal(80, sim.GetFighter(1).Health);
                    To(sim, 46); Equal(80, sim.GetFighter(1).Health);
                }
            });
            yield return new RegressionCase("Correct mirrored guard blocks every direction", () =>
            {
                foreach (Direction d in Enum.GetValues(typeof(Direction)))
                {
                    var sim = Attack(d);
                    sim.Step(new[] { C(1, CommandKind.SetDirection, DirectionMapper.ForDefender(d)), C(1, CommandKind.GuardPressed) });
                    To(sim, 19); Equal(100, sim.GetFighter(1).Health); Equal(80f, sim.GetFighter(1).Stamina);
                    True(sim.Events.Any(e => e.Kind == CombatEventKind.Block), "Missing ordinary block");
                }
            });
            yield return new RegressionCase("Wrong direction cannot block", () =>
            {
                var sim = Attack(Direction.Left);
                sim.Step(new[] { C(1, CommandKind.SetDirection, Direction.Left), C(1, CommandKind.GuardPressed) });
                To(sim, 19); Equal(80, sim.GetFighter(1).Health); Equal(100f, sim.GetFighter(1).Stamina);
            });
            yield return new RegressionCase("Perfect block starts at the inclusive earliest tick", () =>
            {
                var sim = Attack(); To(sim, 10); sim.Step(new[] { C(1, CommandKind.GuardPressed) });
                To(sim, 19); Equal(97f, sim.GetFighter(1).Stamina);
                Equal(FighterPhase.Parried, sim.GetFighter(0).Phase); True(sim.GetFighter(1).CounterAvailable, "No counter window");
            });
            yield return new RegressionCase("One tick before perfect window is ordinary guard", () =>
            {
                var sim = Attack(); To(sim, 9); sim.Step(new[] { C(1, CommandKind.GuardPressed) });
                To(sim, 19); Equal(80f, sim.GetFighter(1).Stamina);
            });
            yield return new RegressionCase("Guard on the impact tick can be perfect", () =>
            {
                var sim = Attack(); To(sim, 18); sim.Step(new[] { C(1, CommandKind.GuardPressed) });
                Equal(100, sim.GetFighter(1).Health); Equal(97f, sim.GetFighter(1).Stamina);
            });
            yield return new RegressionCase("Held guard never refreshes its perfect edge", () =>
            {
                var sim = new CombatSimulation(new CombatConfig()); sim.Step(new[] { C(1, CommandKind.GuardPressed) });
                To(sim, 20); sim.Step(new[] { C(0, CommandKind.AttackPressed), C(0, CommandKind.AttackReleased) });
                To(sim, 39); Equal(80f, sim.GetFighter(1).Stamina);
            });
            yield return new RegressionCase("Rapid re-press respects perfect rearm cooldown", () =>
            {
                var sim = Attack(); To(sim, 4); sim.Step(new[] { C(1, CommandKind.GuardPressed) });
                sim.Step(new[] { C(1, CommandKind.GuardReleased) }); To(sim, 16);
                sim.Step(new[] { C(1, CommandKind.GuardPressed) }); To(sim, 19); Equal(80f, sim.GetFighter(1).Stamina);
            });
            yield return new RegressionCase("Guard switching exposes its four-tick gap", () =>
            {
                var sim = Attack(Direction.Left); sim.Step(new[] { C(1, CommandKind.GuardPressed) });
                To(sim, 17); sim.Step(new[] { C(1, CommandKind.SetDirection, Direction.Right) });
                To(sim, 19); Equal(80, sim.GetFighter(1).Health);
            });
            yield return new RegressionCase("Repeated direction does not restart switch delay", () =>
            {
                var sim = Attack(Direction.Left); sim.Step(new[] { C(1, CommandKind.GuardPressed) });
                To(sim, 14);
                for (int i = 0; i < 5; i++) sim.Step(new[] { C(1, CommandKind.SetDirection, Direction.Right) });
                Equal(100, sim.GetFighter(1).Health); Equal(80f, sim.GetFighter(1).Stamina);
            });
            yield return new RegressionCase("Insufficient stamina rejects attack before preparing", () =>
            {
                var sim = Attack(config: new CombatConfig { MaxStamina = 10 });
                Equal(FighterPhase.Ready, sim.GetFighter(0).Phase); Equal(100, sim.GetFighter(1).Health);
                True(sim.Events.Any(e => e.Kind == CombatEventKind.Rejected), "Expected rejection");
            });
            yield return new RegressionCase("Insufficient normal block stamina causes damage and guard break", () =>
            {
                var sim = Attack(config: new CombatConfig { MaxStamina = 15 });
                sim.Step(new[] { C(1, CommandKind.GuardPressed) }); To(sim, 19);
                Equal(80, sim.GetFighter(1).Health); Equal(0f, sim.GetFighter(1).Stamina); Equal(FighterPhase.GuardBroken, sim.GetFighter(1).Phase);
            });
            yield return new RegressionCase("Exactly depleted block protects current hit then breaks", () =>
            {
                var sim = Attack(config: new CombatConfig { MaxStamina = 20 });
                sim.Step(new[] { C(1, CommandKind.GuardPressed) }); To(sim, 19);
                Equal(100, sim.GetFighter(1).Health); Equal(0f, sim.GetFighter(1).Stamina); Equal(FighterPhase.GuardBroken, sim.GetFighter(1).Phase);
            });
            yield return new RegressionCase("Regeneration preserves fractional stamina", () =>
            {
                var sim = new CombatSimulation(new CombatConfig { MaxStamina = 1000, AttackCost = 100, FeintCost = 0, FeintRecoveryTicks = 1, RegenDelayTicks = 0 });
                sim.Step(new[] { C(0, CommandKind.AttackPressed) }); sim.Step(new[] { C(0, CommandKind.FeintCancel) });
                To(sim, 62); Equal(916f, sim.GetFighter(0).Stamina);
            });
            yield return new RegressionCase("Simultaneous strikes trade independently of player order", () =>
            {
                var sim = new CombatSimulation(new CombatConfig());
                sim.Step(new[] { C(1, CommandKind.AttackPressed), C(1, CommandKind.AttackReleased), C(0, CommandKind.AttackPressed), C(0, CommandKind.AttackReleased) });
                To(sim, 19); Equal(80, sim.GetFighter(0).Health); Equal(80, sim.GetFighter(1).Health);
                Equal(2, sim.Events.Count(e => e.Kind == CombatEventKind.Hit));
            });
            yield return new RegressionCase("Simultaneous lethal blows are a draw", () =>
            {
                var sim = new CombatSimulation(new CombatConfig { MaxHealth = 20 });
                sim.Step(new[] { C(0, CommandKind.AttackPressed), C(0, CommandKind.AttackReleased), C(1, CommandKind.AttackPressed), C(1, CommandKind.AttackReleased) });
                To(sim, 19); Equal(RoundOutcome.Draw, MatchRules.Evaluate(sim.GetFighter(0), sim.GetFighter(1), false));
            });
            yield return new RegressionCase("Earlier hit interrupts a later committed attack", () =>
            {
                var sim = Attack(); To(sim, 5);
                sim.Step(new[] { C(1, CommandKind.AttackPressed), C(1, CommandKind.AttackReleased) });
                To(sim, 24); Equal(100, sim.GetFighter(0).Health); Equal(80, sim.GetFighter(1).Health);
            });
            yield return new RegressionCase("Feint consumes cost and never refunds preparation", () =>
            {
                var sim = new CombatSimulation(new CombatConfig());
                sim.Step(new[] { C(0, CommandKind.AttackPressed) });
                sim.Step(new[] { C(0, CommandKind.AttackReleased), C(0, CommandKind.FeintCancel) });
                Equal(FighterPhase.Recovery, sim.GetFighter(0).Phase); Equal(82f, sim.GetFighter(0).Stamina);
                To(sim, 30); Equal(100, sim.GetFighter(1).Health);
            });
            yield return new RegressionCase("Unaffordable feint does not swallow release", () =>
            {
                var sim = new CombatSimulation(new CombatConfig { MaxStamina = 12 });
                sim.Step(new[] { C(0, CommandKind.AttackPressed) });
                sim.Step(new[] { C(0, CommandKind.AttackReleased), C(0, CommandKind.FeintCancel) });
                Equal(FighterPhase.Windup, sim.GetFighter(0).Phase);
            });
            yield return new RegressionCase("Committed attack cannot feint or change direction", () =>
            {
                var sim = Attack(Direction.Left);
                sim.Step(new[] { C(0, CommandKind.FeintCancel), C(0, CommandKind.SetDirection, Direction.Right) });
                Equal(FighterPhase.Windup, sim.GetFighter(0).Phase); Equal(Direction.Left, sim.GetFighter(0).AttackDirection);
            });
            yield return new RegressionCase("Guard beats a simultaneous new attack request", () =>
            {
                var sim = new CombatSimulation(new CombatConfig());
                sim.Step(new[] { C(0, CommandKind.AttackPressed), C(0, CommandKind.GuardPressed) });
                Equal(FighterPhase.Guarding, sim.GetFighter(0).Phase); Equal(100f, sim.GetFighter(0).Stamina);
            });
            yield return new RegressionCase("Counter uses shared shortened windup once", () =>
            {
                var sim = Attack(); To(sim, 10); sim.Step(new[] { C(1, CommandKind.GuardPressed) }); To(sim, 19);
                sim.Step(new[] { C(1, CommandKind.GuardReleased), C(1, CommandKind.AttackPressed), C(1, CommandKind.AttackReleased) });
                Equal(12, sim.GetFighter(1).PhaseDuration); True(!sim.GetFighter(1).CounterAvailable, "Counter must be consumed");
                To(sim, 31); Equal(100, sim.GetFighter(0).Health); To(sim, 32); Equal(80, sim.GetFighter(0).Health);
            });
            yield return new RegressionCase("Buffered short tap retains release and full windup", () =>
            {
                var sim = Attack(); To(sim, 44);
                sim.Step(new[] { C(0, CommandKind.AttackPressed), C(0, CommandKind.AttackReleased) });
                To(sim, 47); Equal(FighterPhase.Windup, sim.GetFighter(0).Phase); Equal(18, sim.GetFighter(0).PhaseDuration);
            });
            yield return new RegressionCase("Expired buffered input never fires", () =>
            {
                var sim = Attack(); To(sim, 25);
                sim.Step(new[] { C(0, CommandKind.AttackPressed), C(0, CommandKind.AttackReleased) });
                To(sim, 50); Equal(FighterPhase.Ready, sim.GetFighter(0).Phase); Equal(1, sim.GetFighter(0).AttackId);
            });
            yield return new RegressionCase("Pause flush removes preparing and buffered inputs", () =>
            {
                var sim = new CombatSimulation(new CombatConfig()); sim.Step(new[] { C(0, CommandKind.AttackPressed), C(1, CommandKind.GuardPressed) });
                int tick = sim.Tick; sim.FlushInput(); Equal(tick, sim.Tick);
                To(sim, 60); Equal(100, sim.GetFighter(1).Health); Equal(FighterPhase.Ready, sim.GetFighter(1).Phase);
            });
            yield return new RegressionCase("Three rounds and drawn replay score correctly", () =>
            {
                var score = new MatchScore(); score.Record(RoundOutcome.Draw); Equal(1, score.RoundNumber);
                score.Record(RoundOutcome.PlayerOne); score.Record(RoundOutcome.PlayerTwo);
                Equal(3, score.RoundNumber); True(!score.Finished, "Match ended too soon");
                score.Record(RoundOutcome.PlayerOne); True(score.Finished, "Two wins should finish the match");
                score.Reset(); Equal(0, score.First); Equal(0, score.Second);
            });
            yield return new RegressionCase("Timeout resolves after current tick damage", () =>
            {
                var sim = Attack(); To(sim, 18); Equal(RoundOutcome.Undecided, MatchRules.Evaluate(sim.GetFighter(0), sim.GetFighter(1), false));
                sim.Step(Array.Empty<CombatCommand>()); Equal(RoundOutcome.PlayerOne, MatchRules.Evaluate(sim.GetFighter(0), sim.GetFighter(1), true));
            });
            yield return new RegressionCase("AI cannot react before delayed observation matures", () =>
            {
                var ai = new AiInputSource(1, new AiConfig { DecisionIntervalTicks = 1, JitterTicks = 0, DefenseChance = 1, CorrectDirectionChance = 1 });
                var sim = new CombatSimulation(new CombatConfig()); var commands = new List<CombatCommand>();
                ai.Publish(new PublicObservation(10, new PublicFighterObservation(100, FighterPhase.Windup, Direction.Left)));
                for (int tick = 11; tick < 22; tick++) { commands.Clear(); ai.Collect(tick, sim.GetFighter(1), commands); Equal(0, commands.Count); }
                ai.Collect(22, sim.GetFighter(1), commands);
                True(commands.Any(c => c.Kind == CommandKind.GuardPressed), "Expected delayed guard");
                Equal(Direction.Right, commands.First(c => c.Kind == CommandKind.SetDirection).Direction);
            });
            yield return new RegressionCase("AI cannot see newer direction during delay", () =>
            {
                var ai = new AiInputSource(1, new AiConfig { DecisionIntervalTicks = 1, JitterTicks = 0, DefenseChance = 1, CorrectDirectionChance = 1 });
                var sim = new CombatSimulation(new CombatConfig()); var commands = new List<CombatCommand>();
                ai.Publish(new PublicObservation(10, new PublicFighterObservation(100, FighterPhase.Windup, Direction.Left)));
                ai.Publish(new PublicObservation(11, new PublicFighterObservation(100, FighterPhase.Windup, Direction.Right)));
                ai.Collect(22, sim.GetFighter(1), commands);
                Equal(Direction.Right, commands.First(c => c.Kind == CommandKind.SetDirection).Direction);
                Equal(10, ai.LatestObservedTick);
            });
            yield return new RegressionCase("AI reaction traces respect minimum delay over a full fight", () =>
            {
                var sim = new CombatSimulation(new CombatConfig()); var ai = new AiInputSource(1, new AiConfig());
                int count = 0;
                ai.DecisionSubmitted += trace => { count++; True(trace.SubmittedTick >= trace.EligibleTick, "AI submitted before eligible tick"); };
                ai.Publish(sim.ObserveFor(1));
                var commands = new List<CombatCommand>();
                for (int i = 0; i < 600; i++)
                {
                    commands.Clear(); ai.Collect(sim.Tick + 1, sim.GetFighter(1), commands); sim.Step(commands); ai.Publish(sim.ObserveFor(1));
                }
                True(count > 10, "AI never engaged"); True(sim.GetFighter(0).Health < 100, "AI never landed a strike");
            });
            yield return new RegressionCase("AI reset clears observation and scheduled commands", () =>
            {
                var sim = new CombatSimulation(new CombatConfig()); var ai = new AiInputSource(1, new AiConfig());
                var commands = new List<CombatCommand>(); ai.Publish(sim.ObserveFor(1)); ai.Collect(15, sim.GetFighter(1), commands);
                ai.Reset(); commands.Clear(); ai.Collect(100, sim.GetFighter(1), commands);
                Equal(0, commands.Count); Equal(0, ai.PendingCount); Equal(-1, ai.LatestObservedTick);
            });
            yield return new RegressionCase("Fixed AI seed reproduces decisions", () =>
            {
                Func<string> run = () =>
                {
                    var sim = new CombatSimulation(new CombatConfig()); var ai = new AiInputSource(1, new AiConfig());
                    var commands = new List<CombatCommand>(); var log = new System.Text.StringBuilder(); ai.Publish(sim.ObserveFor(1));
                    for (int i = 0; i < 300; i++)
                    {
                        commands.Clear(); ai.Collect(sim.Tick + 1, sim.GetFighter(1), commands);
                        foreach (var command in commands) log.Append($"{sim.Tick}:{command.Kind}:{command.Direction};");
                        sim.Step(commands); ai.Publish(sim.ObserveFor(1));
                    }
                    return log.ToString();
                };
                Equal(run(), run());
            });
            yield return new RegressionCase("Exchanging player slots preserves parry results", () =>
            {
                var left = new CombatSimulation(new CombatConfig()); var right = new CombatSimulation(new CombatConfig());
                for (int tick = 1; tick <= 40; tick++)
                {
                    var commands = tick == 1 ? new[] { C(0, CommandKind.SetDirection, Direction.Left), C(0, CommandKind.AttackPressed), C(0, CommandKind.AttackReleased) }
                        : tick == 11 ? new[] { C(1, CommandKind.SetDirection, Direction.Right), C(1, CommandKind.GuardPressed) } : Array.Empty<CombatCommand>();
                    left.Step(commands); right.Step(commands.Select(c => C(1 - c.Slot, c.Kind, c.Direction)).ToArray());
                    for (int i = 0; i < 2; i++)
                    {
                        Equal(left.GetFighter(i).Phase, right.GetFighter(1 - i).Phase);
                        Equal(left.GetFighter(i).Health, right.GetFighter(1 - i).Health);
                        Equal(left.GetFighter(i).StaminaUnits, right.GetFighter(1 - i).StaminaUnits);
                    }
                }
            });
            yield return new RegressionCase("Direction sampled after release callback still precedes commit", () =>
            {
                var sim = new CombatSimulation(new CombatConfig());
                sim.Step(new[] { C(0, CommandKind.AttackPressed), C(0, CommandKind.AttackReleased), C(0, CommandKind.SetDirection, Direction.Right) });
                Equal(Direction.Right, sim.GetFighter(0).AttackDirection);
            });
            yield return new RegressionCase("Buffered attack retains intended direction during recovery", () =>
            {
                var sim = Attack(); To(sim, 44);
                sim.Step(new[] { C(0, CommandKind.SetDirection, Direction.Left), C(0, CommandKind.AttackPressed, Direction.Left), C(0, CommandKind.AttackReleased) });
                To(sim, 47); Equal(Direction.Left, sim.GetFighter(0).AttackDirection);
            });
        }
    }
}

