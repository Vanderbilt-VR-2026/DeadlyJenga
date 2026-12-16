using System;
using System.Collections;
using System.IO;
using System.Reflection;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using DeadlyJenga.Presentation;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class AvatarFootworkChecks
    {
        const string Key = "AvatarFootworkChecks";
        const float Dt = 1f / 30;
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        static AvatarFootworkChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Key + ".Done", false))
                {
                    SessionState.SetBool(Key + ".Done", false);
                    File.WriteAllText("Logs/Warm/exit.txt", SessionState.GetInt(Key + ".Exit", 1).ToString());
                    return;
                }
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
                SessionState.SetBool(Key, false);
                new GameObject(Key).AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Run());
            };
        }

        public static void RunBatch()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch only");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        public static void RunGameBatch()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch only");
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            SessionState.SetBool(Key + ".Game", true);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        static void CheckDesktopResponse()
        {
            float last = 0;
            for (int i = 0; i <= 100; i++)
            {
                var raw = new Vector2(.6f, .8f) * (i / 100f);
                var result = DesktopGamepad.ShapeStick(raw, .11f, .62f);
                if (result.magnitude + .00001f < last || result.magnitude > 1.0001f ||
                    (i <= 11 && result.sqrMagnitude > 1e-10f) ||
                    (i >= 95 && result.magnitude < .9999f) ||
                    Mathf.Abs(result.x * .8f - result.y * .6f) > .00001f)
                    throw new InvalidOperationException("Stick response at " + i);
                last = result.magnitude;
            }
            foreach (int fps in new[] {30, 60, 120, 240})
            {
                var delta = DesktopGamepad.DesktopLookDelta(new Vector2(0, 500f / fps), Vector2.right,
                    .12f, 225f, 1f / fps, 1f, .82f) * fps;
                if ((delta - new Vector2(225, 60)).magnitude > .001f)
                    throw new InvalidOperationException("Frame-dependent look at " + fps);
            }
            float scale = DesktopGamepad.ZoomScale(90, 45, 1);
            if (Mathf.Abs(scale - .414214f) > .0001f || DesktopGamepad.ZoomScale(90,90,.5f) != 1)
                throw new InvalidOperationException("Zoom projection mismatch");
            Debug.Log("PASS Desktop response, 101 stick positions, 30/60/120/240 Hz and zoom projection");
        }

        static void CheckDesktopLens(CastlePlaySession session, Camera eye)
        {
            var sights = session.GetComponent<CandyGunSights>();
            if (!sights || !eye) throw new InvalidOperationException("Missing gameplay lens");
            var update = typeof(CandyGunSights).GetMethod("UpdateZoom", Private);
            void Step(bool visible, bool aim, float power, float dt) =>
                update.Invoke(sights, new object[] { visible, aim, power, dt });
            float baseline = eye.fieldOfView;
            try
            {
                foreach (int hz in new[] {30, 60, 120, 240})
                {
                    float dt = 1f / hz;
                    for (int i = 0; i < hz / 2; i++) Step(true, true, 4, dt);
                    float projected = DesktopGamepad.ZoomScale(baseline, eye.fieldOfView, 1);
                    if (Mathf.Abs(projected - .25f) > .001f)
                        throw new InvalidOperationException("Scope ratio " + projected);
                    float tight = eye.fieldOfView;
                    Step(true, false, 4, dt);
                    float opening = eye.fieldOfView;
                    Step(true, true, 4, dt);
                    if (!(tight < opening && opening < baseline && eye.fieldOfView < opening))
                        throw new InvalidOperationException("Mid-transition aim reversal failed");
                    for (int i = 0; i < hz / 2; i++) Step(true, false, 4, dt);
                    if (!Mathf.Approximately(eye.fieldOfView, baseline))
                        throw new InvalidOperationException("Zoom release drift");
                    Step(true, true, 1.5f, dt);
                    Step(false, false, 1, dt);
                    if (!Mathf.Approximately(eye.fieldOfView, baseline))
                        throw new InvalidOperationException("Interrupted zoom leaked");
                }
            }
            finally { Step(false, false, 1, 0); }
            Debug.Log($"PASS Desktop lens at {baseline} degrees, projection, reversal and interruption");
        }

        static System.Collections.Generic.IEnumerator<object> GameTrial()
        {
            Time.captureFramerate = 30;
            CheckDesktopResponse();
            const string preference = "DeadlyJenga.PreferredControlMode";
            bool saved = PlayerPrefs.HasKey(preference);
            int old = PlayerPrefs.GetInt(preference);
            var pad = InputSystem.AddDevice<Gamepad>();
            CandyPlayerAvatar avatar = null;
            GameObject platform = null;
            const string fovKey = "CandyLook.Fov";
            string[] options = { "CandyLook.Mouse", "DeadlyJenga.GamepadLookSpeed", "CandyLook.Aim",
                "CandyLook.Vertical", "CandyLook.Curve", "CandyLook.Deadzone", fovKey, "CandyLook.MoveZone" };
            var previous = Array.ConvertAll(options, key => PlayerPrefs.HasKey(key) ? PlayerPrefs.GetFloat(key) : (float?)null);
            AvatarAppearance original = default;
            var selection = typeof(CandyPlayerAvatar).GetField("appearance", Private);
            try
            {
                PlayerPrefs.SetInt(preference, 4);
                float deadline = Time.realtimeSinceStartup + 60;
                CastlePlaySession session;
                while (!(session = Services.Session as CastlePlaySession) || !session.Survivor() ||
                       !session.ActiveCamera)
                {
                    if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Missing Game survivor");
                    yield return null;
                }
                while (!session.Modes || session.Modes.Frame?.phase != RoundPhase.Playing)
                {
                    if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Round did not enter Playing");
                    yield return null;
                }
                session.SetRole(false);
                // Simulate focus in the batch player without bringing the editor to the foreground.
                session.SendMessage("OnApplicationFocus", true);
                session.Survivor().SendMessage("OnApplicationFocus", true);
                InputSystem.QueueStateEvent(pad, new GamepadState());
                session.SetMenu(false);
                var player = session.Survivor();
                avatar = player.GetComponent<CandyPlayerAvatar>();
                if (avatar) original = avatar.Appearance;
                if (!avatar || !avatar.Rig || player.IsVR) throw new InvalidOperationException("Missing desktop rig");
                var rig = avatar.Rig;
                Debug.Log($"Game survivor map={MatchChoices.MapId} skin={avatar.EquippedAppearance.skin} rig={rig.name}");
                // LateUpdate reads the owner's selection every frame. Avoid the save-writing shop API.
                selection.SetValue(avatar, default(AvatarAppearance));
                for (int i = 0; i < 20; i++) yield return null;
                Debug.Log($"Selected {avatar.EquippedAppearance.skin} body={rig.bodyRenderer.sharedMaterial.shader.name} head={rig.headRenderer.sharedMaterial.shader.name}");
                CheckMatchFinish(rig);
                var active = typeof(CandyPlayerRig).GetField("adaptive", Private);
                // Give the spawn beam time to finish before driving the actual motor.
                float readyAt = Time.unscaledTime + 1.5f;
                deadline = Time.realtimeSinceStartup + 160;
                while (Time.unscaledTime < readyAt || !player.Grounded)
                {
                    if (Time.realtimeSinceStartup > deadline)
                        throw new TimeoutException($"Input suspended={player.InputSuspended} grounded={player.Grounded}");
                    yield return null;
                }
                Debug.Log($"Batch focus menu={session.MenuOpen} cursor={Cursor.lockState} suspended={player.InputSuspended}");
                // Subscribe to the press edge before a down/up pair in the same update.
                DesktopGamepad.ReadDesktopFire(true, out _);
                InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1 });
                InputSystem.QueueStateEvent(pad, new GamepadState());
                yield return null;
                if (!DesktopGamepad.ReadDesktopFire(true, out bool pressed) || !pressed ||
                    DesktopGamepad.ReadDesktopFire(false, out _) || DesktopGamepad.FireHeld)
                    throw new InvalidOperationException("Same-frame trigger tap or disarm failure");
                yield return null;
                if (DesktopGamepad.ReadDesktopFire(true, out _))
                    throw new InvalidOperationException("Released tap repeated");
                Debug.Log("PASS Desktop fast tap retained for one armed frame");
                // The desktop capsule excludes Block colliders in split physics. Keep the
                // support body on Block for mode rules and expose a walkable Surface.
                platform = new GameObject("Desktop movement stand");
                platform.layer = Layers.Block;
                platform.transform.position = player.transform.position + Vector3.up * 3;
                var floor = new GameObject("Stand surface");
                floor.layer = Layers.Surface;
                floor.transform.SetParent(platform.transform, false);
                floor.AddComponent<BoxCollider>().size = new Vector3(32, .2f, 32);
                var support = platform.AddComponent<Rigidbody>();
                support.useGravity = false;
                support.isKinematic = true;
                Physics.SyncTransforms();
                var deck = platform.transform.position + Vector3.up * .1f;
                player.Place(deck + Vector3.up * .02f, Quaternion.identity);
                int supported = 0;
                var start = player.transform.position;
                float distance = 0, lift = 0;
                int samples = 0, stickFrames = 0;
                float turn = 0, drift = 0;
                float previousYaw = player.transform.eulerAngles.y;
                for (int i = 0; i < 72; i++)
                {
                    // A headless window cannot retain cursor lock. Simulate an unpaused
                    // input frame after session.Update, without driving the transform or rig.
                    if (session.MenuOpen) session.SetMenu(false);
                    player.InputSuspended = false;
                    var move = i < 24 ? Vector2.up : i < 40 ? Vector2.left : i < 60 ? Vector2.down : Vector2.zero;
                    InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = move,
                        rightStick = i >= 24 && i < 52 ? Vector2.right : Vector2.zero });
                    yield return null;
                    if (player.Grounded && player.StandingBody == support) supported++;
                    float yaw = player.transform.eulerAngles.y;
                    float change = Mathf.Abs(Mathf.DeltaAngle(previousYaw, yaw));
                    if (i >= 24 && i < 52) turn += change;
                    if (i >= 56) drift += change;
                    previousYaw = yaw;
                    if (pad.leftStick.ReadValue().sqrMagnitude > .5f) stickFrames++;
                    if (i % 12 == 3)
                        Debug.Log($"Pad frame {i} stick={pad.leftStick.ReadValue()} suspended={player.InputSuspended} grounded={player.Grounded} position={player.transform.position} dt={Time.deltaTime}");
                    distance = Mathf.Max(distance, Vector3.ProjectOnPlane(player.transform.position - start, Vector3.up).magnitude);
                    if (!(bool)active.GetValue(rig)) continue;
                    samples++;
                    var left = rig.transform.InverseTransformPoint(rig.AppearanceBone(10).position);
                    var right = rig.transform.InverseTransformPoint(rig.AppearanceBone(13).position);
                    lift = Mathf.Max(lift, Mathf.Abs(left.y - right.y));
                }
                CheckMatchFinish(rig);
                Debug.Log($"Game avatar distance={distance:F3} stick={stickFrames} active={samples}/72 foot separation Y={lift:F3}");
                Debug.Log($"Desktop pad yaw travel={turn:F2} released drift={drift:F3}");
                if (turn < 15 || drift > .25f) throw new InvalidOperationException("Desktop look response or release drift");
                if (distance < .15f || stickFrames < 40 || samples < 12 || lift < .03f)
                    throw new InvalidOperationException("Gamepad did not drive the spawned survivor gait");
                if (supported < 70) throw new InvalidOperationException($"Supported only {supported}/72 frames");
                Debug.Log($"PASS Game.unity survivor uses default glaze and adaptive gamepad locomotion on stand {supported}/72");

                // Drop from above the probe range, then tap before touching the stand.
                player.Place(deck + Vector3.up * .8f, Quaternion.identity);
                int tapped = -1, launched = -1;
                for (int i = 0; i < 30; i++)
                {
                    if (session.MenuOpen) session.SetMenu(false);
                    player.InputSuspended = false;
                    var input = new GamepadState();
                    float gap = player.transform.position.y - deck.y;
                    if (tapped < 0 && !player.Grounded && player.VerticalSpeed < -1 && gap < .37f && gap > .15f)
                    {
                        tapped = i;
                        input = input.WithButton(GamepadButton.South);
                    }
                    InputSystem.QueueStateEvent(pad, input);
                    yield return null;
                    if (player.VerticalSpeed > 1) { launched = i; break; }
                }
                if (tapped < 0 || launched <= tapped || launched - tapped > 3)
                    throw new InvalidOperationException($"Landing jump tap={tapped} launch={launched} grounded={player.Grounded}");
                Debug.Log($"PASS Buffered landing jump tap={tapped} launch={launched}");

                player.Place(deck + Vector3.up * .02f, Quaternion.identity);
                for (int i = 0; i < 16; i++)
                {
                    if (session.MenuOpen) session.SetMenu(false);
                    player.InputSuspended = false;
                    float before = player.transform.position.x;
                    float direction = (i / 4) % 2 == 0 ? 1 : -1;
                    InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = direction * Vector2.right });
                    yield return null;
                    if ((player.transform.position.x - before) * direction < .01f)
                        throw new InvalidOperationException("Strafe reversal missed frame " + i);
                }
                Debug.Log("PASS Three strafe reversals responded on the first simulation frame");
                InputSystem.QueueStateEvent(pad, new GamepadState());
                session.SetMenu(true);
                CandyComfortPanel.Open(session);
                var panel = session.GetComponent<CandyComfortPanel>();
                panel.SendMessage("OnApplicationFocus", true);
                for (int i = 0; i < 4; i++) yield return null;
                if (!CandyComfortPanel.Showing(session)) throw new InvalidOperationException("Comfort menu unavailable");
                var buttons = (System.Collections.Generic.List<UnityEngine.UI.Button>)
                    typeof(CandyComfortPanel).GetField("buttons", Private).GetValue(panel);
                var actions = (System.Collections.Generic.List<Action>)
                    typeof(CandyComfortPanel).GetField("actions", Private).GetValue(panel);
                foreach (int index in new[] { 2,3,4,5,6,7,13,14 })
                {
                    var button = buttons[index];
                    if (!button.isActiveAndEnabled || !button.interactable ||
                        string.IsNullOrEmpty(button.GetComponentInChildren<UnityEngine.UI.Text>().text))
                        throw new InvalidOperationException("Hidden desktop option " + index);
                }
                var camera = player.viewCamera;
                PlayerPrefs.DeleteKey(fovKey);
                yield return null;
                float baseline = camera.fieldOfView;
                CheckDesktopLens(session, camera);
                float requested = baseline < 80 ? 85 : 65;
                PlayerPrefs.SetFloat(fovKey, requested - 5);
                for (int i = 0; i < options.Length; i++)
                {
                    float priorValue = PlayerPrefs.GetFloat(options[i], -1);
                    actions[i < 6 ? i + 2 : i + 7]();
                    if (Mathf.Approximately(priorValue, PlayerPrefs.GetFloat(options[i], -1)))
                        throw new InvalidOperationException("Unresponsive desktop control " + options[i]);
                }
                yield return null;
                if (!Mathf.Approximately(camera.fieldOfView, requested))
                    throw new InvalidOperationException("FOV selection did not reach player camera " + camera.fieldOfView);
                CheckDesktopLens(session, camera);
                PlayerPrefs.SetFloat(fovKey, 90);
                actions[13]();
                yield return null;
                if (!Mathf.Approximately(camera.fieldOfView, baseline))
                    throw new InvalidOperationException("Default lens was not restored");
                Debug.Log($"PASS Eight desktop actions applied, FOV {baseline} to {requested} to {camera.fieldOfView}");
                panel.SendMessage("Close");
            }
            finally
            {
                for (int i = 0; i < options.Length; i++)
                    if (previous[i].HasValue) PlayerPrefs.SetFloat(options[i], previous[i].Value);
                    else PlayerPrefs.DeleteKey(options[i]);
                if (platform) Object.Destroy(platform);
                if (avatar) selection.SetValue(avatar, original);
                InputSystem.RemoveDevice(pad);
                if (saved) PlayerPrefs.SetInt(preference, old); else PlayerPrefs.DeleteKey(preference);
                PlayerPrefs.Save();
            }
        }

        static void CheckMatchFinish(CandyPlayerRig rig)
        {
            var properties = new MaterialPropertyBlock();
            foreach (var renderer in new[] { rig.bodyRenderer, rig.headRenderer })
            {
                var shader = renderer.sharedMaterial.shader;
                if (shader.name == "DeadlyJenga/Avatar/FruitGlaze")
                {
                    AvatarGlazeChecks.RequireGlaze(rig);
                    return;
                }
                renderer.GetPropertyBlock(properties);
                if (shader.name != "Candy Tropical/Avatar Health" || ShaderUtil.ShaderHasError(shader) ||
                    properties.GetFloat("_FruitGlaze") < .99f || !properties.HasFloat("_Health"))
                    throw new InvalidOperationException($"Missing match glaze on {renderer.name} using {shader.name}");
            }
        }

        static void Finish(int code)
        {
            if (SessionState.GetString("DJWarm.id", "") == "") { EditorApplication.Exit(code); return; }
            SessionState.SetInt(Key + ".Exit", code);
            SessionState.SetBool(Key + ".Done", true);
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Run()
        {
            bool game = SessionState.GetBool(Key + ".Game", false);
            SessionState.SetBool(Key + ".Game", false);
            using var trial = game ? GameTrial() : Trial();
            while (true)
            {
                try { if (!trial.MoveNext()) break; }
                catch (Exception e) { Debug.LogException(e); Finish(2); yield break; }
                yield return trial.Current;
            }
            Finish(0);
        }

        static System.Collections.Generic.IEnumerator<object> Trial()
        {
            Time.captureFramerate = 30;
            var prefab = Resources.Load<CandyPlayerRig>("CandyPlayerVisual");
            var before = Object.Instantiate(prefab);
            var after = Object.Instantiate(prefab);
            typeof(CandyPlayerRig).GetField("legacyFootwork", Private).SetValue(before, true);
            var sprint = typeof(CandyAvatarFrame).GetField("sprinting", Private);
            var hand = typeof(CandyPlayerAvatar).GetMethod("DesktopHand", BindingFlags.NonPublic | BindingFlags.Static);
            float phase = 0, swing = 0, run = 0;
            before.SetColor(7);
            after.SetColor(7);
            var camera = new GameObject("Side by side").AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 1.37f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.08f, .15f, .21f);
            var target = new RenderTexture(864, 480, 24);
            camera.targetTexture = target;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var light = new GameObject("Key").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(48, -145, 0);
            light.intensity = 1.35f;
            light.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.58f, .65f, .75f);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0, -.1f, 0);
            floor.transform.localScale = new Vector3(40, .2f, 40);
            floor.layer = DeadlyJenga.Core.Layers.Surface;
            floor.GetComponent<Renderer>().material.color = new Color(.32f,.39f,.47f);
            for (int i = -12; i <= 12; i++)
            {
                var line = GameObject.CreatePrimitive(PrimitiveType.Cube);
                line.GetComponent<Collider>().enabled = false;
                line.transform.localScale = new Vector3(20,.002f,.013f);
                line.transform.position = new Vector3(0,0,i*.5f);
            }
            Physics.SyncTransforms();
            var origin = Vector3.zero;
            float peakLift = 0, yawError = 180, peakLean = 0;
            int held = 0, pivotSteps = 0;
            float worstHead = 0, worstShoulder = 0;
            void CheckJoints()
            {
                var chest = after.ChestBone;
                var head = chest.InverseTransformPoint(after.HeadAnchor.position);
                worstHead = Mathf.Max(worstHead, Vector3.Distance(head, Vector3.up * 1.275f));
                foreach (int bone in new[] { 2, 5 })
                {
                    var p = chest.InverseTransformPoint(after.AppearanceBone(bone).position);
                    // Chest sections are ellipses, at least .196 wide over the socket band.
                    if (p.y < 1.2f || p.y > 1.245f) throw new InvalidOperationException("Shoulder above rib cage");
                    worstShoulder = Mathf.Max(worstShoulder, new Vector2(p.x, p.z / .72f).magnitude);
                }
            }
            var prior = new Vector3[2];
            var trace = new System.Text.StringBuilder("sample,rootX,rootZ,yaw,leftX,leftZ,rightX,rightZ,leftY,rightY\n");
            for (int i = 0; i < 180; i++)
            {
                float yaw = i < 90 ? 0 : i < 138 ? 180 : 0;
                var facing = Quaternion.Euler(0,yaw,0);
                var velocity = i < 10 ? Vector3.zero : i < 35 ? Vector3.forward * 3.8f :
                    i < 49 ? Vector3.right * 3.1f : i < 67 ? Vector3.left * 3.1f :
                    i < 90 ? Vector3.forward * 3.8f : i < 116 ? Vector3.back * 3.8f : Vector3.zero;
                origin += velocity * Dt;
                float air = Mathf.Clamp01((i - 155) / 15f);
                float jump = 1.7f * air * (1 - air);
                var center = origin + Vector3.up * jump;
                camera.transform.position = origin + new Vector3(3.6f, 2.6f, 6);
                camera.transform.LookAt(origin + Vector3.up * 1.02f);
                var right = camera.transform.right * 1.17f;
                var sample = new CandyAvatarFrame { feet = center + right, head = center + right + Vector3.up * 1.6f,
                    headRotation = facing, scale = 1 };
                object boxed = sample;
                sprint.SetValue(boxed, velocity.magnitude > 3.5f);
                sample = (CandyAvatarFrame)boxed;
                float weight = Mathf.InverseLerp(.12f, 4, velocity.magnitude);
                swing = Mathf.MoveTowards(swing, weight, Dt * 4);
                run = Mathf.MoveTowards(run, velocity.magnitude > 3.5f ? weight : 0, Dt * 6);
                phase += Dt * (Mathf.Lerp(6, 11, swing) + run * 3.8f);
                sample.left = (CandyHandPose)hand.Invoke(null, new object[] { after, sample, true, phase, swing, run });
                sample.right = (CandyHandPose)hand.Invoke(null, new object[] { after, sample, false, phase, swing, run });
                // Reproduce the published desktop arm offsets with identical stride input.
                CandyHandPose OldHand(float side)
                {
                    float beat = Mathf.Sin(phase) * swing * side;
                    float idle = Mathf.Sin(Time.time * 1.8f + side) * (1 - swing);
                    float pump = Mathf.Cos(phase) * side;
                    var walk = new Vector3(side * (.23f - beat*.012f), -.22f + beat*.027f + idle*.008f, .50f + beat*.075f);
                    var fast = new Vector3(side*.21f, -.27f + pump*.086f, .47f + pump*.13f);
                    var angles = Vector3.Lerp(new Vector3(38-beat*15,-side*5,-side*(67+beat*8+idle*3)),
                        new Vector3(31-pump*24,-side*(8+6*pump),-side*66),run);
                    return new CandyHandPose { position = sample.head + facing * Vector3.Lerp(walk, fast, run),
                        rotation = facing * Quaternion.Euler(angles), skeletonTracked = true,
                        skeleton = CandyHandSkeleton.Rest(side < 0, Mathf.Lerp(.38f + beat*.1f,.65f,run)) };
                }
                after.ApplyFrame(sample, jump == 0, Dt);
                var control = sample;
                control.left = OldHand(-1);
                control.right = OldHand(1);
                control.feet -= right*2;
                control.head -= right*2;
                control.left.position -= right*2;
                control.right.position -= right*2;
                before.ApplyFrame(control, jump == 0, Dt);
                var left = after.AppearanceBone(10).position;
                var foot = after.AppearanceBone(13).position;
                trace.AppendLine(FormattableString.Invariant($"{i},{center.x},{center.z},{after.transform.eulerAngles.y},{left.x},{left.z},{foot.x},{foot.z},{left.y},{foot.y}"));
                if (i >= 12 && i < 115)
                {
                    if (Vector3.Distance(left, prior[0]) < .002f || Vector3.Distance(foot, prior[1]) < .002f) held++;
                    peakLift = Mathf.Max(peakLift, Mathf.Max(left.y, foot.y) - .075f);
                    peakLean = Mathf.Max(peakLean, Vector3.Angle(after.ChestBone.up, Vector3.up));
                }
                if (i >= 138 && i < 155 && Mathf.Max(left.y, foot.y) > .105f) pivotSteps++;
                if (i == 107) yawError = Mathf.Abs(Mathf.DeltaAngle(after.transform.eulerAngles.y, yaw));
                prior[0] = left;
                prior[1] = foot;
                after.ApplyFrame(sample, jump == 0, 0);
                if ((after.AppearanceBone(10).position - left).magnitude > .002f)
                    throw new InvalidOperationException("Duplicate camera read advanced stance");
                CheckJoints();
                if (i % 2 == 0)
                {
                    camera.Render();
                    var previous = RenderTexture.active;
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                    RenderTexture.active = previous;
                    File.WriteAllBytes(ProjectPath.Report($"Footwork-{i:000}.png"),pixels.EncodeToPNG());
                }
                yield return null;
            }
            var reset = new CandyAvatarFrame { scale = 1, headRotation = Quaternion.identity,
                feet = Vector3.right * 8, head = Vector3.right * 8 + Vector3.up * 1.6f };
            reset.left = (CandyHandPose)hand.Invoke(null, new object[] { after, reset, true, 0f, 0f, 0f });
            reset.right = (CandyHandPose)hand.Invoke(null, new object[] { after, reset, false, 0f, 0f, 0f });
            after.ApplyFrame(reset, true, Dt);
            if (Vector3.Distance(after.AppearanceBone(10).position, reset.feet) > .2f)
                throw new InvalidOperationException("Teleport retained stale plant");
            for (int i = 0; i < 12; i++)
            {
                reset.headRotation = Quaternion.Euler(i % 2 == 0 ? 85 : -85, i * 30, 0);
                reset.left.position = reset.head + reset.headRotation * Vector3.forward * .65f;
                reset.right.position = reset.head + Vector3.up * .35f;
                after.ApplyFrame(reset, true, Dt);
                CheckJoints();
                if (Vector3.Distance(after.AppearanceBone(4).position, reset.left.position) > .001f ||
                    Vector3.Distance(after.AppearanceBone(7).position, reset.right.position) > .001f)
                    throw new InvalidOperationException("Visual socket moved a hand target");
                yield return null;
            }
            Debug.Log($"Socket checks 192 poses head={worstHead:F4} shoulder={worstShoulder:F4}");
            if (worstHead > .185f || worstShoulder > .19f)
                throw new InvalidOperationException("Head or shoulder outside collar");
            reset.left.tracked = true;
            after.ApplyFrame(reset, true, Dt);
            if ((bool)typeof(CandyPlayerRig).GetField("adaptive", Private).GetValue(after))
                throw new InvalidOperationException("Tracked pose entered desktop locomotion");
            var update = typeof(CandyPlayerRig).GetMethod("UpdateTraversal", Private);
            var targetFoot = typeof(CandyPlayerRig).GetMethod("TraversalFoot", Private);
            foreach (bool vault in new[] { true, false })
            {
                update.Invoke(after, new object[] { vault, !vault, .6f, 1f, reset, 1f });
                var pose = (Vector3)targetFoot.Invoke(after, new object[] { 1f });
                if (!(pose.y > .24f && pose.y < .45f)) throw new InvalidOperationException("Missing traversal tuck");
            }
            File.WriteAllText(ProjectPath.Report("Footwork.csv"),trace.ToString());
            Debug.Log($"Footwork samples held={held}/103 peakLift={peakLift:F3} lean={peakLean:F2} pivot={pivotSteps} yawError={yawError:F2}");
            if (held < 35 || pivotSteps < 3 || peakLift < .08f || peakLean < 6 || yawError > 20)
                throw new InvalidOperationException("Missing plant, swing, bank or reversal");
            Debug.Log("PASS Desktop avatar footwork, sprint, strafe, reversal, turn steps and repeated presentation");
        }
    }
}
