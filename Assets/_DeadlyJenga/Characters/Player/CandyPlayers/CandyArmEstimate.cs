using UnityEngine;

namespace DeadlyJenga.CandyPlayers
{
    // Standard VR arm IK (Q10), in the style of Final IK's VRIK and Animation Rigging's TwoBoneIK.
    // Everything here works in torso (chest) space: x = the body's right, y = up, z = forward,
    // in rig units (the avatar's scale is already removed). The tracked hand never moves.
    // - Shoulder: rolls forward (up to MaxRoll) toward a hand that reaches ahead or across,
    //   and shrugs up (up to MaxShrug) for a hand above the shoulder.
    // - Elbow hint: out to the side, down and a little back. As the hand nears the body's
    //   midline the hint swings outward so the elbows flare instead of folding into the chest.
    //   Past the midline it turns forward so crossed arms stay in front of the chest.
    // - Chest yaw: the chest turns toward the average of the head and the hands (MaxChestYaw).
    public static class CandyArmEstimate
    {
        public const float MaxShrug = .045f;       // rig metres the shoulder can lift
        public const float MaxRoll = .06f;         // rig metres the shoulder can roll forward on a normal reach
        public const float MaxStretchRoll = .04f;  // extra roll when the hand is past arm's length
        public const float MaxChestYaw = 35f;      // degrees the chest can turn away from the hips
        public const float ShoulderHeight = 1.255f, ShoulderWidth = .21f, ArmReach = .52f;

        // Elbow hint weights (torso space).
        const float HintOut = .75f, HintFlare = .9f, HintDown = .8f, HintBack = .3f, HintForward = 1f;
        const float HipOut = .5f, HipBack = .5f;

        static float Smooth(float a, float b, float value) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, value));

        // 0 with the hand well out on its own side, 1 at (or past) the body's midline. side: -1 left, +1 right.
        public static float Across(Vector3 hand, float side, float width) => Smooth(-.18f * width, .05f * width, -side * hand.x);

        // 0 for a hand at or behind the chest, 1 for a hand well in front.
        public static float Ahead(Vector3 hand) => Smooth(.03f, .25f, hand.z);

        // Shoulder lift for a hand this far above the shoulder (rig units, positive = above).
        public static float Shrug(float handAboveShoulder) => MaxShrug * Smooth(-.05f, .35f, handAboveShoulder);

        // Shoulder joint in torso space.
        public static Vector3 Shoulder(Vector3 hand, float side, float width, float crouch)
        {
            var rest = new Vector3(side * ShoulderWidth * width, ShoulderHeight * crouch, 0);
            float shrug = Shrug(hand.y - rest.y);
            Vector3 reach = hand - rest;
            float distance = reach.magnitude;
            float forwardness = distance > .001f ? Mathf.Max(0, reach.z / distance) : 0;
            // A raised hand lifts the shoulder instead of rolling it forward; a forward roll there
            // pulls the arm away from the chest mesh, which has no clavicle.
            float level = 1 - Smooth(0, .3f, hand.y - rest.y);
            float reachRoll = Smooth(.30f, ArmReach, distance) * forwardness * level;
            float roll = MaxRoll * Mathf.Max(reachRoll, Across(hand, side, width) * Ahead(hand));
            // A hand past arm's length pulls the shoulder a little further forward (protraction).
            roll += Mathf.Min(MaxStretchRoll, Mathf.Max(0, distance - ArmReach)) * Smooth(0, .2f, hand.z) * level;
            return rest + new Vector3(0, shrug, roll);
        }

        // Direction the elbow bends toward, in torso space (a TwoBoneIK "hint").
        public static Vector3 ElbowHint(Vector3 hand, float side, float width, float crouch)
        {
            float across = Across(hand, side, width);
            float past = Smooth(0, .2f * width, -side * hand.x);
            // Hands down at the waist (hands on hips): elbows go out and back.
            float hip = Smooth(1.08f * crouch, .92f * crouch, hand.y) * (1 - Ahead(hand));
            var hint = new Vector3(
                side * (HintOut + HintFlare * across * (1 - past) + HipOut * hip),
                -(HintDown - .4f * hip),
                -(HintBack * (1 - past) + HipBack * hip) + HintForward * past);
            return hint.normalized;
        }

        // Turns a hint into a pole for SolveJoint. If the reach lines up with the hint, fall back to the body pole.
        public static Vector3 Pole(Vector3 hint, Vector3 reach, Vector3 outward, Vector3 down)
        {
            Vector3 pole = Vector3.ProjectOnPlane(hint, reach.normalized);
            return pole.sqrMagnitude < .04f ? BodyPole(reach, outward, down) : pole.normalized;
        }

        // Chest yaw (degrees, + = turn right) from the head's yaw relative to the hips and the hands'
        // midpoint in hip space. Hands that are not out in front count as straight ahead.
        public static float ChestYaw(float headYaw, Vector3 handsMid)
        {
            float weight = Smooth(.10f, .30f, handsMid.z);
            float handsYaw = Mathf.Atan2(handsMid.x, handsMid.z) * Mathf.Rad2Deg * weight;
            return Mathf.Clamp(.5f * (headYaw + handsYaw), -MaxChestYaw, MaxChestYaw);
        }

        // The pre-Q10 elbow: down and out from the torso.
        public static Vector3 BodyPole(Vector3 reach, Vector3 outward, Vector3 down)
        {
            Vector3 direction = reach.normalized;
            Vector3 pole = Vector3.ProjectOnPlane(outward + down * .8f, direction);
            if (pole.sqrMagnitude < .04f) pole = Vector3.ProjectOnPlane(down, direction);
            if (pole.sqrMagnitude < .04f) pole = Vector3.ProjectOnPlane(outward, direction);
            return pole.normalized;
        }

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
