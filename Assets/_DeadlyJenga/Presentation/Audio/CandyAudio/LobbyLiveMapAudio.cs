using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // Q111: what you would hear in the live match, played quietly from the Showtime Plaza miniature.
    // The match keeps running on this machine during a lobby visit, so its sounds are already being
    // triggered here; the engine used to cull them for being far from the lobby listener. This ear
    // stands where the player-POV screen looks (the leading player or bot) and the engine plays what
    // it hears at the matching spot on the miniature. A small bed (map music + coast) sits under it.
    // No extra AudioSources and no audio capture: at most 6 pooled engine voices.
    public sealed class LobbyLiveMapAudio : MonoBehaviour, ICandyRemoteEar
    {
        public const int VoiceCap = 6;
        const int BedSlots = 2;
        const float ListenRange = 30, FadeSeconds = .6f, CoverMargin = 10;
        const float MusicLevel = .32f, CoastLevel = .5f;

        LobbyLiveMap display;
        ISessionInfo viewer;
        ILobbyMatchVisitControls visit;
        LobbySpectatorTVWall povWall;
        Transform bedAnchor;
        IWorldQuery fitted;
        Vector3 origin;
        Bounds footprint;
        float scale, gain, nextWallSearch;
        bool wanted;

        public bool Live => wanted || gain > .001f;
        public bool Wanted => wanted;
        public float Gain => gain;
        public Vector3 Ear { get; private set; }
        public IModeActor Followed { get; private set; }
        public Transform BedAnchor => bedAnchor;
        public int MaxVoices => VoiceCap;
        public int BedVoices => BedSlots;
        public float EventsPerSecond => 6;
        public float MinDistance => 3;
        public float MaxDistance => 25;

        internal void Initialize(LobbyLiveMap map, ISessionInfo session)
        {
            display = map;
            viewer = session;
            visit = session as ILobbyMatchVisitControls;
            bedAnchor = new GameObject("Audio - live map bed").transform;
            bedAnchor.SetParent(transform, false);
        }

        public bool Covers(Vector3 p) => fitted != null &&
            Mathf.Abs(p.x - origin.x) <= footprint.extents.x + CoverMargin &&
            Mathf.Abs(p.z - origin.z) <= footprint.extents.z + CoverMargin &&
            p.y > origin.y - CoverMargin && p.y < footprint.max.y + 80;

        public Vector3 Project(Vector3 p)
        {
            var mini = display ? display.Miniature : null;
            if (!mini) return transform.position;
            return mini.parent.TransformPoint(mini.localPosition + (p - origin) * scale);
        }

        void LateUpdate()
        {
            var engine = CandyAudioEngine.Instance;
            if (!engine) return;
            var listener = engine.Listener;
            var world = Services.World;
            wanted = display && visit?.VisitingLobby == true && MatchRuntime.Current?.Frame?.phase == RoundPhase.Playing &&
                world != null && listener && (listener.position - transform.position).sqrMagnitude < ListenRange * ListenRange;
            if (wanted && !ReferenceEquals(world, fitted))
            {
                fitted = LobbyLiveMap.Fit(world, out origin, out footprint, out scale) ? world : null;
                wanted = fitted != null;
            }
            gain = Mathf.MoveTowards(gain, wanted ? 1 : 0, Time.unscaledDeltaTime / FadeSeconds);

            // Only claim the engine's remote ear while there is something to hear.
            if (Live && engine.RemoteEar == null) engine.RemoteEar = this;
            if (!Live)
            {
                if (ReferenceEquals(engine.RemoteEar, this)) engine.RemoteEar = null;
                fitted = null;
                Followed = null;
                return;
            }

            Followed = FollowedActor();
            var center = origin + Vector3.up * Mathf.Max(2, (footprint.max.y - origin.y) * .4f);
            var eye = Followed != null ? Followed.ViewPose.position : center;
            Ear = Covers(eye) ? eye : center;
            bedAnchor.position = Ear;

            // The bed dips while highlights play so gunfire and disasters read clearly.
            float duck = 1 - .4f * Mathf.Clamp01(engine.RemoteHighlights / 2f);
            engine.Loop(CoastCue(), bedAnchor, CoastLevel * duck);
            if (CandyAudioWorld.Instance && !CandyAudioWorld.Instance.musicEnabled) return;
            if (CandyAudioWorld.Instance && CandyAudioWorld.Instance.PolarActive)
                engine.LoopCue(IceCastleAmbience.Score, bedAnchor, MusicLevel * duck, startAtBeginning: true);
            else if (!CalderaSoundscape.HasScore && !EgyptianCowboySoundscape.Active)
                engine.Loop(CandyAudioWorld.MapMusic(engine), bedAnchor, MusicLevel * duck);
        }

        static CandySound CoastCue() =>
            MatchChoices.MapId == "mode-tycoon" ? CandySound.WaterparkCoast
            : CalderaSoundscape.Active || ExtinctionSoundscape.Active ? CandySound.BeachWind
            : CandySound.Surf;

        // The player-POV screen on the Marina terminal follows the leading player; listen from there.
        IModeActor FollowedActor()
        {
            if (!povWall && Time.unscaledTime >= nextWallSearch)
            {
                nextWallSearch = Time.unscaledTime + 2;
                foreach (var wall in transform.root.GetComponentsInChildren<LobbySpectatorTVWall>(true))
                    if (wall.LeaderOnly) { povWall = wall; break; }
            }
            var actor = povWall ? povWall.PovActor : null;
            return NetworkActors.Alive(actor) && actor.gameObject && actor.Alive ? actor : null;
        }

        void OnDisable()
        {
            var engine = CandyAudioEngine.Instance;
            if (engine && ReferenceEquals(engine.RemoteEar, this)) engine.RemoteEar = null;
            gain = 0;
            wanted = false;
        }
    }
}
