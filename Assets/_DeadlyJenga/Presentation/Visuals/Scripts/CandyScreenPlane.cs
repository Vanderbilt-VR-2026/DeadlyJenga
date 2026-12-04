using UnityEngine;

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

        // In VR the screen effect is drawn by a plain quad on the head camera instead of a world-space canvas.
        // Canvas planes with these screen shaders never showed in the Quest APK (Q11, Q77); mesh renderers with
        // stereo-instanced shaders are what every other on-device effect uses.
        public static MeshRenderer ShowQuad(ref MeshRenderer quad, Material material, Camera camera, string name)
        {
            if (!quad)
            {
                var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
                go.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                quad = go.GetComponent<MeshRenderer>();
                quad.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                quad.receiveShadows = false;
                quad.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                quad.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                quad.allowOcclusionWhenDynamic = false;
            }
            var t = quad.transform;
            if (t.parent != camera.transform) t.SetParent(camera.transform, false);
            int layer = camera.gameObject.layer;
            if ((camera.cullingMask & (1 << layer)) == 0)
                for (int i = 0; i < 32; i++)
                    if ((camera.cullingMask & (1 << i)) != 0) { layer = i; break; }
            if (quad.gameObject.layer != layer) quad.gameObject.layer = layer;
            if (quad.sharedMaterial != material) quad.sharedMaterial = material;
            float depth = camera.nearClipPlane + Mathf.Min(.12f, (camera.farClipPlane - camera.nearClipPlane) * .5f);
            // Oversized on purpose: the shaders use per-eye screen UVs, and pixels outside the view cost nothing.
            var extent = Extent(camera, depth) * 1.6f;
            var scale = camera.transform.lossyScale;
            t.localPosition = new Vector3(0, 0, depth / Mathf.Max(.0001f, Mathf.Abs(scale.z)));
            t.localRotation = Quaternion.identity;
            t.localScale = new Vector3(extent.x * 2 / Mathf.Max(.0001f, Mathf.Abs(scale.x)),
                extent.y * 2 / Mathf.Max(.0001f, Mathf.Abs(scale.y)), 1);
            quad.enabled = true;
            return quad;
        }

        public static void HideQuad(MeshRenderer quad) { if (quad) quad.enabled = false; }

        // Half size of the view at this depth, covering both eyes. Falls back to the camera's own field of
        // view when the stereo matrices are not ready (they can be zero or NaN before the first XR frame).
        static Vector2 Extent(Camera camera, float depth)
        {
            float half = depth * Mathf.Tan(Mathf.Clamp(camera.fieldOfView, 30, 150) * .5f * Mathf.Deg2Rad);
            var extent = new Vector2(half * Mathf.Max(.5f, camera.aspect), half);
            if (!camera.stereoEnabled) return extent;
            for (int eye = 0; eye < 2; eye++)
            {
                var projection = eye == 0 ? Camera.MonoOrStereoscopicEye.Left : Camera.MonoOrStereoscopicEye.Right;
                for (int corner = 0; corner < 4; corner++)
                {
                    var point = camera.ViewportToWorldPoint(new Vector3(corner & 1, corner >> 1, depth), projection);
                    var local = Quaternion.Inverse(camera.transform.rotation) * (point - camera.transform.position);
                    if (!float.IsFinite(local.x) || !float.IsFinite(local.y)) continue;
                    var size = new Vector2(Mathf.Abs(local.x), Mathf.Abs(local.y));
                    if (size.x > depth * 6 || size.y > depth * 6) continue;
                    extent = Vector2.Max(extent, size);
                }
            }
            return extent;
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
