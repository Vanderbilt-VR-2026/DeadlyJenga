using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using DeadlyJenga.Core;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class LobbyFollowChecks
    {
        const string Key = "LobbyFollowChecks";
        static LobbyFollowChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Key, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    var driver = new GameObject(Key).AddComponent<MayhemMarinaChecksDriver>();
                    if (SessionState.GetBool(Key + "Cities", false)) Object.DontDestroyOnLoad(driver.gameObject);
                    driver.StartCoroutine(Check());
                }
                if (state != PlayModeStateChange.EnteredEditMode) return;
                SessionState.SetBool(Key, false);
                int code = SessionState.GetInt(Key + "Exit", 2);
                if (SessionState.GetString("DJWarm.id", "") != "")
                    File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
                else EditorApplication.Exit(code);
            };
        }

        public static void RunBatch() => StartTrial(false);
        public static void RunSocial() => StartTrial(true);
        static void StartTrial(bool cities)
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch only");
            SessionState.SetBool(Key + "Cities", cities);
            EditorSceneManager.OpenScene(ProjectPath.Find(cities ? "Home.unity" : "Lobby.unity"));
            SessionState.SetInt(Key + "Exit", 2);
            SessionState.SetBool(Key, true);
            EditorApplication.EnterPlaymode();
        }

        static IEnumerator Check()
        {
            using var trial = Trial();
            while (true)
            {
                try
                {
                    if (!trial.MoveNext())
                    {
                        SessionState.SetInt(Key + "Exit", 0);
                        break;
                    }
                }
                catch (Exception e) { Debug.LogException(e); break; }
                yield return null;
            }
            EditorApplication.ExitPlaymode();
        }

        static System.Collections.Generic.IEnumerator<object> Trial()
        {
            const string pref = "DeadlyJenga.PreferredControlMode";
            bool saved = PlayerPrefs.HasKey(pref);
            int old = PlayerPrefs.GetInt(pref);
            var original = InputSystem.settings;
            var flags = original.hideFlags;
            var settings = Object.Instantiate(original);
            settings.hideFlags = HideFlags.HideAndDontSave;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Gamepad pad = null;
            Keyboard keys = null;
            try
            {
                // Unity deletes its temporary defaults on replacement unless kept alive.
                if (flags == HideFlags.HideAndDontSave) original.hideFlags = HideFlags.DontSave;
                InputSystem.settings = settings;
                pad = InputSystem.AddDevice<Gamepad>();
                keys = InputSystem.AddDevice<Keyboard>();
                PlayerPrefs.SetInt(pref, 4);
                if (SessionState.GetBool(Key + "Cities", false))
                {
                    // Enter through Home before creating the persistent Marina session.
                    foreach (string city in new[] { "CLOUD CITY", "CANDY MAINLAND" })
                    {
                        float timeout = Time.realtimeSinceStartup + 150;
                        Button button = null;
                        while ((!button || Services.Session != null) && Time.realtimeSinceStartup < timeout)
                        {
                            yield return null;
                            button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                                .FirstOrDefault(b => b.GetComponentInChildren<Text>()?.text == city);
                        }
                        if (!button || Services.Session != null) throw new InvalidOperationException("Missing " + city);
                        button.onClick.Invoke();
                        yield return null;
                        while (Services.Session?.Player == null && Time.realtimeSinceStartup < timeout) yield return null;
                        var visitor = Services.Session?.Player;
                        if (visitor == null || Services.Session is ILobbyControls) throw new InvalidOperationException("No player in " + city);
                        visitor.gameObject.SendMessage("OnApplicationFocus", true);
                        // City startup can span frames, particularly during first-time resource streaming.
                        float readyBy = Time.realtimeSinceStartup + 30;
                        for (int frame = 0; frame < 360 && Time.realtimeSinceStartup < readyBy; frame++)
                        {
                            yield return null;
                            if (frame >= 12 && !visitor.InputSuspended && !visitor.ViewCamera.enabled) break;
                        }
                        Debug.Log($"Arrival {city}: session={Services.Session.GetType().Name} eye={visitor.ViewCamera.enabled} suspended={visitor.InputSuspended} vr={visitor.IsVR} pos={visitor.transform.position} cams={string.Join(",", Camera.allCameras.Select(c => c.name))}");
                        var cam = GameObject.Find(city == "CLOUD CITY" ? "Cloud follow camera" : "Mainland follow camera")?.GetComponent<Camera>();
                        if (!cam || !cam.enabled || visitor.ViewCamera.enabled) throw new InvalidOperationException("No third person in " + city);
                        foreach (var step in FreeLook(visitor, cam, pad, city)) yield return step;
                        visitor.InputSuspended = true;
                        yield return null;
                        yield return null;
                        if (!visitor.ViewCamera.enabled || cam.enabled) throw new InvalidOperationException("Suspended view " + city);
                        visitor.InputSuspended = false;
                        for (int frame = 0; frame < 12; frame++) yield return null;
                        if (!cam.enabled) throw new InvalidOperationException("Resume failed " + city);
                        SetButton(keys.f5Key, true);
                        yield return null;
                        yield return null;
                        SetButton(keys.f5Key, false);
                        if (!visitor.ViewCamera.enabled || cam.enabled) throw new InvalidOperationException("F5 failed " + city);
                        Services.Session.SetMenu(true);
                        yield return null;
                    }
                    float homeBy = Time.realtimeSinceStartup + 90;
                    while ((Services.Session != null || SceneManager.GetActiveScene().name != "Home") &&
                           Time.realtimeSinceStartup < homeBy) yield return null;
                    if (Services.Session != null || SceneManager.GetActiveScene().name != "Home")
                        throw new InvalidOperationException("No return to Home");
                    SceneManager.LoadScene("Lobby");
                    yield return null;
                }
                for (int i = 0; i < 90; i++) yield return null;
                var session = Services.Session;
                var player = session.Player;
                var eye = player.ViewCamera;
                ((Component)session).SendMessage("OnApplicationFocus", true);
                player.gameObject.SendMessage("OnApplicationFocus", true);
                session.SetMenu(false);
                for (int i = 0; i < 180 && player.InputSuspended; i++) yield return null;
                for (int i = 0; i < 140 && eye.enabled; i++) yield return null;
                var follow = GameObject.Find("Lobby follow camera")?.GetComponent<Camera>();
                void Verify(bool third, string step)
                {
                    Debug.Log($"Lobby view {step} eye={eye.enabled} follow={follow?.enabled} menu={session.MenuOpen} suspended={player.InputSuspended} vr={session.IsVR}");
                    if (!follow || follow.enabled != third || eye.enabled == third || session.ActiveCamera != eye)
                        throw new InvalidOperationException("Wrong camera at " + step);
                }
                Verify(true, "default");
                if (Vector3.Distance(eye.transform.position, follow.transform.position) < 1 || player.InputSuspended)
                    throw new InvalidOperationException("No free follow view");
                Capture(follow, "third");
                // The unfocused batch editor can discard queued keyboard events.
                // Change only the virtual devices and let the lobby read them in LateUpdate.
                void SetButton(UnityEngine.InputSystem.Controls.ButtonControl button, bool down)
                {
                    var device = button.device;
                    device.MakeCurrent();
                    using (StateEvent.From(device, out var state))
                    {
                        button.WriteValueIntoEvent(down ? 1f : 0f, state);
                        InputState.Change(device, state);
                    }
                    Debug.Log($"Lobby view {button.path} requested={down} read={button.ReadValue()} enabled={device.enabled}");
                    if (button.isPressed != down) throw new InvalidOperationException("Synthetic input mismatch " + button.path);
                }
                SetButton(keys.f5Key, true);
                yield return null;
                yield return null;
                Verify(false, "F5 held");
                Capture(eye, "first");
                SetButton(keys.f5Key, false);
                SetButton(pad.dpad.right, true);
                yield return null;
                yield return null;
                Verify(true, "D-pad held");
                SetButton(pad.dpad.right, false);
                float Range() => Vector3.Distance(eye.transform.position, follow.transform.position);
                float standard = Range();
                SetButton(pad.dpad.left, true);
                yield return null;
                SetButton(pad.dpad.left, false);
                for (int i = 0; i < 45; i++) yield return null;
                Debug.Log($"Lobby view zoom default={standard:F2} wide={Range():F2}");
                if (Range() < standard * 1.25f) throw new InvalidOperationException("No wide view");
                Capture(follow, "wide");

                foreach (var step in FreeLook(player, follow, pad, "Lobby")) yield return step;
                var heading = eye.transform.rotation;
                var rear = follow.transform.position - eye.transform.position;
                SetButton(pad.dpad.left, true);
                float arc = 0;
                for (int i = 0; i < 160 && arc < 150; i++)
                {
                    InputState.Change(pad.rightStick, Vector2.right);
                    yield return null;
                    arc = Vector3.Angle(rear, follow.transform.position - eye.transform.position);
                }
                InputState.Change(pad.rightStick, Vector2.zero);
                Verify(true, "orbit");
                float turn = Quaternion.Angle(heading, eye.transform.rotation);
                Debug.Log($"Lobby view orbit arc={arc:F1} player turn={turn:F1}");
                if (turn > 1 || arc < 135) throw new InvalidOperationException("Independent orbit failed");
                Capture(follow, "orbit");
                SetButton(pad.dpad.left, false);
                for (int i = 0; i < 95; i++) yield return null;
                float error = Vector3.Angle(rear, follow.transform.position - eye.transform.position);
                Debug.Log($"Lobby view re-center error={error:F2}");
                if (error > 3) throw new InvalidOperationException("Follow did not settle");
                SetButton(pad.dpad.left, true);
                yield return null;
                SetButton(pad.dpad.left, false);
                for (int i = 0; i < 45; i++) yield return null;
                Debug.Log($"Lobby view close={Range():F2}");
                if (Range() > standard * .9f) throw new InvalidOperationException("No close view");
                Capture(follow, "close");
                SetButton(pad.dpad.left, true);
                yield return null;
                SetButton(pad.dpad.left, false);
                for (int i = 0; i < 45; i++) yield return null;
                if (Mathf.Abs(standard - Range()) > .12f) throw new InvalidOperationException("Zoom cycle failed");
                session.SetMenu(true);
                yield return null;
                Verify(false, "tablet");
                session.SetMenu(false);
                yield return null;
                yield return null;
                Verify(true, "return");
                var wall = new GameObject("Follow obstruction", typeof(BoxCollider));
                wall.transform.position = Vector3.Lerp(eye.transform.position, follow.transform.position, .26f);
                wall.transform.localScale = Vector3.one * .35f;
                Physics.SyncTransforms();
                yield return null;
                Verify(false, "obstruction");
                Object.Destroy(wall);
                for (int i = 0; i < 40; i++) yield return null;
                Verify(true, "clear");
                var start = player.transform.position;
                var initialForward = eye.transform.forward;
                float travel = 0, yaw = 0;
                for (int i = 0; i < 150 && yaw < 160; i++)
                {
                    InputState.Change(pad.leftStick, Vector2.up);
                    InputState.Change(pad.rightStick, travel < .35f ? Vector2.zero : Vector2.right);
                    yield return null;
                    travel = Mathf.Max(travel, Vector3.Distance(start, player.transform.position));
                    yaw = Vector3.Angle(initialForward, eye.transform.forward);
                }
                InputState.Change(pad.rightStick, Vector2.zero);
                InputState.Change(pad.leftStick, Vector2.zero);
                yield return null;
                Verify(true, "moving turn");
                float alignment = Vector3.Angle(Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up),
                    Vector3.ProjectOnPlane(follow.transform.forward, Vector3.up));
                Debug.Log($"Lobby view travel={travel:F2} yaw={yaw:F1} camera alignment={alignment:F1}");
                if (travel < .35f || yaw < 140 || alignment > 15)
                    throw new InvalidOperationException("Follow lost the moving player");
                Capture(follow, "turn");
                GameEvents.RaiseDepartureStarted(2);
                yield return null;
                Verify(false, "departure");

            }
            finally
            {
                if (keys != null) InputSystem.RemoveDevice(keys);
                if (pad != null) InputSystem.RemoveDevice(pad);
                if (saved) PlayerPrefs.SetInt(pref, old); else PlayerPrefs.DeleteKey(pref);
                InputSystem.settings = original;
                original.hideFlags = flags;
                if (settings) Object.Destroy(settings);
            }
            if (InputSystem.settings != original || original.hideFlags != flags)
                throw new InvalidOperationException("Input settings were not restored");
            Debug.Log("PASS Lobby follow, zoom, orbit, recenter, F5, D-pad, menu, obstruction recovery, travel and input restoration");
        }

        static System.Collections.Generic.IEnumerable<object> FreeLook(IPlayableCharacter player, Camera camera, Gamepad pad, string area)
        {
            var eye = player.ViewCamera.transform;
            var heading = eye.rotation;
            var rear = camera.transform.position - eye.position;
            float arc = 0;
            pad.MakeCurrent();
            for (int i = 0; i < 120 && arc < 40; i++)
            {
                InputState.Change(pad.rightStick, Vector2.right);
                yield return null;
                arc = Vector3.Angle(rear, camera.transform.position - eye.position);
            }
            InputState.Change(pad.rightStick, Vector2.zero);
            float yaw = Quaternion.Angle(heading, eye.rotation);
            Debug.Log($"Social orbit {area}: arc={arc:F1}, eye turn={yaw:F2}, routed={(player as ISocialOrbit)?.Orbiting}");
            if (arc < 30 || yaw > 1 || !camera.enabled) throw new InvalidOperationException("Free look " + area);
            var origin = player.transform.position;
            for (int i = 0; i < 10; i++)
            {
                InputState.Change(pad.leftStick, Vector2.up * .36f);
                InputState.Change(pad.rightStick, Vector2.left * .42f);
                yield return null;
            }
            InputState.Change(pad.leftStick, Vector2.zero);
            InputState.Change(pad.rightStick, Vector2.zero);
            float travel = Vector3.Distance(origin, player.transform.position);
            Debug.Log($"Social slow walk {area}: travel={travel:F3}, eye turn={Quaternion.Angle(heading, eye.rotation):F2}");
            if (travel < .005f || Quaternion.Angle(heading, eye.rotation) > 1)
                throw new InvalidOperationException("Slow look " + area);
            InputState.Change(pad.leftStick, Vector2.up);
            yield return null;
            yield return null;
            InputState.Change(pad.leftStick, Vector2.zero);
            for (int i = 0; i < 60; i++) yield return null;
        }

        static void Capture(Camera camera, string view)
        {
            var target = RenderTexture.GetTemporary(1152, 648, 24);
            var previous = RenderTexture.active;
            var output = camera.targetTexture;
            var pixels = new Texture2D(1152, 648, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1152, 648), 0, 0);
                File.WriteAllBytes(ProjectPath.Report("Lobby-" + view + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = output;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
            }
        }
    }
}
