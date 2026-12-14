using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class IslandLobbyView
    {
        Camera followCamera, followedEye;
        bool preferFirstPerson, keyHeld, padHeld;
        float boomLength;

        // Keep ViewCamera at the survivor's eyes for movement, networking and reach checks.
        // A different render camera also lets the avatar use its normal full-body mesh.
        void LateUpdate()
        {
            bool key = Keyboard.current?.f5Key.isPressed == true;
            bool pad = MenuGamepad.Current?.dpad.right.isPressed == true;
            bool pressed = (key && !keyHeld) || (pad && !padHeld);
            keyHeld = key;
            padHeld = pad;
            if (session == null || !NetworkActors.Alive(Player) || !Player.gameObject.activeInHierarchy ||
                (!ReferenceEquals(Services.Session, session) && (lobby as ILobbyMatchVisitControls)?.VisitingLobby != true) ||
                session.IsVR || Player.IsVR || CandySessionTravel.RequiresSessionCamera ||
                session.MenuOpen || lobby.CodeFocused || wardrobeOpen ||
                fittingCamera || (spectatorWall && spectatorWall.FullScreen) ||
                GameExperiencePanel.Showing(session) || CandyComfortPanel.Showing(session) ||
                CandyWildlifePanel.Showing(session) || CharacterPicker.Showing(session))
            {
                ReleaseFollowView();
                return;
            }

            var eye = Player.ViewCamera;
            if (followedEye != eye) ReleaseFollowView();
            if (!eye || (!eye.enabled && !followedEye)) return;
            if (pressed && inputFocused && !Player.InputSuspended && !MenuAim.InputConsumed)
                preferFirstPerson = !preferFirstPerson;
            if (preferFirstPerson)
            {
                ReleaseFollowView();
                return;
            }

            var pose = eye.transform;
            float height = Mathf.Clamp(pose.position.y - Player.transform.position.y, .8f, 1.8f);
            var offset = pose.rotation * new Vector3(.59f, .51f, -1.15f - height);
            var direction = offset.normalized;
            float distance = offset.magnitude;
            // Pull in immediately at solid surfaces, then ease back out after clearing them.
            const float radius = .19f;
            if (Physics.SphereCast(pose.position, radius, direction, out var hit, distance,
                FittingSolidMask, QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(0, hit.distance - .04f);
            boomLength = boomLength <= 0 ? distance : Mathf.Min(distance, boomLength + Time.unscaledDeltaTime * 5f);
            var position = pose.position + direction * boomLength;
            if (boomLength < 1.05f || Physics.CheckSphere(position, radius, FittingSolidMask, QueryTriggerInteraction.Ignore))
            {
                ReleaseFollowView();
                return;
            }

            if (!followCamera)
            {
                followCamera = new GameObject("Lobby follow camera").AddComponent<Camera>();
                followCamera.transform.SetParent(transform, false);
            }
            if (!followedEye)
            {
                followedEye = eye;
                followCamera.CopyFrom(eye);
                followCamera.stereoTargetEye = StereoTargetEyeMask.None;
                followCamera.nearClipPlane = .05f;
                var source = eye.GetUniversalAdditionalCameraData();
                var data = followCamera.GetUniversalAdditionalCameraData();
                data.allowXRRendering = false;
                data.requiresDepthTexture = source.requiresDepthTexture;
                data.requiresColorTexture = source.requiresColorTexture;
                data.renderPostProcessing = source.renderPostProcessing;
                data.volumeLayerMask = source.volumeLayerMask;
                data.renderShadows = source.renderShadows;
            }
            followCamera.fieldOfView = eye.fieldOfView;
            followCamera.cullingMask = eye.cullingMask;
            var target = pose.position + pose.forward * 2.4f;
            followCamera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, pose.up));
            eye.enabled = false;
            followCamera.enabled = true;
            if (lobbyAimDot && lobbyAimDot.gameObject.activeSelf)
            {
                var aim = lobbyAimCanvas.transform;
                aim.rotation = followCamera.transform.rotation;
                aim.localScale = Vector3.one * Mathf.Clamp(Vector3.Distance(position, aim.position) * .0007f, .0007f, .009f);
                lobbyAimCanvas.worldCamera = followCamera;
            }
        }

        void ReleaseFollowView()
        {
            if (followCamera) followCamera.enabled = false;
            if (followedEye)
            {
                if (followedEye.gameObject.activeInHierarchy) followedEye.enabled = true;
                if (lobbyAimCanvas) lobbyAimCanvas.worldCamera = followedEye;
            }
            followedEye = null;
        }
    }
}
