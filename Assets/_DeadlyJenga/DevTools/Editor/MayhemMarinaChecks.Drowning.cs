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
            void Note(string text,string stack,LogType type){if(text.StartsWith("Marina shore respawn"))File.AppendAllText(Report,"LOG "+text+"\n");}
            Application.logMessageReceived+=Note;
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
                File.AppendAllText(Report,$"DEATH deaths={deaths} eyeDepth={eyeDepthAtDeath:F2} filter={filterAtDeath:F2} feet={motor.transform.position} eye={motor.ViewCamera.transform.position}\n");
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
                GameEvents.Eliminated-=Died;GameEvents.Emoted-=Emoted;Application.logMessageReceived-=Note;
                if(motor){motor.InputDriver=null;motor.externallyDriven=false;}
            }
        }

        static float FlatDistance(Vector3 v)=>new Vector2(v.x,v.z).magnitude;

        // The Marina back beach, copied from MayhemMarina's Coast survey (lobby-local x,z):
        // each row runs from inland sand (x1,z1) out to the reef edge (x2,z2), where the
        // sand dips about 0.8 m under the water and then ends over open ocean.
        static readonly Vector4[] BeachRows =
        {
            new(-3,10.5f, -8.5f,24.8f), new(0,10.5f, -4.4f,26), new(-6,10.5f, -12,19.8f),
            new(4,10.5f, 1,21.4f), new(-9.5f,12, -16.8f,20.9f), new(7.8f,10, 7.2f,18.9f)
        };

        // Walks each beach row from inland to the reef with downward rays and picks the
        // first with dry sand, a shallow wading strip and open water past the edge.
        // Every probe is logged so a failure shows exactly what the rays hit.
        static bool FindBeachRoute(IslandLobby lobby,GameObject body,out Vector3 land,out Vector3 shallow,out Vector3 deep)
        {
            land=shallow=deep=default;
            Physics.SyncTransforms();
            foreach(var row in BeachRows)
            {
                var inner=lobby.transform.TransformPoint(new Vector3(row.x,0,row.y));
                var outer=lobby.transform.TransformPoint(new Vector3(row.z,0,row.w));
                var outward=Vector3.ProjectOnPlane(outer-inner,Vector3.up).normalized;
                float water=lobby.WaterHeight(outer);
                bool haveLand=false,haveShallow=false;
                var log=new System.Text.StringBuilder($"ROW {row} water={water:F2}\n");
                for(float across=.4f;across<=1.001f;across+=.03f)
                {
                    var p=Vector3.Lerp(inner,outer,across);
                    bool hit=Probe(lobby,body,p,water,out var h);
                    log.Append($"  a={across:F2} {Describe(hit,h)}\n");
                    if(!hit||h.normal.y<.8f||h.rigidbody)continue;
                    float y=h.point.y;
                    if(y>water+.1f&&!haveShallow&&
                        !Physics.CheckCapsule(h.point+Vector3.up*.6f,h.point+Vector3.up*1.7f,.35f,~0,QueryTriggerInteraction.Ignore))
                    {land=h.point;haveLand=true;}
                    else if(haveLand&&y<water-.35f&&y>water-1.1f&&!haveShallow){shallow=h.point;haveShallow=true;}
                }
                // Past the reef edge the ocean must be open: no collider near the surface.
                var past=outer+outward*1.5f;
                bool pastHit=Probe(lobby,body,past,water,out var ph);
                bool open=!pastHit||ph.point.y<water-1.5f;
                log.Append($"  past edge {Describe(pastHit,ph)} open={open}\n");
                File.AppendAllText(Report,log.ToString());
                if(haveLand&&haveShallow&&open)
                {
                    deep=outer+outward*5;
                    return true;
                }
            }
            return false;
        }

        static bool Probe(IslandLobby lobby,GameObject body,Vector3 p,float water,out RaycastHit hit)
        {
            var hits=Physics.RaycastAll(new Vector3(p.x,water+5,p.z),Vector3.down,10,~0,QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach(var h in hits)
                if(!h.collider.transform.IsChildOf(body.transform)){hit=h;return true;}
            hit=default;return false;
        }

        static string Describe(bool hit,RaycastHit h)=>!hit?"no hit":
            $"hit '{h.collider.name}' layer={LayerMask.LayerToName(h.collider.gameObject.layer)} y={h.point.y:F2} normalY={h.normal.y:F2}{(h.rigidbody?" rigidbody":"")}";
    }
}
