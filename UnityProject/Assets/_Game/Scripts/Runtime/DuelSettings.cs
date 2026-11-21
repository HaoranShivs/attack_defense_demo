using FixedDuel.Core;
using FixedDuel.AI;
using UnityEngine;

namespace FixedDuel.Runtime
{
    [CreateAssetMenu(menuName = "Fixed Duel/Duel Settings")]
    public sealed class DuelSettings : ScriptableObject
    {
        public CombatConfig combat = new CombatConfig();
        public AiConfig ai = new AiConfig();
        [Range(30, 300)] public int roundSeconds = 120;
        [Range(1, 5)] public float countdownSeconds = 3;
        [Range(4, 80)] public float mouseGesturePixels = 18;
        [Range(.2f, 3f)] public float mouseSensitivity = 1;
        public bool showDebug;
    }
    public enum DemoMode { PvE, PvP }
    public enum MatchPhase { ModeSelect, Lobby, Countdown, Fighting, Paused, RoundOver, MatchOver }
    public enum InputScheme { Gamepad, KeyboardMouse, MouseOnly }
}

