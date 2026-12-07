using System.Linq;
using DeadlyJenga.CandyArt;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    public sealed class MarinaGullAmbience : MonoBehaviour
    {
        static readonly Vector3[] Calls = { new(-19, 7, -18), new(21, 8, -9), new(-13, 6, 27), new(16, 10, 23) };
        static MarinaGullAmbience playing;
        CandySeaLife flock;
        ISessionInfo lobby;
        IWorldQuery island;
        AudioSource source;
        CandyAudioCue approved;
        float nextCall;
        int call, previousClip = -1;
        Transform caller;
        bool focused = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() => GameEvents.LobbyStarted += Attach;

        static void Attach(GameObject owner)
        {
            if (owner && owner.GetComponent<IWorldQuery>()?.Radius > 30 && !owner.GetComponent<MarinaGullAmbience>())
                owner.AddComponent<MarinaGullAmbience>().lobby = owner.GetComponent<ISessionInfo>();
        }

        internal static void AttachIsland(CandySeaLife flock, IWorldQuery world)
        {
            var ambience = flock.gameObject.AddComponent<MarinaGullAmbience>();
            ambience.flock = flock;
            ambience.island = world;
        }

        void Awake()
        {
            var bank = Resources.Load<CandyAudioBank>("CreatureSounds/Harbor gull");
            approved = bank ? bank.cues.FirstOrDefault(cue => cue.sound == CandyDirectAudio.Gulls) : null;
            if (approved == null || approved.variants.Length == 0) { enabled = false; return; }
            var emitter = new GameObject("Coastal gull calls");
            emitter.transform.SetParent(transform, false);
            source = emitter.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1;
            source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.priority = approved.priority;
            source.minDistance = approved.minDistance;
            source.maxDistance = approved.maxDistance;
            nextCall = Time.unscaledTime + 5;
        }

        void Update()
        {
            var session = Services.Session;
            bool active = island == null ? ReferenceEquals(session, lobby) :
                ReferenceEquals(Services.World, island) && flock && flock.VisibleGullCount > 0;
            if (!focused || !active || !NetworkActors.Alive(session?.Player) || !session.Player.gameObject.activeInHierarchy)
            {
                StopCall();
                return;
            }
            var audio = CandyAudioEngine.Instance;
            var cue = CandyDirectAudio.Find(CandyDirectAudio.Gulls) ?? approved;
            source.volume = cue.enabled ? cue.volume * (audio && audio.bank ? audio.bank.master * audio.bank.ambience * .55f : .14f) : 0;
            if (source.isPlaying)
            {
                if (caller && caller.gameObject.activeInHierarchy) source.transform.position = caller.position;
                return;
            }
            if (Time.unscaledTime < nextCall || source.volume <= .001f) return;
            if (island == null && (!flock || flock.VisibleGullCount == 0))
            {
                flock = GetComponentsInChildren<CandySeaLife>()
                    .FirstOrDefault(coast => coast.VisibleGullCount > 0);
            }
            caller = flock ? flock.CallingGull(call) : null;
            if (caller && !caller.gameObject.activeInHierarchy) caller = null;
            var variants = cue.variants is { Length: > 0 } ? cue.variants : approved.variants;
            int selected = Random.Range(0, variants.Length);
            if (variants.Length > 1 && selected == previousClip) selected = (selected + 1) % variants.Length;
            source.clip = variants[selected];
            if (!source.clip) return;
            if (playing && playing != this) playing.StopCall();
            source.transform.position = caller ? caller.position : transform.TransformPoint(Calls[call % Calls.Length]);
            source.pitch = Random.Range(cue.pitch.x, cue.pitch.y);
            source.Play();
            playing = this;
            previousClip = selected;
            nextCall = Time.unscaledTime + source.clip.length / Mathf.Max(.1f, source.pitch) + Random.Range(13f, 21f);
            call++;
        }

        void StopCall()
        {
            if (source && source.isPlaying) source.Stop();
            if (playing == this) playing = null;
        }

        void OnApplicationFocus(bool value) => focused = value;
        void OnDisable() => StopCall();
    }
}
