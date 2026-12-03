using System;
using System.Collections.Generic;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DeadlyJenga.DevTools.Editor
{
    public sealed class HudStudioWindow : EditorWindow
    {
        sealed class Entry
        {
            public readonly string id, title, space;
            public readonly string[] cases;

            public Entry(string id, string title, string space, params string[] cases)
            {
                this.id = id;
                this.title = title;
                this.space = space;
                this.cases = cases;
            }

            public bool Ready => cases.Length != 0;
            public bool CanMove => id != "objective-waypoints" && id != "mystery-body-guide";
        }

        static readonly Entry[] Catalog =
        {
            new Entry("active-disasters", "Active disasters", "Screen / player view", "Stacked", "Single"),
            new Entry("disaster-warning", "Disaster warning", "Screen / player view", "Tsunami", "Lava", "Power Outage"),
            new Entry("weapon", "Weapon readout", "Screen / player view", "Normal", "Low", "Reload", "Empty", "Dual"),
            new Entry("kill-feed", "Kill feed", "Screen / player view", "Paired", "Environment", "Stacked"),
            new Entry("objectives", "Objectives, claims, progress and timers", "Screen / player view"),
            new Entry("standings", "Live standings and team tickets", "Screen / player view"),
            new Entry("match-intro", "Match intro and transition notices", "Screen / player view"),
            new Entry("stamina", "Stamina, damage, healing and sprint", "Full-frame feedback"),
            new Entry("powerups", "Powerups and timers", "Screen / player view"),
            new Entry("equipment-receipt", "Equipment receipt", "Screen / player view", "Pickup", "Swap", "Drop"),
            new Entry("equipment", "Suit and Flying Hand status", "Screen / player view"),
            new Entry("pickups", "Item pickup prompts and tags", "Projected target / world"),
            new Entry("sights", "Crosshair and weapon sights", "Screen center / weapon"),
            new Entry("hit-confirm", "Hit confirm and enemy health", "Projected target"),
            new Entry("objective-waypoints", "Objective waypoints", "Projected target", "Moving Target", "Off Screen", "Behind", "Crowded"),
            new Entry("waypoints", "Nameplates and other waypoints", "Projected target / world"),
            new Entry("mystery-body-guide", "Mystery body guide", "Player view / projected target", "Default", "Blocked", "Off Screen", "Behind", "Revive", "Sheriff", "Report Delay"),
            new Entry("mystery", "Mystery, voting, report and replay", "Screen / player view / world"),
            new Entry("death", "Death, respawn and spectator", "Screen / player view / full frame"),
            new Entry("results", "Results and podium", "Screen / player view / world"),
            new Entry("travel", "Session travel", "Screen / player view"),
            new Entry("help", "Tutorial and Demo controls", "Screen / player view"),
            new Entry("scaffold", "Scaffold countdown", "Mode-specific world surface"),
            new Entry("lobby", "Lobby next match and last round", "Screen / player view / world"),
        };

        static readonly float[] Aspects = { 16f / 9, 16f / 10, 4f / 3, 21f / 9 };
        static readonly string[] AspectLabels = { "16:9", "16:10", "4:3", "21:9" };
        static readonly Color Backdrop = new Color(.065f, .075f, .11f);
        internal static string[] SupportedIds => Catalog.Where(item => item.Ready).Select(item => item.id).ToArray();

        [SerializeField] HudStudioLayoutProfile source;
        [SerializeField] HudStudioLayoutProfile draft;
        [SerializeField] string sourceSnapshot;
        [SerializeField] string savedDraft;
        PreviewRenderUtility renderer;
        RectTransform previewRoot;
        readonly List<Rect> bounds = new List<Rect>();
        readonly Stack<string> undo = new Stack<string>();
        readonly Stack<string> redo = new Stack<string>();
        readonly List<Action<float>> present = new List<Action<float>>();
        Vector2 scroll;
        int selected, scenario, aspect;
        bool vr, combined, showBounds = true, playing, stageTriggered, dirty;
        float elapsed;
        double started;
        string sampleOverride, renderError, search = "";

        [MenuItem("Tools/Deadly Jenga/HUD Studio")]
        public static void Open() => GetWindow<HudStudioWindow>("HUD Studio");

        void OnEnable()
        {
            minSize = new Vector2(780, 530);
            saveChangesMessage = "Save the HUD Studio layout before closing?";
            if (!draft) UseProfile(source);
            UpdateUnsaved();
        }

        void OnDisable()
        {
            ReleasePreview();
        }

        void OnDestroy() => ReleaseDraft();
        void UpdateUnsaved() => hasUnsavedChanges = draft && EditorJsonUtility.ToJson(draft) != savedDraft;

        void UseProfile(HudStudioLayoutProfile profile)
        {
            ReleaseDraft();
            undo.Clear();
            redo.Clear();
            source = profile;
            sourceSnapshot = source ? EditorJsonUtility.ToJson(source) : null;
            draft = source ? Instantiate(source) : CreateInstance<HudStudioLayoutProfile>();
            draft.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSaveInBuild;
            savedDraft = EditorJsonUtility.ToJson(draft);
            dirty = true;
            UpdateUnsaved();
        }

        void ReleaseDraft()
        {
            if (!draft || AssetDatabase.Contains(draft)) return;
            DestroyImmediate(draft);
        }

        public override void SaveChanges()
        {
            SaveProfile();
            if (!hasUnsavedChanges) base.SaveChanges();
        }

        void SaveProfile()
        {
            string path = null;
            if (!source && draft.ValidationError() == null)
            {
                path = EditorUtility.SaveFilePanelInProject("Save HUD layout", "HudLayout", "asset", "Choose a new asset.");
                if (string.IsNullOrEmpty(path)) return;
            }
            if (!TrySaveProfile(path, out string error))
                EditorUtility.DisplayDialog("HUD layout could not be saved", error, "OK");
        }

        internal bool TrySaveProfile(string newPath, out string error)
        {
            error = draft.ValidationError();
            if (source && (EditorUtility.IsDirty(source) || sourceSnapshot != EditorJsonUtility.ToJson(source)))
                error = "This saved layout changed outside HUD Studio. Reopen it before saving.";
            if (error != null) return false;

            string path = source ? AssetDatabase.GetAssetPath(source) : newPath;
            if (draft.enabledInGame && !IsUniqueLivePath(path))
            {
                error = "An enabled layout needs the project's only Resources/HUDStudio/HudLayout.asset path.";
                return false;
            }

            if (source)
            {
                EditorUtility.CopySerializedManagedFieldsOnly(draft, source);
                EditorUtility.SetDirty(source);
            }
            else
            {
                if (string.IsNullOrEmpty(newPath) || AssetDatabase.LoadMainAssetAtPath(newPath) || System.IO.File.Exists(newPath))
                {
                    error = "Choose a new path, or open an existing layout in HUD Studio.";
                    return false;
                }
                var copy = Instantiate(draft);
                copy.name = System.IO.Path.GetFileNameWithoutExtension(newPath);
                copy.hideFlags = HideFlags.None;
                try { AssetDatabase.CreateAsset(copy, newPath); }
                finally { if (!AssetDatabase.Contains(copy)) DestroyImmediate(copy); }
                if (!copy)
                {
                    error = "Unity did not create the layout asset.";
                    return false;
                }
                source = copy;
            }
            AssetDatabase.SaveAssetIfDirty(source);
            sourceSnapshot = EditorJsonUtility.ToJson(source);
            savedDraft = EditorJsonUtility.ToJson(draft);
            UpdateUnsaved();
            return true;
        }

        static bool IsUniqueLivePath(string path)
        {
            string suffix = "/Resources/" + HudStudioLayoutProfile.Resource + ".asset";
            if (string.IsNullOrEmpty(path) || !path.EndsWith(suffix, StringComparison.Ordinal)) return false;
            return !AssetDatabase.FindAssets("HudLayout").Select(AssetDatabase.GUIDToAssetPath)
                .Any(asset => asset != path && asset.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
        }

        void RestoreHistory(Stack<string> from, Stack<string> to)
        {
            if (from.Count == 0) return;
            to.Push(EditorJsonUtility.ToJson(draft));
            EditorJsonUtility.FromJsonOverwrite(from.Pop(), draft);
            UpdateUnsaved();
            dirty = true;
            Repaint();
        }

        void Update()
        {
            if (!playing) return;
            elapsed = (float)(EditorApplication.timeSinceStartup - started);
            if (elapsed >= 12) { elapsed = 12; playing = false; }
            Repaint();
        }

        void OnGUI()
        {
            if (!draft) UseProfile(source);
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var asset = (HudStudioLayoutProfile)EditorGUILayout.ObjectField(source, typeof(HudStudioLayoutProfile), false);
                if (asset != source && (!hasUnsavedChanges ||
                    EditorUtility.DisplayDialog("Discard unsaved layout?", "Save first to keep the current layout edits.", "Discard", "Keep editing")))
                    UseProfile(asset);
                if (GUILayout.Button("Save Layout", EditorStyles.toolbarButton, GUILayout.Width(84))) SaveProfile();
                using (new EditorGUI.DisabledScope(undo.Count == 0))
                    if (GUILayout.Button("Undo", EditorStyles.toolbarButton, GUILayout.Width(45))) RestoreHistory(undo, redo);
                using (new EditorGUI.DisabledScope(redo.Count == 0))
                    if (GUILayout.Button("Redo", EditorStyles.toolbarButton, GUILayout.Width(45))) RestoreHistory(redo, undo);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(262))) DrawCatalog();
                using (new EditorGUILayout.VerticalScope()) DrawStage();
            }
        }

        void DrawCatalog()
        {
            EditorGUILayout.LabelField("HUD elements", EditorStyles.boldLabel);
            search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            for (int i = 0; i < Catalog.Length; i++)
            {
                var item = Catalog[i];
                if (search.Length > 0 && item.title.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                    item.space.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                string title = item.Ready ? item.title : item.title + " · pending";
                if (GUILayout.Toggle(selected == i, new GUIContent(title, item.space), EditorStyles.miniButton) && selected != i)
                {
                    selected = i;
                    scenario = 0;
                    sampleOverride = null;
                    ClearStage();
                }
            }
            EditorGUILayout.EndScrollView();
        }

        void DrawStage()
        {
            var entry = Catalog[selected];
            EditorGUILayout.LabelField(entry.title, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(entry.space, EditorStyles.miniLabel);
            if (entry.Ready)
            {
                int next = EditorGUILayout.Popup("Sample", scenario, entry.cases);
                if (next != scenario) { scenario = next; sampleOverride = null; ClearStage(); }
                if (entry.CanMove) PlacementFields(entry.id);
                else EditorGUILayout.LabelField("Location follows the sample target and camera.", EditorStyles.miniLabel);
            }
            else EditorGUILayout.HelpBox("This HUD family is inventoried. Its production preview adapter is pending.", MessageType.Info);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!entry.Ready))
                    if (GUILayout.Button("Trigger Preview")) Trigger(false);
                if (GUILayout.Button("Show Together")) Trigger(true);
                if (GUILayout.Button("Clear", GUILayout.Width(55))) ClearStage();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                var nextVr = EditorGUILayout.ToggleLeft("Simulate VR layout", vr, GUILayout.Width(128));
                if (nextVr != vr) { vr = nextVr; dirty = true; }
                showBounds = EditorGUILayout.ToggleLeft("Show bounds", showBounds, GUILayout.Width(99));
                aspect = EditorGUILayout.Popup(aspect, AspectLabels);
            }
            float nextTime = EditorGUILayout.Slider("Seconds", elapsed, 0, 12);
            if (!Mathf.Approximately(nextTime, elapsed))
            {
                if (nextTime < elapsed && renderer != null) dirty = true;
                elapsed = nextTime;
                playing = false;
            }

            var area = GUILayoutUtility.GetRect(180, 210, GUILayout.ExpandHeight(true), GUILayout.ExpandWidth(true));
            DrawPreview(Fit(area, Aspects[aspect]));
            EditorGUILayout.LabelField(vr
                ? "Flat framing of player-view placement. Headset fit requires a device check."
                : "Reference canvas 1280 × 800. Bounds come from the rendered graphics.", EditorStyles.miniLabel);
            bool enabled = EditorGUILayout.ToggleLeft("Apply this saved layout in the game", draft.enabledInGame);
            if (enabled != draft.enabledInGame)
                Change(() => draft.enabledInGame = enabled);
            if (draft.enabledInGame)
                EditorGUILayout.HelpBox("Live layout reads a validated HudLayout asset under Resources/HUDStudio on the next session.", MessageType.Info);
        }

        void PlacementFields(string id)
        {
            var current = draft.Find(id);
            var oldOffset = current?.offset ?? Vector2.zero;
            var oldScale = current?.scale ?? 1;
            var offset = EditorGUILayout.Vector2Field("Offset · canvas units", oldOffset);
            float scale = EditorGUILayout.Slider("Scale", oldScale, .5f, 1.5f);
            if (offset != oldOffset || !Mathf.Approximately(scale, oldScale)) SetPlacement(id, offset, scale);
            if (GUILayout.Button("Restore default placement", GUILayout.Width(175)) && current != null)
                Change(() => draft.placements.Remove(current));
            var error = draft.ValidationError();
            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
        }

        void SetPlacement(string id, Vector2 offset, float scale)
        {
            Change(() =>
            {
                var item = draft.Find(id);
                if (item == null)
                {
                    item = new HudStudioLayoutProfile.Placement { id = id };
                    draft.placements.Add(item);
                }
                item.offset = offset;
                item.scale = scale;
            });
        }

        void Change(Action change)
        {
            undo.Push(EditorJsonUtility.ToJson(draft));
            redo.Clear();
            change();
            UpdateUnsaved();
            dirty = true;
            Repaint();
        }

        void Trigger(bool all)
        {
            combined = all;
            stageTriggered = true;
            elapsed = 0;
            started = EditorApplication.timeSinceStartup;
            playing = true;
            dirty = true;
            Repaint();
        }

        void ClearStage()
        {
            playing = combined = stageTriggered = false;
            elapsed = 0;
            renderError = null;
            ReleasePreview();
            dirty = false;
            Repaint();
        }

        static Rect Fit(Rect bounds, float ratio)
        {
            float width = Mathf.Min(bounds.width, bounds.height * ratio);
            float height = width / ratio;
            return new Rect(bounds.center - new Vector2(width, height) * .5f, new Vector2(width, height));
        }

        void DrawPreview(Rect area)
        {
            if (Event.current.type != EventType.Repaint || area.width < 3 || area.height < 3) return;
            EditorGUI.DrawRect(area, Backdrop);
            if (dirty) BuildStage();
            if (renderer == null)
            {
                GUI.Label(area, renderError ?? "Choose a sample, then Trigger Preview.", EditorStyles.centeredGreyMiniLabel);
                return;
            }
            renderer.BeginPreview(area, GUIStyle.none);
            try { RenderFrame(elapsed); }
            finally
            {
                var texture = renderer.EndPreview();
                if (texture) GUI.DrawTexture(area, texture, ScaleMode.StretchToFill, false);
            }
            if (!showBounds || bounds.Count == 0) return;
            float left = bounds.Min(item => item.xMin);
            float top = 1 - bounds.Max(item => item.yMax);
            float right = bounds.Max(item => item.xMax);
            float bottom = 1 - bounds.Min(item => item.yMin);
            bool clipped = left < 0 || top < 0 || right > 1 || bottom > 1;
            var boundsLabel = new Rect(area.x + 6, area.yMax - 19, area.width - 12, 16);
            EditorGUI.DrawRect(boundsLabel, new Color(.04f, .05f, .08f, .88f));
            GUI.Label(boundsLabel, $"  From top left   X {left:P0}–{right:P0}   Y {top:P0}–{bottom:P0}" +
                (clipped ? "   ·   clipped" : ""), EditorStyles.whiteMiniLabel);
            foreach (var item in bounds)
            {
                var box = new Rect(area.x + item.xMin * area.width, area.y + (1 - item.yMax) * area.height,
                    item.width * area.width, item.height * area.height);
                var color = item.xMin < 0 || item.yMin < 0 || item.xMax > 1 || item.yMax > 1
                    ? new Color(1f, .35f, .38f) : new Color(.3f, 1f, .76f);
                DrawBounds(box, area, color);
            }
        }

        static void DrawBounds(Rect box, Rect area, Color color)
        {
            if (!box.Overlaps(area)) return;
            float x = Mathf.Max(box.xMin, area.xMin), y = Mathf.Max(box.yMin, area.yMin);
            float right = Mathf.Min(box.xMax, area.xMax), bottom = Mathf.Min(box.yMax, area.yMax);
            EditorGUI.DrawRect(new Rect(x, y, right - x, 1), color);
            EditorGUI.DrawRect(new Rect(x, bottom - 1, right - x, 1), color);
            EditorGUI.DrawRect(new Rect(x, y, 1, bottom - y), color);
            EditorGUI.DrawRect(new Rect(right - 1, y, 1, bottom - y), color);
        }

        void BuildStage()
        {
            ReleasePreview();
            dirty = false;
            renderError = null;
            if (!stageTriggered || (!combined && !Catalog[selected].Ready)) return;
            try
            {
                renderer = new PreviewRenderUtility();
                var camera = renderer.camera;
                camera.cameraType = CameraType.Game;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                camera.GetUniversalAdditionalCameraData().allowXRRendering = false;
                camera.orthographic = true;
                camera.orthographicSize = 4;
                camera.transform.position = Vector3.back;
                camera.nearClipPlane = .01f;
                camera.farClipPlane = 10;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Backdrop;

                var root = new GameObject("HUD Studio isolated canvas", typeof(RectTransform));
                root.SetActive(false);
                renderer.AddSingleGO(root);
                root.hideFlags = HideFlags.HideAndDontSave;
                previewRoot = (RectTransform)root.transform;
                var canvas = root.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1;
                if (combined)
                {
                    foreach (var entry in Catalog.Where(entry => entry.Ready).OrderBy(entry => LayerOrder(entry.id)))
                        AddWidget(canvas, entry.id, "together");
                }
                else
                    AddWidget(canvas, Catalog[selected].id, sampleOverride ?? Catalog[selected].cases[scenario].ToLowerInvariant().Replace(' ', '-'));
                root.SetActive(true);
            }
            catch (Exception error)
            {
                renderError = "Preview unavailable: " + error.Message;
                ReleasePreview();
            }
        }

        static int LayerOrder(string id) => id switch
        {
            "disaster-warning" => 0,
            "active-disasters" => 1,
            "kill-feed" => 2,
            "objective-waypoints" => 3,
            "mystery-body-guide" => 4,
            "weapon" => 5,
            "equipment-receipt" => 6,
            _ => 7
        };

        void AddWidget(Canvas surface, string id, string state)
        {
            var group = HudStudioLayout.Container(previewRoot, id);
            var placement = draft.Find(id);
            if (placement != null && Catalog.Any(entry => entry.id == id && entry.CanMove) && draft.ValidationError() == null)
                HudStudioLayout.Apply(group, placement.offset, placement.scale);
            var tick = id switch
            {
                "weapon" => HudStudioWeaponPreview.Create(group, state, vr),
                "equipment-receipt" => HudStudioAuxPreview.Create(group, state),
                "objective-waypoints" or "mystery-body-guide" =>
                    HudStudioSpatialPreview.Create(id, group, surface, state, renderer.camera),
                _ => HudStudioMatchPreview.Create(id, group, state, vr)
            };
            if (tick == null) throw new InvalidOperationException("Missing preview adapter for " + id);
            present.Add(tick);
        }

        void RenderFrame(float time)
        {
            var camera = renderer.camera;
            var target = camera.targetTexture;
            var canvas = previewRoot.GetComponent<Canvas>();
            camera.pixelRect = new Rect(0, 0, target.width, target.height);
            camera.aspect = target.width / (float)target.height;
            Vector2 size = CandyHudLayout.ReferenceSize;
            canvas.scaleFactor = Mathf.Min(target.width / size.x, target.height / size.y);
            Canvas.ForceUpdateCanvases();
            foreach (var tick in present) tick(Mathf.Max(0, time));
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(previewRoot);
            foreach (var graphic in previewRoot.GetComponentsInChildren<Graphic>(false))
            {
                graphic.SetAllDirty();
                graphic.canvasRenderer.cull = false;
                graphic.Rebuild(CanvasUpdate.PreRender);
            }
            Canvas.ForceUpdateCanvases();
            MeasureBounds(camera);
            renderer.Render(true, false);
        }

        void MeasureBounds(Camera camera)
        {
            bounds.Clear();
            var corners = new Vector3[4];
            foreach (var graphic in previewRoot.GetComponentsInChildren<Graphic>(false))
            {
                if (!graphic.enabled || graphic.color.a <= .01f || graphic.canvasRenderer.GetInheritedAlpha() <= .01f) continue;
                graphic.rectTransform.GetWorldCorners(corners);
                Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
                foreach (var corner in corners)
                {
                    Vector2 point = camera.WorldToViewportPoint(corner);
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                }
                if ((max - min).sqrMagnitude > .0000001f) bounds.Add(Rect.MinMaxRect(min.x, min.y, max.x, max.y));
            }
        }

        void ReleasePreview()
        {
            renderer?.Cleanup();
            renderer = null;
            previewRoot = null;
            present.Clear();
            bounds.Clear();
        }

        internal void ConfigureForTest(string id, string state, bool vr = false)
        {
            selected = Array.FindIndex(Catalog, item => item.id == id && item.Ready);
            if (selected < 0) throw new ArgumentException("No production HUD preview for " + id);
            sampleOverride = state;
            this.vr = vr;
            Trigger(false);
            playing = false;
        }

        internal void ConfigureCombinedForTest() { Trigger(true); playing = false; }
        internal void LoadProfileForTest(HudStudioLayoutProfile profile) => UseProfile(profile);
        internal void ConfigureLayoutForTest(Vector2 offset, float scale) => SetPlacement(Catalog[selected].id, offset, scale);
        internal IReadOnlyList<Rect> BoundsForTest() => bounds;
        internal void ReplayForTest() { Trigger(false); playing = false; }

        internal Texture2D RenderForTest(int width, int height, float seconds)
        {
            if (dirty) BuildStage();
            if (renderer == null) throw new InvalidOperationException(renderError ?? "No preview was triggered.");
            renderer.BeginStaticPreview(new Rect(0, 0, width, height));
            try { RenderFrame(seconds); }
            catch
            {
                var image = renderer.EndStaticPreview();
                if (image) DestroyImmediate(image);
                throw;
            }
            return renderer.EndStaticPreview();
        }
    }
}
