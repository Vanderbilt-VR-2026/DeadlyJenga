using System.Collections;
using System.Linq;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    // Quest playtest Q103: the mariachi band was impossible to hear. In the actual Marina lobby this
    // waits for a real set, then samples the band source's effective volume
    // (source volume x rolloff curve at distance x mixer) and checks the clip's Android import.
    // Batch entry: MayhemMarinaChecks.RunMariachiAudio. Not a headset loudness measurement.
    public static partial class MayhemMarinaChecks
    {
        public static void RunMariachiAudio()
        {
            SessionState.SetBool(Key + "MariachiAudio", true);
            RunLayout(false);
        }

        static IEnumerator CheckMariachiAudio(IslandLobby lobby)
        {
            var trumpet = lobby.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Marina resident Trumpet");
            Soft(trumpet, "Trumpet player present in the Marina");
            if (!trumpet) yield break;

            // The first set starts about ten seconds into the lobby, then about every 40 seconds.
            AudioSource band = null;
            float until = Time.realtimeSinceStartup + 110;
            while (Time.realtimeSinceStartup < until)
            {
                band = trumpet.GetComponent<AudioSource>();
                if (band && band.isPlaying && band.clip && band.clip.name == "MariachiSet") break;
                yield return Wait(.25f);
            }
            Soft(band && band.isPlaying && band.clip && band.clip.name == "MariachiSet", "Mariachi set is playing");
            if (!band || !band.clip) yield break;
            yield return Wait(.5f);

            var curve = band.GetCustomCurve(AudioSourceCurveType.CustomRolloff);
            float mixer = band.outputAudioMixerGroup ? 0 : 1;   // no mixer group = no extra attenuation
            Note($"MARIACHI volume={band.volume:F2} spatialBlend={band.spatialBlend} rolloff={band.rolloffMode} " +
                 $"max={band.maxDistance} priority={band.priority} mixer={(band.outputAudioMixerGroup ? band.outputAudioMixerGroup.name : "none")} " +
                 $"enabled={band.enabled} active={band.gameObject.activeInHierarchy}");
            Soft(band.outputAudioMixerGroup == null, "No mixer group attenuates the band");
            Soft(band.rolloffMode == AudioRolloffMode.Custom && band.spatialBlend >= .99f, "Band is 3D with a custom rolloff curve");
            Soft(band.priority <= 16, $"Band has a high voice priority ({band.priority})");
            Soft(band.enabled && band.gameObject.activeInHierarchy && !band.mute, "Band source is enabled on an active object");

            foreach (var (distance, floor, place) in new[] { (3f, .8f, "at the stand"), (25f, .45f, "across the plaza"), (120f, .08f, "at the far edge") })
            {
                float gain = band.volume * Rolloff(band, curve, distance) * mixer;
                Soft(gain >= floor, $"Band effective volume {place} ({distance:F0} m) = {gain:F2} (needs >= {floor:F2})");
            }
            float edge = band.volume * Rolloff(band, curve, 400) * mixer;
            Soft(edge > .02f, $"Band never goes fully silent inside the lobby map ({edge:F2} at 400 m)");

            // The clip must actually load on Quest and be loud enough in the file itself.
            var clip = band.clip;
            var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip)) as AudioImporter;
            var android = importer ? importer.GetOverrideSampleSettings("Android") : default;
            Note($"MARIACHI clip length={clip.length:F1}s loadState={clip.loadState} androidOverride={(importer && importer.ContainsSampleSettingsOverride("Android"))} " +
                 $"androidLoad={android.loadType} format={android.compressionFormat} preload={android.preloadAudioData} " +
                 $"background={(importer && importer.loadInBackground)} normalize={Normalized(importer)}");
            Soft(clip.loadState == AudioDataLoadState.Loaded, "Mariachi clip is loaded");
            Soft(importer && importer.ContainsSampleSettingsOverride("Android") &&
                 android.loadType != AudioClipLoadType.Streaming && android.compressionFormat == AudioCompressionFormat.Vorbis &&
                 android.preloadAudioData && !importer.loadInBackground,
                "Android import: Vorbis, in memory, preloaded, not loaded in the background");
            float peak = 0;
            if (clip.loadType == AudioClipLoadType.DecompressOnLoad)
            {
                var samples = new float[clip.samples * clip.channels];
                if (clip.GetData(samples, 0)) foreach (var s in samples) peak = Mathf.Max(peak, Mathf.Abs(s));
            }
            Soft(Normalized(importer) && peak > .85f, $"Mariachi recording is normalized (peak {peak:F2})");

            // Near the band the 2D lobby music steps back so the band leads the plaza.
            Note($"MARIACHI lobby music duck={CandyLobbyMusic.Duck:F2} (1 = no duck; depends on where the listener is)");
        }

        // Unity 6 has no public AudioImporter.normalize; read the serialized flag instead.
        static bool Normalized(AudioImporter importer)
        {
            if (!importer) return false;
            var flag = new SerializedObject(importer).FindProperty("normalize") ?? new SerializedObject(importer).FindProperty("m_Normalize");
            return flag != null && flag.boolValue;
        }

        // Custom rolloff curves are stored as distance / maxDistance; past maxDistance the last value holds.
        static float Rolloff(AudioSource source, AnimationCurve curve, float distance)
            => curve.Evaluate(Mathf.Clamp01(distance / source.maxDistance));
    }
}
