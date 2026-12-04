using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Realistic two-hand poses for the arm checks and captures (Q10).
    // Wrist positions are rig space at scale 1: x right, y up, z forward, feet at the origin, eyes at 1.6.
    // Every wrist is outside the torso (HandVisualRegression asserts it).
    public readonly struct ArmPose
    {
        public readonly string name;
        public readonly Vector3 left, right;
        public readonly Quaternion leftRotation, rightRotation;
        public ArmPose(string name, Vector3 left, Vector3 right, Quaternion leftRotation, Quaternion rightRotation)
        { this.name = name; this.left = left; this.right = right; this.leftRotation = leftRotation; this.rightRotation = rightRotation; }
        public static ArmPose Mirrored(string name, Vector3 left, Quaternion leftRotation)
        {
            var mirror = new Quaternion(leftRotation.x, -leftRotation.y, -leftRotation.z, leftRotation.w);
            return new ArmPose(name, left, new Vector3(-left.x, left.y, left.z), leftRotation, mirror);
        }
    }

    public static class ArmPoses
    {
        static readonly Quaternion Ahead = Quaternion.identity;
        // Palms turned to face each other.
        static readonly Quaternion PalmIn = Quaternion.Euler(0, 0, 80);

        // The first pose is the relaxed one used by the skin checks; the last is the raised weapon.
        public static readonly ArmPose[] All =
        {
            ArmPose.Mirrored("relaxed-at-sides", new Vector3(-.30f, .75f, .09f), Ahead),
            ArmPose.Mirrored("hands-together-at-sternum", new Vector3(-.05f, 1.12f, .36f), PalmIn),
            ArmPose.Mirrored("clapping", new Vector3(-.11f, 1.22f, .40f), PalmIn),
            new ArmPose("rifle-two-hand-hold", new Vector3(.03f, 1.22f, .50f), new Vector3(.16f, 1.19f, .24f),
                Quaternion.Euler(0, 0, 40), Quaternion.Euler(0, -6, -20)),
            new ArmPose("reach-across-body", new Vector3(.24f, 1.10f, .38f), new Vector3(.30f, .80f, .07f),
                Quaternion.Euler(0, 25, 0), Ahead),
            ArmPose.Mirrored("hands-on-hips", new Vector3(-.21f, .96f, 0), Quaternion.Euler(0, 0, 90)),
            ArmPose.Mirrored("hands-in-front", new Vector3(-.05f, 1.1f, .45f), Ahead),
            ArmPose.Mirrored("arms-crossed-wide", new Vector3(.28f, 1.0f, .30f), Ahead),
            ArmPose.Mirrored("arms-crossed-close", new Vector3(.2f, 1.15f, .23f), Ahead),
            ArmPose.Mirrored("raised-weapon", new Vector3(-.25f, 1.8f, .4f), Ahead),
        };
    }
}
