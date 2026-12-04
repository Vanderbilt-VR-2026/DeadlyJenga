using DeadlyJenga.Core;
using UnityEngine;
using P=DeadlyJenga.CastlePrototype.CastleLanProtocol;

namespace DeadlyJenga.CastlePrototype
{
    // Marina lobby water rule: wading in the shallows is fine. Once the survivor's head stays
    // under the ocean, they drown (Eliminate, which plays the normal death), then come back on dry land
    // near where they went in, with the arrival beam. Presentation draws the underwater
    // filter, the death and the beam from the camera depth and these events.
    public sealed partial class IslandLobby
    {
        const float DrownEyeDepth=.25f;        // eye this far below the surface counts as under
        const float DrownHoldSeconds=.6f;      // long enough for the underwater filter to show
        const float DrownRespawnSeconds=1.8f;  // time spent dead before coming back
        const float DrownFailsafeDepth=12;     // feet this deep drown at once

        bool marinaDrowning;
        float marinaUnderwaterFor,marinaRespawnAt;
        bool marinaHasDryFeet;
        Vector3 marinaLastDryFeet;

        // Returns true while a drowning is in progress, so the old instant recovery stays off.
        bool TickMarinaDrowning(Vector3 feet)
        {
            if (marinaDrowning)
            {
                if (Time.unscaledTime >= marinaRespawnAt) FinishMarinaDrowning();
                return marinaDrowning;
            }
            float water=WaterHeight(feet);
            bool grounded=Player.gameObject.GetComponent<IMovementState>()?.Grounded==true;
            if (grounded && feet.y > water+.05f)
            {
                marinaLastDryFeet=feet;
                marinaHasDryFeet=true;
            }
            var eye=Player.ViewCamera ? Player.ViewCamera.transform.position : feet+Vector3.up*1.6f;
            bool headUnder=eye.y < WaterHeight(eye)-DrownEyeDepth;
            marinaUnderwaterFor=headUnder ? marinaUnderwaterFor+Time.unscaledDeltaTime : 0;
            if (marinaUnderwaterFor < DrownHoldSeconds && feet.y > water-DrownFailsafeDepth) return false;
            BeginMarinaDrowning();
            return true;
        }

        void BeginMarinaDrowning()
        {
            marinaDrowning=true;
            marinaUnderwaterFor=0;
            marinaRespawnAt=Time.unscaledTime+DrownRespawnSeconds;
            SetMenu(MenuOpen);
            Player.gameObject.GetComponent<IDamageable>()?.Eliminate(gameObject);
        }

        void FinishMarinaDrowning()
        {
            if (!TryMarinaShorePose(out var pose) && !TryMarinaRecoveryPose(out pose))
            {
                marinaRespawnAt=Time.unscaledTime+.25f;
                return;
            }
            Player.Place(pose.position,pose.rotation);   // Place also revives the survivor
            marinaDrowning=false;
            SetMenu(MenuOpen);
            GameEvents.RaiseEmoted(Player.gameObject,"PlayerArrival");
        }

        // A dry, clear spot a little inland of the last place the survivor stood on land.
        bool TryMarinaShorePose(out P.Pose pose)
        {
            pose=default;
            if (!marinaHasDryFeet)
            {
                if (Debug.isDebugBuild) Debug.Log("Marina shore respawn: no dry footing was recorded.");
                return false;
            }
            MarinaEnvelope(out float radius,out float height,out var center,out float bottom);
            if (!MarinaFinite(center)||!float.IsFinite(radius)||!float.IsFinite(height)) return false;
            var inland=Vector3.ProjectOnPlane(Center-marinaLastDryFeet,Vector3.up);
            if (inland.sqrMagnitude < .01f) inland=Vector3.ProjectOnPlane(transform.forward,Vector3.up);
            inland.Normalize();
            var side=Vector3.Cross(Vector3.up,inland);
            var rotation=Quaternion.LookRotation(inland,Vector3.up);
            Physics.SyncTransforms();
            float[] steps={1.2f,2.2f,.4f,3.5f,5f,7f};
            float[] sides={0,1,-1,2,-2};
            int missed=0,unsafeGround=0,blocked=0;string blockedBy="";
            foreach (float step in steps)
            foreach (float across in sides)
            {
                var at=marinaLastDryFeet+inland*step+side*across;
                if (!Physics.Raycast(at+Vector3.up*1.5f,Vector3.down,out var hit,3.5f,~0,QueryTriggerInteraction.Ignore)) {missed++;continue;}
                if (hit.rigidbody && !hit.rigidbody.isKinematic || hit.collider.transform.IsChildOf(Player.transform) ||
                    hit.normal.y < .85f || hit.point.y <= WaterHeight(hit.point)+.05f) {unsafeGround++;continue;}
                // A little above the sand so a sloped beach does not count as blocking the body.
                var feet=hit.point+Vector3.up*(.2f-bottom);
                if (CheckMarinaCapsule(feet,rotation,radius,height,center,Player.gameObject,true,out var reason) != MarinaSpawnResult.Accepted)
                {blocked++;blockedBy=reason;continue;}
                pose=new P.Pose(feet,rotation);
                return true;
            }
            if (Debug.isDebugBuild)
                Debug.Log($"Marina shore respawn found no spot near {marinaLastDryFeet}: missed={missed} unsafe={unsafeGround} blocked={blocked} {blockedBy}");
            return false;
        }
    }
}
