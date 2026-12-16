using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class IslandLobbyView
    {
        readonly SocialFollow follow = new SocialFollow();
        void ReleaseFollowView()
        {
            if (follow.Active && lobbyAimCanvas) lobbyAimCanvas.worldCamera = follow.Eye;
            follow.Release();
        }

        void LateUpdate()
        {
            if (session == null || !NetworkActors.Alive(Player) || !Player.gameObject.activeInHierarchy ||
                (!ReferenceEquals(Services.Session, session) && (lobby as ILobbyMatchVisitControls)?.VisitingLobby != true) ||
                session.IsVR || Player.IsVR || Player is ILocalEmoteView { EmoteActive: true } || CandySessionTravel.RequiresSessionCamera ||
                session.MenuOpen || lobby.CodeFocused || wardrobeOpen ||
                fittingCamera || (spectatorWall && spectatorWall.FullScreen) ||
                GameExperiencePanel.Showing(session) || CandyComfortPanel.Showing(session) ||
                CandyWildlifePanel.Showing(session) || CharacterPicker.Showing(session))
            {
                ReleaseFollowView();
                return;
            }

            follow.Draw(session, transform, inputFocused, "Lobby follow camera");
            if (!follow.Active)
            {
                if (lobbyAimCanvas) lobbyAimCanvas.worldCamera = Player.ViewCamera;
                return;
            }
            var followCamera = follow.View;
            var position = followCamera.transform.position;
            if (lobbyAimDot && lobbyAimDot.gameObject.activeSelf)
            {
                var aim = lobbyAimCanvas.transform;
                aim.rotation = followCamera.transform.rotation;
                aim.localScale = Vector3.one * Mathf.Clamp(Vector3.Distance(position, aim.position) * .0007f, .0007f, .009f);
                lobbyAimCanvas.worldCamera = followCamera;
            }
        }

    }

    internal sealed class SocialFollow
    {
        const int FittingSolidMask = 1 | (1 << Layers.Surface) | (1 << Layers.Block);
        public Camera Eye => followedEye;
        public Camera View => followCamera;
        public bool Active => followedEye && followCamera && followCamera.enabled;
        public bool LookingAround => Active && (OrbitButton || Mathf.Abs(orbitYaw) > 4 || Mathf.Abs(orbitPitch) > 4);
        IPlayableCharacter Player;
        bool automatic, resetAfterDrag;
        Camera followCamera, followedEye;
        bool preferFirstPerson, keyHeld, padHeld;
        float boomLength;

        float zoom = 1, zoomTarget = 1, orbitYaw, orbitPitch, orbitWeight;
        float padHold;
        bool padDragged, recovering;
        Vector3 anchor;

        bool OrbitButton => Mouse.current?.middleButton.isPressed == true ||
                            MenuGamepad.Current?.dpad.left.isPressed == true;

        void ReadFraming(float dt, bool canRead)
        {
            var mouse = Mouse.current;
            var pad = MenuGamepad.Current;
            bool left = canRead && pad?.dpad.left.isPressed == true;
            bool drag = canRead && mouse?.middleButton.isPressed == true;
            if (canRead && mouse != null)
            {
                float wheel = mouse.scroll.ReadValue().y;
                if (wheel != 0)
                    zoomTarget = Mathf.Clamp(zoomTarget - Mathf.Clamp(wheel / 120f, -2, 2) * .12f, .73f, 1.55f);
            }
            if (left)
            {
                padHold += dt;
                padDragged |= pad.rightStick.ReadValue().sqrMagnitude > .01f;
            }
            else
            {
                if (canRead && padHold > 0 && padHold < .28f && !padDragged)
                    zoomTarget = zoomTarget < .9f ? 1 : zoomTarget < 1.3f ? 1.5f : .75f;
                padHold = 0;
                padDragged = false;
            }

            bool orbitHeld = drag || (left && (padDragged || padHold >= .28f));
            var routed = Player as ISocialOrbit;
            bool available = canRead && routed?.Orbiting == true;
            Vector2 delta = available ? routed.LookDelta : Vector2.zero;
            // A held orbit ends on release. Ignore trailing stick input until recentered.
            if (orbitHeld) resetAfterDrag = true;
            else if (resetAfterDrag && delta.sqrMagnitude <= .00001f &&
                     Mathf.Abs(orbitYaw) < 1 && Mathf.Abs(orbitPitch) < 1) resetAfterDrag = false;
            if (!available || drag || left || resetAfterDrag) automatic = false;
            else if (delta.sqrMagnitude > .00001f) automatic = true;
            orbitHeld = available && (orbitHeld || automatic);
            if (orbitHeld)
            {
                orbitYaw = Mathf.DeltaAngle(0, orbitYaw + delta.x);
                float invert = PlayerPrefs.GetInt("SurvivorVR.InvertLookY", 0) == 0 ? 1 : -1;
                orbitPitch = Mathf.Clamp(orbitPitch - delta.y * invert, -55, 70);
            }
            else
            {
                // Shortest path home, including after a full orbit. Avoid a whip on release.
                orbitYaw = Mathf.MoveTowards(orbitYaw, orbitYaw * Mathf.Exp(-10 * dt), 330 * dt);
                orbitPitch *= Mathf.Exp(-10 * dt);
            }
            orbitWeight = Mathf.Lerp(orbitWeight, orbitHeld ? 1 : 0, 1 - Mathf.Exp(-12 * dt));
            zoom = Mathf.Lerp(zoom, zoomTarget, 1 - Mathf.Exp(-12 * dt));
        }

        bool FollowPose(Transform pose, float dt, out Vector3 position, out Quaternion rotation)
        {
            var eye = pose.position;
            float height = Mathf.Clamp(eye.y - Player.transform.position.y, .78f, 1.85f);
            // Dampen footsteps more than lateral motion. Never drag across a respawn.
            if (!followedEye || (eye - anchor).sqrMagnitude > 4)
            {
                anchor = eye;
                if (!recovering) boomLength = 0;
            }
            Vector3 lag = anchor - eye;
            float rise = Mathf.Clamp(lag.y * Mathf.Exp(-10 * dt), -.21f * height, .21f * height);
            lag.y = 0;
            anchor = eye + Vector3.ClampMagnitude(lag * Mathf.Exp(-22 * dt), .12f * height) + Vector3.up * rise;

            var angles = pose.eulerAngles;
            float pitch = Mathf.DeltaAngle(0, angles.x) + orbitPitch;
            var facing = Quaternion.Euler(Mathf.Clamp(pitch, -48, 65), angles.y + orbitYaw, 0);
            float reach = Mathf.Clamp(2.14f * height, 1.72f, 3.15f) * zoom;
            var pivot = anchor - Vector3.up * (orbitWeight * height * .28f);
            float shoulder = Mathf.Lerp(.52f, 0, orbitWeight) * height;
            var desired = pivot + facing * new Vector3(shoulder, .46f * height, -reach);
            var offset = desired - eye;
            float distance = offset.magnitude;
            var direction = offset / distance;
            // Contract immediately. A separate exit threshold prevents flicker beside walls.
            const float radius = .16f;
            if (Physics.SphereCast(eye, radius, direction, out var hit, distance, FittingSolidMask, QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(0, hit.distance - .035f);
            if (boomLength <= 0) boomLength = distance;
            boomLength = Mathf.Min(distance, Mathf.Lerp(boomLength, distance, 1 - Mathf.Exp(-9 * dt)));
            position = eye + direction * boomLength;
            rotation = Quaternion.identity;
            float minimum = Mathf.Max(.66f, height * .58f);
            if (boomLength < minimum + (recovering ? .16f : 0) ||
                Physics.CheckSphere(position, radius, FittingSolidMask, QueryTriggerInteraction.Ignore))
                return false;

            float focusDistance = Mathf.Lerp(.55f, 2.6f, Mathf.InverseLerp(.73f, 1.12f, zoom));
            var target = pivot + facing * new Vector3(0, -.23f, focusDistance) * (height * (1 - orbitWeight));
            rotation = Quaternion.LookRotation(target - position, Vector3.up);
            return true;
        }

        // Leave the player's eye transform alone for movement, reach and networking.
        public void Draw(ISessionInfo session, Transform transform, bool inputFocused, string cameraName)
        {
            Player = session?.Player;
            bool key = Keyboard.current?.f5Key.isPressed == true;
            bool pad = MenuGamepad.Current?.dpad.right.isPressed == true;
            bool pressed = (key && !keyHeld) || (pad && !padHeld);
            keyHeld = key;
            padHeld = pad;
            if (session == null || !NetworkActors.Alive(Player) || !Player.gameObject.activeInHierarchy || session.IsVR ||
                Player.IsVR || session.MenuOpen || Player.InputSuspended || CandySessionTravel.RequiresSessionCamera ||
                Player is ILocalEmoteView { EmoteActive: true })
            {
                Release();
                return;
            }
            var eye = Player.ViewCamera;
            if (followedEye && followedEye != eye) Release();
            if (!eye || (!eye.enabled && !followedEye)) return;
            if (pressed && inputFocused && !Player.InputSuspended && !MenuAim.InputConsumed)
                preferFirstPerson = !preferFirstPerson;
            if (preferFirstPerson)
            {
                Release();
                return;
            }

            float dt = Mathf.Min(.1f, Time.unscaledDeltaTime);
            ReadFraming(dt, inputFocused && !Player.InputSuspended && !MenuAim.InputConsumed && !recovering);
            if (!FollowPose(eye.transform, dt, out var position, out var rotation))
            {
#if UNITY_EDITOR
                if (Application.isBatchMode && !recovering)
                    Debug.Log($"Follow obstruction {cameraName}: eye={eye.transform.position}, boom={boomLength}, attempted={position}");
#endif
                Release(true);
                return;
            }
            recovering = false;
            if (!followCamera)
            {
                followCamera = new GameObject(cameraName).AddComponent<Camera>();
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
            followCamera.fieldOfView = Mathf.Min(eye.fieldOfView, 65f);
            followCamera.cullingMask = eye.cullingMask;
            followCamera.transform.SetPositionAndRotation(position, rotation);
            eye.enabled = false;
            followCamera.enabled = true;
        }

        public void Release(bool blocked = false)
        {
            automatic = resetAfterDrag = false;
            recovering = blocked;
            if (!blocked) boomLength = 0;
            padHold = orbitYaw = orbitPitch = orbitWeight = 0;
            padDragged = false;
            if (followCamera) followCamera.enabled = false;
            if (followedEye)
            {
                if (followedEye.gameObject.activeInHierarchy) followedEye.enabled = true;

            }
            followedEye = null;
        }
    }
}
