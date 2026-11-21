using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FixedDuel.Core;
using FixedDuel.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace FixedDuel.Tests
{
    public sealed class DuelIntegrationTests
    {
        private DuelController duel;
        private readonly List<InputDevice> devices = new List<InputDevice>();
        private InputSettings.BackgroundBehavior background;
        private InputSettings.EditorInputBehaviorInPlayMode editorInput;
        [UnitySetUp]
        public IEnumerator Setup()
        {
            background = InputSystem.settings.backgroundBehavior;
            editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            // Batch tests have no focused Game View. Route synthetic pointer/keyboard events
            // to the player loop, then restore the real editor's normal focus policy.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            yield return SceneManager.LoadSceneAsync("Duel", LoadSceneMode.Single);
            duel = Object.FindAnyObjectByType<DuelController>();
            Assert.NotNull(duel); Assert.NotNull(duel.World); Assert.NotNull(duel.Interface);
        }
        [UnityTearDown]
        public IEnumerator Teardown()
        {
            if (duel != null) duel.ReturnToModes();
            foreach (var device in devices) if (device.added) InputSystem.RemoveDevice(device);
            devices.Clear(); yield return null;
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
        }
        private T Device<T>() where T : InputDevice
        { var device = InputSystem.AddDevice<T>(); devices.Add(device); return device; }

        [UnityTest]
        public IEnumerator TwoPadsHaveIndependentInputAndFixedRoots()
        {
            var first = Device<Gamepad>(); var second = Device<Gamepad>();
            duel.SelectMode(DemoMode.PvP);
            Assert.IsTrue(duel.JoinGamepad(first, 0)); Assert.IsTrue(duel.JoinGamepad(second, 1));
            Assert.IsTrue(duel.Humans[0].Player.devices.Contains(first));
            Assert.IsFalse(duel.Humans[1].Player.devices.Contains(first));
            duel.Confirm(0); duel.Confirm(1); duel.BeginFighting(); yield return null;
            Assert.AreEqual(new Rect(0, 0, .5f, 1), duel.Humans[0].ViewCamera.rect);
            Assert.AreEqual(new Rect(.5f, 0, .5f, 1), duel.Humans[1].ViewCamera.rect);
            InputSystem.QueueStateEvent(first, new GamepadState { rightTrigger = 1, rightStick = Vector2.left });
            InputSystem.Update(); yield return new WaitForSecondsRealtime(.06f);
            Assert.AreEqual(FighterPhase.Preparing, duel.Simulation.GetFighter(0).Phase);
            Assert.AreEqual(FighterPhase.Ready, duel.Simulation.GetFighter(1).Phase);
            InputSystem.QueueStateEvent(first, new GamepadState { rightStick = Vector2.left });
            InputSystem.Update(); yield return new WaitForSecondsRealtime(.4f);
            Assert.AreEqual(Direction.Left, duel.Simulation.GetFighter(0).AttackDirection);
            Assert.AreEqual(80, duel.Simulation.GetFighter(1).Health);
            for (int i = 0; i < 2; i++)
            {
                Assert.Less(Vector3.Distance(duel.World.FighterRoots[i].position, DuelWorld.Anchor(i)), .001f);
                Assert.Less(Quaternion.Angle(duel.World.FighterRoots[i].rotation, DuelWorld.Facing(i)), .01f);
            }
        }

        [UnityTest]
        public IEnumerator MouseOnlyCanFightAndPauseWithoutKeyboard()
        {
            var mouse = Device<Mouse>(); duel.SelectMode(DemoMode.PvE);
            Assert.IsTrue(duel.JoinMouse(InputScheme.MouseOnly, 0));
            Assert.IsFalse(duel.Humans[0].Player.devices.Any(d => d is Keyboard));
            duel.ConfirmFromPointer(0); duel.BeginFighting(); yield return null;
            InputSystem.Update();
            Assert.AreEqual(MatchPhase.Fighting, duel.Phase);
            Assert.IsTrue(duel.Humans[0].InputReady, "Input must be armed after confirmation is released");
            Assert.NotNull(duel.Computer); Assert.AreEqual(new Rect(0, 0, 1, 1), duel.Humans[0].ViewCamera.rect);
            InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 }); InputSystem.Update();
            yield return new WaitForSecondsRealtime(.06f);
            Assert.AreEqual(FighterPhase.Preparing, duel.Simulation.GetFighter(0).Phase);
            InputSystem.QueueStateEvent(mouse, new MouseState()); InputSystem.Update(); yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { scroll = new Vector2(0, 120) }); InputSystem.Update(); yield return null;
            Assert.AreEqual(MatchPhase.Paused, duel.Phase); Assert.IsTrue(Cursor.visible);
            int tick = duel.Simulation.Tick; yield return new WaitForSecondsRealtime(.06f); Assert.AreEqual(tick, duel.Simulation.Tick);
            Assert.AreEqual(0, duel.Computer.PendingCount);
            duel.ResumeGame(); yield return null; Assert.AreEqual(MatchPhase.Fighting, duel.Phase);
        }

        [UnityTest]
        public IEnumerator MixedInputAndModeSwitchDoNotShareDevicesOrKeepExtraViews()
        {
            Device<Mouse>(); Device<Keyboard>(); var pad = Device<Gamepad>();
            duel.SelectMode(DemoMode.PvP);
            Assert.IsTrue(duel.JoinMouse(InputScheme.KeyboardMouse, 0)); Assert.IsTrue(duel.JoinGamepad(pad, 1));
            Assert.IsFalse(duel.JoinMouse(InputScheme.MouseOnly, 1));
            duel.Confirm(0); duel.Confirm(1); duel.BeginFighting(); yield return null;
            Assert.AreEqual(2, Object.FindObjectsByType<Camera>().Count(c => c.enabled));
            duel.ReturnToModes(); yield return null; duel.SelectMode(DemoMode.PvE);
            Assert.IsTrue(duel.JoinGamepad(pad, 0)); duel.Confirm(0); duel.BeginFighting(); yield return null;
            Assert.IsNull(duel.Humans[1]); Assert.NotNull(duel.Computer);
            Assert.AreEqual(1, Object.FindObjectsByType<Camera>().Count(c => c.enabled));
            Assert.AreEqual(1, Object.FindObjectsByType<AudioListener>().Count(l => l.enabled));
        }
    }
}

