using System;
using System.Collections;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Real Lobby.unity Play Mode pictures of the Blender canopy, from the same cameras as the
    // Blender renders (11 under, 12 arrival, 13 aerial), plus the old net canopy for comparison.
    [InitializeOnLoad]
    public static partial class MarinaBlenderArtCapture
    {
        const string Key="MarinaBlenderArtCapture";
        static string Output => Path.GetFullPath(
            SessionState.GetBool(Key + "Practice", false) || SessionState.GetBool(Key + "CombatInput", false)
                ? "Logs/Validation/MarinaCombatPractice" : SessionState.GetBool(Key + "XrPanel", false)
                    ? "Logs/Validation/MarinaXrTutorialPanel" : "Logs/MarinaBlenderArt");
        static bool failed;

        static MarinaBlenderArtCapture(){EditorApplication.playModeStateChanged+=State;}

        [MenuItem("Tools/Deadly Jenga/Lobby/Capture Marina Blender art")]
        public static void Run() => StartCapture(false);
        public static void RunPhysicalReview() => StartCapture(true,physicalReview:true);
        public static void RunShop() => StartCapture(true);
        public static void RunBeachLife() => StartCapture(true,beachLife:true);
        public static void ExportPhysicalMap() => StartCapture(false,exportPhysical:true);
        public static void RunMarinaReview() => StartCapture(true,performers:true,resort:true);
        public static void RunPerformers() => StartCapture(true,performers:true);
        public static void RunCandyResidents() => StartCapture(true,residents:true);
        public static void RunExhibit() => StartCapture(true,exhibit:true);
        public static void RunPracticeChecks() => StartCapture(false,practice:true);
        public static void RunCombatInputChecks() => StartCapture(false,combatInput:true);
        public static void RunTrainingCourse() => StartCapture(false,true);

        public static void RunResortCourt() => StartCapture(true,resort:true);

        public static void RunLessonReview() => StartCapture(false,lessonReview:true);
        public static void RunPaintedIslands() => StartCapture(false,paintedIslands:true);
        public static void RunShore() => StartCapture(false,shore:true);

        static void StartCapture(bool shopOnly,bool courseOnly=false,bool shore=false,bool exhibit=false,bool beachLife=false,bool residents=false,bool performers=false,bool exportPhysical=false,bool resort=false,bool xrTour=false,bool paintedIslands=false,bool physicalReview=false,bool practice=false,bool lessonReview=false,bool combatInput=false,bool xrPanel=false)
        {
            SessionState.SetBool(Key+"LessonReview",lessonReview);
            SessionState.SetBool(Key+"Practice",practice);
            SessionState.SetBool(Key+"CombatInput",combatInput);
            if(combatInput) SetCombatInputPreferences(true);
            SessionState.SetBool(Key+"PhysicalReview",physicalReview);
            SessionState.SetBool(Key+"Islands",paintedIslands);
            SessionState.SetBool(Key+"XrPanel",xrPanel);
            SessionState.SetBool(Key+"XrTour",xrTour); if(xrTour) TourPreferences(true);
            SessionState.SetBool(Key+"Resort",resort);
            SessionState.SetBool(Key+"ExportPhysical",exportPhysical);
            SessionState.SetBool(Key+"Performers",performers);
            SessionState.SetBool(Key+"Residents",residents);
            SessionState.SetBool(Key+"BeachLife",beachLife);
            SessionState.SetBool(Key+"Shore",shore);
            SessionState.SetBool(Key+"Exhibit",exhibit);
            Directory.CreateDirectory(Output);
            SessionState.SetBool(Key+"ShopOnly",shopOnly);
            SessionState.SetBool(Key+"CourseOnly",courseOnly);
            SessionState.SetInt(Key+"Shots",0);
            SessionState.SetBool(Key+"Failed",false);
            File.WriteAllText(Path.Combine(Output,"report.txt"),"Marina studio shop, local plants, canopy and wardrobe, real Lobby.unity Play Mode, desktop only. No headset or network claim.\n");
            if(combatInput) File.WriteAllText(Path.Combine(Output,"report.txt"),
                "Real Marina lobby combat practice and tracked simulated XR input. No stereo headset, Quest performance or network claim.\n");
            if(xrTour) File.WriteAllText(Path.Combine(Output,"report.txt"),"Real Lobby, simulated headset and two controllers.\n");
            SessionState.SetBool(Key+"Legacy",SessionState.GetBool(IslandLobby.LegacyLobbyPreference,false));
            SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void State(PlayModeStateChange state)
        {
            if(!SessionState.GetBool(Key,false))return;
            if(state==PlayModeStateChange.EnteredPlayMode)
            {
                failed=false;Application.logMessageReceived+=OnLog;
                var go=new GameObject("Marina Blender art capture");Object.DontDestroyOnLoad(go);
                go.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if(state==PlayModeStateChange.EnteredEditMode)
            {
                Application.logMessageReceived-=OnLog;SessionState.SetBool(Key,false);
                failed |= SessionState.GetBool(Key+"Failed",false);
                if(SessionState.GetBool(Key+"Legacy",false))SessionState.SetBool(IslandLobby.LegacyLobbyPreference,true);
                else SessionState.EraseBool(IslandLobby.LegacyLobbyPreference);
                int expected=SessionState.GetBool(Key+"ShopOnly",false)?3:10;
                if(SessionState.GetBool(Key+"CourseOnly",false)) expected=2;
                if(SessionState.GetBool(Key+"Residents",false)) expected=6;
                if(SessionState.GetBool(Key+"BeachLife",false)) expected=6;
                if(SessionState.GetBool(Key+"Exhibit",false)) expected=8;
                if(SessionState.GetBool(Key+"Shore",false)) expected=5;
                if(SessionState.GetBool(Key+"Performers",false)) expected=4;
                if(SessionState.GetBool(Key+"Resort",false)) expected=SessionState.GetBool(Key+"Performers",false) ? 22 : 6;
                if(SessionState.GetBool(Key+"ExportPhysical",false)) expected=0;
                if(SessionState.GetBool(Key+"Islands",false)) expected=7;
                if(SessionState.GetBool(Key+"LessonReview",false)) expected=2;
                if(SessionState.GetBool(Key+"PhysicalReview",false)) expected=14;
                if(SessionState.GetBool(Key+"XrTour",false))
                {
                    var stages=new[]{"00-invitation","01-waypoint","01b-edge-arrow","02-Jump","03-Vault","04-Climb","05-burnout","05b-hold-to-burnout","05-finished","06-tablet-guidance"};
                    if (SessionState.GetBool(Key+"XrPanel",false)) stages = stages.Take(3).ToArray();
                    var names=stages.SelectMany(stage=>new[]{"xr-tour-"+stage+".png","xr-detail-"+stage+".png"})
                        .Prepend("xr-tour-00-arrival.png").ToArray();
                    expected=names.Length;
                    var captured=File.ReadLines(Path.Combine(Output,"report.txt")).Where(line=>line.StartsWith("CAPTURE "))
                        .Select(line=>line.Substring(8).Split(';')[0]).ToArray();
                    Check(names.All(name=>captured.Contains(name) && File.Exists(Path.Combine(Output,name))),"Every named XR tour view was captured this run");
                    TourPreferences(false);
                }
                if(SessionState.GetBool(Key+"Practice",false)) expected=0;
                if(SessionState.GetBool(Key+"CombatInput",false))
                {
                    expected=0;
                    SetCombatInputPreferences(false);
                }
                Check(SessionState.GetInt(Key+"Shots",0)==expected, $"Completed all {expected} requested views");
                int exitCode=failed?2:0;
                Log("COMPLETE "+(failed?"FAIL":"PASS"));
                if(SessionState.GetString("DJWarm.id","")!=""){Directory.CreateDirectory("Logs/Warm");File.WriteAllText("Logs/Warm/exit.txt",exitCode.ToString());}
                else if(Application.isBatchMode)EditorApplication.Exit(exitCode);
            }
        }
        static void OnLog(string message,string stack,LogType kind)
        {
            if(message.StartsWith("[Marina]"))Log(message);
            if(kind is LogType.Error or LogType.Exception or LogType.Assert){failed=true;SessionState.SetBool(Key+"Failed",true);Log("ERROR "+message+"\n"+stack);}
        }
        static void Log(string message)=>File.AppendAllText(Path.Combine(Output,"report.txt"),message+"\n");
        static void Check(bool pass,string what){Log((pass?"PASS ":"FAIL ")+what);if(!pass)failed=true;}

        static IEnumerator Guard()
        {
            var run=SessionState.GetBool(Key+"CombatInput",false)?CombatInputChecks():
                SessionState.GetBool(Key+"Practice",false)?PracticeChecks():SessionState.GetBool(Key+"XrTour",false) ? XrTour() : Shots();
            while(true)
            {
                bool next;
                try{next=run.MoveNext();}
                catch(Exception e){failed=true;Log("FAIL "+e);break;}
                if(!next)break;
                yield return run.Current;
            }
            SessionState.SetBool(Key+"Failed",failed);
            EditorApplication.ExitPlaymode();
        }
        static IEnumerator Wait(float seconds){float end=Time.realtimeSinceStartup+seconds;while(Time.realtimeSinceStartup<end)yield return null;}

        static IEnumerator Shots()
        {
            Application.runInBackground=true;AudioListener.volume=0;
            float deadline=Time.realtimeSinceStartup+60;IslandLobby lobby;
            while(!(lobby=Object.FindFirstObjectByType<IslandLobby>())&&Time.realtimeSinceStartup<deadline)yield return null;
            if(!lobby)throw new InvalidOperationException("Lobby did not load");
            yield return Wait(4);
            var marina=lobby.GetComponent<MayhemMarina>();
            Check(marina&&marina.Built,"Marina built");
            Check(marina&&marina.BlenderArt,"Blender art root present");
            if(!marina||!marina.BlenderArt)yield break;
            lobby.SetMenu(false);
            if(SessionState.GetBool(Key+"LessonReview",false))
            {
                var check=ReviewLessons(marina);
                while(check.MoveNext()) yield return check.Current;
                yield break;
            }
            if(SessionState.GetBool(Key+"Islands",false))
            {
                var bake = BakeWeaponLessons();
                while (bake.MoveNext()) yield return bake.Current;
                var cards=marina.GetComponentsInChildren<MeshFilter>().FirstOrDefault(f=>f.name=="Painted candy resort islands");
                Check(cards && cards.sharedMesh.vertexCount>=8 && cards.GetComponent<Renderer>().sharedMaterial.GetTexture("_MainTex"),"Resort paintings share a single textured mesh");
                Check(!marina.GetComponentsInChildren<MeshFilter>().Any(f=>f.name=="Candy island settlements"),"Old Marina settlement geometry removed");
                foreach(var shot in new[]{(120,"lagoon-hotel"),(291,"hill-villas"),(166,"longback-ridge"),(274,"needle-stack"),(335,"split-saddle"),(35,"shell-cay"),(109,"pelican-keys")})
                {
                    var direction=Quaternion.Euler(0,shot.Item1,0)*Vector3.forward;
                    var eye=marina.transform.TransformPoint(direction*26+Vector3.up*2.4f);
                    Capture(eye,eye+direction*100+Vector3.up*4,48,shot.Item2+".png",1440,900);
                }
                yield break;
            }
            if (SessionState.GetBool(Key+"Resort",false))
            {
                var finishes = marina.BlenderArt.parent.Find("Resort stonework and signage");
                Check(finishes && finishes.GetComponentsInChildren<MeshRenderer>().Length == 8, "Eight resort finish batches loaded");
                if (!finishes) yield break;
                Check(finishes.GetComponentsInChildren<Collider>().Length == 0, "Surface finishes have no collision");
                var glass = finishes.Find("Bent cyan neon glass")?.GetComponent<MeshRenderer>();
                Check(glass && glass.sharedMaterial.IsKeywordEnabled("_EMISSION"), "Gable neon emission bound");
                foreach (var key in new[]{"Shell limestone","Honed blue stone","Quarter-sawn teak","Lagoon woven canvas"})
                {
                    var surface = finishes.Find(key)?.GetComponent<MeshRenderer>();
                    Check(surface && surface.sharedMaterial.GetTexture("_BaseMap"), key+" texture bound");
                }
                void View(Vector3 eye,Vector3 target,string name) =>
                    Capture(marina.transform.TransformPoint(eye),marina.transform.TransformPoint(target),49,name,1120,700);
                View(new Vector3(1.7f,5.92f,4.1f),new Vector3(7.65f,6.46f,4.1f),"gable.png");
                View(new Vector3(-6.7f,3.7f,-11.5f),new Vector3(-12,1.62f,-8.2f),"lounge.png");
                View(new Vector3(4,4.8f,-11.6f),new Vector3(0,.84f,-3.5f),"showtime.png");
                View(new Vector3(-6,6.2f,0),new Vector3(-15,1.6f,8),"training-court.png");
                View(new Vector3(-19.8f,2.5f,18),new Vector3(-15.65f,1.65f,18.65f),"jade-carving.png");
                View(new Vector3(-7.9f,2.5f,16.7f),new Vector3(-3.27f,2,19.29f),"gold-carving.png");
                if (!SessionState.GetBool(Key+"Performers",false)) yield break;
                View(new Vector3(-23,3,-28),new Vector3(-17,1.2f,-19),"dock-boards.png");
                View(new Vector3(-24.8f,2.4f,23.5f),new Vector3(-18.8f,1.05f,19.6f),"beach-and-rock.png");
                var shopShell = marina.BlenderArt.parent.Find("Seaside Souvenirs (studio)");
                Check(shopShell && !shopShell.Find("SB Life ring red") && !shopShell.Find("SB Life ring white"), "Shopfront life rings removed");

            }
            if(SessionState.GetBool(Key+"ExportPhysical",false))
            {
                int count=MarinaPhysicalExport.Write(lobby.transform,Path.Combine(Output,"PhysicalMap"));
                Check(count>0,$"Exported {count} physical mesh instances");yield break;
            }
            if(SessionState.GetBool(Key+"Performers",false))
            {
                var roles=new[]{"Cashier","Guitar","Trumpet","Violin","Drifter","Worker","Janitor"};
                var actors=roles.Select(r=>lobby.transform.Find("Marina resident "+r)).ToArray();
                Check(actors.All(a=>a && a.GetComponent<Rigidbody>().isKinematic && a.GetComponent<Collider>()),"Seven solid kinematic performers");
                if(actors.Any(a=>!a))yield break;
                var players=actors.Select(a=>a.GetComponentInChildren<Animation>()).ToArray();
                foreach(var p in players) if(p) Log($"Imported {p.name} carry {p["Carry"]?.length:F3}s, performance {p["Perform"]?.length:F3}s");
                Check(players.All(p=>p && p["Carry"]!=null && p["Perform"]!=null && p["Perform"].length>1.8f),"All seven imported performance and carry clips");
                if(players.Any(p=>!p))yield break;
                bool song=false, resumed=false, mopped=false, rolled=false, drank=false, workerMoved=false;
                int nextPhase=0;
                float[] phases={.12f,.38f,.74f};
                float until=Time.realtimeSinceStartup+62;
                while(Time.realtimeSinceStartup<until)
                {
                    var band=actors[2].GetComponent<AudioSource>();
                    if(!song && band && band.isPlaying && band.clip && (band.clip.name=="MariachiSet" || DeadlyJenga.CandyAudio.MarinaResidentAudio.ExtraBandTracks.Contains(band.clip.name)))
                    {
                        song=true;
                        Check(players.Skip(1).Take(3).All(p=>p.IsPlaying("Perform")),"Three musicians perform together during recording");
                        Check(band.clip.length>14.5f && band.clip.length<15.3f,"Supplied song duration (about 15 s)");
                        CastView(new Vector3(3.3f,2.3f,-2.1f),new Vector3(5,1.65f,-6.45f),"mariachi-performance.png");
                    }
                    if (SessionState.GetBool(Key+"Resort",false) && song && nextPhase==0 &&
                        players[2].IsPlaying("Perform") && players[2]["Perform"].weight>.95f)
                    {
                        // Sample the active imported animation at fixed phases. Synchronous readback
                        // can take longer than a musical beat on a heavily loaded editor.
                        foreach (int index in new[]{1,2,3})
                        {
                            var actor=actors[index];
                            var focus=actor.position+Vector3.up*1.28f;
                            var player=players[index];
                            var state=player["Perform"];
                            float savedTime=state.time;
                            foreach (float phase in phases)
                            {
                                state.normalizedTime=phase;
                                player.Sample();
                                var eye=focus+actor.forward*2.15f+actor.right*(phase<.6f ? .58f : -.78f)+Vector3.up*.14f;
                                Capture(eye,focus,46,roles[index]+"-"+Mathf.RoundToInt(phase*100)+".png",960,600);
                            }
                            state.time=savedTime;
                            player.Sample();
                        }
                        nextPhase=phases.Length;
                    }
                    if(song && players[2].IsPlaying("Carry"))resumed=true;
                    mopped|=players[6].IsPlaying("Perform");rolled|=players[6].IsPlaying("Carry");
                    drank|=players[4].IsPlaying("Accent");workerMoved|=players[5].IsPlaying("Carry");
                    if(resumed && mopped && rolled && drank && workerMoved)break;
                    yield return null;
                }
                Check(song && resumed,"The band regroups, plays, and returns to carrying");
                Check(mopped && rolled && drank && workerMoved,"Janitor travels and mops, drifter raises bottle, employee patrols");
                CastView(new Vector3(13.4f,3.28f,3.55f),new Vector3(15.8f,3.07f,4.12f),"cashier-at-counter.png");
                foreach(int index in new[]{4,6})
                {
                    var actor=actors[index];var at=lobby.transform.InverseTransformPoint(actor.position);
                    var eye=at+lobby.transform.InverseTransformDirection(actor.forward)*(index==4 ? 2.7f : 3.5f)+Vector3.up*(index==4 ? 1.85f : 1.65f);
                    CastView(eye,at+Vector3.up*.82f,roles[index]+".png");
                }
                if (SessionState.GetBool(Key+"Resort",false))
                {
                    var worker=actors[5];
                    Capture(worker.position+worker.forward*2.2f+Vector3.up*1.24f,worker.position+Vector3.up*.79f,44,"worker.png",960,600);
                }
                yield break;
                void CastView(Vector3 eye,Vector3 target,string file) =>
                    Capture(lobby.transform.TransformPoint(eye),lobby.transform.TransformPoint(target),45,file,960,600);
            }
            if (SessionState.GetBool(Key+"Exhibit",false))
            {
                var tour=lobby.GetComponent<MovementTutorial>();
                Check(tour,"Movement tour attached through LobbyStarted");
                if (tour)
                {
                    tour.SendMessage("Begin");
                    tour.SendMessage("Show",4);
                    yield return null;
                    var card=lobby.GetComponentsInChildren<Canvas>(true).FirstOrDefault(c=>c.name=="Movement tutorial");
                    Check(card && card.enabled,"Desktop tour canvas opens");
                    var animation=card ? card.GetComponentsInChildren<UnityEngine.UI.RawImage>().FirstOrDefault(i=>i.name=="Player and training crate") : null;
                    Check(animation && animation.texture && animation.texture.name=="Jump" && animation.uvRect.width==.125f,
                        "Jump card pairs the player atlas with the Space key");
                    if (card)
                    {
                        yield return Wait(.5f);
                        var camera=Services.Session.ActiveCamera;
                        Capture(camera.transform.position,camera.transform.position+camera.transform.forward,
                            camera.fieldOfView,"movement-tour-jump.png",1440,900,card);
                    }
                    tour.SendMessage("Show",1);
                    yield return null;
                    Check(card && card.GetComponentsInChildren<UnityEngine.UI.Text>().Any(t=>t.text=="W"),"Walk card shows the WASD keys");
                    tour.SendMessage("Stop",false);
                    Check(card && !card.enabled,"Dismissing tour hides its canvas");
                }
            }
            if (SessionState.GetBool(Key+"Shore",false))
            {
                var pose = marina.transform;
                Physics.SyncTransforms();
                var floor = lobby.transform.Find("Island floor (sand shape)").GetComponent<MeshCollider>();
                bool Ground(float x,float z,float min,float max) =>
                    floor.Raycast(new Ray(pose.TransformPoint(new Vector3(x,max+.1f,z)),-pose.up),out var hit,max-min+.11f) &&
                    pose.InverseTransformPoint(hit.point).y >= min;
                Check(Ground(-25.8f,9.25f,.2f,.6f) && Ground(-12,17.3f,.2f,.6f) && Ground(10.6f,-4.4f,.2f,.6f),
                    "Three beach ramp landings meet walkable ground");
                Check(Ground(17.5f,5,1.25f,1.8f) && Ground(13,16.1f,1.25f,1.8f),"Beach meets the outside and rear of the shop");
                Check(!Ground(-12,22,-.1f,2) && Ground(-5,22,.05f,2),"West cove opens to water beside its planted headland");
                void View(string name,Vector3 eye,Vector3 aim,float fov) =>
                    Capture(pose.TransformPoint(eye),pose.TransformPoint(aim),fov,name+".png",1680,1050);
                View("Island-reverse",new Vector3(51,51,60),new Vector3(0,2,0),48);
                View("Island-front",new Vector3(-52,45,-59),new Vector3(0,2,0),48);
                View("Canopy-approach",new Vector3(-2,3.4f,-15),new Vector3(1,5,5),55);
                View("Rear-cove",new Vector3(-31,8,32),new Vector3(-9,2,16),57);
                View("Shop-beach",new Vector3(27,5,21),new Vector3(13,2,8),58);
                yield break;
            }
            if (SessionState.GetBool(Key+"CourseOnly",false))
            {
                var pose = marina.transform;
                var course = marina.BlenderArt.parent.Find("Jump Vault Climb");
                Check(course && course.GetComponentsInChildren<MeshRenderer>().Length == 6, "All six crate paint batches loaded in normal Lobby");
                foreach (var word in new[] {"Jump","Vault","Climb"})
                    Check(course && course.Find(word)?.GetComponent<Renderer>()?.sharedMaterial.GetTexture("_BaseMap"), word+" stencil bound");
                Physics.SyncTransforms();
                var floor = lobby.transform.Find("Island floor (sand shape)").GetComponent<MeshCollider>();
                bool Top(float x,float z,float y) =>
                    floor.Raycast(new Ray(pose.TransformPoint(new Vector3(x,y+.3f,z)), -pose.up),out var hit,.5f) &&
                    Mathf.Abs(pose.InverseTransformPoint(hit.point).y-y)<.03f;
                Check(Top(-10.55f,7.6f,1.285f),"Clear run-up on connector landing");
                Check(Top(-12.736f,7.6f,2.255f) && Top(-14.496f,8.275f,4.855f) && Top(-16.965f,7.831f,10.505f),
                    "Jump, vault and climb tops match Blender elevations");
                Check(floor.Raycast(new Ray(pose.TransformPoint(new Vector3(-14.5f,6,7.83f)), -pose.right),out var face,3) &&
                    Mathf.Abs(Vector3.Dot(face.normal,pose.up))<.1f && Climbables.TryGet(face.collider,out var surface) && surface.CanClimb,
                    "Tower presents a climbable vertical face from above green");
                Capture(pose.TransformPoint(new Vector3(-7.75f,3.5f,7.6f)),pose.TransformPoint(new Vector3(-16,5.3f,7.6f)),75,"course-approach.png",1440,900);
                Capture(pose.TransformPoint(new Vector3(-7,12,-1)),pose.TransformPoint(new Vector3(-15,4.5f,8)),55,"course-overview.png",1440,900);
                yield break;
            }
            if(Services.Session?.SurvivorBots!=null){Services.Session.SurvivorBots.AutoFill=false;Services.Session.SurvivorBots.Running=false;Services.Session.SurvivorBots.Clear();}
            var motor=lobby.Survivor();
            if(motor){motor.InputSuspended=true;foreach(var r in motor.GetComponentsInChildren<Renderer>(true))r.enabled=false;}
            Transform net=null;
            foreach(Transform child in marina.transform.Find("Visual � Mayhem Marina"))if(child.name.EndsWith("NetCloth"))net=child;
            Check(net&&!net.gameObject.activeSelf,"Old net canopy hidden");
            yield return Wait(2);
            var m=marina.transform;
            // Blender cameras converted to Unity (x,y,z)=(-x,z,-y); field of view is vertical at 16:9.
            void All(string tag)
            {
                Capture(m.TransformPoint(new Vector3(-3,1.7f,-8)),m.TransformPoint(new Vector3(1,6.5f,6)),64.6f,tag+"-under-the-canopy.png");
                Capture(m.TransformPoint(new Vector3(-2,3.4f,-15)),m.TransformPoint(new Vector3(1,4.5f,4)),49.4f,tag+"-arrival.png");
                Capture(m.TransformPoint(new Vector3(-22,20,-22)),m.TransformPoint(new Vector3(0,6,4)),39.7f,tag+"-aerial.png");
            }
            bool shopOnly=SessionState.GetBool(Key+"ShopOnly",false);
            if (!shopOnly)
            {
                All("unity");
                marina.BlenderArt.gameObject.SetActive(false);
                if(net) net.gameObject.SetActive(true);
                All("old");
                marina.BlenderArt.gameObject.SetActive(true);
                if(net) net.gameObject.SetActive(false);
            }
            var visual = marina.BlenderArt.parent;
            var shop = visual.Find("Seaside Souvenirs (studio)");
            Check(shop && shop.childCount > 0, "Furnished studio shop loaded in normal Lobby");
            if (!shop) yield break;
            var floorRenderer = shop.Find("SS Floor planks")?.GetComponent<Renderer>();
            Check(floorRenderer && floorRenderer.sharedMaterial.GetTexture("_BaseMap")
                && floorRenderer.sharedMaterial.GetTexture("_MetallicGlossMap"), "Baked oak and finish maps are bound");
            Check(shop.Find("SS Carrara marble") && shop.Find("SS Wallpaper stripes"), "Marble and damask meshes present");
            var probe = shop.GetComponentInChildren<ReflectionProbe>();
            Check(probe && probe.mode == UnityEngine.Rendering.ReflectionProbeMode.Custom &&
                probe.customBakedTexture is Cubemap cube && cube.mipmapCount > 1, "Shop interior uses filtered baked HDR reflections");
            Check(floorRenderer && floorRenderer.sharedMaterial.IsKeywordEnabled("_CLEARCOAT") &&
                floorRenderer.sharedMaterial.GetFloat("_ClearCoatMask") > .4f, "Blender oak lacquer is bound");
            var paper = shop.Find("SS Wallpaper stripes")?.GetComponent<Renderer>();
            Check(paper && paper.sharedMaterial.GetTexture("_MetallicGlossMap"), "Damask metallic thread mask bound");
            Check(Array.FindAll(visual.GetComponentsInChildren<Light>(), l => l.type == LightType.Spot &&
                l.name.Contains("Display spot")).Length == 4, "Four authored shelf lights present");
            var leaves = System.Array.Find(visual.GetComponentsInChildren<Renderer>(),
                r => r.sharedMaterial && r.sharedMaterial.name == "LB Leaf");
            Check(leaves && leaves.sharedMaterial.GetTexture("_BaseMap"), "Local plants use baked Blender foliage");
            var track = visual.GetComponentInChildren<MarinaPodTrack>();
            Check(track && track.transform.childCount == 28, "All 28 live suit pods present");
            if (track && track.transform.childCount > 0)
            {
                var pod = track.transform.GetChild(0);
                var previous = pod.localPosition;
                yield return Wait(.6f);
                Check(Vector3.Distance(previous,pod.localPosition) > .01f, "Suit vault advances during Play Mode");
            }
            var collision = lobby.transform.Find("Island floor (sand shape)").GetComponent<MeshCollider>();
            bool Hit(Vector3 at, Vector3 dir, float distance) => collision.Raycast(
                new Ray(m.TransformPoint(at),m.TransformDirection(dir)),out _,distance);
            Check(!Hit(new Vector3(6.8f,3f,4.1f),Vector3.right,2.8f), "Shop doorway open through the former glass line");
            foreach (float end in new[] {-1.65f,9.85f})
                Check(!Hit(new Vector3(7.02f,4.5f,end),Vector3.right,.66f),"Shop-side pillar clearance at z="+end);
            Check(visual.GetComponentsInChildren<Renderer>().Any(r => r.sharedMaterial &&
                r.sharedMaterial.name == "Bent cyan neon glass" && r.sharedMaterial.IsKeywordEnabled("_EMISSION")),
                "Gable signs share the cyan neon tube batch");
            var rail=visual.GetComponentsInChildren<DeadlyJenga.CandyPlayers.CandyPlayerRig>()
                .Where(r=>r.name=="Hanging display avatar").ToArray();
            var paint=new MaterialPropertyBlock();
            Color BodyTint(DeadlyJenga.CandyPlayers.CandyPlayerRig rig)
            {
                rig.bodyRenderer.GetPropertyBlock(paint,0);
                if (paint.isEmpty) rig.bodyRenderer.GetPropertyBlock(paint);
                return paint.HasColor("_BaseColor") ? paint.GetColor("_BaseColor") :
                    rig.bodyRenderer.sharedMaterial.GetColor("_BaseColor");
            }
            Check(rail.Length>=10 && rail.Select(BodyTint).Distinct().Count()>=6,
                "Indoor and outdoor rails show live avatars in at least six distinct candy colors");
            var demo=new DeadlyJenga.Modes.ModeSimulation(MatchSetup.DefaultModeRules(GameModeKind.Demo,null));
            var one=demo.Register("guest",Color.cyan,false,true);
            var two=demo.Register("bot",Color.magenta,true,false);
            Check(one.frame.team==-1 && two.frame.team==-1 && one.frame.color!=two.frame.color,
                "Fresh Demo rules preserve individual colors and assign neither participant a team");
            Check(visual.Find("Painted candy resort islands")?.GetComponent<MeshFilter>()?.sharedMesh,
                "Candy resort horizon loaded in Marina");
            var boards=visual.GetComponentsInChildren<TextMesh>().Where(label=>label.text==MayhemMarina.ComingSoonTitle).ToArray();
            Check(boards.Length==2 && Vector3.Dot(boards[0].transform.forward,boards[1].transform.forward)<-.85f,
                "Folding stand reads COMING SOON on both sides");
            Check(Hit(new Vector3(8.7f,2.5f,4.1f),Vector3.down,1), "Shop entrance has walkable floor");
            Check(Hit(new Vector3(14f,2.1f,4.1f),Vector3.right,2), "Checkout counter aligns with collision");
            // Same 36 mm horizontal sensor and 16:10 frame as the Blender realism pass.
            void ShopView(Vector3 eye,Vector3 target,float lens,string file)
            {
                float fov=Camera.HorizontalToVerticalFieldOfView(2*Mathf.Atan(18/lens)*Mathf.Rad2Deg,1.6f);
                Capture(m.TransformPoint(eye),m.TransformPoint(target),fov,file,1440,900);
            }
            ShopView(new Vector3(2.35f,3.51f,6.1f), new Vector3(7.95f,4.16f,3.8f),20,"studio-storefront.png");
            ShopView(new Vector3(8.35f,3.46f,4.1f), new Vector3(15.35f,3.11f,4.1f),16,"studio-interior.png");
            ShopView(new Vector3(12.75f,3.46f,3.7f), new Vector3(16.75f,3.06f,4.1f),18,"studio-checkout.png");
            if (SessionState.GetBool(Key+"PhysicalReview",false))
            {
                Check(shop.GetComponentsInChildren<MeshRenderer>().Count(r=>r.transform.parent==shop)==37,"All 37 direct studio shell and interior mesh batches");
                var plinth = GameObject.Find("Live map plinth");
                var timber = plinth ? plinth.GetComponent<MeshRenderer>().sharedMaterial : null;
                Check(timber && timber.GetTexture("_BaseMap")?.name == "CoastalDeck" &&
                    timber.GetTexture("_BumpMap") && plinth.GetComponent<MeshFilter>().sharedMesh.HasVertexAttribute(
                        UnityEngine.Rendering.VertexAttribute.Tangent), "Live hologram table uses scanned timber and relief");
                var parts=visual.GetComponentsInChildren<MeshFilter>();
                var finishes=parts.Select(p=>p.GetComponent<Renderer>()?.sharedMaterial).Where(m=>m).Distinct().ToArray();
                Check(finishes.Count(m=>m.name.EndsWith("Paint") && m.GetTexture("_BaseMap") && m.GetTexture("_BaseMap").name.StartsWith("Physical"))==6,"Six authored chipped pigment swatches");
                Check(finishes.Any(m=>m.name=="Marina Brass" && m.IsKeywordEnabled("_METALLICSPECGLOSSMAP")),"Baked metal finish on brass");
                foreach(var name in new[]{"Rock","Sand"})
                {
                    var part=parts.SingleOrDefault(f=>f.sharedMesh && f.sharedMesh.name=="Sculpted shore "+name);
                    Check(part && !part.GetComponent<Collider>() && part.sharedMesh!=collision.sharedMesh,
                        "Blender "+name+" relief replaces only the render mesh");
                }
                foreach(var finish in new[]{"Rock","Stone","Wood","DarkWood","CarvedWood"})
                {
                    var mat=parts.Select(f=>f.GetComponent<Renderer>()?.sharedMaterial).FirstOrDefault(x=>x && x.name=="Marina "+finish);
                    Check(mat && mat.IsKeywordEnabled("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A") && mat.GetTexture("_BumpMap"),
                        finish+" scan, microrelief and roughness bound");
                }
                Check(parts.Any(p=>p.sharedMesh && p.sharedMesh.name=="Sculpted shore Sand" &&
                    p.GetComponent<Renderer>().sharedMaterial.GetTexture("_ShoreDetail")),"Sand scanned slope and roughness bound");
                Check(!visual.Find("Carving inlay and tool marks") && marina.TikiPoses.Count == 3,
                    "Live tiki paint uses the carved surfaces without the old world-space trim");
                Check(visual.Find("Terminal cabinet finishes")?.childCount>0 && visual.Find("Resort stonework and signage")?.childCount==8,
                    "Cabinet and resort finish batches active");
                ShopView(new(-24.9f,2.25f,-25.5f),new(-18.6f,1.32f,-25.5f),27,"physical-dock.png");
                ShopView(new(-28.2f,1.14f,14.2f),new(-17.4f,1.1f,20.3f),30,"physical-strand.png");
                ShopView(new(-24.8f,1.05f,23.5f),new(-22.1f,1.06f,20.7f),37,"physical-reef.png");
                ShopView(new(-6.9f,3.18f,-1.9f),new(5.5f,6,7.9f),25,"physical-canopy.png");
                ShopView(new(-18.2352f,2.3338f,18.4367f),new(-15.2557f,2.1769f,18.7498f),17,"physical-carving.png");
                ShopView(new(1.45f,3.45f,.9f),new(1.0237f,3.4559f,3.8695f),28,"physical-terminals.png");
                ShopView(new(1.7f,5.92f,4.1f),new(4.6877f,6.1912f,4.1f),24,"physical-gable.png");
                ShopView(new(-6.7f,3.7f,-11.5f),new(-9.1161f,2.7518f,-9.9956f),30,"physical-lounge.png");
                ShopView(new(4,4.8f,-11.6f),new(2.7834f,3.5956f,-9.1364f),32,"physical-showtime.png");
                ShopView(new(-6,6.2f,0),new(-8.0946f,5.1294f,1.8619f),27,"physical-course.png");
                ShopView(new(-3.8f,2.5f,-1.35f),new(3.2f,1.95f,3.7f),32,"physical-tile.png");
            }
            if (SessionState.GetBool(Key+"Residents",false))
            {
                ShopView(new Vector3(12.4f,3.3f,2.9f),new Vector3(12.1f,3.17f,-1.29f),19,"live-wardrobe-wall.png");
                var direction=Quaternion.Euler(0,36,0)*Vector3.forward;
                ShopView(direction*25+Vector3.up*4,direction*138+Vector3.up*5,70,"resort-shoreline.png");
                direction=Quaternion.Euler(0,153,0)*Vector3.forward;
                ShopView(direction*30+Vector3.up*5,direction*219+Vector3.up*8,85,"candy-palace.png");
                foreach (var rig in rail)
                {
                    foreach(var renderer in rig.GetComponentsInChildren<MeshRenderer>())
                    {
                        if(renderer.sharedMaterial?.name!="Hard candy hair")continue;
                        renderer.GetPropertyBlock(paint);
                        Check(paint.HasColor("_BaseColor"),"Live hair has a per-display candy shade");
                    }
                }
            }
            if (SessionState.GetBool(Key+"BeachLife",false))
            {
                var animals=lobby.GetComponentsInChildren<IWildlifeActor>();
                Check(animals.All(a=>Mathf.Abs(((Component)a).transform.Find("Visual").localScale.x-.91f)<.001f),
                    "Marina wildlife uses the enlarged bodies");
                foreach(var animal in animals)
                    Check(DeadlyJenga.CandyAudio.CandyWildlifeAudio.Cue(animal.Species).variants.All(c=>c && c.samples>0),
                        animal.Species+" has a playable spatial call");
                foreach(DeadlyJenga.CandyAudio.CandyWildlifeAudio.BeachCall call in Enum.GetValues(typeof(DeadlyJenga.CandyAudio.CandyWildlifeAudio.BeachCall)))
                    Check(DeadlyJenga.CandyAudio.CandyWildlifeAudio.BeachCue(call).variants.All(c=>c && c.samples>0),
                        call+" recordings loaded");
                Check(animals.Select(a=>a.Species).Distinct().Count()==12,"Twelve original beach species are active");
                Check(lobby.transform.Find("Marina panda clearing/Dumpling"),"Dumpling at the beach");
                var boat=lobby.transform.Find("Moored Benchy")?.GetComponent<Rigidbody>();
                Check(boat && boat.isKinematic && boat.GetComponent<DeadlyJenga.CastlePrototype.MarinaBoat>() && boat.GetComponentsInChildren<Collider>().Length>=10 && boat.GetComponentInChildren<MeshRenderer>() &&
                    !lobby.transform.Find("Marina jet ski 1") && !lobby.transform.Find("Marina jet ski 2"),"Benchy hull, fitted collision and buoyant berth replace both jet skis");
                if(boat)
                {
                    float low=boat.position.y,high=low;
                    float until=Time.time+2;
                    while(Time.time<until){low=Mathf.Min(low,boat.position.y);high=Mathf.Max(high,boat.position.y);yield return null;}
                    Check(high-low>.012f && Vector3.Distance(m.InverseTransformPoint(boat.position),DeadlyJenga.CastlePrototype.MarinaDockActivities.Berth)<.4f,"Boat heaves within its mooring");
                }
                var sea=visual.Find("Marina ocean wildlife");
                Check(sea && sea.GetComponentsInChildren<Transform>(true).Count(t=>t.name.StartsWith("Seagull "))>=8 &&
                    sea.Find("Dolphin") && sea.Find("Humpback whale"),"Marina ocean has gulls, dolphins and the humpback");
                ShopView(new Vector3(-29.5f,4.1f,19.4f),new Vector3(-19.4f,1.55f,15.3f),23,"beach-carvings.png");
                var panda=lobby.transform.Find("Marina panda clearing/Dumpling");
                if(panda)
                {
                    var bones=panda.GetComponentInChildren<SkinnedMeshRenderer>().bones;
                    var head=Array.Find(bones,bone=>bone && bone.name=="Head");
                    var target=panda.position+Vector3.up*.9f;
                    var forward=head ? Vector3.ProjectOnPlane(head.position-panda.position,Vector3.up).normalized : Vector3.back;
                    var eye=target+Quaternion.Euler(0,30,0)*forward*4.5f+Vector3.up*.65f;
                    Capture(eye,target,45,"beach-panda.png",1440,900);
                }
                ShopView(new Vector3(-26.7f,3.1f,-31.8f),new Vector3(-20.8f,.9f,-26.8f),22,"moored-launch.png");
                if(sea)
                {
                    var dolphin=sea.Find("Dolphin");var whale=sea.Find("Humpback whale");
                    bool leapt=false,breached=false;
                    float end=Time.time+65;
                    while(dolphin && whale && Time.time<end && !(leapt && breached))
                    {
                        leapt |= dolphin.gameObject.activeInHierarchy && dolphin.localPosition.y>1;
                        breached |= whale.gameObject.activeInHierarchy && whale.localPosition.y>1;
                        yield return null;
                    }
                    Check(leapt && breached,"Observed dolphin leap and humpback breach above the Marina water");
                }
            }
            if (SessionState.GetBool(Key+"Exhibit",false))
            {
                ShopView(new Vector3(.15f,3.63f,4.1f),new Vector3(7.67f,4.0f,4.1f),22,"gift-shop-sign.png");
                ShopView(new Vector3(-4,10,-9),new Vector3(7.9f,6.9f,4.2f),23,"exhibit-roof.png");
                ShopView(new Vector3(2.55f,3.45f,3.75f),new Vector3(7.25f,3.05f,2.6f),19,"exhibit-mirror.png");
                ShopView(new Vector3(12.3f,3.46f,5.1f),new Vector3(12.8f,3.0f,10.1f),19,"exhibit-vault.png");
            }
            if (!shopOnly)
                Capture(m.TransformPoint(new Vector3(-15,3.1f,14)),m.TransformPoint(new Vector3(-17.5f,5,20.5f)),60,"studio-palms.png");
            var controller = motor ? motor.GetComponent<CharacterController>() : null;
            if (controller)
            {
                lobby.Player.Place(m.TransformPoint(new Vector3(6.5f,1.97f,4.1f)), m.rotation);
                Physics.SyncTransforms();
                for (int i=0;i<30;i++)
                    controller.Move(m.TransformDirection(new Vector3(.1f,-.018f,0)));
                var reached = m.InverseTransformPoint(controller.transform.position);
                Check(reached.x > 9.1f && reached.y > 1.6f, "Survivor controller crosses storefront threshold onto shop floor");
            }
            else Check(false,"Survivor controller available for entrance walk");
            var view = lobby.View();
            lobby.Player.Place(view.WardrobePosition,m.rotation * MayhemMarina.StyleScreenFacing);
            view.SetWardrobeOpen(true);
            yield return null;
            Check(view.WardrobeOpen, "Wardrobe opens at its existing interaction point");
            view.SetWardrobeOpen(false);
            yield return null;
            Check(!view.WardrobeOpen, "Wardrobe closes and returns to lobby");

        }

        static void Capture(Vector3 eye,Vector3 target,float fov,string filename,int w=3840,int h=2160,Canvas overlay=null)
        {
            var go=new GameObject("Marina review camera");var camera=go.AddComponent<Camera>();
            camera.enabled=false;camera.clearFlags=CameraClearFlags.Skybox;camera.fieldOfView=fov;
            camera.nearClipPlane=.08f;camera.farClipPlane=900;camera.allowHDR=true;
            camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            var urp=camera.GetUniversalAdditionalCameraData();urp.renderPostProcessing=true;urp.requiresDepthTexture=true;urp.allowXRRendering=false;
            var rt=new RenderTexture(w,h,24);camera.targetTexture=rt;var old=RenderTexture.active;
            try
            {
                if (overlay)
                {
                    overlay.renderMode=RenderMode.ScreenSpaceCamera;
                    overlay.worldCamera=camera;
                    overlay.planeDistance=.35f;
                    Canvas.ForceUpdateCanvases();
                }
                camera.Render();RenderTexture.active=rt;
                var image=new Texture2D(w,h,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,w,h),0,0);image.Apply();
                File.WriteAllBytes(Path.Combine(Output,filename),image.EncodeToPNG());Object.Destroy(image);
                SessionState.SetInt(Key+"Shots",SessionState.GetInt(Key+"Shots",0)+1);
                Log($"CAPTURE {filename}; eye={eye}; target={target}; FOV={fov}");
            }
            finally
            {
                if (overlay) { overlay.worldCamera=null; overlay.renderMode=RenderMode.ScreenSpaceOverlay; }
                RenderTexture.active=old;rt.Release();Object.Destroy(rt);Object.Destroy(go);
            }
        }
    }
}
