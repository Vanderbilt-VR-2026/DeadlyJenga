using DeadlyJenga.CandyAudio;
using DeadlyJenga.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.CastlePrototype
{
    // Quest playtest Q12/Q13: in the headset the panel floats like a hologram that lazily follows
    // the head instead of being bolted to the view, an edge arrow points to an off-screen pin,
    // and every step change has its own sound.
    public sealed partial class MovementTutorial
    {
        Quaternion followYaw;
        Vector3 followEye;
        bool following;
        GameObject edgeArrow;
        RectTransform edgeArrowRect, edgeChevron;
        Text edgeDistance;
        int lastEdgeDistance = -1;

        // Distance of the hologram from the eyes, how far above eye level it floats, and its size
        // (0.0007 per canvas unit at the HUD's 1.1 m, scaled up so it looks the same size further out).
        const float FollowDistance = 1.6f, AboveEyes = .22f, WorldUnit = .0007f * FollowDistance / 1.1f;
        Material overlay;
        Vector3 holoPosition;
        Quaternion holoRotation;
        const float CatchUpAngle = 18f;

        // Called after CandyHudLayout parents the VR canvas to the camera: keep the canvas in the
        // world instead, and move it ourselves.
        void FloatInWorld()
        {
            canvas.transform.SetParent(transform, true);
            // Q91: the HUD shake filter kept running after the canvas left the camera, and every
            // LateUpdate it put the panel back at 1.1 m from the lobby's origin, so in the headset
            // the prompts were never in front of the player. The hologram moves itself instead.
            var filter = canvas.GetComponent<CandyHudShakeFilter>();
            if (filter) filter.Unbind();
            canvas.transform.localScale = Vector3.one * (WorldUnit / Mathf.Max(.0001f, transform.lossyScale.x));
            following = false;
            panel.anchoredPosition = new Vector2(-225, -60);
            panel.localScale = Vector3.one * 2.84f;
            Overlay(true);
        }

        void PinToScreen()
        {
            panel.anchoredPosition = new Vector2(-286, -143);
            panel.localScale = Vector3.one * 1.18f;
            Overlay(false);
        }

        // In the headset the prompts draw on top of the world, so a crate or wall between the
        // player and the hologram cannot hide them. UI/Default is the stock (Android-safe) UI shader.
        void Overlay(bool on)
        {
            if (on && !overlay)
            {
                overlay = new Material(Shader.Find("UI/Default")) { name = "Tutorial hologram (always on top)" };
                overlay.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
            }
            foreach (var graphic in canvas.GetComponentsInChildren<Graphic>(true))
                graphic.material = on ? overlay : null;
        }

        void LateUpdate()
        {
            if (!vr || !canvas || !canvas.enabled || !following) return;
            // Nothing else may move the hologram after FollowHead this frame.
            var position = holoPosition;
            if (layoutCamera)
            {
                // Limit the vertical lag when the player jumps or drops from a crate.
                float eyeHeight = layoutCamera.transform.position.y;
                position.y = Mathf.Clamp(position.y, eyeHeight + AboveEyes - .22f, eyeHeight + AboveEyes + .12f);
            }
            canvas.transform.SetPositionAndRotation(position, holoRotation);
            if (edgeArrow.activeSelf) PositionDirectionArrow(layoutCamera);
        }

        // Keep small glances loose. Follow sustained turns while holding a level, stable depth.
        void FollowHead(Transform head)
        {
            var flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flat.sqrMagnitude < .0001f) flat = Vector3.ProjectOnPlane(head.up, Vector3.up);
            var yaw = Quaternion.LookRotation(flat.normalized, Vector3.up);
            if (!following || (head.position-followEye).sqrMagnitude > 2.25f)
            {
                followYaw = yaw;
                followEye = head.position;
                following = true;
            }
            float dt = Mathf.Min(.1f, Time.unscaledDeltaTime);
            float rate = Quaternion.Angle(followYaw, yaw) > CatchUpAngle ? 5f : .62f;
            followYaw = Quaternion.Slerp(followYaw, yaw, 1 - Mathf.Exp(-rate * dt));
            followEye = Vector3.Lerp(followEye, head.position, 1 - Mathf.Exp(-12 * dt));
            holoPosition = followEye + followYaw * new Vector3(0, AboveEyes, FollowDistance);
            holoRotation = followYaw * Quaternion.Euler(-8, 0, 0);
            canvas.transform.SetPositionAndRotation(holoPosition, holoRotation);
        }

        void BuildDirectionArrow()
        {
            edgeArrowRect = Box(canvas.transform, new Vector2(106, 70), Vector2.zero, new Color(.055f,.10f,.20f,.95f), true);
            edgeArrow = edgeArrowRect.gameObject;
            edgeArrow.name = "Pin direction arrow";
            edgeChevron = Box(edgeArrowRect, new Vector2(49, 38), new Vector2(0, 11), Color.clear, false);
            var a = Box(edgeChevron, new Vector2(8, 27), new Vector2(0, 7), Seafoam, true);
            a.localRotation = Quaternion.Euler(0, 0, 45);
            var b = Box(edgeChevron, new Vector2(8, 27), new Vector2(0, -7), Seafoam, true);
            b.localRotation = Quaternion.Euler(0, 0, -45);
            edgeDistance = Label(edgeArrowRect, "", new Vector2(96, 26), new Vector2(0, -19), 18, TextAnchor.MiddleCenter);
            edgeDistance.fontStyle = FontStyle.Bold;
            edgeArrow.SetActive(false);
        }

        void UpdateEdgeArrow(Camera view)
        {
            if (!view || !pin.gameObject.activeSelf)
            {
                edgeArrow.SetActive(false);
                return;
            }
            var point = view.WorldToViewportPoint(pin.position);
            bool offScreen = point.z <= 0f || point.x < .08f || point.x > .92f || point.y < .08f || point.y > .92f;
            edgeArrow.SetActive(offScreen);
            if (!offScreen) return;
            if (lastEdgeDistance != lastGemDistance)
            {
                lastEdgeDistance = lastGemDistance;
                edgeDistance.text = lastGemDistance + " m";
            }
            PositionDirectionArrow(view);
        }

        void PositionDirectionArrow(Camera view)
        {
            var local = view.transform.InverseTransformPoint(pin.position);
            var direction = new Vector2(local.x, local.z > 0 ? local.y : 0);
            if (direction.sqrMagnitude < .0001f) direction = Vector2.right;
            direction.Normalize();
            float reach = Mathf.Max(Mathf.Abs(direction.x)/.39f, Mathf.Abs(direction.y)/.32f);
            var point = direction/reach;
            if (vr)
            {
                edgeArrowRect.position = view.ViewportToWorldPoint(new Vector3(.5f+point.x, .5f+point.y, FollowDistance));
                edgeArrowRect.rotation = view.transform.rotation;
            }
            else
            {
                var rect = (RectTransform)canvas.transform;
                edgeArrowRect.anchoredPosition = Vector2.Scale(point,rect.rect.size);
            }
            edgeChevron.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x)*Mathf.Rad2Deg);
            edgeChevron.localScale = Vector3.one*(1f+.065f*Mathf.Sin(Time.unscaledTime*5f));
        }

        // Q13 tutorial cues from the audio lane. The counts let the editor check confirm each moment fired.
        static readonly int[] TutorialSoundCalls = new int[4];
        static void TutorialSound(CandyTutorialSounds.Cue cue)
        {
            TutorialSoundCalls[(int)cue]++;
            CandyTutorialSounds.Play(cue);
        }
    }
}
