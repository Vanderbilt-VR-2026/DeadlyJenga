using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CharacterNetwork;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class WardrobeCloseoutChecks
    {
        const string Key = "WardrobeCloseoutChecks";
        const string Legacy = "CandyAvatar.Accessories.v1";
        const string Style = "CandyAvatar.Style.v2";
        const string ControlMode = "DeadlyJenga.PreferredControlMode";
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        static string Report => ProjectPath.Report("WardrobeCloseoutChecks.txt");
        static bool failed;

        static WardrobeCloseoutChecks()
        {
            EditorApplication.playModeStateChanged += State;
        }

        public static void Run()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Use the reserved batch editor.");
            Begin(false);
        }

        public static void RunDesktopCenter()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                return;
            Begin(true);
        }

        static void Begin(bool centerOnly)
        {
            File.WriteAllText(Report, (centerOnly ? "Desktop Marina wardrobe proximity and exit. " :
                "Desktop Marina wardrobe and solo match. Buttons invoked through their bound actions. ") +
                "Unity " + Application.unityVersion + "\n");
            SessionState.SetBool(Key + Legacy, PlayerPrefs.HasKey(Legacy));
            SessionState.SetInt(Key + Legacy, PlayerPrefs.GetInt(Legacy));
            SessionState.SetBool(Key + Style, PlayerPrefs.HasKey(Style));
            SessionState.SetString(Key + Style, PlayerPrefs.GetString(Style));
            SessionState.SetBool(Key + "CenterOnly", centerOnly);
            if (centerOnly)
            {
                SessionState.SetInt(Key + ControlMode, PlayerPrefs.GetInt(ControlMode, -1));
                SessionState.SetBool(Key + "LegacyLobby", SessionState.GetBool(IslandLobby.LegacyLobbyPreference, false));
                SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
                PlayerPrefs.SetInt(ControlMode, 1);
            }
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
                Application.logMessageReceived += Log;
                var driver = new GameObject("Wardrobe validation driver");
                UnityEngine.Object.DontDestroyOnLoad(driver);
                driver.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if (state != PlayModeStateChange.EnteredEditMode) return;
            Application.logMessageReceived -= Log;
            SessionState.SetBool(Key, false);
            if (SessionState.GetBool(Key + Legacy, false)) PlayerPrefs.SetInt(Legacy, SessionState.GetInt(Key + Legacy, 0));
            else PlayerPrefs.DeleteKey(Legacy);
            if (SessionState.GetBool(Key + Style, false)) PlayerPrefs.SetString(Style, SessionState.GetString(Key + Style, ""));
            else PlayerPrefs.DeleteKey(Style);
            bool centerOnly = SessionState.GetBool(Key + "CenterOnly", false);
            SessionState.SetBool(Key + "CenterOnly", false);
            if (centerOnly)
            {
                int controlMode = SessionState.GetInt(Key + ControlMode, -1);
                if (controlMode < 0) PlayerPrefs.DeleteKey(ControlMode);
                else PlayerPrefs.SetInt(ControlMode, controlMode);
                if (SessionState.GetBool(Key + "LegacyLobby", false)) SessionState.SetBool(IslandLobby.LegacyLobbyPreference, true);
                else SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
            }
            PlayerPrefs.Save();
            string result = $"COMPLETE failed={failed}";
            File.AppendAllText(Report, result + "\n");
            if (centerOnly && SessionState.GetString("DJWarm.id", "") != "")
            {
                Debug.Log(result);
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", failed ? "2" : "0");
            }
            else if (Application.isBatchMode)
                EditorApplication.Exit(failed ? 2 : 0);
        }

        static IEnumerator Guard()
        {
            using (var test = SessionState.GetBool(Key + "CenterOnly", false) ? CheckCenterOnly() : CheckWardrobe())
            {
                while (true)
                {
                    object next;
                    try
                    {
                        if (!test.MoveNext()) break;
                        next = test.Current;
                    }
                    catch (Exception exception)
                    {
                        failed = true;
                        File.AppendAllText(Report, exception + "\n");
                        break;
                    }
                    yield return next;
                }
            }
            EditorApplication.ExitPlaymode();
        }

        static System.Collections.Generic.IEnumerator<object> CheckCenterOnly()
        {
            float deadline = Time.realtimeSinceStartup + 45;
            while ((!IslandLobby.Current || !NetworkActors.Alive(IslandLobby.Current.Player) ||
                !IslandLobby.Current.View()) && Time.realtimeSinceStartup < deadline)
                yield return null;

            var lobby = IslandLobby.Current;
            Check(lobby && NetworkActors.Alive(lobby.Player) && !lobby.Player.IsVR, "Real desktop survivor is ready");
            var view = lobby.View();
            Check(view && lobby.GetComponent<MayhemMarina>(), "Actual Marina and its wardrobe are loaded");
            lobby.SendMessage("OnApplicationFocus", true, SendMessageOptions.DontRequireReceiver);
            view.SendMessage("OnApplicationFocus", true, SendMessageOptions.RequireReceiver);
            lobby.SetMenu(false);
            var player = lobby.Player;
            deadline = Time.realtimeSinceStartup + 8;
            while (player is IMovementState { Grounded: false } && Time.realtimeSinceStartup < deadline) yield return null;
            Check(player is IMovementState { Grounded: true }, "Initial survivor arrival settles on the lobby floor");

            var center = view.WardrobePosition;
            var facing = Quaternion.LookRotation(view.transform.right);
            bool wasSuspended = player.InputSuspended;
            player.Place(center - view.transform.right * .55f, facing);
            float CenterDistance() => Vector3.ProjectOnPlane(player.transform.position - center, Vector3.up).magnitude;
            Check(CenterDistance() > .5f, "Player starts off-center inside the normal proximity trigger");
            deadline = Time.realtimeSinceStartup + 4;
            while (!view.WardrobeOpen && Time.realtimeSinceStartup < deadline) yield return null;
            Check(view.WardrobeOpen && view.InThirdPersonFitting && player.InputSuspended,
                "Normal wardrobe proximity opens the actual fitting view and suspends input");
            Check(CenterDistance() < .015f, $"Desktop fitting puts the player at the platform center ({CenterDistance():F3} m offset)");

            view.SetWardrobeOpen(false);
            Check(!view.WardrobeOpen && !view.InThirdPersonFitting && player.ViewCamera.enabled &&
                player.InputSuspended == wasSuspended && Quaternion.Angle(player.transform.rotation, facing) < 1,
                "Closing the fitting restores the eye camera, input and previous facing");
        }

        static System.Collections.Generic.IEnumerator<object> CheckWardrobe()
        {
            float deadline = Time.realtimeSinceStartup + 35;
            while ((!IslandLobby.Current || IslandLobby.Current.Player == null) && Time.realtimeSinceStartup < deadline)
                yield return null;
            var lobby = IslandLobby.Current;
            Check(lobby && lobby.Player != null && !lobby.Player.IsVR, "Desktop lobby player is ready");
            var view = lobby.View();
            Check(view && lobby.GetComponent<MayhemMarina>(), "Actual Marina and wardrobe view are loaded");
            var avatar = lobby.Player.gameObject.GetComponent<CandyPlayerAvatar>();
            Check(avatar && avatar.Rig, "Actual local Candy avatar is available");
            var requested = new AvatarAppearance
            {
                accessories = AvatarAccessory.TopHat | AvatarAccessory.Beanie | AvatarAccessory.DevilHorns,
                hair = AvatarHair.Afro
            };
            avatar.ApplyAppearance(requested);
            string saved = PlayerPrefs.GetString(Style);
            lobby.SetMenu(false);
            view.SendMessage("OnApplicationFocus", true, SendMessageOptions.RequireReceiver);
            var center = view.WardrobePosition;
            lobby.Player.Place(center - view.transform.right * .55f, Quaternion.identity);
            Check(Vector3.ProjectOnPlane(lobby.Player.transform.position - center, Vector3.up).magnitude > .5f,
                "Desktop fitting starts from the side of the wardrobe platform");
            bool inputWasSuspended = lobby.Player.InputSuspended;
            view.SetWardrobeOpen(true);
            deadline = Time.realtimeSinceStartup + 3;
            while (!view.WardrobeOpen && Time.realtimeSinceStartup < deadline) yield return null;
            Check(view.WardrobeOpen, "Wardrobe opens at the Marina boutique");
            var centerError = Vector3.ProjectOnPlane(lobby.Player.transform.position - center, Vector3.up).magnitude;
            Check(centerError < .015f, $"Opening places the desktop player on the platform center ({centerError:F3} m offset)");
            Check(avatar.Appearance.Equals(requested) && PlayerPrefs.GetString(Style) == saved,
                "Opening does not normalize or rewrite the desired outfit");
            var status = (Text)typeof(IslandLobbyView).GetField("desktopWardrobeStatus", Instance).GetValue(view);
            Check(status.text.Contains("stay saved"), "Desktop viewer explains hidden items");
            var fitting = (Camera)typeof(IslandLobbyView).GetField("fittingCamera", Instance).GetValue(view);
            Check(view.InThirdPersonFitting && fitting && fitting.isActiveAndEnabled && !lobby.Player.ViewCamera.enabled,
                "Desktop Marina opens the live third-person fitting view");
            var body = fitting.WorldToViewportPoint(avatar.Rig.bodyRenderer.bounds.center);
            Check(body.z > 1 && body.x > 0 && body.x < .5f && body.y > 0 && body.y < 1,
                "The visible avatar is framed in the preview area to the left of the options");
            Click(view, "Reset view");
            Click(view, "Category 2");
            Click(view, "Accessory 0");
            Check((avatar.Appearance.accessories & AvatarAccessory.Beanie) != 0 &&
                (avatar.EvaluateAppearance(avatar.Appearance).effective.accessories & AvatarAccessory.Beanie) != 0,
                "Removing Top Hat reveals the previously hidden Beanie");
            Click(view, "Accessory 2");
            Check(avatar.EvaluateAppearance(avatar.Appearance).effective.hair == AvatarHair.Afro,
                "Removing Beanie restores the saved Afro");
            Click(view, "Accessory 3");
            Check(avatar.Appearance.accessories == AvatarAccessory.CowboyHat,
                "Selecting a new hat replaces other items in its category");
            Click(view, "Cosmetic shade 3");
            Check(avatar.Appearance.hairShade == AvatarHairShade.Light, "Shade selection applies through the live wardrobe");

            requested = new AvatarAppearance
            {
                accessories = AvatarAccessory.DevilHorns,
                clothing = AvatarClothing.PufferVest,
                hair = AvatarHair.Ponytail,
                eyewear = AvatarEyewear.Round
            };
            avatar.ApplyAppearance(requested);
            Check(avatar.EvaluateAppearance(requested).effective.Equals(requested),
                "Different wardrobe categories coexist in the resolver");
            Click(view, "Category 3");
            Click(view, "Accessory 1");
            Check(avatar.Appearance.eyewear == AvatarEyewear.Square && avatar.Appearance.hair == AvatarHair.Ponytail,
                "Square glasses apply while the previously selected hair remains");
            Click(view, "Accessory 0");
            Check(avatar.Appearance.eyewear == AvatarEyewear.Round && avatar.Appearance.hair == AvatarHair.Ponytail,
                "Choosing another pair replaces the current glasses and preserves hair");
            Click(view, "Category 4");
            Click(view, "Accessory 0");
            Check(avatar.Appearance.clothing != requested.clothing && avatar.Appearance.hair == AvatarHair.Ponytail &&
                avatar.Appearance.eyewear == AvatarEyewear.Round, "A different outfit applies with hair and eyewear equipped");
            avatar.ApplyAppearance(requested);
            var covered = requested;
            covered.skin = AvatarSkin.DeepSeaDiver;
            avatar.ApplyAppearance(covered);
            var nativeSkin = Resources.Load<WardrobeSkinAsset>("WardrobeSkins/" + covered.skin);
            Check(nativeSkin && avatar.Rig.bodyRenderer.sharedMesh == nativeSkin.bodyMesh,
                "The live survivor equips the approved native Diver geometry");
            avatar.Rig.SetColor(avatar.Rig.ColorIndex + 1);
            Check(avatar.Rig.bodyRenderer.sharedMaterials.SequenceEqual(nativeSkin.bodyMaterials),
                "Changing player color preserves every approved Diver material");
            var resolution = avatar.EvaluateAppearance(covered);
            Check(resolution.hiddenHair && resolution.hiddenClothing == AvatarClothing.PufferVest &&
                resolution.effective.eyewear == AvatarEyewear.None && avatar.Appearance.Equals(covered),
                "Diver covers outfit, hair and eyewear without rewriting choices");
            var categoryBeforeLockedClick = (int)typeof(IslandLobbyView).GetField("wardrobeCategory", Instance).GetValue(view);
            Click(view, "Category 3");
            Check((int)typeof(IslandLobbyView).GetField("wardrobeCategory", Instance).GetValue(view) == categoryBeforeLockedClick,
                "Locked Eyewear does not change the current tab even if its desktop action is called");
            Click(view, "Category 0");
            Click(view, "Accessory 0");
            Check(avatar.Appearance.Equals(requested), "Selecting Default restores the saved outfit");
            requested.hairShade = AvatarHairShade.Light;
            using (var packet = new MemoryStream())
            using (var writer = new BinaryWriter(packet))
            using (var reader = new BinaryReader(packet))
            {
                CharacterWire.WriteSurvivor(writer, avatar.LastFrame, avatar.Rig.ColorIndex, requested);
                packet.Position = 0;
                CharacterWire.ReadSurvivor(reader, out _, out _, out var received, out _);
                Check(received.Equals(requested), "Current survivor packets retain the selected shade and outfit");
            }
            requested.hairShade = AvatarHairShade.Original;
            requested.poweredArmor = true;
            Check(CandyPlayerAvatar.WithStyle(requested, CandyPlayerAvatar.StyleBits(requested)).poweredArmor,
                "Existing powered armor bit round-trips");
            requested.poweredArmor = false;
            var firstFittingCamera = view.transform.Find("Wardrobe third-person scene camera")?.GetComponent<Camera>();
            var fittingFloor = lobby.Player.transform.position;
            Click(view, "Done");
            Check(!view.WardrobeOpen, "Done closes the wardrobe");
            lobby.Player.Place(fittingFloor + Vector3.up * 2f, Quaternion.identity);
            yield return null;
            Check(lobby.Player is IMovementState { Grounded: false }, "The live survivor is airborne above the boutique");
            view.SetWardrobeOpen(true);
            Check(!view.WardrobeOpen, "An airborne opening waits without switching cameras or freezing the survivor");
            deadline = Time.realtimeSinceStartup + 4;
            while (!view.WardrobeOpen && Time.realtimeSinceStartup < deadline) yield return null;
            Check(view.WardrobeOpen && lobby.Player is IMovementState { Grounded: true },
                "The wardrobe opens once the actual survivor lands");
            var reopenedFittingCamera = view.transform.Find("Wardrobe third-person scene camera")?.GetComponent<Camera>();
            Check(firstFittingCamera && reopenedFittingCamera == firstFittingCamera && reopenedFittingCamera.enabled,
                "Reopening uses the same live third-person camera");
            view.SetWardrobeOpen(false);

            var details = (ILobbyDetails)lobby;
            var setup = details.Setup;
            setup.population = 1;
            setup.hands = 0;
            setup.rules.automaticDisasters = false;
            details.ConfigureSetup(setup);
            Check(lobby.SelectMode("demo") && lobby.SelectMap("castle"), "Classic Castle solo demo selected");
            Check(lobby.Player.InputSuspended == inputWasSuspended, "Closing the wardrobe restores the prior input state");
            // The terminal intentionally rejects pointers when the Game view is unfocused.
            Check(lobby.CanStart, "The actual Marina is ready for solo departure");
            lobby.StartOrCancel();
            deadline = Time.realtimeSinceStartup + 45;
            while ((!(Services.Session is CastlePlaySession) || !NetworkActors.Alive(Services.Session.Player))
                && Time.realtimeSinceStartup < deadline) yield return null;
            var match = Services.Session as CastlePlaySession;
            Check(match && NetworkActors.Alive(match.Player), "Actual Game player is ready");
            var gameAvatar = match.Player.gameObject.GetComponent<CandyPlayerAvatar>();
            Check(gameAvatar && gameAvatar.Appearance.Equals(requested), "Selected wardrobe persists into Game");
            match.Modes.ReturnToLobby();
            deadline = Time.realtimeSinceStartup + 35;
            while (!(Services.Session is IslandLobby current && NetworkActors.Alive(current.Player))
                && Time.realtimeSinceStartup < deadline) yield return null;
            var returned = Services.Session as IslandLobby;
            Check(returned && NetworkActors.Alive(returned.Player), "Solo match returns to Marina");
            var returnedView = returned.View();
            returnedView.SendMessage("OnApplicationFocus", true, SendMessageOptions.RequireReceiver);
            returned.Player.Place(returnedView.WardrobePosition, Quaternion.identity);
            returnedView.SetWardrobeOpen(true);
            deadline = Time.realtimeSinceStartup + 4;
            while (!returnedView.WardrobeOpen && Time.realtimeSinceStartup < deadline) yield return null;
            Check(returnedView.WardrobeOpen &&
                returned.Player.gameObject.GetComponent<CandyPlayerAvatar>().Appearance.Equals(requested),
                "Reopening after Game preserves the selected wardrobe");
            returnedView.SetWardrobeOpen(false);
        }

        static void Click(IslandLobbyView view, string name)
        {
            var entries = (System.Collections.Generic.List<Tuple<RectTransform, Action>>)
                typeof(IslandLobbyView).GetField("wardrobeButtons", Instance).GetValue(view);
            var entry = entries.Single(item => item.Item1.name == name);
            Check(entry.Item1.gameObject.activeInHierarchy, "Desktop item is reachable: " + name);
            entry.Item2();
        }

        static void Check(bool passed, string message)
        {
            File.AppendAllText(Report, (passed ? "PASS " : "FAIL ") + message + "\n");
            if (!passed) throw new InvalidOperationException(message);
        }

        static void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            failed = true;
            File.AppendAllText(Report, message + "\n" + stack + "\n");
        }
    }
}
