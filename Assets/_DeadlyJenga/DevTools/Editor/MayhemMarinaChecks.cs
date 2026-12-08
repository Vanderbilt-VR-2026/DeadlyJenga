using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad] public static partial class MayhemMarinaChecks
    {
        const string Key="MayhemMarinaChecks";
        [MenuItem("Tools/Deadly Jenga/Lobby/Use Mayhem Marina (Default)")]
        public static void UseMarina(){SelectLayout(false);}
        [MenuItem("Tools/Deadly Jenga/Lobby/Use Previous Lobby (Backup)")]
        public static void UseLegacy(){SelectLayout(true);}
        [MenuItem("Tools/Deadly Jenga/Lobby/Use Mayhem Marina (Default)",true)]
        static bool CanUseMarina()=>!EditorApplication.isPlayingOrWillChangePlaymode;
        [MenuItem("Tools/Deadly Jenga/Lobby/Use Previous Lobby (Backup)",true)]
        static bool CanUseLegacy()=>!EditorApplication.isPlayingOrWillChangePlaymode;
        static void SelectLayout(bool legacy)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play Mode before changing lobby layout.");
            SessionState.SetBool(IslandLobby.LegacyLobbyPreference,legacy);
            PlayerPrefs.Save();Debug.Log((legacy?"Previous lobby backup":"Mayhem Marina default")+" selected. Enter Play Mode to load it.");
        }
        public static void RunRecovery()
        {
            File.WriteAllText(Report,"Marina ocean recovery and solo match return in actual Unity Play Mode.\n");
            SessionState.SetInt(Key+"Preference",SessionState.GetBool(IslandLobby.LegacyLobbyPreference,false)?1:0);
            SessionState.SetBool(Key+"Layout",true);
            SessionState.SetBool(Key+"Recovery",true);
            SelectLayout(false);
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }
        public static void RunBackup(){RunLayout(true);}
        public static void RunDefault(){RunLayout(false);}
        public static void RunPartyFleet()
        {
            SessionState.SetBool(Key + "PartyFleet", true);
            RunLayout(false);
        }

        public static void RunLobbyCloseout()
        {
            SessionState.SetBool(Key + "LobbyCloseout", true);
            RunPartyFleet();
        }

        public static void RunWildlifeDistribution()
        {
            SessionState.SetBool(Key + "WildlifeDistribution", true);
            RunLayout(false);
        }
        public static void RunWildlifeRoaming()
        {
            SessionState.SetBool(Key + "WildlifeRoaming", true);
            RunWildlifeDistribution();
        }

        public static void RunDockActivities()
        {
            SessionState.SetBool(Key + "DockActivities", true);
            RunLayout(false);
        }
        static void RunLayout(bool legacy)
        {
            SessionState.SetInt(Key+"Preference",SessionState.GetBool(IslandLobby.LegacyLobbyPreference,false)?1:0);
            SessionState.SetBool(Key+"Layout",true);SessionState.SetBool(Key+"Legacy",legacy);SelectLayout(legacy);
            File.WriteAllText(Report,"Actual Unity lobby default/backup validation.\n");
            SessionState.SetBool(Key,true);EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));EditorApplication.EnterPlaymode();
        }
        static string Report=>ProjectPath.Report("MayhemMarina.txt");
        static int errors;static bool failed;static Vector3 captureOrigin;
        static MayhemMarinaChecks(){EditorApplication.playModeStateChanged+=State;}
        public static void RunBatch()
        {
            try
            {
                if(!Application.isBatchMode)throw new InvalidOperationException("Use the reserved batch editor.");
                InstallArt();File.WriteAllText(Report,"Actual Unity lobby geometry and integration checks. Staged avatar rigs are used for cinematic views; they are not measured bot behavior.\n");
                SessionState.SetBool(Key+"Network",false);SessionState.SetBool(Key+"Solo",false);SessionState.SetBool(Key,true);EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));EditorApplication.EnterPlaymode();
            }
            catch(Exception e){File.AppendAllText(Report,"PREFLIGHT FAIL "+e+"\n");Debug.LogException(e);EditorApplication.Exit(2);}
        }
        public static void RunArcade()
        {
            File.WriteAllText(Report,"Mayhem Marina candy arcade · actual Unity Play Mode.\n");
            SessionState.SetInt(Key+"Preference",SessionState.GetBool(IslandLobby.LegacyLobbyPreference,false)?1:0);
            SessionState.SetBool(Key+"Layout",true);
            SessionState.SetBool(Key+"Arcade",true);
            SelectLayout(false);
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }
        static string DefaultRotationProfile => System.Environment.GetCommandLineArgs().Contains("-playRotationSurvival")
            ? "play:survival/mode-castle-catwalks" : "play:teamtickets/mode-castle-catwalks";

        public static void RunPlayRotation() => StartPlayRotation(DefaultRotationProfile);
        public static void RunPlayRotationCatwalksSurvival() => StartPlayRotation("play:survival/mode-castle-catwalks");
        public static void RunPlayRotationCatwalksTeamTickets() => StartPlayRotation("play:teamtickets/mode-castle-catwalks");
        public static void RunPlayRotationTreeSurvival() => StartPlayRotation("play:survival/workshop-under-the-tree");
        public static void RunPlayRotationTreeTeamTickets() => StartPlayRotation("play:teamtickets/workshop-under-the-tree");
        public static void RunOfficialLobbyTravel()
        {
            SessionState.SetBool(Key+"OfficialLobbyTravel",true);
            StartPlayRotation("play:teamtickets/workshop-under-the-tree");
        }

        static void StartPlayRotation(string profileId)
        {
            File.WriteAllText(Report,"Play startup, actual match, spectator visit and return.\n");
            SessionState.SetString(Key+"PlayRotationProfile",profileId);
            SessionState.SetBool(Key+"PlayRotation",true);
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));
            EditorApplication.EnterPlaymode();
        }
        public static void RunShrineSwimming()
        {
            SessionState.SetBool(Key+"ShrineSwimming",true);
            RunNinjaOverview();
        }

        public static void RunShrinePandas()
        {
            SessionState.SetBool(Key+"ShrinePandas",true);
            RunNinjaOverview();
        }

        public static void RunNinjaOverview()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report,"Ninja Temple in Game.unity\n");
            SessionState.SetBool(Key+"NinjaOverview",true);
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            EditorApplication.EnterPlaymode();
        }
        public static void RunSolo()
        {
            File.WriteAllText(Report,"Actual Game.unity solo smoke test with Marina sources installed; shared lobby hooks remain pending.\n");
            SessionState.SetBool(Key+"Network",false);SessionState.SetBool(Key+"Solo",true);SessionState.SetBool(Key,true);EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));EditorApplication.EnterPlaymode();
        }
        public static void RunNetwork()
        {
            File.WriteAllText(Report,"Actual two-peer Photon lobby selection test with integrated Marina; no Quest hardware or full two-client match-travel claim.\n");
            SessionState.SetBool(Key+"Network",true);SessionState.SetBool(Key,true);EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));EditorApplication.EnterPlaymode();
        }
        static void InstallArt()
        {
            foreach(string name in new[]{"MarinaWood.png","MarinaStone.png","MarinaSky.png"})
            {
                string path=ProjectPath.Find(name);var importer=AssetImporter.GetAtPath(path) as TextureImporter;
                if(importer){importer.textureType=TextureImporterType.Default;importer.sRGBTexture=true;importer.wrapMode=TextureWrapMode.Repeat;importer.mipmapEnabled=true;importer.maxTextureSize=2048;importer.SaveAndReimport();}
            }
            string folder=ProjectPath.FolderOf("MarinaWood.png");string destination=folder+"/MarinaSky.mat";
            if(!AssetDatabase.LoadAssetAtPath<Material>(destination))
            {
                var source=AssetDatabase.LoadAssetAtPath<Material>(ProjectPath.Find("CarnivalPanorama-v1.mat"));
                if(source)AssetDatabase.CreateAsset(new Material(source){name="Marina clear coastal sky"},destination);
            }
            var marinaSky=AssetDatabase.LoadAssetAtPath<Material>(destination);
            if(marinaSky){marinaSky.SetTexture("_MainTex",AssetDatabase.LoadAssetAtPath<Texture2D>(ProjectPath.Find("MarinaSky.png")));EditorUtility.SetDirty(marinaSky);}
            AssetDatabase.SaveAssets();
        }
        static void State(PlayModeStateChange state)
        {
            if(!SessionState.GetBool(Key,false))return;
            if(state==PlayModeStateChange.EnteredPlayMode)
            {
                errors=0;failed=false;Application.logMessageReceived+=Log;EditorApplication.LockReloadAssemblies();AssetDatabase.DisallowAutoRefresh();
                var go=new GameObject("Marina validation driver");Object.DontDestroyOnLoad(go);go.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if(state==PlayModeStateChange.EnteredEditMode)
            {
                if(SessionState.GetBool(Key+"Layout",false))
                {
                    int preference=SessionState.GetInt(Key+"Preference",-1);
                    SessionState.SetBool(IslandLobby.LegacyLobbyPreference,preference==1);
                    PlayerPrefs.Save();SessionState.SetBool(Key+"Layout",false);
                }
                SessionState.SetBool(KeepKey,false);SessionState.SetBool(Key,false);SessionState.SetBool(Key+"Arcade",false);SessionState.SetBool(Key+"Recovery",false);SessionState.SetBool(Key+"Drowning",false);SessionState.SetBool(Key+"PlayRotation",false);SessionState.SetBool(Key+"NinjaOverview",false);SessionState.SetBool(Key+"ShrinePandas",false);SessionState.SetBool(Key+"ShrineSwimming",false);Application.logMessageReceived-=Log;AssetDatabase.AllowAutoRefresh();EditorApplication.UnlockReloadAssemblies();
                int exitCode = errors == 0 && !failed ? 0 : 2;
                KeepReportCopy(exitCode);
                if (SessionState.GetString("DJWarm.id", "") != "")
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt", exitCode.ToString());
                }
                else EditorApplication.Exit(exitCode);
            }
        }
        // Every Marina check shares MayhemMarina.txt, so the next job in the same editor overwrote it.
        // Keep a copy per run, named after the warm job id (or the time), so each result survives.
        static void KeepReportCopy(int exitCode)
        {
            try
            {
                if(!File.Exists(Report))return;
                string tag=SessionState.GetString("DJWarm.id","");
                if(tag=="")tag=DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string copy=ProjectPath.Report("MayhemMarina-"+tag+".txt");
                File.Copy(Report,copy,true);
                File.AppendAllText(copy,"EXIT "+exitCode+"\n");
            }
            catch(Exception e){Debug.LogWarning("Could not keep a copy of the Marina report: "+e.Message);}
        }
        static void Log(string value,string stack,LogType type)
        {if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert){errors++;File.AppendAllText(Report,"ERROR "+value+"\n"+stack+"\n");}}
        static IEnumerator Guard()
        {
            var stack=new Stack<IEnumerator>();stack.Push(SessionState.GetBool(KeepKey,false)?RunKeepScene():SessionState.GetBool(Key+"NinjaOverview",false)?RunNinjaOverviewScene():SessionState.GetBool(Key+"PlayRotation",false)?RunPlayRotationScene():SessionState.GetBool(Key+"Drowning",false)?RunDrowningScene():SessionState.GetBool(Key+"Recovery",false)?RunRecoveryScene():SessionState.GetBool(Key+"Arcade",false)?RunArcadeScene():SessionState.GetBool(Key+"Layout",false)?RunLayoutScene():SessionState.GetBool(Key+"Network",false)?RunNetworkScene():SessionState.GetBool(Key+"Solo",false)?RunSoloScene():Run());
            while(stack.Count>0)
            {
                bool next=false;object value=null;
                try{next=stack.Peek().MoveNext();if(next)value=stack.Peek().Current;}
                catch(Exception e){failed=true;File.AppendAllText(Report,"FAIL "+e+"\n");Debug.Log("FAIL "+e.Message);break;}
                if(!next){(stack.Pop() as IDisposable)?.Dispose();continue;}
                if(value is IEnumerator child){stack.Push(child);continue;}yield return value;
            }
            while(stack.Count>0)(stack.Pop() as IDisposable)?.Dispose();
            File.AppendAllText(Report,$"COMPLETE failed={failed} runtimeErrors={errors}\n");EditorApplication.ExitPlaymode();
        }
        static void Check(bool value,string message)
        {if(!value)throw new InvalidOperationException(message);File.AppendAllText(Report,"PASS "+message+"\n");Debug.Log("PASS "+message);}
        static IEnumerator Wait(float duration)
        {float end=Time.realtimeSinceStartup+duration;while(Time.realtimeSinceStartup<end)yield return null;}
        static string ArcadeBack(string id) => id switch
        {
            "marina-join" or "marina-nearby" => "marina-close-join",
            "marina-host" or "marina-invite" => "marina-close-host",
            _ => "marina-close"
        };

        static IEnumerator CheckDesktopControls(CastlePlaySession game)
        {
            bool Record(bool passed, string message)
            {
                if (!passed) failed = true;
                File.AppendAllText(Report, (passed ? "PASS " : "FAIL ") + message + "\n");
                return passed;
            }

            game.SetMenu(true);
            var settings = InputSystem.settings;
            var previousBackground = settings.backgroundBehavior;
            var previousRouting = settings.editorInputBehaviorInPlayMode;
            Mouse mouse = null;
            try
            {
                Button controls = null;
                Transform controlsPage = null;
                var deadline = Time.realtimeSinceStartup + 3;
                while (!controls && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    var tablet = Object.FindObjectsByType<CastleWorldMenu>(FindObjectsSortMode.None)
                        .FirstOrDefault(menu => menu.isActiveAndEnabled);
                    var tabs = tablet ? tablet.transform.Find("Player tablet tabs") : null;
                    var label = tabs ? tabs.GetComponentsInChildren<Text>()
                        .FirstOrDefault(text => text.text == "CONTROLS") : null;
                    if (!label) continue;
                    controls = label.GetComponentInParent<Button>();
                    controlsPage = tablet.transform.Find("Controls page");
                }
                if (!Record(controls && controlsPage, "The live player tablet exposes its Controls tab and page"))
                    yield break;
                if (!Record(!controlsPage.gameObject.activeInHierarchy, "The Controls page starts closed"))
                    yield break;

                var point = game.ActiveCamera.WorldToScreenPoint(controls.transform.position);
                if (!Record(point.z > 0 && game.ActiveCamera.pixelRect.Contains((Vector2)point),
                    "The Controls tab projects into the player camera")) yield break;
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                mouse = InputSystem.AddDevice<Mouse>();
                InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = point, buttons = 1 });
                yield return null;
                yield return null;
                Record(mouse.leftButton.isPressed, "The desktop input fixture received the mouse press");
                InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
                yield return null;
                Record(controlsPage.gameObject.activeInHierarchy, "The desktop mouse press opens the player tablet Controls page");
            }
            finally
            {
                if (mouse != null) InputSystem.RemoveDevice(mouse);
                settings.backgroundBehavior = previousBackground;
                settings.editorInputBehaviorInPlayMode = previousRouting;
                game.SetMenu(false);
            }
        }

        static IEnumerator RunPlayRotationScene()
        {
            bool verifyReturn=SessionState.GetBool(Key+"OfficialLobbyTravel",false);
            SessionState.EraseBool(Key+"OfficialLobbyTravel");
            var home=Object.FindFirstObjectByType<HomeSession>();
            Check(home,"Home scene provides Play");
            yield return null;
            home.RandomLobby();
            float deadline=Time.realtimeSinceStartup+15;
            while(!IslandLobby.Current&&Time.realtimeSinceStartup<deadline)yield return null;
            var lobby=IslandLobby.Current;
            Check(lobby&&lobby.Experience==GameExperience.Game&&!lobby.CanConfigure,"Play enters the locked Marina lobby");
            while(!lobby.CanStart&&Time.realtimeSinceStartup<deadline)yield return null;
            Check(lobby.CanStart&&lobby.GamePhase==RoomGamePhase.Idle,"Play waits for GO");
            var officialMarina=lobby.GetComponent<MayhemMarina>();
            if(verifyReturn)
            {
                deadline=Time.realtimeSinceStartup+25;
                while((!officialMarina||!officialMarina.Built)&&Time.realtimeSinceStartup<deadline)
                {
                    yield return null;
                    officialMarina=lobby.GetComponent<MayhemMarina>();
                }
                Check(officialMarina&&officialMarina.Built&&lobby.GetComponent<MarinaScreen>(),
                    "Home Play built the official Marina and terminal");
            }
            var provider=RoomGameExperience.Current;
            var flowField=typeof(RoomGameExperience).GetField("flow",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var expected=SessionState.GetString(Key+"PlayRotationProfile",DefaultRotationProfile);
            SessionState.EraseString(Key+"PlayRotationProfile");
            bool survival=expected.StartsWith("play:survival/",System.StringComparison.Ordinal);
            var nextProfile=typeof(RoomGameExperience).GetMethod("NextProfile",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var snapshot=((RoomGameFlow)flowField.GetValue(provider)).State;
            bool eligible=false;
            for(int i=0;i<64;i++)
            {
                snapshot.roomId="play-rotation-fixture-"+i;
                flowField.SetValue(provider,new RoomGameFlow(snapshot));
                if((nextProfile.Invoke(provider,null) as CuratedGameProfile)?.id!=expected)continue;
                eligible=true;
                break;
            }
            Check(eligible,"The production player rotation can select "+expected);
            lobby.StartOrCancel();
            Check(lobby.GamePhase==RoomGamePhase.LoadingGame,"Local GO enters loading without a countdown");
            Check(lobby.ProfileId==expected,"GO selects "+expected);
            int size=lobby.MaximumPopulation;
            Check(size==(survival?25:32),"The selected profile fills the intended population");
            deadline=Time.realtimeSinceStartup+110;
            CastlePlaySession game=null;
            while(Time.realtimeSinceStartup<deadline)
            {
                game=Object.FindFirstObjectByType<CastlePlaySession>();
                if(game&&game.Modes&&game.Modes.Frame.phase==RoundPhase.Playing)break;
                yield return null;
            }
            Check(game&&game.Modes&&game.Modes.Frame.phase==RoundPhase.Playing,"The Play lobby launches an actual match");
            Check("play:"+MatchChoices.ModeId+"/"+MatchChoices.MapId==expected,"The live match uses the selected map and mode");
            Check(game.Modes.Frame.players.Count(player=>player.alive)==size,"The match waits for its full real actor cohort");
            if(!survival)
            {
                Check(game.Modes.Frame.teams.Length==4,"Team PvP uses four teams");
                var rules=game.Modes.Frame.rules;
                Check(rules.disasterMinInterval==30&&rules.disasterMaxInterval==30&&rules.disasterLateInterval==30,
                    "Team PvP keeps a thirty-second disaster cadence");
            }
            if(size==25)
            {
                Check(game.Modes.Frame.rules.healthEnabled,"Disaster Survival always enables health");
                Check(!game.Modes.Frame.pickups.Any(p=>p.kind>=EquipmentKind.Blaster&&p.kind<=EquipmentKind.Dagger),
                    "Disaster Survival has no opening weapon pickups");
                if (!game.IsVR) yield return CheckDesktopControls(game);
                var matchArt=Object.FindObjectsByType<CandyEnvironment>(FindObjectsSortMode.None)
                    .Single(art=>art.gameObject.scene==game.gameObject.scene);
                var matchOcean = matchArt.waterRenderer;
                float waterY = matchOcean.transform.position.y;
                bool oceanEnabled = matchOcean.enabled;
                bool oceanForcedOff = matchOcean.forceRenderingOff;
                bool oceanActive = matchOcean.gameObject.activeInHierarchy;
                if (MatchChoices.MapId == "workshop-under-the-tree")
                    Check(!oceanEnabled, "The indoor Workshop keeps its default ocean disabled");
                var health=game.Player.gameObject.GetComponent<IDamageable>();
                float before=health.Health;
                health.Damage(5,null);
                Check(health.Health<before,"Survival applies damage to the live player");
                health.Eliminate(null);
                deadline=Time.realtimeSinceStartup+18;
                while(!game.VisitingLobby&&Time.realtimeSinceStartup<deadline)yield return null;
                Check(game.VisitingLobby&&lobby.ActiveCamera.enabled&&!lobby.CanStart,"An eliminated player watches from the retained lobby");
                Check(lobby.GetComponentsInChildren<Renderer>().Any(r=>r.enabled&&r.name=="Marina ocean"),
                    "Retained Marina ocean is visible during the elimination visit");
                Check(Mathf.Abs(matchOcean.transform.position.y - waterY) < .01f,
                    "The match keeps its waterline during the spectator visit");
                Check(matchOcean.enabled == oceanEnabled && matchOcean.forceRenderingOff == oceanForcedOff &&
                    matchOcean.gameObject.activeInHierarchy == oceanActive,
                    "The spectator visit preserves the map's authored ocean visibility");
                var marina = lobby.GetComponent<MarinaScreen>();
                Check(marina && marina.Visible, "The actual Marina spectator terminal stays visible");
                bool HasLivePortrait() => marina.GetComponentsInChildren<RawImage>().Any(image =>
                    image.isActiveAndEnabled && image.name == "Live match art" && image.texture &&
                    image.texture.name == "Head portrait");
                deadline = Time.realtimeSinceStartup + 6;
                while (!HasLivePortrait() && Time.realtimeSinceStartup < deadline) yield return null;
                Check(HasLivePortrait(), "The live terminal displays a rendered player headshot");

                var wall = lobby.GetComponentInChildren<LobbySpectatorTVWall>();
                if (wall)
                {
                    deadline = Time.realtimeSinceStartup + 6;
                    while (wall.AssignedChannels == 0 && Time.realtimeSinceStartup < deadline) yield return null;
                    Check(wall.AssignedChannels > 0, "The optional retro wall receives a live channel");
                    var first = wall.GetComponentsInChildren<RawImage>().First(image => image.name == "Channel 1");
                    var screen = first.rectTransform;
                    Check(wall.TryPoint(new Ray(screen.position - screen.forward, screen.forward), 2,
                        out int channel, out _) && channel == 0,
                        "The television ray selects the first occupied screen");
                    Check(wall.OpenFullScreen(channel) && wall.FullScreen, "The selected channel opens full screen");
                    wall.CloseFullScreen();
                }
                else File.AppendAllText(Report, "INFO Retro spectator TV wall is disabled; the active spectator terminal was checked.\n");
            }
            if(verifyReturn)yield return CheckOfficialLobbyReturn(lobby,officialMarina,game);
        }
        static IEnumerator CheckOfficialLobbyReturn(IslandLobby lobby,MayhemMarina marina,CastlePlaySession game)
        {
            Check(game.Player!=null&&NetworkActors.Alive(game.Player)&&Services.World.Blocks.Count>0,
                "The match has a live player and physical map");
            Check(!lobby.Player.gameObject.activeInHierarchy,"The Marina player is parked during the match");
            game.Modes.ReturnToLobby();
            float deadline=Time.realtimeSinceStartup+35;
            while((!ReferenceEquals(Services.Session,lobby)||!lobby.Player.gameObject.activeInHierarchy)&&
                Time.realtimeSinceStartup<deadline)yield return null;
            Check(ReferenceEquals(Services.Session,lobby)&&lobby.GetComponent<MayhemMarina>()==marina&&marina.Built,
                "Host return restores the same official Marina");
            Check(lobby.Player.gameObject.activeInHierarchy&&
                Vector3.Distance(lobby.Player.transform.position,lobby.SafeSpawnPoint())<2,
                "Return places the active player at the supported Marina spawn");
        }
        static IEnumerator RunArcadeScene()
        {
            Application.runInBackground=true;
            float until=Time.realtimeSinceStartup+45;
            while((!IslandLobby.Current||!IslandLobby.Current.GetComponent<MarinaScreen>())&&
                Time.realtimeSinceStartup<until)yield return null;
            var lobby=IslandLobby.Current;
            Check(lobby&&lobby.View()&&lobby.GetComponent<MayhemMarina>(),"Actual Mayhem Marina loaded");
            var screen=lobby.GetComponent<MarinaScreen>();
            var view=lobby.View();
            Check(screen&&screen.Visible,"Candy arcade screens are visible");
            var faces=lobby.GetComponentsInChildren<RectTransform>();
            var join=faces.Single(face=>face.name=="Lavender Join display");
            var host=faces.Single(face=>face.name=="Mint Host display");
            Check(join.parent==host.parent&&join.localPosition.x<0&&host.localPosition.x>0,
                "Join and Host physically flank the central screen");
            var detailFaces=lobby.GetComponentsInChildren<RectTransform>(true);
            var joinDetail=detailFaces.Single(face=>face.name=="JOIN");
            var hostDetail=detailFaces.Single(face=>face.name=="HOST");
            Check(Vector3.Distance(join.position,joinDetail.position)<.01f&&
                Vector3.Distance(host.position,hostDetail.position)<.01f,
                "Full room flows are mounted on their own cabinet glass");
            Check(faces.Count(face=>face.name=="Live destination image")==2,"The center has exactly two illustrated selections");
            var start = faces.Single(face => face.name == "marina-play");
            var round = faces.Single(face => face.name == "marina-experience");
            Check(start.anchoredPosition.y + start.rect.yMin > round.anchoredPosition.y + round.rect.yMax,
                "Start Match and Round Info hit areas do not overlap");
            var pickTarget = typeof(MarinaScreen).GetMethod("PickTarget",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var roundUpperEdge = round.TransformPoint(new Vector3(0, round.rect.yMax - 1, 0));
            var target = pickTarget.Invoke(screen, new object[] { new Ray(roundUpperEdge - round.forward, round.forward), 2f });
            Check((string)target?.GetType().GetField("id").GetValue(target) == "marina-experience" && !lobby.StartPending,
                "A ray at the top of Round Info selects its own control and cannot start a match");
            var focus=faces.Single(face=>face.name=="marina-maps");
            var caption=focus.GetComponentsInChildren<UnityEngine.UI.Text>(true).Single(label=>label.text=="MAP");
            Color captionColor=caption.color;
            var hitCenter=focus.TransformPoint(Vector3.zero);
            var cardTarget=pickTarget.Invoke(screen,new object[]{new Ray(hitCenter-focus.forward,focus.forward),2f});
            typeof(MarinaScreen).GetMethod("PaintTarget",System.Reflection.BindingFlags.Static|
                System.Reflection.BindingFlags.NonPublic).Invoke(null,new[]{cardTarget,(object)true,(object)true});
            Check(caption.color==captionColor,"Hover preserves the caption ink on its own dark panel");
            var preview=focus.GetComponentsInChildren<UnityEngine.UI.RawImage>(true).Single();
            var missing=focus.GetComponentsInChildren<UnityEngine.UI.Text>(true).Single(label=>label.text=="Preview unavailable");
            var fit=typeof(MarinaScreen).GetMethod("FitPreview",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            var art=preview.texture;
            preview.texture=null;
            fit.Invoke(null,new object[]{preview,missing});
            Check(!preview.enabled&&missing.gameObject.activeSelf,"Missing card art shows a readable fallback, not a white image");
            preview.texture=art;
            fit.Invoke(null,new object[]{preview,missing});
            var panel=(RectTransform)typeof(MarinaScreen).GetField("focusPanel",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(screen);
            var note=panel.GetComponentInChildren<UnityEngine.UI.Image>(true).rectTransform;
            var noteBottom=note.parent.localPosition.y+note.localPosition.y+note.rect.yMin;
            Check(noteBottom>start.localPosition.y+start.rect.yMax,"Hover text has its own space above Start Match");
            Check(!lobby.GetComponentsInChildren<Transform>(true).Any(t=>t.name.ToLowerInvariant().Contains("projector")),
                "The floating beachside projector is gone (Q38)");
            var cinema=lobby.GetComponentsInChildren<UnityEngine.UI.RawImage>(true)
                .Single(image=>image.texture&&image.texture.name=="Marina projection vignette");
            Check(cinema.gameObject.activeInHierarchy,"Projected backdrop is visible on the default match screen");
            var floor=lobby.GetComponentsInChildren<MeshCollider>().Single(c=>c.sharedMesh==lobby.GetComponent<MayhemMarina>().WalkableMesh);
            foreach(float x in new[]{-5.15f,5.15f})
                Check(!floor.Raycast(new Ray(lobby.transform.TransformPoint(new Vector3(x,2.20f,9.05f)),lobby.transform.forward),out _,1.35f),
                    "Side kiosk approach is clear at x="+x);
            for(int x=-10;x<=-5;x++)
                Check(floor.Raycast(new Ray(lobby.transform.TransformPoint(new Vector3(x,4.5f,8f)),Vector3.down),out _,5),
                    "Wardrobe route has floor support at x="+x);
            var television=lobby.GetComponentInChildren<LobbySpectatorTVWall>();
            var televisionBlocker=lobby.GetComponentsInChildren<BoxCollider>()
                .Single(blocker=>blocker.name=="Island blocker · "+television.name);
            Check(Vector3.Distance(televisionBlocker.transform.position,television.transform.position)<.001f,
                "The television has one solid blocker at its visible location");
            Physics.SyncTransforms();
            var approach=lobby.transform.TransformPoint(new Vector3(0,3.51f,3.40f));
            var toHost=host.position-approach;
            Check(!televisionBlocker.Raycast(new Ray(approach,toHost.normalized),out _,toHost.magnitude),
                "The spectator televisions leave the Host cabinet visible from the pavilion approach");
            captureOrigin=lobby.transform.position;
            lobby.Player.Place(lobby.transform.TransformPoint(new Vector3(-3.8f,1.87f,5.4f)),Quaternion.identity);
            yield return Wait(3);
            lobby.SurvivorBots?.Clear();
            if(!Environment.GetCommandLineArgs().Contains("-skipMarinaCapture"))
            {
                Capture(new Vector3(0,3.51f,3.40f),new Vector3(0,3.95f,10.7f),52,"Marina-Candy-Arcade.png");
                Capture(new Vector3(0,3.76f,6.12f),new Vector3(0,3.94f,10.97f),43,"Marina-Candy-Arcade-Screen.png");
            }
            // The hidden batch has no OS focus. Exercise the command routes with simulated focus.
            lobby.SendMessage("OnApplicationFocus",true);
            lobby.SetMenu(false);
            screen.SendMessage("OnApplicationFocus",true);
            view.SendMessage("OnApplicationFocus",true);
            foreach(var id in new[]{"marina-modes","marina-maps","marina-join","marina-host","marina-nearby","marina-settings"})
            {
                yield return null;
                yield return null;
                Check(screen.Invoke(id),id+" opens the existing control flow");
                Check(!screen.Invoke("marina-play")&&!lobby.StartPending,
                    id+" cannot pass the same input through to Start Match");
                yield return null;
                if(id=="marina-join")
                {
                    Check(lobby.CodeFocused&&view.GiantKeyboard.gameObject.activeSelf,"Room code opens the private keyboard");
                    var keyboard = view.GiantKeyboard;
                    var grabBar = keyboard.Find("Keyboard grab bar");
                    Check(grabBar && Vector3.Distance(keyboard.position, lobby.Player.ViewCamera.transform.position) < 1.25f,
                        "The private keyboard floats in front of the player with a grab bar");
                    Vector3 originalPosition = keyboard.position;
                    var grabRay = new Ray(grabBar.position - grabBar.forward * .3f, grabBar.forward);
                    view.Point(grabRay, true, true);
                    view.Point(new Ray(grabRay.origin + grabBar.right * .18f, grabRay.direction), false, true);
                    view.Point(grabRay, false);
                    Check(Vector3.Distance(keyboard.position, originalPosition) > .08f, "Dragging the grab bar moves the keyboard");
                    var originalCode=lobby.EnteredCode;
                    try
                    {
                        lobby.EnteredCode="ABC234";
                        var close=view.GiantKeyboard.Find("keyboard-close");
                        Check(close&&close.gameObject.activeInHierarchy,"The keyboard shows a close control");
                        view.Point(new Ray(close.position-close.forward*.25f,close.forward),true);
                        Check(!lobby.CodeFocused&&!view.GiantKeyboard.gameObject.activeSelf&&
                            lobby.EnteredCode=="ABC234"&&joinDetail.gameObject.activeSelf&&screen.Visible,
                            "Closing the keyboard preserves the code, Join and the map/mode screen");
                        Check(!lobby.MenuOpen && !lobby.Player.InputSuspended,
                            "Closing the room-code keyboard releases the movement lock it opened");
                    }
                    finally { lobby.EnteredCode=originalCode; }
                    yield return null;
                    Check(screen.Invoke("marina-maps"),"Map selection remains usable while Join is open");
                    yield return null;
                    Check(joinDetail.gameObject.activeSelf&&!screen.Visible,
                        "The map picker replaces only the center face");
                    Check(view.InvokeChoice("marina-close")&&joinDetail.gameObject.activeSelf&&screen.Visible,
                        "Closing the map picker preserves the open Join screen");
                    yield return null;
                }
                if(id=="marina-host")
                    Check(hostDetail.gameObject.activeSelf&&!joinDetail.gameObject.activeSelf&&screen.Visible,
                        "Host opens on its cabinet while the center face remains active");
                if(id=="marina-nearby")
                    Check(joinDetail.gameObject.activeSelf&&screen.Visible,"Nearby results stay on Join");
                if(id=="marina-maps")
                {
                    yield return null;
                    Check(view.GetComponentsInChildren<UnityEngine.UI.RawImage>().Any(image=>
                        image.name=="Map card thumbnail"&&image.enabled&&image.texture),
                        "The categorized map list shows thumbnails on the map cards");
                    var previewChoice=typeof(IslandLobbyView).GetMethod("PreviewMapChoice",
                        System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                    var pickerOption=typeof(IslandLobbyView).GetMethod("PickerOption",
                        System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                    var different=Enumerable.Range(0,10).Select(slot=>(slot,option:(LobbyOption)pickerOption.Invoke(view,new object[]{slot})))
                        .FirstOrDefault(row=>row.option!=null&&row.option.id!=lobby.SelectedMapId);
                    if(different.option!=null)
                    {
                        string selected=lobby.SelectedMapId;
                        var shown=view.GetComponentsInChildren<UnityEngine.UI.Text>(true).Single(label=>label.name=="Previewed map name");
                        previewChoice.Invoke(view,new object[]{"picker-"+different.slot});
                        Check(shown.text==different.option.title&&lobby.SelectedMapId==selected,"Map hover previews without selecting");
                        previewChoice.Invoke(view,new object[]{null});
                        Check(shown.text!=different.option.title&&lobby.SelectedMapId==selected,"Moving off the map restores the selected preview");
                    }
                }
                Check(view.InvokeChoice(ArcadeBack(id)),id+" returns to its arcade face");
            }
            yield return null;
            Check(screen.Invoke("marina-modes"),"Mode picker opens from the starting layout");
            yield return null;
            Check(Enumerable.Range(0,8).Any(slot=>view.InvokeChoice("mode-card-"+slot)),
                "A selectable mode can be committed");
            Check(screen.Visible,"Selecting a mode restores the original map and mode cards");
            yield return null;
            Check(screen.Invoke("marina-maps"),"Map picker opens only when requested");
            yield return null;
            Check(view.InvokeChoice("setup-back")&&screen.Visible,"Picker Back restores the same starting layout");
            yield return null;
            Check(screen.Invoke("marina-style")&&view.WardrobeOpen,"Style opens the wardrobe");
            var appearance=lobby.Player.gameObject.GetComponent<IAvatarAppearance>();
            var original=appearance.Appearance;
            try
            {
                appearance.ApplyAppearance(new AvatarAppearance
                {
                    accessories=AvatarAccessory.TopHat|AvatarAccessory.DevilHorns,
                    hair=AvatarHair.Bob
                });
                var toggle=typeof(IslandLobbyView).GetMethod("ToggleWardrobeAccessory",
                    System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
                var changed=(AvatarAppearance)toggle.Invoke(null,new object[]{appearance.Appearance,AvatarAccessory.CowboyHat});
                Check((changed.accessories&AvatarAccessory.TopHat)==0&&(changed.accessories&AvatarAccessory.CowboyHat)!=0&&
                    (changed.accessories&AvatarAccessory.DevilHorns)!=0&&changed.hair==AvatarHair.Bob,
                    "A new hat replaces the old hat and keeps compatible horns and hair");
            }
            finally { appearance.ApplyAppearance(original);view.SetWardrobeOpen(false); }
            if (Environment.GetCommandLineArgs().Contains("-marinaGameSmoke"))
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene("Game");
                yield return RunSoloScene();
            }
        }
        static IEnumerator RunRecoveryScene()
        {
            Application.runInBackground=true;
            float until=Time.realtimeSinceStartup+45;
            while (!IslandLobby.Current&&Time.realtimeSinceStartup<until) yield return null;
            var lobby=IslandLobby.Current;
            Check(lobby&&lobby.GetComponent<MayhemMarina>()&&NetworkActors.Alive(lobby.Player),"Actual Marina lobby and survivor loaded");
            yield return Wait(.5f);
            lobby.SetMenu(false);
            var animals=lobby.GetComponentsInChildren<DeadlyJenga.Wildlife.IslandAnimal>().ToArray();
            Check(MarinaResidentRoster(lobby.GetComponent<IWildlifeControls>(), animals.Select(a => a.Species)),
                "Default wildlife is present exactly once after retaining the lobby");
            Check(animals.All(animal=>animal.DistanceTravelled<10),"Wildlife movement does not count the lobby relocation");
            File.AppendAllText(Report,$"INPUT initial focus={Application.isFocused} suspended={lobby.Player.InputSuspended} setup={lobby.SetupHint}\n");
            if(Application.isFocused)Check(!lobby.Player.InputSuspended,"Focused Marina input available");
            CheckRiderStrands();
            var oldPlayer=lobby.Player;
            var ocean=lobby.GetComponentsInChildren<Renderer>(true).Single(r=>r.name=="Marina ocean");
            var water=lobby.transform.TransformPoint(new Vector3(-14,0,-37));
            water.y=lobby.WaterHeight(water)-.06f;
            lobby.Player.Place(water,Quaternion.identity);
            // Open ocean now drowns (Q43) and respawns on land; it no longer snaps back at once.
            float back=Time.realtimeSinceStartup+6;
            yield return Wait(.5f);
            while(Time.realtimeSinceStartup<back&&(lobby.Player.transform.position.y<=lobby.WaterHeight(lobby.Player.transform.position)||
                lobby.Player.gameObject.GetComponent<IDamageable>().Health<=0))yield return null;
            yield return Wait(.3f);
            var recovered=lobby.Player.transform.position;
            Check(recovered.y>lobby.WaterHeight(recovered)+.05f&&lobby.Player.gameObject.GetComponent<IDamageable>().Health>0,
                "Falling into the open ocean drowns and returns the survivor alive on dry land");
            if(Application.isFocused)Check(!lobby.Player.InputSuspended,"Ocean recovery keeps focused movement available");
            lobby.Player.Place(lobby.transform.TransformPoint(new Vector3(17,.47f,-8)),Quaternion.identity);
            yield return Wait(.4f);
            var pool=lobby.transform.InverseTransformPoint(lobby.Player.transform.position);
            Check(Vector2.Distance(new Vector2(pool.x,pool.z),new Vector2(17,-8))<1.2f,"Practice basin stays playable");

            MatchSetup.FromLobby=true;MatchSetup.StartLocalSession=false;
            MatchSetup.MapId="castle";MatchSetup.ModeId="demo";MatchSetup.BotTarget=0;MatchSetup.HandCount=0;
            yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(ProjectPath.Find("Game.unity"));
            yield return Wait(.5f);
            Check(lobby.MatchResident&&!oldPlayer.gameObject.activeInHierarchy&&Services.Session is CastlePlaySession,
                "Real match scene parks the persistent lobby body");
            Check(!ocean.gameObject.activeInHierarchy,"Parked Marina ocean does not render in the match");
            Check(animals.All(animal=>animal&&!animal.gameObject.activeInHierarchy),"Retained wildlife sleeps while the match is active");
            Check(lobby.Room.ReturnMatchToLobby(),"Solo room accepts return to the lobby");
            until=Time.realtimeSinceStartup+45;
            while (IslandLobby.Current!=lobby&&Time.realtimeSinceStartup<until) yield return null;
            Check(IslandLobby.Current==lobby,"Return reloads the retained Marina through the room");
            yield return Wait(.5f);
            Check(ReferenceEquals(oldPlayer,lobby.Player)&&oldPlayer.gameObject.activeInHierarchy&&oldPlayer.ViewCamera.enabled,
                "Retained survivor and camera are active after return");
            Check(ocean.gameObject.activeInHierarchy&&RenderSettings.skybox,"Marina ocean and sky are restored");
            Check(animals.All(animal=>animal&&animal.gameObject.activeInHierarchy)&&lobby.GetComponent<IWildlifeControls>().Count==animals.Length,
                "The same wildlife resumes without duplicate animals");
            File.AppendAllText(Report,$"INPUT returned focus={Application.isFocused} suspended={lobby.Player.InputSuspended} setup={lobby.SetupHint}\n");
            if(!Application.isFocused&&lobby.Player.InputSuspended)yield break;
            Check(!lobby.MenuOpen&&!lobby.Player.InputSuspended,"Returned survivor is ready for movement");
            var motor=lobby.Survivor();
            var start=motor.transform.position;
            motor.externallyDriven=true;motor.InputDriver=new MarinaWalkDriver{target=start+lobby.transform.right*1.1f};
            yield return Wait(1);
            motor.InputDriver=null;motor.externallyDriven=false;
            Check(Vector3.ProjectOnPlane(motor.transform.position-start,Vector3.up).magnitude>.45f,
                "The real survivor motor accepts movement after the match return");
        }
        static void CheckRiderStrands()
        {
            var shader=Resources.Load<Shader>("CandyScenery/CandySummoningColumn");
            Check(shader&&shader.isSupported,"Travel beacon shader is supported");
            var material=new Material(shader);
            var mesh=CandySummoningColumn.CreateMesh();
            var target=new GameObject("Beacon rider fixture");
            target.transform.position=new Vector3(2000,300,2000);
            var effect=new GameObject("Beacon strand render fixture");
            effect.layer=31;
            var column=effect.AddComponent<CandySummoningColumn>();
            column.Initialize(target.transform,mesh,material,0);
            var eye=new GameObject("Beacon eye fixture").AddComponent<Camera>();
            eye.enabled=false;
            eye.cullingMask=1<<31;
            eye.clearFlags=CameraClearFlags.SolidColor;
            eye.backgroundColor=Color.black;
            eye.allowHDR=false;
            eye.GetUniversalAdditionalCameraData().allowXRRendering=false;
            var output=new RenderTexture(96,96,16);
            var pixels=new Texture2D(96,96,TextureFormat.RGB24,false);
            var previous=RenderTexture.active;
            eye.targetTexture=output;
            int LitPixels()
            {
                eye.Render();
                RenderTexture.active=output;
                pixels.ReadPixels(new Rect(0,0,96,96),0,0);
                return pixels.GetPixels32().Count(pixel=>pixel.r>18||pixel.g>18||pixel.b>18);
            }
            try
            {
                eye.transform.position=target.transform.position+new Vector3(.35f,1.6f,0);
                column.Render(.1f,.05f,1);
                int distantReveal=LitPixels();
                typeof(CandySummoningColumn).GetMethod("SetRiderCamera",
                    System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(column,new object[]{eye});
                column.Render(.1f,.05f,1);
                int groundReveal=LitPixels();
                target.transform.position+=Vector3.up*32;
                eye.transform.position+=Vector3.up*32;
                column.Render(.2f,.08f,1);
                int flyingReveal=LitPixels();
                File.AppendAllText(Report,$"BEACON lit pixels exterior={distantReveal} ground={groundReveal} flying={flyingReveal}\n");
                Check(groundReveal>distantReveal+64&&flyingReveal>distantReveal+64,
                    "Early strands render near the rider before lift and at altitude");
            }
            finally
            {
                RenderTexture.active=previous;
                eye.targetTexture=null;
                output.Release();
                Object.Destroy(output);Object.Destroy(pixels);Object.Destroy(eye.gameObject);
                Object.Destroy(effect);Object.Destroy(target);Object.Destroy(mesh);Object.Destroy(material);
            }
        }
        static IEnumerator RunLayoutScene()
        {
            Application.runInBackground=true;AudioListener.volume=0;
            float until=Time.realtimeSinceStartup+45;HomeSession home;
            while(!(home=Object.FindFirstObjectByType<HomeSession>())&&Time.realtimeSinceStartup<until)yield return null;
            Check(home,"Home scene loaded");home.RandomLobby();until=Time.realtimeSinceStartup+45;IslandLobby lobby;
            while(!(lobby=Object.FindFirstObjectByType<IslandLobby>())&&Time.realtimeSinceStartup<until)yield return null;
            Check(lobby&&lobby.View(),"Lobby and existing control view loaded");yield return Wait(2);
            bool legacy=SessionState.GetBool(Key+"Legacy",false);var view=lobby.View();
            Check(legacy?Mathf.Approximately(lobby.Radius,9):Mathf.Approximately(lobby.Radius,37),"Correct layout bounds selected");
            Check(legacy?!lobby.GetComponent<MayhemMarina>():lobby.GetComponent<MayhemMarina>().Built,"Correct layout art selected");
            Check(NetworkActors.Alive(lobby.Player),"Local survivor alive");Physics.SyncTransforms();
            Check(Physics.Raycast(lobby.SafeSpawnPoint()+Vector3.up*2,Vector3.down,5,~(1<<Layers.Survivor),QueryTriggerInteraction.Ignore),"Selected lobby safe spawn has solid support");
            if (SessionState.GetBool(Key + "PartyFleet", false))
            {
                SessionState.SetBool(Key + "PartyFleet", false);
                var fleet = lobby.GetComponentInChildren<MarinaCruiseShips>(true);
                Check(fleet && fleet.transform.childCount == 3, "Actual Marina builds all three liners");
                var decks = fleet.GetComponentsInChildren<MeshRenderer>(true)
                    .Where(r => r.name == "Animated party deck").ToArray();
                Check(decks.Length == 3, "One party renderer per liner");
                var paint = decks.First().sharedMaterial;
                Check(paint && paint.shader.isSupported && !ShaderUtil.ShaderHasError(paint.shader)
                    && paint.mainTexture && paint.mainTexture.width == 1024 && paint.mainTexture.height == 2048,
                    "Atlas imports at full size and the party shader is supported without import errors");
                foreach (var deck in decks)
                    Check(deck.sharedMaterial == paint && deck.GetComponent<MeshFilter>().sharedMesh.vertexCount == 92
                        && !deck.GetComponent<Collider>(), "Shared paint and 23 scenery quads on " + deck.transform.parent.name);
                if (SessionState.GetBool(Key + "LobbyCloseout", false))
                {
                    SessionState.SetBool(Key + "LobbyCloseout", false);
                    yield return CheckLobbyTablet(lobby);
                    yield return CheckStorefrontView(lobby);
                    yield return CheckTerminalLayout(lobby, view);
                }
                yield break;
            }
            if (SessionState.GetBool(Key + "Podiums", false))
            {
                SessionState.SetBool(Key + "Podiums", false);
                yield return CheckPodiums(lobby);
                yield break;
            }
            if (SessionState.GetBool(Key + "WildlifeDistribution", false))
            {
                SessionState.SetBool(Key + "WildlifeDistribution", false);
                if (SessionState.GetBool(Key + "WildlifeRoaming", false))
                {
                    SessionState.SetBool(Key + "WildlifeRoaming", false);
                    yield return CheckWildlifeRoaming(lobby);
                }
                else CheckWildlifeDistribution(lobby);
                yield break;
            }
            if (SessionState.GetBool(Key + "LobbyHorizon", false))
            {
                SessionState.SetBool(Key + "LobbyHorizon", false);
                yield return CheckLobbyHorizon(lobby);
                yield break;
            }
            if (SessionState.GetBool(Key + "LobbySurfaceCleanup", false))
            {
                SessionState.SetBool(Key + "LobbySurfaceCleanup", false);
                yield return CheckLobbySurfaceCleanup(lobby);
                yield break;
            }
            if (SessionState.GetBool(Key + "LobbyLayoutQ49", false))
            {
                SessionState.SetBool(Key + "LobbyLayoutQ49", false);
                yield return CheckLobbyLayout(lobby);
                yield break;
            }
            if (SessionState.GetBool(Key + "MarinaPhysics", false))
            {
                SessionState.SetBool(Key + "MarinaPhysics", false);
                yield return CheckMarinaPhysics(lobby);
                yield break;
            }
            if (SessionState.GetBool(Key + "TerminalSize", false))
            {
                SessionState.SetBool(Key + "TerminalSize", false);
                yield return CheckTerminalSize(lobby);
                yield break;
            }
            if (SessionState.GetBool(Key + "MarinaDockWildlife", false))
            {
                SessionState.SetBool(Key + "MarinaDockWildlife", false);
                yield return CheckMarinaDockWildlife(lobby);
                yield break;
            }
            if (SessionState.GetBool(Key + "DockActivities", false))
            {
                SessionState.SetBool(Key + "DockActivities", false);
                CheckWildlifeDistribution(lobby);
                yield return CheckDockActivities(lobby);
                yield break;
            }
            if (SessionState.GetBool(Key + "MariachiAudio", false))
            {
                SessionState.SetBool(Key + "MariachiAudio", false);
                yield return CheckMariachiAudio(lobby);
                yield break;
            }
            if (SessionState.GetBool(Key + "ResidentReview", false))
            {
                SessionState.SetBool(Key + "ResidentReview", false);
                yield return CheckResidentReview(lobby);
                yield break;
            }
            if (SessionState.GetBool(Key + "VacuumUniformReview", false))
            {
                SessionState.SetBool(Key + "VacuumUniformReview", false);
                yield return CheckVacuumUniform(lobby);
                yield break;
            }
            if (SessionState.GetBool(Key + "CastWildlife", false))
            {
                SessionState.SetBool(Key + "CastWildlife", false);
                yield return CheckCastWildlife(lobby);
                yield break;
            }
            if(legacy)
            {
                Check(lobby.GetComponents<CandyLobbyResort>().Any(x=>x.enabled),"Previous candy resort preserved and active");
                foreach(string name in new[]{"JOIN","HOST","MAP + MODE"})
                    Check(view.transform.Find(name)&&view.transform.Find(name).gameObject.activeInHierarchy,name+" previous terminal present");
                lobby.Player.Place(view.WardrobePosition+Vector3.up*.04f,Quaternion.identity);view.SetWardrobeOpen(true);yield return Wait(.2f);
                Check(view.WardrobeOpen,"Backup wardrobe opens");view.SetWardrobeOpen(false);
                Check(!lobby.GetComponentInChildren<DeadlyJenga.World.Maps.MarinaPracticePool>(),"Backup has no Marina practice overlay");
            }
            else
            {
                var screen=lobby.GetComponent<MarinaScreen>();Check(screen&&screen.Visible,"Marina facade active by default");
                if(Application.isFocused)
                    foreach(string id in new[]{"marina-modes","marina-maps","marina-host","marina-join","marina-settings"})
                    {
                        yield return null;
                        Check(screen.Invoke(id),id+" opens");
                        yield return null;
                        Check(view.InvokeChoice(ArcadeBack(id)),id+" closes");
                        yield return null;
                    }
                else File.AppendAllText(Report,"SKIP Terminal input requires a focused Game View. Facade presence verified.\n");
                var marina=lobby.GetComponent<MayhemMarina>();
                var ocean = marina.GetComponentsInChildren<MeshRenderer>().Single(renderer => renderer.name == "Marina ocean");
                Check(ocean.sharedMaterial != view.Environment.profile.water &&
                    ocean.sharedMaterial.shader == view.Environment.profile.water.shader && ocean.sharedMaterial.shader.name == "Candy Tropical/Ocean",
                    "Marina uses the gameplay ocean material and shader");
                Check(!view.Environment.waterRenderer.gameObject.activeInHierarchy, "Only the Marina ocean renders in the lobby");
                var properties = new MaterialPropertyBlock();
                ocean.GetPropertyBlock(properties);
                Check(Mathf.Approximately(properties.GetFloat("_WaterHeight"), ocean.transform.position.y) &&
                    Mathf.Approximately(properties.GetFloat("_WaveHeight"), view.Environment.profile.waveHeight),
                    "Ocean waves use gameplay tuning at the Marina waterline");
                var zoneLights = marina.GetComponentsInChildren<Light>().Where(light => light.type == LightType.Point).ToArray();
                Check(zoneLights.Length == 7 && zoneLights.All(light => light.shadows == LightShadows.None),
                    "Seven local lighting accents use no additional shadow maps");
                var signage = marina.GetComponentsInChildren<TextMesh>().Where(label => label.name.StartsWith("Marina lettering", StringComparison.Ordinal)).ToArray();
                Check(signage.Length >= 8 && signage.All(label => label.GetComponent<MeshRenderer>().sharedMaterial.shader.name == "DeadlyJenga/Village Lettering"),
                    "Every wayfinding sign uses depth-tested text");
                yield return CheckTerminalLayout(lobby, view);
                captureOrigin=lobby.transform.position;
                Check(marina.RenderTriangles>0&&marina.CollisionTriangles>1000,"Actual rendered Marina and walkable geometry present");
                Check(!Physics.Raycast(lobby.transform.TransformPoint(new Vector3(2,2,-8)),Vector3.down,3,
                    (1<<Layers.Surface)|1,QueryTriggerInteraction.Ignore),"The central inlet has no hidden walking surface");
                yield return Wait(3);
                Check(!lobby.GetComponentsInChildren<Canvas>().Any(canvas=>canvas.enabled&&canvas.name.EndsWith(" / readable back",StringComparison.Ordinal)),
                    "Hidden legacy terminals leave no visible rear canvases over the marina");
                Capture(new Vector3(-26,19,-30),new Vector3(0,2,5),66,"Marina-Ocean-Lighting-Overview.png");
                Capture(new Vector3(-10.0f,2.56f,-8.35f),new Vector3(0,3.85f,11.1f),65,"Marina-Ocean-Lighting-Arrival.png");
                Capture(new Vector3(15.6f,2.35f,-.4f),new Vector3(17,1.1f,-8),68,"Marina-Ocean-Lighting-Practice.png");
                lobby.enabled=false; // Stop population refill during the isolated motor routes.
                if(Services.Session?.SurvivorBots!=null)
                {
                    Services.Session.SurvivorBots.AutoFill=false;
                    Services.Session.SurvivorBots.Running=false;
                    Services.Session.SurvivorBots.Clear();
                }
                yield return Walk(lobby,new[]{new Vector3(-10,1.35f,-8),new Vector3(-6.9f,1.34f,-5.1f),
                    new Vector3(-3,1.31f,3.15f),new Vector3(0,1.31f,3.5f),new Vector3(0,1.9f,6.3f)},"arrival to Play");
                yield return Walk(lobby,new[]{new Vector3(-6.9f,1.31f,3.15f),new Vector3(-13,1.31f,3.15f),
                    new Vector3(-13,1.31f,6.6f)},"promenade to Style");
                yield return Walk(lobby, new[] { new Vector3(-10, 1.35f, -8), new Vector3(-5.65f, 1.35f, -8.45f),
                    marina.Anchor("Beacon Walk").localPosition + Vector3.up * .025f,
                    new Vector3(11.5f, 1.32f, 1.95f), new Vector3(12.9f, 1.31f, 3.15f) }, "Beacon Walk from arrival to the waterfront lounge");
                yield return Walk(lobby,new[]{new Vector3(6.9f,1.31f,3.15f),new Vector3(15,1.31f,3.15f),
                    new Vector3(15,1.31f,2.6f),new Vector3(17,1.12f,-2.86f),new Vector3(17,.4f,-6.55f)},"promenade to practice basin",.29f);
                yield return Walk(lobby,new[]{new Vector3(8.2f,1.31f,9.25f),new Vector3(8.2f,4.07f,17.95f),
                    new Vector3(3.3f,4.18f,17.95f),new Vector3(-8.7f,4.18f,17.95f)},"east ramp and upper terrace link");
                yield return Walk(lobby,new[]{new Vector3(-21,1.31f,2.6f),new Vector3(-21,4.18f,17.9f),
                    new Vector3(-17.8f,4.18f,17.9f)},"west ramp and lookout");
                lobby.enabled=true;
            }
        }
        static IEnumerator CheckStorefrontView(IslandLobby lobby)
        {
            var player = lobby.Player;
            var camera = player.ViewCamera;
            var oldTarget = camera.targetTexture;
            var position = player.transform.position;
            var rotation = player.transform.rotation;
            var rt = new RenderTexture(960, 600, 24);
            var pixels = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            try
            {
                var eye = lobby.transform.TransformPoint(new Vector3(2.35f, 3.51f, 6.1f));
                var target = lobby.transform.TransformPoint(new Vector3(7.95f, 3.51f, 3.8f));
                var facing = Quaternion.LookRotation(target - eye);
                player.Place(eye - Vector3.up * (camera.transform.position.y - position.y), facing);
                camera.targetTexture = rt;
                for (int i = 0; i < 8; i++) yield return null;
                camera.Render();
                var oldActive = RenderTexture.active;
                try
                {
                    RenderTexture.active = rt;
                    pixels.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    pixels.Apply();
                }
                finally { RenderTexture.active = oldActive; }
                File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(Report), "Marina-player-storefront.png"), pixels.EncodeToPNG());
                var colors = pixels.GetPixels32();
                int dark = colors.Count(c => c.r < 3 && c.g < 3 && c.b < 3);
                float fraction = (float)dark / colors.Length;
                bool visible = fraction < .15f;
                File.AppendAllText(Report, (visible ? "PASS " : "FAIL ") + $"Player storefront shadow detail ({fraction:P1} near black at {camera.transform.position})\n");
                if (!visible) failed = true;
            }
            finally
            {
                camera.targetTexture = oldTarget;
                player.Place(position, rotation);
                rt.Release();
                Object.Destroy(rt);
                Object.Destroy(pixels);
            }
        }

        static IEnumerator CheckLobbyTablet(IslandLobby lobby)
        {
            bool wasOpen = lobby.MenuOpen;
            try
            {
                var driver = lobby.GetComponent<SessionPresentation>();
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(SessionPresentation).GetMethod("OpenLobbyControls", flags).Invoke(driver, null);
                yield return Wait(.5f);
                var tablet = Object.FindFirstObjectByType<CastleWorldMenu>();
                Check(tablet && tablet.isActiveAndEnabled, "How to Play opens the actual lobby tablet");
                var pictures = tablet.GetComponentsInChildren<RawImage>();
                foreach (var name in new[] { "Keyboard", "Mouse" })
                    Check(pictures.Any(pic => pic.texture && pic.texture.name == name), name + " shown on desktop Controls page");
                foreach (var name in new[] { "Quest-left", "Quest-right" })
                    Check(Resources.Load<Texture2D>("MarinaControlArt/" + name), name + " controller art imports");
                foreach (var name in new[] { "Jump", "Vault", "Climb" })
                {
                    var picture = pictures.First(pic => pic.name == "Tutorial " + name);
                    Check(picture.texture && picture.texture.width == 1024 && picture.uvRect.width == .125f,
                        name + " displays one tutorial frame");
                    var start = picture.uvRect;
                    float until = Time.realtimeSinceStartup + 2f;
                    while (picture.uvRect == start && Time.realtimeSinceStartup < until) yield return null;
                    Check(picture.uvRect != start, name + " advances on the open Controls page");
                }
            }
            finally
            {
                lobby.SetMenu(wasOpen);
            }
        }

        static IEnumerator CheckTerminalLayout(IslandLobby lobby, IslandLobbyView view)
        {
            // Call the page actions directly in a hidden editor. Pointer input is checked separately when focused.
            const System.Reflection.BindingFlags methods = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var open = typeof(IslandLobbyView).GetMethod("OpenMarinaDetail", methods);
            var close = typeof(IslandLobbyView).GetMethod("CloseMarinaDetail", methods);
            var join = view.transform.Find("JOIN");
            var host = view.transform.Find("HOST");
            var setup = view.transform.Find("MAP + MODE");
            var wardrobe = view.transform.Find("Wardrobe");
            var styleEntry = view.transform.Find("Marina wardrobe entry");
            var keyboard = view.GiantKeyboard;
            Check(join && host && setup && wardrobe && styleEntry && keyboard, "All Marina terminals have mounts");
            var finish = view.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Terminal cabinet finishes");
            Check(finish.gameObject.activeInHierarchy && finish.GetComponentsInChildren<MeshRenderer>().Length == 7 &&
                finish.GetComponentsInChildren<Collider>(true).Length == 0 &&
                finish.GetComponentsInChildren<Canvas>(true).Length == 0,
                "Cabinet metalwork is visible and adds no collision or UI hit surfaces");
            var mounts = new[] { join, host, setup, wardrobe, styleEntry };
            var positions = mounts.Select(mount => mount.localPosition).ToArray();
            var rotations = mounts.Select(mount => mount.localRotation).ToArray();
            var scales = mounts.Select(mount => mount.localScale).ToArray();
            bool Anchored() => mounts.Select((mount, i) => mount.localPosition == positions[i] &&
                mount.localRotation == rotations[i] && mount.localScale == scales[i]).All(stable => stable);
            var player = lobby.Player;
            var start = player.transform.position;
            var facing = player.transform.rotation;
            bool originalMenu = lobby.MenuOpen;
            try
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    player.Place(lobby.transform.TransformPoint(new Vector3(side * 2, 1.9f, 6.5f)),
                        lobby.transform.rotation * Quaternion.Euler(0, side * 35, 0));
                    foreach (var page in new[] { "join-code", "host", "modes", "maps", "settings" })
                    {
                        open.Invoke(view, new object[] { page });
                        yield return null;
                        Check(Anchored(), page + " retains its mount when opened from side " + side);
                        close.Invoke(view, null);
                        yield return null;
                    }
                }
                open.Invoke(view, new object[] { "join-code" });
                yield return null;
                Check(join.gameObject.activeInHierarchy, "Join opens at its dedicated cabinet");
                yield return Wait(.15f);
                Check(lobby.CodeFocused && keyboard.gameObject.activeInHierarchy &&
                    Vector3.Distance(keyboard.position, player.ViewCamera.transform.position) < 1.25f,
                    "Code focus floats the keyboard in front of the local player");
                var slots = join.GetComponentsInChildren<RectTransform>(true).Where(rect => rect.name.StartsWith("Room code token ", StringComparison.Ordinal)).ToArray();
                var codeLayout = slots.Select(slot => (slot.anchoredPosition, slot.sizeDelta)).ToArray();
                string originalCode = lobby.EnteredCode;
                try
                {
                    lobby.EnteredCode = "US-ABCDEF";
                    open.Invoke(view, new object[] { "join-code" });
                    yield return Wait(.15f);
                    Check(Anchored() && slots.Length == 6 &&
                        string.Concat(slots.Select(slot => slot.GetComponentInChildren<Text>(true).text)) == "ABCDEF" && slots.Select((slot, i) =>
                        (slot.anchoredPosition, slot.sizeDelta) == codeLayout[i]).All(stable => stable),
                        "Typing a full room code leaves every code slot and terminal fixed");
                }
                finally { lobby.EnteredCode = originalCode; }
                close.Invoke(view, null);
                yield return Wait(.15f);
                Check(!keyboard.gameObject.activeSelf && Anchored(), "Closing the keyboard keeps the terminal mounts still");
                player.Place(view.WardrobePosition + Vector3.up * .04f, lobby.transform.rotation * MayhemMarina.StyleScreenFacing);
                yield return Wait(.15f);
                Check(view.WardrobeOpen && Anchored(), "Entering the boutique opens the wardrobe at its fixed mount");
                view.SetWardrobeOpen(false);
                yield return Wait(.15f);
                Check(!view.WardrobeOpen && styleEntry.gameObject.activeInHierarchy, "Closing the wardrobe leaves its tablet available for another visit");
                var eye = player.ViewCamera.transform.position;
                view.Point(new Ray(eye, (styleEntry.position - eye).normalized), true);
                Check(view.WardrobeOpen && Anchored(), "The fixed boutique entry opens the wardrobe without moving any mount");
            }
            finally { close.Invoke(view, null); player.Place(start, facing); lobby.SetMenu(originalMenu); }
            Check(Anchored() && !join.gameObject.activeSelf, "Closing the detail changes visibility with every mount intact");
        }
        static bool MarinaResidentRoster(IWildlifeControls controls, IEnumerable<string> species)
        {
            if (controls?.Available != true) return false;
            var expected = controls.Species.Where(s => s != IslandLobby.MarinaLeftOutSpecies &&
                s != IslandLobby.MarinaLeftOutRay).Concat(new[] { "crab", "crab", "gumdrop-cherry", "gumdrop-lime", "gumdrop-grape" });
            return species.OrderBy(s => s).SequenceEqual(expected.OrderBy(s => s));
        }

        static void CheckWildlifeDistribution(IslandLobby lobby)
        {
            var controls = lobby.GetComponent<IWildlifeControls>();
            var wild = lobby.GetComponentsInChildren<IWildlifeActor>().Cast<Component>().ToArray();
            Check(MarinaResidentRoster(controls, wild.Select(animal => ((IWildlifeActor)animal).Species)),
                "Marina spawns three crabs and the approved residents, with ray and seal still in the dev palette");
            Vector2 Flat(Vector3 p) => new Vector2(p.x, p.z);
            var player = lobby.Player.transform;
            var positions = wild.Select(animal => animal.transform.position).ToArray();
            foreach (var animal in wild)
                File.AppendAllText(Report, $"{((IWildlifeActor)animal).Species} local={lobby.transform.InverseTransformPoint(animal.transform.position)}\n");
            Check(positions.All(p => lobby.PlayableBounds.Contains(p) && p.y > lobby.WaterHeight(p)),
                "All default wildlife stays in bounds and above the waterline");
            Check(positions.Count(p => Vector2.Distance(Flat(p), Flat(player.position)) > 6) >= 3,
                "Default wildlife spreads beyond the arrival area");
            Check(positions.SelectMany((a, i) => positions.Skip(i + 1).Select(b => Vector2.Distance(Flat(a), Flat(b)))).Min() > .2f,
                "Default animals occupy separate parts of the Marina");
            var companion = controls.Spawn("fox", true);
            Check(companion && companion.GetComponent<IWildlifeActor>().FollowTarget == player &&
                Vector2.Distance(Flat(companion.transform.position), Flat(player.position)) < 5.5f,
                "Companion still spawns nearby and follows the player");
        }
        static IEnumerator CheckWildlifeRoaming(IslandLobby lobby)
        {
            var animals = lobby.GetComponentsInChildren<DeadlyJenga.Wildlife.IslandAnimal>();
            var controls = lobby.GetComponent<IWildlifeControls>();
            var names = animals.Select(animal => animal.Species).ToArray();
            Check(MarinaResidentRoster(controls, names) && controls.Species.Contains(IslandLobby.MarinaLeftOutRay) &&
                  controls.Species.Contains(IslandLobby.MarinaLeftOutSpecies),
                $"Marina roster includes three dock crabs and excludes automatic ray and seal ({string.Join(", ", names)})");

            // Independent checks use the outer dock and shore landmarks, not the motor's habitat bounds.
            bool OnDock(Vector2 p) => p.x is >= -24.2f and <= -17.4f && p.y is >= -26.4f and <= -23.6f;
            bool InHabitat(string species, Vector2 p) => species switch
            {
                "crab" or "penguin" => OnDock(p),
                "gumdrop-cherry" or "gumdrop-lime" or "gumdrop-grape" =>
                    p.x is > -6.1f and < 6.1f && p.y is > -9.7f and < -3.8f,
                "fox" or "jaguar" or "boar" => p.x < -20 && p.y is > 2 and < 8.5f,
                "frog" or "monkey" => p.x is > -20 and < -14 && p.y is > 14 and < 21,
                _ => p.x < -20 && p.y is > 10 and < 18
            };

            Vector2 Flat(Vector3 p) => new Vector2(p.x, p.z);
            var start = animals.Select(animal => Flat(lobby.transform.InverseTransformPoint(animal.transform.position))).ToArray();
            var distance = animals.Select(animal => animal.DistanceTravelled).ToArray();
            var furthest = new float[animals.Length];
            float started = Time.time;
            float deadline = Time.realtimeSinceStartup + 150;
            bool dry = true, inHabitat = true;
            while (Time.time - started < 40 && Time.realtimeSinceStartup < deadline)
            {
                for (int i = 0; i < animals.Length; i++)
                {
                    var position = animals[i].transform.position;
                    var local = Flat(lobby.transform.InverseTransformPoint(position));
                    furthest[i] = Mathf.Max(furthest[i], Vector2.Distance(start[i], local));
                    dry &= lobby.PlayableBounds.Contains(position) && position.y > lobby.WaterHeight(position);
                    inHabitat &= InHabitat(names[i], local);
                }
                yield return Wait(.25f);
            }

            var end = animals.Select(animal => Flat(lobby.transform.InverseTransformPoint(animal.transform.position))).ToArray();
            for (int i = 0; i < animals.Length; i++)
            {
                float travelled = animals[i].DistanceTravelled - distance[i];
                File.AppendAllText(Report, $"Wildlife {names[i]} start={start[i]} end={end[i]} travelled={travelled:F1}m furthest={furthest[i]:F1}m\n");
                Check(travelled > (names[i] == "tortoise" ? 1.4f : 3f) && furthest[i] > .7f,
                    $"{names[i]} roams within its habitat without player intervention");
            }
            Check(Time.time - started >= 40 && dry, "Wildlife stayed above water for 40 game seconds");
            Check(inHabitat && names.Where((name, i) => name == "crab" && OnDock(start[i])).Count() == 3,
                "The penguin and three crabs stay on the dock. Other residents stay in their shore habitats");
            CheckBeachPandaBody(lobby);
        }

        static void CheckBeachPandaBody(IslandLobby lobby)
        {
            var clearing = lobby.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Marina panda clearing");
            var body = clearing ? clearing.GetComponentInChildren<CapsuleCollider>() : null;
            var player = lobby.Player;
            var controller = player.gameObject.GetComponent<CharacterController>();
            Check(body && body.enabled && !body.isTrigger && body.attachedRigidbody && body.attachedRigidbody.isKinematic,
                "Live beach panda has a solid kinematic body");
            if (!body || !controller) return;
            Physics.SyncTransforms();
            Check(!Physics.GetIgnoreLayerCollision(controller.gameObject.layer, body.gameObject.layer) &&
                  (controller.excludeLayers.value & (1 << body.gameObject.layer)) == 0,
                "The player capsule includes the panda body in collision");

            var previous = new Pose(player.transform.position, player.transform.rotation);
            var bounds = body.bounds;
            bool blocked = false;
            try
            {
                foreach (var side in new[] { Vector3.right, Vector3.left })
                {
                    float reach = bounds.extents.x + controller.radius + .6f;
                    var start = bounds.center + side * reach;
                    var mask = 1 | (1 << Layers.Block) | (1 << Layers.Surface);
                    if (!Physics.Raycast(start + Vector3.up, Vector3.down, out var ground, 3, mask,
                        QueryTriggerInteraction.Ignore)) continue;
                    // Confirm the chosen approach points at the panda and has no earlier blocker.
                    if (!Physics.Raycast(start, -side, out var target, reach + .15f, ~(1 << controller.gameObject.layer),
                        QueryTriggerInteraction.Ignore) || target.collider != body) continue;
                    player.Place(ground.point + Vector3.up * .03f, Quaternion.LookRotation(-side));
                    Physics.SyncTransforms();
                    var movedFrom = player.transform.position;
                    var flags = controller.Move(-side * reach);
                    blocked = (flags & CollisionFlags.Sides) != 0 &&
                        Vector3.Dot(player.transform.position - movedFrom, -side) < reach - .15f;
                    if (blocked) break;
                }
            }
            finally { player.Place(previous.position, previous.rotation); }
            Check(blocked, "The actual player capsule stops at the beach panda torso");
        }

        static IEnumerator CheckDockActivities(IslandLobby lobby)
        {
            var activities = lobby.GetComponent<MarinaDockActivities>();
            var boat=lobby.transform.Find("Moored Benchy");
            Check(activities && boat && boat.GetComponent<Rigidbody>() && boat.GetComponentInChildren<MeshRenderer>(),
                "The Marina dock has its buoyant toy launch");
            var tv = lobby.GetComponentInChildren<LobbySpectatorTVWall>();
            Check(tv && tv.transform.localPosition.x > 5 && tv.transform.localPosition.z > 6 && tv.transform.localPosition.z < 9 && tv.transform.localPosition.y < 2,
                "The live spectator wall is installed at the pavilion");
            var gull = lobby.transform.Find("Marina gull calls")?.GetComponent<AudioSource>();
            Check(gull && gull.clip && gull.clip.length > 3 && gull.spatialBlend > .95f,
                "The Marina loads its gull recording as positional ambience");
            foreach (var point in new[] { new Vector3(-25.6f, 2, 9.2f), new Vector3(-12, 2, 17.3f), new Vector3(-5, 2, 21) })
                Check(Physics.Raycast(lobby.transform.TransformPoint(point), Vector3.down, 2, 1 << Layers.Surface, QueryTriggerInteraction.Ignore),
                    $"Sandy habitat has actual surface at {point.x:F1}, {point.z:F1}");

            var moored=boat.position;
            yield return Wait(.8f);
            Check(Vector3.Distance(moored,boat.position)>.003f && Vector3.Distance(moored,boat.position)<.65f,
                "The moored boat bobs within its berth");
            Check(!lobby.transform.Find("Marina practice knife rack") && !lobby.transform.Find("Marina knife target 1"),
                "Legacy dock knife table and practice triggers are removed");
        }
        static IEnumerator RunNetworkScene()
        {
            Application.runInBackground=true;AudioListener.volume=0;float until=Time.realtimeSinceStartup+45;HomeSession home;
            while(!(home=Object.FindFirstObjectByType<HomeSession>())&&Time.realtimeSinceStartup<until)yield return null;
            Check(home,"Actual Home scene loaded for peer validation");home.Demo();until=Time.realtimeSinceStartup+45;IslandLobby lobby;
            while(!(lobby=Object.FindFirstObjectByType<IslandLobby>())&&Time.realtimeSinceStartup<until)yield return null;
            Check(lobby&&lobby.GetComponent<MayhemMarina>(),"Actual integrated Marina loaded for two-peer test");yield return Wait(.3f);
            yield return ModeSelectionNetworkChecks.Run((passed,label)=>
            {
                Check(passed,label);
                if(label=="Second real Photon peer joins the production lobby")
                {
                    Check(!lobby.GetComponentInChildren<DeadlyJenga.World.Maps.MarinaPracticePool>(),"Shared Marina lobby has no floating practice tower (Q55)");
                }
            });
            Check(lobby&&lobby.Player.gameObject.activeInHierarchy,"Original Marina remains usable after both peers leave");
        }
        static void ReportShrineContacts(CastleGenerator map,List<CastlePlacement> layout)
        {
            var shapes = new List<(Collider col,Vector3 pos,Quaternion rot,Vector3 center,float radius,int block)>();
            for (int i = 0; i < layout.Count; i++)
            {
                var body = map.Bodies[i];
                var delta = map.transform.rotation * layout[i].Rotation * Quaternion.Inverse(body.rotation);
                var position = map.transform.TransformPoint(layout[i].Position);
                foreach (var col in body.GetComponentsInChildren<Collider>())
                {
                    if (!col.enabled || col.isTrigger || col.attachedRigidbody != body) continue;
                    shapes.Add((col,position+delta*(col.transform.position-body.position),delta*col.transform.rotation,
                        position+delta*(col.bounds.center-body.position),col.bounds.extents.magnitude,i));
                }
            }
            int moving = shapes.Count;
            var fixtures = map.GetComponentsInChildren<Rigidbody>().First(r => r.name == "Fixed shrine fixtures");
            foreach (var col in fixtures.GetComponentsInChildren<Collider>())
                shapes.Add((col,col.transform.position,col.transform.rotation,col.bounds.center,col.bounds.extents.magnitude,-1));
            for (int i = 0; i < moving; i++)
                for (int j = i+1; j < shapes.Count; j++)
                {
                    var a = shapes[i]; var b = shapes[j];
                    if (a.block == b.block || (a.center-b.center).sqrMagnitude > Mathf.Pow(a.radius+b.radius,2)) continue;
                    if (Physics.ComputePenetration(a.col,a.pos,a.rot,b.col,b.pos,b.rot,out _,out float depth) && depth > .045f)
                        File.AppendAllText(Report,$"Initial overlap {depth:F3} m: {a.block} {a.col.name} {a.center} and {b.block} {b.col.name} {b.center}\n");
                }
        }

        static void CheckReviewedShrine(CastleGenerator map)
        {
            var scene = map.gameObject.scene.GetPhysicsScene();
            var origin = map.transform;
            var hall = map.Bodies.Take(47).ToArray();
            Check(hall.Length == 47 && hall.All(body => body && !body.isKinematic &&
                body.transform.Find("Reviewed shrine art origin").TryGetComponent<MeshRenderer>(out var renderer) &&
                renderer.enabled), "Reviewed Blender hall has 47 separate dynamic body-owned meshes");
            for (int i = 0; i < 22; i++)
            {
                float z = 1.08f + i*.36f;
                float y = (i+1)*4f/22;
                Check(scene.Raycast(origin.TransformPoint(new Vector3(0,y+.33f,z)),Vector3.down,out var hit,.65f,
                    1<<Layers.Surface,QueryTriggerInteraction.Ignore) && Climbables.TryGet(hit.collider,out var tread) &&
                    tread.Body == hall[i+1], "Independent climbable stair tread " + (i+1));
            }
            foreach (float z in new[] { 8.93f, 9.35f, 11.9f, 12.48f, 15.5f, 20f, 22.24f, 22.6f, 22.96f, 25f })
            {
                var at = origin.TransformPoint(new Vector3(0,5.2f,z));
                Check(scene.Raycast(at,Vector3.down,out var hit,1.4f,1<<Layers.Surface,QueryTriggerInteraction.Ignore) &&
                    Climbables.TryGet(hit.collider,out var surface) && (surface.Body == hall[0] || surface.Body == hall[23]),
                    "Supported center aisle at z=" + z);
            }
            Check(scene.Raycast(origin.TransformPoint(new Vector3(0,.75f,1.08f)),Vector3.down,out var slope,.6f,
                1<<Layers.Surface,QueryTriggerInteraction.Ignore) && slope.normal.y > .84f && slope.normal.y < .95f,
                "Main steps present a walkable slope to the half-scale survivor");
            Check(!scene.Raycast(origin.TransformPoint(new Vector3(0,4.85f,9.5f)),origin.forward,17,
                1<<Layers.Surface,QueryTriggerInteraction.Ignore), "Main portal remains open to the altar");
        }

        static void CheckShrineTraversal(CastleGenerator map,List<CastlePlacement> layout)
        {
            var roof = map.Bodies[layout.FindIndex(p => p.Position.x == 10 && p.Position.z == -29 && Mathf.Abs(p.Size.y-1.25f)<.01f)];
            var probe = new GameObject("Shrine survivor traversal check");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(probe,map.gameObject.scene);
            probe.layer = Layers.Survivor;
            var controller = probe.AddComponent<CharacterController>();
            controller.radius = .22f;
            controller.height = 1.64f;
            controller.center = Vector3.up*.82f;
            controller.stepOffset = .15f;
            controller.skinWidth = .025f;
            Vector3 MoveFrom(Vector3 worldStart,Vector3 motion)
            {
                controller.enabled = false;
                probe.transform.position = worldStart;
                controller.enabled = true;
                Physics.SyncTransforms();
                controller.Move(motion);
                return probe.transform.position;
            }
            try
            {
                var post = map.transform.TransformPoint(new Vector3(3.5f,.12f,-43));
                Check(MoveFrom(post+Vector3.back*1.4f,Vector3.forward*2.8f).z < post.z-.45f,"Survivor controller stops at the torii post");
                var gate = map.transform.TransformPoint(new Vector3(0,.12f,-45));
                Check(MoveFrom(gate,Vector3.forward*4).z > gate.z+3.8f,"Survivor controller passes through the torii opening");
                var lamp = map.transform.TransformPoint(new Vector3(-4,.08f,-39));
                Check(MoveFrom(lamp+Vector3.back*1.3f,Vector3.forward*2.6f).z < lamp.z-.12f,"Stone lantern stops the survivor controller");
                var at = roof.position + new Vector3(0,4,1.35f);
                Check(MoveFrom(at,Vector3.down*5).y > roof.position.y+1.3f,"Survivor controller stands on the pitched roof above its deck");
                var edge = roof.position + new Vector3(0,3,4.95f);
                Check(MoveFrom(edge,Vector3.down*4).y > roof.position.y-.1f,"Survivor controller stands on the projecting eave");
                var scene = map.gameObject.scene.GetPhysicsScene();
                var island = map.transform.Find("Lake islands/Bamboo clearing").position;
                Check(scene.Raycast(island+Vector3.up*8,Vector3.down,out var shore,14,1,QueryTriggerInteraction.Ignore)
                    && shore.collider.name == "Stone islet" && shore.rigidbody && shore.rigidbody.isKinematic,
                    "Outlying bamboo islet has a solid kinematic landing");
                Check(scene.Raycast(at,Vector3.down,out var hit,5,1<<Layers.Surface,QueryTriggerInteraction.Ignore)
                    && Climbables.TryGet(hit.collider,out var climbable) && climbable.Body == roof,
                    "Pitched traversal collider resolves to its moving climbable rigidbody");
            }
            finally { Object.Destroy(probe); }
        }

        static IEnumerator CheckShrineSwimming()
        {
            var patrol = Object.FindFirstObjectByType<DeadlyJenga.Characters.ShrineSamuraiPatrol>();
            Check(patrol, "Shrine guards loaded on Shrine Town");
            var names = new[] { "Crescent Guard", "Reed Watcher", "Vermilion Captain" };
            var actors = names.Select(n => patrol.transform.Find(n)).ToArray();
            Check(actors.All(a => a), "All three guard models spawned");
            var animations = actors.Select(a => a.GetComponentInChildren<Animation>()).ToArray();
            var skins = actors.Select(a => a.GetComponentInChildren<SkinnedMeshRenderer>()).ToArray();
            var hands = skins.Select(s => s.bones.Single(b => b.name=="HandR")).ToArray();
            var heads = skins.Select(s => s.bones.Single(b => b.name=="Head")).ToArray();
            var previous = actors.Select(a => a.position).ToArray();
            var wrists = hands.Select((h,i) => actors[i].InverseTransformPoint(h.position)).ToArray();
            var legs = new bool[3]; var strokes = new bool[3]; var treads = new bool[3]; var landed = new bool[3];
            bool captured = false;
            for (float end=Time.time+48; Time.time<end; )
            {
                yield return Wait(.19f);
                for (int i=0; i<3; i++)
                {
                    var a=actors[i]; var anim=animations[i];
                    float water=Services.World.WaterHeight(a.position);
                    Vector3 wrist=a.InverseTransformPoint(hands[i].position);
                    bool afloat=Mathf.Abs(a.position.y-water)<.08f;
                    bool moved=(previous[i]-a.position).sqrMagnitude>.001f;
                    bool poseChanged=(wrist-wrists[i]).sqrMagnitude>.00001f;
                    if (skins[i].enabled && anim["Shore walk"].weight>.95f && a.position.y>water+.07f) {
                        legs[i]=true; landed[i]|=strokes[i];
                    }
                    strokes[i]|=afloat && moved && poseChanged && anim["Surface swim"].weight>.95f && heads[i].position.y>water-.08f;
                    treads[i]|=afloat && !moved && poseChanged && anim["Tread water"].weight>.95f;
                    if (!captured && strokes[i])
                    {
                        captureOrigin=a.position;
                        Capture(new Vector3(2.6f,1.5f,3.1f),Vector3.up*.1f,41,"ShrineSamurai-Swimming.png");
                        captured=true;
                    }
                    previous[i]=a.position; wrists[i]=wrist;
                }
                if (landed.All(x=>x) && treads.All(x=>x)) break;
            }
            for (int i=0; i<3; i++)
                Check(legs[i] && strokes[i] && treads[i] && landed[i], names[i]+" walked, swam at the waterline, treaded and regained dry ground");
        }

        static IEnumerator CheckShrinePandas()
        {
            var grove = Object.FindFirstObjectByType<DeadlyJenga.Wildlife.ShrinePandaGrove>();
            Check(grove && grove.name=="Bamboo clearing","Panda habitat loaded on the large bamboo island");
            var root = grove.transform.parent.parent.Find("Bamboo island pandas");
            Check(root && root.childCount==5,"Five residents spawned");
            var names = new[] {"Original","Willow","Boulder","Dumpling","Cub"};
            var residents = names.Select(n=>root.Find(n)).ToArray();
            Check(residents.All(p=>p),"All five builds present once");
            var props = residents.Select(p=>p.GetComponentInChildren<SkinnedMeshRenderer>().bones.Single(b=>b.name=="Bamboo")).ToArray();
            var jaws = residents.Select(p=>p.GetComponentInChildren<SkinnedMeshRenderer>().bones.Single(b=>b.name=="Jaw")).ToArray();
            var food = new bool[5]; var chewed = new bool[5]; var resumed = new bool[5];
            var last = residents.Select(p=>p.position).ToArray();
            var lastJaw = jaws.Select(j=>j.localPosition).ToArray();
            var physics = grove.gameObject.scene.GetPhysicsScene();
            bool walkingCapture=false, feedingCapture=false;
            captureOrigin=root.position;
            for (float end=Time.time+29;Time.time<end;)
            {
                yield return Wait(.17f);
                for (int i=0;i<5;i++)
                {
                    var point=residents[i].position;
                    if (!physics.Raycast(point+Vector3.up*.3f,Vector3.down,out var hit,.45f,1,QueryTriggerInteraction.Ignore) ||
                        hit.collider.name!="Stone islet" || Mathf.Abs(point.y-hit.point.y)>.05f)
                        throw new InvalidOperationException("Panda left its island landing: "+names[i]);
                    bool still=Vector3.Distance(last[i],point)<.001f;
                    bool feeding=still && props[i].localScale.x>.90f;
                    if(feeding && food[i] && Vector3.Distance(jaws[i].localPosition,lastJaw[i])>.00001f) chewed[i]=true;
                    food[i]|=feeding;
                    resumed[i]|=chewed[i] && !still && props[i].localScale.x<.02f;
                    if(i==0 && (!walkingCapture && !still || !feedingCapture && chewed[i]))
                    {
                        var offset=point-root.position;
                        bool meal=chewed[i];
                        Capture(offset+residents[i].forward*2.8f+residents[i].right*1.8f+Vector3.up*1.35f,
                            offset+Vector3.up*.8f,45,meal?"ShrinePanda-Feeding.png":"ShrinePanda-Walking.png");
                        if(meal) feedingCapture=true; else walkingCapture=true;
                    }
                    last[i]=point;lastJaw[i]=jaws[i].localPosition;
                }
                if(resumed.All(v=>v)) break;
            }
            Check(resumed.All(v=>v),"Every resident walked, stopped with bamboo, moved its jaw and resumed walking");
        }

        static IEnumerator RunNinjaOverviewScene()
        {
            Check(EditorApplication.ExecuteMenuItem("Tools/Deadly Jenga/Validate Disaster Setup"),"Disaster setup validator runs");
            yield return RunSoloScene();
            MatchSetup.MapId="mode-ninja-temple-original";
            MatchSetup.ModeId="demo";
            MatchSetup.ApplyMap();
            yield return Wait(1);
            Check(Services.World != null && Services.World.Blocks.Count == 296, "Original temple still builds its 296 blocks");
            MatchSetup.MapId="mode-ninja-temple";
            MatchSetup.ModeId="demo";
            MatchSetup.ApplyMap();
            yield return Wait(2);
            var world=Services.World;
            Check(world!=null&&world.Blocks.Count>150&&world.Blocks.Count<=400,"Ninja map built within its authored block budget");
            if (SessionState.GetBool(Key+"ShrineSwimming",false))
            {
                yield return CheckShrineSwimming();
                yield break;
            }
            if (SessionState.GetBool(Key+"ShrinePandas",false))
            {
                yield return CheckShrinePandas();
                yield break;
            }
            var art=Object.FindFirstObjectByType<DeadlyJenga.NinjaArt.NinjaTempleArt>();
            Check(art,"Ninja Temple lighting and scenery are loaded");
            var lake=art.GetComponentsInChildren<MeshRenderer>().Single(r=>r.name=="Visual - moonlit castle ocean");
            Check(lake.sharedMaterial.shader.name=="Candy Tropical/Ocean" && lake.sharedMaterial.GetTexture("_CoastSpectrum") &&
                lake.sharedMaterial.shader.isSupported && lake.GetComponent<MeshFilter>().sharedMesh.vertexCount>4000 &&
                RenderSettings.skybox.shader.isSupported && RenderSettings.skybox.GetTexture("_Panorama")==lake.sharedMaterial.GetTexture("_CoastPanorama"),
                "Castle ocean grid and wind spectrum render against the matching moonlit sky");
            var generator = Object.FindObjectsByType<CastleGenerator>(FindObjectsSortMode.None)
                .First(item => item.settings.layoutPreset == "shrine-town" && item.Bodies.Count > 0);
            var layout = CastleLayout.Build(generator.settings);
            Check(layout.Count == generator.Bodies.Count, "All authored structural bodies spawned");
            var drift = layout.Select((p,i) => new { index = i, p.Position, p.Size,
                distance = Vector3.Distance(generator.Bodies[i].position, generator.transform.TransformPoint(p.Position)) })
                .OrderByDescending(p => p.distance).First();
            var physicsScene = generator.gameObject.scene.GetPhysicsScene();
            var footings = layout.Where(p => Mathf.Abs(p.Position.y - p.Size.y/2) < .001f).ToArray();
            Check(footings.Length > 0 && footings.All(p =>
            {
                var foot = generator.transform.TransformPoint(p.Position - Vector3.up*(p.Size.y/2));
                float dip = world.WaterHeight(foot) - foot.y;
                if (dip <= .05f || dip >= .12f) return false;
                foreach (int x in new[] {-1,1})
                    foreach (int z in new[] {-1,1})
                    {
                        var corner = foot + generator.transform.TransformVector(p.Rotation *
                            new Vector3(x*p.Size.x*.48f,0,z*p.Size.z*.48f));
                        if (!physicsScene.Raycast(corner+Vector3.up*.15f,Vector3.down,out var ground,.22f,1,
                                QueryTriggerInteraction.Ignore) || ground.collider.name != "Marsh mud" ||
                            Mathf.Abs(ground.point.y-foot.y) >= .015f) return false;
                    }
                return true;
            }), "Ground-floor blocks bear on mud just beneath the mean waterline");
            foreach (var tower in new[] {new Vector2(-45,6), new Vector2(46,9)})
            {
                var decks = layout.Where(p => p.Section == CastleSection.Corner &&
                    p.Position.x == tower.x && p.Position.z == tower.y).ToArray();
                Check(decks.Length == (tower.x < 0 ? 5 : 3) && decks.Max(p => p.Position.y) > 24,
                    "Outer island tower has its full stack of climbable decks at " + tower);
            }
            if (drift.distance >= .12f) ReportShrineContacts(generator,layout);
            File.AppendAllText(Report, $"Largest settle displacement {drift.distance:F4} m at block {drift.index}, position {drift.Position}, size {drift.Size}\n");
            var walls = generator.Bodies.Where(body => body.transform.localScale.z >= .405f && body.transform.localScale.z <= .485f).ToArray();
            Check(walls.Length > 75 && walls.All(body =>
            {
                var detail = body.transform.Find("Visual - ninja decor");
                return detail && detail.GetComponent<MeshFilter>().sharedMesh.name.StartsWith("Shrine joinery")
                    && detail.GetComponent<MeshRenderer>().sharedMaterial.name == "Ninja props";
            }), "Physical walls carry modeled shrine joinery");
            Check(!generator.foundation.GetComponent<BoxCollider>().enabled,"Continuous courtyard collider removed");
            var session = Object.FindFirstObjectByType<CastlePlaySession>();
            var starts = Resources.LoadAll<DeadlyJenga.Modes.MapMatchLayout>("MapMatchLayouts").Single(m => m.Matches(world));
            foreach (var start in starts.freeSpawns.Concat(starts.teams.SelectMany(team => team.spawns)))
            {
                Check(starts.TrySpawnPosition(world,start,out var point) &&
                    Physics.Raycast(point+Vector3.up*.1f,Vector3.down,out var contact,.4f,1|(1<<Layers.Surface)) &&
                    Climbables.TryGet(contact.collider,out var porch) && porch.Body && !porch.Body.isKinematic && !Physics.CheckCapsule(point+Vector3.up*.4f,point+Vector3.up*1.45f,
                    .32f,(1<<Layers.Block)|(1<<Layers.Surface),QueryTriggerInteraction.Ignore),"Clear dry spawn "+start);
            }
            Check(!generator.GetComponentsInChildren<Collider>().Any(c=>c.name=="Cedar landing"),"Fixed walkways removed");
            var player = session.Player;
            bool drowned = false;
            void OnDeath(GameObject who,GameObject source) { if (who==player.gameObject) drowned=true; }
            GameEvents.Eliminated += OnDeath;
            try
            {
                var spawnFeet = session.Modes.SpawnPoint(-1,0,"survivor",session.Modes.LocalActorId);
                player.Place(spawnFeet,Quaternion.identity);
                yield return Wait(.6f);
                Check(!drowned && player.transform.position.y>generator.waterHeight+.20f,"Local survivor holds dry match spawn");
                var mudFeet = generator.transform.TransformPoint(new Vector3(-10,.08f,-35.77f));
                bool Sinking() => session.Modes.Frame.players.Any(p=>p.id==session.Modes.LocalActorId && p.sinking);
                player.Place(mudFeet,Quaternion.identity);
                for (float end=Time.time+2;Time.time<end && !Sinking(); ) yield return null;
                Check(Sinking()&&!drowned,"Actual survivor starts sinking on the shop mud bank");
                // Move through the survivor controller from the bank onto the adjacent low porch.
                var controller = player.gameObject.GetComponent<CharacterController>();
                controller.Move(Vector3.up*.53f);
                controller.Move(Vector3.forward*1.75f);
                for (float end=Time.time+session.Modes.Frame.rules.sinkGraceSeconds+.6f;Time.time<end;) yield return null;
                Check(!drowned&&!Sinking()&&player.transform.position.y>mudFeet.y+.2f,"Reaching the destructible porch clears sinking and survives the full grace period");
                player.Place(mudFeet,Quaternion.identity);
                for (float end=Time.time+session.Modes.Frame.rules.sinkGraceSeconds+2;Time.time<end&&!drowned;) yield return null;
                Check(drowned,"Remaining on exposed mud eliminates the local survivor");
                // Wait for the survivor to be alive again before dropping them into the channel.
                bool Alive() => session.Modes.Frame.players.Any(p=>p.id==session.Modes.LocalActorId && p.alive);
                yield return Wait(2);
                for (float end=Time.time+8;Time.time<end&&!Alive();) yield return null;
                drowned=false;
                var channel = generator.transform.TransformPoint(new Vector3(0,.25f,-18));
                player.Place(channel,Quaternion.identity);
                for (float end=Time.time+4;Time.time<end&&!drowned;) yield return null;
                if (!drowned)
                    File.AppendAllText(Report,$"Open marsh diagnostics: alive={Alive()} feet={player.transform.position} " +
                        $"water={generator.waterHeight:F2} channel={channel}\n");
                Check(drowned,"Local survivor falls into open marsh and raises elimination");
            }
            finally { GameEvents.Eliminated -= OnDeath; }
            Check(generator.Bodies.All(body => body && !body.isKinematic && body.useGravity),
                "All structural pieces have dynamic gravity-driven rigidbodies");
            Check(!art.GetComponentsInChildren<ParticleSystem>(true).Any(x => x.name.ToLowerInvariant().Contains("rain")) &&
                !art.GetComponentsInChildren<AudioSource>(true).Any(x => x.name.ToLowerInvariant().Contains("rain")),
                "Redesigned shrine creates no rain particles or rain audio source");
            var spawn = generator.SafeSpawnPoint();
            Check(generator.gameObject.scene.GetPhysicsScene().Raycast(spawn+Vector3.up*12,Vector3.down,out var spawnHit,
                14,(1<<Layers.Block)|(1<<Layers.Surface),QueryTriggerInteraction.Ignore) && Mathf.Abs(spawn.y-spawnHit.point.y-.12f)<.04f,
                "Survivor spawn is above the exposed roof surface");
            CheckShrineTraversal(generator,layout);
            CheckReviewedShrine(generator);
            captureOrigin=world.Center;
            var fog=Shader.GetGlobalVector("_NinjaFogParams");
            bool sceneFog=RenderSettings.fog;
            try
            {
                Shader.SetGlobalVector("_NinjaFogParams",new Vector4(120,420,.07f,fog.w));
                RenderSettings.fog=false;
                Capture(new Vector3(16,57,-143),new Vector3(-1,2,0),28,"NinjaTemple-Overview.png");
                Capture(new Vector3(-40,12,4),new Vector3(-73,4,27),52,"ShrineTown-BambooIsland.png");
                Capture(new Vector3(-16,2.4f,-39),new Vector3(-11,.25f,-34),48,"ShrineTown-MudShore.png");
                Capture(new Vector3(5,51,-159),new Vector3(0,11,2),32,"ShrineTown-TowerSkyline.png");
                Capture(new Vector3(-6,2.5f,-35),new Vector3(-10,2.5f,-32),65,"ShrineTown-ShopDetail.png");
                Capture(new Vector3(0,2,-40),new Vector3(0,8,21),68,"ShrineTown-Market.png");
                Capture(generator.transform.TransformPoint(new Vector3(2.08f,1.085f,-1.34f))-captureOrigin,
                    generator.transform.TransformPoint(new Vector3(.10f,6.03f,10.8f))-captureOrigin,68,"ShrineTown-Reviewed-Ascent.png");
                Capture(generator.transform.TransformPoint(new Vector3(-1.66f,4.93f,15.73f))-captureOrigin,
                    generator.transform.TransformPoint(new Vector3(.2f,6.27f,25))-captureOrigin,57,"ShrineTown-Reviewed-Altar.png");
            }
            finally {Shader.SetGlobalVector("_NinjaFogParams",fog);RenderSettings.fog=sceneFog;}
            Check(drift.distance < .12f, "Intact town settled within tolerance, max drift " + drift.distance);
            var shopRoof = generator.Bodies[layout.FindIndex(p =>
                p.Position.x == 10 && p.Position.z == -29 && Mathf.Abs(p.Size.y - 1.25f) < .01f)];
            float roofY = shopRoof.position.y;
            for (int i = 0; i < layout.Count; i++)
            {
                var p = layout[i].Position;
                if (Mathf.Abs(p.x - 10) < 5 && Mathf.Abs(p.z + 29) < 5 && generator.Bodies[i] != shopRoof)
                    generator.Bodies[i].gameObject.SetActive(false);
            }
            shopRoof.WakeUp();
            yield return Wait(2);
            Check(roofY - shopRoof.position.y > 2, "Shop roof falls after its supports are removed");
            var shrineRoof = generator.Bodies[24];
            var shrineStart = shrineRoof.position;
            for (int i = 26; i < 47; i++) generator.Bodies[i].gameObject.SetActive(false);
            shrineRoof.WakeUp();
            yield return Wait(1.5f);
            Check(shrineStart.y-shrineRoof.position.y > 2 &&
                shrineRoof.transform.Find("Reviewed shrine art origin").GetComponent<MeshRenderer>().enabled,
                "Reviewed shrine roof and attached art fall together when the timber frame loses support");
            if(System.Environment.GetCommandLineArgs().Contains("-playRotationSurvival"))
            {
                yield return UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("Home");
                yield return RunPlayRotationScene();
            }
        }
        static IEnumerator RunSoloScene()
        {
            Application.runInBackground=true;AudioListener.volume=0;
            float until=Time.realtimeSinceStartup+45;CastlePlaySession session;
            while(!(session=Object.FindFirstObjectByType<CastlePlaySession>())&&Time.realtimeSinceStartup<until)yield return null;
            Check(session,"Actual Game.unity session exists");yield return Wait(6);
            Check(NetworkActors.Alive(session.Player),"Game.unity actual solo player is alive");
            Check(Services.World!=null&&Services.World.Blocks.Count>0,"Game.unity actual map blocks are loaded");
        }
        static IEnumerator Run()
        {
            Application.runInBackground=true;Application.targetFrameRate=60;AudioListener.volume=0;
            float limit=Time.realtimeSinceStartup+45;HomeSession home;
            while(!(home=Object.FindFirstObjectByType<HomeSession>())&&Time.realtimeSinceStartup<limit)yield return null;
            Check(home,"Actual Home scene loaded");home.Demo();
            limit=Time.realtimeSinceStartup+45;IslandLobby lobby;
            while(!(lobby=Object.FindFirstObjectByType<IslandLobby>())&&Time.realtimeSinceStartup<limit)yield return null;
            Check(lobby&&lobby.View(),"Actual Lobby scene and Presentation loaded");var view=lobby.View();
            if(Services.Session?.SurvivorBots!=null){Services.Session.SurvivorBots.AutoFill=false;Services.Session.SurvivorBots.Running=false;Services.Session.SurvivorBots.Clear();}
            captureOrigin=lobby.transform.position;
            var marina=lobby.GetComponent<MayhemMarina>();
            bool integrated=marina&&marina.Built;
            if(!integrated)
            {
                File.AppendAllText(Report,"GEOMETRY PREVIEW ONLY: shared lobby integration hooks are not installed in this snapshot. No functional-lobby claim.\n");
                foreach(var canvas in lobby.GetComponentsInChildren<Canvas>(true))canvas.gameObject.SetActive(false);
                foreach(var renderer in lobby.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
                foreach(var resort in lobby.GetComponents<CandyLobbyResort>())resort.enabled=false;
                foreach(var collider in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
                    if(collider.gameObject.scene==lobby.gameObject.scene&&collider.GetComponentInParent<IPlayableCharacter>()==null)collider.enabled=false;
                File.AppendAllText(Report,"Preview fixture disables legacy collisions before testing the authored Marina mesh. This does not validate shared floor-replacement hooks.\n");
                marina=lobby.gameObject.AddComponent<MayhemMarina>();marina.Build(lobby,view.Environment);
                var screen=lobby.gameObject.AddComponent<MarinaScreen>();screen.Build(lobby,_=>{});
            }
            DeadlyJenga.World.Maps.MarinaPracticePool.HideMilkshakes(lobby.gameObject);
            Check(!lobby.GetComponentInChildren<DeadlyJenga.World.Maps.MarinaPracticePool>(),"No floating practice tower in the marina (Q55)");
            Check(marina&&marina.Built,"Marina geometry completed without errors");
            Check(marina.CollisionTriangles>1000,"Authored solid collision mesh present");
            File.AppendAllText(Report,$"Architecture renderTriangles={marina.RenderTriangles}; collisionTriangles={marina.CollisionTriangles}; integration={integrated}\n");
            if(integrated)
            {
                Physics.SyncTransforms();
                foreach(string name in new[]{"Arrival","Wardrobe","Play interaction","Lounge","Roof terrace"})
                {
                    var p=marina.Anchor(name).position;Check(Physics.Raycast(p+Vector3.up*2,Vector3.down,out var hit,5,~(1<<Layers.Survivor),QueryTriggerInteraction.Ignore),name+" has real solid support");
                }
                Check(!Physics.Raycast(lobby.transform.TransformPoint(new Vector3(2,2,-8)),Vector3.down,3,~(1<<Layers.Survivor),QueryTriggerInteraction.Ignore),"Central inlet has no invisible legacy sand floor");
                Check(Physics.Raycast(lobby.transform.TransformPoint(new Vector3(2.8f,4,8.3f)),Vector3.up,out var ceiling,4,~(1<<Layers.Survivor),QueryTriggerInteraction.Ignore)&&ceiling.normal.y<-.3f,"Curved pavilion roof blocks upward passage through its underside");
                Check(lobby.Radius>30&&lobby.SafeSpawnPoint().y>1,"Larger marina lobby bounds and safe spawn active");
                var binding=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                typeof(IslandLobby).GetMethod("BuildFlatFloor",binding).Invoke(lobby,null);
                var gray=(GameObject)typeof(IslandLobby).GetField("flatFloor",binding).GetValue(lobby);Physics.SyncTransforms();
                try{Check(gray.GetComponent<Collider>().Raycast(new Ray(lobby.SafeSpawnPoint()+Vector3.up*2,Vector3.down),out _,4),"GameSession gray-box floor supports configured Marina spawn without art");}
                finally{gray.SetActive(false);Object.Destroy(gray);}
                var screen=lobby.GetComponent<MarinaScreen>();Check(screen&&screen.Visible,"Live Marina facade is active");
                Check(screen.Invoke("marina-modes"),"Mode card opens existing full mode picker");
                Check(!screen.Visible,"Facade yields to detail picker");yield return null;
                Check(view.InvokeChoice("marina-close"),"Detail picker can return to facade");yield return null;
                Check(screen.Invoke("marina-maps"),"Map card opens existing category browser");yield return null;
                Check(view.InvokeChoice("marina-close"),"Map browser can return");yield return null;
                foreach(var id in new[]{"marina-host","marina-join","marina-settings"})
                {
                    Check(screen.Invoke(id),id+" opens existing controls");yield return null;
                    Check(view.InvokeChoice(ArcadeBack(id)),id+" can return");yield return null;
                }
                Check(screen.Invoke("marina-host"),"Host cabinet detail opens for ray check");yield return null;
                var back=view.GetComponentsInChildren<UnityEngine.UI.Button>(true).First(b=>b.name=="marina-close-host").transform;
                view.Point(new Ray(back.position-back.forward*8,back.forward),true);
                Check(!back.gameObject.activeInHierarchy&&screen.Visible,"Actual UI ray closes only the Host cabinet from eight meters");
                yield return null;
                Check(screen.Invoke("marina-style"),"Style quick travel opens wardrobe");yield return Wait(.25f);
                Check(view.WardrobeOpen,"Wardrobe remains open at new boutique position");
                var appearance=lobby.Player.gameObject.GetComponent<IAvatarAppearance>();var before=appearance.Appearance;
                try
                {
                    Check(view.InvokeChoice("wardrobe-0"),"Existing wardrobe entry is interactive");
                    Check(appearance.Appearance.accessories!=before.accessories,"Wardrobe applies cosmetic through existing appearance contract");
                    var mirror=view.GetComponentsInChildren<UnityEngine.UI.RawImage>(true).First(x=>x.name=="Mirror image");
                    Check(mirror.texture is RenderTexture image&&image.IsCreated(),"Boutique mirror has a live rendered character texture");
                }
                finally{appearance.ApplyAppearance(before);view.SetWardrobeOpen(false);}
                yield return Wait(.25f);
                Check(screen.Visible,"Closing wardrobe restores facade");
                foreach(string name in new[]{"JOIN","HOST","MODE + MAP","WARDROBE"})
                {var backFace=view.transform.Find(name+" / readable back");Check(!backFace||!backFace.gameObject.activeInHierarchy,"Hidden "+name+" terminal has no orphan rear canvas");}
            }
            foreach(var renderer in Services.Session.Player.gameObject.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
            if(Services.Session?.SurvivorBots!=null){Services.Session.SurvivorBots.AutoFill=false;Services.Session.SurvivorBots.Running=false;Services.Session.SurvivorBots.Clear();}
            lobby.enabled=false; // Freeze population refill only for these explicitly staged cinematic captures.
            var sky=RenderSettings.skybox;GameEvents.RaiseEmoted(lobby.gameObject,"LobbyParked");
            Check(RenderSettings.skybox!=sky,"Marina releases its global sky when parked");GameEvents.RaiseEmoted(lobby.gameObject,"LobbyResumed");
            Check(RenderSettings.skybox==sky,"Marina restores its coastal lighting when resumed");
            yield return Walk(lobby,new[]{new Vector3(-17,1.3f,-23),new Vector3(-11,1.4f,-14),new Vector3(-10,1.4f,-9),new Vector3(-9.5f,1.4f,-3),new Vector3(-7.7f,1.4f,3.5f)},"arrival pier and bridge");
            yield return Walk(lobby,new[]{new Vector3(-21,1.4f,3),new Vector3(-21,4.2f,17)},"upper terrace ramp");
            StagePeople();yield return Wait(3);
            Capture(new Vector3(-20,8.8f,-22),new Vector3(0,2.7f,5),64,"Marina-Hero.png");yield return null;
            Capture(new Vector3(-24,13.5f,-27),new Vector3(0,2.8f,5),63,"Marina-Overview.png");yield return null;
            Capture(new Vector3(-8,3.25f,-12),new Vector3(-1.5f,3.4f,9.8f),74,"Marina-Arrival.png");yield return null;
            Capture(new Vector3(6,3.1f,1),new Vector3(13.2f,2.8f,7),65,"Marina-Lounge.png");yield return null;
            Capture(new Vector3(-17,3.2f,1),new Vector3(-13,3.4f,8),60,"Marina-Wardrobe.png");yield return null;
            Capture(new Vector3(-18,5.9f,12.5f),new Vector3(-10,4.9f,18),65,"Marina-Terrace.png");
            if(integrated)yield return Travel(lobby,marina);
        }
        static IEnumerator Travel(IslandLobby lobby,MayhemMarina marina)
        {
            lobby.enabled=true;lobby.SetMenu(false);
            var details=(ILobbyDetails)lobby;var setup=details.Setup;setup.population=1;details.ConfigureSetup(setup);
            Check(lobby.SelectMode("demo")&&lobby.SelectMap("castle"),"Actual lobby selects a short solo demo session");
            Check(lobby.GetComponent<MarinaScreen>().Invoke("marina-play"),"Marina PLAY requests the normal departure flow");
            float until=Time.realtimeSinceStartup+50;CastlePlaySession game;
            while(!(game=Object.FindFirstObjectByType<CastlePlaySession>())&&Time.realtimeSinceStartup<until)yield return null;
            Check(game,"PLAY reaches actual Game.unity");yield return Wait(3);
            Check(NetworkActors.Alive(game.Player)&&Services.World.Blocks.Count>0,"Actual match player and physical map remain functional");
            Check(!lobby.Player.gameObject.activeInHierarchy,"Persistent Marina player is parked during the match");
            Check(RenderSettings.skybox!=Resources.Load<Material>("MayhemMarina/MarinaSky"),"Parked Marina does not replace match sky");
            var matchWorld=Services.World;game.VisitLobby();yield return Wait(.3f);
            Check(game.VisitingLobby&&lobby.Player.gameObject.activeInHierarchy,"Match menu can visit the same Marina");
            Check(ReferenceEquals(Services.World,matchWorld),"Lobby visit preserves the running match world");
            game.ReturnToMatch();yield return null;Check(!game.VisitingLobby,"Return to match restores match control");
            MatchRuntime.Current.ReturnToLobby();until=Time.realtimeSinceStartup+35;
            while(!ReferenceEquals(Services.Session,lobby)&&Time.realtimeSinceStartup<until)yield return null;
            Check(ReferenceEquals(Services.Session,lobby)&&lobby.GetComponent<MayhemMarina>()==marina,"Round return reuses the original Marina");
            Check(lobby.Player.gameObject.activeInHierarchy&&marina.Built,"Returned Marina remains usable");
            Check(Vector3.Distance(lobby.Player.transform.position,lobby.SafeSpawnPoint())<2,"Returned player is at the supported Marina spawn");
        }
        static IEnumerator Walk(IslandLobby lobby,Vector3[] points,string label,float minHeight=.8f)
        {
            var motor=lobby.Survivor();var driver=new MarinaWalkDriver();motor.externallyDriven=true;motor.InputDriver=driver;motor.InputSuspended=false;
            motor.Place(lobby.transform.TransformPoint(points[0]),Quaternion.identity);
            for(int i=1;i<points.Length;i++)
            {
                driver.target = lobby.transform.TransformPoint(points[i]);
                float simulatedStart = Time.time, wallStart = Time.realtimeSinceStartup;
                while (Vector3.ProjectOnPlane(driver.target - motor.transform.position, Vector3.up).magnitude > .45f &&
                    Time.time < simulatedStart + 12 && Time.realtimeSinceStartup < wallStart + 35)
                    yield return null;
                File.AppendAllText(Report, $"WALK {label} at={motor.transform.position} target={driver.target} status={motor.ActionStatus} simulatedSeconds={Time.time - simulatedStart:F2}\n");
                Check(Vector3.ProjectOnPlane(driver.target-motor.transform.position,Vector3.up).magnitude<.6f,label+" waypoint "+i+" reached by actual survivor motor");
                Check(motor.transform.position.y>lobby.transform.position.y+minHeight,label+" remains above the waterline or basin floor");
            }
            motor.InputDriver=null;motor.externallyDriven=false;motor.InputSuspended=true;
        }
        static void StagePeople()
        {
            var prefab=Resources.Load<CandyPlayerRig>("CandyPlayerVisual");Check(prefab,"Existing real character rig available");
            Vector3[] feet={new(-11,1.35f,-8),new(-8.2f,1.35f,-6.3f),new(-13,1.54f,8.2f),new(-3.5f,1.88f,6.5f),new(3.5f,1.88f,6.4f),new(13.3f,1.32f,4),new(-13,4.16f,16),new(17,.39f,-8)};
            for(int i=0;i<feet.Length;i++)
            {
                var rig=Object.Instantiate(prefab);rig.name="Staged real avatar rig "+i;rig.SetColor(i%rig.style.colors.Length);rig.ownerCamera=null;
                var q=Quaternion.Euler(0,i*53,0);feet[i]+=captureOrigin;var frame=new CandyAvatarFrame{feet=feet[i],head=feet[i]+Vector3.up*1.6f,headRotation=q,scale=1};
                frame.left=new CandyHandPose{position=feet[i]+q*new Vector3(-.36f,1.06f,.14f),rotation=q,skeletonTracked=true,skeleton=CandyHandSkeleton.Rest(true,.25f)};
                frame.right=new CandyHandPose{position=feet[i]+q*new Vector3(.37f,i%3==0?1.65f:1.12f,.23f),rotation=q*Quaternion.Euler(-35,0,-15),skeletonTracked=true,skeleton=CandyHandSkeleton.Rest(false,.15f)};rig.ApplyFrame(frame,true,0);
            }
        }
        static void Capture(Vector3 eye,Vector3 target,float fieldOfView,string filename)
        {
            eye+=captureOrigin;target+=captureOrigin;
            var go=new GameObject("Marina actual Unity capture camera");var camera=go.AddComponent<Camera>();camera.enabled=false;camera.clearFlags=CameraClearFlags.Skybox;camera.fieldOfView=fieldOfView;camera.nearClipPlane=.08f;camera.farClipPlane=600;camera.allowHDR=true;camera.stereoTargetEye=StereoTargetEyeMask.None;camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            camera.GetUniversalAdditionalCameraData().renderPostProcessing=true;camera.GetUniversalAdditionalCameraData().requiresDepthTexture=true;camera.GetUniversalAdditionalCameraData().allowXRRendering=false;
            var rt=new RenderTexture(2560,1440,24);camera.targetTexture=rt;var previous=RenderTexture.active;
            try{camera.Render();RenderTexture.active=rt;var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();File.WriteAllBytes(ProjectPath.Report(filename),image.EncodeToPNG());Object.Destroy(image);File.AppendAllText(Report,"CAPTURE "+filename+" 2560x1440 actual Unity\n");}
            finally{RenderTexture.active=previous;camera.targetTexture=null;rt.Release();Object.Destroy(rt);Object.Destroy(go);}
        }
    }
    public sealed class MarinaWalkDriver : DeadlyJenga.CastleBots.ICastleSurvivorDriver
    {
        public Vector3 target;
        public DeadlyJenga.CastleBots.CastleBotCommand ReadCommand(CastleSurvivor motor,float dt)
        {var delta=Vector3.ProjectOnPlane(target-motor.transform.position,Vector3.up);return new DeadlyJenga.CastleBots.CastleBotCommand{move=delta.magnitude>.3f?delta.normalized:Vector3.zero,look=delta.normalized};}
    }
    public sealed class MayhemMarinaChecksDriver : MonoBehaviour { }
}
