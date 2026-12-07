using System;
using System.IO;
using System.Linq;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype.Editor
{
    public static class SphinxJunctionChecks
    {
        const string Key="SphinxJunctionChecks";
        const string ReferenceOnlyKey = Key + ".ReferenceOnly";
        const string CloseupReferenceKey = Key + ".CloseupReference";
        const string Folder="Logs/Captures/SphinxJunction";
        static SphinxJunctionMap map;
        static Rigidbody engine, rail, chest;
        static JunctionMember pull;
        static Vector3 engineStart,railStart,chestStart,grip;
        static float began;
        static double deadline;
        static int phase;
        static bool failed, passengerCarried, sandEliminated;
        static AudioSource scoreVoice;
        static Rigidbody coach, releasedPier;
        static GameObject bot;
        static Vector3 riderStart;
        static bool passedPortal;
        static void OnEliminated(GameObject who,GameObject source)
        {
            if(who==bot && source==map.gameObject)sandEliminated=true;
        }
        static Vector3[] initial;
        static SandSinkTrace coachSink, pierSink;

        struct SandSinkTrace
        {
            int observations;
            float firstTime, lastTime, slowStartTime, slowStartY, slowLastY;
            bool observedSlowPhase;

            public void Sample(SphinxJunctionMap world, Rigidbody body)
            {
                if (!body || !body.gameObject.activeSelf || !body.isKinematic || !world.IsSinkingInSand(body))
                    return;

                float now = Time.fixedTime;
                if (observations > 0 && now == lastTime) return;
                if (observations == 0) firstTime = now;
                observations++;
                lastTime = now;
                if (now - firstTime < .5f) return;

                float y = body.position.y;
                if (!observedSlowPhase)
                {
                    slowStartTime = now;
                    slowStartY = y;
                    observedSlowPhase = true;
                }
                slowLastY = y;
            }

            public bool ObservedSlowDescent =>
                SlowSeconds >= .3f && SlowDrop >= .06f && SlowDrop <= .5f * SlowSeconds + .04f;

            float SlowSeconds => observedSlowPhase ? lastTime - slowStartTime : 0;
            float SlowDrop => observedSlowPhase ? slowStartY - slowLastY : 0;

            public string Summary =>
                $"samples={observations} slowSeconds={SlowSeconds:F3} slowDrop={SlowDrop:F3}m";
        }
        public static void Run() => Start(false, false);

        public static event Action<SphinxJunctionMap,Action<bool,string>> Traverse;

        public static void RunPhysicsAudit() => Start(false, false, physicsAudit: true);

        public static void RunMatchedReference() => Start(true, false);

        public static void RunCloseupReference() => Start(true, true);

        public static void RunStudioReview() => Start(false, true);

        public static void RunSkyReview() => Start(true, false, true);

        public static void RunSoundscapeReview() => Start(false, false, false, true);

        static void Start(bool referenceOnly, bool closeupReference, bool skyReview = false, bool audioReview = false, bool physicsAudit = false)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(ProjectPath.Report("SphinxJunction.txt"),"Game.unity / Demo / Sphinx Junction\n");
            SessionState.SetBool(Key,true);
            SessionState.SetBool(Key+".AudioReview",audioReview);
            SessionState.SetBool(Key+".PhysicsAudit",physicsAudit);
            SessionState.SetBool(Key+".SkyReview",skyReview);
            SessionState.SetBool(ReferenceOnlyKey, referenceOnly);
            SessionState.SetBool(CloseupReferenceKey, closeupReference);
            SessionState.SetInt(Key+"Exit",2);
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            EditorApplication.EnterPlaymode();
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void SelectMap()
        {
            if(!SessionState.GetBool(Key,false))return;
            MatchChoices.MapId="mode-sphinx-junction"; MatchChoices.ModeId="demo";
            MatchChoices.HandCount=0; MatchChoices.BotTarget=1;
        }
        [InitializeOnLoadMethod]
        static void Register()
        {
            EditorApplication.playModeStateChanged+=state=>{
                if(!SessionState.GetBool(Key,false))return;
                if(state==PlayModeStateChange.EnteredPlayMode)
                {
                    phase=0;failed=false;town58=false;deadline=EditorApplication.timeSinceStartup+900;
                    EditorApplication.update+=Tick;
                }
                if(state==PlayModeStateChange.EnteredEditMode)
                {
                    EditorApplication.update-=Tick;
                    SessionState.EraseBool(Key);
                    SessionState.EraseBool(Key+".AudioReview");
                    SessionState.EraseBool(Key+".SkyReview");
                    SessionState.EraseBool(ReferenceOnlyKey);
                    SessionState.EraseBool(CloseupReferenceKey);
                    int code=SessionState.GetInt(Key+"Exit",2);
                    if(SessionState.GetString("DJWarm.id","")!="")
                    {
                        Directory.CreateDirectory("Logs/Warm");File.WriteAllText("Logs/Warm/exit.txt",code.ToString());
                    }
                    else EditorApplication.delayCall+=()=>EditorApplication.Exit(code);
                }
            };
        }
        static void Tick()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("Map check timed out at phase "+phase);
                if(phase==0)
                {
                    map=Services.World as SphinxJunctionMap;
                    if(!map || map.Blocks.Count==0 || !Services.Session?.Player?.ViewCamera) return;
                    engine=Body("Copper Canyon locomotive");engineStart=engine.position;
                    coach=Body("Sunset passenger coach 1");
                    var rider=Services.Session.Player;
                    rider.Place(coach.transform.TransformPoint(0,.50f,0),coach.rotation);
                    riderStart=rider.transform.position;
                    passengerCarried=false;
                    initial=map.Blocks.Select(b=>b.position).ToArray();
                    var keystone=Body("Plaza paving 0,0");
                    foreach(var other in Physics.OverlapBox(keystone.position,new Vector3(3,.65f,3)))
                        if(!other.isTrigger && !other.transform.IsChildOf(map.transform))
                            Log("External collider beside central keystone: "+other.name+" "+other.bounds);
                    began=Time.fixedTime;phase++;return;
                }
                float elapsed=Time.fixedTime-began;
                if (phase is 32 or 35)
                {
                    coachSink.Sample(map, coach);
                    pierSink.Sample(map, releasedPier);
                }
                if (SessionState.GetBool(Key+".AudioReview",false))
                {
                    if (elapsed < (phase == 1 ? 6 : 1.4f)) return;
                    if (phase == 1)
                    {
                        var music = UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)
                            .Where(source => source.isPlaying && source.clip && source.clip.name == "DuskSwagger").ToArray();
                        scoreVoice = music.FirstOrDefault();
                        Check(music.Length == 1 && scoreVoice.loop && scoreVoice.volume > .001f &&
                            scoreVoice.spatialBlend == 0 && scoreVoice.clip.channels == 2 && scoreVoice.clip.length > 120,
                            "One full-length stereo Dusk Swagger score plays on a non-spatial loop");
                        if (scoreVoice) scoreVoice.time = scoreVoice.clip.length - .4f;
                        Check(Playing("DuneWind"), "Desert wind plays on the live listener");
                        Check(Playing("TrestleSteam") && Vector3.Distance(engine.position,engineStart)>1, "Moving locomotive plays its spatial steam loop");
                        Services.Session.Player.Place(map.transform.TransformPoint(-21,3,-2),Quaternion.identity);
                    }
                    else if (phase == 2)
                    {
                        Check(scoreVoice && scoreVoice.isPlaying && scoreVoice.time < 10,
                            "Score crosses its loop boundary during play");
                        Check(Playing("SaloonPorch"), "Saloon porch voice plays near the storefront");
                        Services.Session.Player.Place(map.transform.TransformPoint(28,3,17),Quaternion.identity);
                    }
                    else if (phase == 3)
                    {
                        Check(Playing("StoneBreath"), "Stone chamber voice plays inside the pyramid");
                        Check(!Playing("SaloonPorch") && !Playing("QuicksandEdge"), "Exterior point sources fall silent inside the distant pyramid");
                        Services.Session.Player.Place(map.transform.TransformPoint(4,1.95f,-22.7f),Quaternion.identity);
                    }
                    else if (phase == 4)
                    {
                        Check(Playing("QuicksandEdge"), "Dry quicksand warning plays beside the causeway whorl");
                        Services.Session.Player.Place(map.transform.TransformPoint(0,3,-1.8f),Quaternion.identity);
                    }
                    else
                    {
                        Check(!Playing("QuicksandEdge"), "Quicksand warning fades outside its six-metre radius");
                        Check(Playing("StoneBreath"), "Stone room tone plays beneath the sphinx");
                        Finish();
                        return;
                    }
                    began=Time.fixedTime;
                    phase++;
                    return;
                }
                if(phase==1 && Services.Session.Player is IModeActor actor && actor.StandingBody==coach &&
                    Vector3.Distance(Services.Session.Player.transform.position,riderStart)>.8f) passengerCarried=true;
                if(phase==1 && elapsed>5)
                {
                    Services.Session.Player.Place(map.SafeSpawnPoint(),Quaternion.identity);
                    if (SessionState.GetBool(ReferenceOnlyKey, false))
                    {
                        if (SessionState.GetBool(Key+".SkyReview", false))
                        {
                            var sky = RenderSettings.skybox;
                            var panorama = sky ? sky.GetTexture("_MainTex") : null;
                            Check(panorama && panorama.name == "CanyonSunset4K" && panorama.width == 4096 &&
                                panorama.height == 2048 && !ShaderUtil.ShaderHasError(sky.shader),
                                "Original canyon and pyramid sunset is bound at 4096 x 2048");
                            var ridge = map.transform.Find("Canyon outcrops and desert pyramids");
                            var rockShader = ridge ? ridge.GetComponent<MeshRenderer>().sharedMaterial.shader : null;
                            Check(rockShader && rockShader.isSupported && !ShaderUtil.ShaderHasError(rockShader) &&
                                !ridge.GetComponentInChildren<Collider>(), "Scenic canyon and pyramids render outside the playable geometry");
                            Check(Services.Session.Player.ViewCamera.farClipPlane > 195, "Live player camera reaches the far pyramid group");
                            Matched("B1-overview-intact",new(.9066f,49.177f,-116),new(.9066f,9.772f,3),33.398f);
                            Matched("C8-horizon",new(-1,3.46f,-22.9f),new(-65,7,-75),65f);
                            Matched("Sky-rail-overlook",new(-18,12.6f,19),new(-67,18,140),55);
                            var probe = map.transform.TransformPoint(new Vector3(32,64,26));
                            if (!Physics.Raycast(probe,-map.transform.up,out var terrace,80,1<<Layers.Block,QueryTriggerInteraction.Ignore))
                                throw new InvalidOperationException("No bearing at the upper pyramid camera");
                            var terraceEye = map.transform.InverseTransformPoint(terrace.point) + Vector3.up*1.55f;
                            Matched("Sky-pyramid-summit",terraceEye,new(24,14,146),56);
                            Matched("Sky-open-desert",new(20,4,-20),new(96,10,-109),60);
                            Finish();
                            return;
                        }
                        Check(Shader.GetGlobalVector("_JunctionStoreSpill").w > 0 &&
                              Shader.GetGlobalVector("_JunctionSheriffSpill").w > 0,
                              "Both storefront light pools are bound to the live map");
                        Check(Shader.GetGlobalFloat("_JunctionPyramidShadow") > .95f,
                              "The intact pyramid casts its map-local shadow");
                        if (SessionState.GetBool(CloseupReferenceKey, false))
                        {
                            var detail = Shader.GetGlobalTexture("_JunctionSurfaceDetail");
                            var importer = detail ? AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(detail)) as TextureImporter : null;
                            int sourceWidth = 0, sourceHeight = 0;
                            if (importer) importer.GetSourceTextureWidthAndHeight(out sourceWidth, out sourceHeight);
                            Log($"Surface detail source {sourceWidth}x{sourceHeight}, imported {(detail ? detail.width : 0)}x{(detail ? detail.height : 0)}, active target {EditorUserBuildSettings.activeBuildTarget}");
                            Check(sourceWidth == 4096 && sourceHeight == 4096 && detail.width >= 2048 && detail.height >= 2048,
                                  "4K surface source bound at the configured platform resolution");
                            Check(Shader.GetGlobalVector("_JunctionSaloonSpill").w > 0 &&
                                  Shader.GetGlobalVector("_JunctionSphinxSpillLeft").w > 0 &&
                                  Shader.GetGlobalVector("_JunctionSphinxSpillRight").w > 0 &&
                                  Shader.GetGlobalVector("_JunctionHallSpill").w > 0,
                                  "Saloon, sphinx chamber and pyramid hall lamps are bound");
                            CloseupViews();
                            Matched("B1-overview-intact",new(.9066f,49.177f,-116),new(.9066f,9.772f,3),33.398f);
                        }
                        else BlenderViews("intact");
                        Finish();
                        return;
                    }
                    if (SessionState.GetBool(CloseupReferenceKey, false))
                    {
                        foreach (string member in new[] { "General store frame", "Saloon timber storey 0", "Pyramid podium and hall floor", "Sphinx torso bay 06" })
                        {
                            var mesh = Body(member).transform.Find("Visual").GetComponent<MeshFilter>().sharedMesh;
                            var lighting = mesh.uv2;
                            Check(lighting.Length == mesh.vertexCount && lighting.Any(v => v.x > .20f) && lighting.Any(v => v.y > .01f),
                                  member + " carries baked recess shade and lantern spill");
                        }
                        CloseupViews();
                    }
                    Shot("01-overview",new(0,25,-69),new(0,5.7f,3),30);
                    Shot("02-saloon",new(-16,3.4f,-13),new(-23,6,-3),66);
                    Shot("03-sphinx",new(0,3.48f,-11),new(0,9.4f,0),75);
                    Shot("04-pyramid",new(10,3.48f,-4),new(20,10,9),68);
                    Shot("05-train",new(-12,13.5f,-3),engine.transform.localPosition+Vector3.up*.85f,56);
                    BlenderViews("intact");
                    var drifts=map.Blocks.Select((b,i)=>(b,d:Vector3.Distance(b.position,initial[i])))
                        .Where(v=>!v.b.isKinematic).OrderByDescending(v=>v.d).ToArray();
                    Log("Worst settle: "+string.Join(", ",drifts.Take(6).Select(v=>v.b.name+"="+v.d.ToString("F2"))));
                    Check(drifts[0].d<.5f,"Initial unforced settle");
                    Check(Vector3.Distance(engine.position,engineStart)>1,"Train moved after depot dwell");
                    Log($"Body count {map.Blocks.Count}, awake {map.Blocks.Count(b=>!b.IsSleeping())}, colliders {map.GetComponentsInChildren<Collider>().Length}, spawn {map.SafeSpawnPoint()}");
                    Check(passengerCarried,"Placed rider remained on a moving coach");
                    bool town=map.SaveLayout()=="sphinx-junction-8";
                    if(!town) CheckCorridor("Saloon entrance",new(-23,2.78f,-7.2f),new(-23,2.78f,-3));
                    CheckCorridor("Under the sphinx",new(0,2.5f,-6.4f),new(0,2.5f,4));
                    if(town)
                    {
                        int stones=map.Blocks.Count(b=>b.name.StartsWith("Great pyramid | course",StringComparison.Ordinal));
                        Log("Pyramid stones "+stones+", joints "+map.GetComponentsInChildren<FixedJoint>().Length);
                        Check(stones>300,"Full-height pyramid is built from individual stone members");
                        Check(map.Blocks.Any(b=>b.name=="General store frame") && map.Blocks.Any(b=>b.name=="Undertaker frame"),
                            "West street and south annex buildings are present");
                        CheckCorridor("Pyramid ground door into the hall",Pyr(-2,-16,2.57f),Pyr(-2,-11.4f,2.57f));   // the station platform stands beyond
                    }
                    if (map.SaveLayout() == "sphinx-junction-7")
                    {
                        Check(map.Blocks.Count(b => b.name.StartsWith("Sphinx torso bay", StringComparison.Ordinal)) == 12,
                            "Blender sphinx has twelve independent torso bays");
                        Check(map.Blocks.Count(b => b.name.StartsWith("Rail bridge ", StringComparison.Ordinal)) == 4,
                            "Four exterior bridge supports carry the revised route");
                        CheckCorridor("New tack shop entrance",new(-31.15f,2.78f,-5.64f),new(-31.15f,2.78f,-3.0f));
                        CheckCorridor("Full sphinx passage",new(0,2.5f,-5.3f),new(0,2.5f,21.3f));
                    }
                    CheckCorridor("Low causeway crossing",new(-2,1.86f,-22.7f),new(2,1.86f,-22.7f));
                    bot=Services.Session.SurvivorBots?.SpawnOne();
                    Check(bot && bot.GetComponent<IModeActor>()?.Alive==true,"Live survivor bot spawned");
                    sandEliminated=false;
                    GameEvents.Eliminated+=OnEliminated;
                    if(bot && bot.GetComponent<IPlayableCharacter>() is IPlayableCharacter testBot)
                        testBot.Place(map.transform.TransformPoint(0,-1.42f,-25),Quaternion.identity);
                    rail=Body(town?"Railway span 14":"Railway span 10");railStart=rail.position;
                    chest=Body(town?"Sphinx right forepaw":"Sphinx chest lintel");chestStart=chest.position;
                    passedPortal=false;phase=8;began=Time.fixedTime;
                }
                else if(phase==8)
                {
                    Vector3 p=engine.transform.localPosition;
                    if(!passedPortal && engine.isKinematic && Vector2.Distance(new Vector2(p.x,p.z),new Vector2(20,10))<2)
                    {
                        passedPortal=true;
                        Shot("05b-pyramid-crossing",new(9,12.4f,-1),p+Vector3.up*.9f,52);
                    }
                    bool returned=passedPortal && engine.isKinematic && Vector3.Distance(engine.position,engineStart)<1.2f;
                    if(!returned && elapsed<78)return;
                    Check(passedPortal,"Intact locomotive crossed the pyramid bore");
                    if(!returned)
                    {
                        // where the train stopped, and which spans have shifted from their seats
                        var shifted=map.Blocks.Select((b,i)=>(b,i)).Where(v=>v.b.name.StartsWith("Railway span",StringComparison.Ordinal))
                            .Select(v=>(v.b.name,d:Vector3.Distance(v.b.position,initial[v.i]),up:v.b.transform.up.y))
                            .Where(v=>v.d>.15f||v.up<.98f).Select(v=>v.name+" moved "+v.d.ToString("F2")+" up "+v.up.ToString("F3"));
                        Log("  engine stopped at "+map.transform.InverseTransformPoint(engine.position).ToString("F1")+" after "+elapsed.ToString("F0")+" s; shifted spans: "+string.Join(", ",shifted));
                    }
                    Check(returned,"Intact train completed the loop back to the depot");
                    bool newTown=map.SaveLayout()=="sphinx-junction-8";
                    StartPull(newTown?"Timber trestle bent 14":"Timber trestle bent 10");
                    pull.Hold(grip+(newTown?map.transform.TransformDirection(Vector3.forward):Vector3.forward)*9);phase=2;began=Time.fixedTime;
                }
                else if(phase==2)
                {
                    if(elapsed>.55f){if(map.SaveLayout()=="sphinx-junction-8")ShotAt("06-trestle-pull",pull.Body,new(-12,6,-10),51);else Shot("06-trestle-pull",new(41,8,2),new(35,5,18),51);Log("East post displacement "+Vector3.Distance(grip,pull.Body.worldCenterOfMass));pull.Release();phase++;began=Time.fixedTime;}
                }
                else if(phase==3 && elapsed>2)
                {
                    if(map.SaveLayout()=="sphinx-junction-8")ShotAt("07-trestle-loss",rail,new(-12,6,-10),51);else Shot("07-trestle-loss",new(41,8,2),new(35,5,18),51);
                    Check(Vector3.Distance(railStart,rail.position)>.6f,"Trestle deck lost bearing");
                    StartPull(map.SaveLayout()=="sphinx-junction-8"?"Sphinx right forepaw":"Sphinx shoulder bearing 1");phase++;began=Time.fixedTime;
                }
                else if(phase==4)
                {
                    pull.Hold(grip+new Vector3(0,1,13));
                    if(elapsed>1){pull.Release();phase++;began=Time.fixedTime;}
                }
                else if(phase==5 && elapsed>2)
                {
                    Check(sandEliminated,"Quicksand eliminated the exposed survivor bot");
                    if(map.SaveLayout()=="sphinx-junction-8")   // the carved sphinx is bonded masonry; a hand pull is not meant to break it
                        Log("Sphinx forepaw displacement under the hand pull "+Vector3.Distance(chest.position,chestStart).ToString("F2"));
                    else Check(Vector3.Distance(chest.position,chestStart)>.35f,"Sphinx chest responded to bearing pull");
                    Shot("08-sphinx-loss",new(7,7,-15),new(0,8,0),58);
                    began=Time.fixedTime;phase++;return;
                }
                else if(phase==6 && !town58 && map.SaveLayout()=="sphinx-junction-8" && elapsed>2)
                {
                    // Saloon: haul the upper floor (storey with its wraparound balcony) off eastward, toward the open market side.
                    saloonUpper=Body("Saloon timber storey 1");saloonUpperStart=saloonUpper.position;
                    saloonLower=Body("Saloon timber storey 0");saloonLowerStart=saloonLower.position;
                    StartPull("Saloon timber storey 1");
                    pullTarget=grip+map.transform.TransformDirection(Vector3.right)*15;   // past the far edge of the floor below
                    phase=20;began=Time.fixedTime;
                }
                else if(phase==20)
                {
                    pull.Hold(pullTarget);
                    if(elapsed>5f){pull.Release();phase++;began=Time.fixedTime;}
                }
                else if(phase==21 && elapsed>5)
                {
                    ShotAt("09-saloon-pull",saloonUpper,new(10,6,-16),60);
                    float drop=saloonUpperStart.y-saloonUpper.position.y;
                    float apart=Vector3.Distance(saloonUpper.position-saloonUpperStart,saloonLower.position-saloonLowerStart);
                    Log("Saloon upper floor drop "+drop.ToString("F2")+", moved "+Vector3.Distance(saloonUpper.position,saloonUpperStart).ToString("F2")+", separated from the ground floor by "+apart.ToString("F2"));
                    Check(apart>3,"Saloon upper floor separated from the ground floor under the haul");
                    // Pyramid: the mortared shell is meant to shrug off a light shower; the game's Planet Killer meteor
                    // (default 45 m) brings it down. First a share of a default shower, then one Planet Killer strike.
                    stoneStart=map.Blocks.Where(b=>b.name.StartsWith("Great pyramid | course",StringComparison.Ordinal)).ToDictionary(b=>b,b=>b.position);
                    strikes=0;phase=22;began=Time.fixedTime;
                }
                else if(phase==22)
                {
                    // one strike every quarter second, the same push BasicDisaster.MeteorImpact gives each member
                    while(strikes<48 && elapsed>strikes*.125f){MeteorStrike(strikes);strikes++;}
                    if(strikes==48 && elapsed>6.5f)
                    {
                        int showered=stoneStart.Count(p=>Vector3.Distance(p.Key.position,p.Value)>.5f);
                        Log("Pyramid stones moved over 0.5 m by the meteor shower: "+showered+" of "+stoneStart.Count);
                        PlanetKiller();strikes++;
                    }
                    if(strikes>48 && elapsed>7){phase++;began=Time.fixedTime;}
                }
                else if(phase==23 && elapsed>6)
                {
                    BlenderViews("after-planet-killer");
                    ShotAt("10-pyramid-planet-killer",stoneStart.Keys.OrderByDescending(b=>b.position.y).First(),new(-20,8,-34),60);
                    int fallen=stoneStart.Count(p=>Vector3.Distance(p.Key.position,p.Value)>.5f);
                    Log("Pyramid stones moved over 0.5 m after the Planet Killer: "+fallen+" of "+stoneStart.Count);
                    Check(fallen>=100,"Planet Killer meteor brought the pyramid shell down progressively");
                    // Respawn after structural damage: the spawn point still has footing above the quicksand.
                    var spawn=map.SafeSpawnPoint();
                    bool footing=Physics.Raycast(spawn+Vector3.up*.3f,Vector3.down,out _,1.5f,1<<Layers.Block,QueryTriggerInteraction.Ignore);
                    Services.Session.Player.Place(spawn,Quaternion.identity);
                    Check(footing && spawn.y>map.WaterHeight(spawn)+.5f,"Safe respawn point has footing after damage");
                    began=Time.fixedTime;phase=6;town58=true;
                }
                else if(phase==6 && (map.SaveLayout()!="sphinx-junction-8" || town58) && elapsed>(town58?40:58))
                {
                    engineStart=engine.position; began=Time.fixedTime;phase++;
                }
                else if(phase==7 && elapsed>1.5f)
                {
                    Check(Vector3.Distance(engineStart,engine.position)<.18f,"Train halted at damaged track");
                    Log($"After both pulls: awake {map.Blocks.Count(b=>b.gameObject.activeSelf && !b.isKinematic && !b.IsSleeping())}, submerged {map.Blocks.Count(b=>!b.gameObject.activeSelf)}");
                    int count=map.Blocks.Count,revision=map.Revision;
                    map.Rebuild();
                    Check(map.Blocks.Count==count && map.Revision>revision,"Reset restored all registered bodies");
                    if (!SessionState.GetBool(Key+".PhysicsAudit",false)) { Finish(); return; }
                    began=Time.fixedTime; phase=30;
                }
                else if(phase==30 && elapsed>.5f)
                {
                    AuditMembers();
                    engine=Body("Copper Canyon locomotive"); coach=Body("Sunset passenger coach 1");
                    engineStart=engine.position;
                    // Inject an abrupt loss under an occupied coach separately from the preceding real support pull.
                    Services.Session.Player.Place(coach.transform.TransformPoint(0,.50f,0),coach.rotation);
                    began=Time.fixedTime;phase=34;
                }
                else if(phase==34 && elapsed>.4f)
                {
                    Check(Services.Session.Player is IModeActor rider && rider.StandingBody==coach,
                        "Rider has footing on the coach before track loss");
                    riderStart=coach.position;
                    var spans=map.Blocks.Where(b=>b.name.StartsWith("Railway span ",StringComparison.Ordinal))
                        .OrderBy(b=>(b.position-coach.position).sqrMagnitude).Take(2).ToArray();
                    foreach(var span in spans) span.gameObject.SetActive(false);
                    began=Time.fixedTime;phase=31;
                }
                else if(phase==31 && elapsed>1.2f)
                {
                    Check(!coach.isKinematic && coach.useGravity,"Coach loses guided motion when track disappears beneath it");
                    Check(coach.position.y<riderStart.y-.15f,"Unsupported coach drops under gravity");
                    var riderState=Services.Session.Player as IModeActor;
                    Check(riderState!=null && (riderState.StandingBody!=coach ||
                        Vector3.Distance(Services.Session.Player.transform.position,coach.position)<4),
                        "Rider does not remain attached to a remote derailed carriage");
                    Log("After under-car break: player body "+(Services.Session.Player as IModeActor)?.StandingBody+
                        ", player height "+Services.Session.Player.transform.position.y+", coach height "+coach.position.y);
                    // Release the detached carriage over open sand, clear of the surviving trestle and buildings.
                    var drop=map.transform.TransformPoint(40,4,-39);
                    coach.position=drop;coach.linearVelocity=Vector3.zero;coach.WakeUp();
                    releasedPier=Body("Forepaw extension driven pier 1");
                    var seat=releasedPier.GetComponent<JunctionMember>();
                    seat.Push(Vector3.right*2,map.gameObject);
                    Check(!releasedPier.isKinematic && !seat.Seated,"A struck forepaw foundation releases to gravity");
                    releasedPier.position=drop+map.transform.right*6;releasedPier.linearVelocity=Vector3.zero;
                    Physics.SyncTransforms();
                    var obstructions=Physics.RaycastAll(drop+Vector3.up*2,Vector3.down,35,~0,QueryTriggerInteraction.Ignore);
                    Log("Open-sand drop column: "+string.Join(", ",obstructions.Where(h=>h.rigidbody!=coach)
                        .Select(h=>h.collider.name+" at y="+h.point.y.ToString("F2"))));
                    coachSink = default;
                    pierSink = default;
                    began=Time.fixedTime;phase=32;
                }
                else if(phase==32 && elapsed>3.2f)
                {
                    began=Time.fixedTime;phase=35;
                }
                else if(phase==35 && (elapsed>28 || !coach.gameObject.activeSelf && !releasedPier.gameObject.activeSelf))
                {
                    // Short debris can finish sinking before the old fixed snapshot.
                    Log($"Open sand sink witness: coach {coachSink.Summary}, foundation {pierSink.Summary}");
                    Check(coachSink.ObservedSlowDescent, "Derailed coach is caught by the open sand and sinks slowly");
                    Check(pierSink.ObservedSlowDescent, "Unseated foundation is caught by the open sand and sinks slowly");
                    var endPosition=coach.transform.position;
                    Log($"Sand drop: active={coach.gameObject.activeSelf}, position={endPosition:F2}, sand={map.WaterHeight(endPosition):F2}, cleanup={map.Center.y-14:F2}");
                    Check(!coach.gameObject.activeSelf && endPosition.y<map.WaterHeight(endPosition),
                        "Derailed coach falls through open sand and reaches debris cleanup");
                    Check(!releasedPier.gameObject.activeSelf && releasedPier.transform.position.y<map.WaterHeight(releasedPier.transform.position),
                        "Unseated foundation sinks and reaches cleanup in open sand");
                    map.Rebuild(); began=Time.fixedTime; phase=33;
                }
                else if(phase==33 && elapsed>5)
                {
                    Check(Traverse!=null,"Player traversal checks are registered");
                    Traverse?.Invoke(map,Check);
                    var restored=Body("Copper Canyon locomotive");
                    Check(restored.isKinematic && Vector3.Distance(restored.position,engineStart)>1,
                        "Reset reassembles and restarts the train after derailment");
                    Finish();
                }
            }
            catch(Exception e){failed=true;Log(e.ToString());Finish();}
        }
        static void Shot(string name,Vector3 eye,Vector3 target,float fov)
            =>UnderneathTreeLookdev.Shoot(Path.Combine(Folder,name+".png"),map.transform.TransformPoint(eye),map.transform.TransformPoint(target),fov,name=="01-overview"?1774:1600,name=="01-overview"?887:900);
        static void AuditMembers()
        {
            var issues=new System.Collections.Generic.List<string>();
            var registered=new System.Collections.Generic.HashSet<Rigidbody>(map.Blocks);
            int fixedBodies=0, solids=0;
            foreach(var body in map.Blocks)
            {
                if(body.isKinematic) fixedBodies++;
                var member=body.GetComponent<JunctionMember>();
                var filter=member && member.Visual ? member.Visual.GetComponent<MeshFilter>() : null;
                var renderer=filter ? filter.GetComponent<MeshRenderer>() : null;
                if(!renderer || !renderer.enabled || !renderer.sharedMaterial || !filter.sharedMesh || filter.sharedMesh.vertexCount==0)
                    issues.Add(body.name+" lacks visible mesh/material");
                var colliders=body.GetComponentsInChildren<Collider>().Where(c=>c.enabled && !c.isTrigger).ToArray();
                if(colliders.Length==0) issues.Add(body.name+" lacks a solid collider");
                foreach(var c in colliders)
                {
                    solids++;
                    if(c.attachedRigidbody!=body || !Climbables.TryGet(c,out var grip) || !grip.CanClimb || grip.Body!=body)
                        issues.Add(body.name+" missing body or climb grip on "+c.name);
                    if(renderer && !renderer.bounds.Intersects(c.bounds)) issues.Add(body.name+" collider outside visual bounds");
                }
            }
            foreach(var c in map.GetComponentsInChildren<Collider>())
                if(c.enabled && !c.isTrigger && (!c.attachedRigidbody || !registered.Contains(c.attachedRigidbody)))
                    issues.Add("Unregistered solid: "+c.name);
            foreach(var issue in issues.Distinct()) Log("  "+issue);
            Check(issues.Count==0,$"Body, visual bounds and climb grip audit: {registered.Count} members, {solids} solids, {issues.Count} issues");
            int seated = map.Blocks.Count(b=>b.GetComponent<JunctionMember>().Seated && b.GetComponent<JunctionMember>().CanGrab(map.gameObject));
            Check(fixedBodies==3+seated,$"All {fixedBodies-3} seated structural members expose a releasable grip");
            Check(map.Blocks.All(b=>b.useGravity),"All registered members use gravity when released");
        }
        static void CheckCorridor(string name,Vector3 start,Vector3 end)
        {
            int steps=Mathf.CeilToInt(Vector3.Distance(start,end)/.25f);
            int mask=1<<Layers.Block;
            for(int i=0;i<=steps;i++)
            {
                Vector3 feet=map.transform.TransformPoint(Vector3.Lerp(start,end,(float)i/steps));
                if(!Physics.Raycast(feet+Vector3.up*.34f,Vector3.down,out var floor,.78f,mask,QueryTriggerInteraction.Ignore) ||
                    floor.normal.y<.72f || Physics.CheckCapsule(floor.point+Vector3.up*.38f,
                    floor.point+Vector3.up*1.46f,.29f,mask,QueryTriggerInteraction.Ignore))
                {
                    // say what is in the way, so a failure names its cause
                    bool hasFloor=Physics.Raycast(feet+Vector3.up*.34f,Vector3.down,out var f2,.78f,mask,QueryTriggerInteraction.Ignore);
                    string blockers=hasFloor?string.Join(", ",Physics.OverlapCapsule(f2.point+Vector3.up*.38f,f2.point+Vector3.up*1.46f,.29f,mask,QueryTriggerInteraction.Ignore)
                        .Select(c=>(c.attachedRigidbody?c.attachedRigidbody.name:c.name)).Distinct().Take(5)):"";
                    Log("  floor "+(hasFloor?f2.collider.attachedRigidbody?.name+" y="+f2.point.y.ToString("F2")+" normal "+f2.normal.y.ToString("F2"):"none")+"; in the way: "+blockers);
                    Check(false,name+" lacks footing or standing clearance at "+feet);
                    return;
                }
            }
            Check(true,name+" has continuous footing and standing clearance");
        }
        static Rigidbody Body(string name)=>map.Blocks.First(b=>b.name==name);
        static Rigidbody saloonUpper;
        static Vector3 saloonUpperStart,pullTarget;
        static System.Collections.Generic.Dictionary<Rigidbody,Vector3> stoneStart;
        static bool town58;
        static int strikes;
        static Rigidbody saloonLower;
        static Vector3 saloonLowerStart;
        // BasicDisaster.MeteorImpact for a PlanetKillerMeteor: radius 0.8 x 45 m, force 28 m/s, landing high on the east face.
        static void PlanetKiller()
        {
            float zB=28, h=18-.43f*(zB-2.7f);
            var point=map.transform.TransformPoint(Pyr(h,0,(zB+.16f)/1.142f));
            var velocity=map.transform.TransformDirection(PyrDirection(Vector3.left)+Vector3.down).normalized;
            const float radius=36, force=28;
            var hit=new System.Collections.Generic.HashSet<JunctionMember>();
            foreach(var c in Physics.OverlapSphere(point,radius,1<<Layers.Block,QueryTriggerInteraction.Ignore))
            {
                var member=c.GetComponentInParent<JunctionMember>();
                if(!member||!hit.Add(member))continue;
                var delta=c.bounds.center-point;float falloff=1-Mathf.Clamp01(delta.magnitude/radius);
                member.Push((velocity*.7f+delta.normalized*.6f+Vector3.up*.25f)*force*falloff,map.gameObject);
            }
            Log("Planet Killer strike at "+map.transform.InverseTransformPoint(point).ToString("F1")+" pushed "+hit.Count+" members");
        }
        static void MeteorStrike(int k)
        {
            // strikes spread over the four upper faces, as in the Blender meteor test (Blender metres on the faces)
            var rng=new System.Random(7+k);
            float zB=16+(float)rng.NextDouble()*18, h=18-.43f*(zB-2.7f), u=((float)rng.NextDouble()*1.2f-.6f)*h;
            int side=k%4;
            var local=side==0?new Vector3(u,0,-h):side==1?new Vector3(h,0,u):side==2?new Vector3(u,0,h):new Vector3(-h,0,u);
            var inward=side==0?Vector3.forward:side==1?Vector3.left:side==2?Vector3.back:Vector3.right;
            var point=map.transform.TransformPoint(Pyr(local.x,local.z,(zB+.16f)/1.142f));
            var velocity=map.transform.TransformDirection(PyrDirection(inward)+Vector3.down).normalized;
            const float radius=2.4f, force=12;   // MeteorImpact: max(2, 0.8 * 3 m) and the shower's default force
            var hit=new System.Collections.Generic.HashSet<JunctionMember>();
            foreach(var c in Physics.OverlapSphere(point,radius,1<<Layers.Block,QueryTriggerInteraction.Ignore))
            {
                var member=c.GetComponentInParent<JunctionMember>();
                if(!member||!hit.Add(member))continue;
                var delta=c.bounds.center-point;float falloff=1-Mathf.Clamp01(delta.magnitude/radius);
                member.Push((velocity*.7f+delta.normalized*.6f+Vector3.up*.25f)*force*falloff,map.gameObject);
            }
            Log("Meteor strike "+k+" at "+map.transform.InverseTransformPoint(point).ToString("F1")+" pushed "+hit.Count+" members");
        }
        // A point given in the pyramid's Blender layout (metres from its centre at 36, 16.5, turned -40 degrees)
        // at map height y. The Blender reference frame stretches map x by 1.103 and height by 1.142.
        static Vector3 Pyr(float x,float z,float y)
        {
            float c=Mathf.Cos(-40*Mathf.Deg2Rad), s=Mathf.Sin(-40*Mathf.Deg2Rad);
            return new Vector3((36+c*x-s*z)/1.103f,y,16.5f+s*x+c*z);
        }
        static Vector3 PyrDirection(Vector3 local)
        {
            float c=Mathf.Cos(-40*Mathf.Deg2Rad), s=Mathf.Sin(-40*Mathf.Deg2Rad);
            return new Vector3((c*local.x-s*local.z)/1.103f,local.y/1.142f,s*local.x+c*local.z);
        }
        // The three Paintover Match render cameras (build_paintover_match.py), carried into map space, at the
        // render's size and vertical field of view (36 mm sensor fitted to the image width), for side-by-side comparison with the Blender images.
        static void BlenderViews(string state)
        {
            var camera=Services.Session?.Player?.ViewCamera;
            var data=camera?camera.GetComponent("UniversalAdditionalCameraData"):null;   // this assembly does not reference URP
            var post=data?data.GetType().GetProperty("renderPostProcessing")?.GetValue(data):null;
            Log("Blender-matched views ("+state+"): post-processing "+post+", HDR "+(camera&&camera.allowHDR));
            Matched("B1-overview-"+state,new(.9066f,49.177f,-116),new(.9066f,9.772f,3),33.398f);
            Matched("B2-main-street-"+state,new(-32.638f,3.9054f,-16),new(-34.905f,5.1313f,10),41.112f);
            Matched("B3-pyramid-stair-"+state,new(11.786f,4.4308f,-23),new(25.540f,15.835f,-.635f),44.479f);
        }
        static void CloseupViews()
        {
            CaptureBlender("C1-street", new(-36f, -16f, 4.3f), new(-.09558f, .99398f, .05352f), 24f);
            CaptureBlender("C2-saloon", new(-21.12245f, -4.51f, 4.47652f), new(-.80166f, .59399f, -.06719f), 18f);
            CaptureBlender("C3-sphinx-chamber", new(0, -1.8f, 4.43f), new(0, .99988f, .01548f), 24f);
            CaptureBlender("C4-pyramid-stair", new(13f, -23f, 4.9f), new(.5057f, .74553f, .43412f), 22f);
            var hallEye = new Vector3(30.8f, 17.7f, 4.55f);
            CaptureBlender("C5-pyramid-hall", hallEye, new Vector3(34.986f, 11.868f, 5.15f) - hallEye, 22f);
            CaptureBlender("C6-depot", new(-18.9716f, 9.9f, 13.7153f), new(.99841f, -.05595f, -.00646f), 29f);
            Matched("C7-porch",new(-36.1f,4.05f,-8.2f),new(-41.4f,5.4f,-2.1f),64f);
            Matched("C8-horizon",new(-1,3.46f,-22.9f),new(-65,7,-75),65f);
        }

        static void CaptureBlender(string name, Vector3 eye, Vector3 forward, float lens)
        {
            const int width = 3840, height = 2160;
            var mapEye = new Vector3(eye.x / 1.103f, (eye.z + .16f) / 1.142f, eye.y);
            var mapForward = new Vector3(forward.x / 1.103f, forward.z / 1.142f, forward.y);
            float fov = 2 * Mathf.Atan(18f / lens * height / width) * Mathf.Rad2Deg;
            Matched(name, mapEye, mapEye + mapForward, fov, width, height);
        }

        static void Matched(string name,Vector3 eye,Vector3 target,float fov, int width = 1774, int height = 887)
        {
            var path = Path.GetFullPath(Path.Combine(Folder, name + ".png"));
            var result = UnderneathTreeLookdev.Shoot(path, map.transform.TransformPoint(eye), map.transform.TransformPoint(target), fov, width, height);
            if (result != path) throw new IOException(result);
            Debug.Log("CAPTURE FILE " + path);
        }
        static void ShotAt(string name,Rigidbody body,Vector3 offset,float fov)
        {
            var target=map.transform.InverseTransformPoint(body.position);
            Shot(name,target+offset,target,fov);
        }
        static void StartPull(string name)
        {
            var body=Body(name);pull=body.GetComponent<JunctionMember>();grip=body.worldCenterOfMass;
            Check(pull.TryStartGrab(map.gameObject,grip),"Grabbed "+name);
        }
        static void Log(string line){File.AppendAllText(ProjectPath.Report("SphinxJunction.txt"),line+"\n");Debug.Log(line);}   // the runner counts PASS/FAIL in the Unity log
        static bool Playing(string clip) => UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)
            .Any(source => source.clip && source.clip.name == clip && source.isPlaying && source.loop && source.volume > .001f);

        static void Check(bool pass,string what){Log((pass?"PASS ":"FAIL ")+what);failed|=!pass;}
        static void Finish()
        {
            GameEvents.Eliminated-=OnEliminated;
            EditorApplication.update-=Tick;
            SessionState.SetInt(Key+"Exit",failed?2:0);
            EditorApplication.ExitPlaymode();
        }
    }
}
