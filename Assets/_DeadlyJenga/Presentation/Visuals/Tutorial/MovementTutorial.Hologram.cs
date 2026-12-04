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
        RectTransform edgeArrow;

        // Called after CandyHudLayout parents the VR canvas to the camera: keep the canvas in the
        // world instead, and move it ourselves.
        void FloatInWorld()
        {
            canvas.transform.SetParent(transform, true);
            following = false;
            panel.anchoredPosition = new Vector2(-235, -150);
            panel.localScale = Vector3.one * 1.42f;
        }

        void PinToScreen()
        {
            panel.anchoredPosition = new Vector2(-286, -143);
            panel.localScale = Vector3.one * 1.18f;
        }

        // Inside 20 degrees the panel drifts slowly after your gaze; beyond it, it catches up quickly.
        // It stays level (no roll) and bobs very slightly.
        void FollowHead(Transform head)
        {
            var flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flat.sqrMagnitude < .0001f) flat = Vector3.ProjectOnPlane(head.up, Vector3.up);
            var yaw = Quaternion.LookRotation(flat.normalized, Vector3.up);
            if (!following) { followYaw = yaw; followEye = head.position; following = true; }
            float dt = Time.unscaledDeltaTime;
            float rate = Quaternion.Angle(followYaw, yaw) > 20 ? 5f : .5f;
            followYaw = Quaternion.Slerp(followYaw, yaw, 1 - Mathf.Exp(-rate * dt));
            followEye = Vector3.Lerp(followEye, head.position, 1 - Mathf.Exp(-8 * dt));
            float bob = .006f * Mathf.Sin(Time.unscaledTime * 1.3f);
            canvas.transform.SetPositionAndRotation(followEye + followYaw * new Vector3(0, bob, 1.1f), followYaw * Quaternion.Euler(6, 0, 0));
        }

        // A pulsing chevron on the edge of the view that points toward the course pin.
        void UpdateEdgeArrow(Camera view)
        {
            if (!edgeArrow)
            {
                edgeArrow = Box(canvas.transform, new Vector2(46, 46), Vector2.zero, Color.clear, false);
                edgeArrow.name = "Pin direction arrow";
                var a = Box(edgeArrow, new Vector2(9, 32), new Vector2(-4, 10), new Color(1, .42f, .78f), true);
                a.localRotation = Quaternion.Euler(0, 0, 45);
                var b = Box(edgeArrow, new Vector2(9, 32), new Vector2(-4, -10), new Color(1, .42f, .78f), true);
                b.localRotation = Quaternion.Euler(0, 0, -45);
            }
            bool show = pin && pin.gameObject.activeSelf && view;
            if (show)
            {
                var viewport = view.WorldToViewportPoint(pin.position);
                show = viewport.z < 0 || viewport.x < .08f || viewport.x > .92f || viewport.y < .08f || viewport.y > .92f;
            }
            edgeArrow.gameObject.SetActive(show);
            if (!show) return;
            var local = canvas.transform.InverseTransformPoint(pin.position);
            var direction = new Vector2(local.x, local.y);
            if (local.z < 0) direction.x = Mathf.Sign(local.x == 0 ? 1 : local.x) * Mathf.Max(Mathf.Abs(direction.x), Mathf.Abs(direction.y) + 1);
            if (direction.sqrMagnitude < .0001f) direction = Vector2.right;
            direction.Normalize();
            var edge = vr ? new Vector2(300, 210) : new Vector2(560, 330);
            float push = 6 * Mathf.Sin(Time.unscaledTime * 6);
            edgeArrow.anchoredPosition = new Vector2(direction.x * (edge.x + push), direction.y * (edge.y + push));
            edgeArrow.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
            edgeArrow.localScale = Vector3.one * (1 + .12f * Mathf.Sin(Time.unscaledTime * 6));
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
