using System;
using System.IO;
using System.Linq;
using FixedDuel.Runtime;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace FixedDuel.Editor
{
    [InitializeOnLoad]
    public static class ProjectBootstrap
    {
        public const string ScenePath = "Assets/_Game/Scenes/Duel.unity";
        public const string SettingsPath = "Assets/_Game/Configs/DuelSettings.asset";
        public const string RigPath = "Assets/_Game/Prefabs/HumanPlayerRig.prefab";
        public const string ControlsPath = "Assets/_Game/Input/DuelControls.inputactions";

        static ProjectBootstrap() { EditorApplication.delayCall += PrepareIfMissing; }

        private static void PrepareIfMissing()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            { EditorApplication.delayCall += PrepareIfMissing; return; }
            if (!File.Exists(ScenePath))
            {
                PrepareProject();
                if (!Application.isBatchMode) EditorSceneManager.OpenScene(ScenePath);
            }
        }

        [MenuItem("Fixed Duel/Prepare Project")]
        public static void PrepareProject()
        {
            Directory.CreateDirectory("Assets/_Game/Scenes"); Directory.CreateDirectory("Assets/_Game/Configs");
            Directory.CreateDirectory("Assets/_Game/Prefabs"); Directory.CreateDirectory("Assets/_Game/Resources");
            AssetDatabase.Refresh();
            InputActionAsset actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
            if (actions == null) throw new InvalidOperationException("Input Actions could not be imported.");
            var settings = AssetDatabase.LoadAssetAtPath<DuelSettings>(SettingsPath);
            if (settings == null) { settings = ScriptableObject.CreateInstance<DuelSettings>(); AssetDatabase.CreateAsset(settings, SettingsPath); }
            settings.combat.Validate(); settings.ai.Validate();
            GameObject rig = AssetDatabase.LoadAssetAtPath<GameObject>(RigPath);
            if (rig == null)
            {
                var temporary = new GameObject("HumanPlayerRig"); temporary.SetActive(false);
                var input = temporary.AddComponent<PlayerInput>(); input.actions = actions;
                input.defaultActionMap = "Lobby"; input.notificationBehavior = PlayerNotifications.InvokeCSharpEvents;
                input.neverAutoSwitchControlSchemes = true; temporary.AddComponent<HumanInputSource>();
                rig = PrefabUtility.SaveAsPrefabAsset(temporary, RigPath); UnityEngine.Object.DestroyImmediate(temporary);
            }
            string materialPath = "Assets/_Game/Resources/DuelLit.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(materialPath) == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) throw new InvalidOperationException("URP Lit shader is missing.");
                AssetDatabase.CreateAsset(new Material(shader), materialPath);
            }
            if (!File.Exists(ScenePath))
            {
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var root = new GameObject("Fixed Duel Demo"); var controller = root.AddComponent<DuelController>();
                controller.settings = settings; controller.controls = actions; controller.humanRigPrefab = rig;
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            PlayerSettings.companyName = "FixedDuelDemo"; PlayerSettings.productName = "Fixed Duel";
            PlayerSettings.bundleVersion = "0.1.0"; PlayerSettings.defaultScreenWidth = 1280; PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed; PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = false;
            EditorSettings.serializationMode = SerializationMode.ForceText;
            SetLayers(); EnsureKnightController(); AssetDatabase.SaveAssets();
            Debug.Log("Fixed Duel project prepared. Open Assets/_Game/Scenes/Duel.unity and press Play.");
        }

        public const string KnightModelPath = "Assets/_Game/Resources/KayKit/Characters/Knight.fbx";
        public const string KnightControllerPath = "Assets/_Game/Resources/KayKit/KnightCombat.controller";

        // States the runtime drives by normalized time. The four attack clips map onto the four
        // attack directions; the block and hit clips cover guard and stun reactions.
        private static readonly string[] KnightStates =
        {
            "Idle", "Blocking", "Block_Hit", "Hit_A", "Hit_B", "Death_A",
            "1H_Melee_Attack_Chop", "1H_Melee_Attack_Slice_Diagonal",
            "1H_Melee_Attack_Slice_Horizontal", "1H_Melee_Attack_Stab"
        };

        /// <summary>Rebuilds the KayKit animator controller when its state set is out of date.</summary>
        public static void EnsureKnightController()
        {
            if (!File.Exists(KnightModelPath)) return;
            var clips = AssetDatabase.LoadAllAssetsAtPath(KnightModelPath).OfType<AnimationClip>().ToArray();
            AnimatorController existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(KnightControllerPath);
            if (existing != null && existing.layers.Length > 0 &&
                existing.layers[0].stateMachine.states.Length == KnightStates.Length)
                return;
            if (existing != null) AssetDatabase.DeleteAsset(KnightControllerPath);
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(KnightControllerPath);
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            foreach (string stateName in KnightStates)
            {
                AnimationClip clip = clips.FirstOrDefault(c => c.name == stateName);
                if (clip == null) { Debug.LogWarning("KayKit clip missing: " + stateName); continue; }
                AnimatorState state = machine.AddState(stateName);
                state.motion = clip;
                state.writeDefaultValues = true;
            }
            machine.defaultState = machine.states.First(s => s.state.name == "Idle").state;
            EditorUtility.SetDirty(controller);
            Debug.Log("KayKit animator controller rebuilt with " + machine.states.Length + " states.");
        }

        private static void SetLayers()
        {
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tags.FindProperty("layers");
            string[] names = { "BodyP1", "BodyP2", "ViewP1", "ViewP2" };
            for (int i = 0; i < names.Length; i++) layers.GetArrayElementAtIndex(8 + i).stringValue = names[i];
            tags.ApplyModifiedPropertiesWithoutUndo();
        }

        [MenuItem("Fixed Duel/Open Duel Scene")]
        public static void OpenScene() { PrepareProject(); EditorSceneManager.OpenScene(ScenePath); }

        [MenuItem("Fixed Duel/Build Windows")]
        public static void BuildWindows()
        {
            PrepareProject();
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Builds/Windows"));
            Directory.CreateDirectory(directory);
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath }, locationPathName = Path.Combine(directory, "FixedDuel.exe"),
                target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Windows build failed: " + report.summary.result);
            Debug.Log("Windows build created: " + directory);
        }
    }
}
