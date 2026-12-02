using DeadlyJenga.Core;
using UnityEngine;
namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleSurvivor
    {
        public static bool UnifiedRecoveryEnabled=true;
        static readonly Unity.Profiling.ProfilerMarker RecoveryMarker=new Unity.Profiling.ProfilerMarker("DJ.UnifiedRecovery");
        Collider[] recoveryContacts=new Collider[32];
        CapsuleCollider recoveryCapsule;
        int recoveryFrame=-1;
        void RecoverUnifiedOverlap()
        {
            if(!UnifiedRecoveryEnabled||!TraversalCollision.Unified||recoveryFrame==Time.frameCount)return;
            using var measurement=RecoveryMarker.Auto();
            recoveryFrame=Time.frameCount;
            if(!recoveryCapsule){recoveryCapsule=gameObject.AddComponent<CapsuleCollider>();recoveryCapsule.enabled=false;}
            var localCenter=Capsule.center;
            float radius=Capsule.radius,height=Capsule.height;
            if(!recoveryCapsule.center.Equals(localCenter))recoveryCapsule.center=localCenter;
            if(recoveryCapsule.radius!=radius*.98f)recoveryCapsule.radius=radius*.98f;
            if(recoveryCapsule.height!=height)recoveryCapsule.height=height;
            float half=Mathf.Max(0,height*.5f-radius);
            for(int pass=0;pass<4;pass++)
            {
                var center=transform.TransformPoint(localCenter);
                int count;
                do
                {
                    count=Physics.OverlapCapsuleNonAlloc(center-Vector3.up*half,center+Vector3.up*half,radius,recoveryContacts,1<<Layers.Block,QueryTriggerInteraction.Ignore);
                    if(count<recoveryContacts.Length||recoveryContacts.Length>=256)break;
                    System.Array.Resize(ref recoveryContacts,recoveryContacts.Length*2);
                }while(true);
                bool moved=false;
                for(int i=0;i<count;i++)
                {
                    var hit=recoveryContacts[i];if(!hit||!hit.enabled)continue;
                    var pose=RecoveryContactPose(hit);
                    if(Physics.ComputePenetration(recoveryCapsule,transform.position,transform.rotation,hit,pose.position,pose.rotation,out var direction,out float distance)&&distance>.002f)
                    {Capsule.Move(direction*Mathf.Min(distance+.002f,2));moved=true;}
                }
                if(!moved)break;
            }
        }

        static Pose RecoveryContactPose(Collider hit)
        {
            var colliderTransform=hit.transform;
            var body=hit.attachedRigidbody;
            if(!body)return new Pose(colliderTransform.position,colliderTransform.rotation);
            var bodyPose=new Pose(body.position,body.rotation);
            var root=body.transform;
            if(colliderTransform==root)return bodyPose;
            root.GetPositionAndRotation(out var rootPosition,out var rootRotation);
            colliderTransform.GetPositionAndRotation(out var childPosition,out var childRotation);
            // Preserve the child's scaled world offset when advancing from the rendered body pose to physics.
            var rotationDelta=bodyPose.rotation*Quaternion.Inverse(rootRotation);
            return new Pose(bodyPose.position+rotationDelta*(childPosition-rootPosition),rotationDelta*childRotation);
        }
    }
}
