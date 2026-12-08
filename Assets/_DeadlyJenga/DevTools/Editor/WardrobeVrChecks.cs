using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;
using SimRig = DeadlyJenga.DevTools.Editor.TrailerStudio.StudioAcceptance.XrDevices;

namespace DeadlyJenga.DevTools.Editor
{
    // Q105 (replaces the Q14 first-person check): in a (simulated) headset the Marina wardrobe switches to
    // the same third-person fitting view as PC while the player's eye camera stays enabled and tracked; a
    // controller ray, mapped into that view, picks a gallery item; leaving restores first person.
    // Report and stills: Logs/Validation/WardrobeVr.
    [InitializeOnLoad]
    public static class WardrobeVrChecks
    {
        const string Key = "WardrobeVrChecks";
        const string Seen = "DeadlyJenga.MovementTutorialSeen.VR", Mode = "DeadlyJenga.PreferredControlMode";
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static string Output => Path.GetFullPath("Logs/Validation/WardrobeVr");
        static readonly Type MenuAim = typeof(IslandLobbyView).Assembly.GetType("DeadlyJenga.Presentation.MenuAim");
        static bool failed;

        static WardrobeVrChecks() => EditorApplication.playModeStateChanged += State;

        [MenuItem("Tools/Deadly Jenga/Lobby/Check wardrobe in XR simulator (Q105)")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output, "report.txt"), "Wardrobe Q105: real Lobby.unity, simulated headset and controllers. No physical Quest claim.\n");
            SessionState.SetBool(Key + "Legacy", SessionState.GetBool(IslandLobby.LegacyLobbyPreference, false));
            SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
            Preferences(true);
            SessionState.SetBool(Key + "Failed", false);
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        // Start in VR mode with the movement tutorial already seen; restore the user's values afterwards.
        static void Preferences(bool prepare)
        {
            foreach (var key in new[] { Seen, Mode })
            {
                if (prepare) SessionState.SetInt(Key + key, PlayerPrefs.GetInt(key, -1));
                int value = prepare ? (key == Seen ? 1 : 2) : SessionState.GetInt(Key + key, -1);
                if (value < 0) PlayerPrefs.DeleteKey(key); else PlayerPrefs.SetInt(key, value);
            }
            PlayerPrefs.Save();
        }

        static void State(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                failed = false;
                Application.logMessageReceived += OnLog;
                var go = new GameObject("Wardrobe VR check");
                Object.DontDestroyOnLoad(go);
                go.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Application.logMessageReceived -= OnLog;
                SessionState.SetBool(Key, false);
                Preferences(false);
                failed |= SessionState.GetBool(Key + "Failed", false);
                if (SessionState.GetBool(Key + "Legacy", false)) SessionState.SetBool(IslandLobby.LegacyLobbyPreference, true);
                else SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
                int exitCode = failed ? 2 : 0;
                Log("COMPLETE " + (failed ? "FAIL" : "PASS"));
                if (SessionState.GetString("DJWarm.id", "") != "")
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt", exitCode.ToString());
                }
                else if (Application.isBatchMode) EditorApplication.Exit(exitCode);
            }
        }

        static void OnLog(string message, string stack, LogType kind)
        {
            if (kind is LogType.Error or LogType.Exception or LogType.Assert)
            {
                failed = true;
                SessionState.SetBool(Key + "Failed", true);
                Log("ERROR " + message + "\n" + stack);
            }
        }

        static void Log(string message)
        {
            File.AppendAllText(Path.Combine(Output, "report.txt"), message + "\n");
            Debug.Log(message);
        }

        static void Check(bool pass, string description)
        {
            Log((pass ? "PASS " : "FAIL ") + description);
            if (!pass) { failed = true; SessionState.SetBool(Key + "Failed", true); }
        }

        sealed class WalkToFittingDisk : ICastleSurvivorDriver
        {
            readonly Vector3 target;
            public WalkToFittingDisk(Vector3 target) => this.target = target;
            public CastleBotCommand ReadCommand(CastleSurvivor motor, float deltaTime)
            {
                var toward = Vector3.ProjectOnPlane(target - motor.transform.position, Vector3.up);
                var direction = toward.normalized;
                return new CastleBotCommand { move = toward.magnitude > .27f ? direction : Vector3.zero, look = direction };
            }
        }

        static IEnumerator CheckWalkIn(IslandLobbyView view, CastleSurvivor motor)
        {
            if (!motor)
            {
                Check(false, "The active survivor has a real motor for the wardrobe approach");
                yield break;
            }
            Vector3 center = view.WardrobePosition;
            Vector3 outside = view.transform.TransformDirection(Vector3.left);
            Vector3 start = center + outside * 1.36f;
            bool floorFound = Physics.Raycast(start + Vector3.up * .6f, Vector3.down, out var floor,
                1, 1 | (1 << Layers.Surface), QueryTriggerInteraction.Ignore);
            Check(floorFound && floor.point.y < center.y - .055f, "The wardrobe motor starts on adjacent plaza paving");
            if (!floorFound) yield break;
            motor.Place(floor.point + Vector3.up * .02f, Quaternion.LookRotation(-outside));
            float deadline = Time.realtimeSinceStartup + 3;
            while (!motor.Grounded && Time.realtimeSinceStartup < deadline) yield return null;
            var oldInput = motor.InputDriver;
            bool oldExternal = motor.externallyDriven;
            bool oldPause = motor.InputSuspended;
            var oldHead = SimRig.head;
            try
            {
                SimRig.head = new Pose(oldHead.position + new Vector3(.15f, 0, .06f), oldHead.rotation);
                float HeadOffset() => Vector3.ProjectOnPlane(
                    motor.ViewCamera.transform.position - motor.transform.position, Vector3.up).magnitude;
                deadline = Time.realtimeSinceStartup + 2;
                while (HeadOffset() < .06f && Time.realtimeSinceStartup < deadline) yield return null;
                Check(HeadOffset() >= .06f, $"Simulated headset has a real horizontal tracking offset ({HeadOffset():F3} m)");

                motor.InputDriver = new WalkToFittingDisk(center);
                motor.externallyDriven = true;
                motor.InputSuspended = false;
                deadline = Time.realtimeSinceStartup + 4;
                while (!view.WardrobeOpen && Time.realtimeSinceStartup < deadline) yield return null;
                deadline = Time.realtimeSinceStartup + 2;
                while (view.WardrobeOpen && !motor.Grounded && Time.realtimeSinceStartup < deadline) yield return null;
                float distance = Vector3.ProjectOnPlane(motor.ViewCamera.transform.position - center, Vector3.up).magnitude;
                var rise = motor.transform.position.y - floor.point.y;
                Check(view.WardrobeOpen && distance < .025f && rise > .065f && motor.Grounded,
                    $"Production survivor walks onto the raised disk and centers the tracked avatar (offset {distance:F3} m, rise {rise:F3} m, grounded {motor.Grounded})");
            }
            finally
            {
                view.SetWardrobeOpen(false);
                SimRig.head = oldHead;
                motor.InputSuspended = oldPause;
                motor.externallyDriven = oldExternal;
                motor.InputDriver = oldInput;
            }
        }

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

        // A still of what the fitting camera shows (rendered flat, not to the headset).
        static void Capture(Camera source, string file)
        {
            if (!source) return;
            var camera = source;
            var data = camera.GetUniversalAdditionalCameraData();
            var target = camera.targetTexture;
            var stereo = camera.stereoTargetEye;
            var xr = data.allowXRRendering;
            var rt = new RenderTexture(1600, 900, 24);
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            data.allowXRRendering = false;
            camera.targetTexture = rt;
            var old = RenderTexture.active;
            try
            {
                camera.Render();
                RenderTexture.active = rt;
                var image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
                image.Apply();
                Color backdrop = image.GetPixel(1450, 770);
                int visibleGalleryPixels = 0;
                for (int y = 300; y < 630; y += 8)
                    for (int x = 960; x < 1490; x += 8)
                    {
                        Color sample = image.GetPixel(x, y);
                        if (Mathf.Abs(sample.r - backdrop.r) + Mathf.Abs(sample.g - backdrop.g) +
                            Mathf.Abs(sample.b - backdrop.b) > .15f) visibleGalleryPixels++;
                    }
                Check(visibleGalleryPixels > 35, $"Fitting camera renders the gallery pixels in {file}");
                var path = Path.Combine(Output, file);
                File.WriteAllBytes(path, image.EncodeToPNG());
                Object.Destroy(image);
                Log("CAPTURE FILE " + path);
            }
            finally
            {
                RenderTexture.active = old;
                camera.targetTexture = target;
                camera.stereoTargetEye = stereo;
                data.allowXRRendering = xr;
                rt.Release();
                Object.Destroy(rt);
            }
        }

        static IEnumerator Wait(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        static IEnumerator Checks()
        {
            Application.runInBackground = true;
            AudioListener.volume = 0;
            SimRig.head = new Pose(new Vector3(0, 1.45f, 0), Quaternion.identity);
            SimRig.Start();
            try
            {
                float deadline = Time.realtimeSinceStartup + 90;
                IslandLobby lobby = null;
                while ((!(lobby = Object.FindFirstObjectByType<IslandLobby>()) || Services.Session?.ActiveCamera == null) && Time.realtimeSinceStartup < deadline) yield return null;
                if (!lobby || !lobby.IsVR) throw new InvalidOperationException("XR lobby unavailable");
                var keyboardRig = DeadlyJenga.Presentation.PcSimulatedVR.Instance;
                if (keyboardRig) keyboardRig.enabled = false;
                yield return Wait(4);
                lobby.SetMenu(false);
                var view = Object.FindFirstObjectByType<IslandLobbyView>();
                Check(view, "Island lobby view present");
                if (!view) yield break;
                var player = lobby.Player;
                var eye = player.ViewCamera;
                // A hidden runner can walk through the test driver while the lobby view is
                // unfocused. Deliver the normal headset focus callback before testing auto-open.
                view.SendMessage("OnApplicationFocus", true, SendMessageOptions.RequireReceiver);
                yield return CheckWalkIn(view, player.gameObject.GetComponent<CastleSurvivor>());
                player.Place(view.WardrobePosition + Vector3.right * 1.7f, Quaternion.identity);
                yield return Wait(.5f);
                T Field<T>(string name) => (T)typeof(IslandLobbyView).GetField(name, Any).GetValue(view);
                int eyeMask = eye ? eye.cullingMask : 0;
                typeof(IslandLobbyView).GetMethod("OpenMarinaDetail", Any).Invoke(view, new object[] { "style" });
                deadline = Time.realtimeSinceStartup + 6;
                while (!view.WardrobeOpen && Time.realtimeSinceStartup < deadline) yield return null;
                bool open = Field<bool>("wardrobeOpen");
                var movement = player as IMovementState;
                Check(open, $"Wardrobe opens in the headset from the style tablet (grounded={movement?.Grounded}, " +
                    $"vertical speed={movement?.VerticalSpeed:F2}, waiting={Field<bool>("wardrobeWaitingForFloor")})");
                if (!open) yield break;
                yield return Wait(.3f);
                // Q105: VR now uses the same third-person fitting view as PC, with the headset camera still valid.
                var fitting = Field<Camera>("fittingCamera");
                Check(fitting && fitting.isActiveAndEnabled && view.InThirdPersonFitting, "Headset switches to the third-person fitting camera");
                Check(fitting && fitting.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().allowXRRendering && fitting.depth > eye.depth,
                    "Fitting camera renders to the headset, drawn over the eye camera");
                Check(eye && eye.enabled && player.ViewCamera == eye && Services.Session.ActiveCamera == eye && eye.cullingMask == 0,
                    "The player's XR eye camera stays enabled, tracked and active (drawing nothing underneath)");
                Check(fitting && (fitting.cullingMask & eyeMask) == eyeMask,
                    "The fitting view draws the actual Marina scene through the regular lobby camera mask");
                var feet = player.transform.position;
                float behind = fitting ? Vector3.Distance(fitting.transform.position, feet) : 0;
                var toPlayer = fitting ? fitting.transform.InverseTransformPoint(feet + Vector3.up * .5f) : Vector3.zero;
                Check(behind > 1.5f && toPlayer.z > 0, $"Fitting view looks at the player from {behind:F2} m away (player at {toPlayer:F2} in view space)");
                var panel = Field<RectTransform>("wardrobePanel");
                float reach = panel && fitting ? Vector3.Distance(panel.position, fitting.transform.position) : -1;
                var panelView = panel && fitting ? fitting.WorldToViewportPoint(panel.position) : Vector3.zero;
                Check(panel && panel.gameObject.activeInHierarchy && reach > 0 && reach < 2.5f && panelView.z > 0 && panelView.x > 0 && panelView.x < 1,
                    $"Gallery panel floats in the third-person view within reach: {reach:F2} m, viewport {panelView:F2}");
                // The panel hides its face from a camera behind it; the eye is behind it here, the fitting camera in front.
                var faces = panel ? panel.GetComponent<LobbyTerminalFaces>() : null;
                var faceGroup = panel ? panel.GetComponent<CanvasGroup>() : null;
                Check(faces && faces.ShowingFront && faceGroup && faceGroup.alpha > .5f,
                    $"Gallery panel shows its face to the third-person camera (alpha {(faceGroup ? faceGroup.alpha : -1):F2})");

                // Wait for any arrival effect from stepping onto the fitting station.
                yield return Wait(1.2f);
                var visual = player.gameObject.GetComponent<IModeActor>()?.Visual;
                var originalVisualRotation = visual ? visual.rotation : Quaternion.identity;
                float frontAlignment = -1;
                void InspectFront(UnityEngine.Rendering.ScriptableRenderContext _, Camera drawing)
                {
                    if (drawing == fitting && visual)
                    {
                        var toCamera = Vector3.ProjectOnPlane(fitting.transform.position - visual.position, Vector3.up);
                        frontAlignment = Vector3.Dot(toCamera.normalized, visual.forward);
                    }
                }
                UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += InspectFront;
                try { Capture(fitting, "q105-vr-wardrobe-third-person.png"); }
                finally { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= InspectFront; }
                Check(frontAlignment > .9f, $"The real avatar faces the fitting camera at neutral ({frontAlignment:F3})");
                Check(visual && Quaternion.Angle(visual.rotation, originalVisualRotation) < .1f,
                    "Fitting render restores the normal avatar orientation");

                IEnumerator Tap(Vector2 stick)
                {
                    SimRig.rightStick = stick;
                    yield return Wait(.16f);
                    SimRig.rightStick = Vector2.zero;
                    yield return Wait(.14f);
                }
                void VerifyOrbit(string name, float yaw)
                {
                    var corners = new Vector3[4];
                    panel.GetWorldCorners(corners);
                    float left = fitting.WorldToViewportPoint(corners[0]).x;
                    float right = fitting.WorldToViewportPoint(corners[2]).x;
                    var subject = feet + Vector3.up * .46f;
                    float avatarX = fitting.WorldToViewportPoint(subject).x;
                    float angle = Mathf.DeltaAngle(Field<float>("fittingHomeYaw"),
                        Field<Quaternion>("fittingGalleryFacing").eulerAngles.y);
                    Check(Mathf.Abs(angle - yaw) < .1f, $"{name}: requested yaw stops at {yaw:F0} ({angle:F0})");
                    Check(Vector3.Dot(panel.forward, fitting.transform.forward) > .995f &&
                        avatarX > 0 && avatarX + .055f < left && right < 1,
                        $"{name}: panel faces the camera and stays beside the avatar (avatar {avatarX:F2}, panel {left:F2}–{right:F2})");
                    bool blocked = Physics.Linecast(fitting.transform.position, subject, out var wall,
                        1 | (1 << Layers.Surface), QueryTriggerInteraction.Ignore);
                    Check(!blocked, $"{name}: lobby geometry leaves a clear view of the avatar" +
                        (blocked ? $" (blocked by {wall.collider.name})" : ""));
                }

                VerifyOrbit("Front", 0);
                for (int step = 0; step < 3; step++) yield return Tap(Vector2.right);
                VerifyOrbit("Right orbit stop", 60);
                Capture(fitting, "wardrobe-orbit-right-60.png");
                for (int step = 0; step < 5; step++) yield return Tap(Vector2.left);
                VerifyOrbit("Left orbit stop", -60);
                Capture(fitting, "wardrobe-orbit-left-60.png");
                for (int step = 0; step < 2; step++) yield return Tap(Vector2.right);
                VerifyOrbit("Return to front", 0);
                for (int step = 0; step < 8; step++) yield return Tap(Vector2.down);
                Check(fitting.transform.position.y > feet.y + .12f,
                    "Downward orbit stops above the Marina floor");
                Capture(fitting, "wardrobe-orbit-low-clearance.png");
                for (int step = 0; step < 2; step++) yield return Tap(Vector2.up);

                var items = Field<Transform[]>("wardrobeItemButtons");
                var avatar = Field<IAvatarAppearance>("wardrobeAvatar");
                var before = avatar.Appearance;
                int pick = -1;
                for (int i = 1; i < items.Length && pick < 0; i++)
                    if (items[i] && items[i].gameObject.activeInHierarchy && (bool)typeof(IslandLobbyView).GetMethod("HasWardrobeItem", Any).Invoke(view, new object[] { i })) pick = i;
                Check(pick > 0, $"A gallery item is available to pick ({pick})");
                if (pick > 0 && fitting)
                {
                    var origin = Field<Vector3>("fittingOrigin"); var turn = Field<Quaternion>("fittingRotation"); var tracked = Field<Vector3>("trackingOrigin");
                    var target = items[pick].position;
                    var start = fitting.transform.TransformPoint(new Vector3(.12f, -.25f, .25f));
                    var dir = (target - start).normalized;
                    var back = Quaternion.Inverse(turn);
                    var physicalStart = tracked + back * (start - origin);
                    var physicalDir = back * dir;
                    var space = eye.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>().CameraFloorOffsetObject.transform;
                    var rotation = Quaternion.Inverse(space.rotation) * Quaternion.LookRotation(physicalDir, Vector3.up);
                    var position = space.InverseTransformPoint(physicalStart);
                    SimRig.rightTrigger = false;
                    // Aim, read back the pointer pose the menus really use, and correct (the simulated
                    // controller may add its own pointer offset), a few times until the mapped ray is on the item.
                    var itemRect = (RectTransform)items[pick];
                    bool onItem = false;
                    Ray mapped = default;
                    for (int round = 0; round < 4; round++)
                    {
                        SimRig.right = new Pose(position, rotation);
                        yield return Wait(.25f);
                        // MenuAim is internal to Presentation, so it is reached by reflection.
                        var poseArgs = new object[] { eye, false, null, null, eye.transform.parent };
                        if (!(bool)MenuAim.GetMethod("PhysicalPose").Invoke(null, poseArgs)) { Log("Aim: no tracked right controller"); continue; }
                        var pointer = (Pose)poseArgs[2];
                        mapped = new Ray(origin + turn * (pointer.position - tracked), turn * (pointer.rotation * Vector3.forward));
                        var pointArgs = new object[] { mapped, itemRect, 11f, null, null };
                        onItem = (bool)MenuAim.GetMethod("TryPoint").Invoke(null, pointArgs);
                        var hit = (Vector3)pointArgs[4];
                        Log($"Aim round {round}: mapped ray {mapped.origin:F2} -> {mapped.direction:F2}, on item {onItem}{(onItem ? " at " + hit.ToString("F2") : "")}");
                        if (onItem) break;
                        var wanted = (target - mapped.origin).normalized;
                        var fix = Quaternion.FromToRotation(mapped.direction, wanted);
                        // Turn the physical controller by the same correction, expressed in tracking space.
                        rotation = Quaternion.Inverse(space.rotation) * (back * fix * turn) * space.rotation * rotation;
                        position += space.InverseTransformVector(back * (start - mapped.origin));
                    }
                    Check(onItem, $"Mapped controller ray lands on gallery item {pick}");
                    var beam = Field<LineRenderer>("lobbyAimBeam");
                    Log($"Aim: item {pick} at {target}, beam {(beam ? beam.enabled + " " + beam.GetPosition(beam.positionCount - 1) : "none")}");
                    bool blocked = (bool)typeof(IslandLobbyView).GetProperty("LocalModalBlocked", Any).GetValue(view);
                    string wall = Physics.Raycast(mapped, out var obstruction, 11, 1 << Layers.Surface, QueryTriggerInteraction.Ignore)
                        ? $"{obstruction.collider.name} at {obstruction.distance:F2} m" : "none";
                    Log($"Aim: input focus {Field<bool>("inputFocused")}, modal blocked {blocked}, waiting for release {Field<bool>("terminalRequireRelease")}, surface on the ray {wall}");
                    Capture(fitting, "q105-vr-wardrobe-ray-on-item.png");
                    SimRig.rightTrigger = true; yield return Wait(.15f); SimRig.rightTrigger = false; yield return Wait(.3f);
                    var after = avatar.Appearance;
                    var itemName = (string)typeof(IslandLobbyView).GetMethod("ItemName", Any).Invoke(view, new object[] { pick });
                    Check(!after.Equals(before), $"Controller ray selected gallery item {pick} ({itemName}) in the third-person view");
                    Capture(fitting, "q105-vr-wardrobe-after-select.png");
                    var fullSkin = avatar.Appearance;
                    fullSkin.skin = AvatarSkin.DeepSeaDiver;
                    avatar.ApplyAppearance(fullSkin);
                    yield return Wait(.2f);
                    var blockedTabs = new[] { 1, 3, 4 }.Select(i =>
                        panel.Find("wardrobe-category-" + i)?.GetComponent<UnityEngine.UI.Button>()).ToArray();
                    Check(blockedTabs.All(button => button && button.gameObject.activeInHierarchy && !button.interactable),
                        "Full-body skin greys and disables the visible Hair, Eyewear and Outfit tabs in XR");
                    avatar.ApplyAppearance(before);
                }
                if (open) view.SetWardrobeOpen(false);
                yield return null;
                Check(!view.InThirdPersonFitting && !Field<Camera>("fittingCamera"), "Leaving the wardrobe removes the fitting camera");
                Check(eye && eye.enabled && eye.cullingMask == eyeMask && Services.Session.ActiveCamera == eye, "Leaving returns to the first-person eye camera with its normal view");
            }
            finally { SimRig.Stop(); }
        }
    }
}
