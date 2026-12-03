using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    public sealed class CalderaSoundscape : MonoBehaviour
    {
        static CalderaSoundscape current;
        public static bool Active => current && current.isActiveAndEnabled;
        public static bool HasScore => Active && current.score && current.score.clip;

        AudioSource ambience, score;
        readonly AudioSource[] shores = new AudioSource[4];
        bool focused = true;

        AudioSource CreateLoop(string resource)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0;
            source.volume = 0;
            source.priority = 60;
            source.clip = Resources.Load<AudioClip>("CandyAudio/Caldera/" + resource);
            return source;
        }

        void Awake()
        {
            ambience = CreateLoop("RagnarokSoundscape");
            score = CreateLoop("FireGiantCrosses");

            // A quiet local layer keeps lava direction audible as the player turns in VR.
            var near = Resources.Load<AudioClip>("CandyAudio/Caldera/CalderaLavaNear");
            var banks = new[] { new Vector3(-28,0,-29), new Vector3(0,0,-13),
                new Vector3(24,0,31), new Vector3(43,0,8) };
            for (int i = 0; i < shores.Length; i++)
            {
                var bank = new GameObject("Lava bank");
                bank.transform.SetParent(transform,false);
                bank.transform.localPosition = banks[i];
                var source = bank.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.clip = near;
                source.loop = true;
                source.spatialBlend = 1;
                source.minDistance = 2;
                source.maxDistance = 16;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.pitch = .96f + i*.033f;
                source.volume = 0;
                shores[i] = source;
            }
        }

        void OnEnable() => current = this;

        void OnDisable()
        {
            if (current == this) current = null;
            ambience.Stop();
            score.Stop();
            foreach (var shore in shores) shore.Stop();
        }

        void OnApplicationFocus(bool value) => focused = value;

        void Update()
        {
            var engine = CandyAudioEngine.Instance;
            if (!engine || !engine.bank) return;
            var bank = engine.bank;
            float master = focused ? bank.master : 0;
            var world = CandyAudioWorld.Instance;
            Mix(ambience, master * bank.ambience);
            foreach (var shore in shores) Mix(shore, master * bank.ambience * .24f);
            Mix(score, world && world.musicEnabled ? master * bank.music : 0);
        }

        static void Mix(AudioSource source, float gain)
        {
            source.volume = gain;
            if (gain > 0 && source.clip && !source.isPlaying) source.Play();
        }
    }
}
