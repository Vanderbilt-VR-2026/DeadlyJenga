#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using DeadlyJenga.CharacterNetwork;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.Core;
using DeadlyJenga.CastleSocial;
using DeadlyJenga.World.Hazards;

namespace DeadlyJenga.CastlePrototype
{
    // Opt-in development-player test. Inert unless launched with both explicit smoke arguments.
    public sealed partial class CrossProcessSmoke : MonoBehaviour
    {
        string folder,role;bool done;float deadline;
#if UNITY_EDITOR
        static Action<int> editorCompletion;
        static string[] editorArguments;

        public static void RunPreDemoEditorPeer(string role, string folder, string map, Action<int> completion)
        {
            editorCompletion = completion;
            if (map == "ember-wardrobe")
            {
                editorArguments = new[] { "--dj-smoke=" + role, "--dj-smoke-dir=" + folder,
                    "--dj-managed-code", "--dj-ember-wardrobe" };
                Launch();
                return;
            }
            editorArguments = new[] { "--dj-smoke=" + role, "--dj-smoke-dir=" + folder, "--dj-managed-code",
                "--dj-frame-profile", "--dj-frame-profile-match-hold", "--dj-scheduled-observation-map=" + map };
            CrossProcessFrameEvidence.StartExplicit(editorArguments);
            Launch();
        }
#endif
        static string[] SmokeArguments =>
#if UNITY_EDITOR
            editorArguments ??
#endif
            Environment.GetCommandLineArgs();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Launch()
        {
            var args=SmokeArguments;string role=args.FirstOrDefault(a=>a.StartsWith("--dj-smoke="));
            string folder=args.FirstOrDefault(a=>a.StartsWith("--dj-smoke-dir="));
            if(role==null||folder==null)return;
            var go=new GameObject(StackSolo ? "Explicit solo mixed-disaster smoke test" : "Explicit multiplayer smoke test");DontDestroyOnLoad(go);
            var test=go.AddComponent<CrossProcessSmoke>();test.role=role.Substring(11);test.folder=Path.GetFullPath(folder.Substring(15));
            Directory.CreateDirectory(test.folder);test.deadline=Time.realtimeSinceStartup+(ScaleTest||StackSolo?900:(NearbyFlow||ProductionCodeFlow)?1200:LobbyHandoff||TycoonTest||TidalTest||JunctionTest||WalledCastleTest||FullRound?600:180);
            Application.runInBackground=true;Application.logMessageReceived+=test.Log;test.StartCoroutine(test.Guard(test.Check()));
        }
        string Report=>Path.Combine(folder,role+".txt");
        string Mark(string name)=>Path.Combine(folder,name);
        void Log(string message,string trace,LogType type)
        {
            if(done||type!=LogType.Error&&type!=LogType.Exception&&type!=LogType.Assert)return;
            // Explicit deliberate disconnect can race Fusion's current cloud request.
            File.AppendAllText(Report,"ERROR "+message+"\n"+trace+"\n");
        }
        void Update(){if(!done&&Time.realtimeSinceStartup>deadline)Finish(false,"Timed out");}
        void Finish(bool ok,string message)
        {
            if(done)return;
            done=true;
            File.AppendAllText(Report,(ok?"COMPLETE ":"FAILED ")+message+"\n");
            Application.logMessageReceived-=Log;
            try { CrossProcessFrameEvidence.FinishMatchHold(); }
            finally
            {
#if UNITY_EDITOR
                if (editorCompletion != null)
                {
                    var completed = editorCompletion;
                    editorCompletion = null;
                    editorArguments = null;
                    completed(ok ? 0 : 2);
                }
                else
#endif
                    Application.Quit(ok ? 0 : 1);
            }
        }
        void Require(bool ok,string message){File.AppendAllText(Report,(ok?"PASS ":"FAIL ")+message+"\n");if(!ok)throw new Exception(message);}
        IEnumerator Until(Func<bool> condition,string message,float seconds=45,Func<string> failureDetail=null)
        {
            float until=Time.realtimeSinceStartup+seconds;
            bool passed;
            while (!(passed = condition()) && Time.realtimeSinceStartup < until) yield return null;
            Require(passed,passed||failureDetail==null?message:message+" | "+failureDetail());
        }
        IEnumerator Guard(IEnumerator root)
        {
            var work=new Stack<IEnumerator>();work.Push(root);
            while(work.Count>0&&!done)
            {
                bool next=false;object value=null;Exception error=null;
                try{next=work.Peek().MoveNext();if(next)value=work.Peek().Current;}catch(Exception e){error=e;}
                if(error!=null){Finish(false,error.ToString());yield break;}
                if(!next){(work.Pop() as IDisposable)?.Dispose();continue;}if(value is IEnumerator child){work.Push(child);continue;}yield return value;
            }
            if(!done)Finish(!File.ReadAllText(Report).Contains("ERROR "),StackSolo ? "Standalone graphical mixed-disaster run" : "Separate-process multiplayer run");
        }
        static bool WalledCastleTest => Environment.GetCommandLineArgs().Contains("--dj-walled-castle");
        static bool NearbyFlow => Environment.GetCommandLineArgs().Contains("--dj-nearby-lobby");
        static bool ProductionCodeFlow => SmokeArguments.Contains("--dj-managed-code");
        static bool LobbyHandoff => Environment.GetCommandLineArgs().Contains("--dj-lobby-handoff");
        bool ProbePoses => Environment.GetCommandLineArgs().Contains("--dj-pose-probe");
        const System.Reflection.BindingFlags PrivateField =
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;

        IEnumerator CheckPoseCadence(CastlePlaySession session, CastleFusionSession sync)
        {
            bool host = role == "host";
            object peer = null;
            System.Reflection.FieldInfo waiting = null;
            Func<float> latest;
            if (host)
            {
                var peers = (System.Collections.IDictionary)typeof(CastleFusionSession)
                    .GetField("peers", PrivateField).GetValue(sync);
                peer = peers.Values.Cast<object>().Single();
                waiting = peer.GetType().GetField("waiting");
                var lastPose = peer.GetType().GetField("lastPose");
                latest = () => (float)lastPose.GetValue(peer);
                yield return Until(() => File.Exists(Mark("pose-ready")), "Guest is ready to sample poses");
                waiting.SetValue(peer, int.MaxValue);
                File.WriteAllText(Mark("pose-hold"), "World acknowledgments held by test");
            }
            else
            {
                var poses = (Dictionary<string, float>)typeof(CastleLanSession)
                    .GetField("livePoseAt", PrivateField).GetValue(session.Network);
                latest = () => poses.Values.DefaultIfEmpty(0).Max();
                File.WriteAllText(Mark("pose-ready"), "ready");
                yield return Until(() => File.Exists(Mark("pose-hold")), "Host deliberately holds world sends");
            }

            float start = Time.unscaledTime, previous = latest(), maxGap = 0;
            int count = 0;
            try
            {
                while (Time.unscaledTime - start < 2f)
                {
                    float current = latest();
                    if (current > previous)
                    {
                        maxGap = Mathf.Max(maxGap, current - Mathf.Max(previous, start));
                        previous = current;
                        count++;
                    }
                    yield return null;
                }
                maxGap = Mathf.Max(maxGap, Time.unscaledTime - Mathf.Max(previous, start));
                if (host) Require((int)waiting.GetValue(peer) == int.MaxValue, "World stream stayed held throughout pose sample");
                File.AppendAllText(Report, $"POSE cadence samples={count} maxGapSeconds={maxGap:F3}\n");
                Require(count >= 15 && maxGap < .5f, "Fresh human poses continue while world snapshot delivery is held");
            }
            finally
            {
                if (host) waiting.SetValue(peer, 0);
            }
        }

        IEnumerator CheckLobbyHandoff()
        {
            HomeSession home=null;
            yield return Until(()=>(home=FindFirstObjectByType<HomeSession>())&&!string.IsNullOrEmpty(home.Region),"Home initializes its room connection");
            if(role=="host")
            {
                yield return Until(()=>File.Exists(Mark("guest-home")),"Both processes are ready before opening the room",360);
                home.Host();
                yield return Until(()=>IslandLobby.Current&&IslandLobby.Current.Room.IsHost&&IslandLobby.Current.CanStart,
                    "Home Host opens a normal Play lobby",65);
                var lobby=IslandLobby.Current;
                var room=lobby.Room;
                Require(lobby.SelectMode("ctf")&&lobby.SelectMap("ctf"),"Host chooses Capture the Flag and its map");
                File.WriteAllText(Mark("code-pending"),room.Code);
                File.Move(Mark("code-pending"),Mark("code"));
                yield return Until(()=>room.HumanCount==2&&File.Exists(Mark("guest-ready")),
                    "Second process receives the configured room",150);
                Require(lobby.CanLeave,"Production leave action is available to the host");
                lobby.Leave();
                yield return Until(()=>!room.Connected&&!room.Busy,
                    "Original host leaves the room",30,()=>room.Status);
                Require(IslandLobby.Current&&NetworkActors.Alive(lobby.Player),"Departing host stays in the usable local lobby");
            }
            else
            {
                File.WriteAllText(Mark("guest-home"),"ready");
                yield return Until(()=>File.Exists(Mark("code")),"Original host publishes the room code",420);
                string code=File.ReadAllText(Mark("code"));
                home.Code=code;
                home.JoinCode();
                yield return Until(()=>IslandLobby.Current&&IslandLobby.Current.Room.Connected&&
                    !IslandLobby.Current.Room.IsHost&&IslandLobby.Current.SelectedMapId=="ctf",
                    "Guest joins the same room and receives the chosen map",75);
                var lobby=IslandLobby.Current;
                var room=lobby.Room;
                var previousRunner=room.Runner;
                string identity=room.LocalLobbyId;
                Require(!lobby.CanConfigure,"Guest cannot configure the match before promotion");
                File.WriteAllText(Mark("guest-ready"),"ready");
                yield return Until(()=>room.IsHost&&room.Runner!=previousRunner&&!room.Busy&&lobby.CanStart,
                    "Guest becomes the Fusion host and can start a match",75,()=>room.Status);
                Require(room.Code==code&&room.LocalLobbyId==identity&&room.HumanCount==1&&lobby.IsHost,
                    "The new host keeps the room code, identity and control");
                Require(lobby.SelectedModeId=="ctf"&&lobby.SelectedMapId=="ctf",
                    "The selected mode and map survive the handoff");
                Require(lobby.SelectMode("hill")&&lobby.SelectMap("mode-koth"),"New host can change mode and map");
                lobby.StartOrCancel();
                CastlePlaySession session=null;
                yield return Until(()=>(session=FindFirstObjectByType<CastlePlaySession>())&&session.Network&&
                    !session.Network.IsClient&&NetworkActors.Alive(session.Player)&&Services.World?.Blocks.Count>0,
                    "New host starts and plays the next match",95);
                Require(MatchSetup.ModeId=="hill"&&MatchSetup.MapId=="mode-koth","Game uses the new host's selection");
                var leave=room.Leave();
                yield return Until(()=>leave.IsCompleted&&!room.Connected,"Promoted host disconnects cleanly",30);
            }
        }

        [Serializable] sealed class PlayAdmission
        {
            public string profile, map, mode, scene;
            public int blocks;
            public float roundSeconds;
        }

        IEnumerator CheckEmberWardrobePeer(CastlePlaySession game, bool host)
        {
            Require(game.Modes.Frame.rules.mode == GameModeKind.TeamTickets, "Team Elimination is active on both clients");
            File.AppendAllText(Report, $"Peer {role} PID={System.Diagnostics.Process.GetCurrentProcess().Id}\n");
            var sequence = new[] { AvatarSkin.Dragon, AvatarSkin.EmberDragon, AvatarSkin.Dragon };
            string botMarker = Mark("host-wardrobe-bot");
            if (host)
            {
                GameObject bot = null;
                yield return Until(() =>
                {
                    bot = game.SurvivorBots.Members.FirstOrDefault(item =>
                        item && item.GetComponent<ISocialBot>()?.NetworkId is { Length: > 0 } id &&
                        game.Modes.Frame.players.Any(row => row.id == id && row.alive && row.team >= 0));
                    return bot;
                }, "Host has a live survivor bot with an assigned team", 25);
                var avatar = bot.GetComponentInChildren<CandyPlayerAvatar>();
                Require(avatar, "Host bot has its production avatar");
                File.WriteAllText(botMarker, bot.GetComponent<ISocialBot>().NetworkId);
                for (int index = 0; index < sequence.Length; index++)
                {
                    var look = sequence[index];
                    avatar.ApplyAppearance(new AvatarAppearance { skin = look });
                    Require(avatar.Appearance.skin == look, "Host applies " + look);
                    string ack = Mark("guest-wardrobe-" + index);
                    yield return Until(() => File.Exists(ack), "Guest confirms " + look + " at step " + index, 30);
                }
                yield break;
            }

            yield return Until(() => File.Exists(botMarker), "Host selects the authoritative wardrobe bot", 25);
            string botId = File.ReadAllText(botMarker);
            var props = new MaterialPropertyBlock();
            for (int index = 0; index < sequence.Length; index++)
            {
                var look = sequence[index];
                string detail = "";
                yield return Until(() =>
                {
                    var view = FindObjectsByType<SurvivorNetworkView>(FindObjectsSortMode.None)
                        .FirstOrDefault(item => item.ActorId == botId && item.Alive && item.Visual);
                    if (!view) return false;
                    var rig = view.Visual.GetComponent<CandyPlayerRig>();
                    var appearance = view.Visual.GetComponent<CandyAvatarAttachments>();
                    var row = game.Modes.Frame.players.FirstOrDefault(item => item.id == botId);
                    if (!rig || !appearance || row == null) return false;
                    detail = $"observed={appearance.Appearance.skin}, team={row.team}, viewTeam={view.Team}";
                    var renderer = rig.bodyRenderer;
                    if (!renderer || !renderer.enabled || !renderer.sharedMesh || appearance.Appearance.skin != look ||
                        row.team < 0 || row.team != view.Team) return false;
                    if (look != AvatarSkin.EmberDragon) return true;
                    if (renderer.sharedMaterials.Length > 1) renderer.GetPropertyBlock(props, 0);
                    else renderer.GetPropertyBlock(props);
                    var tint = props.GetColor("_BaseColor");
                    detail += $", surface={tint}, expected={row.color}";
                    return Vector4.Distance(tint, row.color) < .025f;
                }, "Guest renders " + look + " from the peer packet at step " + index, 25, () => detail);
                File.AppendAllText(Report, detail + "\n");
                File.WriteAllText(Mark("guest-wardrobe-" + index), "validated");
            }
        }

        IEnumerator CheckNearbyLobby()
        {
            bool host=role=="host";
            bool emberWardrobe = SmokeArguments.Contains("--dj-ember-wardrobe");
            string scheduledMap = ScheduledObservationMap;
            if (scheduledMap != null)
                Require(ProductionCodeFlow && (host || role == "guest") && PlayApprovedMaps.Contains(scheduledMap),
                    "The scheduled observation selects managed room-code public Survival for a host and guest.");
            bool invite=Environment.GetCommandLineArgs().Contains("--dj-nearby-invite");
            Require(!ProductionCodeFlow || !NearbyFlow && !invite, "Choose either Nearby or production room-code entry");
            File.AppendAllText(Report, ProductionCodeFlow ? "ENTRY normal room code, production GO\n" : "ENTRY UDP Nearby, production GO\n");
            HomeSession home=null;
            yield return Until(()=>(home=FindFirstObjectByType<HomeSession>())&&!string.IsNullOrEmpty(home.Region),
                "Home is ready",95);
            var room=IslandRoomConnection.Instance;
            string address=null;
            if(host)
            {
                yield return Until(() => File.Exists(Mark("guest-home-nearby")),
                    "Guest Home is ready before opening the nearby room", 420);
                home.Host();
                yield return Until(()=>IslandLobby.Current&&room.IsHost&&!room.Busy&&IslandLobby.Current.CanStart,
                    "Home Host creates a playable Marina room",95,()=>room.Status);
                address=room.Code;
                File.WriteAllText(Mark("pending-code"),address);
                File.Move(Mark("pending-code"),Mark("code"));
                if (ProductionCodeFlow)
                    yield return Until(() => File.Exists(Mark("guest-code-joining")), "Guest starts normal Home room-code join", 35);
                else
                    yield return Until(() => File.Exists(Mark("guest-scanning")), "Guest started nearby search", 35);
                if(invite)IslandLobby.Current.InviteNearby();
            }
            else
            {
                File.WriteAllText(Mark("guest-home-nearby"), "ready");
                yield return Until(()=>File.Exists(Mark("code")),"Host test rendezvous is ready",240);
                address=File.ReadAllText(Mark("code"));
                if (ProductionCodeFlow)
                {
                    home.Code = address;
                    File.WriteAllText(Mark("guest-code-joining"), "ready");
                    home.JoinCode();
                }
                else
                {
                    home.DetectNearby();
                    File.WriteAllText(Mark("guest-scanning"),"ready");
                    int row=-1;
                    yield return Until(()=>
                    {
                        for(int i=0;i<home.NearbyCount;i++)
                        {
                            string title=home.NearbyTitle(i);
                            if(title.EndsWith("  "+address,StringComparison.Ordinal)&&
                                (!invite||title.StartsWith("Invite: ",StringComparison.Ordinal))){row=i;return true;}
                        }
                        return false;
                    },invite?"Home receives a nearby invite over UDP":"Home lists the real nearby room over UDP",
                        25,()=>home.Status);
                    Require(string.IsNullOrEmpty(home.Code),"No code entered in the join form");
                    home.JoinNearby(row);
                }
            }
            string LobbyState() => $"scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}, room={room.Status}, " +
                $"busy={room.Busy}, humans={room.HumanCount}, mirrors={IslandLobby.Current?.PeerCount}, transport={(room.Connected && !room.IsHost ? room.Runner.CurrentConnectionType.ToString() : "host or offline")}, home={(home ? home.Status : "closed")}";
            string lastState = null;
            bool BothInMarina()
            {
                string state = LobbyState();
                if (state != lastState)
                {
                    File.AppendAllText(Report, "Marina join: " + state + "\n");
                    lastState = state;
                }
                return IslandLobby.Current && room.Connected && !room.Busy && room.Code == address &&
                    room.HumanCount == 2 && SeesOtherHuman();
            }
            bool SeesOtherHuman() => IslandLobby.Current && room.Connected && room.Runner &&
                room.Runner.ActivePlayers.Any(player => player != room.Runner.LocalPlayer &&
                    IslandLobby.Current.TryPeerPosition(player.ToString(), out _));
            yield return Until(BothInMarina,
                "Both real Fusion clients share the same Marina room and see one another",75,LobbyState);
            File.WriteAllText(Mark(role+"-nearby-joined"),"ready");
            yield return Until(()=>File.Exists(Mark((host?"guest":"host")+"-nearby-joined")),
                "Other client confirmed joining",85,LobbyState);
            int expectedLobbyBots = 0, observedLobbyBots = -1;
            yield return Until(() =>
            {
                if (!BothInMarina()) return false;
                int population = room.Setup.population;
                int slots = population > 0 ? Mathf.Clamp(population, 1, 10) : 10;
                expectedLobbyBots = Mathf.Max(0, slots - room.HumanCount);
                observedLobbyBots = host
                    ? IslandLobby.Current.SurvivorBots?.Count ?? -1
                    : FindObjectsByType<SurvivorNetworkView>(FindObjectsSortMode.None).Count(view =>
                        view.Alive && view.ActorId?.StartsWith("lobby-bot:", StringComparison.Ordinal) == true);
                return observedLobbyBots == expectedLobbyBots;
            }, "The live Marina bot count matches the configured population and human roster", 35,
                () => $"{LobbyState()}, expected lobby bots={expectedLobbyBots}, observed={observedLobbyBots}");
            File.AppendAllText(Report, $"MARINA bots={observedLobbyBots}/{expectedLobbyBots}\n");
            if (!host)
                yield return Until(() => File.Exists(Mark("host-pressed-go")),
                    "Host opens the ready check", 40, LobbyState);
                yield return Until(() => IslandLobby.Current.CanStart && (host || scheduledMap == null && !emberWardrobe ||
                    IslandLobby.Current.GamePhase is RoomGamePhase.Selected or RoomGamePhase.WaitingReady),
                "Play's Marina GO button is available for the current ready stage", 35,
                () => LobbyState()+" | "+room.GetComponent<RoomGameExperience>()?.GameStatus);
            if (host && emberWardrobe) IslandLobby.Current.StartPlay("teamtickets", "castle");
            else if (host && scheduledMap != null) IslandLobby.Current.StartPlay("survival", scheduledMap);
            else IslandLobby.Current.StartOrCancel();
            if (host) File.WriteAllText(Mark("host-pressed-go"), "ready");
            const int matchEntryTimeout = 125;
            CastlePlaySession game=null;
            double previous = Time.realtimeSinceStartupAsDouble;
            double nextTrace = previous;
            double longestFrame = 0;
            bool SeesMatchHuman() => game && game.Network && room.Connected && room.Runner &&
                room.Runner.ActivePlayers.Any(player => player != room.Runner.LocalPlayer &&
                    game.Network.ParticipantTransform(player.ToString())?.GetComponent<SurvivorNetworkView>()?.Alive == true);
            string MatchState()
            {
                var flow = room.GetComponent<RoomGameExperience>();
                var fusion = game ? game.GetComponent<CastleFusionSession>() : null;
                var network = game && game.Network ? game.Network : null;
                var frame = game && game.Modes ? game.Modes.Frame : null;
                float now = Time.unscaledTime;
                string delivery = fusion && fusion.IsHost
                    ? $"worldRetries={fusion.WorldReceiptRetries}, pendingWorldAckAge={fusion.OldestPendingWorldAckSeconds:F1}"
                    : $"lastWorldReceiveAge={now - fusion?.LastWorldReceivedAt:F1}, lastWorldApplyAge={now - fusion?.LastWorldAppliedAt:F1}, lastHostPoseAge={now - fusion?.LastHostPoseAt:F1}";
                return $"{LobbyState()}, map={MatchSetup.MapId}, flow={flow?.GamePhase} ({flow?.GameStatus}), " +
                    $"sceneVersion={(room.Runner ? room.Runner.SceneInfo.Version.ToString() : "none")}, " +
                    $"round={frame?.phase}, elapsed={frame?.elapsed:F1}, remaining={frame?.remaining:F1}, worldPending={network?.WaitingForWorld}, " +
                    $"gameHumans={network?.HumanCount}, otherAvatar={SeesMatchHuman()}, blocks={Services.World?.Blocks.Count}, " +
                    $"fullWorld={fusion?.WorldFullTransfersSubmitted}, deltaWorld={fusion?.WorldDeltaTransfersSubmitted}, " +
                    delivery + ", " +
                    $"bundles={fusion?.HotpathBundlesSubmitted}, flushFailures={fusion?.HotpathFlushFailures}, " +
                    $"longestFrameMs={longestFrame * 1000:F0}";
            }
            yield return Until(() =>
            {
                double now = Time.realtimeSinceStartupAsDouble;
                longestFrame = Math.Max(longestFrame, now - previous);
                previous = now;
                game = FindFirstObjectByType<CastlePlaySession>();
                if (now >= nextTrace)
                {
                    nextTrace = now + 5;
                    File.AppendAllText(Report, $"PLAY {DateTime.UtcNow:O} {MatchState()}\n");
                }
                return game && game.Network && !game.Network.WaitingForWorld && game.Modes &&
                    Services.World?.Blocks.Count > 0 && NetworkActors.Alive(game.Player) &&
                    game.Experience == GameExperience.Game && game.GamePhase == RoomGamePhase.Playing &&
                    !string.IsNullOrEmpty(game.ProfileId) && game.Modes.Frame.phase == RoundPhase.Playing &&
                    MatchSetup.SelectedMap?.scenePath == game.gameObject.scene.path &&
                    room.Connected && room.HumanCount == 2 && game.Network.HumanCount == 2 && room.Code == address &&
                    SeesMatchHuman();
            }, "This client enters the real Play round with the world and other avatar ready", matchEntryTimeout, MatchState);
            File.AppendAllText(Report, "MATCH READY " + MatchState() + "\n");
            using var scheduled = scheduledMap == null ? null : new ScheduledDisasterObserver(this, game, host);
            var rules = game.Modes.Frame.rules;
            var localAdmission = new PlayAdmission
            {
                profile = game.ProfileId,
                map = MatchSetup.MapId,
                mode = MatchSetup.ModeId,
                scene = game.gameObject.scene.path,
                blocks = Services.World.Blocks.Count,
                roundSeconds = rules.roundSeconds
            };
            Require(localAdmission.roundSeconds > 0 && !float.IsInfinity(localAdmission.roundSeconds),
                "The active playlist round has a valid configured duration");
            string marker = Mark(role + "-nearby-playing");
            string localJson = JsonUtility.ToJson(localAdmission);
            File.WriteAllText(marker + ".pending", localJson);
            File.Move(marker + ".pending", marker);
            string otherMarker = Mark((host ? "guest" : "host") + "-nearby-playing");
            yield return Until(() => File.Exists(otherMarker),
                "Both clients independently confirmed admission to the production round", matchEntryTimeout, MatchState);
            string otherJson = File.ReadAllText(otherMarker);
            var otherAdmission = JsonUtility.FromJson<PlayAdmission>(otherJson);
            Require(otherAdmission != null && localAdmission.profile == otherAdmission.profile &&
                localAdmission.map == otherAdmission.map && localAdmission.mode == otherAdmission.mode &&
                localAdmission.scene == otherAdmission.scene && localAdmission.blocks == otherAdmission.blocks &&
                Mathf.Approximately(localAdmission.roundSeconds, otherAdmission.roundSeconds),
                $"Both peers match the live managed profile, map, mode, scene, blocks and round length | local={localJson} peer={otherJson}");
            if (emberWardrobe)
            {
                yield return CheckEmberWardrobePeer(game, host);
                yield break;
            }
            // Unity's catch-up cap can make a heavy but active simulation run slower than wall time.
            const float stalledClockSeconds = 60f;
            float resultsTimeout = Mathf.Clamp(3f * (rules.roundSeconds + rules.victorySeconds) + 180f, 480f, 2400f);
            deadline = Mathf.Max(deadline, Time.realtimeSinceStartup + resultsTimeout + 185f);
            File.AppendAllText(Report, $"WAIT RESULTS matchSeconds={rules.roundSeconds:F1}, timeoutSeconds={resultsTimeout:F1}, stalledClockSeconds={stalledClockSeconds:F1}\n");
            double lastProgress = Time.realtimeSinceStartupAsDouble;
#if UNITY_EDITOR
            bool preDemo = editorCompletion != null;
            if (preDemo) CrossProcessFrameEvidence.BeginMatchHold(out _, out _);
#endif
            nextTrace = lastProgress + 30;
            var observedPhase = RoundPhase.Playing;
            float bestElapsed = -1f, bestVictoryRemaining = float.PositiveInfinity;
            yield return Until(() =>
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (now >= nextTrace)
                {
                    nextTrace = now + 30;
                    File.AppendAllText(Report, $"ROUND {DateTime.UtcNow:O} {MatchState()}\n");
                }
                if (!room.Connected || room.HumanCount != 2 || room.Code != address)
                    Require(false, "The pair lost its shared room before results | " + MatchState());
                var current = game && game.Modes ? game.Modes.Frame : null;
                scheduled?.Sample();
#if UNITY_EDITOR
                if (preDemo)
                    CrossProcessFrameEvidence.ObserveMatchFrame(now, Time.unscaledDeltaTime * 1000d);
#endif
                if (current?.phase == RoundPhase.Results) return true;
                if (current != null)
                {
                    if (current.phase > observedPhase)
                    {
                        observedPhase = current.phase;
                        lastProgress = now;
                    }
                    if (current.phase == RoundPhase.Playing && current.elapsed > bestElapsed + .1f)
                    {
                        bestElapsed = current.elapsed;
                        lastProgress = now;
                    }
                    if (current.phase == RoundPhase.Victory && current.remaining < bestVictoryRemaining - .1f)
                    {
                        bestVictoryRemaining = current.remaining;
                        lastProgress = now;
                    }
                }
                if (now - lastProgress >= stalledClockSeconds)
                    Require(false, $"The round clock made no progress for {now - lastProgress:F1}s | " + MatchState());
                return false;
            }, "This client reaches the full Play round results in the same room", resultsTimeout, MatchState);
            scheduled?.CheckCoverage();
            scheduled?.Dispose();
            File.AppendAllText(Report, "MATCH RESULTS " + MatchState() + "\n");
            yield return Until(BothInMarina,
                "Guest follows host back to Marina without disconnecting",90,()=>room.Status);
            File.WriteAllText(Mark(role+"-nearby-returned"),"ready");
            yield return Until(()=>File.Exists(Mark((host?"guest":"host")+"-nearby-returned")),
                "Both clients confirm the return",90,LobbyState);
        }

        // N-player join: one host (--dj-smoke=host) and N-1 guests (--dj-smoke=guestK). Each process
        // holds the room for --dj-scale-seconds once everyone is in, then leaves.
        static bool ScaleTest => Environment.GetCommandLineArgs().Contains("--dj-scale");
        static int ScaleArg(string name, int fallback)
        {
            foreach (var arg in Environment.GetCommandLineArgs())
                if (arg.StartsWith(name + "=") && int.TryParse(arg.Substring(name.Length + 1), out int value)) return value;
            return fallback;
        }

        IEnumerator CheckScale()
        {
            int players = ScaleArg("--dj-scale-players", 2);
            float holdSeconds = ScaleArg("--dj-scale-seconds", 60);
            bool host = role == "host";
            if (StackEnabled)
                Require(players == 2 && (host || role == "guest1") && MatchTest && !VipMatch &&
                    !BotsAfterWorldReady && !EarlyMatchLaunch && PlayApprovedMaps.Contains(StackMap) &&
                    Environment.GetCommandLineArgs().Contains("--dj-frame-profile") &&
                    Environment.GetCommandLineArgs().Contains("--dj-frame-profile-match-hold"),
                    "Mixed stack needs two peers, a Play Approved map, ordinary Demo match, and frame hold flags");
            HomeSession home = null;
            yield return Until(() => (home = FindFirstObjectByType<HomeSession>()) && !string.IsNullOrEmpty(home.Region),
                "Home initializes its room connection", 90);
            var room = IslandRoomConnection.Instance;
            if (host)
            {
                if (MatchTest && VipPlaylist)
                {
                    home.Host();
                    yield return Until(()=>IslandLobby.Current && room.IsHost && room.CanConfigure && RoomGameExperience.Current,
                        "Home Host enters the player lobby",90);
                    Require(IslandLobby.Current.SelectMode("vip"), "Player lobby accepts VIP selection");
                    yield return Until(()=>IslandLobby.Current.SelectedModeId=="vip","Player lobby selects VIP",30);
                    Require(IslandLobby.Current.SelectMap(VipPlaylistMap), "Player lobby accepts Castle selection");
                    yield return Until(()=>IslandLobby.Current.SelectedMapId==VipPlaylistMap,"Player lobby selects Castle",30);
                }
                else if (MatchTest)
                {
                    // Same entry as the Tycoon run: a local lobby first, then Host from its terminal.
                    home.Demo();
                    yield return Until(() => IslandLobby.Current && NetworkActors.Alive(IslandLobby.Current.Player), "Host enters usable lobby", 90);
                    var opened = room.Host();
                    yield return Until(() => opened.IsCompleted && room.IsHost && !room.Busy, "Host opens a Fusion room", 90, () => room.Status);
                    int population = BotsAfterWorldReady ? 1 : players + ScaleArg("--dj-match-bots", VipMatch ? 10 : 8);
                    yield return ChooseScaleMatch(IslandLobby.Current, population);
                }
                else
                {
                    home.Host();
                    yield return Until(() => IslandLobby.Current && room.IsHost && !room.Busy, "Host opens a Fusion room", 90, () => room.Status);
                }
                File.WriteAllText(Mark("scale-code-temp"), room.Code);
                File.Move(Mark("scale-code-temp"), Mark("scale-code"));
            }
            else
            {
                yield return Until(() => File.Exists(Mark("scale-code")), "Host publishes the room code", 180);
                home.Code = File.ReadAllText(Mark("scale-code"));
                home.JoinCode();
                yield return Until(() => IslandLobby.Current && room.Connected && !room.IsHost && !room.Busy,
                    "Guest joins the room", 120, () => room.Status);
            }
            yield return Until(() => room.Connected && room.HumanCount == players,
                $"Room reaches {players} humans", 240, () => $"humans={room.HumanCount}; status={room.Status}");
            File.AppendAllText(Report, $"SCALE joined humans={room.HumanCount} of {players}\n");
            if (MatchTest)
            {
                if (EarlyMatchLaunch)
                {
                    Require(!ProductionBotFill && !BotsAfterWorldReady, "Early launch is only for the synthetic burst");
                    File.AppendAllText(Report, "MATCH synthetic early launch after Fusion membership\n");
                }
                else
                {
                    int liveViews = 0;
                    bool MarinaReady()
                    {
                        var lobby = IslandLobby.Current;
                        if (!lobby || UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "Lobby" ||
                            !NetworkActors.Alive(lobby.Player) || !room.Connected || room.Busy || !room.Runner ||
                            room.HumanCount != players || host && !lobby.CanStart)
                            return false;
                        liveViews = 0;
                        foreach (var player in room.Runner.ActivePlayers)
                        {
                            if (player == room.Runner.LocalPlayer) continue;
                            var root = lobby.ParticipantRoot(player.ToString());
                            if (root && root.TryGetComponent<SurvivorNetworkView>(out var view) && view.Alive && view.Visual)
                                liveViews++;
                        }
                        return liveViews == players - 1;
                    }
                    string MarinaState() =>
                        $"scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}; humans={room.HumanCount}; mirrors={IslandLobby.Current?.PeerCount}; liveViews={liveViews}; status={room.Status}";
                    yield return Until(MarinaReady, "Marina is active and all other human avatars are visible", 90, MarinaState);
                    var ready = Mark(role + "-scale-marina-ready");
                    File.WriteAllText(ready + ".pending", room.Code);
                    File.Move(ready + ".pending", ready);
                    if (host)
                    {
                        int readyPlayers = 0;
                        double nextReadinessCheck = 0;
                        yield return Until(() =>
                        {
                            double now = Time.realtimeSinceStartupAsDouble;
                            if (now < nextReadinessCheck) return false;
                            nextReadinessCheck = now + .25;
                            readyPlayers = Directory.EnumerateFiles(folder, "*-scale-marina-ready")
                                .Count(path => File.ReadAllText(path) == room.Code);
                            return readyPlayers == players && MarinaReady();
                        }, "All players confirm the same ready Marina before launch", 90,
                            () => $"ready={readyPlayers}/{players}; {MarinaState()}");
                    }
                }
                if (VipMatch) yield return CheckVipMatch(room,players,ScaleArg("--dj-match-bots",10),holdSeconds);
                else yield return CheckMatch(room, players, ScaleArg("--dj-match-bots", 8), holdSeconds);
            }
            else
            {
                float holdUntil = Time.realtimeSinceStartup + holdSeconds;
                int minHumans = int.MaxValue, drops = 0;
                while (Time.realtimeSinceStartup < holdUntil)
                {
                    yield return new WaitForSeconds(1f);
                    int humans = room.HumanCount;
                    minHumans = Mathf.Min(minHumans, humans);
                    if (!room.Connected) drops++;
                }
                File.AppendAllText(Report, $"SCALE held minHumans={minHumans} disconnectedSeconds={drops}\n");
                Require(drops == 0 && minHumans == players, $"Room held {players} humans for {holdSeconds:F0}s without drops");
            }
            // Each player starts its hold after local readiness, so loading skews the end times.
            var complete = Mark(role + "-scale-hold-complete");
            string holdRecord = StackEnabled ? stackReceipt : VipMatch ? string.Join("\n", vipSamples) : "ready";
            if(VipRoundResult)holdRecord+="\n"+vipResultRecord;
            File.WriteAllText(complete + ".pending",holdRecord);
            File.Move(complete + ".pending", complete);
            int completed = 0;
            double nextCheck = 0;
            yield return Until(() =>
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (now >= nextCheck)
                {
                    completed = Directory.EnumerateFiles(folder, "*-scale-hold-complete").Count();
                    nextCheck = now + .25;
                }
                return completed == players;
            },
                $"All {players} players finish their local holds before any deliberate leave", 90);
            if (VipMatch)
            {
                var agreed=new HashSet<string>(vipSamples,StringComparer.Ordinal);
                foreach(var path in Directory.EnumerateFiles(folder,"*-scale-hold-complete"))
                {
                    var peerRecords=File.ReadAllLines(path);
                    agreed.IntersectWith(peerRecords);
                    if(VipRoundResult)Require(peerRecords.Contains(vipResultRecord),"Peer reports the same VIP round and winning team");
                }
                Require(agreed.Count>=3,$"VIP teams and designated actor IDs agree across peers in {agreed.Count} distinct simulation seconds");
            }
            if (StackEnabled)
            {
                var records = Directory.EnumerateFiles(folder, "*-scale-hold-complete").Select(File.ReadAllLines).ToArray();
                Require(records.Length == 2 && records.All(record => record.Length == 4 && record[0] == records[0][0]),
                    "Both peers report the same room, map, tier, world block count and original bot roster");
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                double shared = records.Min(record => double.Parse(record[2], culture)) -
                    records.Max(record => double.Parse(record[1], culture));
                Require(shared >= .2, $"Both peers independently observed the same active mixed window for {shared:F2} match seconds");
                string code = room.Code;
                if (host) Require(room.ReturnMatchToLobby(), "Host requests normal return to the shared lobby");
                yield return Until(() => room.Connected && room.Code == code && IslandLobby.Current && room.HumanCount == 2,
                    "Peer returns to the original two-player room after the mixed match", 90);
                string returned = Mark(role + "-mixed-lobby-returned");
                File.WriteAllText(returned + ".pending", code);
                File.Move(returned + ".pending", returned);
                string otherReturned = Mark((host ? "guest1" : "host") + "-mixed-lobby-returned");
                yield return Until(() => File.Exists(otherReturned) && File.ReadAllText(otherReturned) == code,
                    "Both peers confirm lobby return before leaving", 45);
            }
            var leave = room.Leave();
            yield return Until(() => leave.IsCompleted, "Process leaves the room", 30);
        }

        // Match run: host starts Demo on Castle with a fixed bot count, then both processes hold the round.
        static bool MatchTest => Environment.GetCommandLineArgs().Contains("--dj-match");
        static bool BotsAfterWorldReady => Environment.GetCommandLineArgs().Contains("--dj-match-bots-after-ready");
        static bool ProductionBotFill => Environment.GetCommandLineArgs().Contains("--dj-match-production-bot-fill");
        static bool EarlyMatchLaunch => Environment.GetCommandLineArgs().Contains("--dj-match-early-launch");

        // Chosen while the host is alone: a joined guest standing in a lobby slot blocks terminal changes.
        const string VipPlaylistMap = "mode-walled-castle";
        static bool VipPlaylist => Environment.GetCommandLineArgs().Contains("--dj-vip-playlist");
        static bool VipMatch => VipPlaylist || Environment.GetCommandLineArgs().Contains("--dj-vip-match");
        static bool VipRoundResult => VipMatch && Environment.GetCommandLineArgs().Contains("--dj-vip-round-result");
        string vipResultRecord;
        readonly List<string> vipSamples=new List<string>();

        IEnumerator ChooseScaleMatch(IslandLobby lobby, int population)
        {
            MatchSetup.BotTarget = population;
            yield return Until(() => lobby.CanConfigure, "Host terminal is configurable", 60,
                () => $"canStart={lobby.CanStart} status={IslandRoomConnection.Instance.Status}");
            string mode=VipMatch?"vip":"demo", map=StackMap ?? (VipMatch?"mode-tickets":"castle");
            lobby.SelectMode(mode);
            yield return Until(() => lobby.SelectedModeId == mode, "Terminal selects "+mode, 30);
            lobby.SelectMap(map);
            yield return Until(() => lobby.SelectedMapId == map, "Terminal selects "+map, 30);
        }

        IEnumerator CheckVipMatch(IslandRoomConnection room,int humans,int bots,float seconds)
        {
            if(room.IsHost)IslandLobby.Current.StartOrCancel();
            CastlePlaySession session=null;
            float nextSample=0;
            string lastAdmission=null;
            bool VipRoundReady()
            {
                float now=Time.realtimeSinceStartup;
                if(now<nextSample)return false;
                nextSample=now+.25f;
                if(!session)session=FindFirstObjectByType<CastlePlaySession>();
                var frame=session && session.Modes ? session.Modes.Frame : null;
                bool worldReady=session && session.Network && !session.Network.WaitingForWorld;
                int botCount=0;
                if(frame?.players!=null)
                    foreach(var player in frame.players)if(player.bot)botCount++;
                string observation=$"connected={room.Connected} roomHumans={room.HumanCount} session={(bool)session} worldReady={worldReady} "+
                    $"mode={frame?.rules?.mode} phase={frame?.phase} actors={frame?.players?.Length} bots={botCount}/{bots} lobbyPopulation={MatchSetup.BotTarget}";
                if(observation!=lastAdmission)
                {
                    File.AppendAllText(Report,"VIP admission "+observation+"\n");
                    lastAdmission=observation;
                }
                return worldReady && frame?.rules?.mode==GameModeKind.Vip && frame.phase==RoundPhase.Playing && botCount==bots;
            }
            string AdmissionDetails()
            {
                var flow=RoomGameExperience.Current;
                var population=session ? session.SurvivorBots : null;
                int replicas=FindObjectsByType<SurvivorNetworkView>(FindObjectsSortMode.None).Count(view=>view.IsBot && !view.IsEnemy);
                return $"{lastAdmission} profile={flow?.ProfileId} gameStatus={flow?.GameStatus} botStatus={population?.Status} "+
                    $"targetPopulation={population?.TargetPopulation} localBots={population?.Count} remoteBotViews={replicas}";
            }
            yield return Until(VipRoundReady,"VIP round starts with requested bot population",150,AdmissionDetails);
            if(VipPlaylist)Require(RoomGameExperience.Current && RoomGameExperience.Current.ProfileId=="play:vip/"+VipPlaylistMap,
                "Both players enter the curated VIP profile");
            vipSamples.Clear();
            vipResultRecord=null;
            string roundEpoch=session.Modes.Frame.eliminationEpoch;
            int lastSecond=-1;
            double end=Time.realtimeSinceStartupAsDouble+seconds;
            // Full-round coverage leaves the playlist timer and all damage sources under gameplay control.
            bool observeResult=VipRoundResult;
            if(observeResult)end+=Math.Max(120,session.Modes.Frame.rules.roundSeconds*3);
            while(Time.realtimeSinceStartupAsDouble<end)
            {
                if(!room.Connected || room.HumanCount!=humans) Require(false,"VIP peers remain connected");
                var frame=session.Modes.Frame;
                if(observeResult && (frame.phase==RoundPhase.Victory || frame.phase==RoundPhase.Results))
                {
                    Require(frame.eliminationEpoch==roundEpoch && !string.IsNullOrEmpty(roundEpoch),"VIP result belongs to the observed round");
                    var blue=frame.players.Single(p=>p.team==0 && p.isVip);
                    var red=frame.players.Single(p=>p.team==1 && p.isVip);
                    float blueHealth=blue.alive && !blue.dying ? blue.health : 0;
                    float redHealth=red.alive && !red.dying ? red.health : 0;
                    int expected=blueHealth==redHealth ? -1 : blueHealth>redHealth ? 0 : 1;
                    Require(frame.winnerTeam==expected && (expected>=0 || frame.winner=="Draw"),
                        $"VIP result team={frame.winnerTeam} agrees with VIP health blue={blueHealth} red={redHealth}");
                    vipResultRecord=$"result|{roundEpoch}|{frame.winnerTeam}";
                    break;
                }
                int tick=Mathf.FloorToInt(frame.elapsed);
                if(frame.phase==RoundPhase.Playing && tick!=lastSecond)
                {
                    lastSecond=tick;
                    var vips=frame.players.Where(p=>p.isVip).OrderBy(p=>p.team).ToArray();
                    Require(vips.Length==2 && vips[0].team==0 && vips[1].team==1 &&
                        !string.IsNullOrEmpty(vips[0].id) && !string.IsNullOrEmpty(vips[1].id) && vips[0].id!=vips[1].id,
                        $"One designated VIP per team at simulation second {tick}");
                    vipSamples.Add($"{frame.eliminationEpoch}|{tick}|{vips[0].id}|{vips[1].id}");
                }
                yield return null;
            }
            if(observeResult)Require(vipResultRecord!=null,"Observed the ordinary VIP round result before timeout");
            Require(vipSamples.Count>=3,"Observed live VIP designations across the match");
        }

        IEnumerator CheckMatch(IslandRoomConnection room, int players, int bots, float seconds)
        {
            CrossProcessFrameEvidence.BeginAdmission();
            bool host = role == "host";
            var lobby = IslandLobby.Current;
            if (host) lobby.StartOrCancel();
            CastlePlaySession session = null;
            yield return Until(() => (session = FindFirstObjectByType<CastlePlaySession>()) && NetworkActors.Alive(session.Player)
                && session.Network && !session.Network.WaitingForWorld, "Room transitions to a Castle match", 150, () => $"room={room.Status}");
            var fusion = session.GetComponent<CastleFusionSession>();
            Require(fusion, "Castle has the Fusion session for the independent peer check");
            bool GuestSeesBots(int expected) => fusion.Demo.survivors == expected &&
                FindObjectsByType<SurvivorNetworkView>(FindObjectsSortMode.None)
                    .Count(view => view.IsBot && !view.IsEnemy) == expected;
            Require(!BotsAfterWorldReady || !ProductionBotFill, "Select one bot startup scenario");
            if (BotsAfterWorldReady)
            {
                Require(bots > 0 && players == 2, "Post-admission bot load requires two humans and a positive bot count");
                File.AppendAllText(Report, $"MATCH post-admission bot load: 0 then {bots} bots\n");
                if (host)
                {
                    session.SurvivorBots.AutoFill = false;
                    Require(session.SurvivorBots.Count == 0, "Host reaches the world with zero survivor bots");
                    yield return Until(() => room.Connected && room.HumanCount == players &&
                        File.Exists(Mark("guest-match-world-ready")),
                        "Guest admits the zero-bot world before the host adds bots", 100, () => room.Status);
                }
                else
                {
                    yield return Until(() => room.Connected && room.HumanCount == players && GuestSeesBots(0),
                        "Guest admits the zero-bot world with both humans", 100, () => room.Status);
                    File.WriteAllText(Mark("guest-match-world-ready"), "Guest usable world confirmed at zero bots");
                }
            }
            if (ProductionBotFill)
                File.AppendAllText(Report, $"MATCH production bot fill: target={bots} bots with {players} humans\n");
            if (host && ProductionBotFill)
            {
                var population = session.SurvivorBots;
                Require(bots > 0 && population.AutoFill && population.TargetPopulation == players + bots,
                    "Production bot manager starts with the requested total population");
                yield return Until(() => room.Connected && room.HumanCount == players && population.Count == bots,
                    $"Production manager fills {bots} host bots", 100,
                    () => $"bots={population.Count}; humans={room.HumanCount}; target={population.TargetPopulation}");
            }
            else if (host)
            {
                var population = session.SurvivorBots;
                int prefill = population.Count;
                double startSpawn = Time.realtimeSinceStartupAsDouble;
                population.AutoFill = false;
                population.Clear();
                double clearMilliseconds = (Time.realtimeSinceStartupAsDouble - startSpawn) * 1000;
                var spawnMilliseconds = new List<string>(bots);
                for (int i = 0; i < bots; i++)
                {
                    double spawnAt = Time.realtimeSinceStartupAsDouble;
                    bool spawned = population.SpawnOne();
                    double milliseconds = (Time.realtimeSinceStartupAsDouble - spawnAt) * 1000;
                    spawnMilliseconds.Add(FormattableString.Invariant($"{i + 1}:{milliseconds:F1}:{(spawned ? 1 : 0)}"));
                }
                File.AppendAllText(Report, FormattableString.Invariant(
                    $"SPAWN BURST frame={Time.frameCount} prefill={prefill} target={bots} clearMs={clearMilliseconds:F1} totalMs={(Time.realtimeSinceStartupAsDouble - startSpawn) * 1000:F1} bySpawnIndexMsSuccess={string.Join(",", spawnMilliseconds)}\n"));
                Require(population.Count == bots, $"Host spawns {bots} bots");
            }
            else
            {
                yield return Until(() => GuestSeesBots(bots), $"Guest sees {bots} replicated survivor bots", 60);
            }
            File.AppendAllText(Report, $"MATCH started role={role} bots={(host ? session.SurvivorBots.Count : fusion.Demo.survivors)} humans={room.HumanCount}\n");

            var start = new Dictionary<string, (int instance, Vector3 position)>(StringComparer.Ordinal);
            var moved = new HashSet<string>(StringComparer.Ordinal);
            var visibleOriginals = new HashSet<string>(StringComparer.Ordinal);
            bool recordingStart = true;
            bool sameCohort = true;
            void SampleBot(string id, int instance, Vector3 position)
            {
                if (!string.IsNullOrEmpty(id))
                {
                    if (recordingStart && !start.ContainsKey(id)) start.Add(id, (instance, position));
                    if (start.TryGetValue(id, out var origin) && origin.instance == instance && visibleOriginals.Add(id))
                    {
                        if ((position - origin.position).sqrMagnitude > 1f) moved.Add(id);
                        return;
                    }
                }
                sameCohort = false;
            }
            void SampleBots()
            {
                visibleOriginals.Clear();
                if (!session) { sameCohort = false; return; }
                if (host)
                {
                    foreach (var bot in session.SurvivorBots.Members)
                        if (bot) SampleBot(bot.GetComponent<ISocialBot>()?.NetworkId ??
                            bot.GetComponent<IModeActor>()?.ActorId, bot.GetInstanceID(), bot.transform.position);
                }
                else
                {
                    foreach (var view in FindObjectsByType<SurvivorNetworkView>(FindObjectsSortMode.None))
                        if (view.IsBot && !view.IsEnemy) SampleBot(view.ActorId, view.GetInstanceID(), view.transform.position);
                }
                if (visibleOriginals.Count != bots) sameCohort = false;
            }
            SampleBots();
            recordingStart = false;
            if (StackEnabled)
            {
                yield return CheckMixedStack(room, session, bots, SampleBots, () => start.Keys);
                Require(sameCohort, $"The original {bots} bot replicas remained present through the stacked phases on {role}");
                if (bots > 0) Require(moved.Count > 0, $"{moved.Count}/{bots} original bots moved on {role}");
                yield break;
            }
            var times = new List<double>(4000);
            int disconnected = 0, hitchSeconds = 0, minHumans = room.HumanCount;
            double previous = CrossProcessFrameEvidence.BeginMatchHold(out double setupMs, out double admissionCloseMs), end = previous + seconds, nextSecond = previous + 1;
            double worstInSecond = 0;
            while (previous < end)
            {
                yield return null;
                double now = Time.realtimeSinceStartupAsDouble, ms = (now - previous) * 1000;
                times.Add(ms);
                CrossProcessFrameEvidence.ObserveMatchFrame(now, ms);
                worstInSecond = System.Math.Max(worstInSecond, ms);
                previous = now;
                if (now >= nextSecond)
                {
                    nextSecond += 1;
                    if (!room.Connected) disconnected++;
                    if (worstInSecond >= 100) hitchSeconds++;
                    minHumans = Mathf.Min(minHumans, room.HumanCount);
                    SampleBots();
                    worstInSecond = 0;
                }
            }
            CrossProcessFrameEvidence.FinishMatchHold();
            if (setupMs >= 0 && times.Count > 0)
                File.AppendAllText(Report, FormattableString.Invariant($"MATCH profile boundary setupBeforeHoldMs={setupMs:F3} admissionCloseInsideFirstFrameMs={admissionCloseMs:F3} firstFrameWallMs={times[0]:F3}\n"));
            SampleBots();
            var sorted = times.OrderBy(ms => ms).ToArray();
            double Percentile(float fraction) => sorted[Mathf.Clamp(Mathf.CeilToInt(sorted.Length * fraction) - 1, 0, sorted.Length - 1)];
            File.AppendAllText(Report, $"FRAMES match n={times.Count} p50={Percentile(.5f):F1}ms p95={Percentile(.95f):F1}ms p99={Percentile(.99f):F1}ms max={sorted.Last():F1}ms >=100ms={times.Count(ms => ms >= 100)}\n");
            File.WriteAllLines(Path.Combine(folder, role + "-match-frames-ms.txt"), times.Select(ms => ms.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)));
            File.AppendAllText(Report, $"MATCH held seconds={seconds:F0} bots={(host ? session.SurvivorBots.Count : fusion.Demo.survivors)} botsMoved={moved.Count}/{start.Count} minHumans={minHumans} disconnectedSeconds={disconnected} hitchSeconds={hitchSeconds}\n");
            Require(disconnected == 0 && minHumans == players, $"Match held {players} humans for {seconds:F0}s without drops");
            if (Environment.GetCommandLineArgs().Contains("--dj-frame-profile-match-hold"))
            {
                Require(sameCohort, $"Same {bots} original bots observed throughout the sampled match on {role}");
                Require(moved.Count == bots, $"All {bots} original bots move on {role} during the match");
            }
            else if (bots > 0) Require(moved.Count > 0, $"Visible bots move on {role} during the match");
        }


        static readonly string[] StackIds = { "Tsunami", "Tornado", "Earthquake" };
        const string StackMapPrefix = "--dj-mixed-stack-map=";
        static string StackMap => Environment.GetCommandLineArgs().FirstOrDefault(arg => arg.StartsWith(StackMapPrefix, StringComparison.Ordinal))
            ?.Substring(StackMapPrefix.Length);
        static bool StackEnabled => StackMap != null;
        static MapDisasterTier StackTier => Environment.GetCommandLineArgs().Contains("--dj-mixed-stack-high")
            ? MapDisasterTier.High : MapDisasterTier.Low;
        string stackReceipt;

        bool StartStackHazard(CastlePlaySession session, GameObject prefab, int index, out float reach)
        {
            var parameters = DemoDisasters.Parameters(prefab);
            var values = parameters.Select(parameter => parameter.initial).ToArray();
            MapDisasterProfile.ApplyMatchTier(prefab, StackTier, parameters, values);
            reach = 0;
            for (int p = 0; p < parameters.Count; p++)
            {
                if (parameters[p].id == "warning") values[p] = parameters[p].min;
                if (parameters[p].id == "reach") reach = values[p];
            }
            var random = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(61429 + index);
                return DemoDisasters.ExecuteForMode(session, prefab.name, values);
            }
            finally { UnityEngine.Random.state = random; }
        }

        static bool StackWaveInBounds(WaveFrame wave, Bounds bounds, float lead)
        {
            if (!wave.active || wave.warningRemaining > 0 || wave.height <= 0) return false;
            var direction = wave.direction;
            float offset = Vector3.Dot(wave.center - bounds.center, direction);
            float extent = Mathf.Abs(direction.x) * bounds.extents.x + Mathf.Abs(direction.z) * bounds.extents.z;
            return offset + wave.depth * .5f + wave.speed * lead >= -extent && offset - wave.depth * .5f <= extent;
        }

        IEnumerator CheckMixedStack(IslandRoomConnection room, CastlePlaySession session, int bots,
            Action sampleBots, Func<IEnumerable<string>> originalBotIds, bool solo = false)
        {
            bool host = solo || role == "host";
            var world = Services.World;
            Require(world != null && world.Blocks.Count > 0 && MatchSetup.MapId == StackMap &&
                session.Modes.Frame.phase == RoundPhase.Playing && (solo ? !room.Connected && session.HasWorldAuthority : room.IsHost == host) &&
                SessionDevelopmentPolicy.DemoEnabled(session) &&
                SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null,
                "Mixed stack uses the requested loaded, graphical Demo match and the expected authority");
            string signature = $"{(solo ? "offline" : room.Code)}|{StackMap}|{StackTier}|{bots}|{world.Blocks.Count}|" +
                string.Join(",", originalBotIds().OrderBy(id => id, StringComparer.Ordinal));
            var bodies = world.Blocks.Where(body => body).Select(body => (body, origin: body.transform.position)).ToArray();
            var catalog = DemoDisasters.Prefabs;
            var prefabs = StackIds.Select(id => catalog.FirstOrDefault(prefab => prefab && prefab.name == id)).ToArray();
            Require(prefabs.All(prefab => prefab), "All three stress hazards are in the selected Demo map catalog");
            if (!solo)
            {
                string ready = Mark("guest-match-world-ready");
                if (host)
                    yield return Until(() => File.Exists(ready) && File.ReadAllText(ready) == signature,
                        "Guest applied the same Demo map and sees the same original bot IDs", 80);
                else
                {
                    File.WriteAllText(ready + ".pending", signature);
                    File.Move(ready + ".pending", ready);
                }
            }
            using var render = solo ? new SoloStackCameraEvidence(session) : null;

            var bounds = world.PlayableBounds;
            TsunamiHazard authorityWave = null;
            var tornadoParameters = DemoDisasters.Parameters(prefabs[1]);
            int reachIndex = Enumerable.Range(0, tornadoParameters.Count)
                .First(index => tornadoParameters[index].id == "reach");
            float tornadoReach = 0f;
            bool companions = false, cleared = false;
            try
            {
                var observations = new List<string>(1024)
                    { "utc_ms,phase,match_sec,physics_sec,wave,tornado,quake,tornado_in_bounds,wave_targets,humans" +
                        (solo ? ",observer_frame,rendered_camera_frames" : "") };
                double previous = CrossProcessFrameEvidence.BeginMatchHold(out _, out _);
                if (host)
                {
                    Require(StartStackHazard(session, prefabs[0], 0, out _), "Host launches the production wave");
                    authorityWave = session.GetComponentInChildren<TsunamiHazard>();
                    Require(authorityWave && authorityWave.Active, "Host has the actual authoritative wave");
                }
                double wallDeadline = previous + (host ? 280 : 300), nextRow = previous;
                double launchedAt = -1, recoveryEnd = -1, nextBots = previous;
                int overlapRows = 0, directContactRows = 0;
                double firstOverlap = -1, lastOverlap = -1;
                while (previous < wallDeadline)
                {
                    yield return null;
                    double now = Time.realtimeSinceStartupAsDouble;
                    CrossProcessFrameEvidence.ObserveMatchFrame(now, (now - previous) * 1000);
                    previous = now;
                    if (solo)
                    {
                        if (room.Connected || !session || !session.HasWorldAuthority || Services.World != world ||
                            session.Modes.Frame?.phase != RoundPhase.Playing)
                            Require(false, "The same offline Demo world remains loaded and authoritative");
                    }
                    else if (!room.Connected || room.HumanCount != 2 || Services.World != world)
                        Require(false, "Both independent peers remain in the same loaded match");

                    if (host && !companions && now > wallDeadline - 140) break;
                    if (host && !companions && StackWaveInBounds(authorityWave.Wave, bounds, 4))
                    {
                        Require(StartStackHazard(session, prefabs[1], 1, out tornadoReach), "Host launches the production tornado");
                        Require(StartStackHazard(session, prefabs[2], 2, out _), "Host launches the production earthquake");
                        companions = true;
                        launchedAt = Time.fixedTimeAsDouble;
                    }
                    if (host && companions && !cleared && Time.fixedTimeAsDouble - launchedAt >= 12)
                    {
                        DemoDisasters.StopAll(session);
                        cleared = true;
                    }
                    if (now < nextRow) continue;
                    nextRow = now + .2;

                    var wave = default(WaveFrame);
                    foreach (var source in Tracked.Waves)
                    {
                        var candidate = source.Wave;
                        if (candidate.active) { wave = candidate; break; }
                    }
                    DisasterFrame tornado = null;
                    bool quake = false;
                    foreach (var source in DisasterStates.Active)
                    {
                        if (source.Capture() is not { warning: <= 0, residualOnly: false } state) continue;
                        if (state.kind == "Tornado") tornado = state;
                        else if (state.kind == "Earthquake") quake = true;
                    }
                    float reach = host ? tornadoReach : tornado?.values != null && tornado.values.Length > reachIndex
                        ? tornado.values[reachIndex] : 0;
                    bool tornadoInBounds = tornado != null && bounds.SqrDistance(
                        new Vector3(tornado.center.x, bounds.center.y, tornado.center.z)) <= reach * reach;
                    bool overlap = StackWaveInBounds(wave, bounds, 0) && tornadoInBounds && quake;
                    int waveTargets = host && authorityWave ? authorityWave.LastTargetCount : -1;
                    if (overlap)
                    {
                        double age = session.Modes.Frame.elapsed;
                        if (overlapRows++ == 0) firstOverlap = age;
                        lastOverlap = age;
                        if (waveTargets > 0) directContactRows++;
                    }
                    string phase = overlap ? "overlap" : recoveryEnd > 0 ? "recovery" : solo && companions ? "active" : "approach";
                    var row = FormattableString.Invariant(
                        $"{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()},{phase},{session.Modes.Frame.elapsed:F3},{Time.fixedTimeAsDouble:F3},{(wave.active ? 1 : 0)},{(tornado != null ? 1 : 0)},{(quake ? 1 : 0)},{(tornadoInBounds ? 1 : 0)},{waveTargets},{(solo ? 1 : room.HumanCount)}");
                    if (render != null)
                    {
                        render.Phase = phase;
                        row += FormattableString.Invariant($",{Time.frameCount},{render.Total}");
                    }
                    observations.Add(row);
                    if (now >= nextBots)
                    {
                        sampleBots();
                        nextBots = now + 1;
                    }
                    if ((!host || cleared) && overlapRows > 0 && !wave.active && tornado == null && !quake)
                    {
                        if (recoveryEnd < 0) recoveryEnd = Time.timeAsDouble + 5;
                        if (Time.timeAsDouble >= recoveryEnd) break;
                    }
                }
                CrossProcessFrameEvidence.FinishMatchHold();
                File.WriteAllLines(Mark(role + "-mixed-disasters.csv"), observations);
                int movedBodies = bodies.Count(item => !item.body || !item.body.gameObject.activeInHierarchy ||
                    (item.body.transform.position - item.origin).sqrMagnitude > 1f);
                if (host) CheckStackOutcome(companions, "The wave approached the loaded map within 140 real seconds", solo);
                CheckStackOutcome(recoveryEnd > 0 && Time.timeAsDouble >= recoveryEnd, "Hazards ended and five game seconds of recovery were observed", solo);
                CheckStackOutcome(overlapRows >= 2 && lastOverlap - firstOverlap >= .2,
                    $"Observed real wave footprint and both active hazards together for {overlapRows} samples ({firstOverlap:F2}–{lastOverlap:F2} match seconds)", solo);
                if (host) CheckStackOutcome(directContactRows > 0, $"Authoritative tsunami contacted targets inside the mixed window in {directContactRows} samples", solo);
                if (solo)
                {
                    CheckStackOutcome(render != null && render.Approach > 0 && render.Overlap > 0 && render.Recovery > 0,
                        $"Real backbuffer Game camera completed approach/overlap/recovery frames: {render?.Approach}/{render?.Overlap}/{render?.Recovery}", solo);
                    bool capturedAll = CrossProcessFrameEvidence.CompleteMatchHold(out int frames);
                    CheckStackOutcome(capturedAll, $"Native frame CSV covers the full measured run ({frames} frames)", solo);
                }
                CheckStackOutcome(movedBodies > 0 && bodies.All(item => !item.body || float.IsFinite(item.body.transform.position.sqrMagnitude)),
                    $"Observed finite resulting world with {movedBodies}/{bodies.Length} blocks removed or shifted over 1 m", solo);
                stackReceipt = FormattableString.Invariant($"{signature}\n{firstOverlap:F3}\n{lastOverlap:F3}\n{movedBodies}");
            }
            finally
            {
                if (host && session) DemoDisasters.StopAll(session);
                CrossProcessFrameEvidence.FinishMatchHold();
            }
        }

        static bool TycoonTest => Environment.GetCommandLineArgs().Contains("--dj-tycoon");
        static bool TidalTest => Environment.GetCommandLineArgs().Contains("--dj-tidal-circuit");
        const string TycoonMap = "mode-tycoon";
        [Serializable] sealed class DisplacedBlock
        {
            public int index;
            public bool active;
            public Vector3 position;
            public Quaternion rotation;
        }

        [Serializable] sealed class DisplacedWorld
        {
            public DisplacedBlock[] blocks;
        }
        static bool MigrationRound => Environment.GetCommandLineArgs().Contains("--dj-migrate-round");
        static bool FullRound => Environment.GetCommandLineArgs().Contains("--dj-full-round");

        IEnumerator CheckFullRound()
        {
            int roundSeconds = Mathf.Clamp(ScaleArg("--dj-round-seconds", 20), 20, 3600);
            int bots = Mathf.Clamp(ScaleArg("--dj-match-bots", 0), 0, 100);
            bool disasters = Environment.GetCommandLineArgs().Contains("--dj-round-disasters");
            HomeSession home = null;
            yield return Until(() => (home = FindFirstObjectByType<HomeSession>()) && home.Region.Length > 0,
                "Home initializes", 60);
            home.Demo();
            yield return Until(() => IslandLobby.Current && NetworkActors.Alive(IslandLobby.Current.Player),
                "Developer opens the Marina", 85);
            var lobby = IslandLobby.Current;
            var room = lobby.Room;
            bool host = role == "host";
            string code;
            if (host)
            {
                var connect = room.Host();
                yield return Until(() => connect.IsCompleted && room.IsHost && lobby.CanConfigure,
                    "Host creates a Fusion room through the Marina", 75, () => room.Status);
                Require(lobby.SelectMode("survival") && lobby.SelectMap("castle"), "Host selects Disaster Survival on Castle");
                MatchSetup.BotTarget = 2 + bots;
                code = room.Code;
                File.WriteAllText(Mark("code-pending"), code);
                File.Move(Mark("code-pending"), Mark("code"));
                yield return Until(() => room.HumanCount == 2 && File.Exists(Mark("guest-ready")),
                    "Guest joins and receives the host's selection", 90, () => room.Status);
                lobby.StartOrCancel();
            }
            else
            {
                yield return Until(() => File.Exists(Mark("code")), "Host advertises its room code", 150);
                code = File.ReadAllText(Mark("code"));
                var connect = room.Join(code);
                yield return Until(() => connect.IsCompleted && room.Connected && !room.IsHost &&
                    lobby.SelectedMapId == "castle" && lobby.SelectedModeId == "survival",
                    "Guest joins by code and reads the chosen map and mode", 90, () => room.Status);
                File.WriteAllText(Mark("guest-ready"), "ready");
            }

            CastlePlaySession match = null;
            yield return Until(() => (match = FindFirstObjectByType<CastlePlaySession>()) && match.Network &&
                !match.Network.WaitingForWorld && match.Modes && NetworkActors.Alive(match.Player) &&
                room.Connected && room.Code == code && room.HumanCount == 2 && Services.World?.Blocks.Count > 0,
                "Both peers enter Game with an actor and synchronized blocks", 110, () => room.Status);
            File.WriteAllText(Mark(role + "-in-game"), "ready");
            if (host)
            {
                yield return Until(() => File.Exists(Mark("guest-in-game")), "Guest confirms its world snapshot");
                var rules = match.Modes.Rules.Copy();
                rules.countdownSeconds = 1;
                rules.roundSeconds = roundSeconds;
                rules.victorySeconds = 2;
                rules.automaticDisasters = disasters;
                match.Modes.Configure(rules);
                match.Modes.StartRound();
            }
            yield return Until(() => match.Modes.Frame.phase == RoundPhase.Playing && match.Modes.Frame.rules.roundSeconds == roundSeconds &&
                room.Connected && room.HumanCount == 2, "Authoritative timed round is playing on both peers", 40,
                () => room.Status);
            if (MigrationRound)
            {
                if (host)
                {
                    yield return Until(() => File.Exists(Mark("guest-migration-ready")), "Guest observed in-progress round");
                    var leave = room.Leave();
                    yield return Until(() => leave.IsCompleted && !room.Connected, "Former host leaves during the actual round", 40);
                    yield return Until(() => File.Exists(Mark("guest-migration-returned")), "Promoted guest independently confirms the full round", roundSeconds + 140);
                    yield break;
                }

                yield return Until(() => match.Modes.Frame.remaining <= roundSeconds - 3f &&
                    match.Modes.Frame.phase == RoundPhase.Playing, "Guest records round progress before transfer");
                string lastLocalId = room.LocalLobbyId;
                float remaining = match.Modes.Frame.remaining;
                File.WriteAllText(Mark("guest-migration-ready"), "ready");
                yield return Until(() => room.IsHost && !room.Busy && match.Network && !match.Network.IsClient,
                    "Guest becomes authoritative in the same active Game session", 90, () => room.Status);
                Require(room.Code == code && room.LocalLobbyId == lastLocalId,
                    "Room code and local actor identity survive host transfer");
                Require(match.Modes.Frame.phase == RoundPhase.Playing && match.Modes.Frame.remaining <= remaining + 1,
                    "Host transfer preserves the existing round and timer");
                yield return Until(() => match.Modes.Frame.phase == RoundPhase.Results && room.IsHost && room.Code == code,
                    "Promoted guest finishes the original round", roundSeconds + 55, () => room.Status);
                match.Modes.ReturnToLobby();
                yield return Until(() => IslandLobby.Current && NetworkActors.Alive(IslandLobby.Current.Player) &&
                    room.IsHost && room.Code == code, "Promoted guest returns to the same Marina room", 85, () => room.Status);
                File.WriteAllText(Mark("guest-migration-returned"), "ready");
                yield break;
            }
            yield return Until(() => match.Modes.Frame.phase == RoundPhase.Results && room.Connected && room.HumanCount == 2,
                "Both peers reach final results in the same room", roundSeconds + 55, () => room.Status);
            File.WriteAllText(Mark(role + "-results"), "ready");
            if (host)
            {
                yield return Until(() => File.Exists(Mark("guest-results")), "Guest independently confirms results");
                match.Modes.ReturnToLobby();
            }
            yield return Until(() => IslandLobby.Current && NetworkActors.Alive(IslandLobby.Current.Player) &&
                room.Connected && room.Code == code && room.HumanCount == 2 && IslandLobby.Current.PeerCount == 1,
                "Both players return to a usable Marina in the same room", 90, () => room.Status);
            File.WriteAllText(Mark(role + "-returned"), "ready");
            yield return Until(() => File.Exists(Mark((host ? "guest" : "host") + "-returned")),
                "Other peer independently confirms the return");
        }

        IEnumerator CheckCastleReplication(CastleGenerator world, CastlePlaySession session, bool host)
        {
            var placements = CastleLayout.Build(world.settings);
            Require(world.Bodies.Count == placements.Count && placements.Count > 1000, "Complete Walled Castle block list");
            Require(world.Bodies.All(b => b && b.isKinematic != host), "Host simulates, guest receives replica poses");
            var local = new Vector3(16.5f, 8.25f, -30);
            int index = placements.FindIndex(p => (p.Position - local).sqrMagnitude < .001f);
            Require(index >= 0, "Front-right wall crown located on both peers");
            Vector3 start = world.transform.TransformPoint(local);
            string observed = Mark("breach-observed");
            if (host)
            {
                int footing = placements.FindIndex(p => (p.Position - new Vector3(16.5f,.75f,-30)).sqrMagnitude < .001f);
                Require(footing >= 0, "Front-right wall bearing located");
                var bearing = world.Bodies[footing];
                var push = bearing.GetComponent<IPushable>();
                Vector3 direction = world.transform.TransformDirection(Vector3.back);
                Vector3 origin = bearing.position;
                for (int i = 0; i < 200 && Vector3.Distance(origin, bearing.position) < 5; i++)
                {
                    push.Push(direction * Mathf.Clamp(11 - Vector3.Dot(direction, bearing.linearVelocity), 0, 5), world.gameObject);
                    yield return new WaitForFixedUpdate();
                }
            }
            yield return Until(() => world.Bodies[index].position.y < start.y - .5f, "Wall crown falls on " + role, 40);
            if (host)
            {
                yield return Until(() => File.Exists(observed), "Guest observed the breach");
                session.ResetMap();
            }
            else File.WriteAllText(observed, "received");
            yield return Until(() => world.Bodies.Count == placements.Count &&
                Vector3.Distance(world.Bodies[index].position, start) < .2f, "Reset restores the live wall on " + role, 45);
            File.WriteAllText(Mark(role+"-wall-restored"), "ready");
            yield return Until(() => File.Exists(Mark((host?"guest":"host")+"-wall-restored")), "Both peers observed reset");
        }

        IEnumerator CheckTidalPeers(CastlePlaySession session, bool host)
        {
            var map=(TidalCircuitMap)Services.World;
            Rigidbody Body(string name) => map.Blocks.Single(b=>b.name==name);
            var post=Body("Right crossover pier post");
            var path=Body("Midlevel right crossover");
            var start=path.position;
            if(host)
            {
                yield return Until(()=>File.Exists(Mark("tidal-replica")), "Guest verified initial snapshot");
                post.GetComponent<IPushable>().Push(Vector3.forward*12,gameObject);
                Body("Drum bearing -1").GetComponent<IPushable>().Push(Vector3.left*15,gameObject);
                yield return Until(()=>path.position.y<start.y-.55f && !Body("Tread drum").GetComponent<HingeJoint>(),
                    "Host simulates local collapse and stops drive",10);
                yield return Until(()=>File.Exists(Mark("tidal-collapse")), "Guest received and observed collapse");
                session.ResetMap();
                yield return Until(()=>File.Exists(Mark("tidal-restored")), "Guest observed reset");
            }
            else
            {
                Require(map.Blocks.All(b=>b.isKinematic),"Guest uses replica bodies");
                File.WriteAllText(Mark("tidal-replica"),"ready");
                yield return Until(()=>path.position.y<start.y-.55f && Body("Drum bearing -1").position.x < -29.5f,
                    "Guest receives crossover fall and withdrawn bearing",16);
                Require(path.isKinematic,"Guest collapse follows host snapshots");
                File.WriteAllText(Mark("tidal-collapse"),"seen");
                yield return Until(()=>Body("Midlevel right crossover").isKinematic &&
                    Vector3.Distance(Body("Midlevel right crossover").position,start)<.12f &&
                    Body("Tread drum").GetComponent<HingeJoint>(), "Fresh snapshot restores intact map",25);
                File.WriteAllText(Mark("tidal-restored"),"seen");
            }
        }

        IEnumerator CheckMapTravel()
        {
            string selected = TidalTest ? "tidal-circuit" : JunctionTest ? "mode-sphinx-junction" : WalledCastleTest ? "mode-walled-castle" : TycoonMap;
            string markers = JunctionTest ? "junction" : WalledCastleTest ? "walled-castle" : "tycoon";
            HomeSession home = null;
            yield return Until(() => (home = FindFirstObjectByType<HomeSession>()) && home.Region.Length > 0, "Home initialized");
            home.Demo();
            yield return Until(() => IslandLobby.Current && NetworkActors.Alive(IslandLobby.Current.Player), "Developer enters usable lobby");
            var lobby = IslandLobby.Current;
            var room = lobby.Room;
            bool host = role == "host";
            bool solo = role == "solo";
            string code = "";
            if (host)
            {
                yield return Until(() => File.Exists(Mark(markers+"-guest-home")), "Guest ready in lobby");
                var task = room.Host();
                yield return Until(() => task.IsCompleted && room.IsHost && lobby.CanConfigure, "Host terminal opens a real Fusion room", 60, () => room.Status);
            }
            if (host || solo)
            {
                Require(lobby.SelectMode("demo") && lobby.SelectMap(selected), "Terminal selects "+selected);
                MatchSetup.BotTarget = solo ? 1 : 2;
                if (host)
                {
                    code = room.Code;
                    File.WriteAllText(Mark(markers+"-code-temp"), code);
                    File.Move(Mark(markers+"-code-temp"), Mark(markers+"-code"));
                    yield return Until(() => room.HumanCount == 2 && File.Exists(Mark(markers+"-guest-ready")), "Guest and host agree on the room and map", 75);
                }
                lobby.StartOrCancel();
            }
            else
            {
                File.WriteAllText(Mark(markers+"-guest-home"), "ready");
                yield return Until(() => File.Exists(Mark(markers+"-code")), "Host publishes code", 90);
                code = File.ReadAllText(Mark(markers+"-code"));
                var task = room.Join(code);
                yield return Until(() => task.IsCompleted && room.Connected && !room.IsHost && lobby.SelectedMapId == selected,
                    "Guest joins by code and receives "+selected, 75, () => room.Status);
                File.WriteAllText(Mark(markers+"-guest-ready"), "ready");
            }

            CastlePlaySession session = null;
            float nextDiagnostic = Time.realtimeSinceStartup + 5;
            yield return Until(() =>
            {
                session = FindFirstObjectByType<CastlePlaySession>();
                if (Time.realtimeSinceStartup >= nextDiagnostic)
                {
                    nextDiagnostic = Time.realtimeSinceStartup + 5;
                    File.AppendAllText(Report, $"JOIN scene={UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}; room={room.Status}; match={session != null}; actor={NetworkActors.Alive(session?.Player)}; waiting={session?.Network?.WaitingForWorld}; status={session?.Network?.Status}; world={Services.World?.Blocks.Count}; humans={room.HumanCount}\n");
                }
                return session &&
                NetworkActors.Alive(session.Player) && (TidalTest ? Services.World is TidalCircuitMap : JunctionTest ? Services.World is SphinxJunctionMap : Services.World is CastleGenerator map && map.settings.layoutPreset == (WalledCastleTest ? "walled-castle" : TycoonLayout.Preset)) && Services.World.Blocks.Count > 0 &&
                (solo || session.Network && room.HumanCount == 2 && !session.Network.WaitingForWorld);
            },
                "Actual Game transition and "+selected+" snapshot complete", 85, () =>
                    $"room={room.Status}; session={session != null}; actor={NetworkActors.Alive(session?.Player)}; " +
                    $"world={Services.World?.Blocks.Count}; waiting={session?.Network?.WaitingForWorld}; humans={room.HumanCount}");
            if (JunctionTest)
            {
                yield return CheckJunctionPeer((SphinxJunctionMap)Services.World, session, host);
                yield break;
            }
            if (TidalTest)
            {
                yield return CheckTidalPeers(session, host);
                yield break;
            }
            var world = (CastleGenerator)Services.World;
            var blocks = world.Bodies.ToArray();
            var authored = blocks.Select(body => body.position).ToArray();
            if (!solo)
                yield return Until(() => session.Network.HumanPositions().Any(player =>
                        player.Key != session.Network.LocalParticipantId &&
                        session.Network.TryParticipantPosition(player.Key, out _)),
                    "Remote human avatar and position are live in Game", 30);
            if (host)
                yield return Until(() => File.Exists(Mark(markers+"-guest-match")),
                    "Guest confirms initial world snapshot before load is added", 60);
            else if (!solo)
                File.WriteAllText(Mark(markers+"-guest-match"), "ready");
            if (WalledCastleTest)
            {
                yield return CheckCastleReplication(world, session, host);
                yield break;
            }
            const int expectedTycoonBlocks = 775;
            Require(blocks.Length == expectedTycoonBlocks &&
                blocks.All(body => body && body.isKinematic && body.TryGetComponent<Collider>(out var collider) && collider.enabled),
                $"All {expectedTycoonBlocks} resting Tycoon blocks have live colliders");
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            if (solo)
            {
                var probe = blocks.OrderByDescending(body => body.position.y).First();
                var start = probe.position;
                probe.GetComponent<IPushable>().Push(new Vector3(25, 0, 0), gameObject);
                yield return Until(() => !probe.isKinematic, "Direct force releases a supported piece", 3);
                yield return Until(() => probe.position.y < start.y - .5f, "Released piece falls under gravity", 8);
                var ocean = world.Center + Vector3.right * (world.PlayableBounds.extents.x + 10);
                probe.position = new Vector3(ocean.x, world.WaterHeight(ocean) + 4f, ocean.z);
                probe.linearVelocity = Vector3.zero;
                probe.angularVelocity = Vector3.zero;
                yield return Until(() => probe && probe.position.y < world.WaterHeight(ocean), "Released block crosses the waterline under gravity", 8);
                yield return Until(() => !probe.gameObject.activeSelf, "Submerged debris is retired", 12);
                session.ResetMap();
                yield return Until(() => world.Bodies.Count == blocks.Length && world.Bodies.All(body => body.isKinematic), "Rebuild restores all supports");
                yield return SampleFrames("solo-idle", 6);
                foreach (string hazard in new[] { "Earthquake", "Tornado" })
                {
                    var oldBodies = world.Bodies.ToArray();
                    Require(DemoDisasters.ExecuteForMode(session, hazard), hazard + " starts from the production catalog");
                    yield return Until(() => oldBodies.Count(body => body && !body.isKinematic) >= 2, hazard + " dislodges multiple map pieces", 35);
                    yield return SampleFrames(hazard, 4);
                    DemoDisasters.StopAll(session);
                    session.ResetMap();
                    yield return null;
                }
            }
            if (host || solo)
            {
                session.SurvivorBots.AutoFill = false;
                session.SurvivorBots.Clear();
                for (int i = 0; i < 24; i++) session.SurvivorBots.SpawnOne();
                Require(session.SurvivorBots.Count == 24, "Host spawns 24 actual bots");
                yield return SampleFrames("24-bots", 12);
                if (host)
                    yield return Until(() => File.Exists(Mark("tycoon-guest-bots-sampled")),
                        "Guest sampled its replicated 24-bot workload before tsunami", 45);
                var beforeWave = world.Bodies.Select(body => body.position).ToArray();
                var wavePrefab = DemoDisasters.Prefabs.First(prefab => prefab.name == "Tsunami");
                var parameters = DemoDisasters.Parameters(wavePrefab).Select(parameter => parameter.initial).ToArray();
                parameters[0] = 23;
                parameters[2] = 27;
                UnityEngine.Random.InitState(71293);
                parameters[4] = 1;
                Require(DemoDisasters.ExecuteForMode(session, "Tsunami", parameters), "Host starts Tycoon tsunami");
                yield return SampleFrames("24-bots-tsunami", 21);
                int Moved() => world.Bodies.Where((body, index) => body && (body.position - beforeWave[index]).sqrMagnitude > 1f).Count();
                yield return Until(() => Moved() >= 12, "Tsunami moves at least 12 blocks", 25, () => "Moved " + Moved());
                File.AppendAllText(Report, $"Tsunami moved {Moved()} blocks over 1 m.\n");
                Require(world.Bodies.All(body => body && float.IsFinite(body.position.sqrMagnitude)), "World remains finite after the wave");
                if (host)
                {
                    var displaced = new DisplacedWorld
                    {
                        blocks = world.Bodies.Select((body, index) => new DisplacedBlock
                        {
                            index = index, active = body.gameObject.activeSelf,
                            position = body.position, rotation = body.rotation
                        }).Where(block => (block.position - beforeWave[block.index]).sqrMagnitude > 1f).ToArray()
                    };
                    File.WriteAllText(Mark("tycoon-world-pending"), JsonUtility.ToJson(displaced));
                    File.Move(Mark("tycoon-world-pending"), Mark("tycoon-world"));
                    yield return Until(() => File.Exists(Mark("tycoon-wave-seen")),
                        "Guest measures the replicated wave and checks displaced blocks", 30);
                }
                DemoDisasters.StopAll(session);
                Require(room.ReturnMatchToLobby(), "Host requests normal return to lobby");
            }
            else
            {
                var sync = session.GetComponent<CastleFusionSession>();
                yield return Until(() => sync && sync.Demo.survivors == 24 &&
                        FindObjectsByType<SurvivorNetworkView>(FindObjectsSortMode.None)
                            .Count(view => view.IsBot && !view.IsEnemy) == 24,
                    "Guest sees 24 bot replicas and the authoritative count", 55);
                yield return SampleFrames("24-bots", 12);
                File.WriteAllText(Mark("tycoon-guest-bots-sampled"), "ready");
                yield return Until(() => Tracked.Waves.Any(wave => wave.Wave.active), "Guest sees the replicated tsunami", 60);
                yield return SampleFrames("24-bots-tsunami", 21);
                yield return Until(() => blocks.Where((body, index) => body && (body.position - authored[index]).sqrMagnitude > 1f).Count() >= 12,
                    "Guest receives collapsed poses", 50);
                yield return Until(() => File.Exists(Mark("tycoon-world")), "Host records the displaced blocks", 30);
                var sample = JsonUtility.FromJson<DisplacedWorld>(File.ReadAllText(Mark("tycoon-world"))).blocks;
                int Matches() => sample.Count(expected =>
                {
                    var body = blocks[expected.index];
                    return body && body.gameObject.activeSelf == expected.active &&
                        (!expected.active || (body.position - expected.position).sqrMagnitude <= 1 &&
                        Quaternion.Angle(body.rotation, expected.rotation) <= 20);
                });
                int best = Matches();
                double end = Time.realtimeSinceStartupAsDouble + 2;
                while (Time.realtimeSinceStartupAsDouble < end && best < sample.Length)
                {
                    yield return null;
                    best = Mathf.Max(best, Matches());
                }
                File.AppendAllText(Report, $"WORLD displaced samples matching host at one instant: {best}/{sample.Length}; 1 m and 20 degree tolerances; 2 s observation window\n");
                File.WriteAllText(Mark("tycoon-wave-seen"), "yes");
            }
            yield return Until(() => IslandLobby.Current && NetworkActors.Alive(IslandLobby.Current.Player) &&
                (solo || room.Connected && room.Code == code && room.HumanCount == 2),
                "Returns to a usable lobby and retains the same party", 70, () => room.Status);
            if (!solo)
            {
                File.WriteAllText(Mark("tycoon-return-" + role), "ready");
                yield return Until(() => File.Exists(Mark("tycoon-return-" + (host ? "guest" : "host"))),
                    "Both peers independently confirmed return", 40);
            }
        }

        IEnumerator SampleFrames(string label, double seconds)
        {
            var times = new List<double>(2000);
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var recorders = new List<(string name, ProfilerRecorder recorder)>();
            foreach (var handle in handles)
            {
                var description = ProfilerRecorderHandle.GetDescription(handle);
                string name = description.Name;
                if (name.StartsWith("DJ.", StringComparison.Ordinal) ||
                    name.StartsWith("DeadlyJenga.", StringComparison.Ordinal) ||
                    name is "Main Thread" or "Render Thread" or "Physics.Simulate" or
                        "Physics.SyncTransforms" or "GC Allocated In Frame" or "GC.Collect" or "BehaviourFixedUpdate")
                    recorders.Add((name, ProfilerRecorder.StartNew(description.Category, name, 2048)));
            }
            try
            {
                double previous = Time.realtimeSinceStartupAsDouble;
                double deadline = previous + seconds;
                while (previous < deadline)
                {
                    yield return null;
                    double now = Time.realtimeSinceStartupAsDouble;
                    times.Add((now - previous) * 1000);
                    previous = now;
                }
                var sorted = times.OrderBy(ms => ms).ToArray();
                double Percentile(float fraction) => sorted[Mathf.Clamp(Mathf.CeilToInt(sorted.Length * fraction) - 1, 0, sorted.Length - 1)];
                int slow = times.Count(ms => ms >= 100);
                File.AppendAllText(Report, $"FRAMES {label} n={times.Count} p50={Percentile(.5f):F1}ms p95={Percentile(.95f):F1}ms p99={Percentile(.99f):F1}ms max={sorted.Last():F1}ms >=100ms={slow}\n");
                File.WriteAllLines(Path.Combine(folder, role + "-" + label + "-frames-ms.txt"), times.Select(ms => ms.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)));
                foreach (var counter in recorders)
                {
                    var samples = new List<ProfilerRecorderSample>();
                    if (!counter.recorder.Valid) continue;
                    counter.recorder.CopyTo(samples);
                    if (samples.Count == 0) continue;
                    File.AppendAllText(Report, $"PROFILE {label} {counter.name} n={samples.Count} mean={samples.Average(sample => (double)sample.Value):F0} max={samples.Max(sample => sample.Value)}\n");
                }
            }
            finally
            {
                foreach (var counter in recorders) counter.recorder.Dispose();
            }
        }


        IEnumerator Check()
        {
            File.WriteAllText(Report,(StackSolo ? "Standalone Windows player " : "Independent player ")+role+"\n");
            if (StackSolo)
            {
                yield return CheckSoloMixedStack();
                yield break;
            }
            if(role=="sand-death")
            {
                MatchSetup.FromLobby=true;
                MatchSetup.StartLocalSession=false;
                MatchSetup.ModeId="teamtickets";
                MatchSetup.MapId="mode-tickets";
                MatchSetup.BotTarget=2;
                MatchSetup.HandCount=0;
                Time.captureFramerate=0;
                Time.timeScale=1;
                Application.targetFrameRate=60;
                UnityEngine.SceneManagement.SceneManager.LoadScene("Game");
                yield return Until(()=>Services.Session is CastlePlaySession s && s.Modes!=null,"Standalone tickets session starts");
                var session=(CastlePlaySession)Services.Session;
                session.SetMenu(false);
                session.HandBots.Clear();
                if(session.Social!=null)session.Social.VoiceEnabled=false;
                var rules=DeadlyJenga.Modes.ModeSimulation.Defaults(GameModeKind.TeamTickets);
                rules.countdownSeconds=rules.roundSeconds=0;
                rules.automaticDisasters=false;
                rules.island=IslandRule.Sink;
                rules.sinkGraceSeconds=5;
                rules.tickets=30;
                rules.healthEnabled=rules.deathEnabled=true;
                var roomControls=RoomGameExperience.Ensure(IslandRoomConnection.Ensure());
                roomControls.SetExperience(GameExperience.Demo);
                yield return Until(()=>SessionDevelopmentPolicy.CanRequestLocal(session),"Solo session accepts local match configuration");
                session.Modes.Configure(rules);
                var activeRules=session.Modes.Rules;
                Require(activeRules.mode==GameModeKind.TeamTickets && activeRules.island==IslandRule.Sink &&
                    Mathf.Approximately(activeRules.sinkGraceSeconds,5) && activeRules.tickets==30 &&
                    activeRules.deathEnabled && activeRules.healthEnabled && !activeRules.automaticDisasters,
                    "Tickets, sinking and death rules match the nine-case editor workload");
                session.SurvivorBots.AutoFill=false;
                session.SurvivorBots.Clear();
                Require(session.SurvivorBots.SpawnOne(),"Spawn one ordinary survivor");
                session.Modes.StartRound();
                ((CastleSurvivor)session.Player).InputSuspended=true;
                bool captureCpu=Environment.GetCommandLineArgs().Contains("--dj-death-native-cpu");
                yield return captureCpu ? DeadlyJenga.DevTools.NpcDeathFrameGameplay.RunPlayerCpu(session,Report,folder)
                    : DeadlyJenga.DevTools.NpcDeathFrameGameplay.Run(session,Report,folder);
                Finish(!File.ReadAllText(Report).Contains("ERROR "),captureCpu?"Three native CPU death and control captures":"Nine standalone death and control cases");
                yield break;
            }
            if(FullRound){yield return CheckFullRound();yield break;}
            if(ScaleTest){yield return CheckScale();yield break;}
            if(TycoonTest||TidalTest||JunctionTest||WalledCastleTest){yield return CheckMapTravel();yield break;}
            if(NearbyFlow||ProductionCodeFlow){yield return CheckNearbyLobby();yield break;}
            if(LobbyHandoff)
            {
                yield return CheckLobbyHandoff();
                yield break;
            }
            yield return Until(()=>IslandLobby.Current&&NetworkActors.Alive(IslandLobby.Current.Player),"Independent process opens playable lobby");
            var room=IslandRoomConnection.Instance;
            if(role=="host")
            {
                var task=room.Host();yield return Until(()=>task.IsCompleted&&room.IsHost,"Host connects to real Fusion");
                File.WriteAllText(Mark("code"),room.Code);
                yield return Until(()=>room.HumanCount==2&&IslandLobby.Current.PeerCount==1,"Independent guest avatar joins host island");
                room.SetSharedControls(true);room.Launch();
                yield return Until(()=>FindFirstObjectByType<CastlePlaySession>(),"Host transitions lobby to Castle Demo");
                var session=FindFirstObjectByType<CastlePlaySession>();session.SetMenu(true);
                yield return Until(()=>session.Network.HumanCount==2,"Guest completes castle snapshot handshake");
                if (ProbePoses)
                {
                    yield return CheckPoseCadence(session, session.GetComponent<CastleFusionSession>());
                    yield return Until(() => File.Exists(Mark("pose-done")), "Guest completes pose measurement");
                    yield break;
                }
                yield return Until(()=>session.SurvivorBots.Count==1,"Guest shared-control command creates exactly one authoritative AI");
                Require(session.GetComponent<SocialWorld>().IsAuthority,"Host retains AI voice authority with shared UI");
                Require(DemoDisasters.Execute(session,"Tsunami"),"Host triggers network tsunami");
                yield return Until(()=>File.Exists(Mark("wave-seen")),"Independent guest receives active wave state");
                DemoDisasters.StopAll(session);
                yield return Until(()=>File.Exists(Mark("wave-cleared")),"Independent guest clears wave visuals after stop");
                yield return new WaitForSeconds(4);
                File.WriteAllText(Mark("host-leaving"),"ready");
                task=room.Leave();yield return Until(()=>task.IsCompleted,"Original host leaves Game cleanly");
            }
            else
            {
                yield return Until(()=>File.Exists(Mark("code")),"Host publishes room address");string code=File.ReadAllText(Mark("code"));
                yield return Until(()=>room.Discovery!=null&&room.Discovery.Nearby.Any(e=>e.message.code==code),"Separate process discovers host over UDP",12);
                var task=room.Join(code);yield return Until(()=>task.IsCompleted&&room.Connected,"Guest joins the discovered Fusion room");
                yield return Until(()=>FindFirstObjectByType<CastlePlaySession>()&&FindFirstObjectByType<CastlePlaySession>().Network&&!FindFirstObjectByType<CastlePlaySession>().Network.WaitingForWorld,"Guest transitions and receives castle snapshot",65);
                var session=FindFirstObjectByType<CastlePlaySession>();session.SetMenu(true);var sync=session.GetComponent<CastleFusionSession>();
                yield return Until(()=>sync.CanUseDemoControls,"Shared Demo powers arrive on independent guest");
                if (ProbePoses)
                {
                    yield return CheckPoseCadence(session, sync);
                    File.WriteAllText(Mark("pose-done"), "done");
                    yield break;
                }
                Require(!session.GetComponent<SocialWorld>().IsAuthority,"Shared UI does not create a second AI voice authority");
                Require(Services.World.Blocks.All(b=>b&&b.isKinematic),"Independent guest has replica-only block physics");
                CastleDemoCommands.Run(session,CastleDemoAction.AddSurvivor);
                yield return Until(()=>sync.Demo.survivors==1,"Guest receives authoritative AI population update");
                yield return Until(()=>Tracked.Waves.Any(w=>w.Wave.active),"Active tsunami is replicated to guest");File.WriteAllText(Mark("wave-seen"),"yes");
                yield return Until(()=>!Tracked.Waves.Any(w=>w.Wave.active),"Stopped tsunami is removed on guest");File.WriteAllText(Mark("wave-cleared"),"yes");
                yield return Until(()=>File.Exists(Mark("host-leaving")),"Host begins intentional departure");
                yield return Until(()=>room.IsHost&&!room.Busy,"Guest becomes host inside actual Game process",70);
                session=FindFirstObjectByType<CastlePlaySession>();
                Require(session&&session.Network&&!session.Network.IsClient,"Promoted guest keeps actual Castle Game active");
                Require(Services.World.Blocks.Count>0&&Services.World.Blocks.All(b=>b&&!b.isKinematic),"Promoted guest resumes authoritative block physics");
                Require(session.GetComponent<SocialWorld>().IsAuthority,"AI voice authority follows real process host migration");
                yield return new WaitForSeconds(3);
                task=room.Leave();yield return Until(()=>task.IsCompleted,"Migrated host leaves cleanly");
                yield return Until(()=>IslandLobby.Current&&NetworkActors.Alive(IslandLobby.Current.Player),"Migrated host returns to usable island");
            }
        }
    }
}
#endif
