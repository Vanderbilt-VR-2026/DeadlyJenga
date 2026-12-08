using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Core.Testing;
using DeadlyJenga.Presentation;
using DeadlyJenga.CastleBots;
using DeadlyJenga.World.Hazards;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class FossilBasinChecks
    {
        const string Key="FossilBasinChecks.Active", Folder="Logs/Captures/FossilBasin";
        static int phase;
        static float clock;
        static double deadline;
        static FossilBasinMap map;
        static Vector3[] initial;
        static TestDummy dummy;
        static FossilMember pulled;
        static FossilMember[] outerPosts;
        static int pullIndex;
        static Camera camera;
        static int breachFrame, initialWaterImpacts;
        static float nextBreachFrame;
        static MeteorShowerHazard coverageMeteor;
        static int brontoImpactCount, eastImpactCount;
        static float coverageStarted;
        static FossilBasinSwimmer sailSwimmer;
        static ParticleSystem wakeFoam, wakeSpray;
        static float lastWakeSample;
        static Vector3 priorWakeCentre;
        static int directionSamples;
        static float leastWakeHeading;
        static readonly ParticleSystem.Particle[] wakeSamples = new ParticleSystem.Particle[24];
        static Vector3 firstWake;
        static float worstWakeWaterGap;
        static int wakePeak, wakeSampleFrames, wakeMarksOverGround;
        static AudioSource[] animalSources;
        static readonly System.Collections.Generic.HashSet<string> heard = new();
        static readonly string[] animalClips = { "Spino sail wake", "Spino surfacing snort", "Spino claw rake",
            "Blackwater territorial call", "Spino breach launch", "Blackwater entry" };
        static Vector3 grab,footBefore,towerBefore,brontoBefore;
        static Rigidbody westRefuge;
        static Vector3 westBefore;
        static Rigidbody foot;
        static (Rigidbody body, Vector3 start, float peak)[] westSamples;
        static (Rigidbody body, Vector3 start, float peak, float lowestY, int joints)[] fullQuakeSamples;
        static QuakeBearingTrace[] quakeBearingTraces;
        static EarthquakeHazard fullQuake;
        static float fullQuakeLastSample;
        static float fullQuakeDeepestActive;
        static FixedJoint bridgeSeat;
        static Rigidbody bridgeTarget;
        static Vector3 hitStart;
        static bool bridgeHit;
        static int westJoints;
        static int intactCausewayPins;
        static bool tarEliminatedPlayer;
        static int lobbyStage, westStep;
        static double lobbyConfigured;
        static float lastWestTick;
        static bool westJumpSent;
        static int resetRevision;
        static int bodyCountBeforeReset;
        static bool ViaLobby => SessionState.GetBool(Key+".westLobby",false);
        static bool FullLobby => SessionState.GetBool(Key+".fullLobby",false);
        static string report;
        static bool valid;
        static System.Collections.IEnumerator peer;
        static CastleSurvivor walker;
        static Vector3 destination;
        static float lastWalk;
        static int walkStage;
        static CastleBotBrain routeBot;
        static bool botArrived;
        static readonly Vector3 BotGoal=new Vector3(-12.59f,3.06f,-3.68f);
        static void CheckClimb()
        {
            // Start a measured hand-span from an actual Stegosaurus leg face.
            var femur=map.Blocks.First(b=>b.name=="Stegosaurus upper leg -1");
            var col=femur.GetComponentInChildren<BoxCollider>();
            var ray=new Ray(col.bounds.center+Vector3.back*3,Vector3.forward);
            if(!col.Raycast(ray,out var hit,6)){Check(false,"bone face ray");return;}
            var outward=Vector3.ProjectOnPlane(hit.normal,Vector3.up).normalized;
            var feet=hit.point+outward*(walker.Capsule.radius+.065f)-Vector3.up*(walker.Height*.64f);
            walker.Place(feet,Quaternion.LookRotation(-outward));
            walker.InputSuspended=false;
            bool latched=false;float best=feet.y;
            for(int i=0;i<50;i++)
            {
                walker.Simulate(Vector2.up,false,.02f,true);
                latched|=walker.Climbing;
                if(walker.Climbing)best=Mathf.Max(best,walker.transform.position.y);
            }
            Check(latched&&best>feet.y+.12f,"survivor latched and climbed bone face; rise "+(best-feet.y));
        }
        static FossilBasinChecks(){EditorApplication.playModeStateChanged+=State;}
        public static void Run()=>RunFaceoff();
        public static void RunFull()=>Begin(false,false);
        public static void RunFaceoff()=>Begin(false, true);
        public static void RunScenery()=>Begin(true);
        public static void RunSailWake()=>Begin(false, sailWake: true);
        public static void RunMatchedReference()=>Begin(false, referenceOnly: true);
        public static void RunMeteorCoverage()=>Begin(false, meteorCoverage: true);
        public static void RunBrontoRepair()=>Begin(false, brontoRepair: true);
        public static void RunWestLobby()=>Begin(false, brontoRepair: true, westLobby: true);
        public static void RunFullLobby() => Begin(false, brontoRepair: true, westLobby: true, fullLobby: true);
        static void Begin(bool sceneryOnly, bool faceoff = false, bool referenceOnly = false, bool brontoRepair = false,
            bool westLobby = false, bool fullLobby = false, bool sailWake = false, bool meteorCoverage = false)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Start in Edit Mode");
            if (fullLobby && !EditorApplication.ExecuteMenuItem("Tools/Deadly Jenga/Validate Disaster Setup"))
                throw new InvalidOperationException("Disaster validator unavailable.");
            Directory.CreateDirectory(Folder);
            SessionState.EraseInt(Key+".result");
            SessionState.SetBool(Key+".scenery",sceneryOnly);
            SessionState.SetBool(Key+".faceoff",faceoff);
            SessionState.SetBool(Key+".reference",referenceOnly);
            SessionState.SetBool(Key+".brontoRepair",brontoRepair);
            SessionState.SetBool(Key+".westLobby",westLobby);
            SessionState.SetBool(Key+".fullLobby",fullLobby);
            SessionState.SetBool(Key+".sailWake",sailWake);
            SessionState.SetBool(Key+".meteorCoverage",meteorCoverage);
            SessionState.SetBool(Key+".savedFromLobby",MatchSetup.FromLobby);
            SessionState.SetString(Key+".savedMap",MatchSetup.MapId);
            SessionState.SetString(Key+".savedMode",MatchSetup.ModeId);
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene(ProjectPath.Find(westLobby ? "Lobby.unity" : "Game.unity"));
            EditorApplication.EnterPlaymode();
        }
        static void State(PlayModeStateChange state)
        {
            if(!SessionState.GetBool(Key,false))return;
            if(state==PlayModeStateChange.EnteredPlayMode)
            {
                if (SessionState.GetBool(Key+".reference",false))
                {
                    var desktop = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(
                        ProjectPath.Find("PC_RPAsset.asset"));
                    if (desktop)
                    {
                        SessionState.SetInt(Key+".previousQuality", QualitySettings.GetQualityLevel());
                        SessionState.SetString(Key+".previousPipeline", AssetDatabase.GetAssetPath(QualitySettings.renderPipeline));
                        QualitySettings.renderPipeline = desktop;
                    }
                }
                if (!ViaLobby)
                {
                    MatchSetup.MapId="fossil-basin";MatchSetup.ModeId="demo";MatchSetup.FromLobby=false;
                }
                phase=0;lobbyStage=0;valid=true;report="";deadline=EditorApplication.timeSinceStartup+120;
                EditorApplication.update+=Step;
            }
            if(state!=PlayModeStateChange.EnteredEditMode)return;
            int previousQuality = SessionState.GetInt(Key+".previousQuality",-1);
            if (previousQuality >= 0)
            {
                QualitySettings.SetQualityLevel(previousQuality,true);
                string previousPipeline = SessionState.GetString(Key+".previousPipeline","");
                QualitySettings.renderPipeline = string.IsNullOrEmpty(previousPipeline)
                    ? null : AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(previousPipeline);
                SessionState.EraseInt(Key+".previousQuality");
                SessionState.EraseString(Key+".previousPipeline");
            }
            SessionState.EraseBool(Key);
            MatchSetup.FromLobby=SessionState.GetBool(Key+".savedFromLobby",false);
            MatchSetup.MapId=SessionState.GetString(Key+".savedMap",MatchSetup.MapId);
            MatchSetup.ModeId=SessionState.GetString(Key+".savedMode",MatchSetup.ModeId);
            int code=SessionState.GetInt(Key+".result",2);
            if(string.IsNullOrEmpty(SessionState.GetString("DJWarm.id","")))EditorApplication.Exit(code);
            else {Directory.CreateDirectory("Logs/Warm");File.WriteAllText("Logs/Warm/exit.txt",code.ToString());}
        }
        static void Check(bool ok,string label){report+=(ok?"PASS ":"FAIL ")+label+"\n";valid&=ok;}
        static void End()
        {
            GameEvents.Pushed -= ObserveBridgeHit;
            GameEvents.Pushed -= ObserveCoverageImpulse;
            if(coverageMeteor){coverageMeteor.End();UnityEngine.Object.Destroy(coverageMeteor.gameObject);}
            coverageMeteor=null;
            GameEvents.Eliminated -= ObserveTarFall;
            if (ViaLobby && walker) walker.externallyDriven = false;
            fullQuakeSamples = null;
            fullQuake = null;
            quakeBearingTraces = null;
            File.WriteAllText(Folder+"/checks.txt",report);
            Debug.Log(report);
            SessionState.SetInt(Key+".result",valid?0:2);
            EditorApplication.update-=Step;EditorApplication.ExitPlaymode();
        }
        static void Shot(string name,Vector3 eye,Vector3 look,float fov)
        {
            camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(look-eye));camera.fieldOfView=fov;
            MapLiveCapture.RenderNow(camera,1440,960,Folder+"/"+name+".png");
        }
        static void Wide(string name)=>Shot(name,new Vector3(-.5f,13.6f,-46),new Vector3(0,7.1f,0),34);
        // Exact cameras of the Blender target renders (Concept Rebuild 14, 05 and 06), in map space.
        static void BlenderShot(string name,Vector3 eye,Vector3 look,float fov)=>
            Shot(name,map.transform.TransformPoint(eye),map.transform.TransformPoint(look),fov);
        static void MatchedShots(string suffix)
        {
            BlenderShot("M14-overview"+suffix,new Vector3(-4.2f,24.5f,-73),new Vector3(-4.121f,21.456f,-53.233f),37.98f);
            BlenderShot("M05-camp-eye"+suffix,new Vector3(-3.9f,2.35f,-20.14f),new Vector3(-.573f,12.308f,-3.118f),55.14f);
            BlenderShot("M06-rib-eye"+suffix,new Vector3(-13.1f,21.65f,6.4f),new Vector3(6.77f,22.394f,8.55f),57.26f);
            BlenderShot("M08-waterline"+suffix,new Vector3(-7,.7f,-34),new Vector3(-3,6,0),58);
        }
        static void CaptureMegalodon()=>BlenderShot("M07-megalodon-skull",new Vector3(34,13.6f,-9.6f),new Vector3(39.8f,11.9f,-4),49.55f);
        static void CaptureExpansionSunViews()
        {
            Shot("24-expansion-tower-east",new Vector3(72,20,-34),new Vector3(48,14,-4),56);
            Shot("25-expansion-bronto-west",new Vector3(-28,22,-26),new Vector3(-53,10,7),56);
        }
        static void ObserveCoverageImpulse(GameObject body,Vector3 force)
        {
            if(!coverageMeteor||!coverageMeteor.Active||!body||force.sqrMagnitude<.01f)return;
            var member=body.GetComponent<FossilMember>();
            if(!member)return;
            if(body.name.StartsWith("Brontosaurus ",StringComparison.Ordinal))brontoImpactCount++;
            if(map.transform.InverseTransformPoint(body.transform.position).x>41)eastImpactCount++;
        }

        static void StepMeteorCoverage(float dt)
        {
            if(phase==1)
            {
                if(dt<3)return;
                var bounds=map.PlayableBounds;
                bounds.Expand(.10f);
                var bronto=map.Blocks.Where(body=>body&&body.name.StartsWith("Brontosaurus ",StringComparison.Ordinal)).ToArray();
                Check(bronto.Length==18&&bronto.SelectMany(body=>body.GetComponentsInChildren<BoxCollider>())
                    .All(box=>bounds.Contains(box.bounds.min)&&bounds.Contains(box.bounds.max)),
                    "All Brontosaurus collider extents are inside the actual match disaster area");
                Check(bounds.min.x<-85&&bounds.max.x>69&&bounds.max.y>54,"Bounds include western tail, eastern tower and upper pterosaurs");
                var prefab=DemoDisasters.Prefabs.FirstOrDefault(candidate=>candidate&&candidate.GetComponent<MeteorShowerHazard>());
                Check(prefab,"The live Meteor Shower prefab is available");
                if(!prefab){End();return;}
                coverageMeteor=UnityEngine.Object.Instantiate(prefab).GetComponent<MeteorShowerHazard>();
                coverageMeteor.Configure(coverageMeteor.Parameters.Select(parameter=>parameter.initial).ToArray());
                brontoImpactCount=eastImpactCount=0;
                GameEvents.Pushed+=ObserveCoverageImpulse;
                coverageMeteor.Begin();
                coverageStarted=Time.fixedTime;
                Check(coverageMeteor.Active,"Production meteor simulation starts against the real Extinction world");
                phase++;return;
            }
            if((brontoImpactCount==0||eastImpactCount==0)&&coverageMeteor.Active&&Time.fixedTime-coverageStarted<30)return;
            Check(brontoImpactCount>0,"Actual meteor impact applied force to "+brontoImpactCount+" Brontosaurus members");
            Check(eastImpactCount>0,"Same meteor run also applied force to "+eastImpactCount+" far-east members");
            BlenderShot("Meteor-Bronto-area",new Vector3(-55,31,-24),new Vector3(-55,10,7),57);
            Debug.Log("CAPTURE FILE "+Path.GetFullPath(Folder+"/Meteor-Bronto-area.png"));
            End();
        }

        static void StepSailWake()
        {
            if (phase == 1)
            {
                var swimmers = map.GetComponentsInChildren<FossilBasinSwimmer>();
                sailSwimmer = swimmers.FirstOrDefault(swimmer => swimmer.name == "Circling Spinosaurus");
                if (!sailSwimmer && Time.fixedTime - clock < 15) return;
                Check(sailSwimmer, "Live Extinction Event has its authored Spino swimmer");
                if (!sailSwimmer) { End(); return; }
                var outer = swimmers.FirstOrDefault(swimmer => swimmer.name == "Outer-channel Spinosaurus");
                Check(swimmers.Length == 2 && outer && Vector3.Distance(outer.transform.position, sailSwimmer.transform.position) > 20,
                    "Both authored Spinos occupy separated routes");
                var roars = swimmers.SelectMany(swimmer => swimmer.GetComponentsInChildren<AudioSource>())
                    .Where(source => source.clip && source.clip.name == "Blackwater territorial call").ToArray();
                Check(roars.Length == 2 && roars.All(source => source.minDistance >= 20 && source.maxDistance >= 150),
                    "Each swimmer has its own louder, longer-range spatial roar");

                wakeFoam = wakeSpray = null;
                worstWakeWaterGap = lastWakeSample = 0;
                directionSamples = 0;
                leastWakeHeading = 1;

                report += $"Wake startup: match {MatchSetup.MapId}/{MatchSetup.ModeId}, fixture MVID {typeof(FossilBasinChecks).Assembly.ManifestModule.ModuleVersionId}, runtime MVID {typeof(FossilBasinSwimmer).Assembly.ManifestModule.ModuleVersionId}\n";
                wakePeak = wakeSampleFrames = wakeMarksOverGround = 0;
                sailSwimmer.SamplePose(0);
                firstWake = priorWakeCentre = sailSwimmer.transform.position;
                phase++;
                return;
            }

            if (!wakeFoam)
            {
                var foam = sailSwimmer.transform.Find("Spino sail wake foam");
                if (foam) wakeFoam = foam.GetComponent<ParticleSystem>();
            }
            if (!wakeSpray)
            {
                var spray = sailSwimmer.transform.Find("Spino sail spray");
                if (spray) wakeSpray = spray.GetComponent<ParticleSystem>();
            }
            int count = wakeFoam ? wakeFoam.GetParticles(wakeSamples) : 0;
            float seconds = sailSwimmer.PatrolSeconds;
            if (seconds < 6.3f)
            {
                wakePeak = Mathf.Max(wakePeak, count);
                if (count > 0) wakeSampleFrames++;
                if (count >= 4 && seconds - lastWakeSample >= .18f)
                {
                    Vector3 fresh = Vector3.zero, settled = Vector3.zero;
                    int freshCount = 0, settledCount = 0;
                    for (int i = 0; i < count; i++)
                    {
                        var particle = wakeSamples[i];
                        float age = particle.startLifetime - particle.remainingLifetime;
                        if (age < .17f) { fresh += particle.position; freshCount++; }
                        if (age > .38f) { settled += particle.position; settledCount++; }
                    }
                    var body = sailSwimmer.transform.position;
                    var along = Vector3.ProjectOnPlane(body - priorWakeCentre, Vector3.up).normalized;
                    var trail = freshCount > 0 && settledCount > 0
                        ? Vector3.ProjectOnPlane(fresh / freshCount - settled / settledCount, Vector3.up).normalized
                        : Vector3.zero;
                    if (along.sqrMagnitude > .1f && trail.sqrMagnitude > .1f)
                    {
                        leastWakeHeading = Mathf.Min(leastWakeHeading, Vector3.Dot(along, trail));
                        directionSamples++;
                    }
                    priorWakeCentre = body;
                    lastWakeSample = seconds;
                }
                for (int i = 0; i < count; i++)
                {
                    var at = wakeSamples[i].position;
                    float water = map.WaterHeight(at);
                    worstWakeWaterGap = Mathf.Max(worstWakeWaterGap, Mathf.Abs(at.y - water - .09f));
                    int groundMask = ~((1 << Layers.Block) | (1 << Layers.Survivor) | (1 << Layers.Surface));
                    at.y = water + .05f;
                    if (Physics.Raycast(at, Vector3.down, out var ground, .55f, groundMask, QueryTriggerInteraction.Ignore) && !ground.rigidbody)
                        wakeMarksOverGround++;
                }
            }
            if (phase == 2 && seconds > 2f)
            {
                Check(wakeFoam && count >= 2, "Fin-only moving patrol emits visible pooled foam");
                var sea = map.transform.Find("Circling Spinosaurus · bow, hull and Kelvin waves");
                var displacement = sea ? sea.GetComponent<MeshFilter>().sharedMesh : null;
                Check(sea && sea.gameObject.activeInHierarchy && displacement && displacement.bounds.max.z > 2 &&
                    displacement.bounds.min.z < -6 && displacement.bounds.size.x > 4,
                    "The moving Spino has a raised bow, hull-side and divergent stern surface footprint");

                var renderer = wakeFoam ? wakeFoam.GetComponent<ParticleSystemRenderer>() : null;
                Check(renderer && renderer.enabled && renderer.sharedMaterial && renderer.sharedMaterial.shader.isSupported &&
                    renderer.renderMode == ParticleSystemRenderMode.HorizontalBillboard &&
                    wakeFoam.main.simulationSpace == ParticleSystemSimulationSpace.World && wakeFoam.main.maxParticles == 24,
                    "Wake is a capped world-space surface renderer using the supported foam shader");
                Check(wakeSpray && wakeSpray.particleCount > 0 && wakeSpray.main.maxParticles == 16,
                    "The live moving fin emits low capped spray alongside the foam");
                var crest = SailCrestRelativeToWater();
                float torsoDepth = map.WaterHeight(sailSwimmer.PelvisPosition) - sailSwimmer.PelvisPosition.y;
                var sprayRenderer = wakeSpray ? wakeSpray.GetComponent<ParticleSystemRenderer>() : null;
                float water = map.WaterHeight(sailSwimmer.transform.position);
                bool clipping = renderer && sprayRenderer && new[] {renderer, sprayRenderer}.All(r =>
                    r.sharedMaterial.GetFloat("_ClipAtSurface") == 1f && Mathf.Abs(r.sharedMaterial.GetFloat("_Waterline") - water) < .02f);
                Check(clipping, "Both dedicated wake materials are armed with this map's waterline");
                Check(crest > .12f && crest < 8f && torsoDepth > .08f,
                    $"The authored pelvis-mounted sail crest clears the water while the pelvis stays submerged (crest {crest:F2} m, pelvis depth {torsoDepth:F2} m)");
                CaptureSailWake("Sail-wake-early", false);
                CaptureSailWake("Sail-wake-underwater", true);
                phase++;
            }
            if (phase == 3 && seconds > 4.7f)
            {
                Check(count >= 2 && Vector3.Distance(firstWake, sailSwimmer.transform.position) > 5,
                    "Wake continues along the moving patrol route");
                CaptureSailWake("Sail-wake-late", false);
                phase++;
            }
            if (seconds < 7.6f) return;
            Check(directionSamples >= 5 && leastWakeHeading > .15f,
                $"World-space wake trails the moving fin along its swimming direction ({directionSamples} samples, least dot product {leastWakeHeading:F2})");
            Check(wakeSampleFrames >= 6 && worstWakeWaterGap < .04f && wakePeak <= 24,
                $"Live wake stays just over the water surface (frames={wakeSampleFrames}, gap={worstWakeWaterGap:F3} m, peak={wakePeak})");
            Check(wakeMarksOverGround == 0, $"No foam centers leave open water ({wakeMarksOverGround} over shallow ground)");
            Check(wakeFoam && count == 0 && wakeSpray && wakeSpray.particleCount == 0,
                "Sail-only foam and spray have cleared after the swimmer leaves that phase");
            ProbeFullySubmerged();
            End();
        }

        static float SailCrestRelativeToWater()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(FossilBasinSwimmer);
            var bone = (Transform)type.GetField("pelvis", flags).GetValue(sailSwimmer);
            var local = (Vector3)type.GetField("sailTipLocal", flags).GetValue(sailSwimmer);
            var tip = bone.TransformPoint(local);
            return tip.y - map.WaterHeight(tip);
        }

        static void ProbeFullySubmerged()
        {
            // Stage the entire rig deep in the actual map while keeping its production patrol phase.
            sailSwimmer.SamplePose(2.8f);
            var at = sailSwimmer.transform.position;
            var bounds = sailSwimmer.GetComponentInChildren<SkinnedMeshRenderer>().bounds;
            float skinRelativeTop = bounds.max.y - map.WaterHeight(bounds.center);
            float depth = Mathf.Max(8f, skinRelativeTop + 2f);
            var method = typeof(FossilBasinSwimmer).GetMethod("SampleSailWake",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            try
            {
                sailSwimmer.transform.position = at - Vector3.up * depth;
                float crest = SailCrestRelativeToWater();
                method.Invoke(sailSwimmer, new object[] { 3f, 3f, true, sailSwimmer.transform.right });
                Check(skinRelativeTop - depth < -.25f && crest < -.25f && wakeFoam.particleCount == 0 && wakeSpray.particleCount == 0,
                    $"The fully submerged rig emits no surface foam or spray (crest {crest:F2} m)");
                var bubbleObject = sailSwimmer.transform.Find("Spino submerged spine bubbles");
                var bubbles = bubbleObject ? bubbleObject.GetComponent<ParticleSystem>() : null;
                var particles = new ParticleSystem.Particle[24];
                int count = bubbles ? bubbles.GetParticles(particles) : 0;
                Check(count >= 2 && particles.Take(count).All(p => p.position.y < map.WaterHeight(p.position)),
                    $"The staged submerged spine emits a two-sided trail below the waterline ({count} active bubbles)");
            }
            finally { sailSwimmer.transform.position = at; }
        }

        static void CaptureSailWake(string name, bool underwater)
        {
            var at = sailSwimmer.transform.position;
            var inward = Vector3.ProjectOnPlane(map.Center - at, Vector3.up).normalized;
            var eye = at + inward * 14 + Vector3.up * 4;
            if (underwater) eye.y = map.WaterHeight(eye) - 1.4f;
            var focus = at + Vector3.up * .70f;
            camera.GetUniversalAdditionalCameraData().allowXRRendering = false;
            var foam = wakeFoam.GetComponent<ParticleSystemRenderer>();
            var spray = wakeSpray.GetComponent<ParticleSystemRenderer>();
            Shot(name, eye, focus, 48);
            try
            {
                foam.enabled = spray.enabled = false;
                Shot(name + "-effects-hidden", eye, focus, 48);
            }
            finally { foam.enabled = spray.enabled = true; }
            var enabled = new Texture2D(2, 2, TextureFormat.RGB24, false);
            var hidden = new Texture2D(2, 2, TextureFormat.RGB24, false);
            try
            {
                enabled.LoadImage(File.ReadAllBytes(Folder + "/" + name + ".png"));
                hidden.LoadImage(File.ReadAllBytes(Folder + "/" + name + "-effects-hidden.png"));
                var pixels = enabled.GetPixels32(); var control = hidden.GetPixels32();
                int changed = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    var a = pixels[i]; var b = control[i];
                    if (Math.Abs(a.r-b.r) + Math.Abs(a.g-b.g) + Math.Abs(a.b-b.b) > 24) changed++;
                }
                Check(underwater ? changed <= 5 : changed >= 25,
                    $"{name}: {changed} pixels differ from its same-frame image with foam and spray hidden");
            }
            finally { UnityEngine.Object.Destroy(enabled); UnityEngine.Object.Destroy(hidden); }
        }

        static void StepMatchedReference(float dt)
        {
            if(dt<=3)return;
            var liveCamera = Services.Session.ActiveCamera;
            if (liveCamera) camera.farClipPlane = liveCamera.farClipPlane;
            Check(liveCamera && camera.farClipPlane >= 630f,
                $"reference camera covers the offshore horizon at the live {camera.farClipPlane:G} m clipping distance");
            var skull=map.Blocks.FirstOrDefault(body=>body.name=="Shark skull and upper teeth");
            var renderer=skull?skull.GetComponentInChildren<MeshRenderer>():null;
            Check(renderer&&renderer.sharedMaterial&&renderer.sharedMaterial.shader.isSupported&&
                renderer.sharedMaterial.shader.name=="DeadlyJenga/Fossil Basin","Megalodon uses supported Fossil lighting");
            Check(renderer && renderer.sharedMaterial && renderer.sharedMaterial.FindPass("DepthNormals") >= 0,
                "Fossil surfaces provide depth normals for contact shading");
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Check(pipeline && pipeline.shadowCascadeCount == 4 && pipeline.shadowDistance >= 115,
                $"desktop sun shadows cover the matched overview ({pipeline?.name}, {pipeline?.shadowCascadeCount} cascades, {pipeline?.shadowDistance} m)");
            float drift=map.Blocks.Select((body,i)=>Vector3.Distance(body.position,initial[i])).Max();
            Check(drift<.7f,"reference scene settled; maximum body travel "+drift);
            BlenderShot("M15-rooftop-pterosaurs",new Vector3(46,52,-23),new Vector3(47,49,-4),45);
            BlenderShot("M16-brontosaurus-gangway",new Vector3(-26,20,-2),new Vector3(-40,17,7),52);
            CaptureMegalodon();
            MatchedShots("");
            BlenderShot("M09-rib-balcony-fight",new Vector3(-10.73f,24.03f,2.97f),new Vector3(2.6f,23.8f,8.1f),62);
            BlenderShot("M10-catwalk-sunset",new Vector3(17.45f,16.98f,7.2f),new Vector3(-8.38f,19.2f,22.11f),62);
            BlenderShot("M11-camp-offshore-cay",new Vector3(-3.9f,2.35f,-20.14f),new Vector3(-20f,4f,-42f),62);
            var islands = map.transform.Find("Jurassic offshore islands");
            var profiles = islands ? islands.GetComponent<MeshRenderer>() : null;
            var islandMesh = islands ? islands.GetComponent<MeshFilter>()?.sharedMesh : null;
            var arcCoordinates = new List<Vector3>();
            if (islandMesh) islandMesh.GetUVs(1, arcCoordinates);
            int stripCount = arcCoordinates.Count(point => point.x == 0 && point.y == 0);
            Check(profiles && profiles.enabled && profiles.sharedMaterial && profiles.sharedMaterial.mainTexture &&
                profiles.sharedMaterial.shader.name == "Candy Tropical/Far Horizon Strip" &&
                profiles.sharedMaterial.GetFloat("_FootFade") >= .25f &&
                islandMesh && islandMesh.subMeshCount == 1 && stripCount == 7,
                $"seven curved offshore island strips rendered by one textured mesh (found {stripCount})");
            CaptureExpansionSunViews();
            End();
        }
        static void StepFaceoff(float dt)
        {
            if(phase==1&&dt>3)
            {
                var bodies=map.Blocks;
                Check(bodies.Count>500,"expanded Blender member count "+bodies.Count);
                float worst=bodies.Select((body,i)=>Vector3.Distance(body.position,initial[i])).Max();
                Check(worst<.7f,"unloaded maximum travel "+worst);
                foreach(var item in bodies.Select((b,i)=>(b,travel:Vector3.Distance(b.position,initial[i]))).OrderByDescending(x=>x.travel).Take(8))
                    report+=item.b.name+" travel "+item.travel+" at "+item.b.position+"\n";
                report+="Joints remaining "+map.GetComponentsInChildren<Joint>().Length+"\n";
                // Renders, bot spawn and the pull get their own time budget after the settle.
                deadline=EditorApplication.timeSinceStartup+200;
                var spawn=map.SafeSpawnPoint();
                // A foot-sized probe: deck centres can sit on the thin seam between two stones.
                Check(Physics.SphereCast(spawn+Vector3.up*.4f,.15f,Vector3.down,out var bearing,.7f,1<<Layers.Block)&&bearing.normal.y>.86f,
                    "survivor spawn has flat bearing at "+spawn);
                var skull=bodies.First(body=>body.name=="Rex skull");
                Check(skull.GetComponentInChildren<MeshFilter>().sharedMesh.vertexCount>500,"imported Rex skull mesh");
                Check(Climbables.TryGet(skull.GetComponentInChildren<Collider>(),out var climbable)&&climbable.Body==skull,
                    "imported fossil has moving climb collider");
                foreach(string route in new[]{"West apron to tail cross-span","East apron to main switchback"})
                    Check(bodies.Any(b=>b.name=="Teal flight "+route),"main route "+route);
                var survivor=Services.Session.Player?.gameObject.GetComponent<CastleSurvivor>();
                Check(survivor,"desktop survivor motor present");
                if(survivor)
                {
                    survivor.Place(spawn,Quaternion.identity);
                    survivor.externallyDriven=true;
                    for(int i=0;i<20;i++)survivor.Simulate(Vector2.right,false,.02f);
                    Check(survivor.transform.position.y>map.WaterHeight(survivor.transform.position),"survivor starts above tar and receives movement");
                    survivor.externallyDriven=false;
                }
                var bots=Services.Session.SurvivorBots;
                bots.Running=true;Check(bots.SpawnOne(),"survivor bot spawn");
                Shot("21-faceoff-wide",new Vector3(-4,25,-84),new Vector3(-4,12,1),37);
                Shot("22-faceoff-camp",new Vector3(1,2.38f,-20),new Vector3(-9,10,-6),64);
                CaptureExpansionSunViews();
                CaptureMegalodon();
                MatchedShots("");
                float maxDrift=map.Blocks.Select((b,i)=>Vector3.Distance(b.position,initial[i])).Max();
                Check(maxDrift<.7f,"unloaded maximum body travel "+maxDrift);
                foreach(string expName in new[]{"Shark skull and upper teeth","Pterodactyl torso","Pterodactyl cradle","Brontosaurus skull","Egg nest"})
                {
                    var expBody=bodies.FirstOrDefault(b=>b.name==expName);
                    Check(expBody,"expansion member present: "+expName);
                    var mr=expBody?expBody.GetComponentInChildren<MeshRenderer>():null;
                    var mf=expBody?expBody.GetComponentInChildren<MeshFilter>():null;
                    Check(mf&&mf.sharedMesh&&mf.sharedMesh.vertexCount>10&&mr&&mr.sharedMaterial&&mr.sharedMaterial.shader.isSupported,"expansion mesh and shader valid: "+expName);
                }
                var probe=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                probe.transform.position=new Vector3(35,.8f,-2);
                probe.transform.localScale=Vector3.one*.3f;
                probe.AddComponent<Rigidbody>();dummy=probe.AddComponent<TestDummy>();
                // Knock out the top unit of all four posts under the Triceratops rear foot.
                outerPosts=bodies.Where(b=>b.name.StartsWith("B5")&&b.name.Contains(" pier "))
                    .GroupBy(b=>b.name.Substring(0,b.name.LastIndexOf('/')))
                    .Select(g=>g.OrderByDescending(b=>b.position.y).First())
                    .OrderByDescending(b=>b.position.x).Take(4).Select(b=>b.GetComponent<FossilMember>()).ToArray();
                pullIndex=0;pulled=outerPosts[0];
                foot=bodies.Where(b=>b.name.StartsWith("Triceratops tarsals")).OrderByDescending(b=>b.position.x).First();
                footBefore=foot.position;
                westRefuge=bodies.First(b=>b.name.StartsWith("A1")&&b.name.Contains(" deck "));
                westBefore=westRefuge.position;grab=pulled.Body.worldCenterOfMass;
                Check(pulled.TryStartGrab(camera.gameObject,grab),"grab Triceratops outer bearing");
                clock=Time.fixedTime;phase=2;return;
            }
            if(phase==2)
            {
                pulled.Hold(grab+Vector3.right*Mathf.Min(6,dt*5));
                if(dt<1.5f)return;
                pulled.Release();
                Check(Vector3.Distance(grab,pulled.Body.worldCenterOfMass)>.6f,"pull moves outer bearing "+pulled.name);
                if(++pullIndex<outerPosts.Length)
                {
                    pulled=outerPosts[pullIndex];grab=pulled.Body.worldCenterOfMass;
                    Check(pulled.TryStartGrab(camera.gameObject,grab),"grab next bearing "+pulled.name);
                    clock=Time.fixedTime;return;
                }
                clock=Time.fixedTime;phase=3;return;
            }
            if(phase==3&&dt>2)
            {
                Check(dummy.Health==0,"lethal tar contact");
                Check(footBefore.y-foot.position.y>.22f,"Triceratops foot drops after bearing pull: "+(footBefore.y-foot.position.y));
                Check(westRefuge.gameObject.activeSelf&&Vector3.Distance(westRefuge.position,westBefore)<.3f,"west apron survives the east bearing pull");
                Shot("23-faceoff-after-pull",new Vector3(-4,25,-84),new Vector3(-4,12,1),37);
                BlenderShot("M14-overview-after-pull",new Vector3(-4.2f,24.5f,-73),new Vector3(-4.121f,21.456f,-53.233f),37.98f);
                var eggNest=map.Blocks.First(b=>b.name=="Egg nest");
                var brontoSkull=map.Blocks.First(b=>b.name=="Brontosaurus skull");
                towerBefore=eggNest.position;brontoBefore=brontoSkull.position;
                foreach(string targetName in new[]{"L1 column +0/-8 unit 0","L1 column +0/+8 unit 0","Brontosaurus back 1","Brontosaurus right foreleg","Brontosaurus left foreleg"})
                {
                    var tb=map.Blocks.FirstOrDefault(b=>b.name==targetName);
                    Check(tb,"collapse target present: "+targetName);
                    if(tb)tb.GetComponent<FossilMember>().Push(Vector3.right*24,camera.gameObject);
                }
                clock=Time.fixedTime;phase=4;return;
            }
            if(phase==4&&dt>2.5f)
            {
                Shot("26-expansion-tower-collapse",new Vector3(72,20,-34),new Vector3(48,12,-4),56);
                Shot("27-expansion-bronto-collapse",new Vector3(-28,22,-26),new Vector3(-53,8,7),56);
                var eggNest=map.Blocks.First(b=>b.name=="Egg nest");
                var brontoSkull=map.Blocks.First(b=>b.name=="Brontosaurus skull");
                float towerTravel=Vector3.Distance(towerBefore,eggNest.position);
                float brontoTravel=Vector3.Distance(brontoBefore,brontoSkull.position);
                Check(towerTravel>.5f||!eggNest.gameObject.activeSelf,"expansion exhibit tower collapses on column push: "+towerTravel);
                Check(brontoTravel>.5f||!brontoSkull.gameObject.activeSelf,"expansion brontosaurus collapses on push: "+brontoTravel);
                map.Rebuild();
                var respawn=map.SafeSpawnPoint();
                Check(Physics.SphereCast(respawn+Vector3.up*.4f,.2f,Vector3.down,out var rhit,1f,1<<Layers.Block)&&rhit.normal.y>.86f,"post-rebuild respawn has flat bearing at "+respawn);
                End();
            }
        }

        static void Step()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("phase "+phase+" after "+(Time.fixedTime-clock)+" s of physics");
                if (ViaLobby && lobbyStage < 3)
                {
                    StepWestLobby();
                    return;
                }
                if(Services.Session?.SurvivorBots==null)return;
                if(phase==0)
                {
                    Services.Session.HandBots?.Clear();Services.Session.SurvivorBots.AutoFill=false;Services.Session.SurvivorBots.Clear();
                    if (!ViaLobby) MatchSetup.ApplyMap();
                    map=Services.World as FossilBasinMap;
                    if(!map)throw new InvalidOperationException("Game did not select Fossil Basin");
                    initial=map.Blocks.Select(b=>b.position).ToArray();
                    if (SessionState.GetBool(Key+".brontoRepair",false))
                        intactCausewayPins = CausewayBearingCount();
                    report+="Rigid members "+initial.Length+", bearing shapes "+map.GetComponentsInChildren<BoxCollider>().Length+", joints "+map.GetComponentsInChildren<Joint>().Length+"\n";
                    camera=new GameObject("Fossil Basin review camera").AddComponent<Camera>();
                    camera.enabled=false;camera.farClipPlane=400;camera.nearClipPlane=.05f;
                    // Building the map can take minutes on a busy test PC; time the settle from here.
                    deadline=EditorApplication.timeSinceStartup+240;
                    clock=Time.fixedTime;phase++;return;
                }
                float dt=Time.fixedTime-clock;
                if(SessionState.GetBool(Key+".brontoRepair",false)){StepBrontoRepair(dt);return;}
                if(SessionState.GetBool(Key+".reference",false)){StepMatchedReference(dt);return;}
                if(SessionState.GetBool(Key+".faceoff",false)){StepFaceoff(dt);return;}
                if(SessionState.GetBool(Key+".meteorCoverage",false)){StepMeteorCoverage(dt);return;}
                if(SessionState.GetBool(Key+".sailWake",false)){StepSailWake();return;}
                if (phase == 3 && SessionState.GetBool(Key+".scenery", false))
                {
                    var swimmer = map.GetComponentInChildren<DeadlyJenga.Presentation.FossilBasinSwimmer>();
                    float seconds = swimmer.PatrolSeconds;
                    foreach (var source in animalSources)
                        if (source.isPlaying && source.volume > 0) heard.Add(source.clip.name);
                    if (seconds < nextBreachFrame) return;
                    var at = swimmer.transform.position;
                    var eye = at + (map.Center - at).normalized * 21 + Vector3.up * 3;
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at + Vector3.up * 3 - eye));
                    camera.fieldOfView = 54;
                    MapLiveCapture.RenderNow(camera, 640, 360, Folder + "/Breach-" + (breachFrame++).ToString("D3") + ".png");
                    nextBreachFrame = seconds + .09f;
                    if (seconds < 30.4f) return;
                    foreach (string name in animalClips)
                        Check(heard.Contains(name), "spatial patrol source played: " + name);
                    Check(swimmer.WaterImpacts > initialWaterImpacts, "animated body crossings emitted live water effects");
                    Check(breachFrame >= 8, "sampled live breach sequence across approach and entry: " + breachFrame);
                    End();
                    return;
                }
                if(routeBot && routeBot.Motor.Grounded && Vector3.Distance(routeBot.transform.position,BotGoal)<1.8f)botArrived=true;
                if(phase==1&&dt>.05f)
                {
                    var all=map.GetComponentsInChildren<FixedJoint>();
                    var gap=all.Select(j=>Vector3.Distance(j.transform.TransformPoint(j.anchor),j.connectedBody.transform.TransformPoint(j.connectedAnchor))).DefaultIfEmpty(0).Max();
                    report+="First physics frames: joints "+all.Length+", largest socket gap "+gap+"\n";
                    Wide("01-authored");phase++;return;
                }
                if(phase==2&&dt>3)
                {
                    if(SessionState.GetBool(Key+".scenery",false))
                    {
                        var decor=map.GetComponent<DeadlyJenga.Presentation.FossilBasinScenery>();
                        var ambience = map.GetComponent<DeadlyJenga.CandyAudio.ExtinctionSoundscape>();
                        var emitters = ambience ? map.GetComponentsInChildren<AudioSource>()
                            .Where(source => source.transform.parent == map.transform && source.clip).ToArray() : Array.Empty<AudioSource>();
                        Check(emitters.Count(s => s.loop && s.spatialBlend == 0 && s.clip.name == "Dusk air") == 1 &&
                            emitters.Count(s => s.loop && s.spatialBlend == 1 && s.clip.name == "Tar shore") == 3,
                            "dusk bed and three positional tar shores bound");
                        Check(emitters.Any(s => !s.loop && s.spatialBlend == 1 && s.clip.name == "Island antiphony") &&
                            emitters.Any(s => !s.loop && s.spatialBlend == 1 && s.clip.name == "Blackwater entry"),
                            "offshore calls and entry impact have spatial clips");
                        var cue = DeadlyJenga.CandyAudio.CandyAudioDefaults.Find(DeadlyJenga.CandyAudio.CandySound.LastLightOverTheBasin);
                        var score = cue?.variants?.FirstOrDefault();
                        var engine = DeadlyJenga.CandyAudio.CandyAudioEngine.Instance;
                        Check(score && score.channels == 2 && Mathf.Abs(score.length - 180f) < .05f &&
                            engine && engine.GetComponentsInChildren<AudioSource>().Any(s => s.clip == score && s.loop && s.isPlaying) &&
                            emitters.Any(s => s.loop && s.isPlaying),
                            "full Fire in the Sky loops concurrently with the map ambience");
                        var water=map.gameObject.scene.GetRootGameObjects()
                            .SelectMany(root=>root.GetComponentsInChildren<DeadlyJenga.CandyArt.CandyOceanSurface>())
                            .FirstOrDefault(o=>o.GetComponent<Renderer>().sharedMaterial==decor.tar);
                        Check(water && water.GetComponent<MeshFilter>().sharedMesh && !water.GetComponent<Renderer>().forceRenderingOff,
                            "castle wave mesh renders the Fossil Basin tar material");
                        Check(RenderSettings.skybox==decor.sky && decor.sky.GetTexture("_MainTex"),"Jurassic sunset panorama bound");
                        Wide("07-jurassic-wide");
                        Shot("08-jurassic-waterline",new Vector3(1,2.2f,-12.2f),new Vector3(-27,4,28),66);
                        var swimmer=map.GetComponentInChildren<DeadlyJenga.Presentation.FossilBasinSwimmer>();
                        var skin = swimmer ? swimmer.GetComponentInChildren<SkinnedMeshRenderer>() : null;
                        Check(skin && skin.sharedMesh && skin.bones.Length >= 18 &&
                            skin.sharedMaterial == decor.swimmerSkin && skin.sharedMaterial.shader.isSupported,
                            "Blender skinned Spinosaurus and production hide");
                        if (swimmer && skin)
                        {
                            Check(!swimmer.GetComponentInChildren<Collider>() && !swimmer.GetComponentInChildren<Rigidbody>(),
                                "orbit has no gameplay collision or physics bodies");
                            foreach (var sample in new[] { (4f,"09-sail"), (10.8f,"10-claw-rake"), (17.6f,"11-rear-call"),
                                (27.9f,"12-breach-apex"), (29.2f,"13-nose-entry") })
                            {
                                swimmer.SamplePose(sample.Item1);
                                var at = swimmer.transform.position;
                                float height = swimmer.PelvisPosition.y - map.WaterHeight(at);
                                if (sample.Item1 == 27.9f) Check(height > 4, "baked pelvis clears water at apex: " + height);
                                if (sample.Item1 == 4 || sample.Item1 == 29.2f) Check(height < 0, "pelvis submerged at " + sample.Item2);
                                var eye = at + (map.Center - at).normalized * 21 + Vector3.up * 3;
                                Shot(sample.Item2, eye, at + Vector3.up * (sample.Item1 == 27.9f ? 5 : 1.5f), 54);
                            }
                            animalSources = map.GetComponentsInChildren<AudioSource>()
                                .Where(s => s.clip && s.spatialBlend == 1 && animalClips.Contains(s.clip.name)).ToArray();
                            heard.Clear();
                            swimmer.SamplePose(0);
                            breachFrame = 0;
                            initialWaterImpacts = swimmer.WaterImpacts;
                            nextBreachFrame = 25.4f;
                            phase = 3;
                            return;
                        }
                        End();return;
                    }
                    float worst=map.Blocks.Select((b,i)=>Vector3.Distance(b.position,initial[i])).Max();
                    Check(worst<.7f,"unloaded maximum body travel "+worst);
                    foreach(var item in map.Blocks.Select((b,i)=>(b,travel:Vector3.Distance(b.position,initial[i]))).OrderByDescending(x=>x.travel).Take(8))
                        report+=item.b.name+" travel "+item.travel+" at "+item.b.position+"\n";
                    Wide("02-settled");
                    Shot("24-expansion-tower-east",new Vector3(72,20,-34),new Vector3(48,14,-4),56);
                    Shot("25-expansion-bronto-west",new Vector3(-28,22,-26),new Vector3(-53,10,7),56);
                    foreach(string expName in new[]{"Shark skull and upper teeth","Pterodactyl torso","Pterodactyl cradle","Brontosaurus skull","Egg nest"})
                    {
                        var expBody=map.Blocks.FirstOrDefault(b=>b.name==expName);
                        Check(expBody,"expansion member present: "+expName);
                        var mr=expBody?expBody.GetComponentInChildren<MeshRenderer>():null;
                        var mf=expBody?expBody.GetComponentInChildren<MeshFilter>():null;
                        Check(mf&&mf.sharedMesh&&mf.sharedMesh.vertexCount>10&&mr&&mr.sharedMaterial&&mr.sharedMaterial.shader.isSupported,"expansion mesh and shader valid: "+expName);
                    }
                    Shot("03-apron-eye",new Vector3(1,2.1f,-12.2f),new Vector3(-4,7,0),70);
                    Shot("04-rib-eye",new Vector3(-11,12.5f,11),new Vector3(2,12,3),70);
                    var spawn=map.SafeSpawnPoint();
                    Check(Physics.Raycast(spawn+Vector3.up*.25f,Vector3.down,out var hit,.7f,1<<Layers.Block)&&hit.normal.y>.86f,"spawn has bearing");
                    Check(!Physics.CheckCapsule(spawn+Vector3.up*.22f,spawn+Vector3.up*1.05f,.20f,1<<Layers.Block),"spawn capsule clearance");
                    var plate=map.Blocks.First(b=>b.name=="Stegosaurus vertebra and ribs 4");
                    Check(Climbables.TryGet(plate.GetComponentInChildren<Collider>(),out var grip)&&grip.CanClimb&&grip.Body==plate,"bone resolves to moving climbing anchor");
                    var bots=Services.Session.SurvivorBots;bots.Running=true;
                    var bot=bots.SpawnOne();Check(bot!=null,"game spawned survivor bot");
                    if(bot)
                    {
                        routeBot=bot.GetComponent<CastleBotBrain>();botArrived=false;
                        if(routeBot)
                        {
                            routeBot.Motor.Place(new Vector3(-8.4f,1.08f,-9.1f),Quaternion.identity);
                            routeBot.SetJourneyDestination(BotGoal,40);
                        }
                    }
                    var probe=GameObject.CreatePrimitive(PrimitiveType.Sphere);probe.name="Tar probe";probe.transform.position=new Vector3(19,.85f,0);
                    probe.transform.localScale=Vector3.one*.3f;probe.AddComponent<Rigidbody>();dummy=probe.AddComponent<TestDummy>();
                    walker=Services.Session.Player?.gameObject.GetComponent<CastleSurvivor>();
                    if(walker)
                    {
                        walker.externallyDriven=true;
                        walker.Place(new Vector3(7,1.12f,-9),Quaternion.identity);
                        destination=new Vector3(7.8f,2.8f,-2.5f);walkStage=0;
                        phase=20;lastWalk=clock=Time.fixedTime;return;
                    }
                    Check(false,"survivor motor available");clock=Time.fixedTime;phase++;return;
                }
                if(phase==20)
                {
                    var flat=Vector3.ProjectOnPlane(destination-walker.transform.position,Vector3.up);
                    var forward=walker.MovementForward;
                    var input=new Vector2(Vector3.Dot(flat.normalized,Vector3.Cross(Vector3.up,forward)),Vector3.Dot(flat.normalized,forward));
                    float elapsed=Time.fixedTime-lastWalk;lastWalk=Time.fixedTime;
                    while(elapsed>.001f){float step=Mathf.Min(.025f,elapsed);walker.Simulate(input,false,step);elapsed-=step;}
                    if(flat.magnitude>.55f && dt<10)return;
                    Check(flat.magnitude<=.55f && Mathf.Abs(walker.transform.position.y-destination.y)<.45f,
                        "real survivor walked flight "+walkStage+" endpoint "+walker.transform.position);
                    if(walkStage++==0){destination=new Vector3(14,4.9f,2);clock=Time.fixedTime;return;}
                    CheckClimb();walker.externallyDriven=false;clock=Time.fixedTime;phase=21;return;
                }
                if(phase==21)
                {
                    if(!botArrived&&routeBot&&dt<12)return;
                    Check(botArrived,"actual bot crossed apron to west landing; last position "+(routeBot?routeBot.transform.position.ToString():"missing"));
                    phase=3;clock=Time.fixedTime;return;
                }
                if(phase==3&&dt>1.5f)
                {
                    Check(dummy.Health==0,"tar eliminated falling damageable");
                    foot=map.Blocks.Where(b=>b.name.StartsWith("Triceratops tarsals")).OrderByDescending(b=>b.position.x).First();
                    footBefore=foot.position;
                    westRefuge=map.Blocks.First(b=>b.name.StartsWith("West switchback deck"));
                    westBefore=westRefuge.position;
                    float loaded=map.Blocks.Select((body,i)=>Vector3.Distance(body.position,initial[i])).Max();
                    Check(loaded<.75f,"intact stability after player and bot loading; worst travel "+loaded);
                    pulled=map.Blocks.Where(b=>b.name.StartsWith("Triceratops rear foot pier 1/-1/"))
                        .OrderByDescending(b=>b.position.y).First().GetComponent<FossilMember>();
                    grab=pulled.Body.worldCenterOfMass;
                    Check(pulled.TryStartGrab(camera.gameObject,grab),"grab outer Triceratops rear-foot bearing");
                    clock=Time.fixedTime;phase++;return;
                }
                if(phase==4)
                {
                    pulled.Hold(grab+Vector3.right*Mathf.Min(5,dt*6));
                    if(dt<1)return;
                    pulled.Release();
                    Check(Vector3.Distance(grab,pulled.Body.worldCenterOfMass)>.8f,"single pier physically withdrawn");
                    Wide("05-pull");
                    foreach(var b in map.Blocks.Where(b=>b.name.StartsWith("Triceratops rear foot pier")&&b!=pulled.Body))
                        b.GetComponent<FossilMember>().Push(Vector3.right*10,camera.gameObject);
                    clock=Time.fixedTime;phase++;return;
                }
                if(phase==5&&dt>2)
                {
                    Wide("06-foot-loss");
                    Check(footBefore.y-foot.position.y>.3f,"foot drop after loss of bearings "+(footBefore.y-foot.position.y));
                    Check(westRefuge.gameObject.activeSelf && Vector3.Distance(westRefuge.position,westBefore)<.30f,
                        "independent western route survives eastern pier loss");
                    var eggNest=map.Blocks.First(b=>b.name=="Egg nest");
                    var brontoSkull=map.Blocks.First(b=>b.name=="Brontosaurus skull");
                    towerBefore=eggNest.position;brontoBefore=brontoSkull.position;
                    foreach(string targetName in new[]{"L1 column +0/-8 unit 0","L1 column +0/+8 unit 0","Brontosaurus back 1","Brontosaurus right foreleg","Brontosaurus left foreleg"})
                    {
                        var tb=map.Blocks.FirstOrDefault(b=>b.name==targetName);
                        Check(tb,"collapse target present: "+targetName);
                        if(tb)tb.GetComponent<FossilMember>().Push(Vector3.right*24,camera.gameObject);
                    }
                    clock=Time.fixedTime;phase=7;return;
                }
                if(phase==7&&dt>2.5f)
                {
                    Shot("26-expansion-tower-collapse",new Vector3(72,20,-34),new Vector3(48,12,-4),56);
                    Shot("27-expansion-bronto-collapse",new Vector3(-28,22,-26),new Vector3(-53,8,7),56);
                    var eggNest=map.Blocks.First(b=>b.name=="Egg nest");
                    var brontoSkull=map.Blocks.First(b=>b.name=="Brontosaurus skull");
                    float towerTravel=Vector3.Distance(towerBefore,eggNest.position);
                    float brontoTravel=Vector3.Distance(brontoBefore,brontoSkull.position);
                    Check(towerTravel>.5f||!eggNest.gameObject.activeSelf,"expansion exhibit tower collapses on column push: "+towerTravel);
                    Check(brontoTravel>.5f||!brontoSkull.gameObject.activeSelf,"expansion brontosaurus collapses on push: "+brontoTravel);
                    map.Rebuild();
                    var respawn=map.SafeSpawnPoint();
                    Check(Physics.SphereCast(respawn+Vector3.up*.4f,.2f,Vector3.down,out var rhit,1f,1<<Layers.Block)&&rhit.normal.y>.86f,"post-rebuild respawn has flat bearing at "+respawn);
                    File.WriteAllText(Folder+"/desktop.txt",report);
                    peer=FossilBasinPeer.Receive(map,(CastlePlaySession)Services.Session,Check);
                    deadline=EditorApplication.timeSinceStartup+130;phase=6;return;
                }
                if(phase==6&&!peer.MoveNext()){(peer as IDisposable)?.Dispose();End();}
            }
            catch(Exception e){Check(false,e.ToString());End();}
        }

        const string SkullBridge = "Link bridge T rex switchback to brontosaurus skull";
        const string TideCauseway = "Link causeway tide landing to brontosaurus";

        static Rigidbody BodyNamed(string name) => map.Blocks.First(body => body.name == name);

        static bool HasFloor(Vector3 point) => Physics.SphereCast(point + Vector3.up * .4f, .14f, Vector3.down,
            out var hit, 1.15f, 1 << Layers.Block, QueryTriggerInteraction.Ignore) && hit.normal.y > .86f &&
            point.y > map.WaterHeight(point) + .2f;

        static bool RouteHasBearing(Rigidbody body, Vector3 start, Vector3 end)
        {
            var shape = body.GetComponentInChildren<BoxCollider>();
            for (int i = 1; i <= 3; i++)
            {
                var p = map.transform.TransformPoint(Vector3.Lerp(start, end, i * .25f));
                if (!shape.Raycast(new Ray(p + Vector3.up, Vector3.down), out var hit, 2) || hit.normal.y < .86f)
                    return false;
            }
            return true;
        }

        static void ObserveBridgeHit(GameObject target, Vector3 _) => bridgeHit |= bridgeTarget && target == bridgeTarget.gameObject;

        static int CausewayBearingCount() => map.Blocks.Where(body => body.name.StartsWith(TideCauseway + " pier "))
            .Sum(body => body.GetComponents<FixedJoint>().Count(joint => joint.connectedBody && joint.connectedBody.isKinematic));

        static void ObserveTarFall(GameObject victim, GameObject _) => tarEliminatedPlayer |= victim == Services.Session.Player.gameObject;

        static void StepBrontoRepair(float dt)
        {
            var session = (CastlePlaySession)Services.Session;
            if (phase == 1)
            {
                if (dt < 8) return;
                float drift = map.Blocks.Select((body, i) => Vector3.Distance(body.position, initial[i])).Max();
                Check(drift < .7f && map.Blocks.All(body => body.gameObject.activeSelf), $"untouched stand, max drift {drift:F3} m");
                Check(HasFloor(map.SafeSpawnPoint()), "intact spawn has safe footing above tar");
                if (FullLobby) MatchedShots("-full-stand");
                Check(intactCausewayPins == 5 && CausewayBearingCount() == intactCausewayPins,
                    "all five low causeway base joints survive the untouched stand");
                var bridge = BodyNamed(SkullBridge);
                var causeway = BodyNamed(TideCauseway);
                Check(bridge.GetComponents<FixedJoint>().Any(joint => joint.connectedBody &&
                    joint.connectedBody.name.StartsWith("R5 ") && !joint.connectedBody.isKinematic), "high link bears on the moving Rex landing");
                Check(causeway.GetComponents<FixedJoint>().Any(joint => joint.connectedBody &&
                    joint.connectedBody.name.StartsWith("B1 ") && !joint.connectedBody.isKinematic), "low link bears on the moving tide landing");
                Check(RouteHasBearing(bridge, new Vector3(-30.8f,18.55f,7.25f), new Vector3(-32.45f,18.55f,7.25f)) &&
                    RouteHasBearing(causeway, new Vector3(-25.9f,3.04f,-7.4f), new Vector3(-46.1f,3.04f,4.6f)),
                    "both west spans retain horizontal walking surfaces at quarter, midpoint and three-quarter marks");
                var foundation = map.GetComponentsInChildren<Rigidbody>().First(body => body.name == "Expansion Bearing Anchor");
                Check(foundation.isKinematic && !foundation.GetComponent<Collider>() && !map.Blocks.Contains(foundation),
                    "intentional seabed anchor is outside the destructible roster and has no walkable collider");
                if (ViaLobby)
                {
                    walker = session.Player.gameObject.GetComponent<CastleSurvivor>();
                    if (FullLobby)
                        Check(walker && walker.Alive && walker.Grounded && walker.StandingSurface &&
                            walker.FootPosition.y > map.WaterHeight(walker.FootPosition) + .2f,
                            $"actual Lobby spawn {session.LastSpawnFeet}, actor {walker?.FootPosition}, bearing {walker?.StandingSurface}");
                    else
                        Check(walker && walker.Alive && HasFloor(walker.transform.position), "Lobby-selected match spawns a live survivor on solid footing");
                    if (!walker) { End(); return; }
                    session.SetMenu(false);
                    walker.externallyDriven = true;
                    walker.InputSuspended = false;
                    westStep = 0;
                    StartWestLeg(new Vector3(-29.7f,18.90f,7.54f));
                    phase = 30;
                    return;
                }
                StartWestQuake(session);
                return;
            }
            if (phase == 30)
            {
                StepWestWalk(session);
                return;
            }
            if (phase == 2)
            {
                for (int i = 0; i < westSamples.Length; i++)
                {
                    ref var sample = ref westSamples[i];
                    if (!sample.body.gameObject.activeInHierarchy) continue;
                    sample.peak = Mathf.Max(sample.peak, Vector3.Distance(sample.start, sample.body.position));
                }
                if (FullLobby && Time.fixedTime > fullQuakeLastSample)
                {
                    fullQuakeLastSample = Time.fixedTime;
                    for (int i = 0; i < fullQuakeSamples.Length; i++)
                    {
                        ref var sample = ref fullQuakeSamples[i];
                        if (!sample.body.gameObject.activeInHierarchy) continue;
                        Vector3 position = sample.body.position;
                        sample.peak = Mathf.Max(sample.peak, Vector3.Distance(sample.start, position));
                        sample.lowestY = Mathf.Min(sample.lowestY, position.y);
                        fullQuakeDeepestActive = Mathf.Max(fullQuakeDeepestActive, map.WaterHeight(position) -
                            sample.body.worldCenterOfMass.y);
                    }
                    foreach (var trace in quakeBearingTraces) trace.Sample(dt);
                }
                if (dt < 10 || (FullLobby && fullQuake && fullQuake.Active)) return;
                if (FullLobby)
                {
                    report += $"QUAKE deepest active debris {fullQuakeDeepestActive:F3} m below the waterline\n";
                    ReportQuakeSector("West expansion", float.NegativeInfinity, -30);
                    ReportQuakeSector("Central excavation", -30, 30);
                    ReportQuakeSector("East expansion", 30, float.PositiveInfinity);
                    ReportEastBearings();
                    foreach (var trace in quakeBearingTraces) report += trace.Describe();
                    MatchedShots("-full-post-quake");
                }
                float bridgeTravel = westSamples.First(sample => sample.body.name == SkullBridge).peak;
                float causewayTravel = westSamples.First(sample => sample.body.name == TideCauseway).peak;
                var piers = westSamples.Where(sample => sample.body.name.StartsWith(TideCauseway + " pier ")).ToArray();
                var forefeet = westSamples.Where(sample => sample.body.name.StartsWith("Front ") && sample.body.name.Contains(" foot platform pier ")).ToArray();
                Check(bridgeTravel > .1f && causewayTravel > .1f,
                    $"stock quake moves both links, bridge {bridgeTravel:F3} m and causeway {causewayTravel:F3} m");
                int pinsAfter = CausewayBearingCount();
                Check(pinsAfter < intactCausewayPins && piers.Any(sample => sample.peak > .1f),
                    $"stock quake breaks a causeway base joint and moves a pier, base joints {intactCausewayPins} -> {pinsAfter}");
                Check(forefeet.Any(sample => sample.peak > .1f), "stock quake moves an exposed forefoot pier");
                int remaining = westSamples.Sum(sample => sample.body.GetComponents<FixedJoint>().Length);
                report += $"QUAKE {westSamples.Count(sample => sample.peak > .03f)}/{westSamples.Length} move >3 cm, joints {westJoints} -> {remaining}\n";
                foreach (var sample in piers.Concat(forefeet))
                    report += $"{sample.body.name}: {sample.peak:F3} m\n";
                DemoDisasters.StopAll(session);
                Check(HasFloor(map.SafeSpawnPoint()), "post-quake spawn selection has safe footing above tar");
                if (ViaLobby)
                {
                    resetRevision = map.Revision;
                    bodyCountBeforeReset = map.Blocks.Count;
                    session.ResetMap();
                }
                else map.Rebuild();
                clock = Time.fixedTime;
                phase++;
                return;
            }
            if (phase == 3)
            {
                if (dt < 3) return;
                if (ViaLobby)
                    Check(map.Revision > resetRevision && map.Blocks.Count == bodyCountBeforeReset &&
                        map.Blocks.All(body => body.gameObject.activeSelf) && CausewayBearingCount() == intactCausewayPins,
                        "session reset restores the whole map and all five western causeway base joints");
                Check(HasFloor(map.SafeSpawnPoint()), "rebuilt respawn selection has safe footing above tar");
                bridgeTarget = BodyNamed(SkullBridge);
                bridgeSeat = bridgeTarget.GetComponent<FixedJoint>();
                hitStart = bridgeTarget.position;
                var feet = map.transform.TransformPoint(new Vector3(-29.7f,18.79f,7.74f));
                var heading = Vector3.ProjectOnPlane(bridgeTarget.position - feet, Vector3.up);
                session.Player.Place(feet, Quaternion.LookRotation(heading));
                Check(session.Modes.GiveEquipment(EquipmentKind.Blaster), "local survivor equips the stock Alien Blaster");
                bridgeHit = false;
                GameEvents.Pushed += ObserveBridgeHit;
                clock = Time.fixedTime;
                phase++;
                return;
            }
            if (phase == 4)
            {
                if (dt < .55f) return;
                var muzzle = ((IModeActor)session.Player).ViewPose.position;
                var aim = (bridgeTarget.worldCenterOfMass - muzzle).normalized;
                Check(Physics.Raycast(muzzle, aim, out var hit, 6, 1 << Layers.Block, QueryTriggerInteraction.Ignore) &&
                    hit.rigidbody == bridgeTarget, "survivor has a clear shot at the rebuilt high link");
                Check(session.Modes.RequestEquipmentAttack(new Pose(muzzle, Quaternion.LookRotation(aim))),
                    "stock Alien Blaster shot accepted by match authority");
                clock = Time.fixedTime;
                phase++;
                return;
            }
            if (phase == 5)
            {
                if (dt < 2) return;
                Check(bridgeHit, "the actual projectile impact applied the gameplay push to the high link");
                float hitTravel = Vector3.Distance(hitStart, bridgeTarget.position);
                Check(!bridgeSeat && hitTravel > .1f, $"targeted survivor hit releases the high link, travel {hitTravel:F3} m");
                tarEliminatedPlayer = false;
                GameEvents.Eliminated += ObserveTarFall;
                session.Player.Place(map.transform.TransformPoint(new Vector3(-65,.26f,-12)), Quaternion.identity);
                clock = Time.fixedTime;
                phase++;
                return;
            }
            Vector3 feetAfter = session.Player.transform.position;
            bool groundedRespawn = FullLobby && walker
                ? walker.Grounded && walker.StandingSurface &&
                    walker.FootPosition.y > map.WaterHeight(walker.FootPosition) + .2f
                : HasFloor(feetAfter);
            bool respawned = tarEliminatedPlayer && session.Player.gameObject.GetComponent<IDamageable>().Health > 0 && groundedRespawn;
            if (!respawned && dt < 10) return;
            Check(tarEliminatedPlayer, "live survivor is eliminated by the tar fall");
            Check(respawned, $"live survivor respawns above tar on solid footing at {feetAfter}");
            End();
        }

        static void StepWestLobby()
        {
            if (lobbyStage == 2)
            {
                if (Services.Session is not CastlePlaySession session || !session ||
                    !session.Modes || session.Modes.Frame?.phase != RoundPhase.Playing ||
                    Services.World is not FossilBasinMap fossil || !fossil || fossil.Blocks.Count == 0 ||
                    session.Player == null) return;
                Check(session.gameObject.scene.name == "Game" && MatchSetup.FromLobby &&
                    session.Modes.Rules.mode == GameModeKind.Demo,
                    "Lobby launch reached the requested Fossil Basin demo in Game.unity");
                lobbyStage = 3;
                return;
            }
            var lobby = IslandLobby.Current;
            if (!lobby || !lobby.Room || !lobby.Room.Catalog || lobby.Player == null) return;
            var room = lobby.Room;
            if (lobbyStage == 0)
            {
                int mode = Array.FindIndex(room.Catalog.modes, item => item.id == "demo");
                int mapIndex = Array.FindIndex(room.Catalog.maps, item => item.id == "fossil-basin");
                Check(mode >= 0 && mapIndex >= 0, "Fossil Basin and demo are available in Lobby match settings");
                if (mode < 0 || mapIndex < 0) { End(); return; }
                room.SelectMode(mode);
                room.SelectMap(mapIndex);
                var setup = room.Setup;
                setup.population = 1;
                setup.hands = 0;
                setup.rules.countdownSeconds = 0;
                setup.rules.automaticDisasters = false;
                room.ConfigureSetup(setup);
                lobbyConfigured = EditorApplication.timeSinceStartup;
                lobbyStage = 1;
                return;
            }
            if (EditorApplication.timeSinceStartup < lobbyConfigured+1 || !room.CanLaunch) return;
            Check(room.Catalog.maps[room.MapIndex].id == "fossil-basin" && room.Catalog.modes[room.ModeIndex].id == "demo",
                "Lobby selection resolves to Fossil Basin and demo before launch");
            room.Launch();
            lobbyStage = 2;
            deadline = EditorApplication.timeSinceStartup+210;
        }

        static readonly (Vector3 feet, string bearing, bool jump)[] WestRoute =
        {
            (new Vector3(-31.55f,18.55f,7.25f), SkullBridge, false),
            (new Vector3(-33.15f,18.04f,7.25f), "Brontosaurus skull", false),
            (new Vector3(-26.55f,3.04f,-7.0f), TideCauseway, false),
            (new Vector3(-36.0f,3.04f,-1.4f), TideCauseway, false),
            (new Vector3(-45.4f,3.04f,4.18f), TideCauseway, false),
            (new Vector3(-46.85f,2.69f,4.23f), "Front left foot platform strip 0", false),
            (new Vector3(-46.7f,2.69f,6.07f), "Front left foot platform strip 0", false),
            (new Vector3(-46.7f,2.69f,8.78f), "Front right foot platform strip 0", true),
            (new Vector3(-46.6f,2.69f,10.24f), "Front right foot platform strip 0", false)
        };

        static void StartWestLeg(Vector3 start)
        {
            var feet = map.transform.TransformPoint(start);
            var heading = Vector3.ProjectOnPlane(map.transform.TransformPoint(WestRoute[westStep].feet)-feet,Vector3.up);
            walker.Place(feet, Quaternion.LookRotation(heading));
            lastWestTick = clock = Time.fixedTime;
        }

        static void StepWestWalk(CastlePlaySession session)
        {
            var target = WestRoute[westStep];
            Vector3 goal = map.transform.TransformPoint(target.feet);
            float elapsed = Time.fixedTime-lastWestTick;
            lastWestTick = Time.fixedTime;
            while (elapsed > .001f)
            {
                Vector3 flat = Vector3.ProjectOnPlane(goal-walker.transform.position,Vector3.up);
                Vector3 forward = walker.MovementForward;
                Vector3 velocityInput = Vector3.ClampMagnitude(flat * 3,1);
                var input = new Vector2(Vector3.Dot(velocityInput,Vector3.Cross(Vector3.up,forward)),
                    Vector3.Dot(velocityInput,forward));
                bool jump = target.jump && !westJumpSent && walker.Grounded;
                westJumpSent |= jump;
                float step = Mathf.Min(.02f,elapsed);
                walker.Simulate(input,jump,step);
                elapsed -= step;
            }
            var error = walker.transform.position-goal;
            var bearing = walker.StandingBody;
            bool arrived = walker.Alive && walker.Grounded && bearing && bearing.name == target.bearing &&
                Vector3.ProjectOnPlane(error,Vector3.up).magnitude <= .24f && Mathf.Abs(error.y) < .35f;
            if (!arrived && walker.Alive && Time.fixedTime-clock < 10) return;
            Check(arrived && (!target.jump || westJumpSent),
                $"west route {westStep+1}/{WestRoute.Length} {target.bearing} at {walker.transform.position}, standing on {(bearing ? bearing.name : "none")}");
            if (!arrived) { End(); return; }
            westStep++;
            westJumpSent = false;
            clock = Time.fixedTime;
            if (westStep == 2)
            {
                StartWestLeg(new Vector3(-25.25f,3.73f,-7.83f));
                return;
            }
            if (westStep < WestRoute.Length) return;
            walker.externallyDriven = false;
            float drift = map.Blocks.Select((body,i) => Vector3.Distance(initial[i],body.position)).Max();
            Check(drift < .7f && CausewayBearingCount() == intactCausewayPins,
                $"west supports stay intact under the live survivor, max drift {drift:F3} m");
            StartWestQuake(session);
        }

        static void ReportQuakeSector(string name, float from, float to)
        {
            var sector = fullQuakeSamples.Where(sample =>
            {
                float x = map.transform.InverseTransformPoint(sample.start).x;
                return x >= from && x < to;
            }).ToArray();
            int mobile = sector.Count(sample => sample.peak > .03f);
            int displaced = sector.Count(sample => sample.peak > 1);
            int before = sector.Sum(sample => sample.joints);
            int after = sector.Sum(sample => sample.body.GetComponents<FixedJoint>().Length);
            Check(sector.Length > 0 && sector.All(sample => !sample.body.isKinematic),
                $"{name}: {sector.Length} destructible bodies are dynamic");
            Check(displaced > 0 && after < before,
                $"{name} stock quake: {mobile}/{sector.Length} move >3 cm, {displaced} move >1 m, joints {before} -> {after}");
        }

        static void ReportEastBearings()
        {
            var eastTargets = new[] { "Link stair Triceratops landing to tower", "Link causeway wharf to tower",
                "L1 column +0/-8 unit 0", "L1 column +0/+8 unit 0", "Egg nest" };
            var bearings = fullQuakeSamples.Where(sample => eastTargets.Contains(sample.body.name) ||
                sample.body.name.StartsWith("Link causeway wharf to tower pier ", StringComparison.Ordinal)).ToArray();
            Check(bearings.Length == 9, $"five named east targets and four causeway piers sampled, found {bearings.Length}");
            foreach (var bearing in bearings)
                report += $"{bearing.body.name}: {bearing.peak:F3} m peak while active, {bearing.start.y - bearing.lowestY:F3} m maximum drop, " +
                    $"joints {bearing.joints} -> {bearing.body.GetComponents<FixedJoint>().Length}\n";
        }

        sealed class QuakeBearingTrace
        {
            readonly Rigidbody body;
            readonly Vector3 start;
            readonly (FixedJoint joint, string endpoint)[] seams;
            Vector3 previousVelocity, peakHorizontalOffset;
            float peakHorizontalSpeed, peakSpeedTime, firstBreakTime = -1;
            string firstBrokenSeam = "";
            Vector3 firstBreakBefore, firstBreakAfter;
            float peakStep, peakStepTime;
            float waterlineTime = -1;
            Vector3 waterlineVelocity;
            Vector3 peakStepBefore, peakStepAfter;

            internal QuakeBearingTrace(Rigidbody body)
            {
                this.body = body;
                start = body.position;
                previousVelocity = body.linearVelocity;
                seams = body.GetComponents<FixedJoint>().Select(joint =>
                    (joint, joint.connectedBody ? joint.connectedBody.name : "world")).ToArray();
            }

            internal void Sample(float elapsed)
            {
                if (!body.gameObject.activeInHierarchy) return;
                Vector3 offset = Vector3.ProjectOnPlane(body.position - start, Vector3.up);
                if (offset.sqrMagnitude > peakHorizontalOffset.sqrMagnitude) peakHorizontalOffset = offset;
                Vector3 velocity = body.linearVelocity;
                Vector3 center = body.worldCenterOfMass;
                if (waterlineTime < 0 && center.y <= map.WaterHeight(center))
                {
                    waterlineTime = elapsed;
                    waterlineVelocity = velocity;
                }
                float horizontalSpeed = Vector3.ProjectOnPlane(velocity, Vector3.up).magnitude;
                if (horizontalSpeed > peakHorizontalSpeed)
                {
                    peakHorizontalSpeed = horizontalSpeed;
                    peakSpeedTime = elapsed;
                }
                float change = (velocity - previousVelocity).magnitude;
                if (change > peakStep)
                {
                    peakStep = change;
                    peakStepTime = elapsed;
                    peakStepBefore = previousVelocity;
                    peakStepAfter = velocity;
                }
                if (firstBreakTime < 0)
                {
                    foreach (var seam in seams)
                    {
                        if (seam.joint) continue;
                        firstBreakTime = elapsed;
                        firstBrokenSeam = seam.endpoint;
                        firstBreakBefore = previousVelocity;
                        firstBreakAfter = velocity;
                        break;
                    }
                }
                previousVelocity = velocity;
            }

            internal string Describe()
            {
                string separation = firstBreakTime < 0 ? "no sampled seam loss" :
                    $"first seam to {firstBrokenSeam} at {firstBreakTime:F2}s, v {firstBreakBefore} -> {firstBreakAfter}";
                string waterline = waterlineTime < 0 ? "no sampled COM crossing" :
                    $"COM crossed the waterline at {waterlineTime:F2}s, v {waterlineVelocity}";
                return $"TRACE {body.name}: horizontal excursion {peakHorizontalOffset}, speed {peakHorizontalSpeed:F2} m/s " +
                    $"at {peakSpeedTime:F2}s; max sampled velocity change {peakStep:F2} m/s at {peakStepTime:F2}s " +
                    $"({peakStepBefore} -> {peakStepAfter}); {separation}; {waterline}; " +
                    $"final COM {body.worldCenterOfMass}, active={body.gameObject.activeInHierarchy}\n";
            }
        }

        static void StartWestQuake(CastlePlaySession session)
        {
            if (FullLobby)
            {
                fullQuakeSamples = map.Blocks.Select(body =>
                    (body, body.position, 0f, body.position.y, body.GetComponents<FixedJoint>().Length)).ToArray();
                var targets = new[] { SkullBridge, TideCauseway, "Link stair Triceratops landing to tower",
                    "Link causeway wharf to tower", "L1 column +0/-8 unit 0", "L1 column +0/+8 unit 0", "Egg nest" };
                quakeBearingTraces = map.Blocks.Where(body => targets.Contains(body.name))
                    .Select(body => new QuakeBearingTrace(body)).ToArray();
                Check(quakeBearingTraces.Length == targets.Length, "all named east and west movement traces initialized");
            }
            westSamples = map.Blocks.Where(body => map.transform.InverseTransformPoint(body.position).x < -30)
                .Select(body => (body, body.position, 0f)).ToArray();
            Check(westSamples.Length >= 139 && westSamples.All(sample => !sample.body.isKinematic),
                $"all {westSamples.Length} west pieces are dynamic");
            westJoints = westSamples.Sum(sample => sample.body.GetComponents<FixedJoint>().Length);
            Check(DemoDisasters.ExecuteForMode(session,"Earthquake"), "stock Earthquake starts through the production session");
            if (FullLobby)
            {
                fullQuake = session.GetComponentsInChildren<EarthquakeHazard>().FirstOrDefault(quake => quake.Active);
                Check(fullQuake, "live stock Earthquake is active for the whole-map sampling window");
                fullQuakeLastSample = Time.fixedTime;
                fullQuakeDeepestActive = 0;
            }
            clock = Time.fixedTime;
            phase = 2;
        }
    }
}
