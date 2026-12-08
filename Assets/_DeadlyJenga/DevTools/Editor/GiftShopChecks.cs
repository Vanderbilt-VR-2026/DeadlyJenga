using System;
using System.Collections;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Gift shop Q64/Q65/Q66/Q70 in the real Lobby.unity Play Mode (desktop only, no headset or network claim):
    // cashier window glass, bright sign letters, bark on the gable, the coming-soon text and the hero suit annex.
    // Report: Logs/Validation/GiftShopChecks.txt. Stills: Logs/Validation/GiftShop/*.png.
    [InitializeOnLoad]
    public static class GiftShopChecks
    {
        const string Key = "GiftShopChecks";
        static string Report => ProjectPath.Report("GiftShopChecks.txt");
        static string Shots => Path.GetFullPath("Logs/Validation/GiftShop");
        static bool failed;

        static GiftShopChecks() { EditorApplication.playModeStateChanged += State; }

        [MenuItem("Tools/Deadly Jenga/Lobby/Check gift shop dressing")]
        public static void Run() => Start(false);

        public static void RunShopRepairs() => Start(true);

        public static void RunEdibleCandy() => Start(false, edible: true);

        public static void RunMarkedDisplays() => Start(false, markedDisplays: true);

        public static void RunMarinaAtmosphere() => Start(false, atmosphere: true);

        public static void RunMarinaAtmosphereCandidate()
        {
            Start(false, atmosphere: true, atmosphereCandidate: true);
        }

        static void Start(bool repairsOnly, bool edible = false, bool markedDisplays = false,
            bool atmosphere = false, bool atmosphereCandidate = false)
        {
            SessionState.SetBool(Key + "RepairsOnly", repairsOnly);
            SessionState.SetBool(Key + "Edible", edible);
            SessionState.SetBool(Key + "MarkedDisplays", markedDisplays);
            SessionState.SetBool(Key + "Atmosphere", atmosphere);
            SessionState.SetBool(Key + "AtmosphereCandidate", atmosphereCandidate);
            Directory.CreateDirectory(Shots);
            File.WriteAllText(Report, "Gift shop dressing, real Lobby.unity Play Mode, desktop only. No headset or network claim.\n");
            SessionState.SetBool(Key + "Legacy", SessionState.GetBool(IslandLobby.LegacyLobbyPreference, false));
            SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
            SessionState.SetBool(Key + "Failed", false);
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void State(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                failed = false;
                Application.logMessageReceived += OnLog;
                var go = new GameObject("Gift shop checks"); Object.DontDestroyOnLoad(go);
                go.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Application.logMessageReceived -= OnLog;
                SessionState.SetBool(Key, false);
                if (SessionState.GetBool(Key + "Legacy", false)) SessionState.SetBool(IslandLobby.LegacyLobbyPreference, true);
                bool bad = SessionState.GetBool(Key + "Failed", false);
                Log("COMPLETE " + (bad ? "FAIL" : "PASS"));
                int code = bad ? 2 : 0;
                if (SessionState.GetString("DJWarm.id", "") != "") { Directory.CreateDirectory("Logs/Warm"); File.WriteAllText("Logs/Warm/exit.txt", code.ToString()); }
                else if (Application.isBatchMode) EditorApplication.Exit(code);
            }
        }

        static void OnLog(string message, string stack, LogType kind)
        {
            if (kind is LogType.Error or LogType.Exception or LogType.Assert) { failed = true; Log("ERROR " + message + "\n" + stack); }
        }
        static void Log(string message) => File.AppendAllText(Report, message + "\n");
        static void Check(bool pass, string what) { Log((pass ? "PASS " : "FAIL ") + what); if (!pass) failed = true; }

        static IEnumerator Guard()
        {
            var run = Checks();
            while (true)
            {
                bool next;
                try { next = run.MoveNext(); }
                catch (Exception e) { failed = true; Log("FAIL " + e); break; }
                if (!next) break;
                yield return run.Current;
            }
            SessionState.SetBool(Key + "Failed", failed);
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Checks()
        {
            Application.runInBackground = true; AudioListener.volume = 0;
            float deadline = Time.realtimeSinceStartup + 60; IslandLobby lobby;
            while (!(lobby = Object.FindFirstObjectByType<IslandLobby>()) && Time.realtimeSinceStartup < deadline) yield return null;
            if (!lobby) throw new InvalidOperationException("Lobby did not load");
            MayhemMarina marina = null;
            while (!(marina = lobby.GetComponent<MayhemMarina>()) || !marina.Built)
            {
                if (Time.realtimeSinceStartup > deadline) throw new InvalidOperationException("Marina did not build");
                yield return null;
            }
            float settle = Time.realtimeSinceStartup + 4; while (Time.realtimeSinceStartup < settle) yield return null;
            lobby.SetMenu(false);
            var dressing = marina.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.EndsWith("Gift shop dressing"));
            Check(dressing, "Gift shop dressing root built (studio shop loaded)");
            if (!dressing)
            {
                Log("Studio shop present: " + marina.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Seaside Souvenirs (studio)"));
                yield break;
            }
            var visual = dressing.parent;
            if (SessionState.GetBool(Key + "Edible", false))
            {
                yield return CheckEdibleCandy(lobby, marina);
                yield break;
            }
            if (SessionState.GetBool(Key + "Atmosphere", false))
            {
                CheckAtmosphere(lobby, visual);
                yield break;
            }
            if (SessionState.GetBool(Key + "MarkedDisplays", false))
            {
                CheckMarkedDisplays(lobby, visual, dressing);
                yield break;
            }
            if (SessionState.GetBool(Key + "RepairsOnly", false))
            {
                CheckRepairs(lobby, marina, visual, dressing);
                yield break;
            }

            // ---------- Q64: glass in the rear cashier window ----------
            var window = new Bounds(MayhemMarina.CashierWindowCenter, MayhemMarina.CashierWindowSize + Vector3.one * .04f);
            // The main Marina batches sit directly under the visual root and are named "Marina · <finish>".
            var glass = visual.Cast<Transform>().Where(t => t.name.StartsWith("Marina") && t.name.EndsWith(" Glass")).Select(t => t.GetComponent<MeshFilter>()).Where(f => f).ToArray();
            int inWindow = glass.Sum(f => f.sharedMesh.vertices.Count(v => window.Contains(visual.InverseTransformPoint(f.transform.TransformPoint(v)))));
            Check(inWindow >= 8, $"Cashier window has glass vertices ({inWindow})");
            var glassMaterial = glass.FirstOrDefault()?.GetComponent<Renderer>().sharedMaterial;
            Check(glass.Length == 1 && glassMaterial && glassMaterial.renderQueue >= 3000 && glassMaterial.shader.name.StartsWith("Universal Render Pipeline"),
                $"Window glass uses the one shared transparent URP glass batch ({glass.Length} batch, queue {glassMaterial?.renderQueue}, {glassMaterial?.shader.name})");
            var inside = visual.TransformPoint(new Vector3(16.3f, 4.1f, 4.1f));
            bool blocked = Physics.Raycast(inside, visual.right, out var hit, 1f);
            Check(blocked && Mathf.Abs(visual.InverseTransformPoint(hit.point).x - MayhemMarina.CashierWindowCenter.x) < .05f,
                $"Window glass is solid in the lobby collision (hit at {(blocked ? visual.InverseTransformPoint(hit.point).x.ToString("F3") : "none")})");

            // ---------- Q65: bright sign letters, halo, bark on the gables ----------
            float Glow(Material m) => m && m.IsKeywordEnabled("_EMISSION") ? m.GetColor("_EmissionColor").maxColorComponent : 0;
            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            var neon = renderers.Select(r => r.sharedMaterial).FirstOrDefault(m => m && m.name == "Bent cyan neon glass");
            var shell = renderers.Select(r => r.sharedMaterial).FirstOrDefault(m => m && m.name == "SB Shell cream");
            var halo = renderers.Select(r => r.sharedMaterial).FirstOrDefault(m => m && m.name == "Cyan glass glow");
            Check(Glow(neon) >= 4f, $"CANDY / CLOTHES neon emission >= 4 ({Glow(neon):F2})");
            Check(Glow(shell) >= 1.5f, $"SUNRISE letters emissive >= 1.5 ({Glow(shell):F2})");
            Check(halo && halo.GetFloat("_Intensity") >= 1.5f, $"Neon halo panel intensity >= 1.5 ({(halo ? halo.GetFloat("_Intensity") : 0):F2})");
            var bark = dressing.Find("Gable bark staves")?.GetComponent<MeshFilter>();
            var barkMaterial = bark ? bark.GetComponent<Renderer>().sharedMaterial : null;
            var barkVerts = bark ? bark.sharedMesh.vertices : new Vector3[0];
            Check(barkMaterial && barkMaterial.GetTexture("_BaseMap")?.name == "GiftShopBark" && barkMaterial.GetTexture("_BumpMap")?.name == "GiftShopBarkNormal",
                "Gable staves use the bark albedo and groove normal map");
            int front = barkVerts.Count(v => v.x < 7.75f && v.y > 6.1f), back = barkVerts.Count(v => v.x > 16.95f && v.y > 6.1f);
            float span = barkVerts.Length > 0 ? barkVerts.Max(v => v.z) - barkVerts.Min(v => v.z) : 0;
            Check(front > 400 && back > 400 && span > 11.5f, $"Bark covers both D gables with grooved staves (front {front}, back {back} vertices, {span:F1} m wide)");
            Check(barkVerts.Length > 0 && barkVerts.Where(v => v.x < 7.75f).All(v => v.x > 7.715f),
                "Bark stays behind the front signs (no vertex in front of x = 7.715)");

            // ---------- Q66: coming-soon text ----------
            var texts = visual.GetComponentsInChildren<TextMesh>();
            var titles = texts.Where(t => t.text == MayhemMarina.ComingSoonTitle).ToArray();
            var notes = texts.Where(t => t.text == MayhemMarina.ComingSoonNote).ToArray();
            Check(MayhemMarina.ComingSoonTitle == "COMING\nSOON" &&
                  MayhemMarina.ComingSoonNote == "Accepting large unsolicited cash donations,\nloan forgiveness, and employment",
                "Coming-soon wording matches Evan's text, two lines each");
            Check(titles.Length == 2 && titles.All(t => t.fontStyle == FontStyle.Bold), $"Both sides show bold COMING / SOON ({titles.Length})");
            Check(notes.Length == 2 && notes.All(t => t.fontStyle == FontStyle.Normal), $"Both sides show the plain two-line note ({notes.Length})");
            Check(titles.Length == 2 && notes.Length == 2 && notes[0].transform.lossyScale.x < titles[0].transform.lossyScale.x * .8f &&
                  notes[0].transform.position.y < titles[0].transform.position.y, "Note is smaller and sits under the title");

            // ---------- Q70: hero suit annex paneling and tiki roof ----------
            Renderer Part(string name) => dressing.Find(name)?.GetComponent<Renderer>();
            var panels = Part("Hero annex teak paneling"); var timber = Part("Hero annex dark timber"); var roof = Part("Hero annex tiki roof");
            Check(panels && panels.sharedMaterial && panels.sharedMaterial.name == "SB Weathered teak planks" && timber && timber.sharedMaterial.name == "SB Dark timber",
                "Annex paneling reuses the shop's own teak and dark timber materials");
            Check(roof && roof.sharedMaterial.GetTexture("_BaseMap")?.name == "GiftShopThatch" && roof.sharedMaterial.GetTexture("_BumpMap"), "Annex roof uses the thatch texture and normal map");
            var loop = visual.Find("Hero suit vault loop");
            if (panels && roof && loop)
            {
                Bounds p = panels.bounds, r = roof.bounds;
                Check(p.Contains(new Vector3(loop.position.x, p.center.y, loop.position.z)) && p.size.y > 2.3f, $"Paneling wraps the hero suit housing (size {p.size})");
                Check(r.min.x <= p.min.x && r.max.x >= p.max.x && r.min.z <= p.min.z && r.max.z >= p.max.z && r.min.y >= p.max.y - .35f && r.max.y > p.max.y + .8f,
                    $"Tiki roof covers the annex footprint and rises over it (roof {r.min} to {r.max}, panels {p.min} to {p.max})");
            }
            else Check(false, "Annex parts and vault loop found");
            int calls = dressing.GetComponentsInChildren<Renderer>().Sum(x => x.sharedMaterials.Length);
            Check(calls <= 5, $"Dressing adds at most 5 draw calls ({calls})");

            // ---------- Stills ----------
            Directory.CreateDirectory(Shots);
            Capture(visual.TransformPoint(new Vector3(22.5f, 4.6f, 1.5f)), visual.TransformPoint(new Vector3(16.8f, 4.3f, 4.1f)), 55, "q64-cashier-window.png");
            Capture(visual.TransformPoint(new Vector3(.5f, 4.4f, 4.1f)), visual.TransformPoint(new Vector3(7.6f, 6.75f, 4.1f)), 62, "q65-front-gable-signs.png");
            Capture(visual.TransformPoint(new Vector3(23f, 6.4f, 4.1f)), visual.TransformPoint(new Vector3(16.9f, 6.9f, 4.1f)), 60, "q65-back-gable-bark.png");
            if (titles.Length > 0)
            {
                var t = titles[0].transform;
                Capture(t.position - t.forward * 1.25f + Vector3.up * .1f, t.position - t.up * .15f, 50, "q66-coming-soon.png");
            }
            Capture(visual.TransformPoint(new Vector3(21f, 6.2f, 19f)), visual.TransformPoint(new Vector3(13.4f, 3.6f, 12.5f)), 58, "q70-annex-roof.png");
            Capture(visual.TransformPoint(new Vector3(13.4f, 3.4f, 20.5f)), visual.TransformPoint(new Vector3(13.4f, 3.4f, 12.5f)), 60, "q70-annex-side.png");
        }

        static IEnumerator CheckEdibleCandy(IslandLobby lobby, MayhemMarina marina)
        {
            ILobbyCandyRuntime shelf = lobby;
            var actor = lobby.Player.gameObject.GetComponent<IModeActor>();
            var motor = lobby.Player.gameObject.GetComponent<CastleSurvivor>();
            var focus = lobby.Player.gameObject.GetComponent<ILobbyCandyFocus>();
            var equipment = lobby.Player.gameObject.GetComponent<IEquipmentControls>();
            var roots = marina.GetComponentsInChildren<Transform>(true)
                .Where(t => t.name.StartsWith("Shop candy · ", StringComparison.Ordinal)).ToArray();
            Check(shelf.CandySlots.Count == 12 && roots.Length == 12, "four real approved displays hold 12 independent candy pieces");
            Check(shelf.CandySlots.All(s => shelf.CandyAvailable(s.Id)), "initial candy stock is full");
            Check(!shelf.RequestTakeCandy(0, false), "out-of-range claim is rejected at ordinary lobby arrival");
            Check(DeadlyJenga.CandyAudio.CandyAudioDefaults.Find(DeadlyJenga.CandyAudio.CandySound.MarinaCandyLift)?.variants.Length == 2 &&
                DeadlyJenga.CandyAudio.CandyAudioDefaults.Find(DeadlyJenga.CandyAudio.CandySound.MarinaCandySnap)?.variants.Length == 2 &&
                DeadlyJenga.CandyAudio.CandyAudioDefaults.Find(DeadlyJenga.CandyAudio.CandySound.MarinaCandyChew)?.variants.Length == 2,
                "lift, hard bite and soft chew have authored two-variant runtime cues");
            if (roots.Length != 12 || focus == null || actor == null || !motor) yield break;

            var slot = shelf.CandySlots[6];
            var food = roots.SingleOrDefault(r => r.name == $"Shop candy · {slot.Id} · {slot.Kind}");
            Check(food && Vector3.Distance(food.position, slot.WorldPosition) < .012f,
                $"slot {slot.Id} identifies the exact display item (slot={slot.WorldPosition:F3}, item={(food ? food.position : Vector3.zero):F3})");
            if (!food) yield break;

            var feet = slot.WorldPosition + Vector3.left * .82f;
            feet.y = marina.transform.position.y + MayhemMarina.CinemaFloor + .025f;
            var aim = Quaternion.LookRotation(Vector3.ProjectOnPlane(slot.WorldPosition - feet, Vector3.up));
            motor.Teleport(feet, aim);
            var previousKeyboard = Keyboard.current;
            var previousMouse = Mouse.current;
            Keyboard keyboard = null;
            Mouse mouse = null;
            var settings = InputSystem.settings;
            var oldBackground = settings.backgroundBehavior;
            var oldRouting = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var camera = lobby.ActiveCamera;
            int claims = 0;
            int lastClaim = -1;
            float claimAt = float.NegativeInfinity;
            bool observedKey = false, observedEdge = false, edgeOnCurrent = false;
            int keyboardAtEdge = -1, focusAtEdge = -1;
            void AfterInput()
            {
                if (keyboard == null || !keyboard.enabled) return;
                if (keyboard.eKey.isPressed) observedKey = true;
                if (!keyboard.eKey.wasPressedThisFrame) return;
                observedEdge = true;
                edgeOnCurrent |= Keyboard.current == keyboard;
                keyboardAtEdge = Keyboard.current?.deviceId ?? -1;
                focusAtEdge = focus.FocusedCandy;
            }
            void Taken(LobbyCandyTake take)
            {
                lastClaim = take.Slot.Id;
                claimAt = Time.unscaledTime;
                if (take.Actor == lobby.Player.gameObject && take.Slot.Id == slot.Id) claims++;
            }
            shelf.CandyTaken += Taken;
            InputSystem.onAfterUpdate += AfterInput;
            try
            {
                lobby.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
                motor.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
                lobby.SetMenu(false);
                mouse = InputSystem.AddDevice<Mouse>("Gift shop validation mouse");
                InputSystem.EnableDevice(mouse);
                mouse.MakeCurrent();
                yield return WaitForCandyTravelClear(motor.transform, .65f);
                Check(!lobby.MenuOpen && !motor.InputSuspended && motor.HasInputFocus && shelf.CanTakeCandy && !motor.IsVR,
                    $"desktop input ready (menu={lobby.MenuOpen}, suspended={motor.InputSuspended}, focused={motor.HasInputFocus}, eligible={shelf.CanTakeCandy}, vr={motor.IsVR}, lock={Cursor.lockState})");

                for (int i = 0; i < 16 && focus.FocusedCandy != slot.Id; i++)
                {
                    var look = Quaternion.LookRotation(slot.WorldPosition - camera.transform.position);
                    var current = camera.transform.eulerAngles;
                    float y = Mathf.DeltaAngle(current.x, look.eulerAngles.x);
                    float x = Mathf.DeltaAngle(current.y, look.eulerAngles.y);
                    float invert = PlayerPrefs.GetInt("SurvivorVR.InvertLookY", 0) == 0 ? 1 : -1;
                    InputSystem.QueueStateEvent(mouse, new MouseState
                    {
                        delta = new Vector2(x, -y / invert) / Mathf.Max(.01f, motor.mouseSensitivity)
                    });
                    yield return null;
                }
                InputSystem.QueueStateEvent(mouse, new MouseState());
                yield return null;
                var sight = slot.WorldPosition - camera.transform.position;
                int occluders = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
                string Blocker(float factor) => Physics.Raycast(camera.transform.position, sight.normalized, out var hit,
                    sight.magnitude * factor, occluders, QueryTriggerInteraction.Ignore)
                    ? $"{hit.collider.name}/L{hit.collider.gameObject.layer}@{hit.distance:F3}" : "none";
                Log($"CANDY FOCUS slot={slot.Id} selected={focus.FocusedCandy} item={slot.WorldPosition:F3} feet={motor.transform.position:F3} " +
                    $"eye={camera.transform.position:F3} forward={camera.transform.forward:F3} dot={Vector3.Dot(sight.normalized, camera.transform.forward):F4} " +
                    $"kind={equipment?.Equipment?.kind} drawn={equipment?.Equipment?.drawn} sight={sight.magnitude:F3} focusBlocker={Blocker(.92f)} " +
                    $"authorityBlocker={Blocker(.95f)} eligible={shelf.CanTakeCandy} stock={shelf.CandyAvailable(slot.Id)} visible={food.gameObject.activeInHierarchy}");
                Check(focus.FocusedCandy == slot.Id, "actual desktop mouse path selects the same physical candy exposed to the Eat tag");
                var tag = marina.GetComponentsInChildren<Canvas>(true).FirstOrDefault(c => c.name == "Focused pickup tag" && c.enabled);
                var glass = tag ? tag.GetComponentsInChildren<UnityEngine.UI.RawImage>().FirstOrDefault(t => t.name == "Glass panel") : null;
                var mint = glass ? glass.material.GetColor("_Mint") : Color.clear;
                bool expectedTag = tag && tag.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t => t.text.Contains("EAT")) &&
                    mint.r > mint.g && mint.b > mint.g;
                Check(expectedTag, $"shared pickup glass shows a pink Eat tag for the selected candy (mint={mint})");
                Vector3 framedEye = camera.transform.position;
                Vector3 framedTarget = framedEye + camera.transform.forward * 2.0f;
                bool arrivalClear = !HasVisibleCandyArrival(motor.transform);
                Check(arrivalClear, "local summoning column has cleared before the player-eye gift shop capture");
                if (expectedTag && arrivalClear)
                    Capture(framedEye, framedTarget, camera.fieldOfView, "candy-01-eat-prompt.png", source: camera);
                else
                    Capture(framedEye, framedTarget, camera.fieldOfView, "candy-diagnostic-obstructed-prompt.png", source: camera);

                // A warm editor can route native devices to the editor window after camera.Render.
                // Use the same device initialization as the verified desktop tablet smoke.
                lobby.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
                motor.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
                if (lobby.MenuOpen) lobby.SetMenu(false);
                keyboard = InputSystem.AddDevice<Keyboard>("Gift shop validation keyboard");
                bool enabledOnAdd = keyboard.enabled;
                InputSystem.EnableDevice(keyboard);
                bool enabledAfterEnable = keyboard.enabled;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                yield return null;
                bool enabledAfterNeutral = keyboard.enabled;
                if (!enabledAfterNeutral) InputSystem.EnableDevice(keyboard);
                keyboard.MakeCurrent();
                Check(keyboard.enabled, "isolated desktop keyboard is enabled after capture and neutral settle");
                Log($"CANDY PRE-KEY device={keyboard.deviceId} enabledOnAdd={enabledOnAdd} enabledAfterEnable={enabledAfterEnable} " +
                    $"enabledAfterNeutral={enabledAfterNeutral} enabled={keyboard.enabled} current={Keyboard.current?.deviceId} " +
                    $"focus={focus.FocusedCandy} eligible={shelf.CanTakeCandy} menu={lobby.MenuOpen} suspended={motor.InputSuspended} motorFocus={motor.HasInputFocus}");
                observedKey = observedEdge = edgeOnCurrent = false;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(UnityEngine.InputSystem.Key.E));
                float keyDeadline = Time.realtimeSinceStartup + 5;
                while (lastClaim < 0 && Time.realtimeSinceStartup < keyDeadline)
                    yield return null;
                Log($"CANDY KEY device={keyboard.deviceId} current={Keyboard.current?.deviceId} held={keyboard.eKey.isPressed} " +
                    $"seenPressed={observedKey} seenEdge={observedEdge} edgeOnCurrent={edgeOnCurrent} deviceAtEdge={keyboardAtEdge} " +
                    $"focusAtEdge={focusAtEdge} focusNow={focus.FocusedCandy} eligibleNow={shelf.CanTakeCandy} suspended={motor.InputSuspended}");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                Check(observedKey && observedEdge && edgeOnCurrent, "warm Game View delivers an E press edge on the selected desktop keyboard");
                Log($"CANDY CLAIM requested={slot.Id} last={lastClaim} claims={claims} stock={shelf.CandyAvailable(slot.Id)} " +
                    $"localVisible={food.gameObject.activeSelf} rendered={food.gameObject.activeInHierarchy}");
                bool consumed = claims == 1 && !shelf.CandyAvailable(slot.Id);
                Check(consumed, "desktop E activates one accepted authoritative claim for the aimed candy");
                if (consumed)
                {
                    Check(!food.gameObject.activeSelf, "taken candy disappears from its physical holder immediately");
                    Check(!shelf.RequestTakeCandy(slot.Id, false), "a duplicate pickup cannot take the depleted item again");
                    while (Time.unscaledTime < claimAt + .49f) yield return null;
                    var carry = marina.GetComponentsInChildren<Transform>(true)
                        .FirstOrDefault(t => t.name == "Carried " + slot.Kind);
                    Vector3 hand = actor.HandPose(false).position;
                    Log($"CANDY LIFT carried={(carry ? carry.position : Vector3.zero):F3} rightHand={hand:F3} " +
                        $"camera={camera.transform.position:F3} scale={(carry ? carry.lossyScale : Vector3.zero):F3}");
                    Check(carry && Vector3.Distance(carry.position, slot.WorldPosition) > .12f &&
                        Vector3.Distance(carry.position, camera.transform.position) >= .12f,
                        "carried confection leaves the pedestal and stays off the eye during the real lift");
                    if (carry)
                        Capture(framedEye + Vector3.forward * .58f, carry.position, 56, "candy-02-hand-to-mouth.png");
                    while (Time.unscaledTime < claimAt + 1.22f) yield return null;
                    Check(!marina.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith("Carried ", StringComparison.Ordinal)),
                        "transient hand-held confection is gone after consumption");
                    Capture(framedEye, framedTarget, camera.fieldOfView, "candy-03-empty-holder.png", source: camera);
                }
                else
                    Check(false, "refill proof requires an actual keyboard claim and an empty independent item first");
            }
            finally
            {
                shelf.CandyTaken -= Taken;
                InputSystem.onAfterUpdate -= AfterInput;
                if (keyboard?.added == true) InputSystem.RemoveDevice(keyboard);
                if (mouse?.added == true) InputSystem.RemoveDevice(mouse);
                settings.editorInputBehaviorInPlayMode = oldRouting;
                settings.backgroundBehavior = oldBackground;
                if (previousKeyboard?.added == true && previousKeyboard.enabled) previousKeyboard.MakeCurrent();
                if (previousMouse?.added == true && previousMouse.enabled) previousMouse.MakeCurrent();
            }

            bool emptyBeforeDeparture = !shelf.CandyAvailable(slot.Id) && !food.gameObject.activeSelf;
            Check(lobby.SelectMode("demo") && lobby.SelectMap("castle"), "real selected Demo and Cargo through the lobby");
            lobby.StartOrCancel();
            float deadline = Time.realtimeSinceStartup + 120;
            CastlePlaySession match = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                match = Object.FindFirstObjectByType<CastlePlaySession>();
                if (match && match.Modes?.Frame?.phase == RoundPhase.Playing) break;
                yield return null;
            }
            bool playing = match && match.Modes?.Frame?.phase == RoundPhase.Playing && IslandLobby.Persistent == lobby;
            Check(playing, "round starts through the real lobby while the same gift shop remains resident");
            if (!playing) yield break;
            for (int i = 0; i < 4; i++) yield return null;
            int replenished = shelf.CandySlots.Count(candidate => shelf.CandyAvailable(candidate.Id));
            Log($"CANDY ROUND phase={match.Modes.Frame.phase} resident={lobby.MatchResident} emptyBefore={emptyBeforeDeparture} " +
                $"stock={replenished}/12 itemActive={food.gameObject.activeSelf} itemRendered={food.gameObject.activeInHierarchy}");
            Check(emptyBeforeDeparture && replenished == 12, "real resident Cargo start restores authoritative inventory after proven depletion");
            match.VisitLobby();
            float visitDeadline = Time.realtimeSinceStartup + 15;
            while (!match.VisitingLobby && Time.realtimeSinceStartup < visitDeadline) yield return null;
            if (match.VisitingLobby) yield return WaitForCandyTravelClear(lobby.Player.transform, .4f);
            Log($"CANDY RETURN visiting={match.VisitingLobby} emptyBefore={emptyBeforeDeparture} " +
                $"stock={shelf.CandyAvailable(slot.Id)} itemActive={food.gameObject.activeSelf} itemRendered={food.gameObject.activeInHierarchy} " +
                $"mountDelta={Vector3.Distance(food.position, shelf.CandySlots[slot.Id].WorldPosition):F4}");
            Check(match.VisitingLobby && emptyBeforeDeparture && food.gameObject.activeInHierarchy &&
                Vector3.Distance(food.position, shelf.CandySlots[slot.Id].WorldPosition) < .012f,
                "returning to the real retained lobby reveals the replenished item at its original mount");
            if (match.VisitingLobby && !HasVisibleCandyArrival(lobby.Player.transform))
            {
                Transform art = marina.transform;
                Capture(art.TransformPoint(new Vector3(8.80f, 3.58f, 4.04f)), art.TransformPoint(new Vector3(14.15f, 2.87f, 4.08f)),
                    70, "candy-04-replenished-gift-shop.png");
            }
        }

        static bool HasVisibleCandyArrival(Transform survivor) =>
            Object.FindObjectsByType<DeadlyJenga.Presentation.CandySummoningColumn>(FindObjectsSortMode.None)
                .Any(column => column.Target == survivor && column.Visible);

        static IEnumerator WaitForCandyTravelClear(Transform survivor, float initialSettle)
        {
            yield return new WaitForSecondsRealtime(initialSettle);
            float deadline = Time.realtimeSinceStartup + 10;
            while (HasVisibleCandyArrival(survivor) && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        static void CheckAtmosphere(IslandLobby lobby, Transform visual)
        {
            var bots = Services.Session?.SurvivorBots;
            if (bots != null)
            {
                bots.AutoFill = false;
                bots.Running = false;
                bots.Clear();
            }

            Vector3 World(float x, float y, float z) => visual.TransformPoint(new Vector3(x, y, z));
            var figures = new[] { (x: -1.3f, color: 0), (x: 0f, color: 2), (x: 1.3f, color: 5) };
            int staged = 0;
            foreach (var figure in figures)
            {
                var position = World(figure.x, .73f, -5f);
                var actor = Mannequins.Create(visual, position, visual.rotation * Quaternion.Euler(0, 180, 0),
                    default, figure.color, MannequinPose.Display);
                if (actor && actor.GetComponentsInChildren<Renderer>().Any(renderer => renderer.enabled)) staged++;
            }
            Check(staged == figures.Length, $"Staged three actual Candy player mannequins ({staged})");
            Check(lobby.ActiveCamera && RenderSettings.sun && RenderSettings.fog &&
                RenderSettings.skybox && RenderSettings.skybox.GetFloat("_CoastDay") > .5f,
                "Real Marina view has its authored sun and coastal horizon");

            var probes = visual.GetComponentsInChildren<ReflectionProbe>();
            foreach (var probe in probes)
                Log($"PROBE {probe.name} mode={probe.mode} size={probe.resolution} texture={probe.texture?.name}");
            if (SessionState.GetBool(Key + "AtmosphereCandidate", false))
            {
                var softbox = probes.SingleOrDefault(probe => probe.name == "Marina coastal softbox reflection");
                Check(softbox && softbox.mode == ReflectionProbeMode.Custom &&
                    softbox.customBakedTexture is Cubemap { width: 32, mipmapCount: 6 } &&
                    probes.All(probe => probe.mode != ReflectionProbeMode.Realtime),
                    "Marina shares a single small mipped exterior cubemap with no realtime probe");
                Check(probes.Any(probe => probe.name == "Shop interior reflection" && probe.customBakedTexture),
                    "Gift shop keeps its own interior reflections");
            }
            foreach (var light in visual.GetComponentsInChildren<Light>())
                Log($"LIGHT {light.name} kind={light.type} range={light.range:F2} intensity={light.intensity:F2} shadows={light.shadows}");
            foreach (var volume in visual.GetComponentsInChildren<Volume>())
                Log($"VOLUME {volume.name} enabled={volume.enabled} effects={volume.profile.components.Count}");

            Capture(World(0, 1.71f, -8.9f), World(0, 1.17f, -5f), 46, "atmosphere-candy-plaza.png");
            if (SessionState.GetBool(Key + "AtmosphereCandidate", false))
                Capture(World(0, 1.71f, -8.9f), World(0, 1.17f, -5f), 46, "atmosphere-candy-no-post.png", post: false);
            Capture(World(-10.4f, 3.25f, -12f), World(-1.5f, 3.4f, 9.8f), 62, "atmosphere-coastal-arrival.png");
            Capture(World(8.82f, 3.40f, 4.1f), World(15.7f, 3.40f, 4.1f), 63, "atmosphere-gift-shop.png");

            var prefab = Resources.Load<CandyPlayerRig>("CandyPlayerVisual");
            Check(prefab, "Standard Candy player prefab is available for the palette view");
            if (!prefab) return;
            var chrome = visual.Cast<Transform>().Where(child => child.name == "Display mannequin")
                .Where(child => child.GetComponent<CandyPlayerRig>()).ToArray();
            foreach (var display in chrome) display.gameObject.SetActive(false);

            var colors = new[] { new Color(.98f, .12f, .38f), new Color(.12f, .83f, .55f), new Color(.44f, .25f, 1f) };
            int active = 0;
            for (int i = 0; i < figures.Length; i++)
            {
                var rig = Object.Instantiate(prefab, visual);
                rig.ownerCamera = null;
                rig.SetTint(colors[i]);
                var feet = World(figures[i].x, .73f, -5f);
                var facing = visual.rotation * Quaternion.Euler(0, 165 + 14 * i, 0);
                var frame = new CandyAvatarFrame { feet = feet, head = feet + Vector3.up * 1.6f,
                    headRotation = facing, scale = 1 };
                frame.left = MakeHand(true, -.33f, 1.02f);
                frame.right = MakeHand(false, .36f, i == 1 ? 1.46f : .93f);
                rig.ApplyFrame(frame, true, 0);
                if (rig.headRenderer.enabled && rig.bodyRenderer.enabled &&
                    rig.headRenderer.sharedMaterial && rig.headRenderer.sharedMaterial.name != "Mannequin chrome")
                    active++;

                CandyHandPose MakeHand(bool left, float x, float y) => new CandyHandPose
                {
                    position = feet + facing * new Vector3(x, y, .14f),
                    rotation = facing,
                    skeletonTracked = true,
                    skeleton = CandyHandSkeleton.Rest(left, .28f)
                };
            }
            Check(active == figures.Length, $"Staged three standard, non-metal candy player rigs ({active})");
            Capture(World(0, 1.71f, -8.9f), World(0, 1.17f, -5f), 46, "atmosphere-player-colors.png");
            Capture(World(0, 1.71f, -8.9f), World(0, 1.17f, -5f), 46, "atmosphere-player-colors-no-post.png", post: false);
        }

        static void CheckMarkedDisplays(IslandLobby lobby, Transform visual, Transform dressing)
        {
            Vector3 World(float x, float y, float z) => visual.TransformPoint(new Vector3(x, y, z));
            var floor = lobby.transform.Find("Island floor (sand shape)").GetComponent<MeshCollider>();
            bool SolidTop(float x, float z, float y)
                => floor.Raycast(new Ray(World(x, y + .11f, z), -visual.up), out var hit, .16f) &&
                    Mathf.Abs(visual.InverseTransformPoint(hit.point).y - y) < .018f;

            var props = dressing.Find("Gift shop props").GetComponent<MeshRenderer>().sharedMaterial;
            Check(props.GetColor("_EmissionColor").maxColorComponent <= .36f &&
                props.GetFloat("_ClearCoatMask") <= .09f &&
                props.GetFloat("_Smoothness") <= .39f, "Supplemental displays use the low-glare palette");
            var bulbs = visual.Find("Seaside Souvenirs (studio)/SS Bulb").GetComponent<Renderer>().sharedMaterial;
            Check(bulbs.GetColor("_EmissionColor").maxColorComponent <= 1.16f,
                "Chandelier bulbs stay below the interior emission limit");
            var spots = visual.GetComponentsInChildren<Light>().Where(light => light.name.Contains("Display spot")).ToArray();
            Check(spots.Length == 4 && spots.All(light => light.color.b > .82f && light.intensity < 1.06f),
                "Four active display lights use a softer, more neutral fill");

            var worm = dressing.Find("Approved gift shop displays/XL Sour Worm");
            var wormBounds = worm.GetComponentInChildren<MeshRenderer>().bounds;
            float wormBottom = visual.InverseTransformPoint(wormBounds.center).y - wormBounds.extents.y;
            float wormTop = visual.InverseTransformPoint(wormBounds.center).y + wormBounds.extents.y;
            Check(wormBottom > 4.61f + .10f && wormTop < 5.81f - .10f,
                $"Sour worm clears the valance and the ceiling ({wormBottom:F3} to {wormTop:F3} m)");
            float wormCenter = visual.InverseTransformPoint(wormBounds.center).x;
            float wormHalfWidth = Mathf.Abs(Vector3.Dot(wormBounds.extents, visual.right));
            Check(wormCenter - wormHalfWidth > 9.55f + .15f &&
                wormCenter + wormHalfWidth < 13.25f - .15f,
                "Sour worm fits between the two neighboring pennant rows");
            Check(SolidTop(11.65f, -1.15f, wormBottom - .003f), "Sour worm shelf is physically solid under the display");

            var shelf = (ILobbyCandyRuntime)lobby;
            var saltBar = new Vector2(10.26f, 4.10f);
            // This is the measured footprint of the original tray and both jars in the imported asset.
            var tray = Rect.MinMaxRect(10.098f, 3.892f, 10.282f, 4.168f);
            var smallJar = Rect.MinMaxRect(10.365f, 4.084f, 10.476f, 4.177f);
            var tallJar = Rect.MinMaxRect(10.272f, 4.197f, 10.403f, 4.333f);
            var points = shelf.CandySlots.Skip(6).Take(3).Select(slot =>
            {
                var local = visual.InverseTransformPoint(slot.WorldPosition);
                return new Vector2(local.x, local.z);
            }).ToArray();
            float Clearance(Rect bounds, Vector2 point) => Vector2.Distance(point,
                new Vector2(Mathf.Clamp(point.x, bounds.xMin, bounds.xMax), Mathf.Clamp(point.y, bounds.yMin, bounds.yMax)));
            foreach (var point in points)
                Check(Clearance(tray, point) > .09f && Clearance(smallJar, point) > .09f &&
                    Clearance(tallJar, point) > .09f && (point - saltBar).magnitude + .084f < .35f &&
                    SolidTop(point.x, point.y, 2.465f), $"Candy stand at {point} clears the merchandise and sits over the solid tabletop");

            Capture(World(8.82f, 3.40f, 4.1f), World(15.7f, 3.40f, 4.1f), 63, "marked-shop-overview.png");
            Capture(World(9.49f, 3.18f, 4.12f), World(10.30f, 2.59f, 4.10f), 70, "marked-salt-bar.png");
            Capture(World(11.65f, 4.05f, 1.55f), World(11.65f, 4.90f, -1.15f), 55, "marked-sour-worm-wall.png");
        }

        static void CheckRepairs(IslandLobby lobby, MayhemMarina marina, Transform visual, Transform dressing)
        {
            var collision = lobby.transform.Find("Island floor (sand shape)").GetComponent<MeshCollider>();
            Vector3 World(float x, float y, float z) => visual.TransformPoint(new Vector3(x, y, z));

            bool Hit(Vector3 from, Vector3 direction, float distance, out Vector3 local)
            {
                bool found = collision.Raycast(new Ray(visual.TransformPoint(from), visual.TransformDirection(direction)),
                    out var hit, distance);
                local = found ? visual.InverseTransformPoint(hit.point) : Vector3.zero;
                return found;
            }

            Check(Hit(new Vector3(11, 8.6f, 4.1f), Vector3.down, 1, out var ridge) &&
                Mathf.Abs(ridge.y - 7.94f) < .04f, $"Barrel roof ridge provides actual footing at {ridge.y:F2} m");
            Check(Hit(new Vector3(11, 7.8f, 8.8f), Vector3.down, 1, out var slope) &&
                Mathf.Abs(slope.y - 7.07f) < .08f, $"Barrel roof shoulder follows render height at {slope.y:F2} m");
            Check(Hit(new Vector3(11, 7.5f, 4.1f), Vector3.up, .5f, out var ceiling) &&
                Mathf.Abs(ceiling.y - 7.86f) < .05f, $"Barrel underside blocks upward penetration at {ceiling.y:F2} m");
            Check(Hit(new Vector3(13.35f, 9.8f, 4.1f), Vector3.down, 1, out var cap) &&
                cap.y > 9f, "Cupola remains solid above the roof");
            foreach (float z in new[] { .0975f, 8.094f })
                Check(Hit(new Vector3(16, 2.5f, z), Vector3.right, .62f, out var shelf) &&
                    Mathf.Abs(shelf.x - 16.365f) < .05f, $"Legacy display shelf at {z:F2} m blocks approach before the back wall");
            Check(!Hit(new Vector3(6.8f, 3f, 4.1f), Vector3.right, 2.8f, out _),
                "Shop entrance stays open between the display windows");

            var shop = visual.Find("Seaside Souvenirs (studio)");
            Material Finish(string part) => shop.Find(part).GetComponent<Renderer>().sharedMaterial;
            Check(Finish("SS Bulb").GetColor("_EmissionColor").maxColorComponent <= 4.01f &&
                Finish("SS Warm LED").GetColor("_EmissionColor").maxColorComponent <= 2.01f &&
                Finish("SS Mint glow").GetColor("_EmissionColor").maxColorComponent <= 1.51f,
                "Original shop emissive materials retain limited glow");
            Check(Finish("SS Gloss white").GetFloat("_Smoothness") <= .721f &&
                Finish("SS Gloss white").GetFloat("_ClearCoatMask") <= .421f,
                "Original coated white displays have softened highlights");
            var spots = visual.GetComponentsInChildren<Light>().Where(l => l.name.Contains("Display spot")).ToArray();
            Check(spots.Length == 4 && spots.All(l => l.isActiveAndEnabled && l.intensity > .8f && l.intensity < 1.4f),
                "Four live display spotlights remain with lower intensity");

            var annexRoof = dressing.Find("Hero annex tiki roof").GetComponent<Renderer>();
            var annexCenter = visual.InverseTransformPoint(annexRoof.bounds.center);
            Check(Hit(new Vector3(annexCenter.x, 5.8f, annexCenter.z), Vector3.down, 2, out _),
                "Annex thatch remains a solid roof surface");
            Check(!visual.Find("Carving inlay and tool marks") && marina.TikiPoses.Count == 3,
                "All three live tikis remain and the incompatible world-space carving trim is gone");
            Check(visual.GetComponentsInChildren<MeshRenderer>().Count(r =>
                r.enabled && r.sharedMaterial && r.sharedMaterial.name.EndsWith("Paint") &&
                r.sharedMaterial.GetTexture("_BaseMap")) == 6,
                "All six original pigments still render on the live carved surfaces");

            float interiorFov = Camera.HorizontalToVerticalFieldOfView(2 * Mathf.Atan(18f / 16) * Mathf.Rad2Deg, 1.6f);
            Capture(World(8.35f, 3.46f, 4.1f), World(15.35f, 3.11f, 4.1f), interiorFov, "studio-interior.png");
            Capture(World(12.6f, 2.7f, 3.2f), World(16.5f, 2.35f, -.6f), 62, "shop-original-display-bays.png");
            for (int i = 0; i < marina.TikiPoses.Count; i++)
            {
                var pose = marina.TikiPoses[i];
                var target = pose.position + Vector3.up * 1.45f;
                foreach (float side in new[] { -1f, 1f })
                {
                    var eye = target + pose.rotation * new Vector3(side * 2.7f, .15f, .95f);
                    Capture(visual.TransformPoint(eye), visual.TransformPoint(target), 55, $"tiki-{i + 1}-{(side < 0 ? "left" : "right")}.png");
                }
            }
        }

        static void Capture(Vector3 eye, Vector3 target, float fov, string file, int w = 1440, int h = 900,
            Camera source = null, bool post = true)
        {
            GameObject go = null;
            var camera = source;
            if (!camera)
            {
                go = new GameObject("Gift shop review camera");
                camera = go.AddComponent<Camera>();
                camera.enabled = false; camera.clearFlags = CameraClearFlags.Skybox; camera.fieldOfView = fov;
                camera.nearClipPlane = .05f; camera.farClipPlane = 900; camera.allowHDR = true;
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                var urp = camera.GetUniversalAdditionalCameraData(); urp.renderPostProcessing = post; urp.allowXRRendering = false;
            }
            var rt = new RenderTexture(w, h, 24);
            var savedTarget = camera.targetTexture;
            camera.targetTexture = rt;
            var old = RenderTexture.active;
            try
            {
                camera.Render(); RenderTexture.active = rt;
                var image = new Texture2D(w, h, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, w, h), 0, 0); image.Apply();
                string path = Path.Combine(Shots, file);
                File.WriteAllBytes(path, image.EncodeToPNG()); Object.Destroy(image);
                Log("CAPTURE FILE " + path);
            }
            finally { camera.targetTexture = savedTarget; RenderTexture.active = old; rt.Release(); Object.Destroy(rt); if (go) Object.Destroy(go); }
        }
    }
}
