using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.Core;
using DeadlyJenga.Core.Testing;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.Presentation;
using SimRig = DeadlyJenga.DevTools.Editor.TrailerStudio.StudioAcceptance.XrDevices;
using DeadlyJenga.Modes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;
using UnityEngine.Rendering.Universal;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad] public static class ArsenalExpansionChecks
    {
        const string Key="ArsenalExpansion";
        static int checks,errors;static bool failed,completed;
        static bool NeedleOnly=>SessionState.GetBool(Key+"NeedleOnly",false);
        static bool BoxingGloveOnly=>SessionState.GetBool(Key+"BoxingGloveOnly",false);
        static bool SawStaffOnly => SessionState.GetBool(Key+"SawStaffOnly",false);
        static bool StockPistolOnly=>SessionState.GetBool(Key+"StockPistolOnly",false);
        static bool PistolMotionOnly=>SessionState.GetBool(Key+"PistolMotionOnly",false);
        static bool ChaingunHeatOnly=>SessionState.GetBool(Key+"ChaingunHeatOnly",false);
        static string Report=>ProjectPath.Report(SessionState.GetBool(Key+"StaticBlocksOnly",false)?"WeaponStaticBlocks.txt":SessionState.GetBool(Key+"TrackedMeleeOnly",false)?"TrackedMeleeSwing.txt":ChaingunHeatOnly?"ChaingunHeat.txt":SessionState.GetBool(Key+"FinalPolishOnly",false)?"FinalPolish.txt":SessionState.GetBool(Key+"WeaponRefinementOnly",false)?"WeaponRefinement.txt":NeedleOnly?"NeedleDrillArt.txt":BoxingGloveOnly?"BoxingGloveArt.txt":PistolMotionOnly?"PistolMotion.txt":
            SessionState.GetBool(Key+"GripOnly",false)?"WeaponGripRoster.txt":
            SessionState.GetBool(Key+"MeleeSixOnly",false)?"CandyMeleeSix.txt":
            SessionState.GetBool(Key+"TrioOnly",false)?"CandyTrio.txt":SessionState.GetBool(Key+"SugarOnly",false)?"SugarShots.txt":SessionState.GetBool(Key+"ConfectioneryOnly",false)?"ConfectioneryFive.txt":StockPistolOnly?"StockPistolArt.txt":SawStaffOnly?"SawWheelStaffContacts.txt":"ArsenalExpansion.txt");
        sealed class PickupSource:IEquipmentPickupSource {public EquipmentKind Kind{get;set;}public Vector3 Position{get;set;}public float Duration{get;set;}=1;}
        [Serializable] sealed class SavedScene { public string path; public bool loaded, active; }
        [Serializable] sealed class Scenes { public SavedScene[] values; }
        static ArsenalExpansionChecks()
        {
            EditorApplication.update+=()=>
            {
                if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)return;
                string path=ProjectPath.Report("ArsenalExpansionMain.request");
                if(!File.Exists(path)||File.ReadAllText(path).Trim()!=System.Diagnostics.Process.GetCurrentProcess().Id.ToString()+":v9"||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;
                if(!ValidationRunGate.TryAcquire(Key))return;
                File.Delete(path);Run();
            };
            EditorApplication.playModeStateChanged+=state=>
            {
                if(!SessionState.GetBool(Key,false))return;
                if(state==PlayModeStateChange.EnteredPlayMode)
                {checks=errors=0;failed=completed=false;AssetDatabase.DisallowAutoRefresh();EditorApplication.LockReloadAssemblies();SessionState.SetBool(Key+"Locked",true);Application.logMessageReceived+=Log;EditorApplication.delayCall+=()=>Object.FindFirstObjectByType<CastlePlaySession>().StartCoroutine(Guard());}
                if(state==PlayModeStateChange.EnteredEditMode)
                {
                    ValidationRunGate.Release(Key);
                    if(SessionState.GetBool(Key+"Locked",false)){SessionState.SetBool(Key+"Locked",false);AssetDatabase.AllowAutoRefresh();EditorApplication.UnlockReloadAssemblies();}
                    Application.logMessageReceived-=Log;SessionState.SetBool(Key,false);
                    SpectatorVideoCapture.ApplyChoices(JsonUtility.FromJson<SpectatorRecordingPlan>(SessionState.GetString(Key+"Choices","")));
                    MatchSetup.FromLobby=SessionState.GetBool(Key+"Lobby",false);MatchSetup.StartLocalSession=SessionState.GetBool(Key+"Local",false);
                    try
                    {
                        var saved = JsonUtility.FromJson<Scenes>(SessionState.GetString(Key+"Scenes",""))?.values;
                        if (saved != null && saved.Length > 0)
                            EditorSceneManager.RestoreSceneManagerSetup(saved.Select(scene => new SceneSetup
                            {
                                path = scene.path, isLoaded = scene.loaded, isActive = scene.active
                            }).ToArray());
                    }
                    catch (Exception error)
                    {
                        errors++;
                        File.AppendAllText(Report,"ERROR Restoring editor scene setup: "+error+"\n");
                    }
                    failed|=!completed;File.AppendAllText(Report,$"COMPLETE checks={checks} runtimeErrors={errors} failed={failed}. Desktop runtime; headset not tested.\n");
                    SessionState.SetBool(Key+"ChaingunHeatOnly",false);
                    SessionState.SetBool(Key+"MotionOnly",false);
                    SessionState.SetBool(Key+"OrdnanceOnly",false);
                    int result = failed || errors > 0 ? 1 : 0;
                    if (!string.IsNullOrEmpty(SessionState.GetString("DJWarm.id","")))
                    {
                        Directory.CreateDirectory("Logs/Warm");
                        File.WriteAllText("Logs/Warm/exit.txt",result.ToString());
                    }
                    else if (Application.isBatchMode)
                        EditorApplication.Exit(result);
                }
            };
        }
        [MenuItem("Tools/Deadly Jenga/Validation/Check Arsenal Expansion")]
        public static void Run()=>Start(false);

        public static void RunFallbackDaggerBatch() => Start(false, fallbackDaggerOnly: true);

        public static void RunArsenalGame() => Start(false, arsenalGameOnly:true);

        public static void RunFinalPolish() => Start(false, finalPolishOnly:true);

        public static void RunWeaponRefinement() => Start(false, weaponRefinementOnly:true);

        public static void RunBarbedBat()=>Start(true);
        public static void RunWeaponStaticBlocks() => Start(false, staticBlocksOnly:true);

        public static void RunTrackedMeleeSwing() => Start(false, trackedMeleeOnly:true);

        public static void RunCosmeticWeapons()=>Start(false, true);

        public static void RunRocketCandy()=>Start(false, false, true);

        public static void RunGripRoster() => Start(false, gripOnly:true);
        public static void RunMeleeSix() => Start(false, meleeSixOnly:true);
        public static void RunCandyTrio() => Start(false, confectioneryOnly:true, sugarOnly:true, trioOnly:true);
        public static void RunSugarShots() => Start(false, confectioneryOnly:true, sugarOnly:true);
        public static void RunConfectioneryFive() => Start(false, confectioneryOnly:true);

        public static void RunSawStaff()=>Start(false, sawStaffOnly:true);

        public static void RunMarshmallow()=>Start(false, marshmallowOnly:true);

        public static void RunIronSuitPalette()=>Start(false, ironSuitOnly:true);

        public static void RunStockPistolArt()=>Start(false, stockPistolOnly:true);
        public static void RunPistolMotion()=>Start(false, pistolMotionOnly:true);

        public static void RunBoxingGloveArt()=>Start(false, boxingGloveOnly:true);

        public static void RunNeedleDrill()=>Start(false, needleOnly:true);

        public static void RunChaingunHeat()=>Start(false, chaingunHeatOnly:true);

        public static void RunWeaponAudioRouting() => Start(false, audioRoutingOnly:true);
        public static void RunWaterPistolImpactAudio() => Start(false, audioRoutingOnly:true, waterImpactOnly:true);

        static void Start(bool barbedBatOnly, bool cosmeticWeaponsOnly=false, bool candyOnly=false, bool sawStaffOnly=false, bool marshmallowOnly=false, bool ironSuitOnly=false, bool stockPistolOnly=false, bool pistolMotionOnly=false, bool boxingGloveOnly=false, bool needleOnly=false, bool motionOnly=false, bool ordnanceOnly=false, bool arsenalGameOnly=false, bool weaponRefinementOnly=false, bool finalPolishOnly=false, bool fallbackDaggerOnly=false, bool chaingunHeatOnly=false, bool audioRoutingOnly=false, bool trackedMeleeOnly=false, bool waterImpactOnly=false, bool staticBlocksOnly=false, bool confectioneryOnly=false, bool sugarOnly=false, bool trioOnly=false, bool meleeSixOnly=false, bool gripOnly=false)
        {
            SessionState.SetBool(Key+"FallbackDaggerOnly", fallbackDaggerOnly);
            SessionState.SetBool(Key+"WeaponRefinementOnly", weaponRefinementOnly);
            SessionState.SetBool(Key+"FinalPolishOnly", finalPolishOnly);
            SessionState.SetBool(Key+"ChaingunHeatOnly",chaingunHeatOnly);
            SessionState.SetBool(Key+"AudioRoutingOnly",audioRoutingOnly);
            SessionState.SetBool(Key+"WaterImpactOnly",waterImpactOnly);
            SessionState.SetBool(Key+"TrackedMeleeOnly",trackedMeleeOnly);
            SessionState.SetBool(Key+"StaticBlocksOnly",staticBlocksOnly);
            SessionState.SetBool(Key+"MotionOnly",motionOnly);
            SessionState.SetBool(Key+"OrdnanceOnly",ordnanceOnly);
            SessionState.SetBool(Key+"ArsenalGameOnly",arsenalGameOnly);
            SessionState.SetBool(Key+"BarbedBatOnly",barbedBatOnly);
            SessionState.SetBool(Key+"CosmeticWeaponsOnly",cosmeticWeaponsOnly);
            SessionState.SetBool(Key+"RocketCandyOnly",candyOnly);
            SessionState.SetBool(Key+"SawStaffOnly",sawStaffOnly);
            SessionState.SetBool(Key+"GripOnly",gripOnly);
            SessionState.SetBool(Key+"MeleeSixOnly",meleeSixOnly);
            SessionState.SetBool(Key+"TrioOnly",trioOnly);
            SessionState.SetBool(Key+"SugarOnly",sugarOnly);
            SessionState.SetBool(Key+"ConfectioneryOnly",confectioneryOnly);
            SessionState.SetBool(Key+"MarshmallowOnly",marshmallowOnly);
            SessionState.SetBool(Key+"IronSuitOnly",ironSuitOnly);
            SessionState.SetBool(Key+"StockPistolOnly",stockPistolOnly);
            SessionState.SetBool(Key+"PistolMotionOnly",pistolMotionOnly);
            SessionState.SetBool(Key+"BoxingGloveOnly",boxingGloveOnly);
            SessionState.SetBool(Key+"NeedleOnly",needleOnly);
            SessionState.SetBool(Key+"VisualOnly",false);
            for (int index = 0; index < UnityEngine.SceneManagement.SceneManager.sceneCount; index++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(index).isDirty)
                    throw new InvalidOperationException("Save edited scenes first.");
            var setup = EditorSceneManager.GetSceneManagerSetup().Where(scene => !string.IsNullOrEmpty(scene.path))
                .Select(scene => new SavedScene { path = scene.path, loaded = scene.isLoaded, active = scene.isActive }).ToArray();
            SessionState.SetString(Key+"Scenes",JsonUtility.ToJson(new Scenes { values = setup.Any(scene => scene.loaded && scene.active) ? setup : Array.Empty<SavedScene>() }));
            SessionState.SetString(Key+"Choices",JsonUtility.ToJson(SpectatorRecordingPlan.Current()));
            SessionState.SetBool(Key+"Lobby",MatchSetup.FromLobby);SessionState.SetBool(Key+"Local",MatchSetup.StartLocalSession);SessionState.SetBool(Key,true);
            MatchSetup.FromLobby=false;MatchSetup.StartLocalSession=false;MatchSetup.MapId="castle";MatchSetup.ModeId="demo";MatchSetup.BotTarget=0;MatchSetup.HandCount=0;
            File.WriteAllText(Report,pistolMotionOnly?"Two-pistol pickup, holster, draw and reload.\n":stockPistolOnly?"Stock Pistol model and pink shot effects.\n":cosmeticWeaponsOnly?"Dagger and compact sidearm Play Mode checks.\n":
                "Arsenal expansion v9 (main editor): actual Game mechanics, categorized menus, expanded behaviors and captures.\n");
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));EditorApplication.EnterPlaymode();
        }
        static void Log(string message,string trace,LogType kind)
        {
            if(Fusion.NetworkProjectConfig.Global.PeerMode==Fusion.NetworkProjectConfig.PeerModes.Multiple&&message.EndsWith("PeerModes.Multiple requires a scene to be set in StartGameArgs.Scene. Set a scene or disable Multiple Peer mode in the NetworkProjectConfig.",StringComparison.Ordinal)){File.AppendAllText(Report,"TRANSPORT FIXTURE NOTE: empty scene multiple-peer diagnostic; packet test, not replicated gameplay scene.\n");return;}
            if(kind==LogType.Error||kind==LogType.Exception||kind==LogType.Assert){errors++;File.AppendAllText(Report,"ERROR "+message+"\n");}
        }
        static void Check(bool pass,string label)
        {File.AppendAllText(Report,(pass?"PASS ":"FAIL ")+label+"\n");checks++;if(!pass)throw new InvalidOperationException(label);}
        static IEnumerator Guard()
        {
            var stack=new System.Collections.Generic.Stack<IEnumerator>();
            bool motionOnly=SessionState.GetBool(Key+"MotionOnly",false);
            stack.Push(motionOnly ? TestWeaponMotion() : Test());
            while(stack.Count>0)
            {
                bool more=false;object value=null;Exception error=null;
                try{more=stack.Peek().MoveNext();if(more)value=stack.Peek().Current;}catch(Exception e){error=e;}
                if(error!=null){failed=true;File.AppendAllText(Report,"FAIL "+error+"\n");break;}
                if(!more){(stack.Pop() as IDisposable)?.Dispose();continue;}if(value is IEnumerator child){stack.Push(child);continue;}yield return value;
            }
            while(stack.Count>0)(stack.Pop() as IDisposable)?.Dispose();completed=!failed;EditorApplication.ExitPlaymode();
        }
        static IEnumerator CheckMarshmallow(MatchModeRuntime runtime,CastleSurvivor player,CastleSurvivor target)
        {
            const EquipmentKind kind=EquipmentKind.FlamingMarshmallow;
            var origin=player.ViewPose.position+Vector3.forward*.4f;
            float cooldown=EquipmentSpecifications.Get(kind).cooldown+.08f;
            Check(runtime.GiveEquipment(kind)&&runtime.EquipmentFor(runtime.LocalActorId).drawn,
                "Flaming Marshmallow equips in the actual game");

            target.Place(new Vector3(150,10.02f,160),Quaternion.identity);
            Physics.SyncTransforms();
            int sequence=runtime.Frame.equipmentSequence;
            float health=target.Health;
            var air=new Pose(origin,Quaternion.LookRotation(Vector3.up,Vector3.forward));
            Check(runtime.RequestEquipmentAttack(air),"Air swing is accepted");
            var airActions=runtime.Frame.equipmentActions.Where(a=>a.id>sequence&&a.kind==kind).ToArray();
            Check(airActions.Count(a=>a.action==EquipmentAction.Shot)==1&&
                !airActions.Any(a=>a.action==EquipmentAction.Impact)&&target.Health==health,
                "Air swing announces the swing without a hit or damage");
            yield return new WaitForSeconds(cooldown);

            target.Place(new Vector3(150,10.02f,151),Quaternion.identity);
            Physics.SyncTransforms();
            var aim=new Pose(origin,Quaternion.LookRotation(target.transform.position+Vector3.up*.55f-origin));
            var block=GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name="Marshmallow contact fixture block";
            block.layer=Layers.Block;
            block.transform.position=origin+aim.rotation*Vector3.forward*.38f;
            block.transform.localScale=new Vector3(.36f,.38f,.17f);
            Physics.SyncTransforms();
            try
            {
                sequence=runtime.Frame.equipmentSequence;
                Check(runtime.RequestEquipmentAttack(aim),"Block swing is accepted");
                var impact=runtime.Frame.equipmentActions.SingleOrDefault(a=>a.id>sequence&&a.kind==kind&&a.action==EquipmentAction.Impact);
                Check(impact!=null&&Vector3.Distance(impact.position,block.transform.position)<.30f&&target.Health==health,
                    "Block produces an impact at the collider and shields the player behind it");
            }
            finally
            {
                block.SetActive(false);
                Object.Destroy(block);
            }
            yield return new WaitForSeconds(cooldown);

            target.Place(new Vector3(150,10.02f,151),Quaternion.identity);
            Physics.SyncTransforms();
            sequence=runtime.Frame.equipmentSequence;
            Check(runtime.RequestEquipmentAttack(aim),"Player hit is accepted");
            var state=runtime.EquipmentFor(runtime.LocalActorId);
            Check(Mathf.Abs(health-target.Health-target.MaxHealth*.5f)<.05f&&
                runtime.Frame.equipmentActions.Any(a=>a.id>sequence&&a.kind==kind&&a.action==EquipmentAction.Impact)&&
                state.embedRemaining>0&&!string.IsNullOrEmpty(state.embeddedVictim),
                "Player impact deals half maximum health and publishes contact feedback");
        }

        static IEnumerator IronSuitPalette(CastlePlaySession session,MatchModeRuntime runtime,
            CastleSurvivor player,CastleSurvivor target)
        {
            var prefab=Resources.Load<CandyPlayerRig>("CandyPlayerVisual");
            Check(prefab!=null,"Production player rig resource is present");
            var rig=Object.Instantiate(prefab);
            rig.transform.position=new Vector3(150,10.05f,151);
            try
            {
                rig.SetAppearance(new AvatarAppearance { poweredArmor=true });
                var props=new MaterialPropertyBlock();
                var shadeType=typeof(CandyPlayerRig).Assembly.GetType("DeadlyJenga.CandyPlayers.CandyCosmeticShade");
                var shadeMethod=shadeType?.GetMethod("PlayerShade");
                Check(shadeMethod!=null,"The shared cosmetic shade resolver is available");
                void CheckPart(string name,Color expected,string property="_BaseColor")
                {
                    var renderer=rig.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(
                        r=>r.name=="Fitted Powered Iron Suit "+name && r.gameObject.activeInHierarchy);
                    Check(renderer!=null,"Powered suit part exists: "+name);
                    renderer.GetPropertyBlock(props);
                    var value=props.GetColor(property);
                    Check(Mathf.Abs(value.r-expected.r)<.002f&&Mathf.Abs(value.g-expected.g)<.002f&&
                        Mathf.Abs(value.b-expected.b)<.002f,"Palette matches "+name+" "+property);
                }
                foreach (var baseColor in new[] { new Color(.09f,.76f,.72f),new Color(.50f,.25f,.88f) })
                {
                    rig.SetTint(baseColor);
                    yield return null;
                    var dark=(Color)shadeMethod.Invoke(null,new object[]{baseColor,AvatarHairShade.Dark});
                    var light=(Color)shadeMethod.Invoke(null,new object[]{baseColor,AvatarHairShade.Light});
                    CheckPart("0 Armor",baseColor);
                    CheckPart("0 Dark",dark);
                    CheckPart("1 Silver",light);
                    CheckPart("0 Glow",light);
                    CheckPart("0 Glow",light*2f,"_EmissionColor");
                }
            }
            finally { Object.Destroy(rig.gameObject); }

            Check(runtime.GiveEquipment(EquipmentKind.PoweredArmor),"Production Powered Iron Suit equips");
            Check(runtime.RequestEquipment(false,false,false)&&runtime.RequestEquipment(true,false,false),
                "Production suit can holster and activate again");
            var feedback=session.GetComponent<DeadlyJenga.Presentation.CandyPoweredSuitFeedback>();
            Check(feedback!=null,"Powered suit presentation attached to the session");
            target.Place(player.transform.position+Vector3.right*8,Quaternion.identity);
            yield return null;
            yield return null;
            Check(feedback.GetComponentsInChildren<LineRenderer>().Any(line=>
                line.name=="Powered suit expanding energy ring"&&line.enabled),"Draw emits its ignition ring");

            Check(runtime.RequestThrust(true),"Production suit accepts held thrust");
            yield return null;
            yield return null;
            Check(feedback.ActiveSuits==1,"Thrust activates the live jet rig");
            Check(runtime.RequestThrust(false),"Production suit accepts thrust release");
            yield return null;
            yield return null;
            Check(feedback.ActiveSuits==0,"Releasing thrust stops the jets");

            var origin=player.ViewPose.position+Vector3.forward*.45f;
            var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name="Powered suit plasma impact fixture";
            cube.layer=Layers.Block;
            cube.transform.position=origin+Vector3.forward*4;
            cube.transform.localScale=Vector3.one*.85f;
            try
            {
                Physics.SyncTransforms();
                int sequence=runtime.Frame.equipmentSequence;
                Check(runtime.RequestEquipmentAttack(new Pose(origin,Quaternion.identity)),"Palm plasma attack accepted");
                bool seenShot=false,seenImpact=false,seenGlints=false,seenRepulsor=false;
                var plasma = session.GetComponent<DeadlyJenga.Presentation.CandyPlasmaView>();
                float deadline=Time.realtimeSinceStartup+5;
                while (Time.realtimeSinceStartup<deadline && !seenGlints)
                {
                    yield return null;
                    seenShot|=runtime.Frame.blaster?.shots.Any(value=>value.kind==EquipmentKind.PoweredArmor)==true;
                    seenRepulsor|=RenderedPlasma(plasma, "Visual - Iron Suit repulsor bolt");
                    seenImpact|=runtime.Frame.equipmentActions.Any(a=>a.id>sequence&&
                        a.action==EquipmentAction.Impact&&a.kind==EquipmentKind.PoweredArmor);
                    seenGlints=feedback.GetComponentsInChildren<ParticleSystem>().Any(system=>
                        system.name=="Pooled Powered Iron Suit impact glints"&&system.particleCount>0);
                }
                Check(seenShot,"Palm shot publishes its distinct Iron Suit identity");
                Check(seenRepulsor,"The live Iron Suit shot uses its distinct reviewed repulsor wake");
                Check(seenImpact,"Authoritative impact retains its Powered Iron Suit identity");
                Check(seenGlints,"Suit impact spawns the cyan glints");
            }
            finally { Object.Destroy(cube); }
        }

        static IEnumerator CheckWeaponAudioRouting(MatchModeRuntime runtime, CastleSurvivor player, CastleSurvivor target)
        {
            const EquipmentKind pistol = EquipmentKind.StockPistol, rifle = EquipmentKind.DualRifle;
            var engine = CandyAudioEngine.Instance;
            Check(engine && engine.Listener, "Live weapon audio engine has a listener");
            int listenerOwner = runtime.LocalActorId.GetHashCode();
            var played = new List<CandySound>();
            void Record(int owner, CandySound sound, AudioClip clip)
            {
                if (owner == listenerOwner && clip) played.Add(sound);
            }
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = "Weapon audio contact fixture";
            block.layer = Layers.Block;
            block.transform.localScale = Vector3.one * .8f;
            block.SetActive(false);
            CandyAudioEngine.OneShotPlayed += Record;
            try
            {
                if (SessionState.GetBool(Key + "WaterImpactOnly", false))
                {
                    const EquipmentKind water = EquipmentKind.CompactSidearm;
                    Check(runtime.GiveEquipment(water), "Water Pistol equips in the authoritative game");
                    yield return new WaitForSeconds(.35f);
                    var waterOrigin = player.ViewPose.position + Vector3.forward * .4f;
                    target.Place(player.transform.position + Vector3.right * 8, Quaternion.identity);
                    block.transform.position = waterOrigin + Vector3.forward * 5;
                    block.SetActive(true);
                    Physics.SyncTransforms();
                    var reticle = Object.FindFirstObjectByType<CandyWeaponReticle>();
                    const System.Reflection.BindingFlags privateInstance =
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    var sample = typeof(CandyWeaponReticle).GetMethod("SampleContact", privateInstance);
                    var sampledDepth = typeof(CandyWeaponReticle).GetField("aimDepth", privateInstance);
                    Check(reticle && sample != null && sampledDepth != null, "The live weapon reticle exposes the contact sample");
                    if (reticle && sample != null && sampledDepth != null)
                    {
                        sample.Invoke(reticle, new object[] { new Pose(waterOrigin, Quaternion.identity),
                            player.GetComponent<IModeActor>(), 16f });
                        var depth = (float)sampledDepth.GetValue(reticle);
                        Check(Mathf.Abs(depth - 4.6f) < .12f,
                            $"First muzzle contact is the block face at {depth:F2} m");
                    }
                    yield return Shot("Water Pistol block", water, "water-pistol", Vector3.forward, true, true, waterImpact: true);
                    block.SetActive(false);
                    target.Place(player.transform.position + Vector3.forward * 5, Quaternion.identity);
                    float waterTargetHealth = target.Health;
                    yield return Shot("Water Pistol player", water, "water-pistol", target.transform.position + Vector3.up * .5f - waterOrigin,
                        true, true, waterImpact: true);
                    Check(target.Health < waterTargetHealth, "Water Pistol shot hit the player-shaped actor");
                    yield return Shot("Water Pistol miss", water, "water-pistol", Vector3.up, false, false, waterImpact: true);
                    yield break;
                }

                Check(runtime.GiveEquipment(pistol), "Stock Pistol equips in the authoritative game");
                yield return new WaitForSeconds(.35f);
                var origin = player.ViewPose.position + Vector3.forward * .4f;
                target.Place(player.transform.position + Vector3.forward * 5, Quaternion.identity);
                var aim = target.transform.position + Vector3.up * .5f - origin;
                float health = target.Health;
                yield return Shot("Stock Pistol player", pistol, "stock-pistol", aim, true, true);
                Check(target.Health < health, "Stock Pistol shot hit the real player-shaped actor");

                target.Place(player.transform.position + Vector3.right * 8, Quaternion.identity);
                block.transform.position = origin + Vector3.forward * 5;
                block.SetActive(true);
                yield return Shot("Stock Pistol block", pistol, "stock-pistol", Vector3.forward, true, true);

                block.SetActive(false);
                yield return Shot("Stock Pistol miss", pistol, "stock-pistol", Vector3.up, false, false);

                Check(runtime.GiveEquipment(rifle), "Legacy Duplex rifle equips in the authoritative game");
                block.SetActive(true);
                yield return Shot("Duplex endpoint-only block hit", rifle, "duplex-rifle", Vector3.forward, false, true);

                block.SetActive(false);
                Check(runtime.RequestEquipment(true, false, true), "Duplex switches to its alternate shot mode");
                yield return Shot("Duplex shotgun air miss", rifle, "duplex-shotgun", Vector3.up, false, false, true);

                const EquipmentKind sheriff = EquipmentKind.SheriffHammer;
                Check(runtime.GiveEquipment(sheriff), "Sheriff equips in the authoritative game");
                Check(runtime.RequestEquipment(true, false, true), "Sheriff switches to its alternate shot mode");
                yield return Shot("Sheriff spread air miss", sheriff, "sheriff", Vector3.up, false, false, true);

                int culled = engine.Culled;
                played.Clear();
                var far = new EquipmentActionFrame
                {
                    actor = runtime.LocalActorId, kind = pistol, action = EquipmentAction.Impact,
                    position = engine.Listener.position + Vector3.right * 180
                };
                Check(!engine.Hears(far.position, 90), "Separate mixer probe is beyond the approved impact's range");
                Check(CandyWeaponSuite.Play(far) && engine.Culled > culled &&
                    !played.Contains(CandySignatureSounds.Id("suite/stock-pistol_impact")),
                    "An inaudible approved impact is handled without starting a voice or asking for fallback");
                Check(!CandyWeaponSuite.Play(new EquipmentActionFrame { kind = EquipmentKind.Dagger, action = EquipmentAction.Reload }),
                    "An action with no approved route still permits legacy fallback");
            }
            finally
            {
                CandyAudioEngine.OneShotPlayed -= Record;
                Object.Destroy(block);
            }

            IEnumerator Shot(string label, EquipmentKind kind, string weapon, Vector3 direction, bool impactEvent, bool impactCue,
                bool alternate = false, bool waterImpact = false)
            {
                yield return new WaitForSeconds(EquipmentSpecifications.Get(kind).cooldown + .22f);
                Physics.SyncTransforms();
                var origin = player.ViewPose.position + Vector3.forward * .4f;
                int before = runtime.Frame.equipmentSequence;
                played.Clear();
                var forward = direction.normalized;
                var up = Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > .9f ? Vector3.forward : Vector3.up;
                Check(runtime.RequestEquipmentAttack(new Pose(origin, Quaternion.LookRotation(forward, up))), label + " shot accepted");
                yield return null;
                yield return null;
                var actions = runtime.Frame.equipmentActions.Where(item => item.id > before && item.kind == kind).ToArray();
                Check(actions.Count(item => item.action == EquipmentAction.Shot && item.shotgun == alternate) == 1 &&
                    actions.Count(item => item.action == EquipmentAction.Impact) == (impactEvent ? 1 : 0),
                    label + " published the expected authoritative actions");
                // Wait past the visual projectile's maximum lifetime so a duplicate cannot escape this assertion.
                if (waterImpact) yield return new WaitForSeconds(.25f);
                var fire = CandySignatureSounds.Id($"suite/{weapon}_fire");
                var impact = CandySignatureSounds.Id($"suite/{(waterImpact ? "sheriff" : weapon)}_impact");
                if (waterImpact)
                    Check(!played.Contains(CandySignatureSounds.Id("suite/compact-sidearm_impact")),
                        label + " did not layer a second sidearm impact");
                var legacy = CandySignatureSounds.DescribeWeapon(new EquipmentActionFrame { kind = kind, action = EquipmentAction.Impact }).sound;
                Check(played.Count(sound => sound == fire) == 1 && played.Count(sound => sound == impact) == (impactCue ? 1 : 0) &&
                    !played.Contains(legacy) && !played.Contains(CandySound.WeaponPlasmaImpact),
                    label + $" played the expected approved cues once (observed IDs: {string.Join(", ", played)})");
            }
        }

        static IEnumerator BarbedBatContacts(MatchModeRuntime runtime,CastleSurvivor player,CastleSurvivor target)
        {
            var clips = new List<string>();
            void RecordClip(CandySound _, AudioClip clip)
            {
                if (clip && clip.name.StartsWith("barbed-bat_", StringComparison.Ordinal))
                    clips.Add(clip.name);
            }
            void CheckClips(string contact)
            {
                bool swing = clips.Count(name => name.StartsWith("barbed-bat_swing_", StringComparison.Ordinal)) == 1;
                bool impact = contact == null || clips.Count(name => name.StartsWith("barbed-bat_hit-" + contact + "_", StringComparison.Ordinal)) == 1;
                Check(swing && impact && clips.Count == (contact == null ? 1 : 2),
                    $"Bat audio for {contact ?? "air"}: {string.Join(", ", clips)}");
                clips.Clear();
            }
            CandyAudioEngine.SoundPlayed += RecordClip;
            try
            {
                var kind=EquipmentKind.BarbedBat;
                var spec=EquipmentSpecifications.Get(kind);
                Check(runtime.GiveEquipment(kind),"Barbed Bat equips through the production path");
                target.Place(player.transform.position+Vector3.forward*1.05f,Quaternion.identity);
                Physics.SyncTransforms();
                yield return new WaitForSeconds(.25f);
                var emitters=Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None);
                var sparks=emitters.FirstOrDefault(p=>p.name=="Barbed Bat contact sparks");
                var chips=emitters.FirstOrDefault(p=>p.name=="Barbed Bat candy chips");
                Check(sparks && chips,"Both pooled Barbed Bat contact emitters attached");
                var heldBat = player.transform.Find("Visual - BarbedBat/Peppermint Slugger opaque");
                var heldMesh = heldBat ? heldBat.GetComponent<MeshFilter>().sharedMesh : null;
                Check(heldMesh && Mathf.Abs(heldMesh.bounds.size.z - 1.086f) < .02f,
                    "The approved Peppermint Slugger mounts at the original bat length");
                var origin=player.ViewPose.position+Vector3.forward*.35f;
                var aim=Quaternion.LookRotation(target.transform.position+Vector3.up*.55f-origin);
                int before=runtime.Frame.equipmentSequence;
                float health=target.Health;
                Check(runtime.RequestEquipmentAttack(new Pose(origin,aim)),"Barbed Bat player swing accepted");
                yield return null;
                yield return null;
                Check(target.Health<health,"Player contact applies existing bat damage");
                Check(runtime.Frame.equipmentActions.Any(e=>e.id>before&&e.kind==kind&&e.action==EquipmentAction.Impact),
                    "Player contact publishes an impact");
                Check(sparks.particleCount>0&&chips.particleCount==0,"Player contact emits sparks only");
                CheckClips("player");

                target.Place(player.transform.position+Vector3.right*8,Quaternion.identity);
                yield return new WaitForSeconds(spec.cooldown+.35f);
                var block=GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.name="Barbed Bat contact fixture block";
                block.layer=Layers.Block;
                block.transform.position=origin+Vector3.forward*(spec.range*.58f);
                block.transform.localScale=Vector3.one*.38f;
                Physics.SyncTransforms();
                before=runtime.Frame.equipmentSequence;
                Check(runtime.RequestEquipmentAttack(new Pose(origin,Quaternion.identity)),"Barbed Bat block swing accepted");
                yield return null;
                yield return null;
                Check(runtime.Frame.equipmentActions.Any(e=>e.id>before&&e.kind==kind&&e.action==EquipmentAction.Impact),
                    "Block contact publishes an impact");
                Check(sparks.particleCount>0&&chips.particleCount>0,"Block contact emits sparks and chips");
                CheckClips("block");

                Object.Destroy(block);
                yield return new WaitForSeconds(spec.cooldown+.45f);
                Physics.SyncTransforms();
                before=runtime.Frame.equipmentSequence;
                Check(runtime.RequestEquipmentAttack(new Pose(origin,Quaternion.identity)),"Barbed Bat air swing accepted");
                yield return null;
                yield return null;
                Check(runtime.Frame.equipmentActions.Any(e=>e.id>before&&e.kind==kind&&e.action==EquipmentAction.Shot),
                    "Air swing still publishes the swing event");
                Check(!runtime.Frame.equipmentActions.Any(e=>e.id>before&&e.kind==kind&&e.action==EquipmentAction.Impact),
                    "Air swing publishes no impact");
                Check(sparks.particleCount==0&&chips.particleCount==0,"Air swing leaves both impact emitters clear");
                CheckClips(null);

                var pickupPoint = player.transform.position + Vector3.right * 4 + Vector3.up * .7f;
                runtime.RegisterPickup(new PickupSource { Kind = kind, Position = pickupPoint, Duration = 5 });
                yield return new WaitForSeconds(.45f);
                Check(heldMesh && Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Any(filter =>
                        filter.sharedMesh == heldMesh && (filter.transform.position - pickupPoint).sqrMagnitude < 1 &&
                        filter.GetComponentsInParent<Transform>().Any(t => t.name == "Live equipment model")),
                    "World pickup displays the same Peppermint Slugger mesh as the held bat");
            }
            finally
            {
                CandyAudioEngine.SoundPlayed -= RecordClip;
            }
        }

        static IEnumerator CosmeticWeapons(MatchModeRuntime runtime,CastleSurvivor player,CastleSurvivor target)
        {
            const EquipmentKind dagger=EquipmentKind.Dagger;
            var spec=EquipmentSpecifications.Get(dagger);
            target.Place(player.transform.position+Vector3.forward*1.07f,Quaternion.identity);
            Check(runtime.GiveEquipment(dagger),"The color-matched dagger equips");
            yield return new WaitForSeconds(.24f);
            CheckPalette(player,dagger,"CosmeticCandy");

            var origin=player.ViewPose.position+Vector3.forward*.32f;
            var aim=Quaternion.LookRotation(target.transform.position+Vector3.up*.55f-origin);
            float health=target.Health;
            Check(runtime.RequestEquipmentAttack(new Pose(origin,aim)),"Player thrust accepted");
            yield return null;
            yield return null;
            Check(target.Health<health,"Player contact deals dagger damage");
            CheckStrike("Visual - dagger player sparks",player.Color,"Player contact emits the attacker-colored sparks");

            target.Place(player.transform.position+Vector3.right*8,Quaternion.identity);
            yield return new WaitForSeconds(spec.cooldown+.15f);
            var testBlock=GameObject.CreatePrimitive(PrimitiveType.Cube);
            testBlock.name="Dagger contact fixture block";
            testBlock.layer=Layers.Block;
            testBlock.transform.position=origin+Vector3.forward*(spec.range*.67f);
            testBlock.transform.localScale=Vector3.one*.38f;
            Physics.SyncTransforms();
            try
            {
                Check(runtime.RequestEquipmentAttack(new Pose(origin,Quaternion.identity)),"Block thrust accepted");
                yield return null;
                yield return null;
                CheckStrike("Visual - dagger block sparks",player.Color,"Block contact emits the attacker-colored block sparks");
            }
            finally
            {
                testBlock.SetActive(false);
                Object.Destroy(testBlock);
            }

            yield return new WaitForSeconds(spec.cooldown+.15f);
            int first=runtime.Frame.equipmentSequence;
            Check(runtime.RequestEquipmentAttack(new Pose(origin,Quaternion.identity)),"Air thrust accepted");
            yield return null;
            yield return null;
            CheckStrike("Visual - dagger trail",Color.Lerp(player.Color,Color.white,.18f),"Air thrust shows the colored trail");
            Check(!runtime.Frame.equipmentActions.Any(e=>e.id>first&&e.kind==dagger&&e.action==EquipmentAction.Impact),
                "Air thrust produces no contact event");

            Check(runtime.GiveEquipment(EquipmentKind.StockPistol),"Legacy stock pistol remains a distinct weapon");
            yield return null;
            var legacy=player.transform.Find("Visual - "+EquipmentKind.StockPistol);
            Check(legacy&&legacy.GetComponentsInChildren<MeshRenderer>(true).All(r=>!r.sharedMaterial||
                  !r.sharedMaterial.name.StartsWith("Foundry Cosmetic",StringComparison.Ordinal)),
                  "Legacy stock pistol retains its model and palette");
            const EquipmentKind pistol=EquipmentKind.CompactSidearm;
            Check(runtime.GiveEquipment(pistol),"Compact sidearm equips under its own weapon identity");
            yield return new WaitForSeconds(.26f);
            CheckPalette(player,pistol,"SidearmGlossLight");
            Check(EquipmentModelData.Parts.TryGetValue(pistol, out var pickupParts) &&
                pickupParts.Any(part => part.material && part.material.name == "Water pistol Barrel") &&
                pickupParts.Any(part => part.material && part.material.name == "Water pistol Juice"),
                "Pickup includes the approved clear shell and baked liquid");
            var rig=player.GetComponent<CandyPlayerAvatar>().Rig;
            var previous=rig.BaseAppearanceColor;
            try
            {
                rig.SetTint(new Color(.16f,.63f,.92f));
                yield return null;
                yield return null;
                CheckPalette(player,pistol,"SidearmGlossLight");
            }
            finally
            {
                rig.SetTint(previous);
            }
            target.Place(player.transform.position+Vector3.forward*5,Quaternion.identity);
            Physics.SyncTransforms();
            yield return new WaitForSeconds(.23f);
            aim=Quaternion.LookRotation(target.transform.position+Vector3.up*.55f-origin);
            health=target.Health;
            string beforeShot = runtime.CaptureFrameJson();
            Check(runtime.RequestEquipmentAttack(new Pose(origin,aim)),"Compact sidearm fires through the existing attack path");
            Check(target.Health<health,"Compact sidearm damages the player target");
            string afterShot = runtime.CaptureFrameJson();
            var snapshot = JsonUtility.FromJson<MatchFrame>(afterShot);
            bool validFrame = ModeFrameValidation.Frame(snapshot, Services.World.Blocks.Count);
            if (!validFrame)
            {
                File.WriteAllText(ProjectPath.Report("CompactSidearm-before-shot.json"), beforeShot);
                File.WriteAllText(ProjectPath.Report("CompactSidearm-after-shot.json"), afterShot);
            }
            Check(snapshot.equipmentActions.Any(action => action.kind == pistol && action.action == EquipmentAction.Impact),
                "Compact sidearm emits the impact cue");
            Check(ModeFrameValidation.EquipmentActions(snapshot), "The multiplayer action validator accepts the compact-sidearm impact");
            Check(validFrame, "The complete match snapshot validates after the compact-sidearm impact");
            Check(runtime.EquipmentFor(runtime.LocalActorId).rounds==EquipmentSpecifications.Get(pistol).magazine-1,
                "Sidearm consumes a round from the existing magazine");
        }

        static void CheckStrike(string name,Color expected,string label)
        {
            var line=Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None)
                .FirstOrDefault(item=>item.name==name&&item.enabled);
            Check(line&&SameRgb(line.startColor,expected),label);
        }

        static void CheckPalette(CastleSurvivor player,EquipmentKind kind,string lightFinish)
        {
            var model=player.transform.Find("Visual - "+kind);
            Check(model,kind+" visible model exists");
            var block = new MaterialPropertyBlock();
            if (kind == EquipmentKind.CompactSidearm)
            {
                var water = model.GetComponentInChildren<CandyJuiceReloadView>(true);
                Check(water && water.Muzzle, "The approved water pistol and its muzzle are mounted");
                var surfaces = model.GetComponentsInChildren<Renderer>(true);
                var juice = surfaces.FirstOrDefault(r => r.sharedMaterial && r.sharedMaterial.name == "Water pistol Juice");
                var barrel = surfaces.FirstOrDefault(r => r.sharedMaterial && r.sharedMaterial.name == "Water pistol Barrel");
                Check(juice && barrel, "The water pistol has its liquid and clear shell");
                if (!juice || !barrel) return;
                var color = player.GetComponent<CandyPlayerAvatar>().Rig.BaseAppearanceColor;
                juice.GetPropertyBlock(block);
                Check(SameRgb(block.GetColor("_BaseColor"), color), "Water pistol liquid uses the avatar color");
                barrel.GetPropertyBlock(block);
                var shell = block.GetColor("_BaseColor");
                Check(shell.a >= .28f && shell.a <= .38f && SameRgb(shell, Color.Lerp(color, Color.white, .12f)),
                    "Water pistol shell is translucent and avatar tinted");
                return;
            }
            var parts=model.GetComponentsInChildren<MeshRenderer>(true);
            Color Read(string suffix)
            {
                var part=parts.FirstOrDefault(item=>item.sharedMaterial&&item.sharedMaterial.name=="Foundry "+suffix);
                Check(part,kind+" has the "+suffix+" region");
                part.GetPropertyBlock(block);
                return block.GetColor("_BaseColor");
            }
            var tintPart = parts.FirstOrDefault(item => item.sharedMaterial &&
                item.sharedMaterial.shader.name == "DeadlyJenga/CandyTintSurface");

            if (tintPart) tintPart.GetPropertyBlock(block);
            Color light = tintPart ? block.GetColor("_ShadeLight") : Read(lightFinish);
            Color dark = tintPart ? block.GetColor("_ShadeDark") : Read("CosmeticDark");
            Color normal = tintPart ? block.GetColor("_ShadeBase") :
                Read(kind == EquipmentKind.CompactSidearm ? "SidearmGlossBase" : "CosmeticBase");
            var expected=player.GetComponent<CandyPlayerAvatar>().Rig.BaseAppearanceColor;
            var shadeType=typeof(CandyWeaponVisual).Assembly.GetType("DeadlyJenga.CandyPlayers.CandyCosmeticShade");
            var palette=shadeType.GetMethod("PlayerShade");
            var expectedLight=(Color)palette.Invoke(null,new object[]{expected,AvatarHairShade.Light});
            var expectedDark=(Color)palette.Invoke(null,new object[]{expected,AvatarHairShade.Dark});
            Check(SameRgb(normal,expected)&&SameRgb(light,expectedLight)&&SameRgb(dark,expectedDark),
                  kind+" applies the exact wardrobe shades for "+expected);
        }

        static bool SameRgb(Color a,Color b)=>Mathf.Abs(a.r-b.r)+Mathf.Abs(a.g-b.g)+Mathf.Abs(a.b-b.b)<.02f;

        static IEnumerator CheckRocketCandy(MatchModeRuntime runtime,CastleSurvivor player)
        {
            const EquipmentKind kind=EquipmentKind.RocketLauncher;
            string actor=runtime.LocalActorId;
            Check(runtime.GiveEquipment(kind),"Single-load RPG equips");
            var start=runtime.EquipmentFor(actor);
            Check(start.rounds==1&&start.rocketCandyVariant>=1&&start.rocketCandyVariant<=RocketCandy.VariantCount,
                "The RPG begins with one colored lollipop");
            float deadline=Time.realtimeSinceStartup+2;
            GameObject loaded=null;
            while(!loaded&&Time.realtimeSinceStartup<deadline)
            {
                yield return null;
                loaded=GameObject.Find("Front-loaded lollipop");
            }
            Check(loaded,"A lollipop is visible in the muzzle");
            var tint=new MaterialPropertyBlock();
            if (!loaded) yield break;
            var candy=loaded.transform.Find("Round lollipop").GetComponent<MeshRenderer>();
            var paper = loaded.transform.Find("White bore-fit stick");
            float authoredGap = candy.transform.localPosition.z - candy.transform.localScale.z * .5f;
            float scale = Mathf.Abs(loaded.transform.lossyScale.z);
            float worldGap = authoredGap * scale;
            Check(paper && Mathf.Abs(paper.localScale.y * 2 - RocketCandy.StickLength) < .01f &&
                Mathf.Abs(candy.transform.localScale.x - .375f) < .01f &&
                Mathf.Abs(authoredGap - .20f) < .01f && worldGap > .05f && worldGap < .11f,
                $"Smaller held candy sits clear of the muzzle with {worldGap*100:F1} cm of visible stick");
            candy.GetPropertyBlock(tint);
            Check(tint.GetColor("_BaseColor")==RocketCandy.ColorFor(start.rocketCandyVariant),
                "The equipped avatar shows the authoritative loaded color");
            int first=runtime.Frame.equipmentSequence;
            Pose AimFromPlayer() => new Pose(player.ViewPose.position + Vector3.forward * .4f,
                Quaternion.LookRotation(new Vector3(0,.12f,1)));
            var muzzle = AimFromPlayer();
            var target=GameObject.CreatePrimitive(PrimitiveType.Cube);
            target.name="Rocket candy contact fixture";
            target.layer=Layers.Block;
            target.transform.position=muzzle.position+muzzle.rotation*Vector3.forward*7;
            target.transform.localScale=new Vector3(1.4f,1.5f,.42f);
            Physics.SyncTransforms();
            Check(runtime.RequestEquipmentAttack(muzzle),"Loaded lollipop fires");
            var incoming=runtime.EquipmentFor(actor);
            var shot=runtime.Frame.weaponProjectiles.SingleOrDefault(p=>p.kind==kind&&p.owner==actor);
            var cue=runtime.Frame.equipmentActions.SingleOrDefault(a=>a.id>first&&a.kind==kind&&a.action==EquipmentAction.Shot);
            Check(shot!=null&&cue!=null&&shot.rocketCandyVariant==start.rocketCandyVariant&&
                cue.rocketCandyVariant==start.rocketCandyVariant,"Projectile, muzzle flash and rear exhaust use the fired color");
            float showUntil=Time.realtimeSinceStartup+.35f;
            TrailRenderer exhaust=null;
            while(!exhaust&&Time.realtimeSinceStartup<showUntil)
            {
                yield return null;
                var tip=GameObject.Find("Lollipop stick-tip exhaust");
                if(tip)exhaust=tip.GetComponent<TrailRenderer>();
            }
            Check(exhaust&&Mathf.Abs(exhaust.startColor.b-RocketCandy.ColorFor(start.rocketCandyVariant).b)<.005f&&
                Mathf.Abs(exhaust.startColor.r-RocketCandy.ColorFor(start.rocketCandyVariant).r)<.005f,
                "Visible propulsion starts at the lollipop stick in the fired color");
            var flyingCandy = exhaust ? exhaust.transform.parent.Find("Round candy projectile") : null;
            Check(flyingCandy && paper && Mathf.Abs(flyingCandy.lossyScale.z - candy.transform.lossyScale.z) < .003f &&
                Mathf.Abs(flyingCandy.localPosition.z - candy.transform.localPosition.z) < .003f &&
                Mathf.Abs(exhaust.transform.localPosition.z -
                    (paper.localPosition.z - paper.localScale.y)) < .003f,
                "Fired candy matches the held shape, scale and rear exhaust tip");
            float impactUntil=Time.time+.9f;
            EquipmentActionFrame impact=null;
            while(impact==null&&Time.time<impactUntil)
            {
                yield return null;
                impact=runtime.Frame.equipmentActions.FirstOrDefault(a=>a.id>first&&a.kind==kind&&a.action==EquipmentAction.Impact);
            }
            Check(impact!=null&&impact.rocketCandyVariant==start.rocketCandyVariant&&
                Vector3.Distance(impact.position,target.transform.position)<.65f,"Block detonation uses the same fired color");
            target.SetActive(false);
            Object.Destroy(target);
            Check(incoming.rounds==0&&incoming.reloadRemaining>0&&
                incoming.rocketCandyVariant!=start.rocketCandyVariant,"Shot empties the chamber and selects a different reload color");
            Check(!runtime.RequestEquipmentAttack(AimFromPlayer()),"Second shot is blocked by the reload");
            float remaining=runtime.EquipmentFor(actor).reloadRemaining;
            yield return new WaitForSeconds(Mathf.Max(0,remaining-1.58f));
            Check(!runtime.RequestEquipmentAttack(AimFromPlayer()),"Cooldown ending does not skip the reload");
            candy.GetPropertyBlock(tint);
            Check(loaded.activeInHierarchy&&loaded.transform.localPosition.z>1.22f&&
                tint.GetColor("_BaseColor")==RocketCandy.ColorFor(incoming.rocketCandyVariant),
                "The replacement color is already visible as the avatar brings the round to the muzzle");
            Check(Vector3.Dot(loaded.transform.parent.forward, Vector3.up) > .65f,
                "The desktop survivor lowers the launcher into the upright reload stance");
            float midLoad = loaded.transform.localPosition.z;
            deadline=Time.realtimeSinceStartup+6;
            while(runtime.EquipmentFor(actor).reloadRemaining>0&&Time.realtimeSinceStartup<deadline)
                yield return null;
            yield return null;
            Check(loaded.activeInHierarchy && midLoad - loaded.transform.localPosition.z > .20f &&
                Mathf.Abs(loaded.transform.localPosition.z - 1.065f) < .01f,
                "The long round travels down the muzzle and seats at the end of the reload");
            var reloaded=runtime.EquipmentFor(actor);
            Check(reloaded.rounds==1&&reloaded.reloadRemaining==0&&
                reloaded.rocketCandyVariant==incoming.rocketCandyVariant,"One new lollipop seats with the chosen color");
            Check(ModeFrameValidation.Frame(JsonUtility.FromJson<MatchFrame>(runtime.CaptureFrameJson()),Services.World.Blocks.Count),
                "Snapshot with a colored lollipop passes validation");
            // The first blast can move the player away from the original validated muzzle.
            Check(runtime.RequestEquipmentAttack(AimFromPlayer()),"The newly loaded lollipop can fire");
        }

        static IEnumerator SawStaffContacts(MatchModeRuntime runtime, CastleSurvivor player, CastleSurvivor target)
        {
            const EquipmentKind kind = EquipmentKind.SawStaff;
            var spec = EquipmentSpecifications.Get(kind);
            Check(runtime.GiveEquipment(kind) && runtime.EquipmentFor(runtime.LocalActorId).drawn,
                "Saw Wheel Staff equips and draws");

            target.Place(player.transform.position + Vector3.right * 8, Quaternion.identity);
            yield return new WaitForSeconds(.25f);
            var origin = player.ViewPose.position + Vector3.forward * .35f;
            var forward = new Pose(origin, Quaternion.identity);
            float health = target.Health;
            int before = runtime.Frame.equipmentSequence;
            var model = player.transform.Find("Visual - " + kind);
            var wheel = model ? model.Find("Serrated saw wheel - strawberry candy") : null;
            Check(wheel && wheel.GetComponentInChildren<MeshFilter>(), "Approved candy wheel mounts on the live rotor");
            var priorRotation = wheel.localRotation;
            yield return new WaitForSeconds(.1f);
            Check(Quaternion.Angle(priorRotation, wheel.localRotation) > 1, "Candy wheel spins while held");
            Check(EquipmentModelData.Parts.TryGetValue(kind, out var pickupParts) &&
                pickupParts.Any(part => part.mesh.name == "Rolled paper stick opaque") &&
                pickupParts.Any(part => part.mesh.name == "Serrated saw wheel - strawberry candy opaque"),
                "Pickup contains the paper stick and strawberry candy head");
            Check(runtime.RequestEquipmentAttack(forward), "Empty-air swing accepted");
            var events = SawStaffEvents(runtime, before);
            Check(events.Length == 1 && events[0].action == EquipmentAction.Shot &&
                events[0].endpoints.Length == 1 &&
                Vector3.Distance(events[0].endpoints[0], origin + Vector3.forward * spec.range) < .01f,
                "Air swing reaches full range and emits no impact");
            Check(Mathf.Approximately(target.Health, health), "Air swing leaves the survivor unharmed");

            yield return new WaitForSeconds(spec.cooldown + .12f);
            var original = Services.World.Blocks.FirstOrDefault(body =>
                body && body.TryGetComponent<CastleBlock>(out _) && body.GetComponent<BoxCollider>().enabled);
            Check(original, "Game scene provides a native CastleBlock for the fixture");
            var block = Object.Instantiate(original.gameObject, origin + Vector3.forward * (spec.range * .60f),
                Quaternion.identity);
            try
            {
                var body = block.GetComponent<Rigidbody>();
                body.isKinematic = true;
                var collider = block.GetComponent<BoxCollider>();
                Physics.SyncTransforms();
                block.transform.position += origin + Vector3.forward * (spec.range * .60f) - collider.bounds.center;
                Physics.SyncTransforms();
                Check(collider.enabled && block.layer == Layers.Block, "Native block collider is enabled on the Block layer");
                before = runtime.Frame.equipmentSequence;
                Check(runtime.RequestEquipmentAttack(forward), "Block swing accepted");
                events = SawStaffEvents(runtime, before);
                Check(events.Length == 2 && events[0].action == EquipmentAction.Shot &&
                    events[1].action == EquipmentAction.Impact &&
                    Vector3.Distance(collider.ClosestPoint(events[1].position), events[1].position) < .03f,
                    "Block swing emits one impact on the native collider");
                Check(Mathf.Approximately(target.Health, health), "Block swing leaves the off-axis survivor unharmed");
            }
            finally
            {
                block.SetActive(false);
                Object.Destroy(block);
            }

            yield return new WaitForSeconds(spec.cooldown + .12f);
            target.Place(player.transform.position + Vector3.forward * 1.05f, Quaternion.identity);
            Physics.SyncTransforms();
            yield return new WaitForSeconds(.25f);
            origin = player.ViewPose.position + Vector3.forward * .35f;
            var playerSwing = new Pose(origin,
                Quaternion.LookRotation(target.transform.position + Vector3.up * .55f - origin));
            health = target.Health;
            before = runtime.Frame.equipmentSequence;
            Check(runtime.RequestEquipmentAttack(playerSwing), "Survivor swing accepted");
            events = SawStaffEvents(runtime, before);
            Check(events.Length == 2 && events[0].action == EquipmentAction.Shot &&
                events[1].action == EquipmentAction.Impact, "Survivor swing emits a single impact");
            float damaged = target.Health;
            float deadline = Time.realtimeSinceStartup + 1.5f;
            while (damaged >= health && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                damaged = target.Health;
            }
            Check(damaged < health, "Production survivor takes damage with Demo deaths disabled");
            File.AppendAllText(Report, $"Survivor health {health:F1} -> {damaged:F1}\n");
        }

        static EquipmentActionFrame[] SawStaffEvents(MatchModeRuntime runtime, int after)
        {
            return runtime.Frame.equipmentActions.Where(action => action.id > after &&
                action.actor == runtime.LocalActorId && action.kind == EquipmentKind.SawStaff).ToArray();
        }

        static IEnumerator StockPistolArt(CastlePlaySession session,MatchModeRuntime runtime,
            CastleSurvivor player,CastleSurvivor target)
        {
            const EquipmentKind kind=EquipmentKind.StockPistol;
            Check(runtime.GiveEquipment(kind),"Production Stock Pistol equips");
            target.Place(player.transform.position+Vector3.right*8,Quaternion.identity);
            yield return new WaitForSeconds(.3f);
            Check(Resources.Load<TextAsset>("StockPistolCompactArt")!=null,"Compact export imports as a Unity TextAsset");
            Check(EquipmentModelData.Parts.TryGetValue(kind,out var parts)&&
                parts.Any(p=>p.material&&p.material.name=="Lacquered black-cherry walnut")&&
                parts.Any(p=>p.material&&p.material.name=="Fine antique gold inlay"),
                "Production model uses the approved walnut and engraving");
            var trails=session.GetComponent<DeadlyJenga.Presentation.CandyBulletTrails>();
            Check(trails!=null,"Production feedback has a projectile trail pool");
            var origin=player.ViewPose.position+Vector3.forward*.4f;
            Physics.SyncTransforms();
            Check(runtime.RequestEquipmentAttack(new Pose(origin,Quaternion.identity)),"Default Stock Pistol shot accepted");
            var block=new MaterialPropertyBlock();
            bool pink=false;
            float deadline=Time.realtimeSinceStartup+2;
            while (!pink && Time.realtimeSinceStartup<deadline)
            {
                yield return null;
                foreach(var item in trails.GetComponentsInChildren<MeshRenderer>())
                {
                    if (item.name!="Visual bullet head") continue;
                    item.GetPropertyBlock(block);
                    var color=block.GetColor("_BaseColor");
                    pink |= color.r>.9f && color.g<.1f && color.b>.35f;
                }
            }
            Check(pink,"The production bullet renders hot pink");
        }

        static IEnumerator PistolMotion(MatchModeRuntime runtime,CastleSurvivor player,CastleSurvivor target)
        {
            target.Place(player.transform.position+Vector3.right*8,Quaternion.identity);
            foreach(var kind in new[]{EquipmentKind.CompactSidearm,EquipmentKind.StockPistol})
            {
                int sequence=runtime.Frame.equipmentSequence;
                Check(runtime.GiveEquipment(kind),"Demo pickup or swap equips "+kind);
                Check(runtime.Frame.equipmentActions.Any(action=>action.id>sequence&&action.kind==kind&&
                    (action.action==EquipmentAction.Pickup||action.action==EquipmentAction.Swap)),"Pickup event starts "+kind);
                yield return null;
                yield return null;
                var model=player.transform.Find("Visual - "+kind);
                Check(model,"Live avatar displays "+kind);
                var gathering=model.localPosition;
                yield return new WaitForSeconds(.42f);
                var drawn=model.localPosition;
                Check(Vector3.Distance(drawn,gathering)>.025f,"Pickup settles into the hand: "+kind);
                if(kind==EquipmentKind.StockPistol)
                    Check(model.GetComponentsInChildren<MeshRenderer>(true).Any(r=>r.sharedMaterial&&
                        r.sharedMaterial.name=="Lacquered black-cherry walnut"),"Fixture uses noir Stock Pistol art");

                bool left=runtime.EquipmentFor(runtime.LocalActorId).leftHanded;
                Check(runtime.RequestEquipment(false,left,false),"Holster input accepted: "+kind);
                yield return new WaitForSeconds(.43f);
                var stowed=model.localPosition;
                Check(Vector3.Distance(drawn,stowed)>.06f,"Model moves into holster: "+kind);
                Check(runtime.RequestEquipment(true,left,false),"Draw input accepted: "+kind);
                yield return new WaitForSeconds(.42f);
                Check(Vector3.Distance(model.localPosition,stowed)>.06f,"Model returns to the hand: "+kind);

                var feed=model.Find("Animated ammunition assembly");
                var water = model.GetComponentInChildren<CandyJuiceReloadView>();
                Check(feed || water, "Model has its reload assembly: " + kind);
                if (!feed && !water) continue;
                var seat = feed ? feed.localPosition : Vector3.zero;
                var spec=EquipmentSpecifications.Get(kind);
                var shot=new Pose(player.ViewPose.position+Vector3.up*.4f,Quaternion.LookRotation(Vector3.up,Vector3.forward));
                for(int i=0;i<spec.magazine;i++)
                {
                    float deadline=Time.time+spec.cooldown+.5f;
                    bool fired=runtime.RequestEquipmentAttack(shot);
                    while(!fired&&Time.time<deadline){yield return null;fired=runtime.RequestEquipmentAttack(shot);}
                    if(!fired)throw new InvalidOperationException("Could not empty the magazine for "+kind);
                }

                bool extracted=false,replacement=false;
                float until=Time.time+spec.reloadSeconds+.5f;
                while(runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining>0&&Time.time<until)
                {
                    yield return null;
                    var state=runtime.EquipmentFor(runtime.LocalActorId);
                    if (water)
                    {
                        extracted |= water.SupportHandWeight > .5f;
                        replacement |= water.VisibleFill > .1f && water.VisibleFill < .95f;
                        continue;
                    }
                    float phase=1-state.reloadRemaining/spec.reloadSeconds;
                    bool displaced=Vector3.Distance(feed.localPosition,seat)>.035f;
                    extracted|=phase<.38f&&displaced&&feed.gameObject.activeSelf;
                    var round=feed.Find("Visible round 1");
                    replacement|=phase>.48f&&displaced&&feed.gameObject.activeSelf&&round&&round.gameObject.activeSelf;
                }
                yield return null;
                if (water)
                {
                    Check(extracted && replacement, "Refill bottle pours visible juice after depletion");
                    Check(water.VisibleFill > .99f && water.SupportHandWeight < .01f &&
                        runtime.EquipmentFor(runtime.LocalActorId).rounds == spec.magazine, "Reservoir reseats full");
                    continue;
                }
                Check(extracted,"Empty magazine extracts: "+kind);
                Check(replacement,"Fresh magazine and top round move into the receiver: "+kind);
                Check(Vector3.Distance(feed.localPosition,seat)<.002f&&
                    runtime.EquipmentFor(runtime.LocalActorId).rounds==spec.magazine,"Magazine reseats and refills: "+kind);
            }
        }

        static IEnumerator BoxingGloveArt(CastlePlaySession session,MatchModeRuntime runtime,
            CastleSurvivor player,CastleSurvivor target)
        {
            const EquipmentKind kind=EquipmentKind.BoxingGlove;
            Check(runtime.GiveEquipment(kind),"Production Boxing Glove equips");
            target.Place(player.transform.position+Vector3.right*8,Quaternion.identity);
            var effects=session.GetComponent<DeadlyJenga.Presentation.CandyMeleeFeedback>();
            Check(effects!=null,"Production session owns melee feedback");
            bool Visible(string name)=>effects.GetComponentsInChildren<LineRenderer>()
                .Any(line=>line.name==name&&line.enabled);
            int Glints()=>effects.GetComponentsInChildren<ParticleSystem>()
                .Where(system=>system.name=="Pooled Boxing Glove contact glints").Sum(system=>system.particleCount);
            yield return new WaitForSeconds(.3f);
            var origin=player.ViewPose.position+Vector3.forward*.22f;
            var pose=new Pose(origin,Quaternion.identity);
            Physics.SyncTransforms();
            Check(runtime.RequestEquipmentAttack(pose),"Empty-air punch accepted");
            yield return null;
            yield return null;
            Check(Visible("Boxing Glove gold ring")&&Visible("Boxing Glove air streak")&&Glints()==0,
                "Air punch shows a gold ripple and wake without contact glints");

            yield return new WaitForSeconds(1.04f);
            var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name="Boxing Glove block contact fixture";
            cube.layer=Layers.Block;
            cube.transform.position=origin+Vector3.forward*.91f;
            cube.transform.localScale=Vector3.one*.46f;
            try
            {
                Physics.SyncTransforms();
                Check(runtime.RequestEquipmentAttack(pose),"Block punch accepted");
                yield return null;
                yield return null;
                Check(Visible("Boxing Glove gold ring")&&Glints()>0&&!Visible("Boxing Glove air streak"),
                    "Block surface gets contact rings and glints");
            }
            finally
            {
                cube.SetActive(false);
                Object.Destroy(cube);
            }
            yield return new WaitForSeconds(1.04f);
            target.Place(player.transform.position+Vector3.forward*.95f,Quaternion.identity);
            yield return new WaitForSeconds(.2f);
            Physics.SyncTransforms();
            float health=target.Health;
            pose.rotation=Quaternion.LookRotation(target.Capsule.bounds.center-origin);
            Check(runtime.RequestEquipmentAttack(pose),"Survivor punch accepted");
            yield return null;
            yield return null;
            Check(target.Health<health&&Glints()>0&&Visible("Boxing Glove gold ring"),
                "Survivor punch damages the target and shows contact effects");
        }

        static IEnumerator NeedleDrillArt(CastlePlaySession session,MatchModeRuntime runtime,
            CastleSurvivor player,CastleSurvivor target)
        {
            const EquipmentKind kind=EquipmentKind.NeedleDrill;
            Check(runtime.GiveEquipment(kind),"Production Needle Drill equips");
            target.Place(player.transform.position+Vector3.right*8,Quaternion.identity);
            yield return new WaitForSeconds(.3f);
            Check(Resources.Load<TextAsset>("NeedleDrillArt")!=null,"Blender export imports as a Unity TextAsset");
            Check(EquipmentModelData.Parts.TryGetValue(kind,out var parts)&&
                parts.Any(p=>p.material&&p.material.name=="Tool-orange molded polymer")&&
                parts.Any(p=>p.material&&p.material.name=="Polished tooth and bit edges"),
                "Production pickup uses the approved tool shell and polished bit");
            var trails=session.GetComponent<DeadlyJenga.Presentation.CandyBulletTrails>();
            Check(trails!=null,"Production session owns the pooled needle travel effects");
            var origin=player.ViewPose.position+Vector3.forward*.6f;
            var pose=new Pose(origin,Quaternion.identity);
            var block=GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name="Needle Drill block contact fixture";
            block.layer=Layers.Block;
            block.transform.position=origin+Vector3.forward*7;
            block.transform.localScale=Vector3.one*.75f;
            Physics.SyncTransforms();
            var held=(IHeldEquipmentRuntime)runtime;
            var importedBit = Resources.Load<GameObject>("EjectedDrillBit")?.GetComponentInChildren<MeshFilter>()?.sharedMesh;
            Check(importedBit && importedBit.bounds.size.z > .23f && importedBit.bounds.size.z < .29f,
                "Unity imports the Blender drill bit at the correct size and axis");
            bool sawTrail=false,sawChips=false;
            float deadline=Time.realtimeSinceStartup+5;
            try
            {
                while (Time.realtimeSinceStartup<deadline&&!sawChips)
                {
                    if (!sawTrail) held.RequestEquipmentTrigger(true,pose);
                    yield return null;
                    sawTrail|=trails.GetComponentsInChildren<Transform>().Any(part=>part.name=="Ejected helical drill bit" &&
                        part.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh == importedBit);
                    var chips=session.GetComponentsInChildren<ParticleSystem>().FirstOrDefault(
                        system=>system.name=="Pooled Needle Drill candy chips");
                    sawChips=chips&&chips.particleCount>0;
                }
                Check(sawTrail,"Production shot renders the exported helical bit in flight");
                Check(sawChips,"Production block impact emits the pooled candy chips");
                var pack = player.GetComponentsInChildren<Transform>(true).FirstOrDefault(part =>
                    part.name == "Animated ammunition assembly" && part.GetComponentsInChildren<MeshFilter>()
                        .Any(filter => filter.sharedMesh && filter.sharedMesh.name == "Needle Drill | Carbon rubber overmold"));
                Check(pack, "Drill body mounts the new detachable pack on the production feed");
                var spec = EquipmentSpecifications.Get(kind);
                deadline = Time.realtimeSinceStartup + Mathf.Max(10f, spec.magazine * (spec.cooldown + .25f) + 4f);
                while (runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining <= 0 && Time.realtimeSinceStartup < deadline)
                {
                    held.RequestEquipmentTrigger(true, pose);
                    yield return null;
                }
                held.RequestEquipmentTrigger(false, pose);
                bool withdrew = false;
                Check(runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining > 0, "Empty needle magazine starts battery swap");
                deadline = Time.realtimeSinceStartup + spec.reloadSeconds + 4;
                while (runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining > 0 && Time.realtimeSinceStartup < deadline)
                {
                    withdrew |= pack && pack.localPosition.magnitude > .08f;
                    yield return null;
                }
                yield return null;
                Check(withdrew && pack && pack.localPosition.magnitude < .01f &&
                    runtime.EquipmentFor(runtime.LocalActorId).rounds == spec.magazine,
                    "Battery withdraws, reseats and restores the needle magazine");
            }
            finally
            {
                held.RequestEquipmentTrigger(false,pose);
                Object.Destroy(block);
            }
        }

        static IEnumerator CheckFinalPolish(CastlePlaySession session, MatchModeRuntime runtime,
            CastleSurvivor player, CastleSurvivor target)
        {
            const System.Reflection.BindingFlags instanceFlags = System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
            const System.Reflection.BindingFlags staticFlags = System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Static;
            var ranged = (EquipmentKind[][])typeof(CastleWorldMenu).GetField("WheelGroups", staticFlags).GetValue(null);
            var desktop = (EquipmentKind[][])typeof(CandyDemoHud).GetField("DesktopWheelItems", staticFlags).GetValue(null);
            Check(ranged[0].Contains(EquipmentKind.CompactSidearm) && desktop[0].Contains(EquipmentKind.CompactSidearm),
                "Both Developer ranged catalogues include the Compact Sidearm");
            Check(runtime.GiveEquipment(EquipmentKind.CompactSidearm) &&
                runtime.EquipmentFor(runtime.LocalActorId).kind == EquipmentKind.CompactSidearm,
                "The real Developer give route equips the Compact Sidearm");

            for (int i = 0; i < 3; i++) Check(session.SurvivorBots.SpawnOne(), "Spawn live Demo bot " + (i + 2));
            yield return new WaitForSeconds(.35f);
            var demoBots = runtime.Frame.players.Where(row => row.bot).ToArray();
            Check(demoBots.Length >= 4 && demoBots.Select(row => (Color32)row.color).Distinct().Count() >= 4,
                "Demo's existing palette assignment gives four actual bots different displayed colors");
            foreach (var bot in demoBots)
                Check(((Color32)runtime.FindActor(bot.id).Color).Equals((Color32)bot.color),
                    "Live bot rendering identity agrees with the Demo color snapshot");

            Check(runtime.GiveEquipment(EquipmentKind.MurderSword), "Game equips the Murderer Sword");
            yield return new WaitForSeconds(.65f);
            var sword = player.transform.Find("Visual - MurderSword/Garnet Murderer Sword opaque");
            Check(sword && !ShaderUtil.ShaderHasError(sword.GetComponent<MeshRenderer>().sharedMaterial.shader),
                "The actual Murderer Sword uses its Garnet mesh and compiled shader");
            var swordData = Resources.Load<TextAsset>("GarnetMurdererSword");
            bool garnet = false;
            using (var reader = new BinaryReader(new MemoryStream(swordData.bytes)))
            {
                reader.ReadUInt32();
                int sections = reader.ReadInt32();
                for (int s = 0; s < sections; s++)
                {
                    reader.ReadUInt16();
                    int vertices = reader.ReadInt32();
                    int indices = reader.ReadInt32();
                    for (int v = 0; v < vertices; v++)
                    {
                        reader.BaseStream.Position += 24;
                        float r = reader.ReadSingle(), g = reader.ReadSingle(), b = reader.ReadSingle();
                        garnet |= r > .25f && r < .5f && g < .06f && b < .12f;
                        reader.BaseStream.Position += 20;
                    }
                    reader.BaseStream.Position += indices * 4L;
                }
            }
            Check(garnet, "Visible vertex colors include the authored deep red garnet lacquer");

            Check(runtime.GiveEquipment(EquipmentKind.GrenadeLauncher), "Game equips the Sugar Corps launcher");
            yield return new WaitForSeconds(.65f);
            var launcher = player.transform.Find("Visual - GrenadeLauncher");
            var meter = Enumerable.Range(1, 6).Select(i => launcher.Find("Cells light " + i))
                .Select(go => go ? go.GetComponentInChildren<MeshRenderer>() : null).ToArray();
            Check(meter.All(renderer => renderer), "All six original CELLS segments mount on the live launcher");
            var block = new MaterialPropertyBlock();
            int LitCells()
            {
                return meter.Count(renderer =>
                {
                    renderer.GetPropertyBlock(block);
                    return block.GetFloat("_IndicatorLevel") > .5f;
                });
            }
            Check(LitCells() == 6, "CELLS meter starts full");
            var muzzle = new Pose(player.ViewPose.position + Vector3.forward * .6f,
                Quaternion.LookRotation(new Vector3(0,.4f,1)));
            for (int i = 0; i < 6; i++)
            {
                Check(runtime.RequestEquipmentAttack(muzzle), "Launcher fires live round " + (i + 1));
                yield return new WaitForSeconds(.08f);
                Check(LitCells() == 5 - i, "CELLS meter reflects " + (5 - i) + " remaining rounds");
                if (i < 5) yield return new WaitForSeconds(.78f);
            }
            yield return new WaitForSeconds(2.9f);
            Check(LitCells() == 6, "CELLS meter returns to six after reload");

            var hud = player.GetComponent<CandyStaminaHud>();
            var head = player.viewCamera;
            var own = runtime.Frame.players.Single(row => row.id == runtime.LocalActorId);
            var grip = typeof(CastleSurvivor).GetProperty("GripRemaining", instanceFlags);
            var vr = typeof(CastleSurvivor).GetProperty("IsVR", instanceFlags);
            var jump = Resources.Load<EffectType>("Powerups/Jump3x");
            var speed = Resources.Load<EffectType>("Powerups/Speed2x");
            var receiver = (IAffectable)player;
            session.SetMenu(false);
            head.enabled = true;
            bool wasPaused = player.InputSuspended;
            var priorGrip = grip.GetValue(player);
            var priorHealth = own.health;
            try
            {
                vr.SetValue(player, true);
                player.InputSuspended = false;
                own.health = .45f;
                receiver.Apply(new Effect { type = jump, strength = 1, duration = 5 });
                receiver.Apply(new Effect { type = speed, strength = 1, duration = 5 });
                grip.SetValue(player, .20f);
                var view = (IPlayerView)player;
                File.AppendAllText(Report, $"VR setup menu={session.MenuOpen} active={session.ActiveCamera == head} controlled={view.ControlledHere} camera={head.isActiveAndEnabled} input={player.InputSuspended} role={own.role} phase={runtime.Frame.phase} health={player.Health} grip={((IMovementState)player).Stamina} jump={receiver.Has(jump)} speed={receiver.Has(speed)}\n");
                hud.Present(player, 2);
                // Q97: one head-camera mesh draws the body feedback on PC and in VR (no canvas).
                var shell = hud.VrRenderer;
                var material = hud.ScreenMaterial;
                if (shell) File.AppendAllText(Report, $"VR shell enabled={shell.enabled} parent={shell.transform.parent == head.transform} layer={shell.gameObject.layer} mask={head.cullingMask}\n");
                Check(shell && shell.enabled && shell.transform.parent == head.transform &&
                    (head.cullingMask & (1 << shell.gameObject.layer)) != 0 && material && material.GetVector("_HeadView").z > .5f,
                    "VR body feedback uses a visible head-camera mesh in the head-fixed lens view");
                var state = material.GetVector("_State");
                Check(state.x > .5f && state.y > .2f && !ShaderUtil.ShaderHasError(material.shader),
                    "VR routed plane displays stamina and health using the compiled shader");
                var tint = material.GetVector("_Powerups");
                Check(tint.x > .9f && tint.y > .9f, "Both live jump and speed timers drive their independent VR vignette channels");
                receiver.Remove(jump);
                hud.Present(player, 2);
                tint = material.GetVector("_Powerups");
                Check(tint.x == 0 && tint.y > .9f, "Ending the jump effect clears purple without clearing lime");
            }
            finally
            {
                receiver.Remove(jump); receiver.Remove(speed); vr.SetValue(player, false);
                player.InputSuspended = wasPaused; grip.SetValue(player, priorGrip); own.health = priorHealth;
                hud.Present(player, 2);
            }

            var inspection = ((IPlayableCharacter)player).ThirdPerson;
            inspection.Begin();
            yield return null;
            var orbit = CandyThirdPersonInspection.Current;
            Check(inspection.Inspecting && orbit && orbit.InspectionCamera,
                "The live Developer inspection opens its third-person camera");
            var before = orbit.InspectionCamera.transform.rotation;
            var pad = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Gamepad>();
            try
            {
                for (int i = 0; i < 24; i++)
                {
                    UnityEngine.InputSystem.LowLevel.InputState.Change(pad.rightStick, new Vector2(.9f, .15f));
                    pad.MakeCurrent();
                    yield return null;
                }
                Check(Quaternion.Angle(before, orbit.InspectionCamera.transform.rotation) > 8,
                    "Right-stick input actually rotates the live third-person camera");
            }
            finally
            {
                UnityEngine.InputSystem.InputSystem.RemoveDevice(pad);
                inspection.End();
            }
        }

        static IEnumerator CheckWeaponRefinement(CastlePlaySession session, MatchModeRuntime runtime,
            CastleSurvivor player, CastleSurvivor target)
        {
            var id = runtime.LocalActorId;
            var muzzle = new Pose(player.ViewPose.position + Vector3.forward * .6f, Quaternion.identity);
            target.Place(player.transform.position + Vector3.right * 8, Quaternion.identity);
            Check(runtime.GiveEquipment(EquipmentKind.DualRifle), "Real round equips rifle/shotgun");
            yield return new WaitForSeconds(.55f);
            Check(runtime.RequestEquipmentAttack(muzzle), "Rifle fires");
            Check(!runtime.RequestEquipmentAttack(muzzle), "Rifle still enforces cooldown");
            yield return new WaitForSeconds(.40f);
            Check(runtime.RequestEquipmentAttack(muzzle), "Rifle fires again at 400 ms, below the former 650 ms interval");

            Check(runtime.GiveEquipment(EquipmentKind.Blaster), "Real round equips Alien Blaster");
            yield return new WaitForSeconds(.55f);
            Check(runtime.RequestEquipmentAttack(muzzle), "Alien Blaster fires at full charge");
            float firstHeat = runtime.EquipmentFor(id).charge;
            Check(firstHeat > 0 && firstHeat < .5f, "First accepted shot depletes only part of the charge");
            yield return new WaitForSeconds(1.05f);
            Check(runtime.EquipmentFor(id).charge < firstHeat && runtime.EquipmentFor(id).reloadRemaining == 0,
                "Partial charge refills during a pause without a forced vent");
            int sustainedShots = 0;
            while (sustainedShots < 10 && runtime.EquipmentFor(id).reloadRemaining <= 0)
            {
                Check(runtime.RequestEquipmentAttack(muzzle), "Sustained blaster shot " + (++sustainedShots));
                if (runtime.EquipmentFor(id).reloadRemaining <= 0)
                    yield return new WaitForSeconds(.24f);
            }
            Check(sustainedShots == 10 && runtime.EquipmentFor(id).charge > .95f,
                "Sustained fire overheats while preserving partially recovered heat");
            yield return new WaitForSeconds(.55f);
            Check(runtime.EquipmentFor(id).reloadRemaining > 0 &&
                !runtime.RequestEquipmentAttack(muzzle), "Vent still locks fire after the shot cooldown expires");
            var root = runtime.FindParticipantRoot(id);
            var blaster = root ? root.Find("Visual - Blaster") : null;
            var hatch = blaster ? blaster.Find("Open cooling hatch pose") : null;
            Check(hatch && hatch.gameObject.activeSelf &&
                hatch.GetComponentsInChildren<SkinnedMeshRenderer>().Length == 2,
                "Venting displays the two authored hatch blend shapes");
            var panel = hatch ? hatch.Find("Crimson Alien cooling pose opaque")?.GetComponent<Renderer>() : null;
            var paint = new MaterialPropertyBlock();
            if (panel) panel.GetPropertyBlock(paint);
            Check(panel && paint.GetFloat("_BlasterVentFlash") > 0 && paint.GetFloat("_BlasterCharge") == 0,
                "The side charge panels flash red during actual overheat");
            yield return new WaitForSeconds(1.45f);
            Check(!hatch.gameObject.activeSelf && runtime.RequestEquipmentAttack(muzzle),
                "Hatch closes and the weapon fires again after cooling");

            Check(runtime.GiveEquipment(EquipmentKind.BarbedBat), "Real round equips the bat");
            yield return new WaitForSeconds(.75f);
            var bat = player.transform.Find("Visual - BarbedBat");
            Check(bat && Vector3.Dot(bat.forward, Vector3.up) > .5f, "Desktop bat rests upright");

            Check(runtime.GiveEquipment(EquipmentKind.LaserAxe), "Real round equips the Titan Axe");
            yield return new WaitForSeconds(.75f);
            var axe = player.transform.Find("Visual - LaserAxe");
            var playerAvatar = player.GetComponent<CandyPlayerAvatar>();
            var leftHand = playerAvatar.LastFrame.left.position;
            var rightHand = playerAvatar.LastFrame.right.position;
            bool leftDominant = runtime.EquipmentFor(id).leftHanded;
            var upper = leftDominant ? leftHand : rightHand;
            var lower = leftDominant ? rightHand : leftHand;
            float shaftAlignment = axe ? Vector3.Dot(axe.forward, (upper - lower).normalized) : 0;
            float bladeFacing = axe ? Vector3.Dot(axe.up, player.ViewPose.rotation * Vector3.forward) : 0;
            File.AppendAllText(Report, $"Titan Axe scale={playerAvatar.LastFrame.scale:F3} dominant={upper} support={lower} shaft={shaftAlignment:F3} blade={bladeFacing:F3}\n");
            Check(axe && upper.y - lower.y > .10f * playerAvatar.LastFrame.scale &&
                shaftAlignment > .82f &&
                bladeFacing > .65f,
                "Titan Axe lies across the two hands with head forward and the dominant grip higher");

            Check(runtime.GiveEquipment(EquipmentKind.RocketLauncher), "Real round equips the lollipop launcher");
            yield return new WaitForSeconds(.75f);
            var stick = player.transform.Find("Visual - RocketLauncher/Front-loaded lollipop/White bore-fit stick");
            Check(stick && Mathf.Abs(stick.localScale.y * 2 - 1.40f) < .01f && stick.localScale.x < .05f,
                "The deployed lollipop has a long slim loading shaft");

            Check(runtime.GiveEquipment(EquipmentKind.DualUzi), "Real round equips both Spikers");
            yield return new WaitForSeconds(.75f);
            var primarySpiker = player.transform.Find("Visual - DualUzi");
            var secondarySpiker = player.transform.Find("Visual - paired DualUzi");
            Check(primarySpiker && secondarySpiker, "Both Spikers mount on the actual player");
            var eye = player.viewCamera.transform;
            var idlePrimary = eye.InverseTransformPoint(primarySpiker.position);
            var idleSecondary = eye.InverseTransformPoint(secondarySpiker.position);
            yield return FirearmUpgradeChecks.Aim(session, player, 1.25f, () =>
            {
                var primary = eye.InverseTransformPoint(primarySpiker.position);
                var secondary = eye.InverseTransformPoint(secondarySpiker.position);
                var sights = session.GetComponent<DeadlyJenga.Presentation.CandyGunSights>();
                Check(sights.Aiming && !sights.DrawsScopeOverlay && sights.Magnification > 1,
                    "Spikers zoom on the central camera without a one-gun optic");
                Check(Mathf.Abs(primary.y - idlePrimary.y) < .035f &&
                    Mathf.Abs(secondary.y - idleSecondary.y) < .035f &&
                    primary.z < idlePrimary.z - .030f * playerAvatar.LastFrame.scale &&
                    secondary.z < idleSecondary.z - .030f * playerAvatar.LastFrame.scale,
                    "Aiming brings both Spikers closer at the same height");
            });

            Check(runtime.GiveEquipment(EquipmentKind.BoxingGlove), "Real round equips the boxing glove");
            yield return new WaitForSeconds(.55f);
            var lining = Resources.Load<GameObject>("BoxingGloveLining")?.GetComponentInChildren<MeshFilter>()?.sharedMesh;
            Check(lining && EquipmentModelData.Parts.TryGetValue(EquipmentKind.BoxingGlove, out var glove) &&
                glove.Any(part => part.mesh == lining),
                "World pickup uses the imported padded glove cavity");
            yield return NeedleDrillArt(session, runtime, player, target);
        }

        static IEnumerator CheckFallbackDagger(MatchModeRuntime runtime, CastleSurvivor player, CastleSurvivor target, ModeRules rules)
        {
            rules.defaultDagger=true;runtime.Configure(rules);runtime.StartRound();yield return new WaitForSeconds(.3f);
            player.Place(new Vector3(150,10.02f,150),Quaternion.identity);player.InputSuspended=true;target.Place(new Vector3(150,10.02f,151),Quaternion.identity);target.InputSuspended=true;yield return new WaitForSeconds(.25f);
            Check(runtime.EquipmentFor(runtime.LocalActorId).kind==EquipmentKind.Dagger&&runtime.EquipmentFor(runtime.LocalActorId).builtIn,"Configured mode supplies an always-ready fallback dagger");
            var botId = target.GetComponent<IModeActor>().ActorId;
            var botState = runtime.EquipmentFor(botId);
            bool usesLeftHand = target.TryGetComponent<IBlasterControls>(out var controls) && controls.LeftHanded;
            Check(botState.builtIn && botState.kind == EquipmentKind.Dagger && botState.leftHanded == usesLeftHand,
                "Ordinary survivor bot reads its built-in dagger and default hand");
            var knifeOrigin=player.ViewPose.position+Vector3.forward*.4f;var knifePose=new Pose(knifeOrigin,Quaternion.LookRotation(target.transform.position+Vector3.up*.55f-knifeOrigin));float knifeHealth=target.Health;
            Check(runtime.RequestEquipmentAttack(knifePose)&&Mathf.Abs(knifeHealth-target.Health-EquipmentSpecifications.Get(EquipmentKind.Dagger).damage)<.01f,"Fallback dagger inflicts its stronger PvP melee damage");
            Check(runtime.RequestEquipment(true,true,false)&&runtime.EquipmentFor(runtime.LocalActorId).leftHanded,"Fallback dagger respects dominant-hand selection");runtime.RequestEquipment(true,false,false);
            Check(runtime.GiveEquipment(EquipmentKind.Speed),"Speed power equips beside fallback dagger");yield return new WaitForSeconds(.15f);
            Check(runtime.EquipmentFor(runtime.LocalActorId).kind==EquipmentKind.Dagger&&runtime.EquipmentFor(runtime.LocalActorId).activePower==EquipmentKind.Speed&&player.PowerupSpeedMultiplier==2,"Movement power keeps the fallback blade visible and applies its real effect");
            var power=runtime.RegisterPickup(new PickupSource{Kind=EquipmentKind.Jump,Position=player.transform.position+Vector3.forward*.5f+Vector3.up*.3f});
            Check(runtime.RequestPickup(power,false),"A timed power is collected by walking in, with no swap confirmation (Q94)");yield return new WaitForSeconds(.15f);
            Check(runtime.EquipmentFor(runtime.LocalActorId).activePower==EquipmentKind.Jump&&Mathf.Approximately(player.EffectiveJumpHeight,player.jumpHeight*3),"Jump power coexists with the blade");
            var timed=JsonUtility.FromJson<MatchFrame>(runtime.CaptureFrameJson());Check(ModeFrameValidation.Frame(timed,Services.World.Blocks.Count),"Combined fallback and timed-power snapshot validates");
            typeof(MatchModeRuntime).GetMethod("RestoreEquipment",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(runtime,new object[]{timed});
            Check(runtime.EquipmentFor(runtime.LocalActorId).activePower==EquipmentKind.Jump,"Authority restore keeps the timed power beneath the fallback weapon");yield return new WaitForSeconds(1.2f);
            Check(runtime.EquipmentFor(runtime.LocalActorId).kind==EquipmentKind.Dagger&&runtime.EquipmentFor(runtime.LocalActorId).activePower==EquipmentKind.None,"Timed-power expiry returns to the ordinary fallback blade");
            int pickups=runtime.Frame.pickups.Length;Check(runtime.GiveEquipment(EquipmentKind.RocketLauncher),"Pickup weapon replaces fallback dagger");Check(runtime.Frame.pickups.Length==pickups,"Fallback dagger does not generate a ground drop");
            Check(new[]{GameModeKind.CaptureFlag,GameModeKind.KingOfHill,GameModeKind.BlockControl,GameModeKind.TeamTickets}.All(m=>ModeSimulation.Defaults(m).defaultDagger)&&!ModeSimulation.Defaults(GameModeKind.MurderMystery).defaultDagger,"PvP defaults use daggers while Mystery keeps role weapons");
        }

        static IEnumerator CheckTrackedMeleeSwing(CastlePlaySession session, MatchModeRuntime runtime, CastleSurvivor player,
            CastleSurvivor target)
        {
            const string mode = "DeadlyJenga.PreferredControlMode";
            const string handed = "CandyBlaster.LeftHanded";
            int priorMode = PlayerPrefs.GetInt(mode, -1), priorHand = PlayerPrefs.GetInt(handed, -1);
            PlayerPrefs.SetInt(mode, XRSimulationManager.VRHeadset);
            PlayerPrefs.SetInt(handed, 0);
            if (PcSimulatedVR.Instance)
            {
                Object.Destroy(PcSimulatedVR.Instance.gameObject);
                yield return null;
            }
            SimRig.head = new Pose(Vector3.up * 1.45f, Quaternion.identity);
            SimRig.left = new Pose(new Vector3(-.24f, 1.08f, .35f), Quaternion.identity);
            SimRig.right = new Pose(new Vector3(.24f, 1.43f, .35f), Quaternion.Euler(-42,0,0));
            SimRig.Start();
            var clips = new List<string>();
            void Record(CandySound sound, AudioClip clip) => clips.Add(clip.name);
            CandyAudioEngine.SoundPlayed += Record;
            try
            {
                player.controlMode = FlyingHand.ControlMode.VR;
                player.RefreshMode();
                session.SendMessage("OnApplicationFocus", true);
                player.SendMessage("OnApplicationFocus", true);
                session.SetMenu(false);
                float deadline = Time.realtimeSinceStartup + 4f;
                while ((player.InputSuspended || !HybridXRInput.ControllerTracked(false)) &&
                    Time.realtimeSinceStartup < deadline) yield return null;
                Check(session.IsVR && player.IsVR && !player.InputSuspended && HybridXRInput.ControllerTracked(false),
                    "Actual Game accepts simulated tracked gameplay input");
                if (player.InputSuspended || !player.IsVR) yield break;
                target.Place(player.transform.position + Vector3.right * 8, Quaternion.identity);
                Check(runtime.GiveEquipment(EquipmentKind.BarbedBat), "Actual mode authority equips the bat");
                yield return new WaitForSecondsRealtime(.45f);
                var equipment = player.GetComponent<CandyEquipment>();
                var tracking = player.GetComponent<CandyTrackingSource>();
                int before = runtime.Frame.equipmentSequence;
                for (int n = 0; n < 10; n++)
                {
                    SimRig.right.rotation = Quaternion.Euler(-42, .35f * (n % 2), 0);
                    yield return null;
                }
                Check(!runtime.Frame.equipmentActions.Any(a => a.id > before && a.kind == EquipmentKind.BarbedBat &&
                    a.action == EquipmentAction.Shot), "Small wrist jitter does not launch an attack");
                var previousPalm = tracking.WorldHand(false);
                before = runtime.Frame.equipmentSequence;
                SimRig.right.rotation = Quaternion.Euler(-42, -50, 0);
                deadline = Time.realtimeSinceStartup + .38f;
                do { yield return null; }
                while (Time.realtimeSinceStartup < deadline &&
                    !runtime.Frame.equipmentActions.Any(a => a.id > before && a.kind == EquipmentKind.BarbedBat));
                var currentPalm = tracking.WorldHand(false);
                var actions = runtime.Frame.equipmentActions.Where(a => a.id > before && a.kind == EquipmentKind.BarbedBat).ToArray();
                var shift = Vector3.Distance(previousPalm.position, currentPalm.position);
                File.AppendAllText(Report, $"XR actual muzzle {equipment.MuzzlePose.position:F3}, {equipment.MuzzlePose.rotation * Vector3.forward:F3}; actions {string.Join(", ", actions.Select(action => action.action + "@" + action.position.ToString("F3")))}" + Environment.NewLine);
                File.AppendAllText(Report, $"Wrist-only sweep moved {shift:F3}m and rotated {Quaternion.Angle(previousPalm.rotation,currentPalm.rotation):F1}° (actions={actions.Length}).\n");
                Check(equipment && equipment.Equipment.drawn && shift < .11f &&
                    actions.Count(a => a.action == EquipmentAction.Shot) == 1 &&
                    actions.All(a => a.action != EquipmentAction.Impact) &&
                    clips.Count(c => c.StartsWith("barbed-bat_swing_")) == 1,
                    "Wrist-led swing accepts once in air with the approved sound and no impact");
                yield return new WaitForSecondsRealtime(.12f);
                var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.name = "Late-swing XR block contact";
                block.layer = Layers.Block;
                block.transform.localScale = new Vector3(.35f, .65f, .35f);
                block.transform.position = player.ViewPose.position + Vector3.right * 5;
                Physics.SyncTransforms();
                try
                {
                    int stroke = runtime.Frame.equipmentSequence;
                    SimRig.right.position += Vector3.right * .085f;
                    SimRig.right.rotation = Quaternion.Euler(-42, -33, 0);
                    yield return null;
                    SimRig.right.rotation = Quaternion.Euler(-42, -23, 0);
                    yield return null;
                    Check(!runtime.Frame.equipmentActions.Any(entry => entry.id > stroke &&
                        entry.kind == EquipmentKind.BarbedBat && entry.action == EquipmentAction.Impact),
                        "The beginning of the tracked swing passes clear of the block");
                    var lateMuzzle = equipment.MuzzlePose;
                    block.transform.position = lateMuzzle.position + lateMuzzle.rotation * Vector3.forward * .85f;
                    Physics.SyncTransforms();
                    SimRig.right.position += Vector3.right * .025f;
                    SimRig.right.rotation = Quaternion.Euler(-42, -18, 0);
                    deadline = Time.realtimeSinceStartup + .35f;
                    while (Time.realtimeSinceStartup < deadline && !runtime.Frame.equipmentActions.Any(entry =>
                        entry.id > stroke && entry.kind == EquipmentKind.BarbedBat && entry.action == EquipmentAction.Impact))
                        yield return null;
                    var strokeActions = runtime.Frame.equipmentActions.Where(entry => entry.id > stroke &&
                        entry.kind == EquipmentKind.BarbedBat).ToArray();
                    File.AppendAllText(Report, $"Late contact fixture block {block.transform.position:F3}, muzzle {equipment.MuzzlePose.position:F3}, {equipment.MuzzlePose.rotation * Vector3.forward:F3}; actions {string.Join(", ", strokeActions.Select(action => action.action + "@" + action.position.ToString("F3")))}" + Environment.NewLine);
                    Check(strokeActions.Count(entry => entry.action == EquipmentAction.Shot) == 1 &&
                        strokeActions.Count(entry => entry.action == EquipmentAction.Impact) == 1,
                        "The late contact counts once in XR without waiting for the desktop bat cooldown");
                }
                finally { Object.Destroy(block); }
            }
            finally
            {
                CandyAudioEngine.SoundPlayed -= Record;
                SimRig.Stop();
                if (priorMode < 0) PlayerPrefs.DeleteKey(mode); else PlayerPrefs.SetInt(mode, priorMode);
                if (priorHand < 0) PlayerPrefs.DeleteKey(handed); else PlayerPrefs.SetInt(handed, priorHand);
                PlayerPrefs.Save();
            }
        }

        static IEnumerator CheckWeaponStaticBlocks(MatchModeRuntime runtime, CastleSurvivor player, CastleSurvivor target)
        {
            var block = Services.World.Blocks.FirstOrDefault(body => body && body.TryGetComponent<CastleBlock>(out _));
            Check(block, "An original authored block participates in the production world");
            var originalPosition = block.position;
            var originalRotation = block.rotation;
            bool gravity = block.useGravity, kinematic = block.isKinematic;
            var velocity = block.linearVelocity;
            var spin = block.angularVelocity;
            try
            {
                target.Place(new Vector3(160,10.02f,155), Quaternion.identity);
                block.isKinematic = false;
                block.useGravity = false;
                foreach (var kind in new[] { EquipmentKind.RocketLauncher, EquipmentKind.GrenadeLauncher,
                    EquipmentKind.Blaster, EquipmentKind.PoweredArmor })
                {
                    var muzzle = player.ViewPose.position + Vector3.forward * .5f;
                    block.position = muzzle + Vector3.forward * 3;
                    block.rotation = Quaternion.identity;
                    block.linearVelocity = block.angularVelocity = Vector3.zero;
                    Physics.SyncTransforms();
                    block.Sleep();
                    var start = block.position;
                    Check(runtime.GiveEquipment(kind), "Equipped " + kind);
                    yield return new WaitForSeconds(.4f);
                    int sequence = runtime.Frame.equipmentSequence;
                    Check(runtime.RequestEquipmentAttack(new Pose(muzzle, Quaternion.identity)), "Authority accepted " + kind);
                    EquipmentActionFrame impact = null;
                    float deadline = Time.realtimeSinceStartup + 7;
                    while (Time.realtimeSinceStartup < deadline)
                    {
                        impact = runtime.Frame.equipmentActions.FirstOrDefault(action => action.id > sequence &&
                            action.kind == kind && action.action == EquipmentAction.Impact);
                        if (impact != null) break;
                        yield return null;
                    }
                    Check(impact != null && Vector3.Distance(impact.position, start) < 2f,
                        kind + " reports a real impact at the block");
                    yield return new WaitForFixedUpdate();
                    yield return new WaitForFixedUpdate();
                    Check((block.position - start).sqrMagnitude < .0001f && block.linearVelocity.sqrMagnitude < .0001f &&
                        block.angularVelocity.sqrMagnitude < .0001f, kind + " leaves the native block stationary");
                    yield return new WaitForSeconds(EquipmentSpecifications.Get(kind).cooldown + .1f);
                }
            }
            finally
            {
                block.position = originalPosition;
                block.rotation = originalRotation;
                block.useGravity = gravity;
                block.linearVelocity = velocity;
                block.angularVelocity = spin;
                block.isKinematic = kinematic;
                Physics.SyncTransforms();
            }
        }

        static IEnumerator CheckConfectioneryFive(MatchModeRuntime runtime, CastleSurvivor player)
        {
            if (!SessionState.GetBool(Key+"SugarOnly",false))
            {
                player.Place(Services.World.SafeSpawnPoint(), Quaternion.identity);
                yield return new WaitForSeconds(.35f);
            }
            bool sugar=SessionState.GetBool(Key+"SugarOnly",false);
            bool trio=SessionState.GetBool(Key+"TrioOnly",false);
            var first=trio ? EquipmentKind.BreakTimeAR : sugar ? EquipmentKind.MapleWaffleSix : EquipmentKind.MidnightMintLMG;
            var last=trio ? EquipmentKind.MelonRush : sugar ? EquipmentKind.CherryTwistBonbon : EquipmentKind.PretzelPinwheel;
            for (int i=(int)first; i<=(int)last; i++)
            {
                var kind=(EquipmentKind)i;
                var spec=EquipmentSpecifications.Get(kind);
                TraceHeld(runtime,player,kind,"before grant");
                Check(runtime.GiveEquipment(kind),kind+" equips");
                yield return null;
                TraceHeld(runtime,player,kind,"after grant");
                Check(EquipmentModelData.Parts.TryGetValue(kind,out var parts) && parts.Length>0,kind+" has pickup meshes");
                foreach (string cue in new[]{"fire","flight","impact"})
                    Check(Resources.Load<AudioClip>("CandyAudio/WeaponSuite/"+kind+"_"+cue+"_01")!=null,kind+" "+cue);
                var origin=player.ViewPose.position+Vector3.up*.1f;
                var pose=new Pose(origin,Quaternion.LookRotation(Vector3.up));
                int sequence=runtime.Frame.equipmentSequence;
                Check(runtime.RequestEquipmentAttack(pose),kind+" shoots");
                var shot=runtime.Frame.equipmentActions.LastOrDefault(a=>a.id>sequence && a.kind==kind && a.action==EquipmentAction.Shot);
                Check(shot!=null && (spec.pellets!=8 || shot.endpoints.Length==8),kind+" shot replicated");
                if (sugar)
                {
                    Check(Resources.Load<Sprite>("WeaponIcons/"+kind)!=null,kind+" HUD icon");
                    Check(Resources.Load<AudioClip>("CandyAudio/WeaponSuite/"+kind+"_reload_01")!=null,kind+" reload sound");
                    Check(runtime.EquipmentFor(runtime.LocalActorId).rounds==spec.magazine-1,kind+" spent one");
                    if (kind==EquipmentKind.BananaSplit)
                        Check(runtime.Frame.weaponProjectiles.Any(x=>x.kind==kind && x.rocketCandyVariant==0),"Mint launched");
                    yield return new WaitForSeconds(.55f);
                    var visual=player.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Visual - "+kind);
                    Check(visual && visual.Find("Animated ammunition assembly"),kind+" mounted feed");
                    if (visual && kind==EquipmentKind.MelonRush)
                        Check(!visual.Find("Seed 1").gameObject.activeSelf && visual.Find("Seed 2").gameObject.activeSelf,"One seed pair spent");
                    if (visual && kind==EquipmentKind.DinerDashLong)
                        Check(!visual.Find("Gumball 1").gameObject.activeSelf && visual.Find("Gumball 2").gameObject.activeSelf,"First ball spent");
                    if (visual && kind==EquipmentKind.BananaSplit)
                        Check(!visual.Find("Mint").gameObject.activeSelf && visual.Find("Vanilla").localPosition.z>.09f,"Vanilla seated");
                }
                if (trio)
                {
                    if (spec.magazine>1) Check(runtime.RequestEquipmentReload(),kind+" partial reload");
                    var visual=player.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Visual - "+kind);
                    float limit=Time.realtimeSinceStartup+5;
                    while (runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining>spec.reloadSeconds*.60f && Time.realtimeSinceStartup<limit)
                        yield return null;
                    yield return null;
                    Check(runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining>0,kind+" reload active");
                    if (visual && kind==EquipmentKind.BreakTimeAR)
                        Check(visual.Find("Animated ammunition assembly").localPosition.y<-.20f,"Bar withdrawn");
                    if (visual && kind==EquipmentKind.CherryMetalFlintlock)
                        Check(visual.Find("Cherry charge").localScale.x>.5f,"Cherry visible");
                    if (visual && kind==EquipmentKind.MelonRush)
                    {
                        Check(Quaternion.Angle(visual.Find("Animated ammunition assembly").localRotation,Quaternion.identity)>100,"Lid open");
                        var properties = new MaterialPropertyBlock();
                        for (int piece=1; piece<=5; piece++)
                        {
                            var pulp = visual.Find("Bite "+piece).GetComponentInChildren<MeshRenderer>();
                            Check(pulp && pulp.enabled && pulp.sharedMaterial.HasProperty("_BitePhase"),
                                "Continuous pulp surface "+piece);
                            pulp.GetPropertyBlock(properties);
                            float bitePhase = properties.GetFloat("_BitePhase");
                            Check(bitePhase >= .24f && bitePhase < .607f, "Partial reload bites "+piece);
                        }
                    }
                }
                else if (kind==EquipmentKind.DinerDashLong)
                {
                    yield return CheckDepletion(runtime,player,kind,14,"Gumball automatic depletion");
                }
                else if (kind==EquipmentKind.BananaSplit || kind==EquipmentKind.CherryTwistBonbon)
                {
                    for (int j=1;j<spec.magazine;j++)
                    {
                        yield return new WaitForSeconds(spec.cooldown+.08f);
                        Check(runtime.RequestEquipmentAttack(pose),kind+" follow-up "+j);
                        var next=runtime.Frame.equipmentActions.LastOrDefault(x=>x.kind==kind && x.action==EquipmentAction.Shot);
                        Check(next!=null && next.rocketCandyVariant==j,kind+" variant "+j);
                    }
                    Check(runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining>0,kind+" empty reload");
                }
                else if(kind==EquipmentKind.PretzelPinwheel)
                {
                    Check(runtime.Frame.weaponProjectiles.Any(p=>p.kind==kind),kind+" launches disc");
                    yield return new WaitForSeconds(2.2f);
                    Check(!runtime.Frame.weaponProjectiles.Any(p=>p.kind==kind),kind+" returns");
                }
                else
                {
                    Check(runtime.RequestEquipmentReload(), kind + " partial reload");
                    Check(runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining > 0, kind + " starts reload");
                }
                float deadline = Time.realtimeSinceStartup + spec.reloadSeconds + 4;
                EquipmentState current = runtime.EquipmentFor(runtime.LocalActorId);
                while (current.kind == kind && current.rounds < spec.magazine && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    current = runtime.EquipmentFor(runtime.LocalActorId);
                }
                var playerFrame = runtime.Frame.players.FirstOrDefault(row => row.id == runtime.LocalActorId);
                Check(current.kind == kind && current.rounds == spec.magazine && current.reloadRemaining <= 0,
                    $"{kind} refilled (equipped={current.kind}, rounds={current.rounds}/{spec.magazine}, reload={current.reloadRemaining:F3}s, phase={runtime.Frame.phase}, alive={playerFrame?.alive}, deaths={playerFrame?.deaths}, position={player.transform.position})");
                if (sugar)
                {
                    if (trio)
                    {
                        yield return null;
                        var held=player.GetComponentsInChildren<Transform>(true).First(t=>t.name=="Visual - "+kind);
                        var feed=held.Find("Animated ammunition assembly");
                        Check(feed.gameObject.activeSelf && feed.localPosition.sqrMagnitude<.00001f,kind+" seated");
                        if (kind==EquipmentKind.MelonRush)
                        {
                            for (int seed=1;seed<=14;seed++) Check(held.Find("Seed "+seed).gameObject.activeSelf,"Restored seed "+seed);
                            for (int bite=1;bite<=5;bite++) Check(held.Find("Bite "+bite).gameObject.activeSelf,"Regrown slice "+bite);
                        }
                        if (spec.automatic)
                        {
                            yield return CheckDepletion(runtime,player,kind,12,kind+" automatic depletion");
                            yield return new WaitForSeconds(spec.reloadSeconds+.1f);
                            Check(runtime.EquipmentFor(runtime.LocalActorId).rounds==spec.magazine,kind+" empty refill");
                        }
                    }
                    TraceHeld(runtime,player,kind,"before manual drop");
                    Check(runtime.RequestDropEquipment(),kind+" manual drop");
                    Check(runtime.Frame.pickups.Any(x=>x.kind==kind && x.rounds==spec.magazine),kind+" drop preserves capacity");
                }
            }
        }

        static Rigidbody ConfigureStand(GameObject floor)
        {
            // The motor uses Surface for unregistered ground. A kinematic support keeps it out of the sand path.
            floor.layer = Layers.Surface;
            var body = floor.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            return body;
        }

        static void TraceHeld(MatchModeRuntime runtime, CastleSurvivor player, EquipmentKind expected, string stage)
        {
            var state = runtime.EquipmentFor(runtime.LocalActorId);
            var row = runtime.Frame.players.FirstOrDefault(x => x.id == runtime.LocalActorId);
            var visual = player.transform.Find("Visual - "+expected);
            File.AppendAllText(Report, $"STATE {expected} {stage} frame={Time.frameCount} phase={runtime.Frame.phase} " +
                $"alive={row?.alive}/{player.Alive} deaths={row?.deaths} feet={player.transform.position} " +
                $"grounded={player.Grounded} support={player.StandingBody?.name} sinking={row?.sinking} sinkProgress={row?.sinkProgress:F2} " +
                $"climbing={player.Climbing} vaulting={player.Vaulting} equipped={state.kind} drawn={state.drawn} " +
                $"left={state.leftHanded} activeModel={visual && visual.gameObject.activeInHierarchy} " +
                $"rounds={state.rounds} held={state.triggerHeld} reload={state.reloadRemaining:F3} remaining={state.remaining:F2} " +
                $"builtIn={state.builtIn} roleIssued={state.roleIssued} pickups={runtime.Frame.pickups?.Length}\n");
        }

        static IEnumerator CheckDepletion(MatchModeRuntime runtime, CastleSurvivor player, EquipmentKind kind, float seconds, string label)
        {
            float until = Time.realtimeSinceStartup + seconds;
            int accepted = 0, rejected = 0;
            var pose = new Pose(player.ViewPose.position,Quaternion.LookRotation(Vector3.up,Vector3.forward));
            var state = runtime.EquipmentFor(runtime.LocalActorId);
            TraceHeld(runtime,player,kind,"before automatic");
            try
            {
                while (state.kind == kind && state.reloadRemaining <= 0 && Time.realtimeSinceStartup < until)
                {
                    pose.position = player.ViewPose.position + Vector3.up*.1f;
                    if (runtime.RequestEquipmentTrigger(true,pose)) accepted++; else rejected++;
                    yield return null;
                    state = runtime.EquipmentFor(runtime.LocalActorId);
                }
            }
            finally { runtime.RequestEquipmentTrigger(false,pose); }
            state = runtime.EquipmentFor(runtime.LocalActorId);
            TraceHeld(runtime,player,kind,$"after automatic accepted={accepted} rejected={rejected}");
            Check(state.kind==kind && state.rounds==0,label);
        }

        static IEnumerator WaitForHeld(MatchModeRuntime runtime, CastleSurvivor player, EquipmentKind kind)
        {
            float until = Time.realtimeSinceStartup + 5;
            while (Time.realtimeSinceStartup < until)
            {
                var model = player.transform.Find("Visual - "+kind);
                if (model && model.gameObject.activeInHierarchy) yield break;
                yield return null;
            }
            TraceHeld(runtime,player,kind,"model timeout");
            Check(false,kind+" missing held model, state "+JsonUtility.ToJson(runtime.EquipmentFor(runtime.LocalActorId)));
        }

        static IEnumerator CheckRoster(MatchModeRuntime runtime, CastleSurvivor player)
        {
            CheckFingerFits();
            foreach (EquipmentKind item in Enum.GetValues(typeof(EquipmentKind)))
            {
                if (item < EquipmentKind.Blaster || item == EquipmentKind.FlyingHand) continue;
                TraceHeld(runtime,player,item,"before roster grant");
                Check(runtime.GiveEquipment(item),item+" granted");
                yield return WaitForHeld(runtime, player, item);
                yield return new WaitForSeconds(.75f);
                var hands = player.GetComponent<CandyPlayerAvatar>().ReadFrame();
                var active = runtime.EquipmentFor(runtime.LocalActorId);
                var primary = active.leftHanded ? hands.left : hands.right;
                var secondary = active.leftHanded ? hands.right : hands.left;
                TraceHeld(runtime,player,item,$"primarySkeleton={primary.skeletonTracked} secondarySkeleton={secondary.skeletonTracked} separation={Vector3.Distance(primary.position,secondary.position):F3}");
                if (item >= EquipmentKind.MidnightMintLMG && item <= EquipmentKind.HoneyHavoc)
                {
                    Check(EquipmentModelData.Parts.TryGetValue(item,out var models) && models.Length > 0 &&
                        models.All(x => x.mesh && x.mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color) &&
                            x.mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0) &&
                            x.material && x.material.shader && x.material.shader.isSupported &&
                            !UnityEditor.ShaderUtil.ShaderHasError(x.material.shader)),item+" color, finish and supported shader");
                }
                Check(active.kind == item && active.drawn && (primary.skeletonTracked || item == EquipmentKind.PoweredArmor),item+" equipped and posed");
                if (EquipmentSpecifications.Get(item).twoHanded || item is EquipmentKind.DualUzi or EquipmentKind.BearKnuckles or EquipmentKind.FudgeTwins)
                    Check(secondary.skeletonTracked && Vector3.Distance(primary.position,secondary.position)>.065f,item+" support hand");
            }
        }

        static void CheckFingerFits()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var type = typeof(CandyWeaponVisual);
            var primary = type.GetMethod("TryPrimaryContact",flags);
            var support = type.GetMethod("TrySupportContact",flags);
            var drawn = type.GetMethod("DrawnPose",flags);
            var pose = new Pose(new Vector3(.3f,1.3f,-.2f),Quaternion.Euler(-17,42,6));
            foreach (EquipmentKind item in Enum.GetValues(typeof(EquipmentKind)))
            {
                if (item < EquipmentKind.Blaster || item == EquipmentKind.FlyingHand) continue;
                var spec = EquipmentSpecifications.Get(item);
                foreach (bool left in new[]{false,true})
                {
                    object[] args = {default(CandyHandPose),pose,item,left,false,1f};
                    bool fitted = (bool)primary.Invoke(null,args);
                    if (!spec.melee && item is not (EquipmentKind.WristLaser or EquipmentKind.PoweredArmor))
                        Check(fitted,item+" has a primary grip");
                    if (fitted)
                    {
                        var hand = (CandyHandPose)args[0];
                        var result = (Pose)drawn.Invoke(null,new object[]{item,hand,left,1f});
                        Check(Vector3.Distance(result.position,pose.position)<.001f && Quaternion.Angle(result.rotation,pose.rotation)<.1f,
                            item+" grip inverse left="+left);
                        args[4]=true;
                        primary.Invoke(null,args);
                        var pressed = (CandyHandPose)args[0];
                        if (item != EquipmentKind.PretzelPinwheel)
                            Check(Vector3.Distance(hand.skeleton.Joint(7),pressed.skeleton.Joint(7))>.002f,item+" index flex");
                        CheckLengths(item,hand,left);
                        CheckLengths(item,pressed,left);
                    }
                    if (spec.twoHanded || item == EquipmentKind.Chainsaw)
                    {
                        object[] other = {default(CandyHandPose),pose,item,left,1f};
                        Check((bool)support.Invoke(null,other),item+" foregrip left="+left);
                        CheckLengths(item,(CandyHandPose)other[0],left);
                    }
                }
            }
        }

        static void CheckLengths(EquipmentKind item, CandyHandPose hand, bool left)
        {
            var rest = CandyHandSkeleton.Rest(left,.3f);
            float error = 0;
            for (int i=0;i<20;i++)
            {
                if (i%4==3) continue;
                float length = Vector3.Distance(hand.skeleton.Joint(i),hand.skeleton.Joint(i+1));
                error = Mathf.Max(error,Mathf.Abs(length-Vector3.Distance(rest.Joint(i),rest.Joint(i+1))));
            }
            Check(hand.skeletonTracked && error<.0035f,item+" finger segment deviation "+error);
        }

        static IEnumerator CheckMeleeSix(MatchModeRuntime runtime, CastleSurvivor player, CastleSurvivor target)
        {
            var engine = CandyAudioEngine.Instance;
            Check(engine && engine.Listener, "Melee audio listener exists");
            var sources = engine.GetComponentsInChildren<AudioSource>(true);
            var heard = new List<string>();
            int local = runtime.LocalActorId.GetHashCode();
            void Record(int owner, CandySound sound, AudioClip clip)
            {
                if (owner != local || !clip) return;
                var voice = sources.FirstOrDefault(s => s && s.clip == clip && s.enabled && !s.mute && s.volume > 0);
                File.AppendAllText(Report, $"VOICE {clip.name} volume={voice?.volume:F3} priority={voice?.priority} loaded={clip.loadState}\n");
                if (voice && clip.loadState == AudioDataLoadState.Loaded) heard.Add(clip.name);
            }
            CandyAudioEngine.OneShotPlayed += Record;
            try { yield return CheckMeleeActions(runtime, player, target, heard); }
            finally { CandyAudioEngine.OneShotPlayed -= Record; }
        }

        static IEnumerator CheckMeleeActions(MatchModeRuntime runtime, CastleSurvivor player, CastleSurvivor target, List<string> heard)
        {
            for (int i = 37; i <= 42; i++)
            {
                var kind = (EquipmentKind)i;
                var spec = EquipmentSpecifications.Get(kind);
                TraceHeld(runtime,player,kind,"before melee grant");
                Check(spec.melee && runtime.GiveEquipment(kind), kind+" equips");
                TraceHeld(runtime,player,kind,"after melee grant");
                yield return new WaitForSeconds(.63f);
                bool pair = kind is EquipmentKind.FudgeTwins or EquipmentKind.BearKnuckles;
                int expected = kind == EquipmentKind.GlazeChain ? 14 : pair || kind == EquipmentKind.HoneyHavoc ? 2 : 1;
                Check(EquipmentModelData.Parts.TryGetValue(kind,out var parts) && parts.Length == expected,kind+" pickup parts");
                yield return WaitForHeld(runtime,player,kind);
                var held = player.transform.Find("Visual - "+kind);
                Check(held.GetComponentsInChildren<MeshRenderer>().Length == (pair ? 1 : expected),kind+" held mesh count");
                if (pair)
                {
                    var second = player.GetComponentsInChildren<Transform>().First(t=>t.name=="Visual - paired "+kind);
                    Check(second.GetComponentsInChildren<MeshFilter>().Single().sharedMesh !=
                        held.GetComponentsInChildren<MeshFilter>().Single().sharedMesh,kind+" distinct paired hands");
                }
                Check(Resources.Load<Sprite>("WeaponIcons/"+kind)!=null,kind+" HUD icon");
                foreach (string cue in new[]{"swing","hit-player","hit-block"})
                    for (int take=1; take<=3; take++)
                        Check(Resources.Load<AudioClip>("CandyAudio/WeaponSuite/"+kind+"_"+cue+"_0"+take)!=null,kind+" "+cue+" "+take);
                var origin = player.ViewPose.position + Vector3.forward*.4f;
                var air = new Pose(origin,Quaternion.LookRotation(Vector3.up,Vector3.forward));
                int sequence = runtime.Frame.equipmentSequence;
                heard.Clear();
                Check(runtime.RequestEquipmentAttack(air),kind+" swing");
                var actions = runtime.Frame.equipmentActions.Where(a=>a.id>sequence && a.kind==kind).ToArray();
                Check(actions.Count(a=>a.action==EquipmentAction.Shot)==1 && !actions.Any(a=>a.action==EquipmentAction.Impact),kind+" clean miss");
                Check(!runtime.RequestEquipmentAttack(air),kind+" cooldown");
                yield return new WaitForSeconds(spec.cooldown+.1f);
                Check(heard.Count(c=>c.StartsWith(kind+"_swing_")) == 1 &&
                    !heard.Any(c=>c.StartsWith(kind+"_hit-")), kind+" one swing voice on miss");
                heard.Clear();
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.layer = Layers.Block;
                cube.transform.position = origin + Vector3.forward*.68f;
                cube.transform.localScale = Vector3.one*.3f;
                Physics.SyncTransforms();
                try
                {
                    sequence = runtime.Frame.equipmentSequence;
                    Check(runtime.RequestEquipmentAttack(new Pose(origin,Quaternion.identity)) &&
                        runtime.Frame.equipmentActions.Any(a=>a.id>sequence && a.kind==kind && a.action==EquipmentAction.Impact &&
                        Vector3.Distance(a.position,cube.transform.position)<.3f),kind+" block contact");
                }
                finally { cube.SetActive(false); Object.Destroy(cube); }
                yield return new WaitForSeconds(spec.cooldown+.1f);
                Check(heard.Any(c=>c.StartsWith(kind+"_hit-block_")), kind+" block contact voice");
                if (kind == EquipmentKind.HoneyHavoc)
                {
                    target.Place(player.transform.position+Vector3.forward,Quaternion.identity);
                    Physics.SyncTransforms();
                    float health = target.Health;
                    var aim = new Pose(origin,Quaternion.LookRotation(target.transform.position+Vector3.up*.65f-origin));
                    heard.Clear();
                    Check(runtime.RequestEquipmentAttack(aim) && target.Health<health,"Survivor contact");
                    yield return new WaitForSeconds(.25f);
                    Check(heard.Any(c=>c.StartsWith(kind+"_hit-player_")), kind+" player contact voice");
                }
                TraceHeld(runtime,player,kind,"before melee drop");
                Check(runtime.RequestDropEquipment(),kind+" drops");
                yield return null;
            }
        }

        static IEnumerator Test()
        {
            var session=Object.FindFirstObjectByType<CastlePlaySession>();float until=Time.realtimeSinceStartup+30;
            while((session.Player==null||session.Modes==null)&&Time.realtimeSinceStartup<until)yield return null;
            Check(session.Player!=null&&session.Modes!=null,"Actual Game initializes");session.SetRole(false);session.SetMenu(false);session.SurvivorBots.AutoFill=false;session.SurvivorBots.Clear();session.HandBots.Clear();if(session.Social!=null)session.Social.VoiceEnabled=false;
            var runtime=session.Modes;var player=session.Survivor();var rules=ModeSimulation.Defaults(GameModeKind.Demo);rules.countdownSeconds=0;rules.healthEnabled=true;rules.deathEnabled=false;rules.fallDamage=false;rules.punchEnabled=true;rules.friendlyFire=true;rules.island=IslandRule.Walkable;runtime.Configure(rules);runtime.StartRound();
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Arsenal native collision fixture";floor.transform.position=new Vector3(150,9,150);floor.transform.localScale=new Vector3(70,2,70);
            bool rosterStand = SessionState.GetBool(Key+"GripOnly",false) || SessionState.GetBool(Key+"MeleeSixOnly",false)
                || SessionState.GetBool(Key+"SugarOnly",false);
            var stand = new Vector3(150,10.02f,150);
            if (rosterStand)
            {
                // Stay inside the map from the first physics step. Provide level ground for all four drop directions.
                var spawn = Services.World.SafeSpawnPoint();
                floor.transform.localScale = new Vector3(10,.2f,10);
                floor.transform.position = spawn + Vector3.up*.35f;
                stand = floor.transform.position + Vector3.up*.12f;
                File.AppendAllText(Report,$"Map spawn {spawn}, test stand {stand}\n");
            }
            var support = ConfigureStand(floor);
            Physics.SyncTransforms();
            player.Place(stand,Quaternion.identity);player.InputSuspended=true;
            var created=session.SurvivorBots.SpawnOne();Check(created,"Target bot spawns");var target=created.GetComponent<CastleSurvivor>();target.GetComponent<CastleBotBrain>().enabled=false;target.InputSuspended=true;
            if (rosterStand)
            {
                target.Place(stand + Vector3.right*3,Quaternion.identity);
                Physics.SyncTransforms();
            }
            yield return new WaitForSeconds(.4f);
            if (rosterStand || SawStaffOnly)
            {
                TraceHeld(runtime,player,EquipmentKind.None,"settled");
                var local = runtime.Frame.players.FirstOrDefault(x => x.id == runtime.LocalActorId);
                Check(player.StandingBody == support && player.Alive && local != null && local.alive && !local.sinking,
                    "Local player stands on the fixture block outside sinking sand");
            }
            if (SessionState.GetBool(Key+"GripOnly", false))
            {
                yield return CheckRoster(runtime,player);
                yield break;
            }
            if (SessionState.GetBool(Key+"MeleeSixOnly", false))
            {
                yield return CheckMeleeSix(runtime, player, target);
                yield break;
            }
            if (SessionState.GetBool(Key+"StaticBlocksOnly", false))
            {
                yield return CheckWeaponStaticBlocks(runtime, player, target);
                yield break;
            }
            if (SessionState.GetBool(Key+"TrackedMeleeOnly", false))
            {
                yield return CheckTrackedMeleeSwing(session, runtime, player, target);
                yield break;
            }
            if (SessionState.GetBool(Key+"AudioRoutingOnly", false))
            {
                yield return CheckWeaponAudioRouting(runtime, player, target);
                yield break;
            }
            if (SessionState.GetBool(Key+"FallbackDaggerOnly", false))
            {
                yield return CheckFallbackDagger(runtime, player, target, rules);
                yield break;
            }
            if (SessionState.GetBool(Key+"FinalPolishOnly", false))
            {
                yield return CheckFinalPolish(session, runtime, player, target);
                yield break;
            }
            if (SessionState.GetBool(Key+"WeaponRefinementOnly", false))
            {
                yield return CheckWeaponRefinement(session, runtime, player, target);
                yield break;
            }
            if(SessionState.GetBool(Key+"MarshmallowOnly",false))
            {
                yield return CheckMarshmallow(runtime,player,target);
                yield break;
            }
            if(SessionState.GetBool(Key+"IronSuitOnly",false))
            {
                yield return IronSuitPalette(session,runtime,player,target);
                yield break;
            }
            if(SessionState.GetBool(Key+"BarbedBatOnly",false))
            {
                yield return BarbedBatContacts(runtime,player,target);
                yield break;
            }
            if(PistolMotionOnly)
            {
                yield return PistolMotion(runtime,player,target);
                yield break;
            }
            if(StockPistolOnly)
            {
                yield return StockPistolArt(session,runtime,player,target);
                yield break;
            }
            if(SessionState.GetBool(Key+"CosmeticWeaponsOnly",false))
            {
                yield return CosmeticWeapons(runtime,player,target);
                yield break;
            }
            if(SessionState.GetBool(Key+"RocketCandyOnly",false))
            {
                yield return CheckRocketCandy(runtime,player);
                yield break;
            }
            if (SessionState.GetBool(Key+"ConfectioneryOnly",false))
            {
                yield return CheckConfectioneryFive(runtime, player);
                yield break;
            }
            if (SawStaffOnly)
            {
                yield return SawStaffContacts(runtime,player,target);
                yield break;
            }
            if (BoxingGloveOnly)
            {
                yield return BoxingGloveArt(session,runtime,player,target);
                yield break;
            }
            if (NeedleOnly)
            {
                yield return NeedleDrillArt(session,runtime,player,target);
                yield break;
            }
            Check(EquipmentSpecifications.All.Length==Enum.GetValues(typeof(EquipmentKind)).Length,"Every serialized equipment kind has one shared specification");
            Check((int)EquipmentKind.PoweredArmor==8&&(int)EquipmentKind.Blaster==3,"Existing equipment wire identities stay unchanged");
            foreach(EquipmentKind kind in Enum.GetValues(typeof(EquipmentKind)))
            {
                if(kind<=EquipmentKind.PoweredArmor||EquipmentSpecifications.Get(kind).power)continue;
                if (ChaingunHeatOnly && kind != EquipmentKind.ChainGun) continue;
                player.Place(new Vector3(150,10.02f,150),Quaternion.identity);player.InputSuspended=true;
                target.Place(new Vector3(150,10.02f,EquipmentSpecifications.Get(kind).melee?151:kind==EquipmentKind.GrenadeLauncher?155:158),Quaternion.identity);target.InputSuspended=true;Physics.SyncTransforms();yield return new WaitForSeconds(.24f);
                Check(runtime.GiveEquipment(kind),"Demo grant equips "+kind);Check(runtime.EquipmentFor(runtime.LocalActorId).drawn,"Granted weapon is drawn: "+kind);
                float before=target.Health;var origin=player.ViewPose.position+Vector3.forward*.4f;var pose=new Pose(origin,Quaternion.LookRotation(target.transform.position+Vector3.up*.55f-origin));
                if(EquipmentSpecifications.Get(kind).charge>0)
                {
                    var held=(IHeldEquipmentRuntime)runtime;
                    Check(held.RequestEquipmentTrigger(true,pose),"Held trigger accepted for "+kind);
                    float start=Time.time;while(Time.time-start<EquipmentSpecifications.Get(kind).charge-.12f){held.RequestEquipmentTrigger(true,pose);yield return new WaitForSeconds(.07f);}
                    Check(target.Health==before,"No early damage before spin-up: "+kind);
                    var directDamage = new List<float>();
                    void OnDamage(GameObject who, float amount) { if (who == target.gameObject) directDamage.Add(amount); }
                    if (kind == EquipmentKind.ChainGun) GameEvents.Damaged += OnDamage;
                    try
                    {
                        while (Time.time - start < EquipmentSpecifications.Get(kind).charge + (kind == EquipmentKind.ChainGun ? .9f : .3f))
                        {
                            held.RequestEquipmentTrigger(true, pose);
                            yield return new WaitForSeconds(.07f);
                        }
                    }
                    finally
                    {
                        GameEvents.Damaged -= OnDamage;
                        held.RequestEquipmentTrigger(false, pose);
                    }
                    if (kind == EquipmentKind.ChainGun)
                        Check(directDamage.Any(amount => Mathf.Abs(amount - 16.5f) < .05f),
                            $"At least one physical Chaingun hit applies 16.5 damage (observed {string.Join(", ", directDamage.Select(amount => amount.ToString("F2")))})");
                }
                else if(EquipmentSpecifications.Get(kind).automatic)
                {var held=(IHeldEquipmentRuntime)runtime;for(int i=0;i<4;i++){held.RequestEquipmentTrigger(true,pose);yield return new WaitForSeconds(.08f);}held.RequestEquipmentTrigger(false,pose);}
                else {Check(runtime.RequestEquipmentAttack(pose),"Authoritative attack accepted for "+kind);if(EquipmentSpecifications.Get(kind).projectileSpeed>0)Check(runtime.Frame.weaponProjectiles.Any(p=>p.kind==kind),"Travelling projectile publishes immediately for "+kind);}
                float end=Time.realtimeSinceStartup+3;while(target.Health>=before&&Time.realtimeSinceStartup<end)yield return null;
                Check(target.Health<before,"Physical target takes damage from "+kind+(target.Health<before?"":"; shooter="+player.transform.position+" target="+target.transform.position+" state="+JsonUtility.ToJson(runtime.EquipmentFor(runtime.LocalActorId))));
                Check(ModeFrameValidation.Frame(JsonUtility.FromJson<MatchFrame>(runtime.CaptureFrameJson()),Services.World.Blocks.Count),"Snapshot validates after "+kind);
                if (kind == EquipmentKind.ChainGun)
                {
                    var released = runtime.EquipmentFor(runtime.LocalActorId);
                    // The off-arena collision court is only for the target contact check.
                    // Measure sustained fire from the same safe support Cargo normally uses.
                    var world = Services.World;
                    Vector3 safeStand = world.SafeSpawnPoint();
                    player.Teleport(safeStand, Quaternion.identity);
                    Physics.SyncTransforms();
                    string OperatorState()
                    {
                        var actor = runtime.Frame.players.FirstOrDefault(row => row.id == runtime.LocalActorId);
                        return $"local={runtime.LocalActorId}, alive={player.Alive}, frameAlive={actor?.alive}, " +
                            $"dying={actor?.dying}, grounded={player.Grounded}, feet={player.transform.position:F2}, " +
                            $"eye={player.ViewPose.position:F2}, water={world.WaterHeight(player.ViewPose.position):F2}";
                    }
                    float groundDeadline = Time.realtimeSinceStartup + 3f;
                    while (player.Alive && !player.Grounded && Time.realtimeSinceStartup < groundDeadline) yield return null;
                    Check(player.Alive && player.Grounded && player.ViewPose.position.y > world.WaterHeight(player.ViewPose.position) + .25f,
                        $"Chaingun operator is live and supported at Cargo's normal safe spawn ({OperatorState()})");
                    yield return new WaitForSeconds(.35f);
                    var cooled = runtime.EquipmentFor(runtime.LocalActorId);
                    Check(!cooled.triggerHeld && cooled.reloadRemaining <= 0 && cooled.rounds > released.rounds,
                        "Released Chaingun passively regains heat capacity without a reload");
                    var held = (IHeldEquipmentRuntime)runtime;
                    Pose SafeMuzzle() => new Pose(player.ViewPose.position + Vector3.up * .15f,
                        Quaternion.LookRotation(Vector3.up, Vector3.forward));
                    var safeMuzzle = SafeMuzzle();
                    var hits = new RaycastHit[64];
                    int overhead = Physics.SphereCastNonAlloc(safeMuzzle.position, EquipmentSpecifications.Get(kind).radius,
                        Vector3.up, hits, EquipmentSpecifications.Get(kind).range,
                        (1 << Layers.Block) | (1 << Layers.Surface) | (1 << Layers.Survivor) | 1,
                        QueryTriggerInteraction.Collide);
                    int available = cooled.rounds, firstSequence = runtime.Frame.equipmentSequence;
                    int peakPerFrame = 0, acceptedInputs = 0, deniedInputs = 0;
                    var acceptedShots = new HashSet<int>();
                    double firstShot = -1;
                    double lastShot = -1;
                    float maxFrame = 0;
                    float deadline = Time.realtimeSinceStartup + 8f;
                    EquipmentState firedState;
                    try
                    {
                        while (Time.realtimeSinceStartup < deadline &&
                            (firstShot < 0 || Time.timeAsDouble - firstShot < 1.20))
                        {
                            if (held.RequestEquipmentTrigger(true, SafeMuzzle())) acceptedInputs++;
                            else deniedInputs++;
                            yield return null;
                            maxFrame = Mathf.Max(maxFrame, Time.deltaTime);
                            int seenThisFrame = 0;
                            foreach (var action in runtime.Frame.equipmentActions)
                            {
                                if (action.id <= firstSequence || action.actor != runtime.LocalActorId ||
                                    action.kind != EquipmentKind.ChainGun || action.action != EquipmentAction.Shot ||
                                    !acceptedShots.Add(action.id)) continue;
                                seenThisFrame++;
                            }
                            if (seenThisFrame > 0)
                            {
                                if (firstShot < 0) firstShot = Time.timeAsDouble;
                                lastShot = Time.timeAsDouble;
                            }
                            peakPerFrame = Mathf.Max(peakPerFrame, seenThisFrame);
                        }
                        firedState = runtime.EquipmentFor(runtime.LocalActorId);
                    }
                    finally { held.RequestEquipmentTrigger(false, SafeMuzzle()); }
                    int spent = available - firedState.rounds;
                    double window = firstShot < 0 ? 0 : lastShot - firstShot;
                    double expected = 1 + window / (EquipmentSpecifications.Get(kind).cooldown * .5f);
                    File.AppendAllText(Report,
                        $"Cadence diagnostic: {acceptedShots.Count} accepted local shots, rounds {available}->{firedState.rounds} (spent={spent}), " +
                        $"live={firedState.kind}/{firedState.drawn}, cooling={firedState.reloadRemaining:F3}, " +
                        $"shot span={window:F3}s, max game frame={maxFrame:F3}s, peak={peakPerFrame}/frame, " +
                        $"trigger input accepted={acceptedInputs} denied={deniedInputs}, preflight upward cast={overhead}/{hits.Length}; " +
                        $"{OperatorState()}.\n");
                    Check(firstShot >= 0 && window >= 1.1 && Math.Abs(acceptedShots.Count - expected) <= 4 && peakPerFrame <= 3,
                        $"Held Chaingun fires at double the original rate ({acceptedShots.Count} unique local Shot IDs in {window:F2}s, expected {expected:F1}, peak {peakPerFrame}/frame)");
                    Check(firedState.kind == EquipmentKind.ChainGun && firedState.drawn && firedState.reloadRemaining <= 0 &&
                        Mathf.Abs(spent - acceptedShots.Count) <= 2,
                        $"Scheduled shots consume the same number of heat units ({spent} spent, {acceptedShots.Count} accepted)");

                    float heatDeadline = Time.realtimeSinceStartup + 20;
                    EquipmentState overheated;
                    do
                    {
                        held.RequestEquipmentTrigger(true,SafeMuzzle());
                        yield return new WaitForSeconds(.075f);
                        overheated = runtime.EquipmentFor(runtime.LocalActorId);
                    }
                    while (overheated.reloadRemaining <= 0 && Time.realtimeSinceStartup < heatDeadline);
                    held.RequestEquipmentTrigger(false,safeMuzzle);
                    Check(overheated.rounds == 0 && overheated.reloadRemaining > 0 && !overheated.triggerHeld &&
                        !runtime.RequestEquipmentAttack(SafeMuzzle()),
                        $"An exhausted Chaingun stops spinning and cannot fire ({OperatorState()}, gear={overheated.kind}, " +
                        $"heat rounds={overheated.rounds}, cooling={overheated.reloadRemaining:F2})");
                    yield return new WaitForSeconds(EquipmentSpecifications.Get(kind).reloadSeconds+.1f);
                    var recovered = runtime.EquipmentFor(runtime.LocalActorId);
                    Check(recovered.reloadRemaining <= 0 && recovered.rounds == EquipmentSpecifications.Get(kind).magazine,
                        "The forced cooling lock ends with full heat capacity");
                }
                yield return new WaitForSeconds(.25f);
            }
            if (ChaingunHeatOnly)
            {
                Check(errors==0,"No unexpected runtime errors in the Chaingun heat fixture");
                Object.Destroy(floor);
                yield break;
            }
            target.Place(new Vector3(150,10.02f,158),Quaternion.identity);target.InputSuspended=true;yield return new WaitForSeconds(.25f);
            var muzzle=new Pose(player.ViewPose.position+Vector3.forward*.4f,Quaternion.LookRotation(target.transform.position+Vector3.up*.55f-player.ViewPose.position-Vector3.forward*.4f));var trigger=(IHeldEquipmentRuntime)runtime;
            // Wait past the 0.48 s auto-draw cooldown so the first held pull is a real burst (0.45 s raced it).
            Check(runtime.GiveEquipment(EquipmentKind.StockPistol)&&runtime.RequestEquipment(true,false,true),"Stock pistol switches to burst mode");yield return new WaitForSeconds(.65f);int first=runtime.Frame.equipmentSequence;
            for(int i=0;i<7;i++){trigger.RequestEquipmentTrigger(true,muzzle);yield return new WaitForSeconds(.08f);}
            int burstShots=runtime.Frame.equipmentActions.Count(a=>a.id>first&&a.kind==EquipmentKind.StockPistol&&a.action==EquipmentAction.Shot);
            Check(burstShots==3,"One held burst fires exactly three rounds"+(burstShots==3?"":" (saw "+burstShots+")"));trigger.RequestEquipmentTrigger(false,muzzle);
            target.Place(new Vector3(150,10.02f,156),Quaternion.identity);target.InputSuspended=true;yield return new WaitForSeconds(.25f);
            Check(runtime.GiveEquipment(EquipmentKind.Chainsaw)&&runtime.RequestEquipment(true,false,true),"Chainsaw switches to wheel launcher");
            yield return new WaitForSeconds(.65f);
            muzzle=new Pose(player.ViewPose.position+Vector3.forward*.4f,Quaternion.LookRotation(target.transform.position+Vector3.up*.55f-player.ViewPose.position-Vector3.forward*.4f));
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name="Wheel lodge test surface";
            wall.layer=Layers.Surface;
            wall.transform.position=muzzle.position+muzzle.rotation*Vector3.forward*3;
            wall.transform.localScale=new Vector3(2,2,.3f);
            Physics.SyncTransforms();
            first=runtime.Frame.equipmentSequence;
            float chargeStart=Time.time;
            bool sawFlying=false,sawLodged=false,earlyWheel=false;
            while(Time.time-chargeStart<1.48f)
            {
                trigger.RequestEquipmentTrigger(true,muzzle);
                yield return new WaitForSeconds(.05f);
                sawFlying|=runtime.Frame.weaponProjectiles.Any(p=>p.kind==EquipmentKind.Chainsaw);
                sawLodged|=runtime.Frame.equipmentActions.Any(a=>a.id>first&&a.kind==EquipmentKind.Chainsaw&&
                    a.action==EquipmentAction.Impact&&a.shotgun);
                if(Time.time-chargeStart<.53f)
                    earlyWheel|=sawFlying;
            }
            trigger.RequestEquipmentTrigger(false,muzzle);
            int wheels=runtime.Frame.equipmentActions.Count(a=>a.id>first&&a.kind==EquipmentKind.Chainsaw&&a.action==EquipmentAction.Shot);
            Check(sawFlying&&wheels>=2,"Held trigger launches multiple wheels after one spin-up");
            Check(sawLodged,"A world collision publishes a wheel lodging cue");
            Check(!earlyWheel,"Wheel launcher waits for its initial spin-up");
            var lodged=Object.FindObjectsByType<TrailRenderer>(FindObjectsSortMode.None)
                .FirstOrDefault(t=>t.name=="Visual - Chainsaw projectile"&&!t.emitting);
            Check(lodged!=null,"A wheel remains visible after impact");
            Check(Mathf.Abs(Vector3.Dot(lodged.transform.up, wall.transform.forward)) < .25f,
                "The lodged saw axle is tangent to the wall and the teeth enter edge-first");
            var lodgedPosition=lodged?lodged.transform.position:Vector3.zero;
            yield return new WaitForSeconds(1);
            Check(lodged&&lodged.gameObject.activeInHierarchy&&
                Vector3.Distance(lodged.transform.position,lodgedPosition)<.03f,"The wheel stays seated on the surface");
            bool fractured=false;
            float breakDeadline=Time.time+3.4f;
            while(!fractured&&Time.time<breakDeadline)
            {
                var fragments=GameObject.Find("Pooled wheel fragments");
                fractured=fragments&&fragments.GetComponent<ParticleSystem>().particleCount>0;
                yield return null;
            }
            Check(fractured,"A dropped wheel emits fragments");
            wall.SetActive(false);
            Object.Destroy(wall);
            Check(runtime.GiveEquipment(EquipmentKind.LaserAxe)&&runtime.RequestEquipment(true,false,true),"Axe switches to full-width laser");yield return new WaitForSeconds(.65f);float health=target.Health;Check(runtime.RequestEquipmentAttack(muzzle),"Axe laser attack accepted");Check(target.Health<health,"Axe beam damages a physical target at range");
            target.Place(new Vector3(150,10.02f,156),Quaternion.identity);target.InputSuspended=true;yield return new WaitForSeconds(.25f);
            Check(runtime.GiveEquipment(EquipmentKind.WristLaser),"Oxblood wrist laser equips");
            health=target.Health;
            for(int i=0;i<4;i++)
            {
                trigger.RequestEquipmentTrigger(true,muzzle);
                yield return new WaitForSeconds(.08f);
            }
            var beam=Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None)
                .FirstOrDefault(line=>line.name=="Oxblood beam core"&&line.enabled);
            Check(beam&&beam.startColor.b>beam.startColor.r,"Held Oxblood laser displays a continuous cyan core");
            trigger.RequestEquipmentTrigger(false,muzzle);
            float stopped=target.Health;
            yield return new WaitForSeconds(.19f);
            Check(stopped<health&&target.Health==stopped,"Continuous beam deals repeated damage and stops on release");
            Check(beam&&!beam.enabled,"Oxblood beam fades promptly on release");
            yield return CheckFallbackDagger(runtime, player, target, rules);
            rules.defaultDagger=false;runtime.Configure(rules);runtime.StartRound();yield return new WaitForSeconds(.3f);player.Place(new Vector3(150,10.02f,150),Quaternion.identity);player.InputSuspended=true;
            Check(runtime.GiveEquipment(EquipmentKind.NeedleDrill),"Snapshot fixture equips charged weapon");trigger.RequestEquipmentTrigger(true,muzzle);yield return new WaitForSeconds(.12f);
            var saved=JsonUtility.FromJson<MatchFrame>(runtime.CaptureFrameJson());Check(saved.equipment.Any(e=>e.kind==EquipmentKind.NeedleDrill&&e.triggerHeld&&e.charge>0&&e.charge<1),"Charge progress is replicated as finite bounded data");trigger.RequestEquipmentTrigger(false,muzzle);
            saved.equipment.First(e=>e.kind==EquipmentKind.NeedleDrill).charge=float.NaN;Check(!ModeFrameValidation.Frame(saved,Services.World.Blocks.Count),"Malformed charge snapshot is rejected");
            Check(runtime.SpawnSettings.types.Length==EquipmentSpecifications.All.Length-1,"Random spawner exposes every item weight");
            BotObjectiveContractChecks.Run();Check(BotObjectiveContractChecks.LastPassed,"Existing objective contracts pass");
            Check(runtime.GiveEquipment(EquipmentKind.RocketLauncher),"Transport fixture equips rocket launcher");
            var sky=new Pose(player.ViewPose.position+Vector3.up*.2f,Quaternion.LookRotation((Vector3.forward+Vector3.up).normalized));Check(runtime.RequestEquipmentAttack(sky),"Transport fixture launches a rocket");
            var snapshot=JsonUtility.FromJson<MatchFrame>(runtime.CaptureFrameJson());Check(snapshot.weaponProjectiles.Length>0,"Immediate snapshot includes an airborne rocket");
            typeof(MatchModeRuntime).GetMethod("RestoreEquipment",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(runtime,new object[]{snapshot});yield return null;Check(runtime.Frame.weaponProjectiles.Any(p=>p.kind==EquipmentKind.RocketLauncher),"Authority restore retains airborne rocket state");
            Check(runtime.GiveEquipment(EquipmentKind.PoweredArmor)&&runtime.RequestThrust(true),"Transport fixture equips active suit beside airborne rocket");var active=JsonUtility.FromJson<MatchFrame>(runtime.CaptureFrameJson());runtime.RequestThrust(false);var inactive=JsonUtility.FromJson<MatchFrame>(runtime.CaptureFrameJson());
            yield return PoweredSuitNetworkChecks.Run(runtime,active,inactive,Check);
            yield return Gallery(player.GetComponent<CandyPlayerAvatar>().Rig.style.material);
            if (SessionState.GetBool(Key+"ArsenalGameOnly",false))
            {
                Check(errors==0,"No unexpected runtime errors in the arsenal game fixture");
                Object.Destroy(floor);
                yield break;
            }
            var hud=session.GetComponent<CandyDemoHud>();var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            Check(DemoMenuSections.Tabs.Length==4&&DemoMenuSections.Sections.SelectMany(x=>x).Contains("Disasters")&&DemoMenuSections.Sections.SelectMany(x=>x).Contains("Powerup spawning"),"Four main tabs retain disasters and niche powerup controls");
            // WaitForEndOfFrame never fires in an unfocused test editor (the run timed out here), so the
            // menu pictures are rendered from the active camera instead of a screen capture.
            for(int i=0;i<4;i++){typeof(CandyDemoHud).GetField("page",flags).SetValue(hud,i);typeof(CandyDemoHud).GetField("subsection",flags).SetValue(hud,0);session.SetMenu(true);yield return new WaitForSeconds(.15f);yield return null;SaveCameraPicture(session.ActiveCamera,"Arsenal-Menu-"+i+".png");}
            var menu=Object.FindFirstObjectByType<CastleWorldMenu>(FindObjectsInactive.Include);Check(menu,"VR menu exists");menu.Show(true,session.ActiveCamera);typeof(CastleWorldMenu).GetField("menuCategory",flags).SetValue(menu,-1);typeof(CastleWorldMenu).GetMethod("PointOrganizedMenu",flags).Invoke(menu,new object[]{session.ActiveCamera,false});var texts=menu.GetComponentsInChildren<UnityEngine.UI.Text>().Select(t=>t.text).ToArray();
            // The VR menu is now the tabbed player tablet (movement settings, controls, room, developer) and no longer
            // shows the four old desktop tabs; this check was unreachable while the menu captures hung.
            var tabletTabs=new[]{"MOVEMENT SETTINGS","CONTROLS","ROOM","DEVELOPER"};
            Check(tabletTabs.All(t=>texts.Contains(t)),
                "VR menu shows the four player-tablet tabs ("+string.Join(" | ",texts.Take(8))+")");menu.Show(false,session.ActiveCamera);
            Check(Shader.Find("DeadlyJenga/Pickup Cloud")&&!UnityEditor.ShaderUtil.ShaderHasError(Shader.Find("DeadlyJenga/Pickup Cloud")),"Static-cloud pickup shader compiles");
            session.SetMenu(false);yield return ExpandedBehaviourChecks.Run(session,Check);
            Check(errors==0,"No unexpected runtime errors");Object.Destroy(floor);
        }
        static void SaveCameraPicture(Camera camera, string file)
        {
            if (!camera) return;
            var rt = new RenderTexture(1280, 720, 24);
            var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var oldTarget = camera.targetTexture; var oldActive = RenderTexture.active;
            try
            {
                camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
                pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); pixels.Apply();
                File.WriteAllBytes(ProjectPath.Report(file), pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = oldTarget; RenderTexture.active = oldActive;
                rt.Release(); Object.Destroy(rt); Object.Destroy(pixels);
            }
        }

        public static void RunWeaponMotion() => Start(false, motionOnly:true);

        public static void RunReviewedOrdnance() => Start(false, motionOnly:true, ordnanceOnly:true);

        static IEnumerator TestWeaponMotion()
        {
            File.AppendAllText(Report,"Weapon motions: live equipment grants with controlled hand and reload frames.\n");
            var session=Object.FindFirstObjectByType<CastlePlaySession>();
            float wait=Time.realtimeSinceStartup+30;
            while((session.Player==null||session.Modes==null)&&Time.realtimeSinceStartup<wait)
                yield return null;
            Check(session.Player!=null&&session.Modes!=null,"Game initializes for weapon motion");
            session.SetRole(false);
            session.SetMenu(false);
            session.SurvivorBots.AutoFill=false;
            session.SurvivorBots.Clear();
            session.HandBots.Clear();
            var player=session.Survivor();
            player.InputSuspended=true;
            var runtime=session.Modes;
            var rules=ModeSimulation.Defaults(GameModeKind.Demo);
            rules.countdownSeconds=0;
            rules.deathEnabled=false;
            rules.fallDamage=false;
            rules.island=IslandRule.Walkable;
            runtime.Configure(rules);
            runtime.StartRound();
            if (SessionState.GetBool(Key+"OrdnanceOnly",false))
            {
                yield return TestReviewedOrdnance(session, runtime, player);
                yield break;
            }
            var rig=player.GetComponent<CandyPlayerAvatar>().Rig;
            var holder=new GameObject("Weapon motion fixture");
            try
            {
                var visual=new CandyWeaponVisual(holder.transform,rig.style.material);
                var head=player.ViewPose.position;
                var origin=head+new Vector3(.25f,-.32f,.5f);
                var frame=new CandyAvatarFrame
                {
                    scale=1,feet=head-Vector3.up*1.65f,head=head,headRotation=Quaternion.identity,
                    right=new CandyHandPose{position=origin,rotation=Quaternion.identity},
                    left=new CandyHandPose{position=origin+Vector3.left*.42f,rotation=Quaternion.identity}
                };
                var kinds=Enum.GetValues(typeof(EquipmentKind)).Cast<EquipmentKind>()
                    .Where(kind=>kind>=EquipmentKind.Blaster&&!EquipmentSpecifications.Get(kind).power);
                foreach(var kind in kinds)
                {
                    var spec=EquipmentSpecifications.Get(kind);
                    var state=new EquipmentState{actor=runtime.LocalActorId,kind=kind,drawn=true,
                        shotgun=kind==EquipmentKind.LaserAxe||kind==EquipmentKind.Chainsaw,
                        magazineInitialized=true,rounds=spec.magazine};
                    Check(runtime.GiveEquipment(kind),"Model picked up via live Demo grant: "+kind);
                    visual.Present(state,frame,true);
                    var model=holder.transform.Find("Visual - "+kind);
                    Check(model,"Pickup displays the held model: "+kind);
                    var gathering=model.position;
                    bool mounted=kind==EquipmentKind.LaserClaws||kind==EquipmentKind.PoweredArmor;
                    var movingPart=mounted?model.GetChild(0):null;
                    var initialSeat=mounted?movingPart.localPosition:Vector3.zero;
                    float initialExtension=mounted?movingPart.localScale.z:0;
                    // Separate initial gather and ready checkpoints while preserving the same wrist pose.
                    yield return new WaitForSeconds(.72f);
                    visual.Present(state,frame,true);
                    string reviewedMesh = kind switch
                    {
                        EquipmentKind.GrenadeLauncher => "Sugar Corps launcher opaque",
                        EquipmentKind.DualUzi => "Rounded Spiker receiver opaque",
                        EquipmentKind.ChainGun => "Black and brass Chaingun opaque",
                        EquipmentKind.SawStaff => "Rolled paper stick opaque",
                        EquipmentKind.Blaster => "Crimson Alien Blaster body opaque",
                        EquipmentKind.SheriffHammer => "Cobalt Sheriff and ivory grip opaque",
                        EquipmentKind.MurderSword => "Garnet Murderer Sword opaque",
                        EquipmentKind.RocketLauncher => "Charcoal lollipop launcher opaque",
                        EquipmentKind.LaserAxe => "Battle-worn Storm Axe opaque",
                        EquipmentKind.FlamingMarshmallow => "Roasted marshmallow and fork opaque",
                        EquipmentKind.Chainsaw => "Garage Saw Wheel Shooter opaque",
                        _ => null
                    };
                    if (reviewedMesh != null)
                    {
                        var held = player.transform.Find("Visual - " + kind);
                        Check(held && held.Find(reviewedMesh), "The live player uses the reviewed model: " + kind);
                        if (kind == EquipmentKind.LaserAxe)
                            Check(held.Find(reviewedMesh).GetComponentsInChildren<MeshRenderer>().Any(renderer =>
                                renderer.sharedMaterial && renderer.sharedMaterial.HasProperty("_BaseMap") &&
                                renderer.sharedMaterial.GetTexture("_BaseMap")?.name == "BattlewornAxeColor"),
                                "The live Storm Axe uses the original Blender texture bake");
                    }
                    var ready=model.position;
                    var activeSeat=mounted?movingPart.localPosition:Vector3.zero;
                    bool pickup=mounted ? Vector3.Distance(activeSeat,initialSeat)>.01f ||
                        movingPart.localScale.z-initialExtension>.1f : Vector3.Distance(ready,gathering)>.035f;
                    Check(pickup,"Pickup settles into the ready grip: "+kind);
                    if(mounted)
                        Check(Vector3.Distance(ready,gathering)<.025f,"Wearable remains anchored to the same hand: "+kind);
                    if(kind==EquipmentKind.RocketLauncher)
                    {
                        var candy=model.Find("Front-loaded lollipop");
                        Check(candy&&candy.gameObject.activeInHierarchy,"One lollipop is visible in the muzzle");
                        var seated=candy.localPosition;
                        state.rounds=0;
                        state.reloadRemaining=spec.reloadSeconds*.96f;
                        visual.Present(state,frame,true);
                        Check(!candy.gameObject.activeSelf,"RPG muzzle stays empty before the next lollipop arrives");
                        state.reloadRemaining=spec.reloadSeconds*.45f;
                        visual.Present(state,frame,true);
                        Check(candy.gameObject.activeInHierarchy&&candy.localPosition.z>seated.z+.025f,
                            "The next lollipop enters through the front of the muzzle");
                        const float firstStroke = 20f / 90, lastStroke = 68f / 90;
                        const float beat = (lastStroke - firstStroke) / 5;
                        float TravelAt(float phase)
                        {
                            state.reloadRemaining = spec.reloadSeconds * (1 - phase);
                            visual.Present(state, frame, true);
                            return candy.localPosition.z - seated.z;
                        }
                        for (int stroke = 0; stroke < 5; stroke++)
                        {
                            float start = firstStroke + stroke * beat;
                            float before = TravelAt(start + .05f * beat);
                            float pushed = TravelAt(start + .65f * beat);
                            float reset = TravelAt(start + .95f * beat);
                            Check(before - pushed > .20f && Mathf.Abs(reset - pushed) < .002f,
                                $"Lollipop advances on push {stroke + 1}, then holds on the hand reset");
                        }
                        state.rounds=1;
                        state.reloadRemaining=0;
                        visual.Present(state,frame,true);
                        Check(candy.gameObject.activeInHierarchy&&Vector3.Distance(candy.localPosition,seated)<.002f,
                            "Lollipop seats after reload");
                    }
                    else if(spec.magazine>0)
                    {
                        bool energy=kind==EquipmentKind.WristLaser||kind==EquipmentKind.LaserAxe;
                        var feed=model.Find(energy?"Removable energy cartridge":"Animated ammunition assembly");
                        Check(feed,"Reload hardware exists: "+kind);
                        var seated=feed.localPosition;
                        state.rounds=0;
                        state.reloadRemaining=spec.reloadSeconds*.70f;
                        visual.Present(state,frame,true);
                        if (kind == EquipmentKind.ChainGun)
                            Check(Vector3.Distance(feed.localPosition,seated)<.002f,"Chaingun belt stays seated during overheat");
                        else
                            Check(Vector3.Distance(feed.localPosition,seated)>.025f,"Reload extracts ammo from the weapon: "+kind);
                        state.reloadRemaining=spec.reloadSeconds*.30f;
                        visual.Present(state,frame,true);
                        Check(feed.gameObject.activeInHierarchy,"Fresh ammo is visible during insertion: "+kind);
                        if (kind == EquipmentKind.ChainGun)
                        {
                            var belt = feed.Find("Looped brass feed belt opaque");
                            Check(belt, "Chaingun keeps the reviewed looped feed belt");
                            var filter = belt.GetComponent<MeshFilter>();
                            var initialBelt = filter.sharedMesh;
                            state.rounds = spec.magazine;
                            state.reloadRemaining = 0;
                            state.triggerHeld = true;
                            float deadline = Time.realtimeSinceStartup + 1;
                            while (filter.sharedMesh == initialBelt && Time.realtimeSinceStartup < deadline)
                            {
                                yield return null;
                                visual.Present(state,frame,true);
                            }
                            Check(filter.sharedMesh && filter.sharedMesh != initialBelt, "The reviewed Chaingun belt advances during sustained fire");
                            state.triggerHeld = false;
                        }
                        else if (kind == EquipmentKind.NeedleDrill)
                            Check(feed.GetComponentsInChildren<MeshRenderer>().Any(renderer =>
                                    renderer.sharedMaterial && renderer.sharedMaterial.name == "Tool-orange molded polymer") &&
                                !feed.Cast<Transform>().Any(item => item.name.StartsWith("Visible round ")),
                                "Drill reload inserts its Blender battery without ammunition props");
                        else if(!energy&&kind!=EquipmentKind.DualUzi)
                            Check(feed.Cast<Transform>().Any(item=>item.name.StartsWith(kind==EquipmentKind.GrenadeLauncher?"Charge cell ":"Visible round ")&&item.gameObject.activeSelf),
                                "Reload displays ammunition meshes: "+kind);
                        if(kind==EquipmentKind.DualUzi)
                        {
                            var paired=holder.transform.Find("Visual - paired DualUzi");
                            var pairedFeed=paired?paired.Find("Animated ammunition assembly"):null;
                            Check(pairedFeed,"Offhand spiker has a separate magazine");
                            Check(feed.Find("Prismatic power cell opaque")&&pairedFeed.Find("Prismatic power cell opaque"),
                                "Both holders use the reviewed prismatic power cell");
                            var mainCrystal = model.Find("Crystal 5").GetComponentInChildren<MeshFilter>(true);
                            var otherCrystal = paired.Find("Crystal 5").GetComponentInChildren<MeshFilter>(true);
                            Check(mainCrystal && otherCrystal && mainCrystal.sharedMesh != otherCrystal.sharedMesh,
                                "The paired Spikers mount distinct reviewed crystal palettes");
                            var primaryCrystal = mainCrystal.sharedMesh;
                            var secondaryCrystal = otherCrystal.sharedMesh;
                            state.leftHanded = !state.leftHanded;
                            visual.Present(state,frame,true);
                            Check(mainCrystal.sharedMesh == secondaryCrystal && otherCrystal.sharedMesh == primaryCrystal,
                                "Changing dominant hand keeps the crystal art on its correct hand");
                            state.leftHanded = !state.leftHanded;
                            visual.Present(state,frame,true);
                            state.reloadRemaining=spec.reloadSeconds*(1 - .52f * .70f);
                            visual.Present(state,frame,true);
                            var risingCrystal = model.Find("Crystal 1");
                            Check(risingCrystal.gameObject.activeSelf && risingCrystal.localScale.y > 0 &&
                                risingCrystal.localScale.y < 1 && !model.Find("Crystal 5").gameObject.activeSelf,
                                "New crystals grow through the sockets in sequence as the cell seats");
                            state.rounds=48;
                            state.spikerLeftSpent=state.spikerRightSpent=6;
                            state.reloadRemaining=spec.reloadSeconds*.76f;
                            visual.Present(state,frame,true);
                            Check(feed.localPosition.sqrMagnitude>.001f&&pairedFeed.localPosition.sqrMagnitude<.001f,
                                "Primary spiker starts reloading before the offhand");
                            Check(paired.Find("Crystal 4").gameObject.activeSelf &&
                                !paired.Find("Crystal 5").gameObject.activeSelf,
                                "Waiting Spiker retains its four unspent crystals until its own cell moves");
                            state.reloadRemaining=spec.reloadSeconds*.23f;
                            visual.Present(state,frame,true);
                            Check(feed.localPosition.sqrMagnitude<.001f&&pairedFeed.localPosition.sqrMagnitude>.001f,
                                "Offhand spiker finishes the reload independently");
                        }
                        state.rounds=spec.magazine;
                        state.reloadRemaining=0;
                        visual.Present(state,frame,true);
                        Check(Vector3.Distance(feed.localPosition,seated)<.002f,"Ammo seats after reload: "+kind);
                        if (kind == EquipmentKind.DualUzi)
                        {
                            state.rounds = spec.magazine - 12;
                            visual.Present(state,frame,true);
                            Check(!model.Find("Crystal 5").gameObject.activeSelf && model.Find("Crystal 4").gameObject.activeSelf,
                                "Six shots on one Spiker spend exactly one color crystal");
                        }
                    }
                    state.drawn=false;
                    float until=Time.time+.71f;
                    while(Time.time<until){visual.Present(state,frame,true);yield return null;}
                    var holstered=model.position;
                    bool stowed=kind==EquipmentKind.LaserClaws? !model.gameObject.activeSelf:
                        kind==EquipmentKind.PoweredArmor?Vector3.Distance(movingPart.localPosition,activeSeat)>.012f:
                        Vector3.Distance(ready,holstered)>.025f;
                    Check(stowed,"Holster has a distinct pose: "+kind);
                    state.drawn=true;
                    until=Time.time+.73f;
                    while(Time.time<until){visual.Present(state,frame,true);yield return null;}
                    Check(Vector3.Distance(model.position,ready)<.01f&&model.gameObject.activeSelf&&
                        (!mounted||Vector3.Distance(movingPart.localPosition,activeSeat)<.002f),
                        "Unholster returns to the ready grip: "+kind);
                }
            }
            finally
            {
                Object.Destroy(holder);
            }
            yield return TestReviewedOrdnance(session, runtime, player);
        }

        static IEnumerator TestReviewedOrdnance(CastlePlaySession session, MatchModeRuntime runtime, CastleSurvivor player)
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(150,9,150);
            floor.transform.localScale = new Vector3(30,2,76);
            ConfigureStand(floor);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = Layers.Surface;
            wall.transform.position = new Vector3(150,14,171);
            wall.transform.localScale = new Vector3(13,8,.6f);
            var effects = session.GetComponent<DeadlyJenga.Presentation.CandyArsenalEffects>();
            bool originalGodMode = player.GodModeEnabled;
            try
            {
                // Keep the off-map firing range out of the weapon acceptance checks.
                player.SetGodMode(true);
                Check(player.GodModeEnabled, "The local Demo firing range isolates weapon handling from map deaths");
                Check(effects, "Production weapon effects are attached to the scene");
                foreach (var weapon in new[] { EquipmentKind.GrenadeLauncher, EquipmentKind.DualUzi })
                {
                    player.Place(new Vector3(150,10.05f,149), Quaternion.identity);
                    Physics.SyncTransforms();
                    Check(runtime.GiveEquipment(weapon), "Live reviewed ordnance equips: " + weapon);
                    yield return new WaitForSeconds(.6f);
                    var origin = player.ViewPose.position + Vector3.forward * .6f;
                    var direction = weapon == EquipmentKind.GrenadeLauncher ? new Vector3(0,.16f,1) : Vector3.forward;
                    int sequence = runtime.Frame.equipmentSequence;
                    Check(runtime.RequestEquipmentAttack(new Pose(origin, Quaternion.LookRotation(direction))),
                        "Authority accepts the reviewed weapon's shot: " + weapon);

                    string trailName = weapon == EquipmentKind.GrenadeLauncher ? "Charged grenade stream 1" : "Spiker secondary energy ribbon";
                    bool flight = false;
                    bool impact = false;
                    float deadline = Time.realtimeSinceStartup + 7;
                    while ((!flight || !impact) && Time.realtimeSinceStartup < deadline)
                    {
                        yield return null;
                        flight |= effects.GetComponentsInChildren<TrailRenderer>().Any(trail => trail.name == trailName && trail.emitting);
                        impact |= runtime.Frame.equipmentActions.Any(action => action.id > sequence && action.kind == weapon && action.action == EquipmentAction.Impact);
                    }
                    Check(flight, "The accepted shot renders its reviewed airborne effects: " + weapon);
                    Check(impact, "The projectile reaches a real physics impact: " + weapon);
                    yield return null;
                    string impactName = weapon == EquipmentKind.GrenadeLauncher ? "Visual - expanding blast shock fronts" : "Visual - embedded Spiker crystal";
                    var impactMesh = effects.transform.Find(impactName);
                    Check(impactMesh, "The impact posts its reviewed effect: " + weapon);
                    if (weapon == EquipmentKind.DualUzi)
                    {
                        var mountedCrystal = impactMesh.GetComponent<MeshFilter>().sharedMesh;
                        Check(mountedCrystal && mountedCrystal.name == "Sculpted DualUzi projectile" &&
                            mountedCrystal.bounds.size.z > .10f && mountedCrystal.bounds.size.z < .11f,
                            "The live impact embeds the reviewed faceted needle profile");
                        yield return new WaitForSeconds(2.65f);
                        Check(!effects.transform.Find(impactName), "The Spiker crystal breaks after its brief contact hold");
                    }
                }
                yield return CheckSpikerHands(runtime, player, wall);
                player.Place(new Vector3(150,10.05f,149), Quaternion.identity);
                wall.transform.position = new Vector3(150,14,157);
                Physics.SyncTransforms();
                Check(runtime.GiveEquipment(EquipmentKind.Blaster), "The reviewed Alien Blaster equips in live gameplay");
                yield return new WaitForSeconds(.65f);
                var blaster = player.transform.Find("Visual - Blaster");
                var hatch = blaster ? blaster.Find("Open cooling hatch pose") : null;
                Check(hatch && !hatch.gameObject.activeSelf, "The Alien Blaster hatch is closed at rest");
                Check(!effects.transform.Find("Alien coolant steam"), "A cool Alien Blaster starts without the steam pool");
                var shot = new Pose(player.ViewPose.position + Vector3.forward * .6f, Quaternion.identity);
                var plasmaView = session.GetComponent<DeadlyJenga.Presentation.CandyPlasmaView>();
                bool physicsImpact = false, impactVisual = false;
                for (int i = 0; i < 5; i++)
                {
                    Check(runtime.RequestEquipmentAttack(shot), "Authority accepts the Alien Blaster shot " + (i + 1));
                    if (i == 0)
                    {
                        var plasma = session.GetComponent<DeadlyJenga.Presentation.CandyPlasmaView>();
                        Check(plasma, "Production plasma renderer is attached");
                        bool emitter = false, bolt = false;
                        float end = Time.realtimeSinceStartup + 5;
                        while ((!emitter || !bolt) && Time.realtimeSinceStartup < end)
                        {
                            yield return null;
                            emitter |= RenderedPlasma(plasma, "Visual - plasma emitter flash");
                            bolt |= RenderedPlasma(plasma, "Visual - traveling plasma");
                        }
                        Check(emitter && bolt, "The accepted shot renders the emitter collars and braided traveling bolt");
                    }
                    float nextShot = Time.time + .49f;
                    while (Time.time < nextShot)
                    {
                        yield return null;
                        physicsImpact |= runtime.Frame.blaster.impacts.Length > 0;
                        impactVisual |= RenderedPlasma(plasmaView, "Visual - plasma impact radius");
                    }
                }
                Check(hatch.gameObject.activeSelf, "Reaching overheat opens the reviewed cooling hatch");
                var coolant = effects.transform.Find("Alien coolant steam");
                var coolantParticles = coolant ? coolant.GetComponent<ParticleSystem>() : null;
                var coolantMaterial = coolant ? coolant.GetComponent<ParticleSystemRenderer>().sharedMaterial : null;
                Check(coolantParticles && coolantParticles.particleCount > 0 && coolantParticles.main.maxParticles == 64 &&
                    coolantMaterial && coolantMaterial.shader.isSupported &&
                    coolantMaterial.GetFloat("_UseCloudTexture") > .5f && coolantMaterial.GetTexture("_CloudTexture") &&
                    coolantMaterial.GetFloat("_SoftDepth") < .5f,
                    "The live cooling hatch emits bounded textured coolant without a depth texture");
                Check(physicsImpact, "The reviewed plasma shot hits the fixture wall");
                Check(impactVisual, "Physics contact renders the segmented plasma shock fronts");
                float ventDeadline = Time.realtimeSinceStartup + 4;
                while (runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining > 0 &&
                    Time.realtimeSinceStartup < ventDeadline)
                    yield return null;
                Check(runtime.EquipmentFor(runtime.LocalActorId).reloadRemaining <= 0,
                    "The authoritative overheat lock expires");
                float hatchDeadline = Time.realtimeSinceStartup + 1.5f;
                while (hatch.gameObject.activeSelf && Time.realtimeSinceStartup < hatchDeadline)
                    yield return null;
                var cooled = runtime.EquipmentFor(runtime.LocalActorId);
                File.AppendAllText(Report, $"Cooled Alien owner state kind={cooled.kind} drawn={cooled.drawn} heat={cooled.charge:F3} remaining={cooled.reloadRemaining:F3} phase={runtime.Frame.phase} alive={player.Alive} active={blaster.gameObject.activeInHierarchy}\n");
                Check(cooled.kind == EquipmentKind.Blaster && cooled.drawn && !hatch.gameObject.activeSelf,
                    "The reviewed hatch eases shut after cooling while the weapon stays equipped");
                float plumeDeadline = Time.realtimeSinceStartup + 1.2f;
                while (coolantParticles && coolantParticles.particleCount > 0 && Time.realtimeSinceStartup < plumeDeadline)
                    yield return null;
                Check(coolantParticles && coolantParticles.particleCount == 0,
                    "The Alien coolant plume dissipates once the hatch closes");
                runtime.StartRound();
                yield return null;
                player.Place(new Vector3(150,10.05f,149), Quaternion.identity);
                wall.transform.position = new Vector3(150,14,150.62f);
                Physics.SyncTransforms();
                bool axeEquipped = runtime.GiveEquipment(EquipmentKind.LaserAxe);
                Check(axeEquipped, axeEquipped ? "The reviewed Storm Axe equips in live gameplay" :
                    $"Storm Axe equip failed in {runtime.Frame.phase} with {player.Health:0.0} health at {player.transform.position}");
                yield return new WaitForSeconds(.7f);
                Check(WeaponEffectMesh(player, "Storm Axe blade current"), "The mounted Storm Axe renders the exported blade and haft current");
                var axeMuzzle = new Pose(player.ViewPose.position + Vector3.forward * .50f, Quaternion.identity);
                Check(runtime.RequestEquipmentAttack(axeMuzzle), "Authority accepts the Storm Axe swing");
                bool release = false, airborne = false, contact = false, wielder = false, wallBurst = false;
                float axeDeadline = Time.realtimeSinceStartup + 2;
                while ((!release || !airborne || !contact || !wielder) && Time.realtimeSinceStartup < axeDeadline)
                {
                    yield return null;
                    release |= WeaponEffectMesh(effects, "Storm Axe release");
                    airborne |= WeaponEffectMesh(effects, "Storm Axe airborne tearing slash");
                    contact |= WeaponEffectMesh(effects, "Storm Axe electrical contact");
                    wielder |= HasStormLine("Storm wielder current");
                    wallBurst |= HasStormLine("Storm deck shock ring");
                }
                Check(release && airborne && contact, "The live swing renders the exported release, airborne slash and contact stages");
                Check(wielder && !wallBurst, "The real wall hit shows player current without a deck burst");

                yield return new WaitForSeconds(EquipmentSpecifications.Get(EquipmentKind.LaserAxe).cooldown + .1f);
                wall.transform.position = new Vector3(150, 14, 175);
                Physics.SyncTransforms();
                Check(runtime.RequestEquipment(true, false, true), "Storm Axe can enter its live bolt mode");
                yield return new WaitForSeconds(.45f);
                int beforeDeck = runtime.Frame.equipmentSequence;
                var deckAim = new Pose(player.ViewPose.position + Vector3.forward * .5f,
                    Quaternion.LookRotation((Vector3.forward + Vector3.down).normalized));
                Check(runtime.RequestEquipmentAttack(deckAim), "Authority accepts a bolt aimed at the fixture deck");
                float deckHeight = floor.transform.position.y + floor.transform.localScale.y * .5f;
                bool deckImpact = false, deckBurst = false;
                axeDeadline = Time.realtimeSinceStartup + 2;
                while ((!deckImpact || !deckBurst) && Time.realtimeSinceStartup < axeDeadline)
                {
                    yield return null;
                    deckImpact |= runtime.Frame.equipmentActions.Any(action => action.id > beforeDeck &&
                        action.kind == EquipmentKind.LaserAxe && action.action == EquipmentAction.Impact &&
                        Mathf.Abs(action.position.y - deckHeight) < .03f);
                    deckBurst |= HasStormLine("Storm deck shock ring");
                }
                Check(deckImpact && deckBurst, "A real deck contact triggers the separate Storm Axe ring");
                runtime.RequestEquipment(false, false, false);
                yield return null;
                yield return null;
                Check(!HasStormLine("Storm wielder current") && !HasStormLine("Storm deck shock ring"),
                    "Holstering clears Storm Axe player current and deck effects");

                if (SessionState.GetBool(Key+"OrdnanceOnly",false))
                    yield return CheckChaingunPresentation(runtime, player, effects);

                bool HasStormLine(string prefix) => effects.GetComponentsInChildren<LineRenderer>()
                    .Any(line => line.enabled && line.name.StartsWith(prefix, StringComparison.Ordinal));
            }
            finally
            {
                player.SetGodMode(originalGodMode);
                Object.Destroy(wall);
                Object.Destroy(floor);
            }
        }

        static IEnumerator CheckChaingunPresentation(MatchModeRuntime runtime, CastleSurvivor player,
            DeadlyJenga.Presentation.CandyArsenalEffects effects)
        {
            Check(runtime.GiveEquipment(EquipmentKind.ChainGun), "The reviewed Chaingun equips in live gameplay");
            yield return new WaitForSeconds(.65f);
            var rotor = player.transform.Find("Visual - ChainGun/Foundry six-barrel rotor/Foundry six-barrel rotor opaque")
                ?.GetComponent<Renderer>();
            int heatId = Shader.PropertyToID("_ChaingunBarrelHeat");
            var properties = new MaterialPropertyBlock();
            float Heat()
            {
                rotor.GetPropertyBlock(properties);
                return properties.GetFloat(heatId);
            }
            var surface = rotor ? rotor.sharedMaterial : null;
            Check(rotor && rotor.enabled && rotor.gameObject.activeInHierarchy && surface && surface.HasProperty(heatId) &&
                  surface.shader.isSupported && !ShaderUtil.ShaderHasError(surface.shader) && Heat() == 0,
                "Live opaque Chaingun rotor uses a supported, cold barrel-heat shader at rest");
            var burst = effects.transform.Find("Bounded ordnance blast particles")?.GetComponent<ParticleSystem>();
            var renderer = burst ? burst.GetComponent<ParticleSystemRenderer>() : null;
            var plume = renderer ? renderer.sharedMaterial : null;
            Check(renderer && renderer.enabled && plume && plume.shader.name == "Candy/Ordnance Energy" &&
                  plume.shader.isSupported && !ShaderUtil.ShaderHasError(plume.shader) &&
                  plume.GetTag("RenderType",false) == "Transparent", "The live muzzle emitter uses the supported transparent ordnance shader");

            var main = burst.main;
            var particles = new ParticleSystem.Particle[main.maxParticles];
            float spotSpeed = main.simulationSpeed;
            var muzzle = new Pose(player.ViewPose.position + Vector3.forward * .6f, Quaternion.identity);
            int sequence = runtime.Frame.equipmentSequence;
            var accepted = new HashSet<int>();
            float peak = 0;
            bool core = false, shell = false;
            try
            {
                burst.Clear(false);
                // Keep already emitted sub-frame particles observable on a loaded editor.
                // The runtime still supplies every particle, shader and start color.
                main.simulationSpeed = .05f;
                float deadline = Time.realtimeSinceStartup + 15;
                while (Time.realtimeSinceStartup < deadline && (accepted.Count < 12 || peak <= .18f || !core || !shell))
                {
                    runtime.RequestEquipmentTrigger(true,muzzle);
                    yield return null;
                    foreach (var action in runtime.Frame.equipmentActions)
                        if (action.id > sequence && action.kind == EquipmentKind.ChainGun && action.action == EquipmentAction.Shot)
                            accepted.Add(action.id);
                    peak = Mathf.Max(peak,Heat());
                    int count = burst.GetParticles(particles);
                    for (int i = 0; i < count; i++)
                    {
                        var particle = particles[i];
                        if (Mathf.Abs(particle.startColor.a/255f - .45f) > .02f) continue;
                        core |= Mathf.Abs(particle.startLifetime - .041f) < .001f;
                        shell |= Mathf.Abs(particle.startLifetime - .076f) < .001f;
                    }
                }
            }
            finally
            {
                runtime.RequestEquipmentTrigger(false,muzzle);
                main.simulationSpeed = spotSpeed;
                burst.Clear(false);
            }
            Check(accepted.Count >= 12 && peak > .18f,
                $"Sustained authoritative Chaingun fire heats the live opaque rotor ({accepted.Count} shots, heat {peak:F3})");
            Check(core && shell,"Both plume particle layers emit with 45% start alpha during real Chaingun fire");
            float cooled = Time.realtimeSinceStartup+8;
            while (Heat()>.01f && Time.realtimeSinceStartup<cooled) yield return null;
            Check(Heat()<=.01f && runtime.EquipmentFor(runtime.LocalActorId).drawn,
                "The released Chaingun rotor returns to cold while still drawn");
            float heatDeadline = Time.realtimeSinceStartup + 8;
            try
            {
                while (Heat() <= .10f && Time.realtimeSinceStartup < heatDeadline)
                {
                    runtime.RequestEquipmentTrigger(true,muzzle);
                    yield return null;
                }
                Check(Heat() > .10f, "Chaingun rotor is still warm when holster is requested");
                bool acceptedHolster = runtime.RequestEquipment(false,false,false);
                var holstered = runtime.EquipmentFor(runtime.LocalActorId);
                Check(acceptedHolster && holstered.kind == EquipmentKind.ChainGun && !holstered.drawn,
                    $"Authoritative Chaingun holster accepted (accepted={acceptedHolster}, drawn={holstered.drawn})");
                yield return null;
                yield return null;
                Check(rotor && Heat() == 0,
                    $"Holstering clears the Chaingun rotor heat property (active={rotor && rotor.gameObject.activeInHierarchy}, heat={(rotor ? Heat() : -1):F3})");
            }
            finally
            {
                runtime.RequestEquipmentTrigger(false,muzzle);
            }
        }

        static IEnumerator CheckSpikerHands(MatchModeRuntime runtime, CastleSurvivor player, GameObject wall)
        {
            runtime.StartRound();
            yield return null;
            player.Place(new Vector3(150, 10.05f, 149), Quaternion.identity);
            wall.transform.position = new Vector3(150, 14, 154);
            Physics.SyncTransforms();
            Check(runtime.GiveEquipment(EquipmentKind.DualUzi), "Paired Spikers equip for independent hand accounting");
            yield return new WaitForSeconds(.25f);
            var paired = (IPairedEquipmentRuntime)runtime;
            for (int round = 0; round < 7; round++)
            {
                int sequence = runtime.Frame.equipmentSequence;
                var front = player.ViewPose.position + Vector3.forward * .6f;
                Check(paired.RequestHandAttack(new Pose(front + Vector3.left * .2f, Quaternion.identity), true) &&
                    paired.RequestHandAttack(new Pose(front + Vector3.right * .2f, Quaternion.identity), false),
                    $"Both hands can spend round {round + 1} independently");
                int first = round < 6 ? 1 : 2;
                int second = round < 6 ? 6 : 7;
                bool HasBoth(EquipmentAction phase) =>
                    runtime.Frame.equipmentActions.Any(value => value.id > sequence && value.action == phase &&
                        value.kind == EquipmentKind.DualUzi && value.spikerCrystal == first) &&
                    runtime.Frame.equipmentActions.Any(value => value.id > sequence && value.action == phase &&
                        value.kind == EquipmentKind.DualUzi && value.spikerCrystal == second);
                Check(HasBoth(EquipmentAction.Shot), "Both launch cues retain their distinct authored crystal");
                float wait = Time.realtimeSinceStartup + 2;
                while (!HasBoth(EquipmentAction.Impact) && Time.realtimeSinceStartup < wait)
                    yield return null;
                Check(HasBoth(EquipmentAction.Impact), "Both impact cues retain the exact launch crystal");
                yield return new WaitForSeconds(EquipmentSpecifications.Get(EquipmentKind.DualUzi).cooldown);
            }
            var state = runtime.EquipmentFor(runtime.LocalActorId);
            Check(state.spikerLeftSpent == 7 && state.spikerRightSpent == 7 && state.rounds == 46,
                "Each Spiker spends seven shots and the combined count remains correct");
            var specification = EquipmentSpecifications.Get(EquipmentKind.DualUzi);
            float deadline = Time.realtimeSinceStartup + 45;
            int spentPairs = 0;
            while (spentPairs < 23 && Time.realtimeSinceStartup < deadline)
            {
                bool left = false, right = false;
                float pairDeadline = Mathf.Min(deadline, Time.realtimeSinceStartup + 1.5f);
                do
                {
                    var front = player.ViewPose.position + Vector3.forward * .6f;
                    if (!left) left = paired.RequestHandAttack(new Pose(front + Vector3.left * .2f, Quaternion.identity), true);
                    if (!right) right = paired.RequestHandAttack(new Pose(front + Vector3.right * .2f, Quaternion.identity), false);
                    if (left && right) break;
                    yield return null;
                } while (Time.realtimeSinceStartup < pairDeadline);
                if (!left || !right)
                {
                    var equipment = runtime.EquipmentFor(runtime.LocalActorId);
                    var actor = runtime.Frame.players.FirstOrDefault(value => value.id == runtime.LocalActorId);
                    File.AppendAllText(Report, $"INCOMPLETE Spiker pair {spentPairs + 1}, left={left}, right={right}, " +
                        $"phase={runtime.Frame.phase}, weapon={equipment.kind}, drawn={equipment.drawn}, " +
                        $"alive={player.Alive}/{actor?.alive}, dying={actor?.dying}, health={player.Health:F1}, " +
                        $"position={player.transform.position}, grounded={player.Grounded}, status={player.StatusText}, " +
                        $"runtime seconds={Time.time:F2}, real remaining={deadline - Time.realtimeSinceStartup:F2}\n");
                    break;
                }
                spentPairs++;
                if (spentPairs == 23) break;
                float ready = Time.time + specification.cooldown + .02f;
                while (Time.time < ready && Time.realtimeSinceStartup < deadline) yield return null;
            }
            state = runtime.EquipmentFor(runtime.LocalActorId);
            bool reloading = spentPairs == 23 && state.spikerLeftSpent == 30 && state.spikerRightSpent == 30 &&
                state.rounds == 0 && state.reloadRemaining > 0;
            Check(reloading, $"Depleting both real Spikers starts the authoritative paired reload " +
                $"(pairs={spentPairs}, left={state.spikerLeftSpent}, right={state.spikerRightSpent}, rounds={state.rounds}, reload={state.reloadRemaining:F2})");
            if (!reloading) yield break;

            deadline = Time.realtimeSinceStartup + 20;
            float reloadStarted = Time.time;
            while (state.kind == EquipmentKind.DualUzi && state.reloadRemaining > 0 && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                state = runtime.EquipmentFor(runtime.LocalActorId);
            }
            var local = runtime.Frame.players.FirstOrDefault(value => value.id == runtime.LocalActorId);
            Check(state.kind == EquipmentKind.DualUzi && state.reloadRemaining == 0 && state.rounds == specification.magazine &&
                state.spikerLeftSpent == 0 && state.spikerRightSpent == 0,
                $"The live reload replenishes both Spikers and clears both spent counts " +
                $"(weapon={state.kind}, remaining={state.reloadRemaining:F2}, rounds={state.rounds}/{specification.magazine}, " +
                $"left={state.spikerLeftSpent}, right={state.spikerRightSpent}, phase={runtime.Frame.phase}, " +
                $"alive={player.Alive}/{local?.alive}, dying={local?.dying}, grounded={player.Grounded}, position={player.transform.position}, " +
                $"status={player.StatusText}, reload runtime={Time.time - reloadStarted:F2}s)");
        }

        static bool WeaponEffectMesh(Component owner, string name)
        {
            return owner && owner.GetComponentsInChildren<MeshFilter>().Any(filter =>
                filter.sharedMesh && filter.sharedMesh.name == name &&
                filter.GetComponent<MeshRenderer>().enabled);
        }

        static bool RenderedPlasma(DeadlyJenga.Presentation.CandyPlasmaView effect, string name)
        {
            if (!effect) return false;
            var node = effect.transform.Cast<Transform>().FirstOrDefault(child =>
                child.name == name && child.gameObject.activeInHierarchy);
            var mesh = node ? node.GetComponent<MeshFilter>()?.sharedMesh : null;
            return mesh && mesh.vertexCount > 24 && node.GetComponent<MeshRenderer>().enabled;
        }

        public static IEnumerator CaptureModels(CastlePlaySession session,Action<bool,string> verify)=>Gallery(session.Survivor().GetComponent<CandyPlayerAvatar>().Rig.style.material,verify);
        static IEnumerator Gallery(Material material,Action<bool,string> verify=null)
        {
            var validate=verify??new Action<bool,string>(Check);
            var root=new GameObject("Arsenal visual inspection gallery");var origin=new Vector3(2000,1000,2000);int index=0;
            foreach(var offset in new[]{new Vector3(-3,3,-3),new Vector3(4,1,-2),new Vector3(0,-2,-3)}){var lamp=new GameObject("Gallery softbox",typeof(Light));lamp.transform.SetParent(root.transform,false);lamp.transform.position=origin+offset;var light=lamp.GetComponent<Light>();light.type=LightType.Point;light.range=20;light.intensity=offset.y>2?24:12;light.color=offset.x>0?new Color(.5f,.8f,1):Color.white;light.shadows=LightShadows.None;}
            foreach(EquipmentKind kind in Enum.GetValues(typeof(EquipmentKind)))
            {
                if(kind<=EquipmentKind.PoweredArmor||EquipmentSpecifications.Get(kind).power)continue;
                var holder=new GameObject(kind.ToString());holder.transform.SetParent(root.transform,false);var position=origin+new Vector3((index%5-2)*1.9f,(1-index/5)*1.6f,0);var rotation=Quaternion.Euler(-15,-55,0);
                var frame=new CandyAvatarFrame{scale=1,feet=position-Vector3.up,head=position+Vector3.up*.5f,headRotation=rotation,left=new CandyHandPose{position=position+Vector3.left*.2f,rotation=rotation},right=new CandyHandPose{position=position,rotation=rotation}};
                var visual=new CandyWeaponVisual(holder.transform,material);visual.Present(new EquipmentState{kind=kind,drawn=true,triggerHeld=true,charge=.5f},frame,true);
                var heldMeshes = holder.GetComponentsInChildren<MeshFilter>()
                    .Where(filter => filter.sharedMesh && filter.GetComponent<MeshRenderer>() is { enabled: true }).ToArray();
                int vertices = heldMeshes.Sum(filter => filter.sharedMesh.vertexCount);
                validate(heldMeshes.Length > 0 && vertices > 80 &&
                    holder.GetComponentsInChildren<Collider>().Length == 0,
                    $"Detailed collider-free model: {kind} ({heldMeshes.Length} renderers, {vertices} vertices)");
                validate(EquipmentModelData.Parts.TryGetValue(kind, out var parts) && parts.Length > 0 &&
                    parts.All(part => part.mesh && part.material) && parts.Sum(part => part.mesh.vertexCount) > 80,
                    "Live pickup geometry catalog includes " + kind);
                var label=new GameObject(kind+" label",typeof(TextMesh));label.transform.SetParent(root.transform,false);label.transform.position=position+new Vector3(0,-.50f,-1);var text=label.GetComponent<TextMesh>();text.text=EquipmentSpecifications.Get(kind).name.Replace(" / ","\n");text.anchor=TextAnchor.MiddleCenter;text.alignment=TextAlignment.Center;text.characterSize=.035f;text.fontSize=44;text.color=Color.white;index++;
            }
            var go=new GameObject("Gallery camera");var camera=go.AddComponent<Camera>();camera.enabled=false;camera.transform.position=origin+Vector3.back*12;camera.transform.rotation=Quaternion.identity;camera.orthographic=true;camera.orthographicSize=3.2f;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.08f,.12f,.18f);camera.farClipPlane=30;camera.nearClipPlane=.01f;camera.GetUniversalAdditionalCameraData().allowXRRendering=false;
            var rt=new RenderTexture(1600,1000,24);var previous=RenderTexture.active;camera.targetTexture=rt;yield return null;camera.Render();RenderTexture.active=rt;var pixels=new Texture2D(1600,1000,TextureFormat.RGB24,false);pixels.ReadPixels(new Rect(0,0,1600,1000),0,0);pixels.Apply();File.WriteAllBytes(ProjectPath.Report("Arsenal-Gallery.png"),pixels.EncodeToPNG());RenderTexture.active=previous;Object.Destroy(pixels);
            foreach(var text in root.GetComponentsInChildren<TextMesh>())text.gameObject.SetActive(false);
            foreach(var kind in new[]{EquipmentKind.RocketLauncher,EquipmentKind.StockPistol,EquipmentKind.NeedleDrill,EquipmentKind.LaserAxe})
            {
                var holder=root.transform.Find(kind.ToString());var renderers=holder.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled).ToArray();var bounds=renderers[0].bounds;foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);camera.transform.position=bounds.center+Vector3.back*4;camera.orthographicSize=Mathf.Max(bounds.size.y,bounds.size.x/1.6f)*.65f;camera.Render();RenderTexture.active=rt;var detail=new Texture2D(1600,1000,TextureFormat.RGB24,false);detail.ReadPixels(new Rect(0,0,1600,1000),0,0);detail.Apply();File.WriteAllBytes(ProjectPath.Report("Arsenal-"+kind+".png"),detail.EncodeToPNG());Object.Destroy(detail);RenderTexture.active=previous;
            }
            foreach(Transform child in root.transform)if(!child.GetComponent<Light>())child.gameObject.SetActive(false);
            var runtime=(Services.Session as CastlePlaySession).Modes;var showcase=new[]{EquipmentKind.RocketLauncher,EquipmentKind.NeedleDrill,EquipmentKind.Speed,EquipmentKind.Jump,EquipmentKind.PoweredArmor};for(int i=0;i<showcase.Length;i++)runtime.RegisterPickup(new PickupSource{Kind=showcase[i],Position=origin+new Vector3((i-(showcase.Length-1)*.5f)*.7f,0,0),Duration=20});
            camera.transform.position=origin+Vector3.back*5;camera.orthographicSize=1.15f;yield return new WaitForSeconds(.25f);camera.Render();RenderTexture.active=rt;var pickups=new Texture2D(1600,1000,TextureFormat.RGB24,false);pickups.ReadPixels(new Rect(0,0,1600,1000),0,0);pickups.Apply();File.WriteAllBytes(ProjectPath.Report("Arsenal-Pickups.png"),pickups.EncodeToPNG());Object.Destroy(pickups);RenderTexture.active=previous;
            validate(Object.FindFirstObjectByType<DeadlyJenga.Presentation.CandyEquipmentView>().GetComponentsInChildren<Transform>().Any(t=>t.name=="Live equipment model"),"Actual world pickups contain live equipment geometry");
            camera.targetTexture=null;Object.Destroy(rt);Object.Destroy(go);Object.Destroy(root);yield return null;
        }
    }
}
