using System.Collections;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        static IEnumerator MeasureWalledAudioContacts(CastlePlaySession session, bool suppress)
        {
            var blocks = Services.World.Blocks;
            int sampled = 0, listeners = 0;
            float deadline = Time.realtimeSinceStartup + 10;
            do
            {
                sampled = listeners = 0;
                foreach (var body in blocks)
                {
                    if (!body) continue;
                    if (body.TryGetComponent<CandyBlockAudioPose>(out _)) sampled++;
                    if (body.TryGetComponent<CandyBlockAudio>(out _)) listeners++;
                }
                if (sampled == blocks.Count) break;
                yield return new WaitForSecondsRealtime(.25f);
            } while (Time.realtimeSinceStartup < deadline);

            Note($"WALLED AUDIO CONTACT LISTENERS suppressed={suppress} blocks={blocks.Count} " +
                 $"poseSamplers={sampled} collisionListeners={listeners}");
            if (!Check(blocks.Count == 4183 && sampled == blocks.Count && listeners == (suppress ? 0 : blocks.Count),
                "all original audio pose samplers are active and collision-listener registration matches the requested arm"))
                yield break;

            yield return MeasureMixedDisasterPerf(session, "mode-walled-castle", MapDisasterTier.Low);
        }
    }
}
