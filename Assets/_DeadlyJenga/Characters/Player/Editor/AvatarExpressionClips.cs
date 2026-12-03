using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.CandyPlayers.Editor
{
    // Produces bindings for a single renderer. The caller places the clip on its cosmetic leaf.
    public static class AvatarExpressionClips
    {
        static readonly string[] Shapes = { "BlinkLeft", "BlinkRight", "BrowLift", "Smile" };

        [Serializable] class Samples
        {
            public int version;
            public float fps;
            public Sample[] samples;
        }

        [Serializable] class Sample { public float[] weights; }

        [MenuItem("Deadly Jenga/Avatar/Create expression clip from selection")]
        static void CreateFromSelection()
        {
            var json = Selection.objects.OfType<TextAsset>().SingleOrDefault();
            var meshes = Selection.objects.Select(AssetDatabase.GetAssetPath).Distinct()
                .SelectMany(AssetDatabase.LoadAllAssetsAtPath).OfType<Mesh>().Distinct().ToArray();
            if (!json || meshes.Length != 1)
                throw new InvalidOperationException("Select an expression JSON and the single-mesh expression FBX together.");
            var clip = Create(json.text, meshes[0]);
            try
            {
                var path = AssetDatabase.GenerateUniqueAssetPath(Path.ChangeExtension(AssetDatabase.GetAssetPath(json), ".anim"));
                AssetDatabase.CreateAsset(clip, path);
                Selection.activeObject = clip;
            }
            finally
            {
                if (!AssetDatabase.Contains(clip)) UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        static AnimationClip Create(string json, Mesh mesh)
        {
            var data = JsonUtility.FromJson<Samples>(json);
            if (data == null || data.version != 1 || !(data.fps > 0 && data.fps <= 240) ||
                data.samples == null || data.samples.Length < 2 || data.samples.Length > 3601)
                throw new ArgumentException("Invalid expression version, sample rate or duration.");
            foreach (var sample in data.samples)
                if (sample?.weights == null || sample.weights.Length != Shapes.Length ||
                    sample.weights.Any(w => !(w >= 0 && w <= 1)))
                    throw new ArgumentException("Each frame requires four normalized weights.");

            // Importers can prefix shape names. Bind to the exact names on this mesh.
            var names = Enumerable.Range(0, mesh.blendShapeCount).Select(mesh.GetBlendShapeName).ToArray();
            var bindings = Shapes.Select(shape => names.Single(name => name == shape ||
                name.EndsWith("." + shape, StringComparison.Ordinal))).ToArray();
            var clip = new AnimationClip { frameRate = data.fps };
            for (int channel = 0; channel < bindings.Length; channel++)
            {
                var frames = new Keyframe[data.samples.Length];
                for (int i = 0; i < frames.Length; i++)
                    frames[i] = new Keyframe(i / data.fps, 100 * data.samples[i].weights[channel]);
                var curve = new AnimationCurve(frames);
                for (int i = 0; i < frames.Length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                }
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(SkinnedMeshRenderer),
                    "blendShape." + bindings[channel]), curve);
            }
            return clip;
        }

        // Isolated in-memory fixture. Exercises the same clip builder as the menu command.
        public static void VerifyBatch()
        {
            var anchor = new GameObject("Moving head");
            var leaf = new GameObject("Expression surface");
            var hand = new GameObject("Moving hand");
            leaf.transform.SetParent(anchor.transform, false);
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
            var deltas = new Vector3[3];
            foreach (var name in Shapes) mesh.AddBlendShapeFrame(name, 100, deltas, deltas, deltas);
            var renderer = leaf.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            AnimationClip clip = null;
            try
            {
                clip = Create("{\"version\":1,\"fps\":30,\"samples\":[{\"weights\":[0,0,0,0]},{\"weights\":[1,0.5,0.25,0]}]}", mesh);
                var curves = AnimationUtility.GetCurveBindings(clip);
                if (curves.Length != Shapes.Length || curves.Any(c => c.type != typeof(SkinnedMeshRenderer) ||
                    c.path != "" || !Shapes.Contains(c.propertyName.Substring("blendShape.".Length))) ||
                    AnimationUtility.GetObjectReferenceCurveBindings(clip).Length != 0)
                    throw new InvalidOperationException("Unexpected clip bindings.");
                for (int i = 0; i <= 10; i++)
                {
                    anchor.transform.position = new Vector3(i, 2, 3);
                    hand.transform.position = new Vector3(4, i, 6);
                    clip.SampleAnimation(leaf, i / 300f);
                    if (Mathf.Abs(renderer.GetBlendShapeWeight(0) - 10 * i) > .02f ||
                        anchor.transform.position != new Vector3(i, 2, 3) ||
                        hand.transform.position != new Vector3(4, i, 6) || leaf.transform.localPosition != Vector3.zero)
                        throw new InvalidOperationException("Unexpected playback or pose change.");
                }
                Debug.Log("Avatar expression clip passed four renderer-only bindings and eleven moving-anchor samples.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(anchor);
                UnityEngine.Object.DestroyImmediate(hand);
                UnityEngine.Object.DestroyImmediate(mesh);
                if (clip) UnityEngine.Object.DestroyImmediate(clip);
            }
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
