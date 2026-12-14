using System;
using System.Collections;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class MarinaDaylightChecks
    {
        const string Key = "MarinaDaylightChecks";
        static MarinaDaylightChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                    new GameObject(Key).AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Check());
                if (state != PlayModeStateChange.EnteredEditMode) return;
                SessionState.SetBool(Key, false);
                int code = SessionState.GetInt(Key + "Exit", 2);
                if (SessionState.GetString("DJWarm.id", "") != "")
                    File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
                else EditorApplication.Exit(code);
            };
        }

        public static void RunBatch()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch only");
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            SessionState.SetInt(Key + "Exit", 2);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        static IEnumerator Check()
        {
            for (int i = 0; i < 60; i++) yield return null;
            try
            {
                Inspect();
                SessionState.SetInt(Key + "Exit", 0);
            }
            catch (Exception e) { Debug.LogException(e); }
            EditorApplication.ExitPlaymode();
        }

        static void Inspect()
        {
            var marina = Object.FindFirstObjectByType<MayhemMarina>();
            var active = Services.Session?.ActiveCamera;
            var sun = RenderSettings.sun;
            if (!marina || !active || !sun || !sun.isActiveAndEnabled || !RenderSettings.skybox)
                throw new InvalidOperationException("Missing live lobby camera, sky or key light");
            foreach (var path in new[] { "MayhemMarina/MarinaDeckShade", "MayhemMarina/MarinaSailcloth" })
            {
                var shader = Resources.Load<Shader>(path);
                if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Shader failure " + path);
            }
            var m = marina.transform;
            var lights = marina.GetComponentsInChildren<Light>().Where(l => l.isActiveAndEnabled).ToArray();
            var probe = marina.GetComponentsInChildren<ReflectionProbe>().FirstOrDefault(p => p.customBakedTexture);
            if (!probe || lights.Length > 41 || lights.Any(l => l.type == LightType.Point && l.shadows != LightShadows.None))
                throw new InvalidOperationException("Missing reflection or exceeded light budget");
            Debug.Log($"Daylight sun={sun.intensity} lights={lights.Length} reflection={probe.intensity} post={active.GetUniversalAdditionalCameraData().renderPostProcessing}");
            var camera = new GameObject(Key + " review").AddComponent<Camera>();
            camera.enabled = false;
            camera.CopyFrom(active);
            camera.enabled = false;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            var data = camera.GetUniversalAdditionalCameraData();
            data.allowXRRendering = false;
            data.requiresDepthTexture = true;
            data.renderPostProcessing = active.GetUniversalAdditionalCameraData().renderPostProcessing;
            var target = new RenderTexture(1152, 648, 24);
            camera.targetTexture = target;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var prior = RenderTexture.active;
            void View(string label, Vector3 eye, Vector3 aim, float fov)
            {
                camera.transform.SetPositionAndRotation(m.TransformPoint(eye), Quaternion.LookRotation(m.TransformDirection(aim - eye)));
                camera.fieldOfView = fov;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                RenderTexture.active = prior;
                File.WriteAllBytes(ProjectPath.Report("Daylight-" + label + ".png"), pixels.EncodeToPNG());
                var colors = pixels.GetPixels32();
                int hot = 0, dark = 0;
                foreach (var c in colors)
                {
                    if (c.r > 250 && c.g > 250 && c.b > 250) hot++;
                    if (c.r < 8 && c.g < 8 && c.b < 8) dark++;
                }
                Debug.Log($"Daylight {label} eye={eye} aim={aim} fov={fov} white={hot * 100f / colors.Length:F2}% black={dark * 100f / colors.Length:F2}%");
                if (hot + dark > colors.Length * .05f) throw new InvalidOperationException("Exposure failure " + label);
            }
            var eye = m.InverseTransformPoint(active.transform.position);
            View("spawn", eye, eye + m.InverseTransformDirection(active.transform.forward), 68);
            View("approach", new Vector3(0, 2.18f, -6.2f), new Vector3(0, 4.62f, 2.5f), 67);
            View("plaza", new Vector3(-2, 3.4f, -15), new Vector3(1, 4.5f, 4), 49);
            View("terminal", new Vector3(0, 3.5f, 3.5f), MayhemMarina.CinemaCenter, 58);
            View("shop", new Vector3(8.35f, 3.46f, 4.1f), new Vector3(15.35f, 3.11f, 4.1f), 65);
            View("island", new Vector3(-23, 22, -24), new Vector3(0, 3, 4), 56);
            View("pier", new Vector3(-6, 4.6f, -5), new Vector3(-10, .9f, -8), 65);
            View("terrace", new Vector3(-7.75f, 3.5f, 7.6f), new Vector3(-16, 5.3f, 7.6f), 70);
            // Identical color references in the actual lobby light, away from saved player cosmetics.
            var prefab = Resources.Load<CandyPlayerRig>("CandyPlayerVisual");
            var origin = new Vector3(0, MayhemMarina.CinemaFloor, 1.4f);
            for (int i = 0; i < 3; i++)
            {
                var rig = Object.Instantiate(prefab);
                rig.SetColor(new[] { 1, 7, 4 }[i]);
                var feet = m.TransformPoint(origin + Vector3.right * (i - 1) * .89f);
                var frame = new CandyAvatarFrame { feet = feet, head = feet + Vector3.up * 1.6f,
                    scale = 1, headRotation = m.rotation * Quaternion.Euler(0, 180, 0) };
                frame.left.position = feet + m.TransformVector(new Vector3(.32f, .84f, -.15f));
                frame.right.position = feet + m.TransformVector(new Vector3(-.32f, .84f, -.15f));
                frame.left.rotation = frame.right.rotation = frame.headRotation;
                frame.left.skeleton = CandyHandSkeleton.Rest(true, .32f);
                frame.right.skeleton = CandyHandSkeleton.Rest(false, .32f);
                rig.ApplyFrame(frame, true, 1f / 60);
            }
            View("cast", origin + new Vector3(.25f, 1.32f, -3.1f), origin + Vector3.up * .94f, 38);
            camera.targetTexture = null;
            target.Release();
            Object.Destroy(target);
            Object.Destroy(pixels);
            Object.Destroy(camera.gameObject);
            Debug.Log("PASS Marina daylight, camera, reflection, exposure and avatar check");
        }
    }
}
