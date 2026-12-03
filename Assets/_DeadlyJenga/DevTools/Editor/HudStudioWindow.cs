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
            public bool CanMove => HudStudioLayoutProfile.IsMovable(id);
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
        static readonly Color Selection = new Color(.34f, .9f, .82f);
        readonly List<(string id, Rect area, string field)> hitRegions = new();
        readonly Dictionary<string, RectTransform> widgetGroups = new();
        readonly Dictionary<string, Rect> selectionBounds = new();
        string pickingVariant;
        int pickerControl;
        Texture2D pickedImage;
        bool pickerChanged;
        Vector2 scroll, inspectorScroll;
        Vector2 dragStart, dragOriginal, dragOffset;
        Rect dragViewport;
        string dragId;
        float dragScale;
        int dragControl;
        bool focusWarningTitle, showPending;
        string status;
        int selected, scenario, aspect;
        bool vr, combined, showBounds, playing, stageTriggered, dirty;
        float elapsed;
        double started;
        string sampleOverride, renderError, search = "";

        [MenuItem("Tools/Deadly Jenga/HUD Studio")]
        public static void Open() => GetWindow<HudStudioWindow>("HUD Studio");

        void OnEnable()
        {
            minSize = new Vector2(910, 520);
            if (!stageTriggered && Catalog[selected].Ready) { stageTriggered = true; dirty = true; }
            saveChangesMessage = "Save the HUD Studio layout before closing?";
            if (!draft) UseProfile(source);
            UpdateUnsaved();
        }

        void OnDisable()
        {
            EndDrag(false);
            ReleasePreview();
        }

        void OnDestroy() => ReleaseDraft();
        void UpdateUnsaved() => hasUnsavedChanges = draft && EditorJsonUtility.ToJson(draft) != savedDraft;

        void OnLostFocus() => EndDrag(false);

        void UseProfile(HudStudioLayoutProfile profile)
        {
            EndDrag(false);
            ReleaseDraft();
            undo.Clear();
            redo.Clear();
            source = profile;
            status = null;
            sourceSnapshot = source ? EditorJsonUtility.ToJson(source) : null;
            draft = source ? Instantiate(source) : CreateInstance<HudStudioLayoutProfile>();
            draft.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSaveInBuild;
            draft.enabledInGame = false;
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

        void SaveProfile(bool asCopy = false)
        {
            string path = null;
            if ((asCopy || !source || IsGameLayoutPath(AssetDatabase.GetAssetPath(source))) &&
                draft.ValidationError() == null)
            {
                path = EditorUtility.SaveFilePanelInProject("Save HUD layout", "HudLayout", "asset", "Choose a new asset.");
                if (string.IsNullOrEmpty(path)) return;
            }
            try
            {
                if (TrySaveProfile(path, out string error)) status = "Layout saved";
                else EditorUtility.DisplayDialog("HUD layout could not be saved", error, "OK");
            }
            catch (Exception error)
            {
                EditorUtility.DisplayDialog("HUD layout could not be saved", error.Message, "OK");
            }
        }

        internal bool TrySaveProfile(string newPath, out string error)
        {
            error = draft.ValidationError();
            bool overwrite = source && string.IsNullOrEmpty(newPath);
            if (overwrite && (IsGameLayoutPath(AssetDatabase.GetAssetPath(source)) || source.enabledInGame ||
                EditorUtility.IsDirty(source) || sourceSnapshot != EditorJsonUtility.ToJson(source)))
                error = "The saved layout changed or is applied to Game. Use Save As to keep your draft.";
            if (overwrite && !AssetDatabase.IsOpenForEdit(source))
                error = "The layout cannot be updated. Use Save As to keep your draft.";
            if (!overwrite && IsGameLayoutPath(newPath))
                error = "Choose another name. HUDStudio/HudLayout is reserved for Apply to Game.";
            if (error != null) return false;

            if (overwrite)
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

        internal static bool IsGameLayoutPath(string path) =>
            !string.IsNullOrEmpty(path) && System.IO.Path.ChangeExtension(path.Replace('\\', '/'), null)
                .EndsWith("/Resources/" + HudStudioLayoutProfile.Resource, StringComparison.OrdinalIgnoreCase);

        static string[] GameLayoutPaths() => AssetDatabase.FindAssets("HudLayout")
            .Select(AssetDatabase.GUIDToAssetPath).Where(IsGameLayoutPath).ToArray();

        void ApplyToGame()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!source || IsGameLayoutPath(AssetDatabase.GetAssetPath(source)) || hasUnsavedChanges ||
                EditorUtility.IsDirty(source) || sourceSnapshot != EditorJsonUtility.ToJson(source))
            {
                EditorUtility.DisplayDialog("Save a current layout", "Save or reopen the layout before applying it to Game.", "OK");
                return;
            }
            var paths = GameLayoutPaths();
            if (paths.Length > 1)
            {
                EditorUtility.DisplayDialog("Multiple Game layouts", "Keep one HUDStudio/HudLayout resource before applying.", "OK");
                return;
            }

            var applied = Instantiate(draft);
            applied.enabledInGame = true;
            try
            {
                string error = applied.ValidationError();
                if (error != null)
                {
                    EditorUtility.DisplayDialog("Layout needs a change", error, "OK");
                    return;
                }

                var path = paths.Length == 1 ? paths[0] : null;
                var active = path == null ? null : AssetDatabase.LoadAssetAtPath<HudStudioLayoutProfile>(path);
                if (path != null && (!active || EditorUtility.IsDirty(active) || !AssetDatabase.IsOpenForEdit(active)))
                {
                    EditorUtility.DisplayDialog("Game layout is unavailable", "Save or unlock the existing Game layout first.", "OK");
                    return;
                }
                if (active && !EditorUtility.DisplayDialog("Replace the Game layout?",
                    "This will apply the saved Studio layout the next time you enter Play Mode.", "Apply", "Cancel")) return;

                if (active)
                {
                    EditorUtility.CopySerializedManagedFieldsOnly(applied, active);
                    EditorUtility.SetDirty(active);
                }
                else
                {
                    var script = AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(draft));
                    var visualFolder = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(script)).Replace('\\', '/');
                    var resourcesFolder = visualFolder + "/Resources";
                    if (!AssetDatabase.IsValidFolder(resourcesFolder)) AssetDatabase.CreateFolder(visualFolder, "Resources");
                    if (!AssetDatabase.IsValidFolder(resourcesFolder + "/HUDStudio"))
                        AssetDatabase.CreateFolder(resourcesFolder, "HUDStudio");
                    path = resourcesFolder + "/" + HudStudioLayoutProfile.Resource + ".asset";
                    if (AssetDatabase.LoadMainAssetAtPath(path) || System.IO.File.Exists(path))
                        throw new InvalidOperationException("A different asset already owns the Game layout path.");
                    applied.hideFlags = HideFlags.None;
                    AssetDatabase.CreateAsset(applied, path);
                    active = applied;
                }

                AssetDatabase.SaveAssetIfDirty(active);
                status = "Applied to Game · takes effect next Play Mode";
            }
            catch (Exception error)
            {
                EditorUtility.DisplayDialog("Game layout could not be applied", error.Message, "OK");
            }
            finally
            {
                if (!AssetDatabase.Contains(applied)) DestroyImmediate(applied);
            }
        }

        void RestoreGameDefaults()
        {
            var paths = GameLayoutPaths();
            if (paths.Length != 1)
            {
                status = paths.Length == 0 ? "Game uses the default HUD" : "Resolve duplicate Game layouts first";
                return;
            }
            var active = AssetDatabase.LoadAssetAtPath<HudStudioLayoutProfile>(paths[0]);
            if (!active || EditorUtility.IsDirty(active) || !AssetDatabase.IsOpenForEdit(active))
            {
                status = "Game layout could not be updated";
                return;
            }
            if (active.enabledInGame)
            {
                if (!EditorUtility.DisplayDialog("Restore Game defaults?",
                    "Your saved Studio layout will still be available.", "Restore Defaults", "Cancel")) return;
                active.enabledInGame = false;
                EditorUtility.SetDirty(active);
                AssetDatabase.SaveAssetIfDirty(active);
            }
            status = "Defaults restored · next Play Mode";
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
            HandleImagePicker();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                var asset = (HudStudioLayoutProfile)EditorGUILayout.ObjectField(source,
                    typeof(HudStudioLayoutProfile), false, GUILayout.MinWidth(110));
                GUILayout.Label(hasUnsavedChanges ? "Unsaved edits" : status ?? "HUD Layout",
                    EditorStyles.miniLabel, GUILayout.MinWidth(115));
                GUILayout.FlexibleSpace();
                if (asset != source && (!hasUnsavedChanges ||
                    EditorUtility.DisplayDialog("Discard unsaved layout?", "Save first to keep the current layout edits.", "Discard", "Keep editing")))
                    UseProfile(asset);
                if (GUILayout.Button("Save Layout", EditorStyles.toolbarButton, GUILayout.Width(84))) SaveProfile();
                if (GUILayout.Button("Save As…", EditorStyles.toolbarButton, GUILayout.Width(69))) SaveProfile(true);
                using (new EditorGUI.DisabledScope(!source || hasUnsavedChanges || EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button(new GUIContent("Apply to Game", "Save this layout, then apply it to the next Play Mode."),
                        EditorStyles.toolbarButton, GUILayout.Width(96))) ApplyToGame();
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button("Game Defaults", EditorStyles.toolbarButton, GUILayout.Width(87)))
                        RestoreGameDefaults();
                using (new EditorGUI.DisabledScope(undo.Count == 0))
                    if (GUILayout.Button("Undo", EditorStyles.toolbarButton, GUILayout.Width(45))) RestoreHistory(undo, redo);
                using (new EditorGUI.DisabledScope(redo.Count == 0))
                    if (GUILayout.Button("Redo", EditorStyles.toolbarButton, GUILayout.Width(45))) RestoreHistory(redo, undo);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(192))) DrawCatalog();
                using (new EditorGUILayout.VerticalScope()) DrawStage();
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(232))) DrawInspector();
            }
        }

        void DrawCatalog()
        {
            EditorGUILayout.LabelField("HUD elements", EditorStyles.boldLabel);
            search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
            showPending = EditorGUILayout.ToggleLeft("Show planned elements", showPending);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            for (int i = 0; i < Catalog.Length; i++)
            {
                var item = Catalog[i];
                if (!item.Ready && !showPending) continue;
                if (search.Length > 0 && item.title.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                    item.space.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                string title = item.Ready ? item.title : item.title + " · pending";
                if (GUILayout.Toggle(selected == i, new GUIContent(title, item.space), EditorStyles.miniButton) && selected != i)
                {
                    SelectWidget(i);
                }
            }
            EditorGUILayout.EndScrollView();
        }

        void DrawStage()
        {
            var entry = Catalog[selected];
            EditorGUILayout.LabelField(entry.title, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(entry.space, EditorStyles.miniLabel);
            if (entry.Ready && combined)
                EditorGUILayout.LabelField("Sample", "Default samples together");
            else if (entry.Ready)
            {
                int next = EditorGUILayout.Popup("Sample", scenario, entry.cases);
                if (next != scenario)
                {
                    scenario = next;
                    sampleOverride = null;
                    ShowStill();
                }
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
                var nextVr = EditorGUILayout.ToggleLeft("Weapon VR sample", vr, GUILayout.Width(135));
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
            EditorGUILayout.LabelField(vr ? "Flat viewport with VR weapon styling." :
                "Drag a highlighted element. Click warning art or title to edit.", EditorStyles.miniLabel);
        }

        void SelectWidget(int index)
        {
            selected = index;
            scenario = 0;
            sampleOverride = null;
            if (!combined) ShowStill();
        }

        void ShowStill()
        {
            Trigger(false);
            playing = false;
            if (!Catalog[selected].Ready) ClearStage();
        }

        void DrawInspector()
        {
            var entry = Catalog[selected];
            EditorGUILayout.LabelField(entry.title, EditorStyles.boldLabel);
            inspectorScroll = EditorGUILayout.BeginScrollView(inspectorScroll);
            float labelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 100;
            try
            {
                if (entry.Ready)
                {
                    if (entry.id == "disaster-warning") DrawWarningArtwork();
                    if (entry.CanMove) PlacementFields(entry.id);
                    else EditorGUILayout.HelpBox("Location follows the target and player camera.", MessageType.Info);
                }
                else EditorGUILayout.HelpBox("Editing for this HUD element is planned.", MessageType.Info);
            }
            finally { EditorGUIUtility.labelWidth = labelWidth; }
            EditorGUILayout.EndScrollView();
        }

        string StageScenario => combined ? "together" :
            sampleOverride ?? Catalog[selected].cases[scenario].ToLowerInvariant().Replace(' ', '-');

        void DrawWarningArtwork()
        {
            string sample = StageScenario;
            string variant = HudStudioMatchPreview.WarningVariant(sample);
            var current = draft.FindWarning(variant);
            EditorGUILayout.LabelField("Warning artwork", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Default · " + HudStudioMatchPreview.WarningDefaultTitle(sample), EditorStyles.miniLabel);
            GUI.SetNextControlName("HUD warning title");
            string title = EditorGUILayout.TextField("Title override", current?.title ?? "");
            if (focusWarningTitle && Event.current.type == EventType.Repaint)
            {
                EditorGUI.FocusTextInControl("HUD warning title");
                focusWarningTitle = false;
            }
            if (title != (current?.title ?? "")) SetWarning(variant, title, current?.image);
            var effectiveImage = current?.image ? current.image : HudStudioMatchPreview.WarningDefaultImage(sample);
            var thumbnail = GUILayoutUtility.GetRect(80, 92, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(thumbnail, Backdrop);
                if (effectiveImage) GUI.DrawTexture(thumbnail, effectiveImage, ScaleMode.ScaleToFit);
            }
            if (GUI.Button(thumbnail, GUIContent.none, GUIStyle.none)) OpenWarningImagePicker();
            if (GUILayout.Button("Choose Image…")) OpenWarningImagePicker();
            var image = (Texture2D)EditorGUILayout.ObjectField("Image override", current?.image, typeof(Texture2D), false);
            if (image != current?.image) SetWarning(variant, title, image);
            using (new EditorGUI.DisabledScope(current == null))
                if (GUILayout.Button("Restore default artwork")) SetWarning(variant, "", null);
            EditorGUILayout.Space(10);
        }

        void SetWarning(string variant, string title, Texture2D image)
        {
            Change(() =>
            {
                var current = draft.FindWarning(variant);
                if (current != null) draft.warnings.Remove(current);
                if (!string.IsNullOrWhiteSpace(title) || image)
                    draft.warnings.Add(new HudStudioLayoutProfile.WarningArtwork { variant = variant, title = title, image = image });
            });
        }

        void PlacementFields(string id)
        {
            var current = draft.Find(id);
            var oldOffset = current?.offset ?? Vector2.zero;
            var oldScale = current?.scale ?? 1;
            var offset = EditorGUILayout.Vector2Field("Offset · canvas units", oldOffset);
            float scale = EditorGUILayout.Slider("Scale", oldScale, .5f, 1.5f);
            if (offset != oldOffset || !Mathf.Approximately(scale, oldScale)) SetPlacement(id, offset, scale);
            var placementError = current == null ? null : HudStudioLayoutProfile.GamePlacementError(current);
            if (placementError != null) EditorGUILayout.HelpBox(placementError, MessageType.Warning);
            if (GUILayout.Button("Restore default placement", GUILayout.Width(175)) && current != null)
                Change(() => draft.placements.Remove(current));
            var error = draft.ValidationError();
            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
        }

        void SetPlacement(string id, Vector2 offset, float scale) =>
            Change(() => WritePlacement(id, offset, scale));

        void WritePlacement(string id, Vector2 offset, float scale)
        {
            var item = draft.Find(id);
            if (item == null)
            {
                item = new HudStudioLayoutProfile.Placement { id = id };
                draft.placements.Add(item);
            }
            item.offset = offset;
            item.scale = scale;
        }

        void HandleImagePicker()
        {
            var evt = Event.current;
            if (pickingVariant == null || evt.type != EventType.ExecuteCommand ||
                EditorGUIUtility.GetObjectPickerControlID() != pickerControl) return;
            if (evt.commandName == "ObjectSelectorUpdated")
            {
                pickedImage = EditorGUIUtility.GetObjectPickerObject() as Texture2D;
                pickerChanged = true;
                evt.Use();
            }
            else if (evt.commandName == "ObjectSelectorClosed")
            {
                var closedImage = EditorGUIUtility.GetObjectPickerObject() as Texture2D;
                if (pickerChanged && closedImage == pickedImage)
                    SetWarning(pickingVariant, draft.FindWarning(pickingVariant)?.title, closedImage);
                pickingVariant = null;
                evt.Use();
            }
        }

        void OpenWarningImagePicker()
        {
            pickingVariant = HudStudioMatchPreview.WarningVariant(StageScenario);
            pickerControl = GUIUtility.GetControlID(FocusType.Passive);
            pickerChanged = false;
            var current = draft.FindWarning(pickingVariant)?.image;
            EditorGUIUtility.ShowObjectPicker<Texture2D>(current, false, "", pickerControl);
        }

        static Rect ToGui(Rect area, Rect box) => new Rect(area.x + box.xMin * area.width,
            area.y + (1 - box.yMax) * area.height, box.width * area.width, box.height * area.height);

        internal static Vector2 PointerOffset(Vector2 delta, Rect area)
        {
            var size = CandyHudLayout.ReferenceSize;
            float logicalPerPixel = Mathf.Max(size.x / area.width, size.y / area.height);
            return new Vector2(delta.x, -delta.y) * logicalPerPixel;
        }

        void HandleViewport(Rect area)
        {
            int control = GUIUtility.GetControlID("HUD Studio viewport".GetHashCode(), FocusType.Passive, area);
            var evt = Event.current;
            if (dragId != null && GUIUtility.hotControl != dragControl) EndDrag(false);
            if (dragId != null)
            {
                if (evt.type == EventType.MouseDrag)
                {
                    var offset = dragOriginal + PointerOffset(evt.mousePosition - dragStart, dragViewport);
                    offset = new Vector2(Mathf.Clamp(Mathf.Round(offset.x), -1280, 1280),
                        Mathf.Clamp(Mathf.Round(offset.y), -800, 800));
                    dragOffset = offset;
                    if (widgetGroups.TryGetValue(dragId, out var group)) HudStudioLayout.Apply(group, dragOffset, dragScale);
                    Repaint();
                    evt.Use();
                }
                else if (evt.type == EventType.MouseUp && evt.button == 0)
                {
                    EndDrag(true);
                    evt.Use();
                }
                else if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape)
                {
                    EndDrag(false);
                    evt.Use();
                }
                return;
            }

            if (evt.type != EventType.MouseDown || evt.button != 0 || !area.Contains(evt.mousePosition)) return;
            for (int i = hitRegions.Count - 1; i >= 0; i--)
            {
                var hit = hitRegions[i];
                if (!ToGui(area, hit.area).Contains(evt.mousePosition)) continue;
                int index = Array.FindIndex(Catalog, entry => entry.id == hit.id);
                if (index < 0) return;
                if (index != selected) SelectWidget(index);
                playing = false;

                if (hit.field == "Illustration") OpenWarningImagePicker();
                else if (hit.field == "Warning title") focusWarningTitle = true;
                else if (Catalog[index].CanMove)
                {
                    dragId = hit.id;
                    dragViewport = area;
                    dragStart = evt.mousePosition;
                    var placement = draft.Find(hit.id);
                    bool validPlacement = HudStudioLayoutProfile.IsValidPlacement(placement);
                    dragOffset = dragOriginal = validPlacement ? placement.offset : Vector2.zero;
                    dragScale = validPlacement ? placement.scale : 1f;
                    dragControl = control;
                    GUIUtility.keyboardControl = 0;
                    GUIUtility.hotControl = control;
                }
                Repaint();
                evt.Use();
                return;
            }
        }

        void EndDrag(bool commit)
        {
            if (dragId == null) return;
            if (GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
            string id = dragId;
            dragId = null;
            if (commit && dragOffset != dragOriginal) SetPlacement(id, dragOffset, dragScale);
            dirty = true;
            Repaint();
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
            if (area.width < 3 || area.height < 3) return;
            HandleViewport(area);
            if (Event.current.type != EventType.Repaint) return;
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
            DrawSelection(area);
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
                var box = ToGui(area, item);
                var color = item.xMin < 0 || item.yMin < 0 || item.xMax > 1 || item.yMax > 1
                    ? new Color(1f, .35f, .38f) : new Color(.3f, 1f, .76f);
                DrawBounds(box, area, color);
            }
        }

        void DrawSelection(Rect viewport)
        {
            string selectedId = Catalog[selected].id;
            if (selectionBounds.TryGetValue(selectedId, out var extent))
                DrawBounds(ToGui(viewport, extent), viewport, Selection);
            foreach (var hit in hitRegions)
            {
                if (hit.id != selectedId) continue;
                var box = ToGui(viewport, hit.area);
                if (hit.field != null)
                {
                    DrawBounds(box, viewport, Selection);
                    EditorGUIUtility.AddCursorRect(box, MouseCursor.Link);
                }
                else if (Catalog[selected].CanMove)
                    EditorGUIUtility.AddCursorRect(box, MouseCursor.MoveArrow);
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
                        AddWidget(canvas, entry.id, StageScenario);
                }
                else
                    AddWidget(canvas, Catalog[selected].id, StageScenario);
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
            widgetGroups.Add(id, group);
            var placement = draft.Find(id);
            if (dragId == id) HudStudioLayout.Apply(group, dragOffset, dragScale);
            else if (HudStudioLayoutProfile.IsValidPlacement(placement))
                HudStudioLayout.Apply(group, placement.offset, placement.scale);
            var tick = id switch
            {
                "weapon" => HudStudioWeaponPreview.Create(group, state, vr),
                "equipment-receipt" => HudStudioAuxPreview.Create(group, state),
                "objective-waypoints" or "mystery-body-guide" =>
                    HudStudioSpatialPreview.Create(id, group, surface, state, renderer.camera),
                _ => HudStudioMatchPreview.Create(id, group, state, draft)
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
            hitRegions.Clear();
            selectionBounds.Clear();
            var corners = new Vector3[4];
            foreach (var widget in widgetGroups.OrderBy(item => item.Value.GetSiblingIndex()))
            {
                Rect? extent = null;
                var fields = new List<(string id, Rect area, string field)>();
                foreach (var graphic in widget.Value.GetComponentsInChildren<Graphic>(false))
                {
                    if (!graphic.enabled || graphic.color.a <= .01f || graphic.canvasRenderer.GetInheritedAlpha() <= .01f)
                        continue;
                    graphic.rectTransform.GetWorldCorners(corners);
                    Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
                    foreach (var corner in corners)
                    {
                        Vector2 point = camera.WorldToViewportPoint(corner);
                        min = Vector2.Min(min, point);
                        max = Vector2.Max(max, point);
                    }
                    if ((max - min).sqrMagnitude <= .0000001f) continue;
                    var box = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                    bounds.Add(box);
                    extent = extent.HasValue ? Rect.MinMaxRect(Mathf.Min(extent.Value.xMin, box.xMin),
                        Mathf.Min(extent.Value.yMin, box.yMin), Mathf.Max(extent.Value.xMax, box.xMax),
                        Mathf.Max(extent.Value.yMax, box.yMax)) : box;
                    if (widget.Key == "disaster-warning" && graphic.name is "Illustration" or "Warning title")
                        fields.Add((widget.Key, box, graphic.name));
                    else hitRegions.Add((widget.Key, box, null));
                }
                if (extent.HasValue)
                {
                    selectionBounds.Add(widget.Key, extent.Value);
                    hitRegions.AddRange(fields);
                }
            }
        }

        void ReleasePreview()
        {
            renderer?.Cleanup();
            renderer = null;
            previewRoot = null;
            present.Clear();
            bounds.Clear();
            hitRegions.Clear();
            widgetGroups.Clear();
            selectionBounds.Clear();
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
        internal string PresentedWarningVariantForTest => HudStudioMatchPreview.WarningVariant(StageScenario);
        internal void LoadProfileForTest(HudStudioLayoutProfile profile) => UseProfile(profile);
        internal void ConfigureLayoutForTest(Vector2 offset, float scale) => SetPlacement(Catalog[selected].id, offset, scale);
        internal void ConfigureWarningForTest(string scenario, string title, Texture2D image) =>
            SetWarning(HudStudioMatchPreview.WarningVariant(scenario), title, image);
        internal Graphic WarningGraphicForTest(string name) =>
            previewRoot.GetComponentsInChildren<Graphic>(false).FirstOrDefault(graphic => graphic.name == name);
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
