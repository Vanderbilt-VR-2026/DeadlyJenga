using System;
using System.Linq;
using DeadlyJenga.Core;
using UnityEngine.Events;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyPlayers
{
    // Presentation only. The caller owns ammo, refill authorization and time.
    public sealed class CandyJuiceReloadView : MonoBehaviour
    {
        const string ModelKey = "CandyJuiceReload/CandyJuiceReload";
        [SerializeField] Color shellColor = new Color(.92f, .18f, .22f);
        [SerializeField] Color juiceColor = new Color(.94f, .025f, .07f);
        [SerializeField, Range(0, 1)] float initialFill = .25f;
        [SerializeField] UnityEvent<float, float> sampled = new UnityEvent<float, float>();
        string actor;
        float startFill;
        bool followingReload;
        public void BindActor(string id) => actor = id;

        void Update()
        {
            if (string.IsNullOrEmpty(actor)) return;
            var state = (MatchRuntime.Current as IEquipmentRuntime)?.EquipmentFor(actor);
            if (state == null || state.kind != EquipmentKind.StockPistol || !state.drawn)
            {
                if (followingReload) ShowIdle(shownFill);
                followingReload = false;
                actor = null;
                return;
            }
            var spec = EquipmentSpecifications.Get(state.kind);
            float fill = state.magazineInitialized ? Mathf.Clamp01((float)state.rounds / spec.magazine) : 1;
            if (state.reloadRemaining > 0 && spec.reloadSeconds > 0)
            {
                if (!followingReload) startFill = fill;
                followingReload = true;
                float progress = Mathf.Clamp01(1 - state.reloadRemaining / spec.reloadSeconds);
                ShowReload(startFill, 1, progress * Duration(startFill, 1));
            }
            else
            {
                if (followingReload || Mathf.Abs(fill - shownFill) > .0001f) ShowIdle(fill);
                followingReload = false;
            }
        }

        GameObject model;
        AnimationClip clip;
        AnimationClipPlayable motion;
        PlayableGraph graph;
        SkinnedMeshRenderer level;
        int fillIndex;
        public Transform SupportHandGrip { get; private set; }
        public float SupportHandWeight { get; private set; }
        float shownFill;
        Material[] materials;

        void Awake()
        {
            var source = Resources.Load<GameObject>(ModelKey);
            clip = Resources.LoadAll<AnimationClip>(ModelKey).FirstOrDefault(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal));
            if (!source || !clip) throw new InvalidOperationException("CandyJuiceReload needs its included Generic FBX and clip.");
            model = Instantiate(source, transform, false);
            level = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r =>
                r.sharedMesh && FindFill(r.sharedMesh) >= 0);
            if (!level) throw new InvalidOperationException("Imported juice reservoir is missing its Fill morph.");
            fillIndex = FindFill(level.sharedMesh);
            SupportHandGrip = model.GetComponentsInChildren<Transform>(true).First(t => t.name == "SupportHandGrip");
            var animator = model.GetComponent<Animator>();
            if (!animator) animator = model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create("Candy juice refill");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            motion = AnimationClipPlayable.Create(graph, clip);
            motion.SetSpeed(0);
            var output = AnimationPlayableOutput.Create(graph, "Bottle and stopper", animator);
            output.SetSourcePlayable(motion);
            graph.Play();
            SetupSurfaces();
            SetColors(shellColor, juiceColor);
            ShowIdle(initialFill);
        }

        static int FindFill(Mesh mesh)
        {
            for (int i = 0; i < mesh.blendShapeCount; i++)
            {
                var name = mesh.GetBlendShapeName(i);
                if (name == "Fill" || name.EndsWith(".Fill", StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        // Open/seat time stays fixed. The pour window scales with missing juice.
        public static float Duration(float startFill, float targetFill)
        {
            float amount = Mathf.Max(0, Mathf.Clamp01(targetFill) - Mathf.Clamp01(startFill));
            return amount > 0 ? (62f + 28f * amount) / 30f : 0;
        }

        // Use elapsed time from the accepted reload event. Late viewers may seek directly.
        public void ShowReload(float startFill, float targetFill, float elapsedSeconds)
        {
            float start = Mathf.Clamp01(startFill);
            float target = Mathf.Clamp(targetFill, start, 1);
            float duration = Duration(start, target);
            if (duration <= 0 || elapsedSeconds >= duration) { ShowIdle(target); return; }
            const float opening = 33f / 30f;
            float pour = (target - start) * 28f / 30f;
            float t = Mathf.Clamp(elapsedSeconds, 0, duration);
            float fraction = Mathf.Clamp01((t - opening) / pour);
            float clipFrame = t < opening ? t * 30f :
                t < opening + pour ? 33f + 28f * fraction : 61f + (t - opening - pour) * 30f;
            Sample(clipFrame / 90f, Mathf.Lerp(start, target, fraction));
        }

        // Call on ordinary ammo updates, holster/cancel, respawn, or an authority correction.
        public void ShowIdle(float authoritativeFill) => Sample(0, Mathf.Clamp01(authoritativeFill));

        void Sample(float phase, float fill)
        {
            if (!graph.IsValid()) return;
            motion.SetTime(phase * clip.length);
            graph.Evaluate(0);
            level.SetBlendShapeWeight(fillIndex, fill * 100);
            shownFill = fill;
            sampled.Invoke(phase, fill);
            SupportHandWeight = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(24f, 32f, phase * 90f)) *
                (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(62f, 71f, phase * 90f)));
        }

        void OnDisable() { followingReload = false; actor = null; if (graph.IsValid()) ShowIdle(shownFill); }

        void SetupSurfaces()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) throw new InvalidOperationException("The candy juice preview requires URP/Lit.");
            materials = new Material[5];
            for (int i = 0; i < materials.Length; ++i)
            {
                var m = materials[i] = new Material(shader);
                m.SetFloat("_Smoothness", .86f);
                if (i > 1) continue;
                m.SetFloat("_Surface", 1);
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent + i;
            }
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; ++i)
                {
                    string n = slots[i] ? slots[i].name : "";
                    int role = n.Contains("juice", StringComparison.OrdinalIgnoreCase) ? 2 :
                        n.Contains("plunger", StringComparison.OrdinalIgnoreCase) ? 3 :
                        n.Contains("stopper", StringComparison.OrdinalIgnoreCase) ? 4 :
                        n.Contains("Dense", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                    slots[i] = materials[role];
                }
                renderer.sharedMaterials = slots;
            }
        }

        public void SetColors(Color player, Color juice)
        {
            shellColor = player; juiceColor = juice;
            if (materials == null) return;
            var shell = Color.Lerp(Color.white, player, .32f); shell.a = .17f;
            var edge = Color.Lerp(Color.white, player, .55f); edge.a = .29f;
            materials[0].SetColor("_BaseColor", shell);
            materials[1].SetColor("_BaseColor", edge);
            materials[2].SetColor("_BaseColor", juice);
            materials[3].SetColor("_BaseColor", new Color(1, .32f, .025f));
            materials[4].SetColor("_BaseColor", new Color(.04f, .34f, .85f));
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
            if (materials != null) foreach (var m in materials) if (m) Destroy(m);
        }
    }
}
