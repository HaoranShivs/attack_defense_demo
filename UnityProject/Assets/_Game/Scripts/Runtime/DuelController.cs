using System;
using System.Collections.Generic;
using System.Linq;
using FixedDuel.Core;
using FixedDuel.AI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FixedDuel.Runtime
{
    public sealed class DuelController : MonoBehaviour
    {
        public DuelSettings settings;
        public InputActionAsset controls;
        public GameObject humanRigPrefab;
        public DuelSettings Settings => settings;
        public CombatSimulation Simulation { get; private set; }
        public MatchScore Score { get; } = new MatchScore();
        public HumanInputSource[] Humans { get; } = new HumanInputSource[2];
        public bool[] Ready { get; } = new bool[2];
        public DemoMode Mode { get; private set; } = DemoMode.PvE;
        public MatchPhase Phase { get; private set; } = MatchPhase.ModeSelect;
        public string Status { get; private set; } = "选择对战模式";
        public string LastEvent { get; private set; } = "";
        public string AiTrace { get; private set; } = "";
        public float CountdownRemaining { get; private set; }
        public float RoundRemaining => Mathf.Max(0, roundTicks - Simulation.Tick) / (float)CombatConfig.TickRate;
        public AiInputSource Computer { get; private set; }
        public DuelWorld World { get; private set; }
        public DuelUi Interface { get; private set; }
        private readonly List<CombatCommand> commands = new List<CombatCommand>(24);
        private PlayerInputManager inputManager;
        private MatchPhase pausedPhase;
        private double accumulated;
        private int roundTicks;
        private bool ownsSettings;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
            if (settings == null) { settings = ScriptableObject.CreateInstance<DuelSettings>(); ownsSettings = true; }
            Simulation = new CombatSimulation(settings.combat);
            roundTicks = settings.roundSeconds * CombatConfig.TickRate;
            if (controls == null) controls = Resources.Load<InputActionAsset>("DuelControls");
            if (controls == null) throw new InvalidOperationException("DuelControls input asset is missing. Run Fixed Duel > Prepare Project in the editor.");
            if (humanRigPrefab == null) throw new InvalidOperationException("HumanPlayerRig prefab is missing. Run Fixed Duel > Prepare Project.");
            inputManager = gameObject.AddComponent<PlayerInputManager>();
            inputManager.joinBehavior = PlayerJoinBehavior.JoinPlayersManually;
            inputManager.notificationBehavior = PlayerNotifications.InvokeCSharpEvents;
            inputManager.playerPrefab = humanRigPrefab; inputManager.splitScreen = false;
            inputManager.DisableJoining();
            World = new DuelWorld(transform);
            Interface = new DuelUi(this);
            UpdateLayout();
        }

        private void Update()
        {
            PollLobbyDevices();
            if (Phase == MatchPhase.Countdown)
            {
                CountdownRemaining -= Time.unscaledDeltaTime;
                if (CountdownRemaining <= 0) BeginFighting();
            }
            if (Phase == MatchPhase.Fighting)
            {
                accumulated += Time.unscaledDeltaTime;
                int steps = 0;
                while (accumulated >= 1d / CombatConfig.TickRate && steps++ < 8 && Phase == MatchPhase.Fighting)
                {
                    accumulated -= 1d / CombatConfig.TickRate; StepCombat();
                }
            }
            World.Render(Simulation, Humans);
            Interface.Refresh();
        }

        public void SelectMode(DemoMode mode)
        {
            ClearPlayers(); Mode = mode; Phase = MatchPhase.Lobby;
            Simulation = new CombatSimulation(settings.combat); Score.Reset();
            Ready[0] = false; Ready[1] = mode == DemoMode.PvE;
            Status = mode == DemoMode.PvE ? "选择操作方式，与电脑对战" : "为两名玩家绑定设备";
            inputManager.EnableJoining(); UpdateLayout(); Interface.Rebuild();
        }

        public bool JoinMouse(InputScheme scheme, int slot)
        {
            if (Phase != MatchPhase.Lobby || (scheme != InputScheme.KeyboardMouse && scheme != InputScheme.MouseOnly)) return false;
            if (Mouse.current == null || (scheme == InputScheme.KeyboardMouse && Keyboard.current == null))
            { Status = "没有检测到所需的鼠标或键盘"; return false; }
            if (Humans.Any(h => h != null && h.Scheme != InputScheme.Gamepad))
            { Status = "鼠标已经绑定给一名玩家，请为另一人使用手柄"; return false; }
            InputDevice[] devices = scheme == InputScheme.KeyboardMouse
                ? new InputDevice[] { Keyboard.current, Mouse.current } : new InputDevice[] { Mouse.current };
            return Join(slot, scheme, devices);
        }

        public bool JoinGamepad(Gamepad pad, int slot)
        {
            if (pad == null || Humans.Any(h => h != null && h.Player.devices.Contains(pad))) return false;
            return Join(slot, InputScheme.Gamepad, new InputDevice[] { pad });
        }

        private bool Join(int slot, InputScheme scheme, InputDevice[] devices)
        {
            int limit = Mode == DemoMode.PvE ? 1 : 2;
            if (Phase != MatchPhase.Lobby || slot < 0 || slot >= limit || Humans[slot] != null) return false;
            // Never enable the authored asset directly. Each rig owns a runtime copy, including
            // the first player, so reloads cannot deserialize an asset while its native state lives.
            GameObject template = Instantiate(humanRigPrefab); template.SetActive(false);
            InputActionAsset ownedActions = Instantiate(controls);
            template.GetComponent<PlayerInput>().actions = ownedActions;
            inputManager.playerPrefab = template;
            PlayerInput player = inputManager.JoinPlayer(slot, -1, scheme.ToString(), devices);
            inputManager.playerPrefab = humanRigPrefab; Destroy(template);
            if (player == null) { Destroy(ownedActions); Status = "设备绑定失败，请重新选择"; return false; }
            player.transform.SetParent(transform); player.name = "HumanPlayerRig P" + (slot + 1);
            var source = player.GetComponent<HumanInputSource>();
            Humans[slot] = source; source.OwnedActions = ownedActions; source.Initialize(this, slot, scheme);
            source.ViewCamera = World.CreateHumanView(player.transform, slot);
            player.camera = source.ViewCamera;
            Status = "设备已绑定，请各自确认准备";
            UpdateLayout(); Interface.Rebuild(); return true;
        }

        public void Confirm(int slot)
        {
            if (slot < 0 || slot > 1 || Humans[slot] == null || !Humans[slot].Connected) return;
            if (Phase == MatchPhase.Paused) { ResumeGame(); return; }
            if (Phase != MatchPhase.Lobby && Phase != MatchPhase.RoundOver && Phase != MatchPhase.MatchOver) return;
            Ready[slot] = true;
            if (AllReady()) BeginCountdown(Phase == MatchPhase.MatchOver);
            else Interface.Refresh();
        }

        // Pointer buttons may confirm only the slot which owns the pointer.
        public void ConfirmFromPointer(int slot)
        { if (Humans[slot] != null && Humans[slot].Scheme != InputScheme.Gamepad) Confirm(slot); }

        public void BeginCountdown(bool resetMatch = false)
        {
            if (!AllReady()) return;
            if (resetMatch) Score.Reset();
            Simulation = new CombatSimulation(settings.combat);
            roundTicks = settings.roundSeconds * CombatConfig.TickRate;
            LastEvent = ""; AiTrace = ""; commands.Clear(); accumulated = 0;
            Computer = Mode == DemoMode.PvE ? new AiInputSource(1, settings.ai, settings.combat) : null;
            if (Computer != null) { Computer.DecisionSubmitted += RecordAiTrace; Computer.Publish(Simulation.ObserveFor(1)); }
            Phase = MatchPhase.Countdown; CountdownRemaining = settings.countdownSeconds;
            inputManager.DisableJoining();
            foreach (var human in Humans) if (human != null) { human.Reset(); human.SetCombatEnabled(false); }
            UpdateLayout(); Interface.Rebuild();
        }

        public void BeginFighting()
        {
            if (Phase != MatchPhase.Countdown) return;
            Phase = MatchPhase.Fighting; accumulated = 0;
            foreach (var human in Humans) if (human != null) human.SetCombatEnabled(true);
            SetCursor(); Interface.Rebuild();
        }

        private void StepCombat()
        {
            commands.Clear();
            for (int i = 0; i < 2; i++)
                if (Humans[i] != null) Humans[i].Collect(Simulation.Tick + 1, Simulation.GetFighter(i), commands);
            Computer?.Collect(Simulation.Tick + 1, Simulation.GetFighter(1), commands);
            Simulation.Step(commands);
            Computer?.Publish(Simulation.ObserveFor(1));
            foreach (CombatEvent e in Simulation.Events)
            {
                if (e.Kind == CombatEventKind.Rejected)
                { if (settings.showDebug) Debug.Log($"T{e.Tick} P{e.Actor + 1} 操作拒绝: {e.Reason}"); continue; }
                LastEvent = $"T{e.Tick} · {EventName(e.Kind)}";
                World.Feedback(e);
                HumanInputSource recipient = Humans[e.Target];
                if (e.Kind == CombatEventKind.Hit) recipient?.Vibrate(.45f);
                if (e.Kind == CombatEventKind.Block || e.Kind == CombatEventKind.PerfectBlock) recipient?.Vibrate(.2f);
                if (e.Kind == CombatEventKind.GuardBreak) recipient?.Vibrate(.75f);
            }
            RoundOutcome outcome = MatchRules.Evaluate(Simulation.GetFighter(0), Simulation.GetFighter(1), Simulation.Tick >= roundTicks);
            if (outcome != RoundOutcome.Undecided) EndRound(outcome);
        }

        private void EndRound(RoundOutcome result)
        {
            Score.Record(result); Phase = Score.Finished ? MatchPhase.MatchOver : MatchPhase.RoundOver;
            Status = result == RoundOutcome.Draw ? "平局，本回合重赛" : (result == RoundOutcome.PlayerOne ? "P1" : Mode == DemoMode.PvE ? "电脑" : "P2") + " 赢得回合";
            Ready[0] = false; Ready[1] = Mode == DemoMode.PvE; accumulated = 0;
            Computer?.Reset();
            foreach (var human in Humans) if (human != null) { human.StopHaptics(); human.SetCombatEnabled(false); }
            SetCursor(); Interface.Rebuild();
        }

        public void PauseGame(string reason)
        {
            if (Phase != MatchPhase.Fighting && Phase != MatchPhase.Countdown) return;
            pausedPhase = Phase; Phase = MatchPhase.Paused; Status = reason; accumulated = 0;
            Simulation.FlushInput(); Computer?.Reset();
            foreach (var human in Humans) if (human != null) { human.StopHaptics(); human.SetCombatEnabled(false); }
            SetCursor(); Interface.Rebuild();
        }

        public void ResumeGame()
        {
            if (Phase != MatchPhase.Paused) return;
            if (Humans.Any(h => h != null && !h.Connected)) { Status = "请先恢复断开的设备"; return; }
            Phase = pausedPhase; accumulated = 0;
            Computer?.Reset(); Computer?.Publish(Simulation.ObserveFor(1));
            foreach (var human in Humans) if (human != null) { human.Reset(); human.SetCombatEnabled(Phase == MatchPhase.Fighting); }
            SetCursor(); Interface.Rebuild();
        }

        public void HandleBack()
        {
            if (Phase == MatchPhase.Paused) ResumeGame();
            else if (Phase == MatchPhase.Countdown || Phase == MatchPhase.Fighting) PauseGame("已暂停");
            else ReturnToModes();
        }

        public void ReturnToModes()
        {
            ClearPlayers(); Computer = null; commands.Clear(); accumulated = 0;
            Score.Reset(); Simulation = new CombatSimulation(settings.combat); Phase = MatchPhase.ModeSelect;
            Status = "选择对战模式"; LastEvent = ""; AiTrace = "";
            inputManager.DisableJoining(); UpdateLayout(); Interface.Rebuild();
        }

        private bool AllReady()
        {
            int count = Mode == DemoMode.PvE ? 1 : 2;
            for (int i = 0; i < count; i++) if (Humans[i] == null || !Humans[i].Connected || !Ready[i]) return false;
            return true;
        }

        private void PollLobbyDevices()
        {
            if (Phase == MatchPhase.ModeSelect)
            {
                foreach (var pad in Gamepad.all)
                {
                    if (pad.dpad.left.wasPressedThisFrame || pad.dpad.right.wasPressedThisFrame) { Mode = Mode == DemoMode.PvE ? DemoMode.PvP : DemoMode.PvE; Interface.Refresh(); }
                    if (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame)
                    { SelectMode(Mode); JoinGamepad(pad, 0); return; }
                }
                if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
                { Mode = Mode == DemoMode.PvE ? DemoMode.PvP : DemoMode.PvE; Interface.Refresh(); }
                if (Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame)
                { SelectMode(Mode); JoinMouse(InputScheme.KeyboardMouse, 0); }
                return;
            }
            if (Phase != MatchPhase.Lobby) return;
            foreach (var pad in Gamepad.all)
            {
                if (Humans.Any(h => h != null && h.Player.devices.Contains(pad))) continue;
                if (!pad.startButton.wasPressedThisFrame && !pad.buttonSouth.wasPressedThisFrame) continue;
                for (int i = 0; i < (Mode == DemoMode.PvE ? 1 : 2); i++)
                    if (Humans[i] == null) { JoinGamepad(pad, i); break; }
            }
            if (Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame && !Humans.Any(h => h != null && h.Scheme != InputScheme.Gamepad))
                for (int i = 0; i < (Mode == DemoMode.PvE ? 1 : 2); i++)
                    if (Humans[i] == null) { JoinMouse(InputScheme.KeyboardMouse, i); break; }
        }

        private void ClearPlayers()
        {
            for (int i = 0; i < 2; i++)
            {
                HumanInputSource source = Humans[i];
                if (source != null)
                {
                    source.StopHaptics(); source.SetCombatEnabled(false);
                    if (source.ViewCamera != null) source.ViewCamera.enabled = false;
                    source.Player.DeactivateInput();
                    if (source.Player.user.valid) source.Player.user.UnpairDevices();
                    source.gameObject.SetActive(false); Destroy(source.gameObject);
                }
                Humans[i] = null; Ready[i] = false;
            }
        }

        private void UpdateLayout()
        {
            bool showFight = Phase != MatchPhase.ModeSelect && Phase != MatchPhase.Lobby;
            World.SetLayout(Mode, Humans, showFight); SetCursor();
        }
        private void SetCursor()
        {
            bool lockPointer = Phase == MatchPhase.Fighting && Humans.Any(h => h != null && h.Scheme != InputScheme.Gamepad);
            Cursor.lockState = lockPointer ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !lockPointer;
        }
        private void RecordAiTrace(AiDecisionTrace trace)
        {
            AiTrace = $"AI 观察 {trace.ObservedTick} → 就绪 {trace.EligibleTick} → 决策 {trace.DecisionTick} → 提交 {trace.SubmittedTick}";
            if (settings.showDebug) Debug.Log(AiTrace + " " + trace.Command);
        }
        private void OnApplicationFocus(bool focus) { if (!focus && !PreviewCaptureRunner.Active) PauseGame("窗口失去焦点，已暂停"); }
        private void OnApplicationPause(bool pause) { if (pause) PauseGame("应用已暂停"); }
        private void OnDestroy()
        {
            foreach (var human in Humans) if (human != null) human.StopHaptics();
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            World?.Dispose(); Interface?.Dispose();
            if (ownsSettings) Destroy(settings);
        }
        public static string EventName(CombatEventKind kind)
        {
            switch (kind)
            {
                case CombatEventKind.Hit: return "命中";
                case CombatEventKind.Block: return "格挡";
                case CombatEventKind.PerfectBlock: return "完美格挡";
                case CombatEventKind.GuardBreak: return "破防";
                case CombatEventKind.Feint: return "假动作";
                case CombatEventKind.AttackPrepared: return "准备进攻";
                case CombatEventKind.AttackCommitted: return "出招";
                default: return kind.ToString();
            }
        }
    }
}
