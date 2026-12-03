using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using DeadlyJenga.Core;
using DeadlyJenga.Core.Testing;
using DeadlyJenga.CastleBots;

namespace DeadlyJenga.CastlePrototype.Editor
{
    public sealed class NavigationClimbStandIn : MonoBehaviour, IClimbable
    {
        public bool CanClimb=>true;
        public float Grip=>1;
        public Transform Anchor=>transform;
        public Rigidbody Body=>GetComponent<Rigidbody>();
        public Transform Visual=>null;
    }

    [InitializeOnLoad]
    public static class BotNavigationValidation
    {
        const string Key="BotNavigationValidation";
        static GameObject fixture;
        static FakeWorldQuery world;
        static CastleBotBrain bot;
        static CastleBotPopulation population;
        static Vector3 goal;
        static double started;
        static double movementStageStart;
        static int stage,failures,carrierStepVaults,carrierStepClimbs;
        static double nextTrace;
        static bool staticCourse, touchedRelay;
        static double targetGroundedSince;
        static Rigidbody fallingBlock;
        static Vector3 debrisOrigin;
        static bool sawEvasion, clearedPath;
        static Transform relay, staticTarget, replacementRelay, staticStart;
        // Observe the finished planner result before the next motor input consumes it.
        sealed class ChangedRelayDriver : ICastleSurvivorDriver
        {
            readonly ICastleSurvivorDriver input;
            readonly FieldInfo plannerField = typeof(CastleBotBrain).GetField("planner", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingFieldException(nameof(CastleBotBrain), "planner");

            public ChangedRelayDriver(ICastleSurvivorDriver input) => this.input = input;

            public CastleBotCommand ReadCommand(CastleSurvivor motor, float dt)
            {
                if (!relayChanged && motor.Grounded && motor.StandingSurface && motor.StandingSurface.transform == staticStart &&
                    plannerField.GetValue(bot) is CastleBotJourneyPlanner planner && planner.Complete)
                {
                    foreach (var landing in planner.Result)
                    {
                        if (landing.surface != relay) continue;
                        report.AppendLine($"Original relay selected before movement at sim={Time.timeAsDouble-movementStageStart:F3}s feet={motor.FootPosition:F3} planned={landing.Point:F3}");
                        relay.gameObject.SetActive(false);
                        replacementRelay.gameObject.SetActive(true);
                        relay = replacementRelay;
                        relayChanged = true;
                        Physics.SyncTransforms();
                        break;
                    }
                }
                return input.ReadCommand(motor, dt);
            }
        }
        static bool relayChanged;
        static readonly StringBuilder report=new StringBuilder();
        static BotNavigationValidation()
        {
            EditorApplication.playModeStateChanged+=state=>
            {
                if(state==PlayModeStateChange.EnteredEditMode&&SessionState.GetBool(Key+"ParityExit",false))
                {
                    SessionState.EraseBool(Key+"ParityExit");
                    int code=SessionState.GetInt(Key+"ParityCode",1);
                    if (!SessionState.GetBool(Key+"Parity", false))
                    {
                        SessionState.EraseBool(Key+"Debris");
                        string scene = SessionState.GetString(Key+"Scene", "");
                        if (!string.IsNullOrEmpty(scene)) EditorSceneManager.OpenScene(scene);
                    }
                    if(!string.IsNullOrEmpty(SessionState.GetString("DJWarm.id","")))
                    {
                        Directory.CreateDirectory("Logs/Warm");File.WriteAllText("Logs/Warm/exit.txt",code.ToString());
                    }
                    else if(Application.isBatchMode)EditorApplication.Exit(code);
                    return;
                }
                if(state!=PlayModeStateChange.EnteredPlayMode||!SessionState.GetBool(Key,false))return;
                if(SessionState.GetBool(Key+"Parity",false)){CheckNearbyParity();return;}
                if (SessionState.GetBool(Key+"Debris",false))
                {
                    try { BeginDebrisTrial(); EditorApplication.update += TickDebris; }
                    catch (Exception error) { FinishDebris(error.ToString()); }
                    return;
                }
                EditorApplication.update+=Tick;
                try{if (SessionState.GetBool(Key+"Static", false)) BuildStaticCourse(); else Build();}catch(Exception error){report.AppendLine(error.ToString());failures++;Finish();}
            };
        }
        public static void RunBatch() => Begin(false);
        public static void RunStaticLedgesBatch() => Begin(true);
        public static void RunTransformedLedgesBatch() => Begin(true, transformed: true);
        public static void RunChangedRelayBatch() => Begin(true, replaceRelay: true);
        public static void RunNearbyParityBatch() => Begin(false,true);
        public static void RunFallingBlockBatch()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Use an idle batch editor for the falling-block trial.");
            SessionState.SetBool(Key+"Debris",true);
            Begin(false);
        }

        static void BeginDebrisTrial()
        {
            Build();
            var floor = new Vector3(0, 0, -15);
            world.playableBounds = new Bounds(floor, new Vector3(26,18,18));
            Box("Debris trial floor", floor, new Vector3(22,.5f,12), Quaternion.identity);
            debrisOrigin = floor + Vector3.up * .31f;
            goal = debrisOrigin + Vector3.right * 8;
            bot.Motor.Teleport(debrisOrigin, Quaternion.identity);
            bot.SetJourneyDestination(goal, 60);
            fallingBlock = Box("Descending block", debrisOrigin + Vector3.up * 6,
                new Vector3(1.5f,.5f,1.5f), Quaternion.identity);
            fallingBlock.isKinematic = false;
            fallingBlock.useGravity = false;
            fallingBlock.linearVelocity = Vector3.down;
            Physics.SyncTransforms();
            CheckProgressiveDebrisScan();
            sawEvasion = clearedPath = false;
            started = EditorApplication.timeSinceStartup;
            nextTrace = 0;
        }

        static void CheckProgressiveDebrisScan()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var scan = (Action)typeof(CastleBotPopulation).GetMethod("UpdateFallingBlockThreats",flags)
                .CreateDelegate(typeof(Action),population);
            var risk = (Func<Vector3,float>)typeof(CastleBotPopulation).GetMethod("DisasterCost",flags)
                .CreateDelegate(typeof(Func<Vector3,float>),population);
            int originalCount = world.blocks.Count;
            while (world.blocks.Count < 192) world.blocks.Add(null);
            var tailFeet = debrisOrigin + Vector3.left * 8;
            var tail = Box("Late scan block",tailFeet+Vector3.up*6,Vector3.one,Quaternion.identity);
            try
            {
                tail.isKinematic = false;
                tail.useGravity = false;
                tail.linearVelocity = Vector3.down;
                scan();
                if (risk(debrisOrigin) <= 1 || risk(tailFeet) >= 1)
                    throw new InvalidOperationException("The first scan must publish the observed block and leave the tail unscanned.");
                scan();
                if (risk(tailFeet) >= 1)
                    throw new InvalidOperationException("A scan exceeded its 96-block slice.");
                scan();
                if (risk(tailFeet) <= 1 || risk(debrisOrigin) <= 1)
                    throw new InvalidOperationException("Finishing the scan lost a descending block.");
            }
            finally
            {
                world.blocks.RemoveRange(originalCount,world.blocks.Count-originalCount);
                UnityEngine.Object.DestroyImmediate(tail.gameObject);
            }
            scan();
            if (risk(tailFeet) >= 1)
                throw new InvalidOperationException("Removed blocks left stale exposure after the world shrank.");
            report.AppendLine("PASS Two real descending bodies in a 193-entry list appear on their observed slices. Removed geometry clears its exposure.");
        }

        static void TickDebris()
        {
            try
            {
                if (!bot || !fallingBlock || !bot.Motor.Alive || bot.Respawning || bot.Respawns > 0)
                    throw new InvalidOperationException("Lost the original live bot or descending block.");
                float lateral = Vector3.ProjectOnPlane(bot.transform.position-debrisOrigin,Vector3.up).magnitude;
                if (bot.CurrentAction == BotActionKind.Evade) sawEvasion = true;
                if (sawEvasion && lateral >= 2 && fallingBlock.position.y > debrisOrigin.y + bot.Motor.Height)
                    clearedPath = true;
                if (Time.time >= nextTrace)
                {
                    nextTrace = Time.time + .25f;
                    report.AppendLine($"t={Time.time:F2} feet={bot.transform.position:F2} debris={fallingBlock.position:F2} action={bot.CurrentAction} trip={bot.TripDestination:F2}");
                }
                if (clearedPath && bot.CurrentAction != BotActionKind.Evade && bot.Motor.Grounded &&
                    Vector3.Distance(bot.transform.position,goal) < .7f)
                { FinishDebris(null); return; }
                if (EditorApplication.timeSinceStartup - started > 55)
                    FinishDebris($"Timed out. Observed evasion={sawEvasion}, cleared before impact={clearedPath}, distance to original goal={Vector3.Distance(bot.transform.position,goal):F2}");
            }
            catch (Exception error) { FinishDebris(error.ToString()); }
        }

        static void FinishDebris(string failure)
        {
            EditorApplication.update -= TickDebris;
            report.AppendLine(failure == null ? "PASS Evaded the descending block before head height and reached the original directed destination on foot." : "FAIL " + failure);
            string id = SessionState.GetString("DJWarm.id","");
            if (!Guid.TryParseExact(id,"N",out _)) id = Guid.NewGuid().ToString("N");
            string directory = Path.Combine("Logs","Validation","NpcFallingBlock",id);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory,"NpcFallingBlock.txt"),report.ToString());
            Debug.Log("NPC EVIDENCE end "+directory);
            SessionState.SetBool(Key,false);
            SessionState.SetBool(Key+"ParityExit",true);
            SessionState.SetInt(Key+"ParityCode",failure == null ? 0 : 1);
            EditorApplication.ExitPlaymode();
        }
        static void Begin(bool withStaticLedges,bool parity=false,bool transformed=false,bool replaceRelay=false)
        {
            SessionState.SetBool(Key+"Static",withStaticLedges);
            SessionState.SetBool(Key+"TransformedLedges",transformed);
            SessionState.SetBool(Key+"ChangedRelay",replaceRelay);
            SessionState.SetBool(Key+"Parity",parity);
            SessionState.SetString(Key+"Scene",UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);
            if(!parity)EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            SessionState.SetBool(Key,true);EditorApplication.EnterPlaymode();
        }

        sealed class NearbyWave : IWaveState
        {
            public WaveFrame Wave => new WaveFrame{active=true,direction=Vector3.forward,width=12,depth=6,height=3,speed=4};
        }

        static void CheckNearbyParity()
        {
            int code=1;
            var oldWorld=Services.World;
            var wave=new NearbyWave();
            try
            {
                Build();Services.World=world;
                bot.Personality.exploration=.6f;
                for(int i=0;i<4;i++)
                {
                    var neighbour=population.SpawnBot();
                    if(!neighbour)throw new InvalidOperationException("Could not populate nearby parity crowd");
                    neighbour.Motor.Teleport(new Vector3(i*.35f-.65f,.31f,2+i*.35f),Quaternion.identity);
                }
                var moving=Box("Moving support",new Vector3(2.6f,.4f,3),new Vector3(2,.7f,2.4f),Quaternion.Euler(0,18,0));
                moving.isKinematic=false;moving.linearVelocity=new Vector3(1,-2,.2f);moving.angularVelocity=Vector3.forward*.7f;
                Tracked.Waves.Add(wave);BotHazardRisk.Reset();Physics.SyncTransforms();

                var optimized=new List<CastleBotLanding>();var reference=new List<CastleBotLanding>();
                for(int i=0;i<2;i++)
                {
                    bool escaping=i==1;
                    if(escaping)typeof(CastleBotNavigation).GetMethod("EscapeLandings",BindingFlags.Static|BindingFlags.NonPublic)
                        .Invoke(null,new object[]{bot,optimized});
                    else CastleBotNavigation.Nearby(bot,optimized);
                    ReferenceNearby(bot,reference,escaping);
                    if(optimized.Count!=reference.Count||optimized.Count<7)throw new InvalidOperationException($"Nearby candidate count differs: {optimized.Count}/{reference.Count}");
                    for(int j=0;j<optimized.Count;j++)
                    {
                        var a=optimized[j];var b=reference[j];
                        if(a.surface!=b.surface||a.body!=b.body||!a.local.Equals(b.local)||!a.score.Equals(b.score)||a.route!=b.route)
                            throw new InvalidOperationException($"Nearby rank {j} differs: {(escaping?"escape":"ordinary")} {a.score:R}/{b.score:R}");
                    }
                    string result=$"PASS {(escaping?"escape":"ordinary")} Nearby parity: {optimized.Count} exact candidate identities, points, scores and order with crowds, moving support and wave risk.";
                    Debug.Log(result);report.AppendLine(result);
                }
                code=0;
            }
            catch(Exception error){Debug.LogError(error);report.AppendLine("FAIL "+error);}
            finally
            {
                Tracked.Waves.Remove(wave);Services.World=oldWorld;BotHazardRisk.Reset();
                File.WriteAllText(ProjectPath.Report("BotNearbyParity.txt"),report.ToString());
                SessionState.SetBool(Key,false);SessionState.SetBool(Key+"Parity",false);
                SessionState.SetBool(Key+"ParityExit",true);SessionState.SetInt(Key+"ParityCode",code);
                EditorApplication.ExitPlaymode();
            }
        }

        static void ReferenceNearby(CastleBotBrain actor,List<CastleBotLanding> candidates,bool escaping)
        {
            var motor=actor.Motor;var feet=motor.transform.position;var pop=actor.Population;var personality=actor.Personality;
            float maxDrop=CastleBotNavigation.MaximumDrop(motor);
            float maxRise=Mathf.Max(motor.jumpHeight+motor.vaultMaxRise-.15f,motor.climbSpeed*motor.climbGripSeconds*.65f);
            var toward=Vector3.ProjectOnPlane(actor.TripDestination-feet,Vector3.up).normalized;
            if(toward.sqrMagnitude<.1f)toward=actor.WanderDirection;
            var disaster=(Func<Vector3,float>)typeof(CastleBotPopulation).GetMethod("DisasterCost",BindingFlags.Instance|BindingFlags.NonPublic)
                .CreateDelegate(typeof(Func<Vector3,float>),pop);
            candidates.Clear();
            for(int bearing=0;bearing<(escaping?12:5);bearing++)
            {
                float angle=escaping?bearing*30:bearing==0?0:(bearing%2==0?1:-1)*((bearing+1)/2)*35;
                var probe=feet+(Quaternion.Euler(0,angle,0)*toward)*2.5f;
                if(!CastleBotNavigation.Ground(probe+Vector3.up*.8f,1.5f,out var terrain))continue;
                candidates.Add(new CastleBotLanding{surface=terrain.transform,body=terrain.rigidbody,local=terrain.transform.InverseTransformPoint(terrain.point),
                    score=escaping?-disaster(terrain.point):actor.JourneyProgress(terrain.point)-Mathf.Abs(angle)*.01f-pop.ThreatCost(terrain.point)});
            }
            var bodies=(IReadOnlyList<Rigidbody>)typeof(CastleBotNavigation).GetMethod("GatherNearbyBodies",BindingFlags.Static|BindingFlags.NonPublic)
                .Invoke(null,new object[]{world.Blocks,feet,Mathf.Max(6,maxRise),maxDrop+1});
            var points=new List<Vector3>();
            foreach(var body in bodies)
            {
                if(!body||!body.gameObject.activeInHierarchy||!BotGeometrySamples.Near(body,feet,Mathf.Max(6,maxRise),maxDrop+1,9))continue;
                BotGeometrySamples.Fill(body,points);
                foreach(var point in points)
                {
                    float distance=Vector3.ProjectOnPlane(point-feet,Vector3.up).magnitude,rise=point.y-feet.y;
                    if(distance<.3f||distance>7||rise>maxRise||rise< -maxDrop)continue;
                    float danger=body.linearVelocity.magnitude*.8f+body.angularVelocity.magnitude*2;
                    float threat=pop.ThreatCost(point),crowd=pop.Crowding(point,actor);
                    float score=-distance*.08f-danger*(1+personality.survivalPriority*3)-threat*(1+personality.survivalPriority*2)-crowd;
                    if(escaping)score=-disaster(point)*3-danger*4-crowd-distance*.1f;
                    else score+=actor.JourneyProgress(point)*1.1f-actor.RecentStopCost(point)*2-actor.RevisitCost(body)*.3f;
                    score+=Mathf.PerlinNoise(point.x*.25f+actor.Seed,point.z*.25f+Time.time*.025f)*personality.exploration*1.4f;
                    score+=Vector3.Dot((point-feet).normalized,actor.WanderDirection)*.4f;
                    if(pop.Session.Player.gameObject.activeInHierarchy)score-=Mathf.Min(10,Vector3.Distance(point,pop.Session.Player.transform.position))*.025f*personality.sociability;
                    candidates.Add(new CastleBotLanding{surface=body.transform,body=body,local=body.transform.InverseTransformPoint(point),score=score});
                }
            }
            candidates.Sort((a,b)=>b.score.CompareTo(a.score));
        }
        static Rigidbody Box(string name,Vector3 position,Vector3 scale,Quaternion rotation)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(fixture.transform);
            go.transform.SetPositionAndRotation(position,rotation);go.transform.localScale=scale;go.layer=Layers.Surface;
            var body=go.AddComponent<Rigidbody>();body.isKinematic=true;go.AddComponent<NavigationClimbStandIn>();world.blocks.Add(body);return body;
        }
        static void CheckGeometryVersionRefresh()
        {
            var body = Box("Geometry version check", new Vector3(42, 3, 8), new Vector3(9, 2, 3), Quaternion.identity);
            var refresh = (Func<Rigidbody, int>)typeof(BotGeometrySamples)
                .GetMethod("RefreshVersion", BindingFlags.Static | BindingFlags.NonPublic)
                .CreateDelegate(typeof(Func<Rigidbody, int>));
            var points = new List<Vector3>();
            int before = refresh(body);
            BotGeometrySamples.Fill(body, points);
            var saved = points.ToArray();
            points.Clear();
            var collider = body.GetComponent<BoxCollider>();
            collider.center += Vector3.right * .5f;
            int moved = refresh(body);
            BotGeometrySamples.Fill(body, points);
            bool movedPoints = points.Count == saved.Length && points.Count > 0;
            for (int i = 0; movedPoints && i < points.Count; i++)
                movedPoints &= (points[i] - saved[i] - Vector3.right * 4.5f).sqrMagnitude < .00001f;
            var callerOwned = points.ToArray();
            collider.enabled = false;
            int disabled = refresh(body);
            bool ownsCopy = points.Count == callerOwned.Length;
            for (int i = 0; ownsCopy && i < points.Count; i++)
                ownsCopy &= points[i].Equals(callerOwned[i]);
            BotGeometrySamples.Fill(body, points);
            bool passed = before > 0 && moved > before && disabled > moved && refresh(body) == disabled
                && BotGeometrySamples.Version(body) == disabled && movedPoints && ownsCopy && points.Count == 0;
            report.AppendLine($"{(passed ? "PASS" : "FAIL")} Version-only refresh preserves sample revision and destination ownership after collider edits: samples={saved.Length}");
            if (!passed) failures++;
            world.blocks.Remove(body);
            body.gameObject.SetActive(false);
        }

        static void CheckMirroredBox()
        {
            var root = new GameObject("Mirrored landing sample check");
            root.transform.SetParent(fixture.transform);
            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            var child = new GameObject("Offset reflected box");
            child.transform.SetParent(root.transform, false);
            child.transform.localPosition = new Vector3(39, 2, 4);
            child.transform.localScale = new Vector3(-12, -2, 3);
            child.transform.localRotation = Quaternion.Euler(0, 35, 12);
            var box = child.AddComponent<BoxCollider>();
            box.center = new Vector3(.2f, .3f, 0);
            Physics.SyncTransforms();
            var points = new List<Vector3>();
            bool HitsTop(Vector3 point) => box.Raycast(new Ray(point + Vector3.up * 4, Vector3.down), out var hit, 5)
                && hit.normal.y >= .4f && Vector3.Distance(point, hit.point) < .01f;
            BotGeometrySamples.Fill(body, points);
            bool bodyPass = points.Count >= 9 && points.TrueForAll(HitsTop);
            CastleBotNavigation.SurfaceSamples(body, box, points);
            bool boxPass = points.Count >= 9 && points.TrueForAll(HitsTop);
            points.Clear();
            var sampleStatic = typeof(BotGeometrySamples).GetMethod("SampleStatic", BindingFlags.Static | BindingFlags.NonPublic);
            sampleStatic.Invoke(null, new object[] {box, points});
            bool staticPass = points.Count >= 9 && points.TrueForAll(p => HitsTop(child.transform.TransformPoint(p)));
            bool passed = bodyPass && boxPass && staticPass;
            report.AppendLine($"{(passed ? "PASS" : "FAIL")} Mirrored child box matches collider top: body={bodyPass}, box={boxPass}, static={staticPass}");
            if (!passed) failures++;
            root.SetActive(false);
        }
        static void CheckUnreadableMesh()
        {
            var root = GameObject.CreatePrimitive(PrimitiveType.Cube);
            root.name = "Cooked mesh landing sample check";
            root.transform.SetParent(fixture.transform);
            root.transform.position = new Vector3(45, 2, 4);
            root.GetComponent<BoxCollider>().enabled = false;
            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            var shape = root.AddComponent<MeshCollider>();
            var mesh = UnityEngine.Object.Instantiate(root.GetComponent<MeshFilter>().sharedMesh);
            shape.convex = true;
            shape.sharedMesh = mesh;
            Physics.SyncTransforms();
            mesh.UploadMeshData(true);
            try
            {
                var points = new List<Vector3>();
                BotGeometrySamples.Fill(body, points);
                bool passed = !mesh.isReadable && points.Count == 9 && points.TrueForAll(point =>
                    shape.Raycast(new Ray(point + Vector3.up, Vector3.down), out var hit, 2) &&
                    Vector3.Distance(hit.point, point) < .01f && hit.normal.y >= .4f);
                report.AppendLine($"{(passed ? "PASS" : "FAIL")} Cooked non-readable mesh collider supplied {points.Count} walkable samples");
                if (!passed) failures++;
            }
            finally
            {
                root.SetActive(false);
                shape.sharedMesh = null;
                UnityEngine.Object.Destroy(mesh);
            }
        }
        static void Build()
        {
            report.Clear();staticCourse=false;stage=0;failures=0;
            fixture=new GameObject("Temporary real bot route checks");world=fixture.AddComponent<FakeWorldQuery>();world.waterHeight=-20;world.topHeight=5;world.radius=20;
            Box("Start",new Vector3(0,0,0),new Vector3(4,.5f,4),Quaternion.identity);
            Box("Gap landing",new Vector3(0,0,4),new Vector3(2,.5f,2),Quaternion.identity);
            Box("Climb course A",new Vector3(10,1.25f,3),new Vector3(2,2,2),Quaternion.Euler(0,45,0));
            Box("Climb course B",new Vector3(10,3.29f,3),new Vector3(2,2,2),Quaternion.Euler(0,45,0));
            Box("Climb start",new Vector3(10,0,0),new Vector3(6,.5f,5),Quaternion.identity);
            var inverted=Box("Inverted surface",new Vector3(30,0,0),new Vector3(2,1,4),Quaternion.Euler(0,0,180));
            var points=new System.Collections.Generic.List<Vector3>();CastleBotNavigation.SurfaceSamples(inverted,inverted.GetComponent<BoxCollider>(),points);
            bool sampled=points.Count>0&&points.TrueForAll(p=>Mathf.Abs(p.y-.5f)<.01f);
            report.AppendLine((sampled?"PASS ":"FAIL ")+"World-up sampling finds inverted block top");if(!sampled)failures++;
            CheckMirroredBox();
            CheckGeometryVersionRefresh();
            CheckUnreadableMesh();
            var survivor=AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPath.Find("CastleSurvivor.prefab")).GetComponent<CastleSurvivor>();
            var hand=AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPath.Find("CastleFlyingHand.prefab")).GetComponent<CastleHandActor>();
            population=fixture.AddComponent<CastleBotPopulation>();
            var session=new BotWorld{Player=survivor,Hand=hand,survivorPrefab=survivor,handPrefab=hand,Bots=population};population.Initialize(session);
            bot=population.SpawnBot();if(!bot)throw new Exception("Fixture bot did not spawn");
            bot.diagnostics=true;
            var social=bot.gameObject.AddComponent<SocialBotDriver>();
            social.Tune(new SocialBotTuning{bravery=.8f,pace=1,decisionInterval=.2f,journeyDrive=1,exploration=0,restSeconds=0});
            social.LookTarget=()=>bot.transform.position-bot.transform.forward*10;
            Box("Edge support",new Vector3(50,0,0),new Vector3(4,.5f,4),Quaternion.identity);
            Box("Adjacent wall",new Vector3(52.1f,1.25f,0),new Vector3(.2f,2,4),Quaternion.identity);
            Box("Underside without floor",new Vector3(70,3,0),new Vector3(4,.5f,4),Quaternion.identity);
            Box("Carrier stair lower",new Vector3(90,0,0),new Vector3(6,.5f,6),Quaternion.identity);
            Box("Carrier stair upper",new Vector3(94,1.25f,0),new Vector3(2,2,6),Quaternion.identity);
            bot.Personality.exploration=0;bot.Personality.goofiness=0;bot.Personality.journeyDrive=1;
            bot.Motor.Teleport(new Vector3(0,.31f,1.1f),Quaternion.identity);
            goal=new Vector3(0,.29f,4);bot.SetJourneyDestination(goal,30);StartMovementStage();
        }
        static void StartMovementStage()
        {
            started = EditorApplication.timeSinceStartup;
            movementStageStart = Time.timeAsDouble;
        }
        static Transform StaticPlatform(string name, Vector3 center, float width)
        {
            var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
            platform.name = name;
            platform.layer = Layers.Surface;
            platform.transform.SetParent(fixture.transform);
            platform.transform.position = center - Vector3.up * .25f;
            platform.transform.localScale = new Vector3(width, .5f, width);
            return platform.transform;
        }
        static void BuildStaticCourse()
        {
            report.Clear();
            failures = 0;
            staticCourse = true;
            touchedRelay = false;
            fixture = new GameObject("Off-axis static ledges");
            world = fixture.AddComponent<FakeWorldQuery>();
            world.waterHeight = -8;
            world.spawnPoint = Vector3.zero;
            world.playableBounds = new Bounds(Vector3.zero, new Vector3(40, 20, 40));
            var survivor = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPath.Find("CastleSurvivor.prefab")).GetComponent<CastleSurvivor>();
            var hand = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPath.Find("CastleFlyingHand.prefab")).GetComponent<CastleHandActor>();
            float nominalJump = 2 * survivor.walkSpeed * Mathf.Sqrt(2 * survivor.gravity * survivor.jumpHeight) / survivor.gravity;
            var start = StaticPlatform("Start", Vector3.zero, nominalJump * .42f);
            relay = StaticPlatform("Required relay", new Vector3(nominalJump * .78f, 0, nominalJump * .62f), nominalJump * .42f);
            goal = Vector3.right * (nominalJump * 1.56f);
            staticTarget = StaticPlatform("Destination", goal, nominalJump * .42f);
            replacementRelay = null;
            relayChanged = false;
            if (SessionState.GetBool(Key+"ChangedRelay",false))
            {
                staticStart = start;
                Vector3 otherSide = relay.position + Vector3.up * .25f;
                otherSide.z = -otherSide.z;
                replacementRelay = StaticPlatform("Replacement relay", otherSide, nominalJump * .42f);
                replacementRelay.gameObject.SetActive(false);
            }
            if (SessionState.GetBool(Key+"TransformedLedges",false))
            {
                // Preserve jump lengths while reversing the detour and changing its world heading and origin.
                Vector3 detour = relay.localPosition;
                detour.z = -detour.z;
                relay.localPosition = detour;
                fixture.transform.SetPositionAndRotation(new Vector3(37, 6, -23), Quaternion.Euler(0, 67, 0));
                world.spawnPoint = fixture.transform.position;
                world.waterHeight += fixture.transform.position.y;
                world.topHeight += fixture.transform.position.y;
                goal = fixture.transform.TransformPoint(goal);
                report.AppendLine($"Transformed ledges origin={world.spawnPoint} yaw=67 reflectedRelay=true target={goal}");
            }
            targetGroundedSince = -1;
            Physics.SyncTransforms();
            population = fixture.AddComponent<CastleBotPopulation>();
            population.Initialize(new BotWorld { Player = survivor, Hand = hand, survivorPrefab = survivor, handPrefab = hand, Bots = population });
            bot = population.SpawnBot();
            if (!bot) throw new Exception("Static course did not spawn a survivor");
            bot.Personality.exploration = 0;
            bot.Personality.goofiness = 0;
            bot.Personality.pace = 1;
            bot.Personality.restSeconds = 0;
            bot.diagnostics = true;
            bool direct = CastleBotNavigation.TryLink(bot.Motor, start.position + Vector3.up * .25f, goal, out _, out _);
            report.AppendLine((!direct && world.blocks.Count == 0 ? "PASS " : "FAIL ") +
                "Start and destination have no direct link and the map has no rigidbody blocks");
            if (direct || world.blocks.Count != 0) failures++;
            // Pin fixture start before gameplay. The motor must make every later transition.
            bot.Motor.Teleport(world.spawnPoint + Vector3.up * .06f, Quaternion.LookRotation(relay.position - start.position));
            if (replacementRelay) bot.Motor.InputDriver = new ChangedRelayDriver(bot.Motor.InputDriver);
            bot.SetJourneyDestination(goal, 35);
            StartMovementStage();
        }
        static void TickStaticCourse()
        {
            var support = bot.Motor.StandingSurface;
            if ((!replacementRelay || relayChanged) && bot.Motor.Grounded && support && support.transform == relay) touchedRelay = true;
            bool reached = bot.Motor.Grounded && support && support.transform == staticTarget;
            if (replacementRelay || SessionState.GetBool(Key+"TransformedLedges",false))
            {
                double now = Time.timeAsDouble;
                if (!reached) targetGroundedSince = -1;
                else if (targetGroundedSince < 0) targetGroundedSince = now;
                reached = reached && now - targetGroundedSince >= .2;
                if (!reached && now - movementStageStart < 30 && EditorApplication.timeSinceStartup - started < 120) return;
                report.AppendLine($"Route sim={now-movementStageStart:F3}s groundedDwell={(targetGroundedSince<0?0:now-targetGroundedSince):F3}s");
            }
            else if (!reached && EditorApplication.timeSinceStartup - started < 30) return;
            if (replacementRelay)
            {
                bool valid = relayChanged && bot.Motor.Alive && bot.Respawns == 0;
                report.AppendLine((valid ? "PASS " : "FAIL ") + $"Observed live relay replacement and original bot survival; changed={relayChanged} respawns={bot.Respawns}");
                if (!valid) failures++;
            }
            report.AppendLine((reached && touchedRelay ? "PASS " : "FAIL ") +
                "Actual bot traversed the required static relay before reaching the destination; relay=" + touchedRelay +
                " destination=" + reached + " feet=" + bot.transform.position + " last route=" + bot.LastRouteSearch);
            if (!reached || !touchedRelay) failures++;
            Finish();
        }
        static void Tick()
        {
            if(!EditorApplication.isPlaying||!bot)return;
            if (staticCourse) { TickStaticCourse(); return; }
            if(EditorApplication.timeSinceStartup>nextTrace)
            {
                nextTrace=EditorApplication.timeSinceStartup+1;
                report.AppendLine("TRACE stage="+stage+" feet="+bot.transform.position+" goal="+bot.Goal+" grounded="+bot.Motor.Grounded+" paused="+bot.Motor.InputSuspended+" capsule="+bot.Motor.Capsule.enabled+" state="+bot.DebugState);
            }
            double elapsed = Time.timeAsDouble - movementStageStart;
            double wall = EditorApplication.timeSinceStartup - started;
            if (wall >= 120 && elapsed < 18)
            {
                report.AppendLine($"UNRESOLVED stage={stage}: only {elapsed:F3}s of gameplay in {wall:F3}s of editor time.");
                failures++; Finish(); return;
            }
            if(stage==4)
            {
                if(elapsed<.35)return;
                bool supported=bot.Motor.Grounded;bot.Motor.Simulate(Vector2.zero,true,.02f);
                bool jumps=bot.Motor.VerticalSpeed>0;
                report.AppendLine((supported&&jumps?"PASS ":"FAIL ")+"Wall-adjacent floor remains grounded and permits a real jump");if(!supported||!jumps)failures++;
                bot.Motor.Teleport(new Vector3(70,1.5f,0),Quaternion.identity);stage=5;StartMovementStage();return;
            }
            if(stage==5)
            {
                if(elapsed<.3)return;
                report.AppendLine((!bot.Motor.Grounded?"PASS ":"FAIL ")+"Underside and distant ground do not grant support");if(bot.Motor.Grounded)failures++;Finish();return;
            }
            bool arrived=Vector3.Distance(bot.transform.position,goal)<.6f&&bot.Motor.Grounded;
            if(stage==3)arrived&=bot.Motor.VaultCount>carrierStepVaults&&bot.Climbs==carrierStepClimbs;
            if(!arrived&&elapsed<18)return;
            string title=stage==0?"Socially distracted bot crosses a gap":stage==1?"Socially distracted bot climbs yaw tower through seam":stage==2?"Slower flag carrier crosses gap using permitted jump/vault":"Flag carrier executes actual 2m stair jump and slow vault without climbing";
            report.AppendLine((arrived?"PASS ":"FAIL ")+title+" position="+bot.transform.position+" jumps="+bot.Jumps+" climbs="+bot.Climbs+" failures="+bot.RouteFailures+" intent="+bot.Intent+$" sim={elapsed:F3}s wall={wall:F3}s");
            if(!arrived)failures++;
            stage++;StartMovementStage();
            if(stage==1)
            {
                bot.Motor.Teleport(new Vector3(10,.31f,1.1f),Quaternion.identity);
                goal=new Vector3(10,4.33f,2.8f);bot.SetJourneyDestination(goal,30);
                bool link=CastleBotNavigation.ClimbLink(bot.Motor,bot.transform.position,goal,out var face);
                report.AppendLine("TRACE direct climb link="+link+" face="+face.point+" normal="+face.normal+" stamina="+bot.Motor.GripRemaining);
            }
            else if(stage==2)
            {
                bot.Motor.ConfigureActions(false,true,.65f,.55f);bot.Motor.Teleport(new Vector3(0,.31f,1.1f),Quaternion.identity);
                goal=new Vector3(0,.29f,4);bot.SetJourneyDestination(goal,30);
            }
            else if(stage==3)
            {
                bot.Motor.Teleport(new Vector3(91.5f,.31f,0),Quaternion.Euler(0,90,0));
                goal=new Vector3(94,2.30f,0);bot.SetJourneyDestination(goal,30);carrierStepVaults=bot.Motor.VaultCount;carrierStepClimbs=bot.Climbs;
            }
            else
            {
                bot.Motor.ConfigureActions(false,false);bot.Motor.InputSuspended=true;bot.Motor.Teleport(new Vector3(51.96f,.28f,0),Quaternion.identity);
            }
        }
        static void Finish()
        {
            EditorApplication.update-=Tick;SessionState.SetBool(Key,false);
            report.AppendLine("Failures: "+failures+". Initial fixture placement only; routes use actual bot commands and survivor physics. No mid-route teleporting.");
            report.AppendLine("Not verified: 100-bot Quest performance, real multiplayer, arbitrary map reachability.");
            string name = "BotNavigation";
            if (staticCourse)
            {
                name = "BotNavigationStaticLedges";
                if (replacementRelay) name = "BotNavigationChangedRelay";
                else if (SessionState.GetBool(Key+"TransformedLedges",false)) name = "BotNavigationTransformedLedges";
            }
            Directory.CreateDirectory("Logs/Validation");
            File.WriteAllText(Path.Combine("Logs","Validation",name+".txt"),report.ToString());
            if(Guid.TryParseExact(SessionState.GetString("DJWarm.id",""),"N",out var id))
            {
                string directory=Path.Combine("Logs","Validation",name,id.ToString("N"));
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory,name+".txt"),report.ToString());
                Debug.Log("NPC EVIDENCE end "+directory);
            }
            SessionState.SetBool(Key+"ParityExit",true);
            SessionState.SetInt(Key+"ParityCode",failures==0 ? 0 : 1);
            EditorApplication.ExitPlaymode();

        }
    }
}
