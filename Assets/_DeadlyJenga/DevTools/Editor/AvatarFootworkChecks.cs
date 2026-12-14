using System;
using System.Collections;
using System.IO;
using System.Reflection;
using DeadlyJenga.CandyPlayers;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class AvatarFootworkChecks
    {
        const string Key = "AvatarFootworkChecks";
        const float Dt = 1f / 30;
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        static AvatarFootworkChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                SessionState.SetBool(Key, false);
                new GameObject(Key).AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Run());
            };
        }

        public static void RunBatch()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch only");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        static IEnumerator Run()
        {
            using var trial = Trial();
            while (true)
            {
                try { if (!trial.MoveNext()) break; }
                catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(2); yield break; }
                yield return trial.Current;
            }
            EditorApplication.Exit(0);
        }

        static System.Collections.Generic.IEnumerator<object> Trial()
        {
            Time.captureFramerate = 30;
            var prefab = Resources.Load<CandyPlayerRig>("CandyPlayerVisual");
            var before = Object.Instantiate(prefab);
            var after = Object.Instantiate(prefab);
            typeof(CandyPlayerRig).GetField("legacyFootwork", Private).SetValue(before, true);
            var sprint = typeof(CandyAvatarFrame).GetField("sprinting", Private);
            before.SetColor(7);
            after.SetColor(7);
            var camera = new GameObject("Side by side").AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 1.37f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.08f, .15f, .21f);
            var target = new RenderTexture(864, 480, 24);
            camera.targetTexture = target;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var light = new GameObject("Key").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(48, -145, 0);
            light.intensity = 1.35f;
            light.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.58f, .65f, .75f);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0, -.1f, 0);
            floor.transform.localScale = new Vector3(40, .2f, 40);
            floor.layer = DeadlyJenga.Core.Layers.Surface;
            floor.GetComponent<Renderer>().material.color = new Color(.32f,.39f,.47f);
            for (int i = -12; i <= 12; i++)
            {
                var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
                line.GetComponent<Collider>().enabled = false;
                line.transform.localScale = new Vector3(20,.002f,.013f);
                line.transform.position = new Vector3(0,0,i*.5f);
            }
            Physics.SyncTransforms();
            var origin = Vector3.zero;
            float peakLift = 0, yawError = 180, peakLean = 0;
            int held = 0, pivotSteps = 0;
            var prior = new Vector3[2];
            var trace = new System.Text.StringBuilder("sample,rootX,rootZ,yaw,leftX,leftZ,rightX,rightZ,leftY,rightY\n");
            for (int i = 0; i < 180; i++)
            {
                float yaw = i < 90 ? 0 : i < 138 ? 180 : 0;
                var facing = Quaternion.Euler(0,yaw,0);
                var velocity = i < 10 ? Vector3.zero : i < 35 ? Vector3.forward * 3.8f :
                    i < 49 ? Vector3.right * 3.1f : i < 67 ? Vector3.left * 3.1f :
                    i < 90 ? Vector3.forward * 3.8f : i < 116 ? Vector3.back * 3.8f : Vector3.zero;
                origin += velocity * Dt;
                float air = Mathf.Clamp01((i - 155) / 15f);
                float jump = 1.7f * air * (1 - air);
                var center = origin + Vector3.up * jump;
                camera.transform.position = origin + new Vector3(3.6f, 2.6f, 6);
                camera.transform.LookAt(origin + Vector3.up * 1.02f);
                var right = camera.transform.right * 1.17f;
                var sample = new CandyAvatarFrame { feet = center + right, head = center + right + Vector3.up * 1.6f,
                    headRotation = facing, scale = 1 };
                object boxed = sample;
                sprint.SetValue(boxed, velocity.magnitude > 3.5f);
                sample = (CandyAvatarFrame)boxed;
                sample.left = Hand(-1);
                sample.right = Hand(1);
                CandyHandPose Hand(int side) => new CandyHandPose
                {
                    position = center + right + facing * new Vector3(side*.29f,.87f,.14f),
                    rotation = facing, skeletonTracked = true, skeleton = CandyHandSkeleton.Rest(side < 0,.33f)
                };
                after.ApplyFrame(sample, jump == 0, Dt);
                var control = sample;
                control.feet -= right*2;
                control.head -= right*2;
                control.left.position -= right*2;
                control.right.position -= right*2;
                before.ApplyFrame(control, jump == 0, Dt);
                var left = after.AppearanceBone(10).position;
                var foot = after.AppearanceBone(13).position;
                trace.AppendLine(FormattableString.Invariant($"{i},{center.x},{center.z},{after.transform.eulerAngles.y},{left.x},{left.z},{foot.x},{foot.z},{left.y},{foot.y}"));
                if (i >= 12 && i < 115)
                {
                    if (Vector3.Distance(left, prior[0]) < .002f || Vector3.Distance(foot, prior[1]) < .002f) held++;
                    peakLift = Mathf.Max(peakLift, Mathf.Max(left.y, foot.y) - .075f);
                    peakLean = Mathf.Max(peakLean, Vector3.Angle(after.ChestBone.up, Vector3.up));
                }
                if (i >= 138 && i < 155 && Mathf.Max(left.y, foot.y) > .105f) pivotSteps++;
                if (i == 107) yawError = Mathf.Abs(Mathf.DeltaAngle(after.transform.eulerAngles.y, yaw));
                prior[0] = left;
                prior[1] = foot;
                after.ApplyFrame(sample, jump == 0, 0);
                if ((after.AppearanceBone(10).position - left).magnitude > .002f)
                    throw new InvalidOperationException("Duplicate camera read advanced stance");
                if (i % 2 == 0)
                {
                    camera.Render();
                    var previous = RenderTexture.active;
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                    RenderTexture.active = previous;
                    File.WriteAllBytes(ProjectPath.Report($"Footwork-{i:000}.png"),pixels.EncodeToPNG());
                }
                yield return null;
            }
            File.WriteAllText(ProjectPath.Report("Footwork.csv"),trace.ToString());
            Debug.Log($"Footwork samples held={held}/103 peakLift={peakLift:F3} lean={peakLean:F2} pivot={pivotSteps} yawError={yawError:F2}");
            if (held < 35 || pivotSteps < 3 || peakLift < .08f || peakLean < 6 || yawError > 20)
                throw new InvalidOperationException("Missing plant, swing, bank or reversal");
            Debug.Log("PASS Desktop avatar footwork, sprint, strafe, reversal, turn steps and repeated presentation");
        }
    }
}
