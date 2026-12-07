using System.Collections;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        static IEnumerator CheckWalledActivationRewind(IWorldQuery world)
        {
            var rewind = Services.Rewind;
            var castle = world as CastleGenerator;
            if (!Check(castle && castle.Debris && rewind != null &&
                Services.Session.Multiplayer == null, "offline Walled Castle with live World rewind"))
                yield break;

            var detection = world.Blocks.Where(body => body).ToDictionary(body => body,
                body => body.collisionDetectionMode);
            if (!Check(castle.EnableWalledProgressiveActivation(), "enable the default-off Walled activation"))
                yield break;

            Rigidbody staged = null;
            float deadline = Time.realtimeSinceStartup + 25;
            while (!staged && Time.realtimeSinceStartup < deadline)
            {
                yield return new WaitForFixedUpdate();
                staged = world.Blocks.FirstOrDefault(castle.Debris.IsWalledActivationStaged);
            }
            if (!Check(staged && staged.isKinematic, "an original real body was natively staged"))
                yield break;

            Vector3 position = staged.position;
            double until = Time.fixedTimeAsDouble + .65;
            while (Time.fixedTimeAsDouble < until && Time.realtimeSinceStartup < deadline)
                yield return new WaitForFixedUpdate();
            if (!Check(Time.fixedTimeAsDouble >= until && rewind.Recorded >= .5f &&
                castle.Debris.IsWalledActivationStaged(staged), "record live timeline samples for that staged body"))
                yield break;

            bool ended = false, restored = false;
            void AtEnd()
            {
                ended = true;
                restored = staged && !staged.isKinematic && staged.IsSleeping() &&
                    staged.collisionDetectionMode == detection[staged] &&
                    (staged.position - position).sqrMagnitude < .0001f;
            }
            GameEvents.RewindEnded += AtEnd;
            try
            {
                if (!Check(rewind.Rewind(.4f) && rewind.Rewinding, "production rewind starts from real staged history"))
                    yield break;

                bool remainedFrozen = true;
                int observations = 0;
                deadline = Time.realtimeSinceStartup + 25;
                while (rewind.Rewinding && Time.realtimeSinceStartup < deadline)
                {
                    remainedFrozen &= world.Blocks.All(body => !body || body.isKinematic);
                    observations++;
                    yield return new WaitForFixedUpdate();
                }

                Check(observations > 1 && remainedFrozen && !rewind.Rewinding,
                    "every live block stays kinematic during rewind playback");
                Check(ended && restored && !castle.Debris.IsWalledActivationStaged(staged),
                    "historical staged pose restores as native asleep, with original collision detection");
            }
            finally
            {
                GameEvents.RewindEnded -= AtEnd;
            }
        }
    }
}
