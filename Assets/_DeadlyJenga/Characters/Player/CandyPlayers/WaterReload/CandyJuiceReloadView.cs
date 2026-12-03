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
        float startFill;
        bool followingReload;
        public void Present(EquipmentState state, Color color)
        {
            if (color != juiceColor || color != shellColor) SetColors(color, color);
            var spec = EquipmentSpecifications.Get(state.kind);
            float fill = state.magazineInitialized ? Mathf.Clamp01((float)state.rounds / spec.magazine) : 1;
            if (state.drawn && state.reloadRemaining > 0 && spec.reloadSeconds > 0)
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
        public float VisibleFill => shownFill;
        static Material[] materials;
        Renderer[] surfaces;
        MaterialPropertyBlock paint;
        int forwardWave, backWave;
        Vector3 lastPosition;
        float previousSpeed, wave, waveSpeed;
        bool motionReady;
        public Transform Muzzle { get; private set; }

        public void AlignHeld()
        {
            Initialize();
            var nodes = model.GetComponentsInChildren<Transform>(true);
            Transform Find(string name) => Array.Find(nodes, t => t.name == name);
            Muzzle = Find("WaterMuzzle");
            var rear = Find("BoreRear");
            var up = Find("BoreUp");
            var grip = Find("GripContact");
            var parent = transform.parent;
            transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(
                parent.InverseTransformVector(Muzzle.position - rear.position),
                parent.InverseTransformVector(up.position - rear.position)));
            transform.localPosition += new Vector3(0, -.055f, -.022f) - parent.InverseTransformPoint(grip.position);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            Vector3 delta = transform.position - lastPosition;
            if (motionReady && dt > .0001f && dt < .1f && delta.sqrMagnitude < .25f)
            {
                float speed = Vector3.Dot(delta, transform.forward) / dt;
                float tilt = Vector3.Dot(transform.forward, Vector3.up);
                float target = Mathf.Clamp(-tilt - .07f * (speed - previousSpeed) / dt, -1, 1);
                waveSpeed += (65 * (target - wave) - 9 * waveSpeed) * dt;
                wave = Mathf.Clamp(wave + waveSpeed * dt, -1, 1);
                previousSpeed = speed;
            }
            else previousSpeed = wave = waveSpeed = 0;
            float weight = 100 * Mathf.Clamp01(Mathf.Min(shownFill, 1 - shownFill) * 2.75f);
            level.SetBlendShapeWeight(forwardWave, Mathf.Max(0, wave) * weight);
            level.SetBlendShapeWeight(backWave, Mathf.Max(0, -wave) * weight);
            lastPosition = transform.position;
            motionReady = true;
        }

        void Awake() => Initialize();

        void Initialize()
        {
            if (model) return;
            var source = Resources.Load<GameObject>(ModelKey);
            clip = Resources.LoadAll<AnimationClip>(ModelKey).FirstOrDefault(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal));
            if (!source || !clip) throw new InvalidOperationException("CandyJuiceReload needs its included Generic FBX and clip.");
            model = Instantiate(source, transform, false);
            level = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r =>
                r.sharedMesh && FindFill(r.sharedMesh) >= 0);
            if (!level) throw new InvalidOperationException("Imported juice reservoir is missing its Fill morph.");
            fillIndex = FindFill(level.sharedMesh);
            forwardWave = FindShape(level.sharedMesh, "WaveForward");
            backWave = FindShape(level.sharedMesh, "WaveBack");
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
            paint = new MaterialPropertyBlock();
            SetupSurfaces();
            SetColors(shellColor, juiceColor);
            ShowIdle(initialFill);
        }

        static int FindFill(Mesh mesh) => FindShape(mesh, "Fill");

        static int FindShape(Mesh mesh, string shape)
        {
            for (int i = 0; i < mesh.blendShapeCount; i++)
            {
                var name = mesh.GetBlendShapeName(i);
                if (name == shape || name.EndsWith("." + shape, StringComparison.Ordinal)) return i;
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

        void OnDisable() { followingReload = false; motionReady = false; if (graph.IsValid()) ShowIdle(shownFill); }

        void SetupSurfaces()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) throw new InvalidOperationException("The candy juice preview requires URP/Lit.");
            string[] names = { "Barrel", "Shell", "Grip", "Edge", "Juice", "Trigger", "Stopper" };
            if (materials == null || !materials[0])
            {
                materials = new Material[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    var m = materials[i] = new Material(shader) { name = "Water pistol " + names[i] };
                    m.SetFloat("_Smoothness", i == 2 ? .57f : .84f);
                    if (i >= 4) continue;
                    m.SetFloat("_Surface", 1);
                    m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    m.SetFloat("_ZWrite", 0);
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.renderQueue = (int)RenderQueue.Transparent + i;
                }
            }
            surfaces = model.GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in surfaces)
            {
                string n = renderer.sharedMaterial ? renderer.sharedMaterial.name.ToLowerInvariant() : "";
                int role = n.Contains("juice") ? 4 : n.Contains("plunger") ? 5 : n.Contains("stopper") ? 6 :
                    n.Contains("barrel wall") ? 0 : n.Contains("grip") || n.Contains("checkering") ? 2 :
                    n.Contains("return") || n.Contains("dense") ? 3 : 1;
                renderer.sharedMaterial = materials[role];
            }
        }

        public void SetColors(Color player, Color juice)
        {
            shellColor = player; juiceColor = juice;
            if (surfaces == null) return;
            foreach (var surface in surfaces)
            {
                int role = Array.IndexOf(materials, surface.sharedMaterial);
                Color tint = role switch
                {
                    4 => juice, 5 => new Color(1, .32f, .025f), 6 => new Color(.04f, .34f, .85f),
                    _ => Color.Lerp(player, Color.white, .12f)
                };
                tint.a = role switch { 0 => .055f, 1 => .14f, 2 => .19f, 3 => .42f, _ => 1 };
                surface.GetPropertyBlock(paint);
                paint.SetColor("_BaseColor", tint);
                surface.SetPropertyBlock(paint);
            }
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
