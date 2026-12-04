using System.Collections;
using System.IO;
using System.Reflection;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Q43: Marina lobby drowning. Walks the real survivor from dry sand into the shallows
    // (no death), then off the beach into deep water (one drowning, one respawn on land).
    public static partial class MayhemMarinaChecks
    {
        public static void RunDrowning()
        {
            File.WriteAllText(Report,"Marina lobby drowning and shore respawn in actual Unity Play Mode.\n");
            SessionState.SetInt(Key+"Preference",SessionState.GetBool(IslandLobby.LegacyLobbyPreference,false)?1:0);
            SessionState.SetBool(Key+"Layout",true);
            SessionState.SetBool(Key+"Drowning",true);
            SelectLayout(false);
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        static IEnumerator RunDrowningScene()
        {
            Application.runInBackground=true;
            float until=Time.realtimeSinceStartup+45;
            while (!IslandLobby.Current&&Time.realtimeSinceStartup<until) yield return null;
            var lobby=IslandLobby.Current;
            Check(lobby&&lobby.Radius>=30&&NetworkActors.Alive(lobby.Player),"Actual Marina lobby and survivor loaded");
            yield return Wait(1);
            lobby.SetMenu(false);
            var motor=lobby.Survivor();
            var body=motor.gameObject;
            var effects=lobby.GetComponent<CandyWaterSandEffects>();
            var underwaterField=typeof(CandyWaterSandEffects).GetField("underwater",BindingFlags.NonPublic|BindingFlags.Instance);
            Check(effects&&underwaterField!=null,"Existing underwater filter is attached to the lobby");

            int deaths=0,arrivals=0;float eyeDepthAtDeath=0,filterAtDeath=0;
            void Died(GameObject who,GameObject source)
            {
                if(who!=body)return;
                deaths++;
                var eye=motor.ViewCamera.transform.position;
                eyeDepthAtDeath=lobby.WaterHeight(eye)-eye.y;
                filterAtDeath=(float)underwaterField.GetValue(effects);
            }
            void Emoted(GameObject who,string cue){if(who==body&&cue=="PlayerArrival")arrivals++;}
            GameEvents.Eliminated+=Died;GameEvents.Emoted+=Emoted;
            try
            {
                Check(FindBeachRoute(lobby,body,out var land,out var shallow,out var deep),"Found a dry sand to shallows to deep water beach route");
                File.AppendAllText(Report,$"ROUTE land={land} shallow={shallow} deep={deep} water={lobby.WaterHeight(shallow)}\n");
                var inward=Vector3.ProjectOnPlane(shallow-land,Vector3.up).normalized;
                motor.Place(land+Vector3.up*.1f,Quaternion.LookRotation(inward));
                yield return Wait(1);

                // 1. Shallow entry: walk in and stand there.
                motor.externallyDriven=true;
                motor.InputDriver=new MarinaWalkDriver{target=shallow};
                float walkEnd=Time.realtimeSinceStartup+6;
                while(Time.realtimeSinceStartup<walkEnd&&FlatDistance(motor.transform.position-shallow)>.4f)
                {lobby.Player.InputSuspended=false;yield return null;}
                bool walkedIn=FlatDistance(motor.transform.position-shallow)<=.6f;
                File.AppendAllText(Report,$"WALK shallow reached={walkedIn} at={motor.transform.position}\n");
                float standEnd=Time.realtimeSinceStartup+2.5f;
                while(Time.realtimeSinceStartup<standEnd){lobby.Player.InputSuspended=false;yield return null;}
                var wading=motor.transform.position;
                Check(walkedIn&&wading.y<lobby.WaterHeight(wading)-.05f,"Survivor walked into the shallows (feet under the surface)");
                Check(deaths==0&&motor.Alive&&FlatDistance(wading-shallow)<1.5f,"Shallow entry: no drowning and no teleport");

                // 2. Deep water: walk off the beach and keep going.
                motor.InputDriver=new MarinaWalkDriver{target=deep};
                float deepEnd=Time.realtimeSinceStartup+10;
                while(Time.realtimeSinceStartup<deepEnd&&deaths==0){lobby.Player.InputSuspended=false;yield return null;}
                motor.InputDriver=null;motor.externallyDriven=false;
                File.AppendAllText(Report,$"DEATH deaths={deaths} eyeDepth={eyeDepthAtDeath:F2} filter={filterAtDeath:F2}\n");
                Check(deaths==1,"Deep water triggers a drowning death");
                Check(eyeDepthAtDeath>=.2f,"The drowning happened with the head under the water");
                Check(filterAtDeath>.05f,"The existing underwater filter was showing before the death");

                // 3. Respawn on land near the entry, with the arrival beam cue.
                float backEnd=Time.realtimeSinceStartup+6;
                while(Time.realtimeSinceStartup<backEnd&&(arrivals==0||!motor.Alive))yield return null;
                yield return Wait(.5f);
                var back=motor.transform.position;
                var oldSpot=lobby.transform.TransformPoint(new Vector3(-10,1.33f,-8));
                File.AppendAllText(Report,$"RESPAWN at={back} arrivals={arrivals} health={motor.Health} fromLand={FlatDistance(back-land):F2} fromOldSpot={FlatDistance(back-oldSpot):F2}\n");
                Check(arrivals==1&&motor.Alive&&motor.Health>=motor.MaxHealth,"One respawn, revived, with the arrival beam cue");
                Check(back.y>lobby.WaterHeight(back)+.05f,"Respawn point is above the water");
                Check(FlatDistance(back-land)<6,"Respawn is on land near where the survivor went in");
                Check(FlatDistance(land-oldSpot)<4||FlatDistance(back-oldSpot)>2,"Respawn is not the old lobby teleport spot");

                // 4. Exactly one death and respawn per drowning.
                yield return Wait(3);
                var settled=motor.transform.position;
                Check(deaths==1&&arrivals==1&&motor.Alive&&settled.y>lobby.WaterHeight(settled),"No repeat drowning or respawn afterwards");
            }
            finally
            {
                GameEvents.Eliminated-=Died;GameEvents.Emoted-=Emoted;
                if(motor){motor.InputDriver=null;motor.externallyDriven=false;}
            }
        }

        static float FlatDistance(Vector3 v)=>new Vector2(v.x,v.z).magnitude;

        // Marches out from the island center until it finds dry sand, then a walkable slope
        // into shallow water, then open deep water.
        static bool FindBeachRoute(IslandLobby lobby,GameObject body,out Vector3 land,out Vector3 shallow,out Vector3 deep)
        {
            land=shallow=deep=default;
            var center=lobby.Center;
            float water=lobby.WaterHeight(center);
            Physics.SyncTransforms();
            for(int angle=0;angle<360;angle+=5)
            {
                var dir=Quaternion.Euler(0,angle,0)*Vector3.forward;
                Vector3 lastDry=default,shallowStart=default;bool haveDry=false,haveShallow=false;float previous=float.NaN;
                for(float r=6;r<48;r+=.25f)
                {
                    var p=center+dir*r;
                    bool hit=Physics.Raycast(new Vector3(p.x,water+6,p.z),Vector3.down,out var h,12,~0,QueryTriggerInteraction.Ignore)&&
                        !h.collider.transform.IsChildOf(body.transform);
                    float y=hit?h.point.y:float.NegativeInfinity;
                    bool walkable=hit&&h.normal.y>.8f&&!h.rigidbody&&(float.IsNaN(previous)||Mathf.Abs(y-previous)<=.3f);
                    previous=y;
                    if(walkable&&y>water+.05f){lastDry=h.point;haveDry=true;haveShallow=false;continue;}
                    if(haveDry&&walkable&&y>water-1.1f)
                    {
                        if(!haveShallow&&y<water-.3f){haveShallow=true;shallowStart=h.point;}
                        continue;
                    }
                    if(haveShallow&&(!hit||y<water-1.5f))
                    {
                        float run=FlatDistance(p-shallowStart);
                        var candidate=lastDry-dir*.8f;
                        bool clear=!Physics.CheckCapsule(candidate+Vector3.up*.6f,candidate+Vector3.up*1.7f,.35f,~0,QueryTriggerInteraction.Ignore);
                        if(run>=.75f&&clear)
                        {
                            land=candidate;
                            shallow=shallowStart+dir*Mathf.Min(.5f,run*.5f);
                            deep=p+dir*4;
                            return true;
                        }
                    }
                    haveDry=haveShallow=false;
                    if(!hit)break;
                }
            }
            return false;
        }
    }
}
