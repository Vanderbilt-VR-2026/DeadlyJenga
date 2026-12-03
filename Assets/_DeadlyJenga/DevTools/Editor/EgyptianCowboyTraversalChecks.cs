using System;
using System.Linq;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.CastlePrototype.Editor;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    static class EgyptianCowboyTraversalChecks
    {
        static EgyptianCowboyTraversalChecks() => SphinxJunctionChecks.Traverse += Run;

        static void Run(SphinxJunctionMap map, Action<bool,string> check)
        {
            var session = Services.Session as CastlePlaySession;
            var motor = session.Survivor();
            bool driven = motor.externallyDriven;
            bool suspended = motor.InputSuspended;
            try
            {
                motor.externallyDriven = true;
                motor.InputSuspended = false;
                var coach=map.Blocks.First(b=>b.name=="Sunset passenger coach 1");
                var outward=Quaternion.LookRotation(Vector3.ProjectOnPlane(coach.transform.right,Vector3.up));
                motor.Teleport(coach.transform.TransformPoint(0,2.31f,0),outward);
                motor.viewCamera.transform.rotation=outward;
                for(int i=0;i<20;i++) motor.Simulate(Vector2.zero,false,.02f);
                bool onCoach=motor.StandingBody==coach;
                for(int i=0;i<53;i++) motor.Simulate(Vector2.up,false,.02f);
                check(onCoach && motor.StandingBody!=coach && coach.transform.InverseTransformPoint(motor.FootPosition).x>1.1f,
                    "Survivor can walk off the coach roof and release its moving support");

                var east = map.transform.TransformDirection(Vector3.right);
                var start = map.transform.TransformPoint(-2,1.90f,-22.7f);
                motor.Teleport(start,Quaternion.LookRotation(east));
                motor.viewCamera.transform.localRotation = Quaternion.identity;
                for (int i=0;i<45;i++) motor.Simulate(Vector2.up,false,.02f);
                check(motor.Grounded && Vector3.Dot(motor.FootPosition-start,east)>1.4f,
                    "Survivor walks under player control along the low causeway");

                // Sample exposed ledges from both sides of the causeway. The normal character
                // queries decide which faces have a clear climb and a capsule-sized vault landing.
                var decks = map.Blocks.Where(b => b.name.StartsWith("Causeway",StringComparison.Ordinal)
                    && !b.name.Contains("pile",StringComparison.OrdinalIgnoreCase)).ToArray();
                bool vaulted=false, climbed=false;
                foreach (var deck in decks)
                {
                    foreach (var col in deck.GetComponentsInChildren<Collider>())
                    {
                        var bounds = col.bounds;
                        if (bounds.size.x<1 || bounds.size.z<1) continue;
                        foreach (var dir in new[]{Vector3.forward,Vector3.back,Vector3.right,Vector3.left})
                        {
                            var extent=Mathf.Abs(dir.z)*bounds.extents.z+Mathf.Abs(dir.x)*bounds.extents.x;
                            var feet=bounds.center-dir*(extent+motor.Capsule.radius+.09f);
                            feet.y=bounds.max.y-.85f;
                            var facing=Quaternion.LookRotation(dir);
                            motor.Teleport(feet,facing);
                            motor.viewCamera.transform.rotation=facing;
                            if(!vaulted && motor.TryFindLedge(out var hit,out _) &&
                               hit.rigidbody==deck && motor.TryStartVault())
                            {
                                for(int i=0;i<65;i++) motor.Simulate(Vector2.zero,false,.02f);
                                vaulted=!motor.Vaulting && motor.Grounded &&
                                    ((IModeActor)motor).StandingBody==deck && motor.FootPosition.y>feet.y+.5f;
                            }
                            if(!climbed)
                            {
                                motor.Teleport(feet,facing);
                                motor.viewCamera.transform.rotation=facing;
                                for(int i=0;i<30;i++)
                                {
                                    motor.Simulate(Vector2.up,false,.02f,true);
                                    if(motor.Climbing && motor.FootPosition.y>feet.y+.1f) { climbed=true;break; }
                                }
                            }
                            if(vaulted && climbed) break;
                        }
                        if(vaulted && climbed) break;
                    }
                    if(vaulted && climbed) break;
                }
                check(vaulted,"Production survivor completes a vault and stands on a causeway ledge");
                check(climbed,"Production survivor grips a causeway face and climbs upward");
            }
            finally
            {
                motor.Teleport(map.SafeSpawnPoint(),Quaternion.identity);
                motor.externallyDriven = driven;
                motor.InputSuspended = suspended;
            }
        }
    }
}
