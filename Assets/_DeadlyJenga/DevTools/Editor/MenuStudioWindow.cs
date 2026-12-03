using System;
using System.Collections.Generic;
using System.Linq;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace DeadlyJenga.DevTools.Editor
{
    public sealed class MenuStudioWindow : EditorWindow
    {
        [SerializeField] MenuStudioDefinition document;
        [SerializeField] MenuStudioDefinition sourceAsset;
        [SerializeField] string savedSource;
        [SerializeField] string savedDraft;
        [SerializeField] string selectedId;
        [SerializeField] string page = "map-actions";
        string search = "", previewState = "normal";
        VisualElement tree, inspector, graph, diagnostics;
        ObjectField assetField;
        Toggle enableField;
        Label pathField;
        IMGUIContainer preview;
        PreviewRenderUtility renderer;
        GameObject previewRoot;
        bool previewDirty = true;
        string previewError;
        string dragId;
        Vector2 dragStart, originalPosition, originalSize;
        bool resizing;
        float previewWorldHeight = 940;
        const float PreviewScale = .01f;
        static readonly string[] Parents = { "map-actions", "details-actions" };
        static readonly Color Ink = new Color(.065f, .075f, .11f);

        [MenuItem("Tools/Deadly Jenga/Menu Studio")]
        public static void Open() => GetWindow<MenuStudioWindow>("Menu Studio");

        public void SetDocument(MenuStudioDefinition value)
        {
            var replacement = value ? Instantiate(value) : MenuStudioDefinition.CreateDefault();
            if (value) replacement.name = value.name;
            replacement.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSaveInBuild;
            DisposeDraft();
            document = replacement;
            sourceAsset = value && AssetDatabase.Contains(value) ? value : null;
            savedSource = sourceAsset ? EditorJsonUtility.ToJson(sourceAsset) : null;
            savedDraft = EditorJsonUtility.ToJson(document);
            selectedId = document && document.controls != null ? document.controls.FirstOrDefault(c => c != null)?.id : null;
            previewDirty = true;
            if (rootVisualElement.childCount > 0) Refresh();
        }

        void OnEnable()
        {
            minSize = new Vector2(1050, 680);
            saveChangesMessage = "Save the Menu Studio draft before closing?";
            UpdateUnsavedState();
            Undo.undoRedoPerformed += OnUndo;
        }
        void OnDisable() { Undo.undoRedoPerformed -= OnUndo; DisposePreview(); }
        void OnDestroy() => DisposeDraft();
        void OnUndo() { previewDirty = true; if (tree != null) Refresh(); }

        internal MenuStudioDefinition WorkingDraft => document;

        void UpdateUnsavedState() => hasUnsavedChanges = document && EditorJsonUtility.ToJson(document) != savedDraft;

        public override void SaveChanges()
        {
            Save();
            if (!hasUnsavedChanges) base.SaveChanges();
        }

        void DisposeDraft()
        {
            if (!document || AssetDatabase.Contains(document)) return;
            Undo.ClearUndo(document);
            DestroyImmediate(document);
        }

        bool CanReplaceDraft() => !hasUnsavedChanges ||
            EditorUtility.DisplayDialog("Discard unsaved draft?", "Save the draft first to keep your edits.", "Discard edits", "Keep editing");

        public void CreateGUI()
        {
            rootVisualElement.Clear();
            rootVisualElement.style.backgroundColor = Ink;
            rootVisualElement.style.color = new Color(.87f, .9f, .95f);
            foreach (var guid in AssetDatabase.FindAssets("MenuStudioWindow t:StyleSheet"))
            {
                var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(AssetDatabase.GUIDToAssetPath(guid));
                if (sheet) rootVisualElement.styleSheets.Add(sheet);
            }
            var header = Row("studio-header");
            header.Add(new Label("MENU STUDIO") { name = "studio-title" });
            header.Add(new Label("MAP + MODE  /  ISOLATED PILOT") { name = "studio-subtitle" });
            var toolbar = Row("studio-toolbar");
            var asset = new ObjectField("Saved document") { objectType = typeof(MenuStudioDefinition), value = sourceAsset, allowSceneObjects = false };
            assetField = asset;
            asset.style.flexGrow = 1;
            asset.RegisterValueChangedCallback(e =>
            {
                if (CanReplaceDraft()) SetDocument(e.newValue as MenuStudioDefinition);
                else asset.SetValueWithoutNotify(sourceAsset);
            });
            toolbar.Add(asset);
            toolbar.Add(ActionButton("New draft", () =>
            {
                if (CanReplaceDraft()) SetDocument(null);
            }));
            toolbar.Add(ActionButton("Save draft…", Save));
            toolbar.Add(ActionButton("Undo", Undo.PerformUndo));
            toolbar.Add(ActionButton("Redo", Undo.PerformRedo));
            toolbar.Add(ActionButton("Validate", Refresh));
            toolbar.Add(ActionButton("HUD Studio", HudStudioWindow.Open));
            rootVisualElement.Add(header); rootVisualElement.Add(toolbar);
            var optIn = new Foldout { text = "Try this draft in Lobby — explicit opt-in", value = false };
            optIn.Add(new HelpBox("To try this in Lobby, select the existing MapModePilot asset under Resources/MenuStudio. Enable the checkbox in the draft, save explicitly, then re-enter Lobby. Unity's global save does not apply Menu Studio drafts.", HelpBoxMessageType.Info));
            var enable = new Toggle("Enable this document in Lobby") { value = document && document.enabledInLobby };
            enableField = enable;
            enable.SetEnabled(!EditorApplication.isPlaying);
            enable.RegisterValueChangedCallback(e => Edit("Change Menu Studio lobby opt-in", () => document.enabledInLobby = e.newValue)); optIn.Add(enable);
            pathField = new Label(); optIn.Add(pathField);
            rootVisualElement.Add(optIn);
            var body = Row("studio-body"); body.style.flexGrow = 1;
            var left = new VisualElement { name = "studio-tree-panel" };
            left.Add(Section("MENU TREE", "Containment and reading order"));
            var find = new ToolbarSearchField { value = search };
            find.RegisterValueChangedCallback(e => { search = e.newValue; RefreshTree(); });
            left.Add(find); tree = new ScrollView { name = "studio-tree" }; left.Add(tree);
            left.Add(new HelpBox("This pilot edits Map + Mode only. Existing commands and permission checks stay owned by the lobby.", HelpBoxMessageType.Info));
            var center = new VisualElement { name = "studio-center" }; center.style.flexGrow = 1;
            center.Add(Section("NAVIGATION", "Page links • moving a page never moves its controls"));
            graph = new VisualElement { name = "studio-graph" }; center.Add(graph);
            center.Add(Section("SAFE uGUI PREVIEW", "Shared pilot renderer • sample map data • no live commands"));
            var states = Row("studio-states");
            foreach (var state in new[] { "normal", "hover", "pressed", "disabled" })
            {
                string captured = state;
                states.Add(ActionButton(state, () => { previewState = captured; previewDirty = true; preview.MarkDirtyRepaint(); }));
            }
            center.Add(states);
            preview = new IMGUIContainer(DrawPreview) { name = "studio-preview" }; preview.style.flexGrow = 1; center.Add(preview);
            center.Add(new HelpBox("Preview is the shared pilot uGUI renderer, not a captured Lobby scene. Audio, vibration, touch reach and room behavior require Play Mode / device checks.", HelpBoxMessageType.Info));
            inspector = new ScrollView { name = "studio-inspector" };
            body.Add(left); body.Add(center); body.Add(inspector); rootVisualElement.Add(body);
            diagnostics = new ScrollView { name = "studio-validation" }; rootVisualElement.Add(diagnostics);
            if (!document || AssetDatabase.Contains(document)) SetDocument(document);
            Refresh();
        }

        static VisualElement Row(string name) { var row = new VisualElement { name = name }; row.style.flexDirection = FlexDirection.Row; return row; }
        static Button ActionButton(string text, Action action) => new Button(action) { text = text };
        static VisualElement Section(string title, string hint)
        {
            var group = new VisualElement(); group.AddToClassList("studio-section");
            group.Add(new Label(title)); var subtitle = new Label(hint); subtitle.AddToClassList("studio-muted"); group.Add(subtitle); return group;
        }

        void Refresh()
        {
            UpdateUnsavedState();
            if (tree == null || !document) return;
            assetField?.SetValueWithoutNotify(sourceAsset);
            enableField?.SetValueWithoutNotify(document.enabledInLobby);
            if (pathField != null) pathField.text = sourceAsset ? "Save destination: " + AssetDatabase.GetAssetPath(sourceAsset) : "New draft. Save draft… chooses its destination.";
            RefreshTree(); RefreshGraph(); RefreshInspector(); RefreshValidation(); previewDirty = true;
            preview.MarkDirtyRepaint();
        }

        void RefreshTree()
        {
            if (tree == null) return;
            tree.Clear(); if (!document || document.controls == null) return;
            foreach (string parent in Parents)
            {
                tree.Add(new Label(parent == "map-actions" ? "▾  MAP BROWSER" : "▾  SELECTION DETAILS"));
                foreach (var c in document.controls.Where(c => c != null && c.parentId == parent).OrderBy(c => c.order))
                {
                    if (!string.IsNullOrEmpty(search) && !(c.title + " " + c.id + " " + c.bindingKey).ToLowerInvariant().Contains(search.ToLowerInvariant())) continue;
                    string id = c.id;
                    var button = ActionButton("    " + (c.kind == "selection-summary" ? "▧  " : "●  ") + c.title, () => SelectControl(id));
                    button.name = "tree-" + id; button.tooltip = c.id + "\n" + c.bindingKey;
                    if (selectedId == id) button.AddToClassList("studio-selected");
                    tree.Add(button);
                }
            }
        }

        public void SelectControl(string id)
        {
            selectedId = id;
            var selected = document && document.controls != null ? document.controls.FirstOrDefault(c => c != null && c.id == id) : null;
            if (selected != null) page = selected.parentId;
            Refresh();
        }

        void RefreshGraph()
        {
            graph.Clear();
            var lane = Row("studio-graph-lane");
            var maps = ActionButton("MAP BROWSER\nStaging, selection, preview", () => { page = "map-actions"; RefreshGraph(); previewDirty = true; preview.MarkDirtyRepaint(); });
            maps.AddToClassList("studio-node"); if (page == "map-actions") maps.AddToClassList("studio-selected"); lane.Add(maps);
            bool hasDetails = document && document.controls != null && document.controls.Any(c => c != null && c.bindingKey == "studio.details.open");
            var wire = new Label(hasDetails ? "Details →\n← Back" : "No Details\nlink"); wire.AddToClassList("studio-wire"); lane.Add(wire);
            var details = ActionButton("SELECTION DETAILS\nPresentation-only page", () => { page = "details-actions"; RefreshGraph(); previewDirty = true; preview.MarkDirtyRepaint(); });
            details.AddToClassList("studio-node"); if (page == "details-actions") details.AddToClassList("studio-selected"); lane.Add(details);
            graph.Add(lane);
            graph.Add(new Label("Fixed pilot navigation. Adding arbitrary page links is a later migration stage."));
        }

        MenuStudioControl Selected => document && document.controls != null ? document.controls.FirstOrDefault(c => c != null && c.id == selectedId) : null;

        internal void Edit(string description, Action change, bool rebuild = false)
        {
            if (!document) return;
            Undo.RecordObject(document, description); change(); EditorUtility.SetDirty(document); previewDirty = true;
            UpdateUnsavedState();
            RefreshTree(); RefreshGraph(); RefreshValidation(); preview.MarkDirtyRepaint();
            if (rebuild) RefreshInspector();
        }

        void RefreshInspector()
        {
            inspector.Clear(); inspector.Add(Section("INSPECTOR", "Stable identity • editable appearance"));
            var c = Selected;
            if (c == null) { inspector.Add(new Label("Select a control in the menu tree.")); return; }
            inspector.Add(new Label("ID  " + c.id)); inspector.Add(new Label("Kind  " + c.kind));
            var layout = new Foldout { text = "Layout and order", value = true };
            var parent = new PopupField<string>("Parent", Parents.ToList(), Mathf.Max(0, Array.IndexOf(Parents, c.parentId)));
            parent.RegisterValueChangedCallback(e => Edit("Reparent menu control", () => { c.parentId = e.newValue; page = c.parentId; })); layout.Add(parent);
            AddVector(layout, "Position", c.position, v => c.position = v);
            AddVector(layout, "Size", c.size, v => c.size = v);
            var order = new IntegerField("Order") { value = c.order }; order.RegisterValueChangedCallback(e => Edit("Reorder menu control", () => c.order = e.newValue)); layout.Add(order);
            layout.Add(new Label("Canvas units; trigger geometry follows the runtime layout adapter.")); inspector.Add(layout);
            var content = new Foldout { text = "Text and picture", value = true };
            var title = new TextField("Text") { value = c.title, isDelayed = true }; title.RegisterValueChangedCallback(e => Edit("Change menu text", () => c.title = e.newValue)); content.Add(title);
            var picture = new ObjectField("Picture") { value = c.picture, objectType = typeof(Texture2D), allowSceneObjects = false };
            picture.RegisterValueChangedCallback(e => Edit("Change menu picture", () => c.picture = e.newValue as Texture2D)); content.Add(picture); inspector.Add(content);
            var behavior = new Foldout { text = "Action and guards", value = true };
            behavior.Add(new Label(c.bindingKey));
            behavior.Add(new HelpBox(c.bindingKey == "lobby.map.confirm" ? "Confirm requires a staged, changed map and CanConfigure. Successful selection closes the browser. This editor cannot loosen these guards." : "Binding is registered by code. Preview never dispatches this command.", HelpBoxMessageType.Info)); inspector.Add(behavior);
            var feedback = new Foldout { text = "Visual states and feedback", value = true };
            AddColor(feedback, "Normal", c.normal, v => c.normal = v); AddColor(feedback, "Hover", c.hover, v => c.hover = v);
            AddColor(feedback, "Pressed", c.pressed, v => c.pressed = v); AddColor(feedback, "Disabled", c.disabled, v => c.disabled = v);
            var profile = new TextField("Feedback profile") { value = c.feedbackProfileId, isDelayed = true };
            profile.RegisterValueChangedCallback(e => Edit("Change feedback reference", () => c.feedbackProfileId = e.newValue)); feedback.Add(profile);
            feedback.Add(new Label("Profile references are validated. No automatic sound or hardware vibration audition.")); inspector.Add(feedback);
            var commands = Row("studio-control-actions");
            commands.Add(ActionButton("Add Details", AddControl));
            var duplicate = ActionButton("Duplicate", Duplicate);
            duplicate.SetEnabled(c.bindingKey != "lobby.map.confirm");
            commands.Add(duplicate); commands.Add(ActionButton("Delete", Delete)); inspector.Add(commands);
            inspector.Add(new HelpBox("Duplicate keeps the same command reference and gets a new ID. Validation rejects conflicting singleton bindings or unsafe placement. Removing required controls leaves a visible error.", HelpBoxMessageType.Info));
        }

        void AddVector(VisualElement parent, string label, Vector2 initial, Action<Vector2> set)
        {
            var field = new Vector2Field(label) { value = initial };
            field.RegisterValueChangedCallback(e => Edit("Change menu " + label.ToLowerInvariant(), () => set(e.newValue))); parent.Add(field);
        }
        void AddColor(VisualElement parent, string label, Color initial, Action<Color> set)
        {
            var field = new ColorField(label) { value = initial };
            field.RegisterValueChangedCallback(e => Edit("Change menu state color", () => set(e.newValue))); parent.Add(field);
        }

        void Duplicate()
        {
            var current = Selected; if (current == null || current.bindingKey == "lobby.map.confirm") return;
            var copy = JsonUtility.FromJson<MenuStudioControl>(JsonUtility.ToJson(current));
            copy.id = "studio-control-" + Guid.NewGuid().ToString("N"); copy.position += new Vector2(24, -24); copy.order++;
            Edit("Duplicate menu control", () => { document.controls.Add(copy); selectedId = copy.id; }, true);
        }
        void AddControl()
        {
            var control = new MenuStudioControl
            {
                id = "studio-control-" + Guid.NewGuid().ToString("N"), parentId = "map-actions",
                title = "DETAILS", position = new Vector2(-775, -389), size = new Vector2(220, 48)
            };
            Edit("Add registered Details control", () => { document.controls.Add(control); selectedId = control.id; page = control.parentId; }, true);
        }
        void Delete()
        {
            var current = Selected; if (current == null) return;
            Edit("Delete menu control", () => { document.controls.Remove(current); selectedId = null; }, true);
        }

        void RefreshValidation()
        {
            diagnostics.Clear(); if (!document) return;
            var problems = document.Validate();
            diagnostics.Add(new Label(problems.Count == 0 ? "✓  Valid draft • " + document.controls.Count + " controls • production opt-in " + (document.enabledInLobby ? "ON" : "OFF") : "Validation • " + problems.Count + " issue(s)"));
            foreach (string error in problems) diagnostics.Add(new HelpBox(error, HelpBoxMessageType.Error));
        }

        void Save()
        {
            if (!document) return;
            string path = null;
            if (!sourceAsset && document.Validate().Count == 0)
            {
                path = EditorUtility.SaveFilePanelInProject("Save Menu Studio draft", "MapModeDraft", "asset", "Choose a new asset for this draft.");
                if (string.IsNullOrEmpty(path)) return;
            }
            if (!TrySaveDraft(path, out var error)) EditorUtility.DisplayDialog("Draft could not be saved", error, "OK");
        }

        internal bool TrySaveDraft(string newPath, out string error)
        {
            error = null;
            if (!document || document.Validate().Count != 0)
                error = "Fix the validation issues before saving.";
            else if (sourceAsset && (EditorUtility.IsDirty(sourceAsset) || EditorJsonUtility.ToJson(sourceAsset) != savedSource))
                error = "The saved document changed outside Menu Studio. Reopen it before applying a draft.";
            else if (!sourceAsset && (string.IsNullOrEmpty(newPath) || AssetDatabase.LoadMainAssetAtPath(newPath) ||
                System.IO.File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), newPath))))
                error = "Choose a new asset path. Other documents cannot be overwritten.";
            if (error != null) return false;

            if (sourceAsset)
            {
                EditorUtility.CopySerializedManagedFieldsOnly(document, sourceAsset);
                EditorUtility.SetDirty(sourceAsset);
            }
            else
            {
                var created = Instantiate(document);
                created.name = System.IO.Path.GetFileNameWithoutExtension(newPath);
                created.hideFlags = HideFlags.None;
                try { AssetDatabase.CreateAsset(created, newPath); }
                finally { if (!AssetDatabase.Contains(created)) DestroyImmediate(created); }
                if (!created)
                {
                    error = "Unity could not create the draft asset.";
                    return false;
                }
                sourceAsset = created;
            }
            AssetDatabase.SaveAssetIfDirty(sourceAsset);
            savedSource = EditorJsonUtility.ToJson(sourceAsset);
            savedDraft = EditorJsonUtility.ToJson(document);
            UpdateUnsavedState();
            if (tree != null) Refresh();
            return true;
        }

        void DisposePreview()
        {
            if (renderer != null) { renderer.Cleanup(); renderer = null; }
            previewRoot = null;
        }

        void BuildPreview()
        {
            DisposePreview(); previewError = null;
            try
            {
                renderer = new PreviewRenderUtility();
                renderer.camera.cameraType = CameraType.Game;
                renderer.camera.stereoTargetEye = StereoTargetEyeMask.None;
                renderer.camera.GetUniversalAdditionalCameraData().allowXRRendering = false;
                renderer.camera.orthographic = true;
                renderer.camera.transform.position = new Vector3(0, 0, -1);
                renderer.camera.transform.rotation = Quaternion.identity;
                renderer.camera.nearClipPlane = .01f; renderer.camera.farClipPlane = 10;
                renderer.camera.clearFlags = CameraClearFlags.SolidColor; renderer.camera.backgroundColor = Ink;
                previewRoot = new GameObject("Menu Studio isolated preview", typeof(RectTransform));
                previewRoot.SetActive(false);
                renderer.AddSingleGO(previewRoot);
                previewRoot.hideFlags = HideFlags.HideAndDontSave;
                var canvas = previewRoot.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = renderer.camera;
                canvas.planeDistance = 1;
                var content = MenuStudioPreview.Build(document, previewRoot.transform, page);
                foreach (Transform child in content.transform)
                {
                    var data = document.controls?.FirstOrDefault(c => c != null && c.id == child.name);
                    if (data != null) child.gameObject.SetActive(data.parentId == page);
                }
                MenuStudioPreview.ApplyState(content, previewState);
                previewRoot.SetActive(true);
                Canvas.ForceUpdateCanvases();
            }
            catch (Exception e) { previewError = e.Message; DisposePreview(); }
            previewDirty = false;
        }

        void DrawPreview()
        {
            var rect = GUILayoutUtility.GetRect(160, 200, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (!document) return;
            previewWorldHeight = Mathf.Max(940, 1880f / Mathf.Max(.1f, rect.width / Mathf.Max(1, rect.height)));
            if (previewDirty) BuildPreview();
            if (!string.IsNullOrEmpty(previewError)) { EditorGUI.HelpBox(rect, "Preview unavailable: " + previewError, MessageType.Warning); return; }
            if (renderer == null) return;
            renderer.camera.orthographicSize = previewWorldHeight * PreviewScale * .5f;
            if (Event.current.type == EventType.Repaint)
            {
                renderer.BeginPreview(rect, GUIStyle.none);
                PreparePreviewFrame(); renderer.Render(true, false);
                GUI.DrawTexture(rect, renderer.EndPreview(), ScaleMode.ScaleToFit, false);
            }
            if (document.Validate().Count > 0)
                EditorGUI.HelpBox(new Rect(rect.x + 5, rect.y + 5, Mathf.Max(20, rect.width - 10), 42), "Invalid draft: renderer is withheld. Edit the selected bounds or use Undo; inspect the validation tray below.", MessageType.Warning);
            if (document.controls != null) HandleLayoutGesture(rect);
        }

        Rect PreviewBounds(Rect area, MenuStudioControl control)
        {
            float scale = area.height / previewWorldHeight;
            return new Rect(area.center.x + (control.position.x - control.size.x * .5f) * scale,
                area.center.y - (control.position.y + control.size.y * .5f) * scale, control.size.x * scale, control.size.y * scale);
        }

        void HandleLayoutGesture(Rect area)
        {
            var input = Event.current;
            int handleId = GUIUtility.GetControlID(FocusType.Passive);
            var c = Selected;
            if (c != null && c.parentId == page)
            {
                Rect bounds = PreviewBounds(area, c);
                if (input.type == EventType.Repaint)
                {
                    Handles.BeginGUI(); Handles.color = new Color(.5f, 1f, .8f);
                    Handles.DrawAAPolyLine(2, new Vector3(bounds.xMin, bounds.yMin), new Vector3(bounds.xMax, bounds.yMin), new Vector3(bounds.xMax, bounds.yMax), new Vector3(bounds.xMin, bounds.yMax), new Vector3(bounds.xMin, bounds.yMin));
                    Handles.EndGUI(); EditorGUI.DrawRect(new Rect(bounds.xMax - 9, bounds.yMax - 9, 9, 9), new Color(.5f, 1f, .8f));
                }
            }
            if (input.type == EventType.MouseDown && input.button == 0 && area.Contains(input.mousePosition))
            {
                var hit = document.controls.Where(item => item != null && item.parentId == page).OrderByDescending(item => item.order).FirstOrDefault(item => PreviewBounds(area, item).Contains(input.mousePosition));
                if (hit == null) return;
                selectedId = hit.id; dragId = hit.id; dragStart = input.mousePosition; originalPosition = hit.position; originalSize = hit.size;
                Rect bounds = PreviewBounds(area, hit); resizing = new Rect(bounds.xMax - 12, bounds.yMax - 12, 12, 12).Contains(input.mousePosition);
                Undo.RegisterCompleteObjectUndo(document, resizing ? "Resize menu control" : "Move menu control");
                GUIUtility.hotControl = handleId;
                RefreshTree(); RefreshInspector(); input.Use();
            }
            else if (input.type == EventType.MouseDrag && !string.IsNullOrEmpty(dragId))
            {
                var moved = document.controls.FirstOrDefault(item => item != null && item.id == dragId); if (moved == null) return;
                Vector2 delta = (input.mousePosition - dragStart) * (previewWorldHeight / Mathf.Max(1, area.height));
                if (resizing)
                {
                    moved.size = new Vector2(Mathf.Max(60, originalSize.x + delta.x), Mathf.Max(32, originalSize.y + delta.y));
                    moved.position = originalPosition + new Vector2((moved.size.x - originalSize.x) * .5f, -(moved.size.y - originalSize.y) * .5f);
                }
                else moved.position = originalPosition + new Vector2(delta.x, -delta.y);
                EditorUtility.SetDirty(document); previewDirty = true; preview.MarkDirtyRepaint(); input.Use();
                UpdateUnsavedState();
            }
            else if (input.type == EventType.MouseUp && !string.IsNullOrEmpty(dragId))
            {
                dragId = null; GUIUtility.hotControl = 0; RefreshInspector(); RefreshValidation(); input.Use();
            }
        }

        public string SmokeCheck()
        {
            if (tree == null) CreateGUI();
            if (!document || tree == null || graph == null || inspector == null || preview == null) return "FAIL: editor surfaces missing";
            if (document.controls != null && document.controls.Any(c => c != null)) SelectControl(document.controls.First(c => c != null).id);
            if (Selected == null) return "FAIL: control selection missing";
            BuildPreview();
            return string.IsNullOrEmpty(previewError) ? "PASS: document, selection, graph, inspector and isolated uGUI preview created; hardware not tested" : "FAIL: " + previewError;
        }

        public Texture2D RenderPreview(int width = 1280, int height = 720) => RenderPreview(width, height, null);

        internal Texture2D RenderPreview(int width, int height, Action<RenderTexture> readRawTarget)
        {
            if (!document) throw new InvalidOperationException("Select a draft before rendering a preview.");
            width = Mathf.Clamp(width, 64, 4096); height = Mathf.Clamp(height, 64, 4096);
            previewWorldHeight = Mathf.Max(940, 1880f / (width / (float)height));
            if (previewDirty || renderer == null) BuildPreview();
            if (renderer == null) throw new InvalidOperationException("Preview unavailable: " + previewError);
            renderer.camera.orthographicSize = previewWorldHeight * PreviewScale * .5f;
            renderer.BeginStaticPreview(new Rect(0, 0, width, height));
            try
            {
                PreparePreviewFrame();
                renderer.Render(true, false);
                readRawTarget?.Invoke(renderer.camera.targetTexture);
            }
            catch
            {
                var discarded = renderer.EndStaticPreview();
                if (discarded) DestroyImmediate(discarded);
                throw;
            }
            return renderer.EndStaticPreview();
        }

        internal Texture2D RenderCameraProbe(int width, int height)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) throw new InvalidOperationException("The URP unlit probe shader is unavailable.");
            var marker = new GameObject("Preview camera probe", typeof(MeshFilter), typeof(MeshRenderer));
            var mesh = new Mesh();
            var material = new Material(shader);
            try
            {
                renderer.AddSingleGO(marker);
                marker.transform.position = new Vector3(0, 0, -.2f);
                mesh.vertices = new[] { new Vector3(-2, -1), new Vector3(-2, 1), new Vector3(2, 1), new Vector3(2, -1) };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                marker.GetComponent<MeshFilter>().sharedMesh = mesh;
                material.SetColor("_BaseColor", Color.magenta);
                marker.GetComponent<MeshRenderer>().sharedMaterial = material;
                return RenderPreview(width, height);
            }
            finally
            {
                DestroyImmediate(marker);
                DestroyImmediate(mesh);
                DestroyImmediate(material);
            }
        }

        void PreparePreviewFrame()
        {
            var camera = renderer.camera;
            var target = camera.targetTexture;
            if (!target || !previewRoot) throw new InvalidOperationException("The isolated preview target is missing.");
            camera.pixelRect = new Rect(0, 0, target.width, target.height);
            camera.aspect = target.width / (float)target.height;
            camera.orthographicSize = previewWorldHeight * PreviewScale * .5f;
            var rootRect = (RectTransform)previewRoot.transform;
            var canvas = previewRoot.GetComponent<Canvas>();
            canvas.scaleFactor = target.height / previewWorldHeight;
            Canvas.ForceUpdateCanvases();
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(rootRect);
            foreach (var graphic in previewRoot.GetComponentsInChildren<UnityEngine.UI.Graphic>(false))
            {
                graphic.rectTransform.ForceUpdateRectTransforms();
                graphic.SetAllDirty();
            }
            Canvas.ForceUpdateCanvases();
            foreach (var graphic in previewRoot.GetComponentsInChildren<UnityEngine.UI.Graphic>(false))
            {
                graphic.canvasRenderer.cull = false;
                graphic.Rebuild(UnityEngine.UI.CanvasUpdate.PreRender);
            }
            Canvas.ForceUpdateCanvases();
        }

        public string PreviewDiagnostics()
        {
            if (!previewRoot || renderer == null) return "No isolated preview hierarchy.";
            var graphics = previewRoot.GetComponentsInChildren<UnityEngine.UI.Graphic>(false);
            int vertices = 0;
            foreach (var graphic in graphics)
            {
                var mesh = graphic.canvasRenderer.GetMesh();
                if (mesh) vertices += mesh.vertexCount;
            }
            var camera = renderer.camera;
            var canvas = previewRoot.GetComponent<Canvas>();
            return "scene=" + previewRoot.scene.handle + "; cameraScene=" + camera.gameObject.scene.handle +
                "; camera=" + camera.cameraType + "; pixels=" + camera.pixelWidth + "x" + camera.pixelHeight +
                "; canvas=" + canvas.renderMode + "; scale=" + canvas.scaleFactor + "; XR=" +
                camera.GetUniversalAdditionalCameraData().allowXRRendering +
                "; graphics=" + graphics.Length + "; vertices=" + vertices + "; device=" + SystemInfo.graphicsDeviceType;
        }
    }
}
