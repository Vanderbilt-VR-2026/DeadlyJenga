using UnityEngine;

namespace DeadlyJenga.CandyPlayers
{
    // Guesses where the shoulder and elbow are from the tracked hand alone (Q10).
    // The tracked wrist never moves; only the shoulder and elbow are estimated.
    // - The elbow starts down and out from the torso, then turns so the forearm runs straight
    //   back out of the hand (the hand's -forward). That keeps the wrist straight, for example
    //   when a weapon is held high in front of the face.
    // - The hand never pulls the elbow into the chest, and only weakly pulls it upward.
    // - The shoulder shrugs up and a little forward when the hand rises above it.
    public static class CandyArmEstimate
    {
        public const float WristFollow = .7f;          // 0 = torso only, 1 = follow the hand fully
        public const float MaxShrug = .045f;            // rig metres the shoulder can lift

        public static Vector3 BodyPole(Vector3 reach, Vector3 outward, Vector3 down)
        {
            Vector3 direction = reach.normalized;
            Vector3 pole = Vector3.ProjectOnPlane(outward + down * .8f, direction);
            if (pole.sqrMagnitude < .04f) pole = Vector3.ProjectOnPlane(down, direction);
            if (pole.sqrMagnitude < .04f) pole = Vector3.ProjectOnPlane(outward, direction);
            return pole.normalized;
        }

        // ahead: 0 for a hand at or behind the chest (torso-only elbow, as before), 1 for a hand well in front.
        public static Vector3 ElbowPole(Vector3 reach, Vector3 outward, Vector3 down, Vector3 bodyForward, Vector3 handForward, float ahead = 1)
        {
            Vector3 body = BodyPole(reach, outward, down);
            Vector3 direction = reach.normalized;
            Vector3 back = -handForward.normalized;
            // Never toward the chest: drop the inward part of the forearm direction.
            float inward = Vector3.Dot(back, outward);
            if (inward < 0) back -= outward * inward;
            Vector3 wrist = Vector3.ProjectOnPlane(back, direction);
            // A hand pointing along the reach says nothing about the elbow.
            float weight = WristFollow * Mathf.Clamp01(ahead) * Mathf.Clamp01((wrist.magnitude - .1f) / .3f);
            if (weight <= 0) return body;
            wrist.Normalize();
            // Elbows seldom point up; trust an upward hint less.
            weight *= Mathf.Lerp(1f, .5f, Mathf.Clamp01(-Vector3.Dot(wrist, down)));
            // Never more inward or further back than the torso-only elbow, so the arm cannot cut through the chest.
            // If the hand would pull it inward, trust the hand less (halve the weight a few times).
            for (int tries = 0; tries < 4; tries++, weight *= .5f)
            {
                Vector3 pole = body * (1 - weight) + wrist * weight;
                if (pole.sqrMagnitude < .01f) continue;
                pole.Normalize();
                if (Vector3.Dot(pole, outward) >= Vector3.Dot(body, outward) &&
                    Vector3.Dot(pole, bodyForward) >= Mathf.Min(0, Vector3.Dot(body, bodyForward))) return pole;
            }
            return body;
        }

        // Shoulder lift for a hand this far above the shoulder (rig units, positive = above).
        public static float Shrug(float handAboveShoulder) =>
            MaxShrug * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.05f, .35f, handAboveShoulder));

        // Two-bone elbow: upper arm l1, forearm l2, bent toward the pole.
        public static Vector3 SolveJoint(Vector3 a, Vector3 b, float l1, float l2, Vector3 pole)
        {
            Vector3 delta = b - a; float distance = Mathf.Max(.0001f, delta.magnitude); Vector3 direction = delta / distance;
            // A hand almost on the shoulder would fold the arm into a wire. Keep a small minimum reach.
            distance = Mathf.Max(distance, Mathf.Abs(l1 - l2) + .02f);
            float stretch = Mathf.Max(1, distance / (l1 + l2) * 1.001f); l1 *= stretch; l2 *= stretch;
            float along = Mathf.Clamp((l1 * l1 - l2 * l2 + distance * distance) / (2 * distance), 0, l1);
            float bend = Mathf.Sqrt(Mathf.Max(0, l1 * l1 - along * along));
            Vector3 perpendicular = Vector3.ProjectOnPlane(pole, direction).normalized;
            if (perpendicular.sqrMagnitude < .01f) perpendicular = Vector3.Cross(direction, Vector3.right).normalized;
            return a + direction * along + perpendicular * bend;
        }
    }
}
