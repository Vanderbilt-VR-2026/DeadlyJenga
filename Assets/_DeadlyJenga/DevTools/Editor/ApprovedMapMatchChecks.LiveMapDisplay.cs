using System.Collections;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using DeadlyJenga.CandyArt.Marina;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Rig = DeadlyJenga.DevTools.Editor.TrailerStudio.StudioAcceptance.XrDevices;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        public static void RunMarinaTableCargo() => Start("castle::marina-table");

        public static void RunMarinaTable() => Start("castle::marina-table", "mode-twin-caldera::marina-table",
            "mode-sphinx-junction::marina-table", "mode-needlefrost-keep::marina-table");

        static IEnumerator CheckMarinaTable(CastlePlaySession session, string mapId)
        {
            session.VisitLobby();
            float until = Time.realtimeSinceStartup + 20;
            IslandLobby lobby = null;
            while (Time.realtimeSinceStartup < until)
            {
                lobby = IslandLobby.Persistent;
                if (lobby && lobby.VisitingLobby && lobby.ActiveCamera) break;
                yield return null;
            }
            if (!Check(lobby && lobby.VisitingLobby && lobby.ActiveCamera, "Match visit has the real lobby camera")) yield break;
            var mini = lobby.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Visual-only miniature");
            if (!Check(mini, "Live map attached to Showtime Plaza")) yield break;
            var table = mini.parent;
            var player = lobby.Player;
            var survivor = player.gameObject.GetComponent<CastleSurvivor>();
            var hand = player.gameObject.GetComponent<IBlasterControls>();
            bool leftHanded = hand?.LeftHanded == true;
            var originalMode = survivor.controlMode;
            const string controlPref = "DeadlyJenga.PreferredControlMode";
            bool hadControlPref = PlayerPrefs.HasKey(controlPref);
            int previousControlPref = PlayerPrefs.GetInt(controlPref);
            var originalEyeLocalRotation = lobby.ActiveCamera.transform.localRotation;
            var plinth = table;
            var direction = lobby.transform.forward;
            var feet = plinth.position - direction * 1.47f - Vector3.up * (MayhemMarina.CinemaTable.y - MayhemMarina.CinemaFloor - .03f);
            var aim = plinth.position + Vector3.up * .23f;
            bool xr = mapId == "castle";
            try
            {
                lobby.SendMessage("OnApplicationFocus", true);
                table.SendMessage("OnApplicationFocus", true);
                lobby.SetMenu(false);
                if (xr)
                {
                    PlayerPrefs.SetInt(controlPref, 0);
                    survivor.controlMode = FlyingHand.ControlMode.VR;
                    Rig.head = new Pose(new Vector3(0, 1.55f, 0), Quaternion.Euler(42, 0, 0));
                    Rig.Start();
                    var keyboardRig = PcSimulatedVR.Instance;
                    if (keyboardRig) keyboardRig.enabled = false;
                    hand?.SetLeftHanded(false);
                }
                var revealEye = lobby.ActiveCamera;
                var target = revealEye.targetTexture;
                var stereo = revealEye.stereoTargetEye;
                var revealData = revealEye.GetUniversalAdditionalCameraData();
                bool allowXR = revealData.allowXRRendering;
                var preview = new RenderTexture(480, 270, 24);
                try
                {
                    revealEye.targetTexture = preview;
                    revealEye.stereoTargetEye = StereoTargetEyeMask.None;
                    revealData.allowXRRendering = false;
                    until = Time.realtimeSinceStartup + 9;
                    while (session.VisitingLobby && Time.realtimeSinceStartup < until &&
                        Object.FindObjectsByType<CandySessionTravel>(FindObjectsSortMode.None)
                            .Any(item => item.name == "Visual - lobby visit cover" && item.FadeAmount > .02f))
                    {
                        revealEye.Render();
                        yield return Wait(.15f);
                    }
                }
                finally
                {
                    revealEye.targetTexture = target;
                    revealEye.stereoTargetEye = stereo;
                    revealData.allowXRRendering = allowXR;
                    preview.Release();
                    Object.Destroy(preview);
                }
                if (!Check(session.VisitingLobby && revealEye.isActiveAndEnabled,
                        "Rendered lobby frames reveal the annex while the match keeps running")) yield break;
                player.Place(feet, lobby.transform.rotation);

                IEnumerator Look(float seconds, bool toward = true)
                {
                    float end = Time.realtimeSinceStartup + seconds;
                    do
                    {
                        var eye = lobby.ActiveCamera;
                        if (eye && !xr)
                            eye.transform.rotation = Quaternion.LookRotation((aim - eye.transform.position) * (toward ? 1 : -1));
                        if (eye && xr)
                        {
                            var heading = Quaternion.Inverse(lobby.transform.rotation) *
                                Quaternion.LookRotation((aim - eye.transform.position) * (toward ? 1 : -1));
                            Rig.head = new Pose(new Vector3(0, 1.55f, 0), heading);
                        }
                        yield return null;
                    } while (Time.realtimeSinceStartup < end);
                }

                yield return Look(1.5f);
                var eye = lobby.ActiveCamera;
                var behaviour = table.GetComponent("LobbyLiveMap") as Behaviour;
                var status = table.Find("Match map status")?.GetComponent<TextMesh>();
                var viewField = behaviour?.GetType().GetField("viewer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var tableViewer = viewField?.GetValue(behaviour) as ISessionInfo;
                Note($"Table gates: active={behaviour && behaviour.isActiveAndEnabled}, " +
                    $"viewer={tableViewer?.GetType().Name}, visit={(tableViewer as ILobbyMatchVisitControls)?.VisitingLobby}, " +
                    $"world={Services.World?.GetType().Name}, phase={MatchRuntime.Current?.Frame?.phase}, " +
                    $"eye={eye && eye.isActiveAndEnabled}, vr={lobby.IsVR}, inputSuspended={player.InputSuspended}, " +
                    $"range={Vector3.Distance(eye.transform.position, table.position):F2}, " +
                    $"gaze={Vector3.Dot(eye.transform.forward, (aim - eye.transform.position).normalized):F2}, " +
                    $"status={status?.text}/{status && status.gameObject.activeInHierarchy}, children={mini.childCount}");
                string expected = mapId switch
                {
                    "mode-twin-caldera" => "Lava",
                    "mode-sphinx-junction" => "Sand",
                    "mode-needlefrost-keep" => "Ice",
                    _ => "Ocean"
                };
                var tile = mini.Find("Live map surface - " + expected)?.GetComponent<MeshRenderer>();
                Check(mini.gameObject.activeInHierarchy && tile && tile.sharedMaterial.shader.isSupported &&
                    tile.sharedMaterial.shader.name == "DeadlyJenga/Marina/Table Surface" &&
                    !tile.GetComponent<Collider>(), $"Map replica has a supported, visual-only {expected} inset");
                Check(mini.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled && r.transform != tile?.transform),
                    "Real map geometry is visible with the inset");
                if (mapId == "castle")
                {
                    var props = new MaterialPropertyBlock();
                    if (tile) tile.GetPropertyBlock(props);
                    Check(tile && props.GetVector("_Island").z > 0 &&
                        mini.GetComponentsInChildren<MeshRenderer>().Any(r => r.sharedMaterial &&
                            r.sharedMaterial.shader.name == "Candy Tropical/Sand"),
                        "Cargo has both its match shoreline palette and real sandbar mesh");
                }
                CaptureTable(lobby.ActiveCamera, mapId + "-standard");
                if (!xr) yield break;

                var beacons = mini.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Player locator beacon").ToArray();
                var beaconTint = new MaterialPropertyBlock();
                if (beacons.Length > 0) beacons[0].GetPropertyBlock(beaconTint);
                Check(beacons.Length > 0 && beaconTint.GetColor("_BaseColor").a is > .1f and < .7f &&
                    beacons.All(b => b.transform.localScale.y > b.transform.localScale.x * 3 &&
                        b.sharedMaterial.renderQueue >= 3000), "Live players have translucent, upward team-color beacons");
                var hint = plinth.Find("Live map zoom hint");
                string Binding() => hint && hint.gameObject.activeInHierarchy ? hint.Find("Binding").GetComponent<Text>().text : "";
                float baseScale = mini.localScale.x;
                Check(lobby.IsVR && hand != null && Binding() == "Hold left grip to zoom",
                    $"Tracked simulated XR offers the correct grip (visible binding '{Binding()}')");
                Rig.rightGrip = true;
                yield return Look(.4f);
                Check(Mathf.Approximately(mini.localScale.x, baseScale), "Dominant grip does not zoom");
                Rig.rightGrip = false;
                Rig.leftGrip = true;
                yield return Look(.65f);
                Check(mini.localScale.x >= baseScale * 1.25f && Binding() == "Release to reset",
                    "Non-dominant grip eases model into zoom and updates the hint");
                CaptureTable(lobby.ActiveCamera, mapId + "-grip-zoom");

                player.Place(feet, lobby.transform.rotation * Quaternion.Euler(0, 180, 0));
                Rig.head = new Pose(Rig.head.position, Quaternion.identity);
                yield return Wait(.75f);
                Check(Mathf.Approximately(mini.localScale.x, baseScale) && Binding() == "",
                    $"Looking away resets scale and hides the prompt (ratio {mini.localScale.x / baseScale:F2}, binding {Binding()})");
                player.Place(feet, lobby.transform.rotation);
                yield return Look(.75f);
                Check(Mathf.Approximately(mini.localScale.x, baseScale),
                    "Returning while still holding does not unexpectedly re-engage zoom");
                Rig.leftGrip = false;
                hand?.SetLeftHanded(true);
                yield return Look(.3f);
                Check(Binding() == "Hold right grip to zoom", "Changing dominance mirrors the controller hint");
                Rig.rightGrip = true;
                yield return Look(.55f);
                Check(mini.localScale.x > baseScale * 1.25f, "The right grip zooms with left-hand dominance");
                Rig.rightGrip = false;
                yield return Look(.55f);
                Check(Mathf.Approximately(mini.localScale.x, baseScale), "Releasing returns the model to normal scale");
            }
            finally
            {
                if (xr)
                {
                    Rig.Stop();
                    if (hadControlPref) PlayerPrefs.SetInt(controlPref, previousControlPref);
                    else PlayerPrefs.DeleteKey(controlPref);
                }
                hand?.SetLeftHanded(leftHanded);
                survivor.controlMode = originalMode;
                if (lobby.ActiveCamera) lobby.ActiveCamera.transform.localRotation = originalEyeLocalRotation;
                session.ReturnToMatch();
            }
        }

        static void CaptureTable(Camera camera, string label)
        {
            if (!camera) return;
            var target = camera.targetTexture;
            var active = RenderTexture.active;
            var stereo = camera.stereoTargetEye;
            var data = camera.GetUniversalAdditionalCameraData();
            bool allowXR = data.allowXRRendering;
            var frame = new RenderTexture(1280, 720, 24);
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            try
            {
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                data.allowXRRendering = false;
                camera.targetTexture = frame;
                camera.Render();
                RenderTexture.active = frame;
                image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                var path = ProjectPath.Report("MarinaLiveMap-" + label + ".png");
                File.WriteAllBytes(path, image.EncodeToPNG());
                Note("CAPTURE FILE " + path);
            }
            finally
            {
                camera.targetTexture = target;
                camera.stereoTargetEye = stereo;
                data.allowXRRendering = allowXR;
                RenderTexture.active = active;
                frame.Release();
                Object.Destroy(frame);
                Object.Destroy(image);
            }
        }
    }
}
