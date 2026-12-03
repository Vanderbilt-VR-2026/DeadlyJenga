using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    public sealed class EgyptianCowboySoundscape : MonoBehaviour
    {
        static EgyptianCowboySoundscape current;
        public static bool Active => current && Services.World is ISyncedWorld world && world.Root == current.transform;
        CandyAudioCue[] cues;
        CandyAudioCue score;
        Transform porch, chamber, hall;
        // Exposed whorls along the low causeway, in the sand shader's map coordinates.
        readonly Transform[] sandEdges = new Transform[3];
        Rigidbody train;
        int revision = -1;
        float sampledAt, speed, cover, targetCover;
        Vector3 lastPosition;

        public static CandyAudioCue[] CreateCues() => new[] {
            Cue("DuneWind", "Dune wind and drifting sand", "Open desert air softens beneath overhead cover.", .64f, 1, 1),
            Cue("SaloonPorch", "Empty saloon porch", "Gusts catch loose canvas, swing the sign and carry sand across the boards.", .73f, 3, 12),
            Cue("StoneBreath", "Air in the stone chambers", "Hollow air and small echoes inside the sphinx and pyramid.", .70f, 4, 17),
            Cue("TrestleSteam", "Steam exhaust and rail joints", "Travels with the locomotive while it rolls.", .87f, 6, 52),
            Cue("QuicksandEdge", "Quicksand edge", "Dry grains fall into sinking pockets beside the causeway.", .76f, 2, 6)
        };

        static CandyAudioCue Cue(string clip, string title, string trigger, float volume, float near, float far)
        {
            return new CandyAudioCue {
                sound = CandySignatureSounds.Id("egyptian-cowboy/" + clip), displayName = title,
                category = "Map ambience / Egyptian Cowboy", triggerNotes = trigger, bus = CandyBus.Ambience,
                variants = new[] { Resources.Load<AudioClip>("CandyAudio/EgyptianCowboy/" + clip) },
                loop = true, minDistance = near, maxDistance = far, volume = volume, pitch = Vector2.one,
                priority = 155
            };
        }

        public static CandyAudioCue CreateScore()
        {
            var cue = Cue("DuskSwagger", "Dusk Swagger", "Full loop during Egyptian Cowboy matches. Follows the match music controls.", .52f, 1, 1);
            cue.bus = CandyBus.Music;
            cue.category = "Music / Maps";
            cue.priority = 110;
            return cue;
        }

        public static void PlayScore(CandyAudioEngine engine, float intensity)
        {
            var cue = current.score ??= CreateScore();
            engine.LoopCue(engine.TryGetCue(cue.sound, out var authored) ? authored : cue,
                current.transform, intensity, local: true, startAtBeginning: true);
        }

        void Awake()
        {
            sandEdges[0] = SandEdge(-22.3f, -21.5f);
            sandEdges[1] = SandEdge(3.9f, -21.0f);
            sandEdges[2] = SandEdge(31.9f, -17.4f);
        }

        Transform SandEdge(float x, float z)
        {
            var source = new GameObject("Quicksand whorl sound").transform;
            source.SetParent(transform, false);
            source.localPosition = new Vector3(x, -.7356f, z);
            return source;
        }

        void OnEnable() { current = this; revision = -1; }
        void OnDisable() { if (current == this) current = null; }

        Transform Anchor(Rigidbody body, string label, Vector3 position)
        {
            var anchor = new GameObject(label).transform;
            anchor.SetParent(body.transform, false);
            anchor.position = transform.TransformPoint(position);
            return anchor;
        }

        void Bind(IWorldQuery world, int version)
        {
            foreach (var anchor in new[] { porch, chamber, hall })
                if (anchor) Destroy(anchor.gameObject);
            porch = chamber = hall = null;
            train = null;
            foreach (var body in world.Blocks)
            {
                if (!body) continue;
                switch (body.name)
                {
                    case "Copper Canyon locomotive": train = body; break;
                    case "Saloon timber storey 0": porch = Anchor(body, "Porch sound", new Vector3(-22,4,-1)); break;
                    case "Sphinx torso bay 06": chamber = Anchor(body, "Chamber sound", new Vector3(0,4,1)); break;
                    case "Pyramid podium and hall floor": hall = Anchor(body, "Hall sound", new Vector3(30,4,14)); break;
                }
            }
            if (train) lastPosition = train.position;
            sampledAt = Time.time;
            speed = 0;
            revision = version;
        }

        void Update()
        {
            var engine = CandyAudioEngine.Instance;
            var world = Services.World;
            if (!Active || !engine || !engine.Listener || world.Blocks.Count == 0) return;
            cues ??= CreateCues();
            int version = ((ISyncedWorld)world).Revision;
            if (revision != version) Bind(world, version);
            float elapsed = Time.time - sampledAt;
            if (elapsed >= .16f)
            {
                targetCover = world.IsSheltered(engine.Listener.position) ? 1 : 0;
                if (train)
                {
                    float measured = Vector3.Distance(lastPosition, train.position) / elapsed;
                    speed = train.isKinematic && measured < 8 ? measured : 0;
                    lastPosition = train.position;
                }
                sampledAt = Time.time;
            }
            cover = Mathf.MoveTowards(cover, targetCover, Time.deltaTime / 1.5f);
            Voice(engine, 0, engine.Listener, Mathf.Lerp(.94f,.30f,cover), 1, true, cover*.65f);
            Voice(engine, 1, porch, .88f);
            Voice(engine, 2, chamber, cover*.90f, 1.07f);
            Voice(engine, 2, hall, cover, .84f);
            foreach (var edge in sandEdges) Voice(engine, 4, edge, .88f);
            if (train && train.gameObject.activeInHierarchy)
                Voice(engine, 3, train.transform, Mathf.Clamp01((speed-.12f)/1.8f), Mathf.Lerp(.70f,1.06f,speed/2.5f));
        }

        void Voice(CandyAudioEngine engine, int index, Transform source, float gain, float pitch = 1, bool local = false, float muffling = 0)
        {
            var cue = cues[index];
            engine.LoopCue(engine.TryGetCue(cue.sound, out var authored) ? authored : cue, source, gain, local, pitch, muffling);
        }
    }
}
