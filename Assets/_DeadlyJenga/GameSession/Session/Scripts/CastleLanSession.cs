using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using UnityEngine;
using DeadlyJenga.Core;
using P = DeadlyJenga.CastlePrototype.CastleLanProtocol;

namespace DeadlyJenga.CastlePrototype
{
    [DefaultExecutionOrder(-150)]
    public sealed partial class CastleLanSession : MonoBehaviour, IMultiplayerControls
    {
        [Serializable] public sealed class Advertisement
        {
            public string app = P.Version, id, name, target, kind, token;
            public int port;
            public bool available;
        }
        public sealed class Nearby
        {
            public Advertisement info;
            public IPAddress address;
            public float seen;
        }
        sealed class Pending { public Nearby peer; public float expires; public bool invite; }
        sealed class Grant { public string token; public IPAddress address; public float expires; }
        sealed class Connection
        {
            public CastleLanTransport.Link link;
            public string id;
            public float connected, lastPose;
            public P.Actor actor;
        }
        // The map, asked through Core. Networking never names a specific map type.
        IWorldQuery boundMatchWorld;
        internal IWorldQuery MatchWorld
        {
            get
            {
                if (!fusionMode) return Services.World;
                if (Services.World is ISyncedWorld && !session.VisitingLobby)
                    boundMatchWorld = Services.World;
                return boundMatchWorld;
            }
        }
        IWorldQuery World => MatchWorld;
        ISyncedWorld Synced => World as ISyncedWorld;
        string id = Guid.NewGuid().ToString("N");
        readonly Dictionary<string, Nearby> nearby = new Dictionary<string, Nearby>();
        readonly Dictionary<string, Pending> pending = new Dictionary<string, Pending>();
        readonly Dictionary<string, Grant> grants = new Dictionary<string, Grant>();
        readonly Dictionary<string, float> invitations = new Dictionary<string, float>();
        readonly List<Connection> connections = new List<Connection>();
        readonly Dictionary<string, INetworkActorView> views = new Dictionary<string, INetworkActorView>();
        readonly ConcurrentQueue<Action> completions = new ConcurrentQueue<Action>();
        CastleLanTransport transport;
        CastlePlaySession session;
        CastleLanTransport.Link host;
        Nearby requested;
        string requestedToken;
        bool connecting, welcomed, receivedWorld, awaitingReboundWorld;
        int connectAttempt, selectedIndex, hostRevision = -1;
        float nextBeacon, nextState, nextPose, requestedAt, lastRequest, worldAt, lastWorldAt;
        P.Snapshot targetWorld;
        P.Pose[] previousBlocks;
        readonly List<int> movingBlocks = new List<int>();
        INetworkPreview localPreview;
        string displayName;
        bool oldRunInBackground;
#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaObject multicastLock;
#endif
        bool fusionMode, fusionClient;
        readonly Dictionary<string, P.Actor> fusionActors = new Dictionary<string, P.Actor>();
        public bool IsFusion => fusionMode;
        public bool IsClient => fusionMode ? fusionClient : host != null;
        public bool CanEditWorld => fusionMode?GetComponent<CastleFusionSession>()&&GetComponent<CastleFusionSession>().CanUseDemoControls:!IsClient;
        public string LocalParticipantId=>id;
        public event Action<string,byte[]> SocialReceived;
        public event Action<string> ParticipantLeft;
        public void SendSocial(byte[] data,string except=null)
        {
            if(data==null||data.Length<1||data.Length>16000||(data[0]!=5&&data[0]!=6))return;
            if(fusionMode){GetComponent<CastleFusionSession>()?.SendSocial(data,except);return;}
            if(IsClient){if(data[0]==5)host.SendAudio(data);else host.Send(data);}
            else foreach(var c in connections)if(c.id!=null&&c.id!=except){if(data[0]==5)c.link.SendAudio(data);else c.link.Send(data);}
        }
        public Transform ParticipantTransform(string actorId)
        {
            if(actorId==id)return session.Player.transform;
            return views.TryGetValue(actorId,out var view)&&view is Component c&&c?c.transform:null;
        }
        public bool TryParticipantPosition(string actorId,out Vector3 position)
        {
            if(actorId==id&&session&&NetworkActors.Alive(session.Player)){position=session.Player.ViewCamera.transform.position;return true;}
            if(actorId!=null&&views.TryGetValue(actorId,out var view)&&NetworkActors.Alive(view)){position=view.NetworkPosition+(view.NetworkKind==NetworkKinds.Survivor?Vector3.up*1.6f:Vector3.zero);return true;}
            position=default;return false;
        }
        public IEnumerable<KeyValuePair<string,Vector3>> HumanPositions()
        {
            if(session&&NetworkActors.Alive(session.Player))yield return new KeyValuePair<string,Vector3>(id,session.Player.transform.position);
            if(fusionMode)foreach(var a in fusionActors)yield return new KeyValuePair<string,Vector3>(a.Key,a.Value.position);
            foreach(var c in connections)if(c.id!=null&&c.actor!=null)yield return new KeyValuePair<string,Vector3>(c.id,c.actor.position);
        }
        public bool WaitingForWorld => IsClient && (!receivedWorld || awaitingReboundWorld);
        public int HumanCount => this && fusionMode && fusionClient
            ? GetComponent<CastleFusionSession>()?.ConnectedHumanCount ?? 1
            : 1 + (fusionMode ? fusionActors.Count : connections.Count(c => c.id != null));
        public string Status { get; private set; } = "Starting local discoveryÃ¢â‚¬Â¦";
        public int NearbyCount => Choices().Count;
        public string SelectedName => Selected()?.info.name ?? "No local demos found";
        public string PendingLabel
        {
            get
            {
                var p = FirstPending();
                return p == null ? "No invites or join requests" : p.peer.info.name + (p.invite ? " invited you" : " wants to join");
            }
        }
        public bool HasPending => pending.Count > 0 || fusionMode&&IslandRoomConnection.Instance&&IslandRoomConnection.Instance.Discovery?.Invitation!=null;

        public void Initialize(CastlePlaySession owner)
        {
            session = owner; localPreview = session.Hand.gameObject.GetComponent<INetworkPreview>();
            displayName = SystemInfo.deviceName;
            if (string.IsNullOrWhiteSpace(displayName)) displayName = "Demo";
            displayName = displayName.Substring(0, Math.Min(24, displayName.Length)) + " Ã‚Â· " + id.Substring(0, 4);
            oldRunInBackground = Application.runInBackground; Application.runInBackground = true;
            try
            {
                transport = new CastleLanTransport();
#if UNITY_ANDROID && !UNITY_EDITOR
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var context = activity.Call<AndroidJavaObject>("getApplicationContext"))
                using (var wifi = context.Call<AndroidJavaObject>("getSystemService", "wifi"))
                {
                    multicastLock = wifi.Call<AndroidJavaObject>("createMulticastLock", "DeadlyJengaDiscovery");
                    multicastLock.Call("setReferenceCounted", false); multicastLock.Call("acquire");
                }
#endif
                Status = "Local demo ready Ã‚Â· same Wi-Fi Ã‚Â· " + displayName;
            }
            catch (Exception e) { Status = "Local networking: " + e.Message; Debug.LogWarning(Status, this); }
        }
        // The castle snapshot/actor implementation is shared by both transports.
        // Fusion mode never opens discovery sockets or TCP connections.
        public void InitializeFusion(CastlePlaySession owner, string playerID, bool client)
        {
            session = owner; id = playerID; fusionMode = true; fusionClient = client;
            localPreview = session.Hand.gameObject.GetComponent<INetworkPreview>();
            Status = client ? "Waiting for host castleÃ¢â‚¬Â¦" : "Hosting castle through Fusion";
            if (client)
            {
                StopBots();
                Synced?.SetReplica(true);
                if (localPreview != null) localPreview.NetworkPreview = true;
                session.SetMenu(true);
            }
        }
        Vector3[] migrationVelocity,migrationAngular;
        public void FusionFreeze()
        {
            ClearBlockForecasts();
            var blocks=World.Blocks;if(migrationVelocity==null||migrationVelocity.Length!=blocks.Count)migrationVelocity=new Vector3[blocks.Count];if(migrationAngular==null||migrationAngular.Length!=blocks.Count)migrationAngular=new Vector3[blocks.Count];
            for(int i=0;i<blocks.Count;i++)if(blocks[i]&&!blocks[i].isKinematic){migrationVelocity[i]=blocks[i].linearVelocity;migrationAngular[i]=blocks[i].angularVelocity;}
            if (targetWorld?.blocks.Length == blocks.Count && lastBlockSamples?.Length == blocks.Count)
            {
                for (int i = 0; i < Mathf.Min(blocks.Count, CastleFusionSession.NativeColumnCount); i++)
                {
                    var body = blocks[i];
                    if (!body || !body.TryGetComponent<Fusion.NetworkTransform>(out _)) continue;
                    targetWorld.blocks[i] = new P.Pose(body.position, body.rotation);
                    targetWorld.active[i] = body.gameObject.activeSelf;
                    lastBlockSamples[i] = Time.unscaledTime;
                    if (body.isKinematic) migrationVelocity[i] = migrationAngular[i] = Vector3.zero;
                }
            }
            Synced?.SetReplica(true);
        }
        public void FusionRebind(string newId,bool client,int survivors,int hands,int survivorPreset,int handPreset)
        {
            var restoreWorld=targetWorld;
            if(!client&&restoreWorld==null)restoreWorld=CaptureWorld();
            var latestBots = new Dictionary<string, P.Actor>(liveBotActors);
            if (restoreWorld != null)
                foreach (var actor in restoreWorld.actors) if (IsBotActor(actor.id)) latestBots.TryAdd(actor.id, actor);
            liveBotActors.Clear();
            retiredBots.Clear();
            ClearSettledMigrationMotion();
            ResetMotionPlayback();
            welcomed = false;
            awaitingReboundWorld = client;
            id=newId;fusionClient=client;fusionActors.Clear();livePoseAt.Clear();foreach(var key in views.Keys.ToArray())RemoveView(key);
            if(!client)
            {
                if(targetWorld!=null)for(int i=0;i<World.Blocks.Count;i++)if(World.Blocks[i]){World.Blocks[i].position=targetWorld.blocks[i].position;World.Blocks[i].rotation=targetWorld.blocks[i].rotation;}
                Synced?.SetReplica(false);
                for(int i=0;i<World.Blocks.Count;i++)if(World.Blocks[i]&&!World.Blocks[i].isKinematic&&migrationVelocity!=null&&i<migrationVelocity.Length){World.Blocks[i].linearVelocity=migrationVelocity[i];if(migrationAngular!=null)World.Blocks[i].angularVelocity=migrationAngular[i];}
                if(localPreview!=null)localPreview.NetworkPreview=false;
                var bots=session.SurvivorBots;var handBots=session.HandBots;
                if(bots!=null){bool fill=bots.AutoFill;bots.Clear();bots.AutoFill=fill;bots.Running=true;bots.TargetPopulation=Mathf.Max(10,bots.TargetPopulation);bots.SelectPreset(survivorPreset);}
                if(handBots!=null){handBots.Clear();handBots.Running=true;handBots.SelectPreset(handPreset);}
                var survivorFrames=latestBots.Values.Where(a=>a.kind==NetworkKinds.Survivor).ToArray();
                var handFrames=latestBots.Values.Where(a=>a.kind==NetworkKinds.Hand).ToArray();
                for(int i=0;i<survivors&&bots!=null;i++)
                {
                    var bot=bots.SpawnOne();if(!bot||survivorFrames==null||i>=survivorFrames.Length)continue;
                    var saved=survivorFrames[i];var actor=bot.GetComponent<IModeActor>();
                    var row=session.Modes?.Frame.players.FirstOrDefault(p=>p.id==saved.id);
                    actor?.SetIdentity(saved.id,row?.name??bot.name,row?.team??-1,row?.color??actor.Color);
                    var rotation=row==null?Quaternion.identity:Quaternion.Euler(0,row.viewRotation.eulerAngles.y,0);
                    bot.GetComponent<IPlayableCharacter>()?.Place(saved.position,rotation);
                }
                for(int i=0;i<hands&&handBots!=null;i++){var bot=handBots.SpawnOne();if(bot&&handFrames!=null&&i<handFrames.Length)bot.GetComponent<IPlayableCharacter>()?.Place(handFrames[i].position,Quaternion.identity);}
                receivedWorld=false;targetWorld=null;
            }
            else {Synced?.SetReplica(true);if(localPreview!=null)localPreview.NetworkPreview=true;}
            Status=client?"Host reassigned Ã‚Â· reconnecting castle":"You are the new castle host";
        }
        public byte[] FusionWelcome(string playerID)
        {
            bool survivor = TrySpawn(out var pose);
            // A collapsed map can run out of upright crate tops. Use the mode's normal
            // survivor spawn search before falling back to a flying hand.
            if (!survivor && !session.PlayingHand && session.Modes &&
                RoomGameExperience.ForManagedMatch(session)?.ShouldSuspendActor(playerID) != true)
            {
                var feet = session.Modes.SpawnPoint(-1, 0, "survivor", playerID);
                if (float.IsFinite(feet.sqrMagnitude))
                {
                    pose = new P.Pose(feet, Quaternion.identity);
                    survivor = true;
                }
            }
            fusionActors[playerID] = InitialActor(playerID, survivor, pose);
            return P.Encode(P.Welcome, w => { w.Write(!survivor); P.Write(w, pose); w.Write((session.Player as ISurvivorSettings)?.SaveStaminaRules() ?? "{}"); });
        }
        public void FusionReceiveWelcome(byte[] data)
        {
            if (welcomed) return;
            using var reader = P.Reader(data, P.Welcome);
            reader.ReadBoolean(); P.ReadPose(reader);
            var rules = P.Text(reader, 4096); (session.Player as ISurvivorSettings)?.LoadStaminaRules(rules);
            // Rebinding keeps the applied replica and local placement until the new host responds.
            if (awaitingReboundWorld && receivedWorld) welcomed = true;
            else ReceiveWelcome(data);
        }
        public byte[] FusionCaptureWorld() => FusionCaptureWorld(includeBots: true);
        internal byte[] FusionCaptureWorld(bool includeBots) => P.EncodeWorld(CaptureWorld(includeBots));
        internal byte[] FusionCaptureCheckpoint(bool includeBots, int motionSequence, bool streamsMotion,
            IEnumerable<P.Actor> fallbackBots, out string deltaContext)
        {
            var snapshot = CaptureWorld(includeBots);
            snapshot.motionSequence = motionSequence;
            snapshot.streamsMotion = streamsMotion;
            if (fallbackBots != null) snapshot.actors = snapshot.actors.Concat(fallbackBots).ToArray();
            deltaContext = CastleFusionSession.WorldContext(snapshot);
            return P.EncodeWorld(snapshot);
        }
        public byte[] FusionCapturePlayer() => P.Encode(P.Player, w => P.Write(w, LocalActor()));
        public P.Actor[] FusionCaptureLiveActors()
        {
            var actors=new List<P.Actor>{LocalActor()};
            foreach(var pair in fusionActors)actors.Add(Rebroadcast(pair.Key,pair.Value));
            return actors.ToArray();
        }
        public static byte[] FusionEncodeLivePosesFor(P.Actor[] actors,string recipient)
        {
            var selected=actors.Where(actor=>actor.id!=recipient||actor.kind!=NetworkKinds.Survivor).ToArray();
            return P.Encode(P.Player,writer=>{writer.Write(selected.Length);foreach(var actor in selected)P.Write(writer,actor);});
        }
        public byte[] FusionCaptureLivePoses()=>FusionEncodeLivePosesFor(FusionCaptureLiveActors(),null);
        public void FusionApplyWorld(byte[] data)
        {
            var snapshot=P.DecodeWorld(data);float dt=Time.unscaledTime-lastWorldAt;
            MergeLiveCheckpoint(snapshot);
            if(!snapshot.streamsMotion&&targetWorld!=null&&targetWorld.revision==snapshot.revision&&targetWorld.blocks.Length==snapshot.blocks.Length&&dt>.01f&&dt<1)
            {migrationVelocity=new Vector3[snapshot.blocks.Length];migrationAngular=new Vector3[snapshot.blocks.Length];for(int i=0;i<snapshot.blocks.Length;i++)
                {migrationVelocity[i]=Vector3.ClampMagnitude((snapshot.blocks[i].position-targetWorld.blocks[i].position)/dt,60);
                    var delta=snapshot.blocks[i].rotation*Quaternion.Inverse(targetWorld.blocks[i].rotation);delta.ToAngleAxis(out float angle,out Vector3 axis);if(angle>180)angle-=360;
                    if(axis.sqrMagnitude>0&&!float.IsNaN(axis.x))migrationAngular[i]=Vector3.ClampMagnitude(axis*(angle*Mathf.Deg2Rad/dt),30);}}
            ApplyWorld(snapshot);
            awaitingReboundWorld = false;
        }
        readonly Dictionary<string, float> livePoseAt = new Dictionary<string, float>();

        public void FusionApplyLivePoses(byte[] data, IEnumerable<string> activePlayers, Func<string, bool> acceptActor = null)
            => FusionApplyLivePoses(data, activePlayers, acceptActor, null);

        internal void FusionApplyLivePoses(byte[] data, IEnumerable<string> activePlayers, Func<string, bool> acceptActor,
            Action<P.Actor> applied)
        {
            if (!IsClient || WaitingForWorld) return;
            var active = new HashSet<string>(activePlayers);
            using var reader = P.Reader(data, P.Player);
            int count = P.Count(reader, 64);
            for (int i = 0; i < count; i++)
            {
                var actor = P.ReadActor(reader);
                if (active.Contains(actor.id) && (acceptActor == null || acceptActor(actor.id)) && FusionApplyLiveActor(actor))
                    applied?.Invoke(actor);
            }
        }

        internal bool FusionApplyLiveActor(P.Actor actor)
        {
            if (!IsClient || WaitingForWorld) return false;
            if (actor.id == id)
            {
                if (actor.kind != NetworkKinds.Hand) return false;
                ApplyOwnHandFeedback(actor);
            }
            else ShowActor(actor, false);
            livePoseAt[actor.id] = Time.unscaledTime;
            return true;
        }

        internal bool FusionApplyLiveBot(P.Actor actor)
        {
            if (!FusionApplyLiveActor(actor)) return false;
            liveBotActors[actor.id] = actor;
            return true;
        }

        internal void FusionRemoveLiveBot(string actorId)
        {
            liveBotActors.Remove(actorId);
            livePoseAt.Remove(actorId);
            RemoveView(actorId);
        }

        bool HasFreshPose(string playerID) =>
            livePoseAt.TryGetValue(playerID, out float at) && Time.unscaledTime - at < .5f;

        public void FusionReceivePlayer(string playerID, byte[] data)
        {
            using var reader = P.Reader(data, P.Player);
            var actor = P.ReadActor(reader); actor.id = playerID;
            ShowActor(actor, true);
            fusionActors[playerID] = actor;
        }
        public void FusionRemovePlayer(string playerID) { fusionActors.Remove(playerID); livePoseAt.Remove(playerID); RemoveView(playerID); ParticipantLeft?.Invoke(playerID); }
        public void FusionReceiveSocial(string source,byte[] data) { if(data!=null&&data.Length>0&&data.Length<=16000&&(data[0]==5||data[0]==6))SocialReceived?.Invoke(source,data); }
        public void FusionSuspendPlayer(string playerID) { if (views.TryGetValue(playerID, out var view)) view.Suspend(); }
        static readonly Unity.Profiling.ProfilerMarker ActorRenderMarker = new("DJ.Network.ActorRender");
        static readonly Unity.Profiling.ProfilerMarker ReplicaBlocksMarker = new("DJ.Network.ReplicaBlocks");
        static readonly Unity.Profiling.ProfilerMarker ActorStateMarker = new("DJ.Network.ActorState");

        public void FusionRender()
        {
            using var actorRender = ActorRenderMarker.Auto();
            foreach(var pair in views)if(NetworkActors.Alive(pair.Value)&&!SuspendManagedView(pair.Key,pair.Value))pair.Value.Render(Time.unscaledDeltaTime);
            if(IsClient&&receivedWorld&&session.PlayingHand&&localPreview is INetworkActorView preview&&!SuspendManagedView(id,preview))preview.Render(Time.unscaledDeltaTime);
        }
        List<Nearby> Choices() => nearby.Values.Where(p => p.info.available && Time.unscaledTime - p.seen < 5).OrderBy(p => p.info.name).ToList();
        Nearby Selected() { var list = Choices(); return list.Count == 0 ? null : list[selectedIndex % list.Count]; }
        Pending FirstPending() => pending.Values.OrderBy(p => p.expires).FirstOrDefault();
        public void NextNearby() { selectedIndex++; }
        public void RequestSelected() { var p = Selected(); if (p != null) Request(p); else Status = "No demos found. Use the same Wi-Fi; guest-network isolation can block discovery."; }
        void Request(Nearby peer)
        {
            if (IsClient || connecting || HumanCount > 1) { Status = "Leave the current session before joining another demo."; return; }
            requested = peer; requestedAt = Time.unscaledTime; lastRequest = -100;
            Status = "Requesting to join " + peer.info.name + "Ã¢â‚¬Â¦";
        }
        public void InviteSelected()
        {
            var peer = Selected();
            if (peer == null || IsClient || connecting) return;
            invitations[peer.info.id] = Time.unscaledTime + 30;
            Send("invite", peer); Status = "Invite sent to " + peer.info.name;
        }
        public void AcceptPending()
        {
            var p = FirstPending(); if (p == null) return;
            pending.Remove(p.peer.info.id);
            if (p.invite) Request(p.peer); else Approve(p.peer);
        }
        public void DeclinePending()
        {
            var p = FirstPending(); if (p == null) return;
            Send("decline", p.peer); pending.Remove(p.peer.info.id);
            Status = "Declined " + p.peer.info.name;
        }
        void Approve(Nearby peer)
        {
            if (IsClient || connecting || requested != null) return;
            if (!grants.TryGetValue(peer.info.id, out var grant) || grant.expires < Time.unscaledTime)
            {
                grant = new Grant { token = Guid.NewGuid().ToString("N"), address = peer.address, expires = Time.unscaledTime + 30 };
                grants[peer.info.id] = grant;
            }
            Send("approve", peer, grant.token); Status = "Accepted " + peer.info.name;
        }
        void Send(string kind, Nearby peer = null, string token = null)
        {
            var message = new Advertisement { id = id, name = displayName, port = transport?.Port ?? 0,
                available = !IsClient && !connecting && requested == null, kind = kind, target = peer?.info.id, token = token };
            transport?.Advertise(Encoding.UTF8.GetBytes(JsonUtility.ToJson(message)), peer?.address);
        }
        void Receive(CastleLanTransport.Datagram packet)
        {
            Advertisement m;
            try { m = JsonUtility.FromJson<Advertisement>(Encoding.UTF8.GetString(packet.Data)); }
            catch { return; }
            if (m == null || m.app != P.Version || string.IsNullOrEmpty(m.id) || m.id.Length > 64 || m.id == id || m.name == null || m.name.Length > 64 || m.port < 1 || m.port > 65535) return;
            if (!string.IsNullOrEmpty(m.target) && m.target != id) return;
            if (!nearby.TryGetValue(m.id, out var peer))
            {
                if (nearby.Count >= 256) return;
                nearby[m.id] = peer = new Nearby();
            }
            peer.info = m; peer.address = packet.Endpoint.Address; peer.seen = Time.unscaledTime;
            if (m.kind == "beacon") return;
            if (m.kind == "decline")
            {
                pending.Remove(m.id); invitations.Remove(m.id);
                if (requested?.info.id == m.id && !connecting) { requested = null; Status = peer.info.name + " declined the request."; }
                return;
            }
            if (m.kind == "approve" && requested?.info.id == m.id && !connecting && !IsClient && !string.IsNullOrEmpty(m.token))
            {
                connecting = true; requestedToken = m.token;
                int attempt = ++connectAttempt;
                transport.Connect(peer.address, m.port, (link, error) => completions.Enqueue(() =>
                {
                    if (!this || attempt != connectAttempt) { link?.Dispose(); return; }
                    connecting = false;
                    if (error != null) { Status = "Could not join: " + error; requested = null; return; }
                    host = link; lastWorldAt = Time.unscaledTime;
                    host.Send(P.Encode(P.Hello, w => { w.Write(P.Version); w.Write(id); w.Write(requestedToken); }));
                    Status = "Joining " + peer.info.name + " Ã‚Â· receiving current demoÃ¢â‚¬Â¦";
                }));
                return;
            }
            if (IsClient || connecting || requested != null) return;
            if (m.kind == "request")
            {
                if (grants.ContainsKey(m.id) || invitations.TryGetValue(m.id, out var until) && until > Time.unscaledTime) { Approve(peer); return; }
                if (!pending.ContainsKey(m.id)) { pending[m.id] = new Pending { peer = peer, expires = Time.unscaledTime + 30 }; Status = PendingLabel; session.SetMenu(true); }
            }
            else if (m.kind == "invite" && HumanCount == 1)
            {
                if (!pending.ContainsKey(m.id)) { pending[m.id] = new Pending { peer = peer, expires = Time.unscaledTime + 30, invite = true }; Status = PendingLabel; session.SetMenu(true); }
            }
        }
        void Update()
        {
            if (fusionMode)
            {
                if (IsClient && receivedWorld && !awaitingReboundWorld)
                    using (ReplicaBlocksMarker.Auto())
                    {
                        if (targetWorld?.streamsMotion == true) RenderBlockMotion();
                        else InterpolateWorld();
                    }
                return;
            }
            if (session == null || transport == null) return;
            while (completions.TryDequeue(out var action)) action();
            for (int i = 0; i < 64 && transport.Discovery.TryDequeue(out var packet); i++) Receive(packet);
            while (transport.Errors.TryDequeue(out var error)) Status = "LAN: " + error;
            float now = Time.unscaledTime;
            if (now >= nextBeacon)
            {
                nextBeacon = now + 1; Send("beacon");
                foreach (var key in nearby.Where(p => now - p.Value.seen > 6).Select(p => p.Key).ToArray()) nearby.Remove(key);
                foreach (var key in pending.Where(p => p.Value.expires < now).Select(p => p.Key).ToArray()) pending.Remove(key);
                foreach (var key in grants.Where(p => p.Value.expires < now).Select(p => p.Key).ToArray()) grants.Remove(key);
                foreach (var key in invitations.Keys.ToArray())
                {
                    if (invitations[key] < now) invitations.Remove(key);
                    else if (nearby.TryGetValue(key, out var peer)) Send("invite", peer);
                }
            }
            if (requested != null && !connecting && !IsClient)
            {
                if (now - requestedAt > 30) { requested = null; Status = "Join request expired. You can try again."; }
                else if (now - lastRequest > 1) { lastRequest = now; Send("request", requested); }
            }
            while (transport.Accepted.TryDequeue(out var link))
            {
                if (IsClient || connecting || requested != null) link.Dispose();
                else connections.Add(new Connection { link = link, connected = now, lastPose = now });
            }
            ProcessConnections();
            if (host != null)
            {
                try
                {
                    while (host.Controls.TryDequeue(out var control)){if(control[0]==6)SocialReceived?.Invoke("host",control);else ReceiveWelcome(control);}
                    for(int n=0;n<32&&host.Audio.TryDequeue(out var audio);n++)SocialReceived?.Invoke("host",audio);
                    var state = welcomed ? host.TakeState() : null;
                    if (state != null) ApplyWorld(P.DecodeWorld(state));
                    if (host.Closed || now - lastWorldAt > 12) Leave("Host disconnected Ã‚Â· continuing locally from the last received state.");
                }
                catch (Exception e) { Leave("Join ended: " + e.Message); }
            }
            if (IsClient && receivedWorld) InterpolateWorld();
            foreach(var pair in views)if(NetworkActors.Alive(pair.Value)&&!SuspendManagedView(pair.Key,pair.Value))pair.Value.Render(Time.unscaledDeltaTime);
            if(IsClient&&receivedWorld&&session.PlayingHand&&localPreview is INetworkActorView preview&&!SuspendManagedView(id,preview))preview.Render(Time.unscaledDeltaTime);
        }
        void ProcessConnections()
        {
            for (int i = connections.Count - 1; i >= 0; i--)
            {
                var c = connections[i];
                try
                {
                    while (c.link.Controls.TryDequeue(out var control))
                    {
                        if(control[0]==6&&c.id!=null){SocialReceived?.Invoke(c.id,control);continue;}
                        if (c.id != null) throw new InvalidDataException("Duplicate handshake");
                        using var r = P.Reader(control, P.Hello);
                        string version = P.Text(r), peerID = P.Text(r), token = P.Text(r);
                        if (version != P.Version || !grants.TryGetValue(peerID, out var grant) || grant.expires < Time.unscaledTime || grant.token != token || grant.address.ToString() != c.link.Address || connections.Any(other => other != c && other.id == peerID))
                            throw new InvalidDataException("Join was not approved");
                        c.id = peerID; grants.Remove(peerID); invitations.Remove(peerID); pending.Remove(peerID);
                        bool survivor = TrySpawn(out var spawn);
                        c.actor = InitialActor(peerID, survivor, spawn);
                        c.link.Send(P.Encode(P.Welcome, w => { w.Write(!survivor); P.Write(w, spawn); }));
                        c.link.Send(P.EncodeWorld(CaptureWorld()), true);
                        Status = "Hosting " + HumanCount + " humans Ã‚Â· live local demo";
                        // Humans do not consume the demo's ten-slot bot budget.
                    }
                    for(int n=0;n<32&&c.link.Audio.TryDequeue(out var audio);n++)if(c.id!=null)SocialReceived?.Invoke(c.id,audio);
                    var state = c.link.TakeState();
                    if (state != null && c.id != null)
                    {
                        using var r = P.Reader(state, P.Player);
                        var actor = P.ReadActor(r); actor.id = c.id;
                        c.actor = actor; c.lastPose = Time.unscaledTime;
                        ShowActor(actor, true);
                    }
                }
                catch (Exception e) { Debug.LogWarning("LAN peer rejected: " + e.Message); c.link.Dispose(); }
                if (c.link.Closed || c.id == null && Time.unscaledTime - c.connected > 5 || Time.unscaledTime - c.lastPose > 12)
                {
                    c.link.Dispose(); connections.RemoveAt(i);
                    if (c.id != null) {RemoveView(c.id);ParticipantLeft?.Invoke(c.id);}
                }
                else if (c.id != null && Time.unscaledTime - c.lastPose > 1 && views.TryGetValue(c.id, out var stale)) stale.Suspend();
            }
        }
        bool spawnHand;
        P.Pose spawnPose;
        void ReceiveWelcome(byte[] data)
        {
            if(welcomed)throw new InvalidDataException("Duplicate welcome");
            using var r = P.Reader(data, P.Welcome);
            spawnHand = r.ReadBoolean(); spawnPose = P.ReadPose(r);
            StopBots();
            session.SetMenu(true);
            if (localPreview != null) localPreview.NetworkPreview = true;
            welcomed=true;
        }
        P.Actor InitialActor(string actorID, bool survivor, P.Pose spawn)
        {
            return P.Spawn(actorID, survivor ? NetworkKinds.Survivor : NetworkKinds.Hand, spawn, Context(true));
        }
        public bool TrySpawn(out P.Pose spawn)
        {
            Physics.SyncTransforms();
            var sites = World.Blocks.Where(b => b && b.gameObject.activeInHierarchy && b.position.y > 0 && (b.isKinematic || b.linearVelocity.sqrMagnitude < 1) && Vector3.Dot(b.rotation * Vector3.up, Vector3.up) > .97f).OrderByDescending(b => b.position.y);
            foreach (var rb in sites)
            {
                for (int lane = -1; lane <= 1; lane++)
                {
                    // The local survivor checks whether a body like it could stand there.
                    if (!(session.Player is ISurvivorSettings probe) || !probe.TryStandOn(rb, lane * .28f, out var p)) continue;
                    if (!session.PlayingHand && Vector3.Distance(session.Player.transform.position, p) < 1) continue;
                    if (connections.Any(c => c.actor != null && c.actor.kind == NetworkKinds.Survivor && Vector3.Distance(c.actor.position, p) < 1)) continue;
                    if (fusionActors.Values.Any(a => a.kind == NetworkKinds.Survivor && Vector3.Distance(a.position, p) < 1)) continue;
                    if (NetworkActors.Local.Any(a => NetworkActors.Alive(a) && a.NetworkKind == NetworkKinds.Survivor && a.NetworkActive && !IsOwnCharacter(a) && Vector3.Distance(a.NetworkPosition, p) < 1)) continue;
                    if (session.SurvivorBots != null && session.SurvivorBots.Members.Any(bot => bot && bot.activeInHierarchy && Vector3.Distance(bot.transform.position, p) < 1)) continue;
                    var heading = Vector3.ProjectOnPlane(World.Center - p, Vector3.up);
                    spawn = new P.Pose(p, heading.sqrMagnitude > .01f ? Quaternion.LookRotation(heading) : Quaternion.identity); return true;
                }
            }
            // No room on top: join as a flying hand, floating beside the map.
            spawn = new P.Pose(World.Center + new Vector3(0, Mathf.Max(5, World.TopHeight - World.Center.y + 3), -World.Radius - 10), Quaternion.identity);
            return false;
        }
        void LateUpdate()
        {
            if (!session || !NetworkActors.Alive(session.Player) || transport == null) return;
            float now = Time.unscaledTime;
            if (IsClient && receivedWorld && now >= nextPose)
            {
                nextPose = now + 1f / 30;
                var actor = LocalActor(); host.Send(P.Encode(P.Player, w => P.Write(w, actor)), true);
            }
            else if (!IsClient && connections.Any(c => c.id != null) && now >= nextState)
            {
                nextState = now + 1f / 15;
                var data = P.EncodeWorld(CaptureWorld());
                foreach (var c in connections) if (c.id != null) c.link.Send(data, true);
            }
        }
        // The character this machine's person is playing right now, read through Core.
        P.Actor LocalActor()
        {
            var who = (session.PlayingHand ? session.Hand : session.Player).gameObject.GetComponent<INetworkActor>();
            if (who != null) return P.Capture(id, who);
            var at = session.PlayingHand ? session.Hand.transform : session.Player.transform;
            return InitialActor(id, !session.PlayingHand, new P.Pose(at.position, at.rotation));
        }
        // Joined machines show the host's bots instead of running their own.
        void StopBots()
        {
            if (session.SurvivorBots != null) { session.SurvivorBots.Clear(); session.SurvivorBots.Running = false; }
            var hands = session.HandBots;
            if (hands != null) { hands.Clear(); hands.Running = false; }
        }
        void ResumeBots()
        {
            if (session.SurvivorBots != null) session.SurvivorBots.Running = true;
            if (session.HandBots != null) session.HandBots.Running = true;
        }
        bool IsOwnCharacter(INetworkActor a) => a is Component c && c && (c.gameObject == session.Player.gameObject || c.gameObject == session.Hand.gameObject);
        NetworkContext Context(bool host, string id = null) => new NetworkContext
        {
            host = host, localSurvivor = session.Player.gameObject, localHand = session.Hand.gameObject, actorId = id,
            sendImpact = (actor, push, damage) => GetComponent<CastleFusionSession>()?.QueueDisasterImpact(actor, push, damage)
        };
        // A joined player's character, as the host currently has it (a host-simulated hand sends its real bones).
        P.Actor Rebroadcast(string actorID, P.Actor stored) =>
            views.TryGetValue(actorID, out var view) && NetworkActors.Alive(view) ? P.Capture(actorID, view) : stored;
        P.Snapshot CaptureWorld(bool includeBots = true)
        {
            var w = Synced; var blocks = World.Blocks;
            var s = new P.Snapshot { revision = w.Revision, settings = w.SaveLayout(), origin = new P.Pose(w.Root.position, w.Root.rotation), originScale = w.Root.localScale,
                blocks = new P.Pose[blocks.Count], active = new bool[blocks.Count] };
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i]; s.blocks[i] = b ? new P.Pose(b.position, b.rotation) : new P.Pose(Vector3.zero, Quaternion.identity);
                s.active[i] = b && b.gameObject.activeSelf;
            }
            var actors = new List<P.Actor> { LocalActor() };
            foreach (var c in connections) if (c.actor != null) actors.Add(Rebroadcast(c.id, c.actor));
            foreach (var pair in fusionActors) actors.Add(Rebroadcast(pair.Key, pair.Value));
            if (!includeBots)
            {
                s.actors = actors.ToArray();
                return s;
            }
            CaptureBotActors(actors);
            s.actors = actors.ToArray(); return s;
        }

        internal void CaptureBotActors(List<P.Actor> actors)
        {
            foreach (var bot in BotSources()) actors.Add(P.Capture(bot.id, bot.actor));
        }

        internal IEnumerable<(string id, INetworkActor actor)> BotSources()
        {
            var captured = new HashSet<INetworkActor>();
            foreach (var local in NetworkActors.Local)
                if (NetworkActors.Alive(local) && !IsOwnCharacter(local) && local is Component part)
                {
                    if (captured.Add(local)) yield return (LocalActorId(part), local);
                }
            // Driven NPC avatars deliberately do not register as local input devices.
            if (session.SurvivorBots != null)
                foreach (var member in session.SurvivorBots.Members)
                {
                    if (!member) continue;
                    var actor = member.GetComponent<INetworkActor>();
                    if (!NetworkActors.Alive(actor) || !captured.Add(actor)) continue;
                    yield return (LocalActorId(member.transform), actor);
                }
        }

        internal void AddInteractiveBlockPositions(List<Vector3> positions)
        {
            if (NetworkActors.Alive(session.Player) && session.Player.gameObject.GetComponent<IModeActor>() is { } local)
            {
                if (local.StandingBody) positions.Add(local.StandingBody.position);
                positions.Add(local.HandPose(true).position);
                positions.Add(local.HandPose(false).position);
            }
            if (session.PlayingHand && NetworkActors.Alive(session.Hand)) positions.Add(session.Hand.transform.position);
            foreach (string peer in fusionActors.Keys)
                if (views.TryGetValue(peer, out var view) && view is IModeActor actor)
                {
                    if (actor.StandingBody) positions.Add(actor.StandingBody.position);
                    positions.Add(actor.HandPose(true).position);
                    positions.Add(actor.HandPose(false).position);
                }
        }
        static string LocalActorId(Component part)
        {
            string social = part.GetComponent<ISocialBot>()?.NetworkId;
            if (!string.IsNullOrEmpty(social)) return social;
            if (part.GetComponent<INetworkActor>()?.NetworkKind == NetworkKinds.Hand) return "bot-hand:" + part.GetInstanceID();
            return part.GetComponent<IModeActor>()?.ActorId ?? ("local:" + part.GetInstanceID());
        }
        void ApplyWorld(P.Snapshot s)
        {
            var w = Synced;
            bool rebuild = !receivedWorld || hostRevision != s.revision;
            if (rebuild)
            {
                if (!w.LoadLayout(s.settings, s.blocks.Length, new Pose(s.origin.position, s.origin.rotation), s.originScale))
                    throw new InvalidDataException("Demo layouts do not match");
                hostRevision = s.revision;
                w.SetReplica(true);
                previousBlocks = new P.Pose[World.Blocks.Count];
                ResetMotionPlayback();
            }
            if (s.streamsMotion) PrepareMotionPlayback(s.blocks.Length);
            else ResetMotionPlayback();
            var blocks = World.Blocks;
            if (blocks.Count != s.blocks.Length) throw new InvalidDataException("Demo block count changed unexpectedly");
            movingBlocks.Clear();
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (!b) continue;
                var target = s.blocks[i];
                if (!rebuild && s.active[i] && i < CastleFusionSession.NativeColumnCount &&
                    b.TryGetComponent<Fusion.NetworkTransform>(out _)) continue;
                if (rebuild)
                {
                    b.position = target.position;
                    b.rotation = target.rotation;
                }
                else if (s.streamsMotion)
                {
                    if (!CastleFusionSession.LivePoseWindow.Newer(blockSequences[i], s.motionSequence, s.motionSequence != 0))
                        EndBlockForecast(i, b, Time.unscaledTime);
                    if (targetWorld == null || targetWorld.blocks[i].position != target.position ||
                        targetWorld.blocks[i].rotation != target.rotation || targetWorld.active[i] != s.active[i])
                        QueueBlockMotion(i, b, target, s.active[i], Time.unscaledTime);
                }
                else
                {
                    var previous = new P.Pose(b.position, b.rotation);
                    if (!previous.position.Equals(target.position) || !previous.rotation.Equals(target.rotation))
                    {
                        previousBlocks[i] = previous;
                        movingBlocks.Add(i);
                    }
                }
                if (b.gameObject.activeSelf != s.active[i]) b.gameObject.SetActive(s.active[i]);
            }
            targetWorld = s; worldAt = lastWorldAt = Time.unscaledTime;
            var present = new HashSet<string>();
            foreach(var actor in s.actors)
            {
                present.Add(actor.id);
                if (retiredBots.Contains(actor.id)) continue;
                if(HasFreshPose(actor.id))continue;
                if(actor.id==id)
                {
                    if (session.PlayingHand && actor.kind == NetworkKinds.Hand) ApplyOwnHandFeedback(actor);
                }
                else ShowActor(actor,false);
            }
            foreach (var key in views.Keys.Where(key => !present.Contains(key) && !HasFreshPose(key) && !liveBotActors.ContainsKey(key)).ToArray())
            { livePoseAt.Remove(key); RemoveView(key); }
            if (!receivedWorld)
            {
                receivedWorld = true; InterpolateWorld(); Physics.SyncTransforms();
                session.SetRoleForMode(spawnHand);
                if (spawnHand) session.Hand.Place(spawnPose.position, spawnPose.rotation);
                else session.Player.Place(spawnPose.position, spawnPose.rotation);
                Status = spawnHand ? "Joined as flying hand Ã‚Â· no safe survivor spawn remained" : "Joined as survivor Ã‚Â· live local demo";
                requested = null; session.SetMenu(false);
            }
        }
        void InterpolateWorld()
        {
            if (targetWorld == null || movingBlocks.Count == 0) return;
            float t = Mathf.Clamp01((Time.unscaledTime - worldAt) * 15);
            var blocks = World.Blocks;
            foreach (int i in movingBlocks)
            {
                var previous = previousBlocks[i];
                var target = targetWorld.blocks[i];
                var body = blocks[i];
                body.position = Vector3.Lerp(previous.position, target.position, t);
                body.rotation = Quaternion.Slerp(previous.rotation, target.rotation, t);
            }
            if (t >= 1) movingBlocks.Clear();
        }
        void ApplyOwnHandFeedback(P.Actor actor)
        {
            if(!IsClient||!receivedWorld||!session.PlayingHand||actor.id!=id||actor.kind!=NetworkKinds.Hand)return;
            if(localPreview is INetworkActorView view)
                using(var reader=P.StateReader(actor)){view.ReadState(reader,actor.active);SuspendManagedView(actor.id,view);}
        }
        void ShowActor(P.Actor actor, bool authoritative)
        {
            using var marker = ActorStateMarker.Auto();
            if (views.TryGetValue(actor.id, out var view) && (!NetworkActors.Alive(view) || view.NetworkKind != actor.kind)) { RemoveView(actor.id); view = null; }
            if (view == null)
            {
                var root = new GameObject("LAN player " + actor.id);
                view = NetworkActors.CreateView(actor.kind, root, Context(authoritative, actor.id));
                if (view == null) { Destroy(root); return; }
                views[actor.id] = view;
            }
            using (var reader = P.StateReader(actor)) view.ReadState(reader, actor.active);
            SuspendManagedView(actor.id,view);
            actor.position = view.NetworkPosition;
        }
        bool SuspendManagedView(string actorId,INetworkActorView view)
        {
            if(RoomGameExperience.ForManagedMatch(session)?.ShouldSuspendActor(actorId)!=true)return false;
            view.Suspend();return true;
        }
        void RemoveView(string key) { if (views.TryGetValue(key, out var view) && view is Component c && c) { c.gameObject.SetActive(false); Destroy(c.gameObject); } views.Remove(key); }
        public void LeaveSession()
        {
            if (fusionMode) { GetComponent<CastleFusionSession>().Leave(); return; }
            Leave("Local session ended Ã‚Â· continuing this demo locally.");
        }
        void Leave(string reason)
        {
            connectAttempt++; connecting = false; requested = null;
            host?.Dispose(); host = null;
            foreach (var c in connections) c.link.Dispose(); connections.Clear();
            foreach (var key in views.Keys.ToArray()) RemoveView(key);
            if (receivedWorld)
                Synced?.SetReplica(false);
            welcomed=false;receivedWorld = awaitingReboundWorld = false; hostRevision = -1; targetWorld = null;
            if (localPreview != null) localPreview.NetworkPreview = false;
            ResumeBots();
            pending.Clear(); grants.Clear(); invitations.Clear(); Status = reason;
        }
        void OnDestroy()
        {
            ClearBlockForecasts();
            connectAttempt++; transport?.Dispose();
            while (completions.TryDequeue(out var completion)) completion();
            foreach (var view in views.Values) if (view is Component c && c) Destroy(c.gameObject);
            if (!fusionMode) Application.runInBackground = oldRunInBackground;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (multicastLock != null) { multicastLock.Call("release"); multicastLock.Dispose(); }
#endif
        }
        internal void FusionRoomNotice(string notice)
        {if(!string.IsNullOrEmpty(notice)&&notice.Length<=128)Status=notice;}
        public bool CanLeave => IsClient || HumanCount > 1 || requested != null || connecting;
        IslandRoomConnection Room => fusionMode ? IslandRoomConnection.Instance : null;
        public string RoomInfo => Room && Room.Connected ? "Room: " + Room.Code + " \u00b7 " + Room.HumanCount + " players" : "";
        public string DiscoveryStatus
        {
            get
            {
                if (!Room) return "";
                var inviteStatus=Room.Discovery?.InviteStatus;
                return !string.IsNullOrEmpty(inviteStatus) ? inviteStatus : Room.DiscoveryNotice;
            }
        }
        public bool CanToggleSharedControls => Room && Room.CanConfigure && !Room.Migrating && !Room.RoomSceneBusy && !Room.SwitchingMap && ((IDevelopmentExperienceSource)Room).DevelopmentExperience;
        public bool SharedControls => Room && Room.SharedDemoControls;
        public void ToggleSharedControls() { if (CanToggleSharedControls) Room.SetSharedControls(!Room.SharedDemoControls); }
        public bool CanInviteNearby => Room && Room.Connected&&!Room.Busy;
        public void InviteNearby() { if (CanInviteNearby) Room.InviteNearby(); }
        public string InvitationFrom => Room && Room.Discovery?.Invitation != null ? Room.Discovery.Invitation.message.name : "";
        public void DismissInvitation() => Room?.Discovery?.Dismiss();
    }
}
