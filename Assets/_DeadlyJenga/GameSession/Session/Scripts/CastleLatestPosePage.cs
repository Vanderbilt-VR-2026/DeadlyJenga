using Fusion;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    // A runtime-baked state page for one actor. Replication supersedes old poses.
    public sealed class CastleLatestPosePage : NetworkBehaviour
    {
        internal const uint PrefabNumber = 100001;
        internal const int ByteCapacity = 1792;
        [Networked, Capacity(ByteCapacity / 4)] NetworkArray<int> Words => default;
        [Networked] int SceneEpoch { get; set; }
        [Networked] int Length { get; set; }
        [Networked] int Sequence { get; set; }
        [Networked] int AcceptedInput { get; set; }
        [Networked] bool Bot { get; set; }
        [Networked] bool Disaster { get; set; }
        [Networked] bool Visitor { get; set; }
        [Networked] bool Ordnance { get; set; }

        CastleLatestPoseProvider provider;
        int appliedSequence;
        internal int PublishedSequence => Sequence;
        internal string LobbyActor { get; set; }
        internal string MatchBot { get; set; }
        internal string MatchVisitor { get; set; }
        public override void Spawned() => provider = Runner.GetComponent<CastleLatestPoseProvider>();
        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            var lobbyRoom = IslandRoomConnection.Instance;
            if (lobbyRoom && LobbyActor != null) lobbyRoom.ForgetLobbyPosePage(runner, this);
            if (provider && provider.Session && MatchBot != null) provider.Session.ForgetMatchBotPage(runner, this);
            if (provider && provider.Session && MatchVisitor != null) provider.Session.ForgetVisitorPage(runner, this);
        }

        internal void Publish(int scene, int sequence, int acceptedInput, byte[] payload,
            bool bot = false, bool disaster = false, bool visitor = false, bool ordnance = false)
        {
            var words = Words;
            for (int start = 0; start < payload.Length; start += 4)
            {
                int value = 0;
                for (int i = 0; i < 4 && start + i < payload.Length; i++)
                    value |= payload[start + i] << (8 * i);
                if (words[start / 4] != value) words.Set(start / 4, value);
            }
            SceneEpoch = scene;
            Length = payload.Length;
            AcceptedInput = acceptedInput;
            Bot = bot;
            Disaster = disaster;
            Visitor = visitor;
            Ordnance = ordnance;
            Sequence = sequence;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || !Runner.IsForward) return;
            if (SceneEpoch < 0)
            {
                var lobbyRoom = IslandRoomConnection.Instance;
                if (lobbyRoom) lobbyRoom.ReadLobbyInputs(Runner);
            }
            else if (provider && provider.Session) provider.Session.ReadLatestInputs(Runner);
        }

        public override void Render()
        {
            if (HasStateAuthority || !CastleFusionSession.LivePoseWindow.Newer(Sequence, appliedSequence, appliedSequence != 0) ||
                Length < 1 || Length > ByteCapacity)
                return;
            bool lobby = SceneEpoch < 0;
            var lobbyRoom = lobby ? IslandRoomConnection.Instance : null;
            if (lobby ? !lobbyRoom || !lobbyRoom.AcceptLobbyPosePage(Runner, SceneEpoch) :
                !provider || !provider.Session || !provider.Session.AcceptLatestPage(Runner, SceneEpoch)) return;
            if (!lobby && Visitor && !provider.Session.LocalLobbyVisit) return;
            var bytes = new byte[Length];
            var words = Words;
            for (int start = 0; start < bytes.Length; start += 4)
            {
                int value = words[start / 4];
                for (int i = 0; i < 4 && start + i < bytes.Length; i++)
                    bytes[start + i] = (byte)(value >> (8 * i));
            }
            appliedSequence = Sequence;
            if (lobby) lobbyRoom.ReadLobbyPosePage(this, bytes);
            else if (Disaster) provider.Session.ReadDisasterPage(bytes, appliedSequence, AcceptedInput);
            else if (Ordnance) provider.Session.ReadOrdnancePage(bytes, appliedSequence, AcceptedInput);
            else if (Visitor) provider.Session.ReadVisitorPage(this, bytes);
            else provider.Session.ReadLatestPage(this, bytes, appliedSequence, AcceptedInput, Bot);
        }
    }

    public static class PileupForecastColumn
    {
        // First authored column (Core 01), in bottom-to-top layout order.
        public const int Count = 23;

        public static NetworkObject Attach(Rigidbody body, NetworkObjectBaker baker)
        {
            var instance = body.gameObject.AddComponent<NetworkObject>();
            var motion = body.gameObject.AddComponent<NetworkTransform>();
            motion.SyncParent = false;
            motion.PhysicsSettings.ForecastEnabled = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            baker.Bake(body.gameObject);
            return instance;
        }
    }

    internal sealed class CastleLatestPoseProvider : NetworkObjectProviderDefault
    {
        internal CastleFusionSession Session;
        readonly NetworkObjectBaker baker = new NetworkObjectBaker();

        public override NetworkObjectAcquireResult AcquireInstance(NetworkRunner runner,
            in NetworkObjectAcquireContext context, out NetworkObject instance)
        {
            if (NativeIndex(context.TypeId, out int index))
            {
                instance = null;
                var body = Session ? Session.NativeBody(index) : null;
                if (!body || body.GetComponent<NetworkObject>()) return NetworkObjectAcquireResult.Retry;
                if (!body.gameObject.activeSelf) body.gameObject.SetActive(true);
                instance = PileupForecastColumn.Attach(body, baker);
                Session.BindNativeBlock(index, instance);
                return NetworkObjectAcquireResult.Success;
            }
            if (!context.TypeId.IsPrefab || context.TypeId.AsPrefabId.RawValue is not
                (CastleLatestPosePage.PrefabNumber or CastleBlockMotionPage.PrefabNumber))
                return base.AcquireInstance(runner, context, out instance);
            bool block = context.TypeId.AsPrefabId.RawValue == CastleBlockMotionPage.PrefabNumber;
            var root = new GameObject(block ? "Castle block motion" : "Castle actor pose");
            instance = root.AddComponent<NetworkObject>();
            if (block) root.AddComponent<CastleBlockMotionPage>();
            else root.AddComponent<CastleLatestPosePage>();
            baker.Bake(root);
            if (context.DontDestroyOnLoad) runner.MakeDontDestroyOnLoad(root);
            else runner.MoveToRunnerScene(root);
            return NetworkObjectAcquireResult.Success;
        }

        static bool NativeIndex(NetworkObjectTypeId type, out int index)
        {
            index = type.IsPrefab ? (int)(type.AsPrefabId.RawValue - CastleFusionSession.NativeColumnPrefab) : -1;
            return (uint)index < CastleFusionSession.NativeColumnCount;
        }

        public override void ReleaseInstance(NetworkRunner runner, in NetworkObjectReleaseContext context)
        {
            if (NativeIndex(context.TypeId, out _))
            {
                // The map owns this object and its lifetime, including layout rebuilds.
                if (!context.IsBeingDestroyed && context.Object)
                {
                    if (!runner.IsServer) context.Object.GetComponent<Rigidbody>().isKinematic = true;
                    Destroy(context.Object.GetComponent<NetworkTransform>());
                    Destroy(context.Object);
                }
                return;
            }
            if (!context.TypeId.IsPrefab || context.TypeId.AsPrefabId.RawValue is not
                (CastleLatestPosePage.PrefabNumber or CastleBlockMotionPage.PrefabNumber))
                base.ReleaseInstance(runner, context);
            else if (!context.IsBeingDestroyed && context.Object)
                Destroy(context.Object.gameObject);
        }
    }
}
