using System.Collections;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        static IEnumerator MeasureBlockAudioContacts(CastlePlaySession session, string mapId, bool suppress)
        {
            var world = Services.World;
            bool egyptian = mapId == "mode-sphinx-junction";
            if (egyptian && !Check(MatchChoices.MapId == mapId && world is SphinxJunctionMap,
                $"loaded the exact {mapId} audio-attribution map")) yield break;
            var blocks = world.Blocks;
            int expectedBodies = egyptian ? 856 : 4183;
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

            string name = egyptian ? "EGYPTIAN" : "WALLED";
            Note($"{name} AUDIO CONTACT LISTENERS suppressed={suppress} blocks={blocks.Count} " +
                 $"poseSamplers={sampled} collisionListeners={listeners}");
            if (!Check(blocks.Count == expectedBodies && sampled == blocks.Count && listeners == (suppress ? 0 : blocks.Count),
                "all original audio pose samplers are active and collision-listener registration matches the requested arm"))
                yield break;

            if (egyptian)
            {
                var inventory = new MixedBodyProfile(world);
                inventory.ReportInventory(mapId);
                if (!Check(inventory.OwnedShapes == 8787 && inventory.LargestCompound == 2206,
                    "Egyptian full compound collider roster present before timing")) yield break;
            }

            yield return MeasureMixedDisasterPerf(session, mapId, MapDisasterTier.Low);
        }
    }
}
