using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyPlayers
{
    internal sealed class CandyEatingPose
    {
        ILobbyCandyRuntime shelf;
        LobbyCandyTake serving;
        float started = float.NegativeInfinity;

        public static CandyEatingPose Track(GameObject actor, CandyEatingPose tracker)
        {
            if (Services.Session is not ILobbyCandyRuntime runtime)
            {
                tracker?.Stop();
                return tracker;
            }
            if (tracker == null) tracker = new CandyEatingPose(actor);
            if (!ReferenceEquals(tracker.shelf, runtime))
            {
                tracker.Stop();
                tracker.shelf = runtime;
                runtime.CandyTaken += tracker.Start;
            }
            return tracker;
        }

        readonly GameObject actor;
        CandyEatingPose(GameObject actor) => this.actor = actor;

        public void Stop()
        {
            if (shelf != null) shelf.CandyTaken -= Start;
            shelf = null;
            started = float.NegativeInfinity;
        }

        void Start(LobbyCandyTake take)
        {
            if (take.Actor != actor) return;
            serving = take;
            started = Time.unscaledTime;
        }

        public bool Apply(ref CandyAvatarFrame frame)
        {
            float age = Time.unscaledTime - started;
            if (age < 0 || age > 1.08f) return false;
            bool left = serving.LeftHand;
            var hand = left ? frame.left : frame.right;
            var forward = frame.headRotation * Vector3.forward;
            var right = frame.headRotation * Vector3.right;
            var mouth = frame.head + forward * (.24f * frame.scale) - Vector3.up * (.16f * frame.scale);
            var biteHand = mouth + right * ((left ? -.075f : .075f) * frame.scale);
            Vector3 shoulder = frame.head + right * ((left ? -.25f : .25f) * frame.scale) - Vector3.up * (.29f * frame.scale);
            Vector3 reach = shoulder + Vector3.ClampMagnitude(serving.Slot.WorldPosition - shoulder, .67f * frame.scale);
            float weight = Mathf.SmoothStep(0, 1, Mathf.Min(age / .16f, (1.08f - age) / .20f));
            float lift = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.18f, .52f, age));
            var point = Vector3.Lerp(reach, biteHand, lift);
            hand.position = Vector3.Lerp(hand.position, point, weight);
            var turn = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(-30, 0, left ? -15 : 15);
            hand.rotation = Quaternion.Slerp(hand.rotation, turn, weight);
            hand.tracked = hand.skeletonTracked = true;
            hand.skeleton = CandyHandSkeleton.Rest(left, Mathf.Lerp(.10f, .54f, lift));
            if (left) frame.left = hand;
            else frame.right = hand;
            return true;
        }
    }
}
