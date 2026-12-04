using System.IO;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Q15b: the VR HUD's rig-shake filter. Builds a throwaway rig + camera + HUD canvas, configures
    // it the way every gameplay HUD is configured in VR, then steps the filter frame by frame
    // through head motion, steady walking and a simulated earthquake rig shake. No scene is saved.
    public static class HudShakeFilterChecks
    {
        const string Output = "Logs/Validation/HudShakeFilter";
        const float Dt = 1f / 72f;
        static bool failed;

        public static void Run()
        {
            failed = false;
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output, "report.txt"), "Q15b VR HUD rig-shake filter: edit-mode simulation at 72 Hz. No headset claim.\n");
            GameObject rigObject = null, hudObject = null;
            try
            {
                rigObject = new GameObject("HudShakeCheck Rig");
                var rig = rigObject.transform;
                var cameraObject = new GameObject("Camera", typeof(Camera));
                cameraObject.transform.SetParent(rig, false);
                var view = cameraObject.GetComponent<Camera>();
                hudObject = new GameObject("HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                var canvas = hudObject.GetComponent<Canvas>();
                CandyHudLayout.Configure(canvas, rig, view, true);
                var hud = hudObject.transform;
                var filter = hudObject.GetComponent<CandyHudShakeFilter>();
                Check(filter && filter.enabled && hud.parent == view.transform, "VR Configure attaches an enabled shake filter to the head-attached HUD");
                if (!filter) return;
                Vector3 basePosition = new Vector3(0, 0, 1.1f);
                filter.Step(Dt);

                // 1. Head motion inside a still rig: the HUD stays exactly where Configure put it.
                float worstHead = 0, worstTurn = 0;
                for (int i = 0; i < 144; i++)
                {
                    float t = i * Dt;
                    view.transform.localPosition = new Vector3(Mathf.Sin(t * 9f) * .25f, 1.6f + Mathf.Sin(t * 13f) * .1f, Mathf.Cos(t * 7f) * .2f);
                    view.transform.localRotation = Quaternion.Euler(Mathf.Sin(t * 5f) * 40f, Mathf.Sin(t * 4f) * 80f, 0);
                    filter.Step(Dt);
                    worstHead = Mathf.Max(worstHead, (hud.localPosition - basePosition).magnitude);
                    worstTurn = Mathf.Max(worstTurn, Quaternion.Angle(hud.localRotation, Quaternion.identity));
                }
                Check(worstHead < 1e-4f, $"fast head motion adds no HUD lag: worst local offset {worstHead * 1000f:0.000} mm");
                Check(worstTurn < .01f, $"HUD rotation is left unchanged: worst {worstTurn:0.000} deg");

                // 2. Steady walking: once moving, the HUD rides the rig with no lag.
                float worstWalk = 0, worstStart = 0;
                for (int i = 0; i < 216; i++)
                {
                    rig.position += new Vector3(1.5f, 0, .6f) * Dt;
                    filter.Step(Dt);
                    float offset = (hud.localPosition - basePosition).magnitude;
                    if (i * Dt > 1.2f) worstWalk = Mathf.Max(worstWalk, offset); else worstStart = Mathf.Max(worstStart, offset);
                }
                Check(worstWalk < .002f, $"steady 1.6 m/s walking adds no lasting lag: worst {worstWalk * 1000f:0.00} mm (start-up worst {worstStart * 1000f:0.0} mm, cap {CandyHudShakeFilter.MaxOffset * 1000f:0} mm)");

                // 3. Teleport: the HUD snaps with the rig instead of trailing behind.
                rig.position += new Vector3(20, 3, -8);
                filter.Step(Dt);
                Check((hud.localPosition - basePosition).magnitude < 1e-4f, "a teleport resets the filter (no HUD trail)");

                // 4. Earthquake rig shake: a 2 Hz sway plus 9 Hz rattle on all three axes.
                for (int i = 0; i < 72; i++) filter.Step(Dt);
                Vector3 origin = rig.position;
                Vector3 rigPrev2 = default, rigPrev = default, hudPrev2 = default, hudPrev = default;
                double rigRattle = 0, hudRattle = 0; float worstShakeOffset = 0; int samples = 0;
                view.transform.localPosition = new Vector3(0, 1.6f, 0); view.transform.localRotation = Quaternion.identity;
                for (int i = 0; i < 432; i++)
                {
                    float t = i * Dt;
                    rig.position = origin + new Vector3(
                        Mathf.Sin(t * 12.57f) * .05f + Mathf.Sin(t * 56.5f + 1f) * .01f,
                        Mathf.Sin(t * 12.57f + .7f) * .0125f + Mathf.Sin(t * 61f) * .006f,
                        Mathf.Sin(t * 12.57f + 2f) * .03f + Mathf.Sin(t * 53f + 2f) * .01f);
                    filter.Step(Dt);
                    worstShakeOffset = Mathf.Max(worstShakeOffset, filter.Offset.magnitude);
                    Vector3 rigNow = rig.position, hudNow = hud.position;
                    if (i >= 2 && t > 1f)
                    {
                        rigRattle += (rigNow - 2 * rigPrev + rigPrev2).sqrMagnitude;
                        hudRattle += (hudNow - 2 * hudPrev + hudPrev2).sqrMagnitude;
                        samples++;
                    }
                    rigPrev2 = rigPrev; rigPrev = rigNow; hudPrev2 = hudPrev; hudPrev = hudNow;
                }
                float ratio = rigRattle > 0 ? Mathf.Sqrt((float)(hudRattle / rigRattle)) : 1;
                Check(samples > 0 && ratio < .6f, $"earthquake rig rattle reaching the HUD is cut: {ratio * 100f:0}% of the rig's frame-to-frame jolt");
                Check(worstShakeOffset <= CandyHudShakeFilter.MaxOffset + 1e-4f, $"HUD never drifts more than the cap from the head: worst {worstShakeOffset * 1000f:0.0} mm");

                // 5. Leaving VR turns the filter off.
                CandyHudLayout.Configure(canvas, rig, view, false);
                Check(!filter.enabled, "desktop Configure disables the filter");
            }
            catch (System.Exception e)
            {
                Check(false, "exception: " + e);
            }
            finally
            {
                if (hudObject) Object.DestroyImmediate(hudObject);
                if (rigObject) Object.DestroyImmediate(rigObject);
                Finish();
            }
        }

        static void Finish()
        {
            int exitCode = failed ? 2 : 0;
            Log("COMPLETE " + (failed ? "FAIL" : "PASS"));
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", exitCode.ToString());
            }
            else if (Application.isBatchMode) EditorApplication.Exit(exitCode);
        }

        static void Log(string message)
        {
            File.AppendAllText(Path.Combine(Output, "report.txt"), message + "\n");
            Debug.Log(message);
        }

        static void Check(bool pass, string description)
        {
            Log((pass ? "PASS " : "FAIL ") + description);
            if (!pass) failed = true;
        }
    }
}
