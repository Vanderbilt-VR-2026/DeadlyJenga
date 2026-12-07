using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleDebris
    {
        sealed partial class WalledActivation
        {
            const float BudgetRetirementActorHorizon = 18f;
            readonly RaycastHit[] looseSupportHits = new RaycastHit[20];
            readonly bool budgetFarContacts;
            int budgetSharedAdoptions, budgetSharedPeerOverlaps, budgetPeakSharedPeers, budgetSharedNativeRejected;
            int budgetLooseSinkOverlaps, budgetLooseSinkSweepHits, budgetSinkHorizonVetoes;
            string budgetFirstLoose = "", budgetFirstLooseRejection = "";

            public bool BudgetFarContactsWitnessed => budgetFarContacts && budgetPeakSharedPeers > 1 &&
                budgetLooseSinkOverlaps + budgetLooseSinkSweepHits > 0;

            string BudgetFarContactEvidence() => budgetFarContacts ?
                $"farContactPolicy=on sharedAdoptions={budgetSharedAdoptions} sharedPeerOverlaps={budgetSharedPeerOverlaps} " +
                $"maxSharedPeers={budgetPeakSharedPeers} sharedRejects={budgetSharedNativeRejected} " +
                $"looseSinkOverlaps={budgetLooseSinkOverlaps} looseSinkSweepHits={budgetLooseSinkSweepHits} " +
                $"sinkHorizonVetoes={budgetSinkHorizonVetoes} firstLoose=[{budgetFirstLoose}] " +
                $"firstLooseRejection=[{budgetFirstLooseRejection}]" : "farContactPolicy=off";

            static float HorizontalDistanceSquared(Bounds area, Vector3 point)
            {
                float dx = Mathf.Max(0, Mathf.Max(area.min.x - point.x, point.x - area.max.x));
                float dz = Mathf.Max(0, Mathf.Max(area.min.z - point.z, point.z - area.max.z));
                return dx * dx + dz * dz;
            }

            bool BeyondBudgetActorHorizon(Bounds forecast)
            {
                var camera = Services.Session?.ActiveCamera;
                if (!camera || TouchesForeground(forecast)) return false;
                const float limit = BudgetRetirementActorHorizon * BudgetRetirementActorHorizon;
                if (HorizontalDistanceSquared(forecast, camera.transform.position) <= limit) return false;
                foreach (var mover in Tracked.Movers)
                    if (mover is Component actor && actor && actor.gameObject.activeInHierarchy &&
                        HorizontalDistanceSquared(forecast, actor.transform.position) <= limit)
                        return false;
                return true;
            }

            bool IsVerifiedFarFilteredPeer(Collider target, float dt)
            {
                if (!target || !target.enabled || target.isTrigger || target.excludeLayers.value != ~0 ||
                    target.layerOverridePriority != int.MaxValue) return false;
                var body = target.attachedRigidbody;
                if (!body || !body.isKinematic || !body.gameObject.activeInHierarchy ||
                    !owner.lookup.TryGetValue(body, out var block) || block.shape != target ||
                    block.activation is not { airborne: true } peer) return false;
                var reach = BudgetGuard(peer, body.position, peer.flightVelocity, dt);
                return BeyondBudgetActorHorizon(reach);
            }

            bool TryBudgetAllPeerAdoption(ActivationEntry entry, Pose pose, Bounds reach, float dt)
            {
                if (!BeyondBudgetActorHorizon(reach)) return false;
                var allOthers = CheckBudgetPose(entry, pose, queryBuffer: wideHandoffHits, peerProbeDt: dt);
                if (allOthers.full || allOthers.depth > NativeSeparationLimit || allOthers.verifiedPeers == 0)
                {
                    budgetSharedNativeRejected++;
                    return false;
                }
                // These exact source colliders already participate in no solid native contact.
                // Keep all original hit targets and leave this deliberately overlapping pose uncertified.
                entry.rubbleClearAt = float.NegativeInfinity;
                entry.rubbleLastBlocker = null;
                budgetSharedAdoptions++;
                budgetSharedPeerOverlaps += allOthers.verifiedPeers;
                budgetPeakSharedPeers = Mathf.Max(budgetPeakSharedPeers, allOthers.verifiedPeers);
                return true;
            }

            bool IsFarLooseDuringRetirement(ActivationEntry retiring, Collider target)
            {
                if (!target || target.isTrigger || target.gameObject.layer != Layers.Block) return false;
                var body = target.attachedRigidbody;
                if (!body || !body.gameObject.activeInHierarchy || body.IsSleeping() || body.isKinematic ||
                    !body.useGravity || !body.detectCollisions || body.constraints != RigidbodyConstraints.None ||
                    !owner.lookup.TryGetValue(body, out var block) || block.shape != target || block.visual ||
                    block.activation is not { staged: false, airborne: false } loose ||
                    body.TryGetComponent<Joint>(out _)) return false;
                var speed = body.linearVelocity;
                if ((body.position - block.origin).sqrMagnitude <= .75f ||
                    block.origin.y - body.position.y <= .35f)
                    return RejectLooseRetirement(loose, "not-displaced");
                if (!BeyondBudgetActorHorizon(BudgetGuard(loose, body.position, speed, Time.fixedDeltaTime,
                    body.angularVelocity)))
                    return RejectLooseRetirement(loose, "actor-horizon");

                bool sameNativeSink = block.sinking && block.dynamicSink && block.sand == retiring.rubbleSand &&
                    block.sand && block.sand.enabled && Physics.GetIgnoreCollision(target, block.sand);
                if (!sameNativeSink && (block.sinking || speed.y >= -.6f))
                    return RejectLooseRetirement(loose, "other-sink-or-not-falling");
                if (!sameNativeSink && HasLiveLooseSupport(retiring, block))
                    return RejectLooseRetirement(loose, "native-support");
                if (budgetFirstLoose.Length == 0)
                    budgetFirstLoose = $"original={retiring.index} loose={loose.index}/{target.name} " +
                        $"colliderId={ColliderId(target)} recordedSandId={ColliderId(retiring.rubbleSand)} " +
                        $"nativeSink={sameNativeSink} speed={speed:F2} actorHorizon={BudgetRetirementActorHorizon:F1}m";
                return true;
            }

            bool RejectLooseRetirement(ActivationEntry entry, string reason)
            {
                if (budgetFirstLooseRejection.Length == 0)
                    budgetFirstLooseRejection = $"{entry.index}/{entry.bodyObject.name} " +
                        $"colliderId={ColliderId(entry.block.shape)} reason={reason}";
                return false;
            }

            bool HasLiveLooseSupport(ActivationEntry retiring, Block loose)
            {
                var body = loose.body;
                var center = body.position + body.rotation * loose.shapeCenter;
                float distance = Mathf.Max(.16f, -body.linearVelocity.y * Time.fixedDeltaTime * 2 + .04f);
                int count = ReadBudgetSupportSweep(center, loose.halfSize, Vector3.down, body.rotation,
                    distance, looseSupportHits);
                bool blocked = count == looseSupportHits.Length;
                for (int i = 0; i < count; i++)
                {
                    var shape = looseSupportHits[i].collider;
                    looseSupportHits[i] = default;
                    if (!shape || shape == loose.shape || shape == retiring.block.shape) continue;
                    if (IsBudgetNativeSupport(shape, body)) blocked = true;
                }
                return blocked;
            }
        }
    }
}
