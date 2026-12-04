using System;
using System.IO;
using System.Reflection;
using DeadlyJenga.CandyPlayers;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Before/after stills of the Q10 arm IK: every ArmPoses pose, front and three-quarter views.
    // "before" is the pre-Q10 arm math (CandyPlayerRig.legacyArms), "after" is the current rig.
    // Output: Logs/Validation/ArmPoses/<pose>-<before|after>-<front|three-quarter>.png
    public static class ArmPoseCaptures
    {
        const int Width = 900, Height = 900;
        static string Output => Path.GetFullPath("Logs/Validation/ArmPoses");

        [MenuItem("Tools/Deadly Jenga/Validation/Capture arm poses (before and after)")]
        public static int Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Arm captures need Edit Mode.");
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save scene edits first.");
            var legacy = typeof(CandyPlayerRig).GetField("legacyArms", BindingFlags.NonPublic | BindingFlags.Static);
            if (legacy == null) throw new InvalidOperationException("CandyPlayerRig.legacyArms not found");
            Directory.CreateDirectory(Output);
            var setup = EditorSceneManager.GetSceneManagerSetup();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            int written = 0;
            try
            {
                var rig = Object.Instantiate(Resources.Load<CandyPlayerRig>("CandyPlayerVisual"));
                rig.SetColor(2);
                rig.calibration = CandyAvatarCalibration.Current;
                var light = new GameObject("Arm studio sun").AddComponent<Light>();
                light.type = LightType.Directional; light.intensity = 2.1f; light.transform.rotation = Quaternion.Euler(30, 200, 0);
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.45f, .50f, .58f);
                var camera = new GameObject("Arm studio camera").AddComponent<Camera>();
                camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.07f, .11f, .17f);
                camera.nearClipPlane = .05f; camera.farClipPlane = 20; camera.fieldOfView = 34;
                camera.GetUniversalAdditionalCameraData().allowXRRendering = false;
                var views = new (string name, Vector3 position)[] { ("front", new Vector3(0, 1.25f, 3.1f)), ("three-quarter", new Vector3(2.2f, 1.55f, 2.2f)) };
                foreach (var pose in ArmPoses.All)
                    foreach (bool after in new[] { false, true })
                    {
                        legacy.SetValue(null, !after);
                        HandVisualRegression.ApplyPreviewPose(rig, pose.left, pose.right, 1, false, .35f, pose.leftRotation, pose.rightRotation);
                        foreach (var view in views)
                        {
                            camera.transform.position = view.position;
                            camera.transform.LookAt(new Vector3(0, 1.2f, .1f));
                            Capture(rig, camera, pose.name + "-" + (after ? "after" : "before") + "-" + view.name + ".png");
                            written++;
                        }
                    }
            }
            finally
            {
                legacy.SetValue(null, false);
                EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
            return written;
        }

        // Multiple poses in one editor tick otherwise reuse the previous GPU skinning result, so render a baked copy.
        static void Capture(CandyPlayerRig rig, Camera camera, string name)
        {
            var mesh = new Mesh(); rig.bodyRenderer.BakeMesh(mesh);
            var frozen = new GameObject("Baked arm pose", typeof(MeshFilter), typeof(MeshRenderer));
            frozen.transform.SetPositionAndRotation(rig.bodyRenderer.transform.position, rig.bodyRenderer.transform.rotation);
            frozen.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = frozen.GetComponent<MeshRenderer>(); renderer.sharedMaterial = rig.bodyRenderer.sharedMaterial;
            var properties = new MaterialPropertyBlock(); rig.bodyRenderer.GetPropertyBlock(properties); renderer.SetPropertyBlock(properties);
            rig.gameObject.SetActive(false);
            var target = new RenderTexture(Width, Height, 24); var prior = RenderTexture.active;
            try
            {
                camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
                var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0); image.Apply();
                File.WriteAllBytes(Path.Combine(Output, name), image.EncodeToPNG()); Object.DestroyImmediate(image);
            }
            finally
            {
                camera.targetTexture = null; RenderTexture.active = prior; target.Release(); Object.DestroyImmediate(target);
                Object.DestroyImmediate(frozen); Object.DestroyImmediate(mesh); rig.gameObject.SetActive(true);
            }
        }
    }
}
