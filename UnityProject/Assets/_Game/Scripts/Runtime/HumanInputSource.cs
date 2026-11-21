using System;
using System.Collections.Generic;
using FixedDuel.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace FixedDuel.Runtime
{
    [RequireComponent(typeof(PlayerInput))]
    public sealed class HumanInputSource : MonoBehaviour, ICombatInputSource
    {
        private readonly List<CombatCommand> pending = new List<CombatCommand>(16);
        private PlayerInput player;
        private DuelController controller;
        private InputActionMap combat, menu, lobby;
        private InputAction direction, mouseDelta;
        private InputDevice[] requiredDevices;
        public InputActionAsset OwnedActions { get; set; }
        private bool fighting, armed, keyDirectionThisUpdate;
        private int ignoreMouseUpdates;
        private Vector2 gesture;
        private Direction selected;
        public int Slot { get; private set; }
        public InputScheme Scheme { get; private set; }
        public bool InputReady => armed;
        public PlayerInput Player => player;
        public Camera ViewCamera { get; set; }
        public bool Connected
        {
            get
            {
                if (requiredDevices == null || requiredDevices.Length == 0) return false;
                foreach (InputDevice device in requiredDevices) if (!device.added) return false;
                return true;
            }
        }
        public string DisplayName => Scheme == InputScheme.Gamepad ? "手柄" : Scheme == InputScheme.KeyboardMouse ? "键鼠" : "纯鼠标";

        public void Initialize(DuelController owner, int slot, InputScheme scheme)
        {
            controller = owner; Slot = slot; Scheme = scheme; player = GetComponent<PlayerInput>();
            requiredDevices = player.devices.ToArray();
            combat = player.actions.FindActionMap("Combat", true);
            menu = player.actions.FindActionMap("Menu", true);
            lobby = player.actions.FindActionMap("Lobby", true);
            direction = combat.FindAction("Direction", true); mouseDelta = combat.FindAction("PointerDelta", true);
            combat.FindAction("Attack", true).performed += AttackDown;
            combat.FindAction("Attack", true).canceled += AttackUp;
            combat.FindAction("Guard", true).performed += GuardDown;
            combat.FindAction("Guard", true).canceled += GuardUp;
            combat.FindAction("Feint", true).performed += Feint;
            combat.FindAction("Pause", true).performed += Pause;
            combat.FindAction("High", true).performed += High;
            combat.FindAction("Left", true).performed += Left;
            combat.FindAction("Right", true).performed += Right;
            combat.FindAction("Center", true).performed += Center;
            menu.FindAction("Confirm", true).performed += Confirm;
            menu.FindAction("Back", true).performed += Back;
            lobby.FindAction("Confirm", true).performed += Confirm;
            lobby.FindAction("Back", true).performed += Back;
            player.onDeviceLost += Lost;
            player.onDeviceRegained += Regained;
            InputSystem.onAfterUpdate += AfterInputUpdate;
            SetCombatEnabled(false);
        }

        public void SetCombatEnabled(bool enable)
        {
            fighting = false; combat?.Disable(); menu?.Disable(); lobby?.Disable(); pending.Clear();
            fighting = enable; armed = false; gesture = Vector2.zero; keyDirectionThisUpdate = false; ignoreMouseUpdates = 2;
            selected = controller != null ? controller.Simulation.GetFighter(Slot).Direction : Direction.High;
            if (enable) combat.Enable(); else if (controller.Phase == MatchPhase.Lobby) lobby.Enable(); else menu.Enable();
        }

        public void Reset()
        {
            pending.Clear(); gesture = Vector2.zero; armed = false; ignoreMouseUpdates = 2;
            selected = controller != null ? controller.Simulation.GetFighter(Slot).Direction : Direction.High;
        }

        public void Collect(int nextTick, FighterSnapshot own, List<CombatCommand> output)
        {
            if (armed && own.Direction != selected) output.Add(new CombatCommand(Slot, CommandKind.SetDirection, selected));
            output.AddRange(pending); pending.Clear();
        }

        private void Queue(CommandKind kind)
        {
            if (fighting && armed && controller.Phase == MatchPhase.Fighting)
                pending.Add(new CombatCommand(Slot, kind, selected));
        }
        private void Select(Direction value)
        {
            if (!fighting || !armed || value == selected) return;
            selected = value; pending.Add(new CombatCommand(Slot, CommandKind.SetDirection, value));
        }
        private void KeyDirection(Direction value)
        { keyDirectionThisUpdate = true; gesture = Vector2.zero; Select(value); }
        private void AttackDown(InputAction.CallbackContext c) => Queue(CommandKind.AttackPressed);
        private void AttackUp(InputAction.CallbackContext c) => Queue(CommandKind.AttackReleased);
        private void GuardDown(InputAction.CallbackContext c) => Queue(CommandKind.GuardPressed);
        private void GuardUp(InputAction.CallbackContext c) => Queue(CommandKind.GuardReleased);
        private void Feint(InputAction.CallbackContext c) => Queue(CommandKind.FeintCancel);
        private void High(InputAction.CallbackContext c) => KeyDirection(Direction.High);
        private void Left(InputAction.CallbackContext c) => KeyDirection(Direction.Left);
        private void Right(InputAction.CallbackContext c) => KeyDirection(Direction.Right);
        private void Center(InputAction.CallbackContext c) => KeyDirection(Direction.Center);
        private void Pause(InputAction.CallbackContext c)
        { if (armed && controller != null) controller.PauseGame("已暂停"); }
        private void Confirm(InputAction.CallbackContext c)
        { if (armed && controller != null) controller.Confirm(Slot); }
        private void Back(InputAction.CallbackContext c)
        {
            if (!armed || controller == null) return;
            if (Scheme == InputScheme.Gamepad && controller.Phase == MatchPhase.Paused) controller.ReturnToModes();
            else controller.HandleBack();
        }
        private void Lost(PlayerInput input) => controller?.PauseGame("输入设备已断开，请重新连接后继续");
        private void Regained(PlayerInput input)
        { requiredDevices = input.devices.ToArray(); Reset(); }

        private void AfterInputUpdate()
        {
            if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
            if (controller == null || !Connected) return;
            if (!armed)
            {
                armed = ButtonsReleased(); pending.Clear(); gesture = Vector2.zero;
                keyDirectionThisUpdate = false; return;
            }
            if (!fighting || controller.Phase != MatchPhase.Fighting) return;
            if (Scheme == InputScheme.Gamepad)
            {
                Vector2 stick = direction.ReadValue<Vector2>();
                if (stick.sqrMagnitude > .0625f)
                {
                    float x = Mathf.Abs(stick.x), y = Mathf.Abs(stick.y);
                    if (Mathf.Max(x, y) > Mathf.Min(x, y) * 1.12f)
                        Select(x > y ? (stick.x > 0 ? Direction.Right : Direction.Left) : (stick.y > 0 ? Direction.High : Direction.Center));
                }
            }
            else
            {
                if (ignoreMouseUpdates > 0) { ignoreMouseUpdates--; gesture = Vector2.zero; }
                else if (!keyDirectionThisUpdate)
                {
                    gesture += mouseDelta.ReadValue<Vector2>() * controller.Settings.mouseSensitivity;
                    float x = Mathf.Abs(gesture.x), y = Mathf.Abs(gesture.y);
                    if (Mathf.Max(x, y) >= controller.Settings.mouseGesturePixels && Mathf.Max(x, y) > Mathf.Min(x, y) * 1.12f)
                    {
                        Select(x > y ? (gesture.x > 0 ? Direction.Right : Direction.Left) : (gesture.y > 0 ? Direction.High : Direction.Center));
                        gesture = Vector2.zero;
                    }
                }
            }
            keyDirectionThisUpdate = false;
        }

        private bool ButtonsReleased()
        {
            foreach (InputDevice device in requiredDevices)
            {
                if (device is Gamepad pad && (pad.buttonSouth.isPressed || pad.buttonEast.isPressed || pad.startButton.isPressed ||
                    pad.rightTrigger.isPressed || pad.leftTrigger.isPressed || pad.leftShoulder.isPressed)) return false;
                if (device is Mouse mouse && (mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed)) return false;
                if (device is Keyboard keys && (keys.enterKey.isPressed || keys.escapeKey.isPressed || keys.qKey.isPressed)) return false;
            }
            return true;
        }

        public void StopHaptics()
        {
            if (requiredDevices == null) return;
            foreach (InputDevice device in requiredDevices) if (device is Gamepad pad && pad.added) pad.SetMotorSpeeds(0, 0);
        }

        public void Vibrate(float strength)
        {
            foreach (InputDevice device in requiredDevices) if (device is Gamepad pad && pad.added) pad.SetMotorSpeeds(strength, strength * .65f);
            CancelInvoke(nameof(StopHaptics)); Invoke(nameof(StopHaptics), .11f);
        }

        private void OnDestroy()
        {
            StopHaptics(); InputSystem.onAfterUpdate -= AfterInputUpdate;
            if (player == null || combat == null) return;
            combat.FindAction("Attack").performed -= AttackDown; combat.FindAction("Attack").canceled -= AttackUp;
            combat.FindAction("Guard").performed -= GuardDown; combat.FindAction("Guard").canceled -= GuardUp;
            combat.FindAction("Feint").performed -= Feint; combat.FindAction("Pause").performed -= Pause;
            combat.FindAction("High").performed -= High; combat.FindAction("Left").performed -= Left;
            combat.FindAction("Right").performed -= Right; combat.FindAction("Center").performed -= Center;
            menu.FindAction("Confirm").performed -= Confirm; menu.FindAction("Back").performed -= Back;
            lobby.FindAction("Confirm").performed -= Confirm; lobby.FindAction("Back").performed -= Back;
            player.onDeviceLost -= Lost; player.onDeviceRegained -= Regained;
            if (OwnedActions != null) { OwnedActions.Disable(); Destroy(OwnedActions); OwnedActions = null; }
        }
    }
}
