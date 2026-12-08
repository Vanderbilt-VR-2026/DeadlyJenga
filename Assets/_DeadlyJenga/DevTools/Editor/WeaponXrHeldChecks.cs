using System;
using System.Collections;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using SimRig = DeadlyJenga.DevTools.Editor.TrailerStudio.StudioAcceptance.XrDevices;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class WeaponXrHeldChecks
    {
        const string Key = "WeaponXrHeldChecks";
        const string HandPreference = "CandyBlaster.LeftHanded";
        const string ModePreference = XRSimulationManager.ControlModePrefKey;
        static string Report => ProjectPath.Report("WeaponXrHeldChecks.txt");
        static int errors;

        [Serializable]
        sealed class Saved
        {
            public SceneSetup[] scenes;
            public string choices;
            public bool background, fromLobby, local;
            public int controlMode, hand;
        }

        static WeaponXrHeldChecks() => EditorApplication.playModeStateChanged += OnPlayMode;

        public static void RunGrenadeLauncher()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Use an idle checked project with saved scenes.");

            var saved = new Saved {
                scenes = EditorSceneManager.GetSceneManagerSetup(), choices = JsonUtility.ToJson(SpectatorRecordingPlan.Current()),
                background = Application.runInBackground, fromLobby = MatchSetup.FromLobby, local = MatchSetup.StartLocalSession,
                controlMode = PlayerPrefs.GetInt(ModePreference, -1), hand = PlayerPrefs.GetInt(HandPreference, -1)
            };
            File.WriteAllText(Report, $"Actual Game.unity with simulated headset and two tracked controllers. Unity {Application.unityVersion}\n");
            SessionState.SetString(Key + ".saved", JsonUtility.ToJson(saved));
            SessionState.SetBool(Key, true);
            SessionState.SetBool(Key + ".passed", false);
            try
            {
                PlayerPrefs.SetInt(ModePreference, XRSimulationManager.VRHeadset);
                Application.runInBackground = true;
                MatchSetup.MapId = "castle";
                MatchSetup.ModeId = "demo";
                MatchSetup.FromLobby = true;
                MatchSetup.StartLocalSession = false;
                MatchSetup.BotTarget = 0;
                MatchSetup.HandCount = 0;
                EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
                EditorApplication.EnterPlaymode();
            }
            catch (Exception error)
            {
                Append("FAIL setup " + error);
                try { Restore(); }
                catch (Exception cleanup) { Append("FAIL cleanup " + cleanup); }
                Finish(2);
            }
        }

        static void OnPlayMode(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                errors = 0;
                Application.logMessageReceived += OnLog;
                new GameObject("Weapon XR witness").AddComponent<TidalCheckDriver>().StartCoroutine(Drive());
            }
            if (state != PlayModeStateChange.EnteredEditMode) return;
            Application.logMessageReceived -= OnLog;
            bool passed = SessionState.GetBool(Key + ".passed", false);
            try { Restore(); }
            catch (Exception error) { Append("FAIL cleanup " + error); passed = false; }
            Append($"COMPLETE passed={passed} errors={errors}");
            Finish(passed ? 0 : 2);
        }

        static void Restore()
        {
            SessionState.SetBool(Key, false);
            var saved = JsonUtility.FromJson<Saved>(SessionState.GetString(Key + ".saved", ""));
            RestorePreference(ModePreference, saved.controlMode);
            RestorePreference(HandPreference, saved.hand);
            PlayerPrefs.Save();
            Application.runInBackground = saved.background;
            SpectatorVideoCapture.ApplyChoices(JsonUtility.FromJson<SpectatorRecordingPlan>(saved.choices));
            MatchSetup.StartLocalSession = saved.local;
            MatchSetup.FromLobby = saved.fromLobby;
            if (saved.scenes.Any(scene => !string.IsNullOrEmpty(scene.path))) EditorSceneManager.RestoreSceneManagerSetup(saved.scenes);
        }

        static void RestorePreference(string name, int value)
        {
            if (value < 0) PlayerPrefs.DeleteKey(name);
            else PlayerPrefs.SetInt(name, value);
        }

        static void Finish(int code)
        {
            if (SessionState.GetString("DJWarm.id", "") == "") { EditorApplication.Exit(code); return; }
            Directory.CreateDirectory("Logs/Warm");
            File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
        }

        static void OnLog(string message, string trace, LogType type)
        {
            if (type is not (LogType.Error or LogType.Exception or LogType.Assert)) return;
            if (trace.Contains("UnityEditor.Search.SearchDatabase") || trace.Contains("UnityEditor.AsyncHTTPClient")) return;
            errors++;
            Append("ERROR " + message);
        }

        static void Append(string line) => File.AppendAllText(Report, line + Environment.NewLine);

        static void Require(bool ok, string label)
        {
            Append((ok ? "PASS " : "FAIL ") + label);
            if (!ok) throw new InvalidOperationException(label);
        }

        static IEnumerator Drive()
        {
            var originalHead = SimRig.head;
            var originalLeft = SimRig.left;
            var originalRight = SimRig.right;
            using var steps = (IDisposable)Observe();
            var observations = (IEnumerator)steps;
            bool passed = true;
            while (true)
            {
                try { if (!observations.MoveNext()) break; }
                catch (Exception error) { Append("FAIL " + error); passed = false; break; }
                yield return observations.Current;
            }
            SimRig.Stop();
            SimRig.head = originalHead;
            SimRig.left = originalLeft;
            SimRig.right = originalRight;
            SessionState.SetBool(Key + ".passed", passed && errors == 0);
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Observe()
        {
            Append($"Fixture MVID {typeof(WeaponXrHeldChecks).Module.ModuleVersionId}; Characters MVID {typeof(CandyEquipment).Module.ModuleVersionId}");
            var until = Time.realtimeSinceStartup + 60;
            while (!(Services.Session is CastlePlaySession ready && ready.Modes && ready.Survivor()) && Time.realtimeSinceStartup < until)
                yield return null;
            var session = Services.Session as CastlePlaySession;
            var survivor = session ? session.Survivor() : null;
            Require(survivor && survivor.Alive && session.Modes && Services.World != null, "Production Cargo Demo and live local survivor initialized");
            session.SetMenu(false);
            var avatar = survivor.GetComponent<CandyPlayerAvatar>();
            var equipment = survivor.GetComponent<CandyEquipment>();
            var playerSimulator = PcSimulatedVR.Instance;
            // The explicit test pair owns input in this Play Mode; no other simulated devices feed the pose.
            if (playerSimulator) playerSimulator.enabled = false;
            SimRig.head = new Pose(new Vector3(0, 1.45f, 0), Quaternion.identity);
            int inputUpdatesBefore = SimRig.seenUpdates;
            SimRig.Start();
            if (!survivor.HasInputFocus) survivor.SendMessage("OnApplicationFocus", true, SendMessageOptions.RequireReceiver);
            until = Time.realtimeSinceStartup + 12;
            while ((!survivor.IsVR || !survivor.HasInputFocus || !HybridXRInput.ControllerTracked(true) || !HybridXRInput.ControllerTracked(false)) && Time.realtimeSinceStartup < until)
                yield return null;
            Require(survivor.IsVR && survivor.HasInputFocus && avatar.viewCamera && avatar.Rig && SimRig.seenUpdates > inputUpdatesBefore &&
                HybridXRInput.ControllerTracked(true) && HybridXRInput.ControllerTracked(false), "Normal player loop received both tracked simulated controllers and retained VR presentation");
            Require(((IDemoEquipmentControls)session.Modes).GiveEquipment(EquipmentKind.GrenadeLauncher), "Actual Demo grant equipped Sugar Corps grenade launcher");
            var inventory = (IEquipmentRuntime)session.Modes;
            survivor.InputSuspended = false;

            foreach (bool left in new[] { false, true })
            {
                equipment.SetWeaponHand(left);
                Require(inventory.RequestEquipment(true, left, false), "Production draw accepted for " + (left ? "left" : "right") + " dominant hand");
                foreach (bool raise in new[] { false, true })
                {
                    string label = (left ? "left" : "right") + (raise ? "-raised" : "-low");
                    var wrist = new Pose(new Vector3(left ? -.22f : .22f, raise ? -.16f : -.40f, raise ? .39f : .30f), Quaternion.identity);
                    var support = new Pose(new Vector3(left ? -.09f : .09f, wrist.position.y + .02f, wrist.position.z + .34f), Quaternion.identity);
                    SimRig.left = left ? wrist : support;
                    SimRig.right = left ? support : wrist;
                    SimRig.leftGrip = !left && raise;
                    SimRig.rightGrip = left && raise;
                    float settle = Time.time + .75f;
                    until = Time.realtimeSinceStartup + 10;
                    while (Time.time < settle && Time.realtimeSinceStartup < until) yield return null;
                    Require(Time.time >= settle && equipment.Equipment.drawn && equipment.Equipment.leftHanded == left,
                        label + " has a settled drawn weapon on the requested side");
                    Record(avatar, equipment, left, label);
                }
            }
        }

        static void Record(CandyPlayerAvatar avatar, CandyEquipment equipment, bool left, string label)
        {
            var model = equipment.transform.Find("Visual - GrenadeLauncher");
            Require(model && model.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r.gameObject.activeInHierarchy), label + " actual held model is visible");
            var view = avatar.viewCamera;
            var muzzle = equipment.MuzzlePose;
            var forward = muzzle.rotation * Vector3.forward;
            var eye = view.transform.position;
            var palm = avatar.Rig.AppearanceBone(left ? 4 : 7);
            var elbow = avatar.Rig.AppearanceBone(left ? 3 : 6);
            var shoulder = avatar.Rig.AppearanceBone(left ? 2 : 5);
            var supportPalm = avatar.Rig.AppearanceBone(left ? 7 : 4);
            var finger = avatar.Rig.AppearanceBone(left ? 19 : 34);
            var tracked = avatar.tracking.WorldHand(left);
            float wristDrift = Vector3.Distance(palm.position, tracked.position) / avatar.LastFrame.scale;
            Append($"OBSERVE {label} normalized wrist drift {wristDrift:F4} m");
            Require(tracked.tracked && wristDrift < .085f,
                label + " rendered wrist remains anchored to the dominant controller");
            var sight = CandyGunSights.OpenSightAligned(eye, view.transform.forward, muzzle, equipment.Equipment, avatar.LastFrame.scale);
            var rearGrip = model.InverseTransformPoint(palm.position);
            Require(Mathf.Abs(rearGrip.y + .064f) <= .016f && Mathf.Abs(rearGrip.z) <= .045f,
                label + " dominant wrist sits alongside the middle of the actual rear grip");
            if (label.EndsWith("-raised", StringComparison.Ordinal))
            {
                var frontGrip = model.InverseTransformPoint(supportPalm.position);
                Require(Mathf.Abs(frontGrip.y + .064f) <= .026f && Mathf.Abs(frontGrip.z - .515f) <= .050f,
                    label + " support hand sits alongside the actual foregrip");
            }            string Local(Transform t) => model.InverseTransformPoint(t.position).ToString("F4");
            Append($"OBSERVE {label} frame {Time.frameCount} inputFrames {SimRig.seenUpdates} sight {sight} modelPalm {Local(palm)} modelSupport {Local(supportPalm)} modelIndexDistal {Local(finger)} " +
                $"worldWrist {palm.position:F4} elbow {elbow.position:F4} shoulder {shoulder.position:F4} wristTwist {palm.rotation.eulerAngles:F1} " +
                $"eyeMuzzle {Vector3.Distance(eye, muzzle.position):F3} axisAngle {Vector3.Angle(view.transform.forward, forward):F2}");
            if (label.EndsWith("-low", StringComparison.Ordinal))
                Require(Vector3.Angle(tracked.rotation * Vector3.forward, forward) < 15f,
                    label + " one-handed muzzle follows the tracked grip axes");
            Require(Vector3.Dot(muzzle.position - eye, view.transform.forward) > view.nearClipPlane,
                label + " muzzle remains beyond the actual eye near plane");
            Require(Vector3.Distance(elbow.position, palm.position) > .05f && Vector3.Distance(shoulder.position, elbow.position) > .05f,
                label + " has finite distinct live shoulder, elbow and wrist anchors");
            Capture(view, "GrenadeLauncher-XR-" + label + "-eye.png");
            var reviewer = new GameObject("Live launcher pose detail camera").AddComponent<Camera>();
            try
            {
                reviewer.CopyFrom(view);
                reviewer.enabled = false;
                reviewer.fieldOfView = 46;
                var detail = Vector3.Lerp(shoulder.position, model.position + model.forward * .29f, .70f);
                var side = left ? -1f : 1f;
                reviewer.transform.position = detail + (view.transform.right * side * 1.03f + view.transform.forward * .27f + Vector3.up * .24f) * avatar.LastFrame.scale;
                reviewer.transform.LookAt(detail);
                Capture(reviewer, "GrenadeLauncher-XR-" + label + "-forearm.png");
            }
            finally { Object.Destroy(reviewer.gameObject); }
        }

        static void Capture(Camera camera, string name)
        {
            var rt = RenderTexture.GetTemporary(1280, 720, 24);
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var additional = camera.GetUniversalAdditionalCameraData();
            var wasXr = additional.allowXRRendering;
            var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = rt;
                additional.allowXRRendering = false;
                camera.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                File.WriteAllBytes(ProjectPath.Report(name), image.EncodeToPNG());
                Append("CAPTURE " + name + (name.EndsWith("-eye.png", StringComparison.Ordinal) ? " simulated headset center eye" : " live pose review angle"));
            }
            finally
            {
                additional.allowXRRendering = wasXr;
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(image);
            }
        }
    }
}
