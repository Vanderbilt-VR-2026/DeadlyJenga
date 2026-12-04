using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // Q13 tutorial cues (procedural, made for Deadly Jenga). The tutorial lane calls Play at each moment;
    // they play non-spatial on the UI bus through the shared voice pool. A bank cue with the same id overrides them.
    public static class CandyTutorialSounds
    {
        public enum Cue { Start, StepComplete, SkipHold, Complete }
        static readonly string[] keys = { "start", "step-complete", "skip-hold", "complete" };
        static readonly string[] titles = { "Tutorial start pressed", "Tutorial step complete", "Tutorial skip held", "Tutorial complete" };
        static readonly string[] triggers =
        {
            "Player presses Start on the tutorial panel (ray or button).",
            "A tutorial step is completed, with the green checkmark.",
            "Player begins holding Skip: a 1 s rising sweep that matches the hold fill.",
            "The whole tutorial is finished."
        };
        static readonly CandyAudioCue[] cues = new CandyAudioCue[4];

        public static CandyAudioCue Describe(Cue cue)
        {
            int i = (int)cue;
            if (cues[i] != null) return cues[i];
            var clips = new AudioClip[4];
            for (int k = 0; k < 4; k++) clips[k] = Resources.Load<AudioClip>("CandyAudio/Tutorial/tutorial_" + keys[i] + "_" + (k + 1).ToString("00"));
            return cues[i] = new CandyAudioCue
            {
                sound = CandySignatureSounds.Id("tutorial/" + keys[i]), displayName = titles[i], category = "UI / Tutorial",
                triggerNotes = triggers[i], variants = System.Array.FindAll(clips, c => c), bus = CandyBus.UI,
                volume = cue == Cue.SkipHold ? .55f : .75f, pitch = new Vector2(.99f, 1.01f), cooldown = cue == Cue.StepComplete ? .25f : .4f,
                maxVoices = 2, priority = 40, minDistance = 1, maxDistance = 1000
            };
        }

        // Plays the cue for the local player (2D). Returns false if audio is not running.
        public static bool Play(Cue cue)
        {
            var engine = CandyAudioEngine.Instance;
            var at = engine && engine.Listener ? engine.Listener.position : Vector3.zero;
            return engine && engine.PlayCue(Describe(cue), at, 1, 0, 1, true);
        }
    }
}
