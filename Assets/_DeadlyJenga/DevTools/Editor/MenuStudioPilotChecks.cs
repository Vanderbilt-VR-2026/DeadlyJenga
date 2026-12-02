using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class MenuStudioPilotChecks
    {
        const string Key = "MenuStudioPilot";
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static string Report => ProjectPath.Report(Key + ".txt");
        static IEnumerator run;
        static int checks, runtimeErrors;
        static int decorations;
        static bool failed;
        static double deadline;
        static int lastFrame;
        static MenuStudioDefinition document;
        static string Root => Path.GetFullPath(Path.GetDirectoryName(Application.dataPath));

        static bool WarmAuthorized => Application.isBatchMode &&
            SessionState.GetString("DJWarm.id", "").Length > 0 &&
            SessionState.GetString("DJWarm.phase", "") == "run" &&
            SessionState.GetString("DJWarm.method", "") == typeof(MenuStudioPilotChecks).FullName + ".Run";

        [Serializable]
        sealed class Saved
        {
            public SceneSetup[] scenes;
            public string choices;
            public bool fromLobby, local, background;
            public float volume;
        }

        static MenuStudioPilotChecks()
        {
            EditorApplication.update += Tick;
            EditorApplication.playModeStateChanged += State;
        }

        public static void Run()
        {
            string root = Root;
            string marker = ProjectPath.Report(Key + ".owner");
            if (!WarmAuthorized && (!File.Exists(marker) || !string.Equals(root, Path.GetFullPath(File.ReadAllText(marker).Trim()), StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Exact-project MenuStudioPilot.owner marker required.");
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Editor is busy.");
            if (Enumerable.Range(0, SceneManager.sceneCount).Any(i => SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Unsaved scenes left untouched.");
            if (!ValidationRunGate.TryAcquire(Key)) throw new InvalidOperationException("Another validator owns the editor.");
            checks = runtimeErrors = 0;
            failed = false;
            SessionState.SetBool(Key + "Failed", false);
            SessionState.SetInt(Key + "Checks", 0);
            SessionState.SetInt(Key + "RuntimeErrors", 0);
            SessionState.SetBool(Key + "RuntimeComplete", false);
            SessionState.SetString(Key + "Warm", WarmAuthorized ? SessionState.GetString("DJWarm.id", "") : "");
            File.WriteAllText(Report, "Menu Studio pilot. Edit Mode model checks, then actual Lobby with synthetic production Point ray dispatch.\n" +
                "Not native mouse input, tracked XR input, physical touch, independent peers or Quest evidence.\nProject: " + root +
                "\nAssembly MVID: " + typeof(MenuStudioPilotChecks).Assembly.ManifestModule.ModuleVersionId + "\n");
            try
            {
                Application.logMessageReceived += Log;
                ModelChecks();
                if (runtimeErrors != 0) SessionState.SetBool(Key + "Failed", true);
                File.AppendAllText(Report, "Edit Mode error logs: " + runtimeErrors + "\n");
                Application.logMessageReceived -= Log;
                SessionState.SetInt(Key + "Checks", checks);
                var saved = new Saved
                {
                    scenes = EditorSceneManager.GetSceneManagerSetup(),
                    choices = JsonUtility.ToJson(SpectatorRecordingPlan.Current()),
                    fromLobby = MatchSetup.FromLobby,
                    local = MatchSetup.StartLocalSession,
                    background = Application.runInBackground,
                    volume = AudioListener.volume
                };
                SessionState.SetString(Key + "Saved", JsonUtility.ToJson(saved));
                SessionState.SetBool(Key, true);
                SessionState.SetFloat(Key + "StartupDeadline", (float)(EditorApplication.timeSinceStartup + 90));
                EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
                EditorApplication.EnterPlaymode();
            }
            catch (Exception e)
            {
                Application.logMessageReceived -= Log;
                failed = true;
                File.AppendAllText(Report, "FAIL Edit Mode setup: " + e + "\nCOMPLETE failed=True runtimeNotRun=True\n");
                SessionState.SetBool(Key, false);
                ValidationRunGate.Release(Key);
                SignalWarm(1);
                if (WarmAuthorized) return;
                throw;
            }
        }

        static void Tick()
        {
            if (run == null)
            {
                if (SessionState.GetBool(Key, false) && !EditorApplication.isCompiling &&
                    !EditorApplication.isPlaying && EditorApplication.timeSinceStartup > SessionState.GetFloat(Key + "StartupDeadline", float.MaxValue))
                {
                    SessionState.SetBool(Key + "Failed", true);
                    File.AppendAllText(Report, "FAIL bounded startup: Play Mode did not reach the runtime fixture.\n");
                    if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.ExitPlaymode();
                    else State(PlayModeStateChange.EnteredEditMode);
                }
                return;
            }
            if (Time.frameCount == lastFrame && EditorApplication.timeSinceStartup < deadline) return;
            lastFrame = Time.frameCount;
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Menu Studio pilot exceeded its wall-clock deadline.");
                if (run.MoveNext()) return;
            }
            catch (Exception e)
            {
                failed = true;
                SessionState.SetBool(Key + "Failed", true);
                File.AppendAllText(Report, "FAIL " + e + "\n");
            }
            try { (run as IDisposable)?.Dispose(); }
            catch (Exception e)
            {
                failed = true;
                SessionState.SetBool(Key + "Failed", true);
                File.AppendAllText(Report, "FAIL scenario disposal " + e + "\n");
            }
            finally
            {
                run = null;
                SessionState.SetInt(Key + "Checks", checks);
                SessionState.SetInt(Key + "RuntimeErrors", runtimeErrors);
                EditorApplication.ExitPlaymode();
            }
        }

        static void State(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                checks = SessionState.GetInt(Key + "Checks", 0);
                runtimeErrors = 0;
                failed = false;
                File.AppendAllText(Report, "ENTERED PLAY Assembly MVID: " + typeof(MenuStudioPilotChecks).Assembly.ManifestModule.ModuleVersionId + "\n");
                AssetDatabase.DisallowAutoRefresh();
                EditorApplication.LockReloadAssemblies();
                SessionState.SetBool(Key + "Locked", true);
                Application.logMessageReceived += Log;
                deadline = EditorApplication.timeSinceStartup + 150;
                lastFrame = -1;
                run = RuntimeChecks();
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Application.logMessageReceived -= Log;
                if (!SessionState.GetBool(Key + "RuntimeComplete", false))
                {
                    failed = true;
                    SessionState.SetBool(Key + "Failed", true);
                    File.AppendAllText(Report, "FAIL Play Mode ended before all runtime assertions completed.\n");
                }
                try { (run as IDisposable)?.Dispose(); }
                catch (Exception e) { failed = true; File.AppendAllText(Report, "FAIL early-exit disposal " + e + "\n"); }
                run = null;
                try
                {
                    var saved = JsonUtility.FromJson<Saved>(SessionState.GetString(Key + "Saved", ""));
                    if (saved != null)
                    {
                        SpectatorVideoCapture.ApplyChoices(JsonUtility.FromJson<SpectatorRecordingPlan>(saved.choices));
                        MatchSetup.FromLobby = saved.fromLobby;
                        MatchSetup.StartLocalSession = saved.local;
                        Application.runInBackground = saved.background;
                        AudioListener.volume = saved.volume;
                        if (saved.scenes.Any(s => !string.IsNullOrEmpty(s.path))) EditorSceneManager.RestoreSceneManagerSetup(saved.scenes);
                        else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    }
                }
                catch (Exception e)
                {
                    failed = true;
                    File.AppendAllText(Report, "FAIL cleanup " + e + "\n");
                }
                finally
                {
                    SessionState.SetBool(Key, false);
                    if (SessionState.GetBool(Key + "Locked", false))
                    {
                        SessionState.SetBool(Key + "Locked", false);
                        AssetDatabase.AllowAutoRefresh();
                        EditorApplication.UnlockReloadAssemblies();
                    }
                    ValidationRunGate.Release(Key);
                    bool finalFailed = failed || SessionState.GetBool(Key + "Failed", false) || SessionState.GetInt(Key + "RuntimeErrors", runtimeErrors) != 0;
                    File.AppendAllText(Report, "COMPLETE checks=" + SessionState.GetInt(Key + "Checks", checks) +
                        " runtimeErrors=" + SessionState.GetInt(Key + "RuntimeErrors", runtimeErrors) + " failed=" +
                        finalFailed +
                        ". Cleanup reached stable Edit Mode. Quest, real input and physical touch pending.\n");
                    SignalWarm(finalFailed ? 1 : 0);
                }
            }
        }

        static void SignalWarm(int code)
        {
            string expected = SessionState.GetString(Key + "Warm", "");
            if (expected.Length == 0 || !WarmAuthorized || SessionState.GetString("DJWarm.id", "") != expected) return;
            string folder = Path.Combine(Root, "Logs", "Warm");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "exit.txt"), code.ToString());
        }

        static void Log(string message, string trace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            runtimeErrors++;
            File.AppendAllText(Report, "ERROR " + message + "\n" + trace + "\n");
        }

        static void Check(bool value, string message)
        {
            checks++;
            File.AppendAllText(Report, (value ? "PASS " : "FAIL ") + message + "\n");
            if (!value) throw new InvalidOperationException(message);
        }

        static MenuStudioDefinition Clone(MenuStudioDefinition source)
        {
            var copy = ScriptableObject.CreateInstance<MenuStudioDefinition>();
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(source), copy);
            return copy;
        }

        static void Reject(MenuStudioDefinition original, Action<MenuStudioDefinition> mutate, string message)
        {
            var copy = Clone(original);
            try { mutate(copy); Check(copy.Validate().Count > 0, message); }
            finally { Object.DestroyImmediate(copy); }
        }

        static void ModelChecks()
        {
            File.AppendAllText(Report, "PHASE stable Edit Mode: transient documents and disposable persistence assets; no gameplay commands dispatched or Services replaced.\n");
            var originalSession = Services.Session;
            var originalWorld = Services.World;
            var original = MenuStudioDefinition.CreateDefault();
            var copy = Clone(original);
            try
            {
                Check(!original.enabledInLobby, "New document is opt-in; production default remains off");
                Check(original.Validate().Count == 0, "Default document validates");
                var confirm = original.controls.Single(c => c.bindingKey == "lobby.map.confirm");
                Check(confirm.id == "map-confirm", "Confirm retains its stable authoring identity, separate from runtime map-select");
                Check(copy.controls.Count == original.controls.Count && copy.controls.Select(c => c.id).SequenceEqual(original.controls.Select(c => c.id)), "JSON roundtrip preserves control identities");
                Check(copy.controls.Select(c => c.bindingKey).SequenceEqual(original.controls.Select(c => c.bindingKey)), "JSON roundtrip preserves behavior bindings");
                Check(copy.controls.Select(c => c.feedbackProfileId).SequenceEqual(original.controls.Select(c => c.feedbackProfileId)), "JSON roundtrip preserves feedback profile references");
                Check(copy.Validate().Count == 0, "Roundtripped document validates");
                string title = confirm.title, binding = confirm.bindingKey;
                Vector2 size = confirm.size;
                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName("Menu Studio fixture content and size");
                Undo.RecordObject(original, "Menu Studio fixture content and size");
                confirm.title = "Fixture label";
                confirm.size += new Vector2(8, 4);
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                confirm = original.controls.Single(c => c.bindingKey == "lobby.map.confirm");
                Check(confirm.title == title && confirm.size == size && confirm.bindingKey == binding, "Undo restores content/geometry and retains binding");
                Undo.PerformRedo();
                confirm = original.controls.Single(c => c.bindingKey == "lobby.map.confirm");
                Check(confirm.title == "Fixture label" && confirm.size == size + new Vector2(8, 4) && confirm.bindingKey == binding, "Redo restores content/geometry and retains binding");
                Undo.PerformUndo();
                Undo.IncrementCurrentGroup();
                Reject(original, d => d.controls[1].id = d.controls[0].id, "Duplicate IDs rejected");
                Reject(original, d => d.controls[0].size = new Vector2(-1, 80), "Negative target dimensions rejected");
                Reject(original, d => d.controls[0].size = new Vector2(float.NaN, 80), "Nonfinite target dimensions rejected");
                Reject(original, d => d.controls[0].kind = "missing-kind", "Unregistered control kind rejected");
                Reject(original, d => d.controls[0].bindingKey = "missing.command", "Unregistered command binding rejected");
                Reject(original, d => d.controls[0].feedbackProfileId = "missing-profile", "Unsupported feedback profile fails closed");
                Reject(original, d => d.schemaVersion++, "Unknown schema version requires explicit migration");
                Reject(original, d => d.controls.Single(c => c.bindingKey == "lobby.map.confirm").parentId = "details-actions", "Cross-context confirm binding rejected");
                Reject(original, d => d.controls.Single(c => c.bindingKey == "studio.details.open").position = d.controls.Single(c => c.bindingKey == "lobby.map.confirm").position, "Ambiguous same-page actionable overlap rejected");
                HeadingChecks(original);
                PersistedDraftChecks();
                var window = ScriptableObject.CreateInstance<MenuStudioWindow>();
                try
                {
                    window.SetDocument(copy);
                    window.CreateGUI();
                    string smoke = window.SmokeCheck();
                    Check(smoke.StartsWith("PASS", StringComparison.Ordinal), "Editor window smoke: " + smoke);
                    Texture2D previewImage = null;
                    try
                    {
                        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                            throw new InvalidOperationException("No graphics device; preview pixels remain unverified.");
                        previewImage = window.RenderPreview(640, 360);
                        Check(previewImage && previewImage.width == 640 && previewImage.height == 360, "Isolated renderer returns an actual preview texture");
                        var pixels = previewImage.GetPixels32();
                        int min = 765, max = 0;
                        foreach (var pixel in pixels)
                        {
                            int light = pixel.r + pixel.g + pixel.b;
                            min = Mathf.Min(min, light);
                            max = Mathf.Max(max, light);
                        }
                        Check(max - min > 15, "Isolated preview has nonuniform rendered content; full visual quality remains reviewable separately");
                        File.WriteAllBytes(ProjectPath.Report("MenuStudioPilot-Preview.png"), previewImage.EncodeToPNG());
                    }
                    catch (Exception error)
                    {
                        SessionState.SetBool(Key + "Failed", true);
                        File.AppendAllText(Report, "FAIL Preview pixels: " + error.Message + ". Continuing to independent Lobby assertions.\n");
                    }
                    finally { if (previewImage) Object.DestroyImmediate(previewImage); }
                }
                finally
                {
                    if (window) Object.DestroyImmediate(window);
                }
                Check(ReferenceEquals(Services.Session, originalSession) && ReferenceEquals(Services.World, originalWorld), "Model authoring did not replace session or world services");
            }
            finally
            {
                Undo.ClearUndo(original);
                Object.DestroyImmediate(copy);
                Object.DestroyImmediate(original);
            }
        }

        static void HeadingChecks(MenuStudioDefinition source)
        {
            var overlapping = Clone(source);
            GameObject preview = null;
            try
            {
                var summary = overlapping.controls.Single(c => c.kind == "selection-summary");
                summary.position = new Vector2(0, 320);
                summary.size = new Vector2(500, 100);
                Check(overlapping.Validate().Any(error => error.Contains("retained Details heading")), "Details heading rejects the reported overlapping summary");
                preview = MenuStudioPreview.Build(source, null, "details-actions");
                CheckDetailsHeading(preview.GetComponentsInChildren<Text>(true).Single(t => t.name == "Details heading"), "Isolated Details preview");
            }
            finally
            {
                if (preview) Object.DestroyImmediate(preview);
                Object.DestroyImmediate(overlapping);
            }
        }

        static void CheckDetailsHeading(Text label, string context)
        {
            var rect = label.rectTransform;
            Check(label.text == "MAP DETAILS" && rect.anchoredPosition == new Vector2(0, 335) &&
                rect.sizeDelta == new Vector2(1600, 56) && !label.raycastTarget, context + " has the retained heading and non-interactive geometry");
        }

        static void PersistedDraftChecks()
        {
            string assetPath = AssetDatabase.GenerateUniqueAssetPath("Assets/MenuStudioPilotCheckDraft.asset");
            string picturePath = AssetDatabase.GenerateUniqueAssetPath("Assets/MenuStudioPilotCheckPicture.asset");
            string fullAssetPath = Path.Combine(Root, assetPath);
            MenuStudioWindow window = null;
            try
            {
                var picture = new Texture2D(2, 2);
                AssetDatabase.CreateAsset(picture, picturePath);
                var source = MenuStudioDefinition.CreateDefault();
                string confirmId = source.controls.Single(c => c.bindingKey == "lobby.map.confirm").id;
                AssetDatabase.CreateAsset(source, assetPath);
                AssetDatabase.SaveAssetIfDirty(source);
                byte[] before = File.ReadAllBytes(fullAssetPath);

                window = ScriptableObject.CreateInstance<MenuStudioWindow>();
                window.SetDocument(source);
                var draft = window.WorkingDraft;
                var confirm = draft.controls.Single(c => c.id == confirmId);
                Vector2 size = confirm.size;
                confirm.size = new Vector2(-1, 80);
                confirm.title = "INVALID DRAFT";
                draft.enabledInLobby = true;
                EditorUtility.SetDirty(draft);
                Check(!EditorUtility.IsDirty(source) && !source.enabledInLobby && source.controls.Single(c => c.id == confirmId).size == size,
                    "Invalid edits and draft opt-in do not touch the persisted source object");
                Check(!window.TrySaveDraft(null, out _), "Invalid draft cannot be explicitly applied");
                AssetDatabase.SaveAssetIfDirty(source);
                Check(before.SequenceEqual(File.ReadAllBytes(fullAssetPath)), "An external save of the source cannot persist invalid draft edits");

                confirm.size = size;
                confirm.title = "SAVED PILOT CHECK";
                draft.enabledInLobby = false;
                confirm.picture = picture;
                Check(window.TrySaveDraft(null, out _), "Valid draft explicitly saves to the same asset");
                Check(!before.SequenceEqual(File.ReadAllBytes(fullAssetPath)), "Explicit save changed the persisted file");
                Object.DestroyImmediate(window);
                window = null;
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                var reimported = AssetDatabase.LoadAssetAtPath<MenuStudioDefinition>(assetPath);
                window = ScriptableObject.CreateInstance<MenuStudioWindow>();
                window.SetDocument(reimported);
                var reopened = window.WorkingDraft;
                var saved = reopened.controls.Single(c => c.id == confirmId);
                Check(!reopened.enabledInLobby && saved.title == "SAVED PILOT CHECK" &&
                    saved.bindingKey == "lobby.map.confirm" && saved.picture &&
                    AssetDatabase.GetAssetPath(saved.picture) == picturePath,
                    "Saved draft reopened after reimport with identity, binding, picture reference and opt-in intact");
            }
            finally
            {
                if (window) Object.DestroyImmediate(window);
                if (AssetDatabase.LoadMainAssetAtPath(assetPath)) AssetDatabase.DeleteAsset(assetPath);
                if (AssetDatabase.LoadMainAssetAtPath(picturePath)) AssetDatabase.DeleteAsset(picturePath);
            }
        }

        static object Field(object target, string name) => target.GetType().GetField(name, Flags).GetValue(target);
        static void Set(object target, string name, object value) => target.GetType().GetField(name, Flags).SetValue(target, value);
        static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Flags).Invoke(target, args);
        static Button Button(IslandLobbyView view, string id) => view.GetComponentsInChildren<Button>(true).Single(b => b.name == id);
        static string Page(IslandLobbyView view) => (string)Field(view, "setupPage");
        static void Sync(IslandLobbyView view)
        {
            Call(view, "UpdateStations");
            view.Point(new Ray(new Vector3(0, 20, -20), Vector3.up), false);
            Canvas.ForceUpdateCanvases();
        }
        static void Aim(IslandLobbyView view, Button button, bool pressed, bool held = false)
        {
            var rect = (RectTransform)button.transform;
            view.Point(new Ray(rect.position - rect.forward * .20f, rect.forward), pressed, held);
        }

        static IEnumerator RuntimeChecks()
        {
            File.AppendAllText(Report, "PHASE actual Lobby runtime with synthetic rays; no player-device injection.\n");
            Application.runInBackground = true;
            AudioListener.volume = 0;
            while (!IslandLobby.Current) yield return null;
            var lobby = IslandLobby.Current;
            var view = lobby.View();
            Check(view, "Actual Lobby creates its production view");
            bool wasEnabled = view.enabled;
            var originalOverride = MenuStudioDefinition.RuntimeOverride;
            MenuStudioControlType extension = null;
            view.enabled = false;
            try
            {
                Sync(view);
                var confirm = (RectTransform)Button(view, "map-select").transform;
                Check(Vector2.Distance(confirm.sizeDelta, new Vector2(240, 84)) < .1f, "Opt-out baseline preserves effective Candy confirm dimensions");
                Check(!view.MenuStudioDetailsOpen, "Details is initially closed");

                document = MenuStudioDefinition.CreateDefault();
                document.enabledInLobby = true;
                var authoredConfirm = document.controls.Single(c => c.bindingKey == "lobby.map.confirm");
                var authoredOpen = document.controls.Single(c => c.bindingKey == "studio.details.open");
                var authoredSummary = document.controls.Single(c => c.kind == "selection-summary");
                Check(view.ApplyMenuStudioDefinition(document), "Opt-in document applies to the existing production view");
                Check(view.ActiveMenuStudioDefinition, "Applied document is exposed for inspection");
                Sync(view);
                Check(Vector2.Distance(confirm.sizeDelta, authoredConfirm.size) < .1f, "Authored confirm size survives production refresh");
                Check(view.ApplyMenuStudioDefinition(document), "Applying the same document is idempotent");
                Check(view.GetComponentsInChildren<Button>(true).Count(b => b.name == authoredOpen.id) == 1, "Reapplying does not duplicate the Details action");
                Check(view.GetComponentsInChildren<Transform>(true).Count(t => t.name == authoredSummary.id) == 1, "Reapplying does not duplicate the registered summary control");
                yield return null;
                var appearance = confirm.GetComponent<MenuStudioAppearance>();
                Check(appearance, "Same-frame reapply retains a live confirm appearance after deferred destruction settles");
                appearance.ApplyState(true, false, true);
                Check(Vector4.Distance(Button(view, "map-select").image.color, authoredConfirm.hover) < .001f, "Reapplied appearance still paints the authored hover state");

                decorations = 0;
                extension = new MenuStudioControlType("studio-fixture-summary-kind", false, (definition, rect, label) =>
                {
                    decorations++;
                    label.fontStyle = FontStyle.Italic;
                });
                MenuStudioControlRegistry.Register(extension);
                authoredSummary.kind = extension.kind;
                authoredSummary.size = new Vector2(680, 400);
                authoredSummary.position = new Vector2(-360, 60);
                var duplicate = JsonUtility.FromJson<MenuStudioControl>(JsonUtility.ToJson(authoredSummary));
                duplicate.id = "studio-fixture-summary-copy";
                duplicate.position = new Vector2(360, 60);
                document.controls.Add(duplicate);
                Check(document.Validate().Count == 0, "Registered kind and uniquely identified duplicate validate without input changes");
                Check(view.ApplyMenuStudioDefinition(document), "New registered kind materializes through the unchanged production adapter");
                Check(decorations == 2 && view.GetComponentsInChildren<Transform>(true).Count(t => t.name == duplicate.id) == 1, "Both custom summary instances run their registered decorator exactly once");

                File.AppendAllText(Report, "SETUP SEAM: OpenPicker(maps) sets deterministic page state. Following assertions use production Point synthetic rays.\n");
                Call(view, "OpenPicker", "maps");
                Sync(view);
                Check(Button(view, "map-select").GetComponentInChildren<Text>(true).text == authoredConfirm.title, "Visible confirm uses the authored title after production refresh");
                var details = (ILobbyDetails)lobby;
                string committed = details.SelectedMapId;
                Check(!Button(view, "map-select").interactable, "Confirm is disabled with no staged map");
                Aim(view, Button(view, "map-select"), true);
                Check(Page(view) == "maps" && details.SelectedMapId == committed, "Disabled confirm ray has no command or navigation effect");
                Aim(view, Button(view, "map-tab-0"), true);
                Sync(view);
                Check(Button(view, "picker-0").gameObject.activeInHierarchy, "Production ray opens the Play Approved map list");
                yield return null;
                int candidateSlot = -1;
                LobbyOption option = null;
                for (int i = 0; i < 4; i++)
                {
                    var candidate = Call(view, "PickerOption", i) as LobbyOption;
                    if (candidate != null && candidate.available && candidate.id != committed)
                    {
                        candidateSlot = i;
                        option = candidate;
                        break;
                    }
                }
                Check(candidateSlot >= 0, "Current approved list contains a selectable alternative for the pilot");
                Aim(view, Button(view, "picker-" + candidateSlot), true);
                Sync(view);
                string staged = (string)Field(view, "stagedSelectedMapId");
                Check(staged == option.id && details.SelectedMapId == committed, "Production row ray stages its actual dynamic map without committing it");
                Check(Button(view, "map-select").interactable, "Changed staged map enables original confirm guard");
                yield return null;

                foreach (var entry in document.controls.Where(c => c.kind == "action-button"))
                {
                    var button = Button(view, entry.bindingKey == "lobby.map.confirm" ? "map-select" : entry.id);
                    var rect = (RectTransform)button.transform;
                    var hit = button.GetComponent<BoxCollider>();
                    Check(hit && Mathf.Abs(hit.size.x - rect.rect.width) < .1f && Mathf.Abs(hit.size.y - rect.rect.height) < .1f, "Generated collider and rendered rect agree: " + entry.id);
                }

                var open = Button(view, authoredOpen.id);
                int opens = 0;
                var choice = ((IEnumerable)Field(view, "choices")).Cast<object>().Single(c => (string)Field(c, "id") == authoredOpen.id);
                var action = (Action)Field(choice, "action");
                Set(choice, "action", (Action)(() => { opens++; action(); }));
                try
                {
                    view.Point(new Ray(new Vector3(0, 20, -20), Vector3.up), true);
                    Check(opens == 0 && !view.MenuStudioDetailsOpen, "Off-target ray does not activate Details");
                    view.Point(new Ray(open.transform.position + open.transform.forward * .20f, -open.transform.forward), true);
                    Check(opens == 0 && !view.MenuStudioDetailsOpen, "Backface ray does not activate Details");
                    Aim(view, open, false);
                    Check(opens == 0 && !view.MenuStudioDetailsOpen, "Hover does not activate Details");
                    Aim(view, open, true);
                    Sync(view);
                    Check(view.MenuStudioDetailsOpen && opens == 1, "Production ray activates Details exactly once");
                    CheckDetailsHeading(view.GetComponentsInChildren<Text>(true).Single(t => t.name == "Details heading" && t.gameObject.activeInHierarchy), "Live Lobby Details");
                    for (int i = 0; i < 3; i++) { Aim(view, open, false, true); yield return null; }
                    Check(opens == 1, "Held synthetic ray does not repeat the Details action");
                    Check((string)Field(view, "stagedSelectedMapId") == staged && details.SelectedMapId == committed, "Details preserves staged and committed map state");
                    Aim(view, Button(view, "studio-details-close"), true);
                    Sync(view);
                    Check(!view.MenuStudioDetailsOpen && Page(view) == "maps" && (string)Field(view, "stagedSelectedMapId") == staged, "Production Back ray restores the existing browser and staged map");
                }
                finally { Set(choice, "action", action); }
                yield return null;

                var invalid = Clone(document);
                try
                {
                    invalid.controls.Single(c => c.bindingKey == "lobby.map.confirm").parentId = "details-actions";
                    Vector2 before = confirm.sizeDelta;
                    Check(!view.ApplyMenuStudioDefinition(invalid), "Mismatched page/command binding is rejected at runtime boundary");
                    Check(confirm.sizeDelta == before && !view.MenuStudioDetailsOpen && details.SelectedMapId == committed, "Rejected document leaves accepted geometry and selection unchanged");
                }
                finally { Object.DestroyImmediate(invalid); }

                var confirmChoice = ((IEnumerable)Field(view, "choices")).Cast<object>().Single(c => (string)Field(c, "id") == "map-select");
                var confirmAction = (Action)Field(confirmChoice, "action");
                int commits = 0;
                Set(confirmChoice, "action", (Action)(() => { commits++; confirmAction(); }));
                try
                {
                    Aim(view, Button(view, "map-select"), true);
                    Sync(view);
                    Check(commits == 1 && details.SelectedMapId == staged && Page(view) == "main", "Resized confirm dispatches the original command once and commits the staged map");
                    Aim(view, Button(view, "map-select"), false, true);
                    Check(commits == 1, "Hidden confirm does not reactivate on held ray");
                }
                finally { Set(confirmChoice, "action", confirmAction); }
                Check(view.ApplyMenuStudioDefinition(null), "Removing the opt-in definition restores the legacy adapter");
                Call(view, "OpenPicker", "maps");
                Sync(view);
                yield return null;
                Check(!view.ActiveMenuStudioDefinition && !view.MenuStudioDetailsOpen, "Rollback removes the active document and details state");
                Check(Vector2.Distance(confirm.sizeDelta, new Vector2(240, 84)) < .1f && Button(view, "map-select").GetComponentInChildren<Text>(true).text == "SELECT", "Rollback restores legacy confirm size and title");
                Check(!view.GetComponentsInChildren<Button>(true).Any(b => b.name == authoredOpen.id || b.name == "studio-details-close"), "Rollback removes authored action instances without leaving stale hit targets");
                yield return null;
                Check(runtimeErrors == 0, "No runtime errors in the pilot runtime assertions");
                SessionState.SetBool(Key + "RuntimeComplete", true);
            }
            finally
            {
                if (view) view.enabled = wasEnabled;
                MenuStudioDefinition.RuntimeOverride = originalOverride;
                if (extension != null) MenuStudioControlRegistry.Unregister(extension);
                if (document) Object.DestroyImmediate(document);
                document = null;
            }
        }
    }
}
