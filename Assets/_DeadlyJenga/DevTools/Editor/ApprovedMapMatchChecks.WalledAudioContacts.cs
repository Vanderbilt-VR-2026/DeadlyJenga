using System.Collections;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        static IEnumerator MeasureWalledAudioContacts(CastlePlaySession session, string scope)
        {
            bool suppress = scope == "mixed-walled-audio-contacts-off";
            bool near = scope == "mixed-walled-audio-contacts-near";
            var audio = CandyAudioWorld.Instance;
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
                if (sampled == blocks.Count && (!near || audio && audio.WalledAudioBubbleReady)) break;
                yield return new WaitForSecondsRealtime(.25f);
            } while (Time.realtimeSinceStartup < deadline);

            Note($"WALLED AUDIO CONTACT LISTENERS suppressed={suppress} near={near} blocks={blocks.Count} " +
                 $"poseSamplers={sampled} collisionListeners={listeners}");
            if (!Check(blocks.Count == 4183 && sampled == blocks.Count && listeners == (suppress || near ? 0 : blocks.Count),
                "all original audio pose samplers are active and collision-listener registration matches the requested arm"))
                yield break;

            if (near)
            {
                Note($"WALLED AUDIO BUBBLE before {audio?.WalledAudioBubbleDiagnostics}");
                if (!Check(audio && audio.WalledAudioBubbleReady && audio.WalledAudioBubbleIsNear &&
                    audio.WalledAudioBubbleAttached > 0 &&
                    audio.WalledAudioBubbleAttached < blocks.Count, "near relay arm starts with a strict subset of live block listeners"))
                    yield break;
            }

            yield return MeasureMixedDisasterPerf(session, "mode-walled-castle", MapDisasterTier.Low);
            if (near) Note($"WALLED AUDIO BUBBLE after {audio?.WalledAudioBubbleDiagnostics}");
        }
    }
}
