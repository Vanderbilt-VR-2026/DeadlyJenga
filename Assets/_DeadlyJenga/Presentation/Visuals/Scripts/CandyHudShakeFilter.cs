using UnityEngine;

namespace DeadlyJenga.Presentation
{
    // VR only: keeps the head-attached HUD from rattling when the rig is shaken (earthquakes).
    // Head tracking moves the camera inside the rig, so it is never filtered. Only the rig's own
    // world position goes through a small alpha-beta filter, which follows steady walking with no
    // lag and only smooths quick back-and-forth. Rotation is never touched; the offset is capped.
    public sealed class CandyHudShakeFilter : MonoBehaviour
    {
        public const float MaxOffset = .04f;
        const float Response = 20f;
        const float Teleport = .5f;

        Transform view;
        Vector3 basePosition, estimate, velocity;
        bool primed;

        public Vector3 Offset { get; private set; }

        public void Bind(Transform camera, Vector3 localPosition)
        {
            view = camera;
            basePosition = localPosition;
            primed = false;
            Offset = Vector3.zero;
            enabled = true;
        }

        public void Unbind()
        {
            view = null;
            Offset = Vector3.zero;
            enabled = false;
        }

        void LateUpdate() => Step(Time.deltaTime);

        public void Step(float dt)
        {
            if (!view) return;
            var rig = view.parent;
            if (!rig || dt <= 0) { transform.localPosition = basePosition; return; }
            Vector3 actual = rig.position;
            if (!primed) { estimate = actual; velocity = Vector3.zero; primed = true; }

            Vector3 predicted = estimate + velocity * dt;
            Vector3 error = actual - predicted;
            if (error.magnitude > Teleport) { estimate = actual; velocity = Vector3.zero; error = Vector3.zero; predicted = actual; }
            float alpha = 1f - Mathf.Exp(-dt * Response);
            float beta = alpha * alpha / (2f - alpha);
            estimate = predicted + alpha * error;
            velocity += beta * error / dt;

            Offset = Vector3.ClampMagnitude(estimate - actual, MaxOffset);
            transform.localPosition = basePosition + view.InverseTransformVector(Offset);
        }
    }
}
