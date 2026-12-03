using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.Presentation;
using DeadlyJenga.CastlePrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    public static class HudStudioChecks
    {
        const int Width = 640;
        const int Height = 400;
        const string Prefix = "HudStudio";
        const string Scenario = "default";
        const float SampleTime = .25f;

        sealed class Frame
        {
            public Color32[] pixels;
            public Rect bounds;
            public int graphics;
        }

        static bool WarmAuthorized => Application.isBatchMode &&
            SessionState.GetString("DJWarm.id", "").Length > 0 &&
            SessionState.GetString("DJWarm.phase", "") == "run" &&
            SessionState.GetString("DJWarm.method", "") == typeof(HudStudioChecks).FullName + ".Run";

        static bool BatchEntryPoint()
        {
            if (!Application.isBatchMode) return false;
            var args = Environment.GetCommandLineArgs();
            int method = Array.IndexOf(args, "-executeMethod");
            return method >= 0 && method + 1 < args.Length && args[method + 1] == typeof(HudStudioChecks).FullName + ".Run";
        }

        public static void Run()
        {
            bool warm = WarmAuthorized;
            if (!warm && !BatchEntryPoint())
                throw new InvalidOperationException("Run this fixture through the checked Unity queue.");

            string receipt = warm ? SessionState.GetString("DJWarm.id", "") : "Batch executeMethod";
            string reportPath = ProjectPath.Report(Prefix + ".txt");
            var report = new List<string>
            {
                "Receipt: " + receipt,
                "Project: " + Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
                "Unity: " + Application.unityVersion + " / " + SystemInfo.graphicsDeviceType,
                "Isolated Edit Mode preview using sample state. No live match, hardware XR or Quest."
            };
            int checks = 0;
            int failures = 0;
            void Check(bool pass, string description)
            {
                checks++;
                if (!pass) failures++;
                report.Add((pass ? "PASS " : "FAIL ") + description);
            }

            void Section(string name, Action run)
            {
                try { run(); }
                catch (Exception error)
                {
                    failures++;
                    report.Add("FAIL " + name + "\n" + error);
                }
            }

            int previousPreviewScenes = EditorSceneManager.previewSceneCount;
            var previousTarget = RenderTexture.active;
            HudStudioWindow window = null;
            void Log(string message, string trace, LogType type)
            {
                if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
                failures++;
                report.Add("UNITY " + message + "\n" + trace);
            }

            Application.logMessageReceived += Log;
            try
            {
                Check(!EditorApplication.isPlayingOrWillChangePlaymode, "Starts in stable Edit Mode");
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;

                window = ScriptableObject.CreateInstance<HudStudioWindow>();
                var supported = new HashSet<string>(HudStudioWindow.SupportedIds, StringComparer.Ordinal);
                string[] required = { "active-disasters", "disaster-warning", "kill-feed", "weapon",
                    "equipment-receipt", "objective-waypoints", "mystery-body-guide" };
                foreach (string id in required)
                    Check(supported.Contains(id), id + " is registered");
                Check(supported.Count == HudStudioWindow.SupportedIds.Length, "Registered IDs are unique");

                foreach (string id in HudStudioWindow.SupportedIds)
                {
                    try
                    {
                        window.ConfigureForTest(id, Scenario);
                        var frame = Capture(window, id + "-desktop", SampleTime);
                        Check(HasViewportBounds(frame.bounds), id + " has visible viewport geometry " + frame.bounds);
                        int visible = VisiblePixels(frame);
                        Check(visible >= 16, id + " draws pixels inside its actual HUD geometry (" + visible + ")");
                    }
                    catch (Exception error)
                    {
                        failures++;
                        report.Add("FAIL " + id + " preview\n" + error);
                    }
                }

                const string authored = "active-disasters";
                window.ConfigureForTest(authored, Scenario);
                window.ConfigureLayoutForTest(Vector2.zero, 1f);
                var original = Capture(window, "layout-original", SampleTime);
                window.ConfigureLayoutForTest(new Vector2(72f, 0f), 1f);
                var moved = Capture(window, "layout-offset", SampleTime);
                Check(moved.bounds.center.x > original.bounds.center.x + .01f,
                    "Authored positive horizontal offset moves active disasters right");
                Check(DifferentPixels(original, moved) >= 16 && VisiblePixels(moved) >= 16,
                    "Authored offset changes rendered pixels in visible HUD regions");

                window.ConfigureLayoutForTest(Vector2.zero, .75f);
                var scaled = Capture(window, "layout-scaled", SampleTime);
                Check(scaled.bounds.width < original.bounds.width * .9f && VisiblePixels(scaled) >= 16,
                    "Authored scale shrinks the graphics and retains visible pixels");

                Section("Combined viewport", () =>
                {
                    window.ConfigureLayoutForTest(Vector2.zero, 1f);
                    window.ConfigureCombinedForTest();
                    var combined = Capture(window, "combined-default", SampleTime);
                    window.ConfigureLayoutForTest(new Vector2(72f, 0f), 1f);
                    var editedCombined = Capture(window, "combined-offset", SampleTime);
                    Rect editRegion = Union(new[] { original.bounds, moved.bounds });
                    Check(combined.graphics > original.graphics && VisiblePixels(combined) > VisiblePixels(original),
                        "Combined viewport displays additional HUD graphics and rendered pixels");
                    Check(DifferentPixels(combined, editedCombined) >= 16 &&
                        DifferentPixels(combined, editedCombined, editRegion) >= 16,
                        "Selected placement remains visible when edited in the combined viewport");
                    Check(DifferentPixels(combined, editedCombined) -
                        DifferentPixels(combined, editedCombined, editRegion) <= 8,
                        "Combined placement edit leaves pixels outside the selected HUD region intact");
                });

                Section("Projected body guide", () =>
                {
                    const string guide = "mystery-body-guide";
                    window.ConfigureForTest(guide, Scenario);
                    var normalGuide = Capture(window, "body-guide-in-view", 1f);
                    window.ConfigureForTest(guide, "off-screen");
                    Prime(window);
                    var offscreenGuide = Capture(window, "body-guide-off-screen", 1f);
                    window.ConfigureForTest(guide, "behind");
                    Prime(window);
                    var behindGuide = Capture(window, "body-guide-behind", 1f);
                    Check(HasViewportBounds(normalGuide.bounds) && HasViewportBounds(offscreenGuide.bounds) &&
                        HasViewportBounds(behindGuide.bounds) && VisiblePixels(behindGuide) >= 16,
                        "Body guide remains in the viewport with in-view, off-screen and behind targets");
                    Check(DifferentPixels(normalGuide, offscreenGuide) >= 16 &&
                        DifferentPixels(normalGuide, behindGuide) >= 16 && behindGuide.graphics < normalGuide.graphics,
                        "Off-screen body guide changes appearance; behind target removes its projected pin");
                });

                Section("Asset persistence", () => CheckPersistence(window, authored, Check));
                Section("Saved warning artwork and drag mapping", () => CheckArtwork(window, Check));

                Section("Warning clock and replay", () =>
                {
                    const string timed = "disaster-warning";
                    window.ConfigureForTest(timed, Scenario);
                    window.ConfigureLayoutForTest(Vector2.zero, 1f);
                    window.ReplayForTest();
                    var warning = Capture(window, "warning-start", SampleTime);
                    var advanced = Capture(window, "warning-advanced", 60f);
                    window.ReplayForTest();
                    var replayed = Capture(window, "warning-replayed", SampleTime);
                    Check(DifferentPixels(warning, advanced) >= 16, "Warning advances from its initial visual state");
                    Check(VisiblePixels(replayed) >= 16 && DifferentPixels(warning, replayed) <= 8,
                        "Replay restores the initial warning appearance");
                });

                window.ConfigureForTest("weapon", Scenario, true);
                var xr = Capture(window, "weapon-simulated-xr", SampleTime);
                Check(HasViewportBounds(xr.bounds) && VisiblePixels(xr) >= 16,
                    "Simulated XR weapon preview renders inside the viewport");
            }
            catch (Exception error)
            {
                failures++;
                report.Add("FAIL Fixture\n" + error);
            }
            finally
            {
                try
                {
                    if (window) Object.DestroyImmediate(window);
                    Check(EditorSceneManager.previewSceneCount == previousPreviewScenes, "Preview scene was released");
                    Check(RenderTexture.active == previousTarget, "Active render target was restored");
                    Check(!EditorApplication.isPlayingOrWillChangePlaymode, "Cleanup ended in stable Edit Mode");
                }
                catch (Exception error)
                {
                    failures++;
                    report.Add("FAIL Cleanup\n" + error);
                }
                finally
                {
                    Application.logMessageReceived -= Log;
                    report.Add("COMPLETE checks=" + checks + " failures=" + failures);
                    File.WriteAllLines(reportPath, report);
                    foreach (var line in report) Debug.Log(line);
                    int code = failures == 0 ? 0 : 1;
                    if (warm) SignalWarm(receipt, code);
                    else EditorApplication.Exit(code);
                }
            }
        }

        static void CheckArtwork(HudStudioWindow window, Action<bool, string> check)
        {
            string suffix = Guid.NewGuid().ToString("N");
            string imagePath = "Assets/HudStudioCheckImage-" + suffix + ".asset";
            string profilePath = "Assets/HudStudioCheckDesign-" + suffix + ".asset";
            var image = new Texture2D(16, 16) { name = "Fixture warning artwork" };
            try
            {
                image.SetPixels(Enumerable.Repeat(new Color(.92f, .08f, .52f), 16 * 16).ToArray());
                image.Apply();
                AssetDatabase.CreateAsset(image, imagePath);
                window.ConfigureForTest("disaster-warning", "tsunami");
                var before = Capture(window, "warning-art-before", SampleTime);
                window.ConfigureWarningForTest("tsunami", "Tsunami Incoming", image);
                bool saved = window.TrySaveProfile(profilePath, out string error);
                check(saved, "Saves title and referenced Unity texture " + error);
                if (!saved) return;
                string guid = AssetDatabase.AssetPathToGUID(profilePath);
                window.LoadProfileForTest(null);
                AssetDatabase.ImportAsset(profilePath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var profile = AssetDatabase.LoadAssetAtPath<HudStudioLayoutProfile>(profilePath);
                check(profile && !profile.enabledInGame && AssetDatabase.AssetPathToGUID(profilePath) == guid,
                    "Reopened design retains identity and stays unapplied");
                window.LoadProfileForTest(profile);
                var edited = Capture(window, "warning-art-after", SampleTime);
                check(window.WarningGraphicForTest("Warning title") is Text title && title.text == "Tsunami Incoming" &&
                    window.WarningGraphicForTest("Illustration") is RawImage art && AssetDatabase.GetAssetPath(art.texture) == imagePath,
                    "Shared warning renderer uses the exact reopened title and texture");
                check(DifferentPixels(before, edited) > 100, "The saved artwork changes visible warning pixels");
                window.ConfigureForTest("disaster-warning", "power-outage");
                Capture(window, "warning-art-other-variant", SampleTime);
                check(window.WarningGraphicForTest("Warning title") is Text other && other.text == "Power Outage",
                    "Editing Tsunami leaves Power Outage at default");
                var offset = HudStudioWindow.PointerOffset(new Vector2(36, -20), new Rect(0, 0, 640, 400));
                check(offset == new Vector2(72, 40), "Viewport drag converts display pixels to reference units and flips Y");
                window.ConfigureForTest("weapon", "normal");
                var originalWeapon = Capture(window, "weapon-drag-before", SampleTime);
                window.ConfigureLayoutForTest(-offset, 1);
                var movedWeapon = Capture(window, "weapon-drag-after", SampleTime);
                check(movedWeapon.bounds.center.x < originalWeapon.bounds.center.x &&
                    movedWeapon.bounds.center.y < originalWeapon.bounds.center.y,
                    "Shared weapon renderer moves with the drag conversion");
                check(!HudStudioLayoutProfile.FitsGameFrame(new HudStudioLayoutProfile.Placement
                    { id = "weapon", offset = new Vector2(640, 0) }), "Unsafe weapon placement is rejected before applying");
                check(!HudStudioLayoutProfile.FitsGameFrame(new HudStudioLayoutProfile.Placement
                    { id = "kill-feed", offset = new Vector2(0, -100) }),
                    "Placement safety includes the bottom of the fourth feed row");
                check(!HudStudioLayoutProfile.FitsGameFrame(new HudStudioLayoutProfile.Placement
                    { id = "disaster-warning", offset = new Vector2(0, 100) }),
                    "Placement safety protects the round clock");
                var placement = new HudStudioLayoutProfile.Placement { id = "active-disasters",
                    offset = new Vector2(-350, 178) };
                var testLayout = ScriptableObject.CreateInstance<HudStudioLayoutProfile>();
                try
                {
                    testLayout.enabledInGame = true;
                    testLayout.placements.Add(placement);
                    check(HudStudioLayoutProfile.FitsGameFrame(placement) && testLayout.ValidationError() != null,
                        "The active list cannot overlap the default warning even when both fit the frame");
                    placement.offset = new Vector2(72, 0);
                    check(testLayout.ValidationError() == null, "A separate in-frame placement remains applicable");
                }
                finally { Object.DestroyImmediate(testLayout); }
                check(HudStudioWindow.IsGameLayoutPath("Assets/Test/Resources/HUDStudio/HudLayout.asset") &&
                    HudStudioWindow.IsGameLayoutPath("Assets/Other/Resources/hudstudio/hudlayout.prefab") &&
                    !HudStudioWindow.IsGameLayoutPath("Assets/Test/HudLayout.asset"),
                    "Draft saving reserves the runtime resource key across folders and asset types");
                window.ConfigureWarningForTest("tsunami", new string('X', 40), image);
                var invalidTitleWeapon = Capture(window, "weapon-drag-with-invalid-title", SampleTime);
                check(invalidTitleWeapon.bounds == movedWeapon.bounds &&
                    DifferentPixels(movedWeapon, invalidTitleWeapon) <= 8,
                    "An invalid warning title leaves the weapon placement intact");
                check(!window.TrySaveProfile(null, out error) && error.Contains("39"),
                    "The invalid title still prevents saving");
                window.LoadProfileForTest(profile);
                window.ConfigureForTest("disaster-warning", "lava");
                window.ConfigureCombinedForTest();
                Capture(window, "combined-warning-variant", SampleTime);
                check(window.PresentedWarningVariantForTest ==
                    HudStudioMatchPreview.WarningVariant("tsunami") &&
                    window.WarningGraphicForTest("Warning title") is Text together && together.text == "Tsunami Incoming",
                    "Combined artwork target and renderer use the same variant after selecting Lava");
            }
            finally
            {
                window.LoadProfileForTest(null);
                if (AssetDatabase.LoadMainAssetAtPath(profilePath)) AssetDatabase.DeleteAsset(profilePath);
                if (AssetDatabase.LoadMainAssetAtPath(imagePath)) AssetDatabase.DeleteAsset(imagePath);
                else if (image) Object.DestroyImmediate(image);
            }
        }

        static void CheckPersistence(HudStudioWindow window, string id, Action<bool, string> check)
        {
            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/HudStudioCheck-" + Guid.NewGuid().ToString("N") + ".asset");
            var offset = new Vector2(36f, -12f);
            try
            {
                window.ConfigureForTest(id, Scenario);
                window.ConfigureLayoutForTest(offset, .8f);
                bool saved = window.TrySaveProfile(path, out string saveError);
                check(saved, "Valid temporary profile saves " + saveError);
                if (!saved) return;
                string guid = AssetDatabase.AssetPathToGUID(path);
                byte[] savedBytes = File.ReadAllBytes(path);
                var asset = AssetDatabase.LoadAssetAtPath<HudStudioLayoutProfile>(path);
                window.LoadProfileForTest(asset);
                window.ConfigureLayoutForTest(offset, .1f);
                check(!EditorUtility.IsDirty(asset), "Invalid draft leaves the persisted profile clean");
                AssetDatabase.SaveAssets();
                bool accepted = window.TrySaveProfile(null, out string invalidError);
                check(!accepted && !string.IsNullOrWhiteSpace(invalidError), "Save rejects invalid draft scale");
                check(savedBytes.SequenceEqual(File.ReadAllBytes(path)), "Global save and rejected draft leave exact profile bytes intact");
                window.LoadProfileForTest(null);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                var reopened = AssetDatabase.LoadAssetAtPath<HudStudioLayoutProfile>(path);
                var placement = reopened ? reopened.Find(id) : null;
                check(reopened && !reopened.enabledInGame && placement != null && placement.offset == offset &&
                    Mathf.Approximately(placement.scale, .8f) && AssetDatabase.AssetPathToGUID(path) == guid,
                    "Reimport retains saved layout, asset identity and game opt-in");
            }
            finally
            {
                window.LoadProfileForTest(null);
                if (AssetDatabase.LoadMainAssetAtPath(path))
                    check(AssetDatabase.DeleteAsset(path), "Temporary layout asset removed");
            }
        }

        static void Prime(HudStudioWindow window)
        {
            var texture = window.RenderForTest(Width, Height, 0f);
            if (texture) Object.DestroyImmediate(texture);
        }

        static Frame Capture(HudStudioWindow window, string name, float elapsed)
        {
            var texture = window.RenderForTest(Width, Height, elapsed);
            if (!texture) throw new InvalidOperationException("No preview texture for " + name);
            try
            {
                string path = ProjectPath.Report(Prefix + "-" + name + ".png");
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Debug.Log("CAPTURE FILE " + Path.GetFullPath(path));
                if (texture.width != Width || texture.height != Height)
                    throw new InvalidOperationException("Unexpected preview dimensions for " + name);
                var bounds = window.BoundsForTest();
                return new Frame { pixels = texture.GetPixels32(), bounds = Union(bounds), graphics = bounds.Count };
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }

        static Rect Union(IReadOnlyList<Rect> rects)
        {
            if (rects.Count == 0) return Rect.zero;
            Rect result = rects[0];
            for (int i = 1; i < rects.Count; i++)
            {
                Rect rect = rects[i];
                result = Rect.MinMaxRect(Mathf.Min(result.xMin, rect.xMin), Mathf.Min(result.yMin, rect.yMin),
                    Mathf.Max(result.xMax, rect.xMax), Mathf.Max(result.yMax, rect.yMax));
            }
            return result;
        }

        static bool HasViewportBounds(Rect bounds) =>
            bounds.width > 1f / Width && bounds.height > 1f / Height &&
            bounds.xMin >= -.005f && bounds.xMax <= 1.005f &&
            bounds.yMin >= -.005f && bounds.yMax <= 1.005f;

        static int VisiblePixels(Frame frame)
        {
            int xMin = Mathf.Clamp(Mathf.FloorToInt(frame.bounds.xMin * Width), 0, Width);
            int xMax = Mathf.Clamp(Mathf.CeilToInt(frame.bounds.xMax * Width), 0, Width);
            int yMin = Mathf.Clamp(Mathf.FloorToInt(frame.bounds.yMin * Height), 0, Height);
            int yMax = Mathf.Clamp(Mathf.CeilToInt(frame.bounds.yMax * Height), 0, Height);
            int count = 0;
            for (int y = yMin; y < yMax; y++)
                for (int x = xMin; x < xMax; x++)
                    if (Differs(frame.pixels[y * Width + x], frame.pixels[0])) count++;
            return count;
        }

        static int DifferentPixels(Frame first, Frame second, Rect? region = null)
        {
            int count = 0;
            for (int i = 0; i < first.pixels.Length; i++)
            {
                if (region.HasValue &&
                    !region.Value.Contains(new Vector2((i % Width + .5f) / Width, (i / Width + .5f) / Height)))
                    continue;
                if (Differs(first.pixels[i], second.pixels[i])) count++;
            }
            return count;
        }

        static bool Differs(Color32 a, Color32 b) =>
            Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) + Math.Abs(a.a - b.a) > 24;

        static void SignalWarm(string receipt, int code)
        {
            if (!WarmAuthorized || receipt != SessionState.GetString("DJWarm.id", "")) return;
            string folder = Path.Combine(Application.dataPath, "..", "Logs", "Warm");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "exit.txt"), code.ToString());
        }
    }
}
