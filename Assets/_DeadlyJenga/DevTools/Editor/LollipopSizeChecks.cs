using System;
using System.IO;
using System.Reflection;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Q23: the RPG lollipop is back to the approved size (0.352 grown by the agreed 1.35 = 0.475 model units,
    // i.e. 0.5 m on the 1.43 m Blender launcher). Builds the held and flying lollipop and photographs both,
    // at the old 0.65 size and the new one.
    [InitializeOnLoad]
    public static class LollipopSizeChecks
    {
        const string Key = "LollipopSizeChecks";
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int Layer = 31;
        const float Approved = .475f, Old = .65f;
        static string report;

        static LollipopSizeChecks() => EditorApplication.playModeStateChanged += OnState;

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
            report = ProjectPath.Report("LollipopSizeChecks.txt");
            File.WriteAllText(report, "Q23 RPG lollipop size (Play Mode, isolated stage; not headset)\n");
            var stage = new GameObject("Lollipop size stage");
            stage.transform.position = new Vector3(0, 600, 0);
            int code = 1;
            try
            {
                var folder = Path.GetFullPath(Path.Combine("Logs", "Captures", "LollipopSize"));
                Directory.CreateDirectory(folder);
                var camera = StageCamera(stage.transform);

                // Held: the launcher at handheld scale with its front-loaded lollipop.
                var holder = new GameObject("Held holder").transform;
                holder.SetParent(stage.transform, false);
                var visual = new CandyWeaponVisual(holder, new Material(Shader.Find("Universal Render Pipeline/Lit")));
                var weapon = (Transform)typeof(CandyWeaponVisual).GetMethod("Create", Any).Invoke(visual, new object[] { EquipmentKind.RocketLauncher });
                float handheld = (float)typeof(CandyWeaponVisual).GetField("HandheldScale", Any).GetValue(null);
                weapon.localScale = Vector3.one * handheld;
                typeof(CandyWeaponVisual).GetMethod("PresentRocketCandy", Any).Invoke(visual,
                    new object[] { weapon, new EquipmentState { kind = EquipmentKind.RocketLauncher, rocketCandyVariant = 1 }, false, 0f });
                var loaded = weapon.Find("Front-loaded lollipop");
                var head = loaded.Find("Round lollipop");
                var seam = loaded.Find("Molded candy seam");
                var stick = loaded.Find("White bore-fit stick");
                Check(Mathf.Abs(head.localScale.x - Approved) < .002f, $"held candy is {head.localScale.x:F3} model units (approved {Approved})");
                Check(Mathf.Abs(seam.localScale.x - .495f) < .002f, $"held seam ring is {seam.localScale.x:F3} wide (.495)");
                Check(Mathf.Abs(stick.localScale.y * 2 - 1.40f) < .01f, "held stick keeps its 1.40 length");
                float ratio = head.localScale.x / 1.40f;
                Check(Mathf.Abs(ratio - .5f / 1.43f) < .02f, $"candy to launcher-length ratio {ratio:F3} matches Blender 0.5/1.43 ({.5f / 1.43f:F3})");
                float heldWorld = head.lossyScale.x;
                Log($"  held candy world diameter at player scale 1: {heldWorld:F3} m (launcher drawn at {handheld} scale)");

                // Flight: the same builder the match uses for a fired lollipop.
                var effectsHost = new GameObject("Effects host");
                effectsHost.transform.SetParent(stage.transform, false);
                var effects = effectsHost.AddComponent<CandyArsenalEffects>();
                effects.enabled = false;
                var flight = (Transform)typeof(CandyArsenalEffects).GetMethod("TakeProjectile", Any).Invoke(effects,
                    new object[] { EquipmentKind.RocketLauncher, stage.transform.position + new Vector3(0, 0, 3), 1 });
                var flightHead = flight.GetChild(0);
                var flightSeam = flight.GetChild(1);
                Check(Mathf.Abs(flightHead.lossyScale.x - heldWorld) < .003f,
                    $"flying candy {flightHead.lossyScale.x:F3} m matches the held one {heldWorld:F3} m");
                Check(Mathf.Abs(flightSeam.localScale.x - .495f * handheld) < .003f, "flying seam ring matches");

                // Pictures: full weapon held, then in flight, old size then approved size.
                flight.SetPositionAndRotation(weapon.position + new Vector3(0, 0, 2.2f), weapon.rotation);
                SetLayer(stage.transform);
                Shoot(camera, weapon, head, seam, Old, Approved, folder, "held");
                Shoot(camera, flight, flightHead, flightSeam, Old * handheld, Approved * handheld, folder, "flight");
                Log("COMPLETE");
                code = 0;
            }
            catch (Exception error) { Log("FAIL " + (error.InnerException ?? error).Message); }
            finally
            {
                Object.Destroy(stage);
                SessionState.SetInt(Key + "Exit", code);
                EditorApplication.ExitPlaymode();
            }
        }

        static Camera StageCamera(Transform stage)
        {
            var light = new GameObject("Stage light").AddComponent<Light>();
            light.transform.SetParent(stage, false);
            light.type = LightType.Directional;
            light.intensity = 1.3f;
            light.cullingMask = 1 << Layer;
            light.transform.rotation = Quaternion.Euler(35, -50, 0);
            var camera = new GameObject("Stage camera").AddComponent<Camera>();
            camera.transform.SetParent(stage, false);
            camera.cullingMask = 1 << Layer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.80f, .86f, .92f);
            camera.fieldOfView = 30;
            camera.enabled = false;
            return camera;
        }

        static void Shoot(Camera camera, Transform subject, Transform head, Transform seam, float oldSize, float newSize,
            string folder, string name)
        {
            var bounds = new Bounds(subject.position, Vector3.zero);
            foreach (var renderer in subject.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(renderer.bounds);
            camera.transform.position = bounds.center + subject.right * (bounds.extents.magnitude * 4.2f) + Vector3.up * .15f;
            camera.transform.LookAt(bounds.center);
            float seat = head.localPosition.z - head.localScale.x * .5f;
            foreach (var (label, size) in new[] { ("before-0.65", oldSize), ("after-0.475", newSize) })
            {
                var keepHead = head.localScale;
                var keepSeam = seam.localScale;
                head.localScale = Vector3.one * size;
                seam.localScale = new Vector3(size * 1.042f, keepSeam.y, size * 1.042f);
                head.localPosition = new Vector3(head.localPosition.x, head.localPosition.y, seat + size * .5f);
                seam.localPosition = head.localPosition;
                Render(camera, Path.Combine(folder, $"rpg-lollipop-{name}-{label}.png"));
                Log($"  picture {name} {label}");
            }
            head.localScale = Vector3.one * newSize;
            head.localPosition = new Vector3(head.localPosition.x, head.localPosition.y, seat + newSize * .5f);
            seam.localPosition = head.localPosition;
            seam.localScale = new Vector3(newSize * 1.042f, seam.localScale.y, newSize * 1.042f);
        }

        static void Render(Camera camera, string path)
        {
            var target = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
                Debug.Log("CAPTURE FILE " + path);
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
            }
        }

        static void SetLayer(Transform root)
        {
            root.gameObject.layer = Layer;
            foreach (Transform child in root) SetLayer(child);
        }

        static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            Log("PASS " + label);
        }

        static void Log(string line) => File.AppendAllText(report, line + "\n");
    }
}
