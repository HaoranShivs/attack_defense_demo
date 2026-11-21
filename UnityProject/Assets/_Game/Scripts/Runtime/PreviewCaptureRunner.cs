using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace FixedDuel.Runtime
{
    // Opt-in rendering smoke check. Ordinary launches never create virtual devices or override focus handling.
    public sealed class PreviewCaptureRunner : MonoBehaviour
    {
        public static bool Active => Array.IndexOf(Environment.GetCommandLineArgs(), "--capture-preview") >= 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        { if (Active) new GameObject("Preview Capture").AddComponent<PreviewCaptureRunner>(); }

        private IEnumerator Start()
        {
            Application.runInBackground = true;
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "--capture-output");
            string directory = index >= 0 && index + 1 < args.Length ? args[index + 1] : Path.Combine(Application.persistentDataPath, "Preview");
            Directory.CreateDirectory(directory);
            DuelController duel = FindAnyObjectByType<DuelController>();
            if (duel == null) { Application.Quit(1); yield break; }
            yield return new WaitForSecondsRealtime(.8f);
            yield return Capture(Path.Combine(directory, "menu.png"));
            Gamepad first = InputSystem.AddDevice<Gamepad>();
            duel.SelectMode(DemoMode.PvE); duel.JoinGamepad(first, 0); duel.Confirm(0); duel.BeginFighting();
            yield return new WaitForSecondsRealtime(.15f);
            InputSystem.QueueStateEvent(first, new GamepadState { rightTrigger = 1, rightStick = Vector2.right });
            yield return new WaitForSecondsRealtime(.12f);
            InputSystem.QueueStateEvent(first, new GamepadState { rightStick = Vector2.right });
            yield return new WaitForSecondsRealtime(.12f);
            yield return Capture(Path.Combine(directory, "pve.png"));
            duel.ReturnToModes(); yield return null;
            Gamepad second = InputSystem.AddDevice<Gamepad>();
            duel.SelectMode(DemoMode.PvP); duel.JoinGamepad(first, 0); duel.JoinGamepad(second, 1);
            duel.Confirm(0); duel.Confirm(1); duel.BeginFighting();
            yield return new WaitForSecondsRealtime(.2f);
            yield return Capture(Path.Combine(directory, "pvp.png"));
            File.WriteAllText(Path.Combine(directory, "capture.json"), "{\"width\":" + Screen.width + ",\"height\":" + Screen.height + ",\"pvpTick\":" + duel.Simulation.Tick + "}");
            duel.ReturnToModes(); InputSystem.RemoveDevice(first); InputSystem.RemoveDevice(second);
            yield return null; Application.Quit(0);
        }

        private static IEnumerator Capture(string path)
        {
            yield return new WaitForEndOfFrame();
            Texture2D image = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(path, image.EncodeToPNG()); Destroy(image);
        }
    }
}
