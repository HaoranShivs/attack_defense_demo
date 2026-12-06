using System;
using System.Collections.Generic;
using FixedDuel.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace FixedDuel.Runtime
{
    public sealed class DuelWorld : IDisposable
    {
        public static readonly Color FirstColor = new Color(.2f, .72f, .76f);
        public static readonly Color SecondColor = new Color(.91f, .54f, .24f);
        public static Vector3 Anchor(int slot) => new Vector3(0, 0, slot == 0 ? -.9f : .9f);
        public static Quaternion Facing(int slot) => Quaternion.Euler(0, slot == 0 ? 0 : 180, 0);
        public Transform[] FighterRoots { get; } = new Transform[2];

        // KayKit character assets live under Resources so the runtime can swap the placeholder
        // primitives for a rigged body without the scene holding prefab references.
        private const string KnightModelPath = "KayKit/Characters/Knight";
        private const string KnightControllerPath = "KayKit/KnightCombat";
        private static readonly HashSet<string> UnusedWeaponParts = new HashSet<string>
        {
            "1H_Sword", "1H_Sword_Offhand", "Badge_Shield", "Round_Shield", "Rectangle_Shield", "Spike_Shield"
        };

        private readonly GameObject root;
        private readonly Camera overview;
        private readonly Transform[] worldSwords = new Transform[2], viewSwords = new Transform[2], torsos = new Transform[2];
        private readonly Transform[,] upperArms = new Transform[2, 2], foreArms = new Transform[2, 2];
        private readonly Animator[] animators = new Animator[2];
        private readonly Renderer[][] bodyRenderers = new Renderer[2][];
        private readonly List<Material> materials = new List<Material>();
        private readonly Dictionary<CombatEventKind, AudioClip> clips = new Dictionary<CombatEventKind, AudioClip>();
        private readonly Renderer[] torsoRenderers = new Renderer[2];
        private readonly MaterialPropertyBlock colorBlock = new MaterialPropertyBlock();
        private readonly float[] flashes = new float[2];
        private readonly AudioSource audio;
        private readonly Transform spark;
        private float sparkUntil;
        private readonly Material sparkMaterial;
        private static bool loggedRig;

        public DuelWorld(Transform parent)
        {
            root = new GameObject("Training Courtyard"); root.transform.SetParent(parent, false);
            Material floor = Material(new Color(.16f, .18f, .2f)), stone = Material(new Color(.26f, .29f, .31f));
            Material wood = Material(new Color(.23f, .16f, .1f)), dark = Material(new Color(.07f, .09f, .11f));
            Material steel = Material(new Color(.72f, .79f, .84f), .85f, .72f);
            Material brass = Material(new Color(.67f, .46f, .23f), .7f, .5f);
            Primitive("Arena floor", PrimitiveType.Cube, root.transform, new Vector3(0, -.15f, 0), new Vector3(16, .3f, 16), floor);
            Primitive("Duel platform", PrimitiveType.Cylinder, root.transform, new Vector3(0, .015f, 0), new Vector3(4.5f, .015f, 4.5f), dark);
            for (int i = -6; i <= 6; i++)
            {
                Primitive("Back wall stone", PrimitiveType.Cube, root.transform, new Vector3(i * .85f, 1.2f, 4.2f), new Vector3(.82f, 2.4f, .6f), stone);
                Primitive("Battlement", PrimitiveType.Cube, root.transform, new Vector3(i * .85f, 2.6f, 4.2f), new Vector3(.42f, .5f, .7f), stone);
                Primitive("Side rail", PrimitiveType.Cube, root.transform, new Vector3(-4.4f, .72f, i * .6f), new Vector3(.16f, 1.4f, .16f), wood);
                Primitive("Side rail", PrimitiveType.Cube, root.transform, new Vector3(4.4f, .72f, i * .6f), new Vector3(.16f, 1.4f, .16f), wood);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Primitive("Fence beam", PrimitiveType.Cube, root.transform, new Vector3(side * 4.4f, 1.2f, 0), new Vector3(.18f, .15f, 8.4f), wood);
                Primitive("Banner", PrimitiveType.Cube, root.transform, new Vector3(side * 2.8f, 1.7f, 3.86f), new Vector3(.9f, 1.7f, .05f), Material(side < 0 ? FirstColor * .65f : SecondColor * .65f));
            }
            var sunlight = new GameObject("Afternoon light"); sunlight.transform.SetParent(root.transform);
            sunlight.transform.rotation = Quaternion.Euler(45, -35, 0);
            Light light = sunlight.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 2.2f;
            light.color = new Color(1, .88f, .72f); light.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.46f, .52f, .6f);
            RenderSettings.fog = true; RenderSettings.fogColor = new Color(.1f, .14f, .2f); RenderSettings.fogMode = FogMode.Exponential; RenderSettings.fogDensity = .015f;
            for (int slot = 0; slot < 2; slot++) CreateFighter(slot, steel, brass, dark);
            overview = Camera("Lobby camera", root.transform); overview.transform.position = new Vector3(3.8f, 2.6f, -4.6f);
            overview.cullingMask = ~((1 << 10) | (1 << 11));
            overview.transform.LookAt(new Vector3(0, 1.05f, 0)); overview.fieldOfView = 52;
            var listener = new GameObject("Shared audio"); listener.transform.SetParent(root.transform); listener.transform.position = Vector3.up * 1.5f;
            listener.AddComponent<AudioListener>(); audio = listener.AddComponent<AudioSource>(); audio.spatialBlend = 0;
            clips.Add(CombatEventKind.Hit, Tone("Impact", 110, .13f, .45f));
            clips.Add(CombatEventKind.Block, Tone("Steel", 1200, .11f, .15f));
            clips.Add(CombatEventKind.PerfectBlock, Tone("Parry", 1750, .16f, .07f));
            clips.Add(CombatEventKind.GuardBreak, Tone("Guard break", 90, .2f, .6f));
            clips.Add(CombatEventKind.AttackCommitted, Tone("Sword swing", 330, .07f, .3f));
            sparkMaterial = Material(new Color(1, .75f, .28f), .1f, .6f);
            spark = Primitive("Contact flash", PrimitiveType.Sphere, root.transform, Vector3.zero, Vector3.one * .1f, sparkMaterial).transform;
            spark.gameObject.SetActive(false);
        }

        private void CreateFighter(int slot, Material steel, Material brass, Material dark)
        {
            var actor = new GameObject("Fighter P" + (slot + 1)); actor.transform.SetParent(root.transform);
            actor.transform.SetPositionAndRotation(Anchor(slot), Facing(slot)); FighterRoots[slot] = actor.transform;
            int layer = slot == 0 ? 8 : 9;
            if (CreateKnightBody(slot, actor.transform, layer)) return;
            Material tunic = Material(slot == 0 ? FirstColor : SecondColor), skin = Material(new Color(.63f, .48f, .38f));
            torsos[slot] = Primitive("Armored torso", PrimitiveType.Capsule, actor.transform, new Vector3(0, 1.05f, 0), new Vector3(.48f, .42f, .32f), tunic, layer).transform;
            torsoRenderers[slot] = torsos[slot].GetComponent<Renderer>();
            Primitive("Belt", PrimitiveType.Cube, actor.transform, new Vector3(0, .76f, 0), new Vector3(.45f, .1f, .33f), dark, layer);
            Primitive("Helmet", PrimitiveType.Sphere, actor.transform, new Vector3(0, 1.58f, 0), new Vector3(.31f, .37f, .3f), steel, layer);
            Primitive("Visor", PrimitiveType.Cube, actor.transform, new Vector3(0, 1.58f, .145f), new Vector3(.23f, .045f, .015f), dark, layer);
            Primitive("Gorget", PrimitiveType.Cylinder, actor.transform, new Vector3(0, 1.37f, 0), new Vector3(.24f, .075f, .24f), steel, layer);
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? -.14f : .14f;
                Primitive("Leg", PrimitiveType.Capsule, actor.transform, new Vector3(x, .42f, 0), new Vector3(.17f, .36f, .18f), dark, layer);
                Primitive("Boot", PrimitiveType.Cube, actor.transform, new Vector3(x, .08f, .06f), new Vector3(.19f, .16f, .32f), dark, layer);
                upperArms[slot, side] = Primitive("Upper arm", PrimitiveType.Capsule, actor.transform, Vector3.zero, Vector3.one, tunic, layer).transform;
                foreArms[slot, side] = Primitive("Forearm", PrimitiveType.Capsule, actor.transform, Vector3.zero, Vector3.one, skin, layer).transform;
            }
            worldSwords[slot] = CreateSword(actor.transform, steel, brass, dark, layer);
        }

        /// <summary>Instantiates the rigged KayKit knight. Returns false when the model is missing so the primitive body stays.</summary>
        private bool CreateKnightBody(int slot, Transform parent, int layer)
        {
            GameObject model = Resources.Load<GameObject>(KnightModelPath);
            if (model == null) { Debug.LogWarning("KayKit knight model not found at " + KnightModelPath + "; keeping placeholder body."); return false; }
            GameObject body = Object.Instantiate(model, parent);
            body.name = "Knight"; body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity; body.transform.localScale = Vector3.one;
            foreach (Transform part in body.GetComponentsInChildren<Transform>(true))
                if (UnusedWeaponParts.Contains(part.name)) part.gameObject.SetActive(false);
            // The KayKit model is authored well above the placeholder fighter's height, so fit the
            // body (not the held sword) to the duel's 1.78 m silhouette and stand it on the anchor.
            bool hasBounds = false; Bounds bodyBounds = default;
            foreach (Renderer candidate in body.GetComponentsInChildren<Renderer>(true))
            {
                if (!candidate.gameObject.activeInHierarchy || candidate.name == "2H_Sword") continue;
                if (!hasBounds) { bodyBounds = candidate.bounds; hasBounds = true; }
                else bodyBounds.Encapsulate(candidate.bounds);
            }
            if (hasBounds && bodyBounds.size.y > .01f)
            {
                float fit = 1.78f / bodyBounds.size.y;
                body.transform.localScale = Vector3.one * fit;
                float feet = (bodyBounds.min.y - parent.position.y) * fit;
                body.transform.localPosition = new Vector3(0, -feet, 0);
            }
            Color tint = Color.Lerp(Color.white, slot == 0 ? FirstColor : SecondColor, .35f);
            bodyRenderers[slot] = body.GetComponentsInChildren<Renderer>(true);
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", tint);
            foreach (Renderer renderer in bodyRenderers[slot])
            {
                renderer.gameObject.layer = layer;
                renderer.SetPropertyBlock(block);
            }
            // Never use ?? with Unity components: GetComponent returns a fake null that the null
            // coalescing operator treats as a live reference. Compare with Unity's == instead.
            Animator animator = body.GetComponent<Animator>();
            if (animator == null) animator = body.AddComponent<Animator>();
            animator.runtimeAnimatorController = Resources.Load<RuntimeAnimatorController>(KnightControllerPath);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.speed = 0f;
            animators[slot] = animator;
            if (!loggedRig)
            {
                loggedRig = true;
                Renderer[] renderers = body.GetComponentsInChildren<Renderer>(true);
                Bounds bounds = renderers[0].bounds;
                foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
                Debug.Log("KayKit body bounds height=" + bounds.size.y.ToString("F2") + " centerY=" + bounds.center.y.ToString("F2") +
                          " controller=" + (animator.runtimeAnimatorController != null));
                var sword = body.transform.Find("2H_Sword") ?? FindDeep(body.transform, "2H_Sword");
                Debug.Log("KayKit sword parent=" + (sword == null ? "none" : (sword.parent == null ? "root" : sword.parent.name)));
            }
            return true;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == name) return child;
            return null;
        }

        public Camera CreateHumanView(Transform rig, int slot)
        {
            rig.SetPositionAndRotation(Anchor(slot), Facing(slot));
            Camera view = Camera("P" + (slot + 1) + " camera", rig);
            view.transform.localPosition = new Vector3(0, 1.55f, .03f);
            // Tilt down slightly: the opponent is 1.8 m away, so a level view puts their helmet
            // in the middle of the frame and pushes the blade and torso below it.
            view.transform.localRotation = Quaternion.Euler(9, 0, 0);
            view.fieldOfView = 68; view.nearClipPlane = .025f;
            view.cullingMask = ~((1 << (slot == 0 ? 8 : 9)) | (1 << (slot == 0 ? 11 : 10)));
            Material steel = Material(new Color(.8f, .87f, .93f), .85f, .8f), brass = Material(new Color(.75f, .51f, .26f), .7f, .5f);
            Material glove = Material(slot == 0 ? FirstColor * .5f : SecondColor * .5f);
            int layer = slot == 0 ? 10 : 11;
            viewSwords[slot] = CreateSword(view.transform, steel, brass, glove, layer);
            Primitive("First person glove", PrimitiveType.Capsule, viewSwords[slot], new Vector3(0, -.12f, 0), new Vector3(.11f, .1f, .14f), glove, layer);
            Primitive("First person sleeve", PrimitiveType.Capsule, viewSwords[slot], new Vector3(.02f, -.31f, -.04f), new Vector3(.12f, .15f, .14f), glove, layer);
            viewSwords[slot].localScale = Vector3.one * .8f;
            return view;
        }

        public void SetLayout(DemoMode mode, HumanInputSource[] humans, bool fight)
        {
            overview.enabled = !fight;
            for (int slot = 0; slot < 2; slot++)
            {
                if (humans[slot] == null || humans[slot].ViewCamera == null) continue;
                Camera view = humans[slot].ViewCamera; view.enabled = fight;
                view.rect = mode == DemoMode.PvE ? new Rect(0, 0, 1, 1) : new Rect(slot * .5f, 0, .5f, 1);
            }
        }

        public void Render(CombatSimulation sim, HumanInputSource[] humans)
        {
            for (int slot = 0; slot < 2; slot++)
            {
                FighterSnapshot f = sim.GetFighter(slot);
                flashes[slot] = Mathf.Max(0, flashes[slot] - Time.unscaledDeltaTime * 3);
                Vector3 pos; Quaternion rotation;
                Pose(f.Direction, out pos, out rotation);
                if (f.Phase == FighterPhase.Windup || f.Phase == FighterPhase.Active || f.Phase == FighterPhase.Recovery)
                {
                    Vector3 start; Quaternion startRotation; Pose(f.AttackDirection, out start, out startRotation);
                    Vector3 contact = new Vector3(f.AttackDirection == Direction.Left ? -.06f : .08f, 1.1f, .6f);
                    Quaternion contactRotation = Quaternion.Euler(92, 0, f.AttackDirection == Direction.Left ? 15 : -15);
                    if (f.Phase == FighterPhase.Windup)
                    {
                        float blend = Mathf.SmoothStep(0, 1, f.PhaseProgress);
                        pos = Vector3.Lerp(start, contact, blend); rotation = Quaternion.Slerp(startRotation, contactRotation, blend);
                    }
                    else if (f.Phase == FighterPhase.Active)
                    { pos = contact; rotation = Quaternion.Slerp(contactRotation, Quaternion.Euler(117, 0, -10), f.PhaseProgress); }
                    else
                    { pos = Vector3.Lerp(contact, pos, f.PhaseProgress); rotation = Quaternion.Slerp(Quaternion.Euler(117, 0, -10), rotation, f.PhaseProgress); }
                }
                if (f.Phase == FighterPhase.Guarding) { pos.z -= .04f; rotation *= Quaternion.Euler(-12, 0, 0); }
                if (f.Phase == FighterPhase.Parried || f.Phase == FighterPhase.GuardBroken || f.Phase == FighterPhase.HitStun)
                { pos.y -= .2f; rotation *= Quaternion.Euler(15, 0, -35); }
                if (f.Phase == FighterPhase.Defeated) { pos.y = .45f; rotation = Quaternion.Euler(130, 0, 0); }
                // The first person sword is still procedural; only the world body is rigged.
                if (viewSwords[slot] != null)
                    viewSwords[slot].SetLocalPositionAndRotation(new Vector3(pos.x * .7f, pos.y - 1.55f, Mathf.Min(.62f, pos.z + .15f)), rotation);
                if (animators[slot] != null)
                {
                    DriveAnimator(slot, f);
                    ApplyFlash(slot);
                }
                else
                {
                    worldSwords[slot].SetLocalPositionAndRotation(pos, rotation);
                    for (int side = 0; side < 2; side++)
                    {
                        float x = side == 0 ? -.25f : .25f;
                        Vector3 shoulder = new Vector3(x, 1.29f, 0);
                        Vector3 hand = pos + rotation * new Vector3(0, side == 0 ? -.17f : -.05f, 0);
                        Vector3 elbow = Vector3.Lerp(shoulder, hand, .5f) + new Vector3(side == 0 ? -.08f : .08f, -.08f, -.1f);
                        Bone(upperArms[slot, side], shoulder, elbow, .11f); Bone(foreArms[slot, side], elbow, hand, .095f);
                    }
                    torsos[slot].localRotation = Quaternion.Euler(f.Phase == FighterPhase.HitStun ? -8 : f.Phase == FighterPhase.Defeated ? -28 : 0, 0, 0);
                    colorBlock.SetColor("_BaseColor", Color.Lerp(slot == 0 ? FirstColor : SecondColor, new Color(1, .24f, .18f), flashes[slot]));
                    torsoRenderers[slot].SetPropertyBlock(colorBlock);
                }
                // Roots never take animation or physical displacement.
                if ((FighterRoots[slot].position - Anchor(slot)).sqrMagnitude > .000001f)
                    FighterRoots[slot].SetPositionAndRotation(Anchor(slot), Facing(slot));
            }
            spark.gameObject.SetActive(Time.unscaledTime < sparkUntil);
        }

        /// <summary>
        /// Scrubs a clip by normalized time instead of letting the Animator run on its own clock.
        /// The combat core owns every window (18 tick windup, 4 tick active), so the pose must follow
        /// the simulation, never the other way around.
        /// </summary>
        private void DriveAnimator(int slot, in FighterSnapshot f)
        {
            Animator animator = animators[slot];
            if (animator.runtimeAnimatorController == null) return;
            string state;
            float time;
            switch (f.Phase)
            {
                case FighterPhase.Preparing:
                    state = AttackState(f.Direction); time = Mathf.Lerp(.06f, .16f, f.PhaseProgress); break;
                case FighterPhase.Windup:
                    state = AttackState(f.AttackDirection); time = Mathf.Lerp(.16f, .50f, f.PhaseProgress); break;
                case FighterPhase.Active:
                    state = AttackState(f.AttackDirection); time = Mathf.Lerp(.50f, .64f, f.PhaseProgress); break;
                case FighterPhase.Recovery:
                    state = AttackState(f.AttackDirection); time = Mathf.Lerp(.64f, .98f, f.PhaseProgress); break;
                case FighterPhase.Guarding:
                    state = "Blocking"; time = f.GuardSwitching ? .15f : .45f; break;
                case FighterPhase.Parried:
                    state = "Block_Hit"; time = Mathf.Lerp(.1f, .9f, f.PhaseProgress); break;
                case FighterPhase.HitStun:
                    state = "Hit_A"; time = Mathf.Lerp(.1f, .85f, f.PhaseProgress); break;
                case FighterPhase.GuardBroken:
                    state = "Hit_B"; time = Mathf.Lerp(.1f, .95f, f.PhaseProgress); break;
                case FighterPhase.Defeated:
                    state = "Death_A"; time = Mathf.Clamp01(f.PhaseProgress * 1.2f); break;
                default:
                    state = "Idle"; time = Mathf.Repeat(Time.unscaledTime * .55f, 1f); break;
            }
            animator.speed = 0f;
            animator.Play(Animator.StringToHash(state), 0, time);
        }

        private static string AttackState(Direction direction)
        {
            switch (direction)
            {
                case Direction.High: return "1H_Melee_Attack_Chop";
                case Direction.Left: return "1H_Melee_Attack_Slice_Diagonal";
                case Direction.Right: return "1H_Melee_Attack_Slice_Horizontal";
                default: return "1H_Melee_Attack_Stab";
            }
        }

        private void ApplyFlash(int slot)
        {
            if (bodyRenderers[slot] == null) return;
            Color tint = Color.Lerp(Color.white, slot == 0 ? FirstColor : SecondColor, .35f);
            colorBlock.SetColor("_BaseColor", Color.Lerp(tint, new Color(1, .24f, .18f), flashes[slot]));
            foreach (Renderer renderer in bodyRenderers[slot]) renderer.SetPropertyBlock(colorBlock);
        }

        public void Feedback(CombatEvent e)
        {
            if (clips.TryGetValue(e.Kind, out AudioClip clip)) audio.PlayOneShot(clip, e.Kind == CombatEventKind.AttackCommitted ? .22f : .5f);
            if (e.Kind == CombatEventKind.Hit || e.Kind == CombatEventKind.GuardBreak) flashes[e.Target] = 1;
            if (e.Kind == CombatEventKind.Block || e.Kind == CombatEventKind.PerfectBlock)
            { spark.position = new Vector3(0, 1.16f, 0); sparkUntil = Time.unscaledTime + .09f; }
        }

        private static void Pose(Direction d, out Vector3 pos, out Quaternion rotation)
        {
            switch (d)
            {
                case Direction.Left: pos = new Vector3(-.32f, 1.13f, .22f); rotation = Quaternion.Euler(48, 0, 62); break;
                case Direction.Right: pos = new Vector3(.32f, 1.13f, .22f); rotation = Quaternion.Euler(48, 0, -62); break;
                case Direction.Center: pos = new Vector3(.18f, 1.03f, .24f); rotation = Quaternion.Euler(82, 0, -8); break;
                default: pos = new Vector3(.18f, 1.26f, .18f); rotation = Quaternion.Euler(-16, 8, -20); break;
            }
        }
        private Transform CreateSword(Transform parent, Material steel, Material brass, Material grip, int layer)
        {
            var pivot = new GameObject("Sword grip"); pivot.transform.SetParent(parent, false); pivot.layer = layer;
            Primitive("Blade", PrimitiveType.Cube, pivot.transform, new Vector3(0, .68f, 0), new Vector3(.045f, 1.1f, .014f), steel, layer);
            Primitive("Crossguard", PrimitiveType.Cube, pivot.transform, new Vector3(0, .095f, 0), new Vector3(.26f, .025f, .025f), brass, layer);
            Primitive("Handle", PrimitiveType.Cylinder, pivot.transform, new Vector3(0, -.045f, 0), new Vector3(.035f, .11f, .035f), grip, layer);
            Primitive("Pommel", PrimitiveType.Sphere, pivot.transform, new Vector3(0, -.19f, 0), new Vector3(.07f, .065f, .05f), brass, layer);
            return pivot.transform;
        }
        private Material Material(Color color, float metallic = 0, float smoothness = .25f)
        {
            Material seed = Resources.Load<Material>("DuelLit");
            var value = seed != null ? new Material(seed) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            value.SetColor("_BaseColor", color); value.SetFloat("_Metallic", metallic); value.SetFloat("_Smoothness", smoothness);
            materials.Add(value); return value;
        }
        private static GameObject Primitive(string name, PrimitiveType type, Transform parent, Vector3 pos, Vector3 size, Material mat, int layer = 0)
        {
            GameObject go = GameObject.CreatePrimitive(type); go.name = name; go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = size; go.layer = layer;
            Renderer renderer = go.GetComponent<Renderer>(); renderer.sharedMaterial = mat;
            if (layer == 10 || layer == 11) { renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false; }
            Collider collider = go.GetComponent<Collider>(); collider.enabled = false; Object.Destroy(collider);
            return go;
        }
        private static Camera Camera(string name, Transform parent)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); Camera camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.09f, .13f, .19f);
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false; return camera;
        }
        private static void Bone(Transform bone, Vector3 from, Vector3 to, float width)
        {
            Vector3 delta = to - from; bone.localPosition = (from + to) * .5f;
            bone.localRotation = Quaternion.FromToRotation(Vector3.up, delta.normalized);
            bone.localScale = new Vector3(width, delta.magnitude * .5f, width);
        }
        private static AudioClip Tone(string name, float frequency, float duration, float noise)
        {
            const int rate = 24000; var clip = AudioClip.Create(name, (int)(rate * duration), 1, rate, false);
            var samples = new float[clip.samples]; var random = new System.Random((int)frequency);
            for (int i = 0; i < samples.Length; i++)
            {
                float envelope = Mathf.Exp(-i / (float)rate * 35) * Mathf.Min(1, i / 40f);
                samples[i] = envelope * (Mathf.Sin(2 * Mathf.PI * frequency * i / rate) * (1 - noise) + ((float)random.NextDouble() * 2 - 1) * noise) * .4f;
            }
            clip.SetData(samples, 0); return clip;
        }
        public void Dispose()
        {
            if (root != null) Object.Destroy(root);
            foreach (Material material in materials) Object.Destroy(material);
            foreach (AudioClip clip in clips.Values) Object.Destroy(clip);
        }
    }
}
