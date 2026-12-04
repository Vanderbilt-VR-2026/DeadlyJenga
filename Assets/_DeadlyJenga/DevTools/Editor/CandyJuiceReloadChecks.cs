using System;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class CandyJuiceReloadChecks
    {
        const string Key = "CandyJuiceReloadChecks";
        static CandyJuiceReloadChecks() => EditorApplication.playModeStateChanged += OnState;

        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !ValidationRunGate.TryAcquire(Key))
                throw new InvalidOperationException("Validation editor already busy.");
            SessionState.SetBool(Key, true);
            SessionState.SetInt(Key + "Exit", 1);
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode) EditorApplication.delayCall += Check;
            if (state != PlayModeStateChange.EnteredEditMode) return;
            SessionState.SetBool(Key, false);
            ValidationRunGate.Release(Key);
            int code = SessionState.GetInt(Key + "Exit", 1);
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
            }
            else if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Check()
        {
            GameObject instance = null;
            string report = "CandyJuiceReload.report.txt";
            try
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPath.Find("CandyJuiceReload.prefab"));
                instance = UnityEngine.Object.Instantiate(prefab);
                var view = instance.GetComponent<CandyJuiceReloadView>();
                var mesh = instance.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.sharedMesh.blendShapeCount == 1);
                var lid = instance.GetComponentsInChildren<Transform>().Single(t => t.name == "StopperHinge");
                var rest = lid.localRotation;
                foreach (var range in new[] { new Vector2(0, 1), new Vector2(.25f, 1), new Vector2(.75f, .9f) })
                {
                    view.ShowReload(range.x, range.y, .1f);
                    ExpectFill(mesh, range.x);
                    view.ShowReload(range.x, range.y, (33 + 14 * (range.y - range.x)) / 30);
                    ExpectFill(mesh, (range.x + range.y) * .5f);
                    if (!view.SupportHandGrip || view.SupportHandWeight < .99f || Quaternion.Angle(rest, lid.localRotation) < 25)
                        throw new Exception("Pour pose or support-hand target missing.");
                    view.ShowReload(range.x, range.y, CandyJuiceReloadView.Duration(range.x, range.y));
                    ExpectFill(mesh, range.y);
                    if (Quaternion.Angle(rest, lid.localRotation) > 1 || view.SupportHandWeight > .01f)
                        throw new Exception("Stopper or hand weight did not return to rest.");
                }
                view.ShowReload(.1f, .8f, 1.3f);
                view.ShowIdle(.33f);
                ExpectFill(mesh, .33f);
                view.ShowReload(.8f, .8f, 0);
                ExpectFill(mesh, .8f);
                var shots = instance.GetComponent<CandyWaterPistolShots>();
                VerifyBinding(view, "sampled", shots, "SampleReservoir");
                VerifyBinding(shots, "bindActor", view, "BindActor");
                foreach (var cue in new[] { "fire", "slosh-low", "slosh", "slosh-high", "open", "pour-loop", "seat" })
                {
                    var sound = DeadlyJenga.CandyAudio.CandyWeaponSuite.DescribeHandling("water-pistol", cue);
                    if (sound?.variants?.Length != 4 || sound.loop != (cue == "pour-loop"))
                        throw new Exception("Invalid water pistol audio cue: " + cue);
                }
                var trails = instance.AddComponent<CandyBulletTrails>();
                shots.PresentShot(trails, Vector3.zero, new[]{Vector3.forward * 5}, 1);
                if (trails.ActiveCount != 1) throw new Exception("Water pistol did not emit a tracer.");
                var head = instance.GetComponentsInChildren<Transform>().Single(t => t.name == "Visual bullet head");
                if (head.localScale.x > .02f) throw new Exception("Unexpected water pistol projectile profile.");
                File.WriteAllText(report, "PASS: water pistol shot and narrow tracer, imported prefab, empty refill, partial start and target, hand target, lid, cancel and zero pour.");
                SessionState.SetInt(Key + "Exit", 0);
            }
            catch (Exception ex) { File.WriteAllText(report, "FAIL: " + ex); Debug.LogException(ex); }
            finally
            {
                if (instance) UnityEngine.Object.Destroy(instance);
                EditorApplication.ExitPlaymode();
            }
        }

        static void VerifyBinding(UnityEngine.Object source, string field, UnityEngine.Object target, string method)
        {
            var data = new SerializedObject(source);
            var call = data.FindProperty(field + ".m_PersistentCalls.m_Calls").GetArrayElementAtIndex(0);
            if (call.FindPropertyRelative("m_Target").objectReferenceValue != target ||
                call.FindPropertyRelative("m_MethodName").stringValue != method)
                throw new Exception("Missing refill binding for " + method);
        }

        static void ExpectFill(SkinnedMeshRenderer mesh, float amount)
        {
            if (Mathf.Abs(mesh.GetBlendShapeWeight(0) - amount * 100) > .1f)
                throw new Exception("Unexpected liquid level for " + amount);
        }
    }
}
