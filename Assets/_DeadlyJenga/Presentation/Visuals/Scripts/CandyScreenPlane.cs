using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.Presentation
{
    internal static class CandyScreenPlane
    {
        public static void Configure(Canvas canvas, Camera camera, bool vr)
        {
            var mode = vr ? RenderMode.WorldSpace : RenderMode.ScreenSpaceOverlay;
            if (canvas.renderMode != mode) canvas.renderMode = mode;
            canvas.worldCamera = vr ? camera : null;
            if (vr) Fit((RectTransform)canvas.transform, camera);
        }
        // In VR the screen plane rides on the head camera (so it follows the final tracked pose)
        // and uses a layer that camera actually draws. On desktop it stays on the player.
        public static void Attach(Canvas canvas, Camera camera, Transform desktopParent, bool vr)
        {
            var parent = vr ? camera.transform : desktopParent;
            if (canvas.transform.parent != parent) canvas.transform.SetParent(parent, false);
            if (!vr) return;
            int layer = desktopParent ? desktopParent.gameObject.layer : camera.gameObject.layer;
            if ((camera.cullingMask & (1 << layer)) == 0) layer = camera.gameObject.layer;
            if ((camera.cullingMask & (1 << layer)) == 0)
                for (int i = 0; i < 32; i++)
                    if ((camera.cullingMask & (1 << i)) != 0) { layer = i; break; }
            foreach (var child in canvas.GetComponentsInChildren<Transform>(true))
                if (child.gameObject.layer != layer) child.gameObject.layer = layer;
        }

        // Screen effects (stamina, sprint, health, powerups) are drawn by one mesh on the player's camera, on PC
        // and in VR alike: an inside-out sphere around the head, so it fills every eye's view whatever its
        // projection. The effect shaders work out where each pixel is from the view direction, not the canvas.
        // A screen-space canvas never reaches the Quest eyes, and the earlier VR quad (Q77) drew the effects at
        // the outer 10-13% of each eye buffer: outside the lens's clear area and inside the low-resolution
        // foveated rim, so on device they were effectively invisible (Q97).
        static readonly int HeadView = Shader.PropertyToID("_HeadView");
        // In VR the effect's "screen edge" sits at about 40 x 36 degrees from the centre of view (tangents),
        // well inside Quest 3's lenses, instead of at the very edge of each eye buffer.
        public const float VrHalfWidth = .84f, VrHalfHeight = .73f;
        // Lines are drawn this much wider in VR so the fixed-foveation and lens blur cannot erase them.
        public const float VrLineWidth = 1.8f;
        static Mesh shellMesh;
        // Each shell draws only for its own camera (not for scope, portrait or scene-view cameras near the head).
        static readonly Dictionary<MeshRenderer, Camera> owners = new Dictionary<MeshRenderer, Camera>();
        static readonly List<MeshRenderer> gone = new List<MeshRenderer>();
        static bool hooked;

        public static MeshRenderer ShowShell(ref MeshRenderer shell, Material material, Camera camera, string name, bool vr, int queue)
        {
            if (!shell)
            {
                var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                go.GetComponent<MeshFilter>().sharedMesh = ShellMesh();
                shell = go.GetComponent<MeshRenderer>();
                shell.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                shell.receiveShadows = false;
                shell.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                shell.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                shell.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                shell.allowOcclusionWhenDynamic = false;
            }
            var t = shell.transform;
            if (t.parent != camera.transform) t.SetParent(camera.transform, false);
            int layer = camera.gameObject.layer;
            if ((camera.cullingMask & (1 << layer)) == 0)
                for (int i = 0; i < 32; i++)
                    if ((camera.cullingMask & (1 << i)) != 0) { layer = i; break; }
            if (shell.gameObject.layer != layer) shell.gameObject.layer = layer;
            if (shell.sharedMaterial != material) shell.sharedMaterial = material;
            if (material.renderQueue != queue) material.renderQueue = queue;
            material.SetVector(HeadView, ViewFrame(camera, vr));
            owners[shell] = camera;
            if (!hooked) { hooked = true; RenderPipelineManager.beginCameraRendering += OnlyOwnCamera; }
            // Past the near plane even at the corners of a wide headset view; the eye stays well inside.
            float radius = Mathf.Max(.3f, camera.nearClipPlane * 8);
            if (camera.farClipPlane > .1f) radius = Mathf.Min(radius, camera.farClipPlane * .5f);
            var scale = camera.transform.lossyScale;
            t.localPosition = Vector3.zero;
            t.localRotation = Quaternion.identity;
            t.localScale = new Vector3(radius / Mathf.Max(.0001f, Mathf.Abs(scale.x)),
                radius / Mathf.Max(.0001f, Mathf.Abs(scale.y)), radius / Mathf.Max(.0001f, Mathf.Abs(scale.z)));
            shell.enabled = true;
            return shell;
        }

        public static void HideShell(MeshRenderer shell) { if (shell) shell.enabled = false; }

        static void OnlyOwnCamera(ScriptableRenderContext context, Camera camera)
        {
            foreach (var pair in owners)
            {
                if (!pair.Key) { gone.Add(pair.Key); continue; }
                pair.Key.forceRenderingOff = pair.Value != camera;
            }
            foreach (var shell in gone) owners.Remove(shell);
            gone.Clear();
        }

        // x, y: tangents of the view's half width and height; z: 1 = head-fixed lens view (VR), 0 = per-eye
        // screen UVs (PC, exactly the screen); w: line width multiplier.
        public static Vector4 ViewFrame(Camera camera, bool vr)
        {
            if (!vr) return new Vector4(0, 0, 0, 1);
            float tanY = Mathf.Tan(Mathf.Clamp(camera.fieldOfView, 20, 160) * .5f * Mathf.Deg2Rad);
            float tanX = tanY * Mathf.Clamp(camera.aspect, .5f, 3);
            // The simulated headset on PC can have a narrow lens; keep the edge inside whatever view there is.
            return new Vector4(Mathf.Min(VrHalfWidth, tanX * .9f), Mathf.Min(VrHalfHeight, tanY * .9f), 1, VrLineWidth);
        }

        // A unit sphere built in code (no imported or built-in mesh to go missing from a build).
        static Mesh ShellMesh()
        {
            if (shellMesh) return shellMesh;
            const int around = 32, rings = 16;
            var vertices = new Vector3[(around + 1) * (rings + 1)];
            var triangles = new int[around * rings * 6];
            for (int r = 0; r <= rings; r++)
            {
                float lat = Mathf.PI * r / rings - Mathf.PI * .5f;
                for (int a = 0; a <= around; a++)
                {
                    float lon = 2 * Mathf.PI * a / around;
                    vertices[r * (around + 1) + a] = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                }
            }
            int n = 0;
            for (int r = 0; r < rings; r++)
                for (int a = 0; a < around; a++)
                {
                    int i = r * (around + 1) + a, up = i + around + 1;
                    triangles[n++] = i; triangles[n++] = up; triangles[n++] = i + 1;
                    triangles[n++] = i + 1; triangles[n++] = up; triangles[n++] = up + 1;
                }
            shellMesh = new Mesh { name = "Head effect shell", vertices = vertices, triangles = triangles, hideFlags = HideFlags.DontSave };
            shellMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2);
            return shellMesh;
        }

        public static float Fit(RectTransform plane, Camera camera)
        {
            float depth = camera.nearClipPlane + Mathf.Min(.12f, (camera.farClipPlane - camera.nearClipPlane) * .5f);
            Vector2 extent = Vector2.zero;
            bool stereo = camera.stereoEnabled;
            for (int eye = 0; eye < (stereo ? 2 : 1); eye++)
            {
                var projection = !stereo ? Camera.MonoOrStereoscopicEye.Mono :
                    eye == 0 ? Camera.MonoOrStereoscopicEye.Left : Camera.MonoOrStereoscopicEye.Right;
                for (int corner = 0; corner < 4; corner++)
                {
                    var point = camera.ViewportToWorldPoint(new Vector3(corner & 1, corner >> 1, depth), projection);
                    var local = Quaternion.Inverse(camera.transform.rotation) * (point - camera.transform.position);
                    extent = Vector2.Max(extent, new Vector2(Mathf.Abs(local.x), Mathf.Abs(local.y)));
                }
            }
            var scale = plane.parent ? plane.parent.lossyScale : Vector3.one;
            plane.localScale = new Vector3(1 / Mathf.Max(.0001f, Mathf.Abs(scale.x)),
                1 / Mathf.Max(.0001f, Mathf.Abs(scale.y)), 1 / Mathf.Max(.0001f, Mathf.Abs(scale.z)));
            plane.SetPositionAndRotation(camera.transform.position + camera.transform.forward * depth, camera.transform.rotation);
            plane.sizeDelta = extent * 2.2f + Vector2.one * .03f;
            return plane.sizeDelta.x / plane.sizeDelta.y;
        }
    }
}
