using System.Collections;
using System.IO;
using System.Linq;
using DeadlyJenga.Core;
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
            Soft(importer &&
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
            yield return CheckAddedResidents(lobby, band);
        }

        static IEnumerator CheckAddedResidents(IslandLobby lobby, AudioSource recording)
        {
            Transform Find(string role) => lobby.transform.Find("Marina resident " + role);
            var sextet = new[] { "Guitar", "Trumpet", "Violin", "GreenTrumpet", "BlueGuitar", "PurpleViolin" };
            var residents = sextet.Select(Find).ToArray();
            bool ready = residents.All(a => a && a.GetComponentInChildren<Animation>());
            Soft(ready, "The two rows contain performers with imported animation");
            var added = new[] { "DockJanitor", "CustodianVacuum", "CustodianScrub" }.Select(Find).ToArray();
            Soft(added.All(a => a && a.GetComponent<Rigidbody>() && a.GetComponent<CapsuleCollider>()),
                "The dock janitor and both custodians have their own bodies at runtime");
            if (!ready || added.Any(a => !a)) yield break;
            Soft(residents.All(a => a.GetComponentInChildren<Animation>().IsPlaying("Perform")) && recording.isPlaying,
                "All six musicians play their instrument animations with the recording");
            Soft(residents.SelectMany(a => a.GetComponents<AudioSource>()).Count(s => s.isPlaying && s.clip == recording.clip) == 1,
                "The expanded band plays one shared audio recording");
            bool HasFinish(Transform a, string finish) => a.GetComponentsInChildren<SkinnedMeshRenderer>()
                .Any(r => r.sharedMaterials.Where((m, i) => m && r.sharedMesh &&
                    i < r.sharedMesh.subMeshCount && r.sharedMesh.GetIndexCount(i) > 0)
                    .Any(m => m.name.Contains(finish)));
            for (int i = 3; i < residents.Length; i++)
                Soft(HasFinish(residents[i], sextet[i] + ":Midnight charro wool"), sextet[i] + " wears the authored color");
            Soft(HasFinish(added[0], "DockJanitor:Sage workwear duck canvas"), "Dock janitor wears green workwear");
            Soft(HasFinish(added[1], "Custodian vacuum enamel") && HasFinish(added[2], "Custodian square frames") &&
                HasFinish(added[2], "Custodian folded teal cloth"), "The vacuum, Square eyewear and washcloth all render");
            Soft(added.Skip(1).All(a => !HasFinish(a, "beard") && !HasFinish(a, "whisker")),
                "Both custodians use clean-shaven material sections");

            float height = lobby.Player is IMovementState movement ? movement.Height : .85f;
            Soft(Mathf.Abs(added[2].GetComponent<CapsuleCollider>().height * added[2].lossyScale.y / height - .50f) < .12f,
                "The scrubbing custodian has a player-scaled kneeling collider");
            var dock = lobby.transform.InverseTransformPoint(added[0].position);
            Soft(dock.x is > -20f and < -18f && dock.z is > -25f and < -24.2f,
                $"The green janitor works within the east dock end ({dock})");

            var output = new CaptureOutput("marina-expanded-cast");
            var camera = new GameObject("Marina cast review").AddComponent<Camera>();
            camera.fieldOfView = 43;
            camera.nearClipPlane = .03f;
            var target = new RenderTexture(1440, 960, 24) { antiAliasing = 4 };
            var image = new Texture2D(1440, 960, TextureFormat.RGB24, false);
            camera.targetTexture = target;
            void Capture(string name, Vector3 eye, Vector3 look)
            {
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                var active = RenderTexture.active;
                try
                {
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
                    image.Apply();
                    string path = output.PathFor(name + ".png");
                    File.WriteAllBytes(path, image.EncodeToPNG());
                    output.Add(path, name, "image", image.width, image.height);
                    Note("CAPTURE FILE " + Path.GetFullPath(path));
                }
                finally { RenderTexture.active = active; }
            }
            try
            {
                var stage = lobby.transform;
                Capture("mariachi-sextet", stage.TransformPoint(new Vector3(3.95f,2.27f,-.95f)),
                    stage.TransformPoint(new Vector3(4.35f,1.15f,-6.48f)));
                var anchors = added.Select(a => a.position).ToArray();
                var movementChecked = new bool[3];
                var inAction = new bool[3];
                var tools = added.Select(a => a.GetComponentsInChildren<Transform>()
                    .FirstOrDefault(t => t.name == "Mop")).ToArray();
                var first = tools.Select(t => t ? t.localPosition : Vector3.zero).ToArray();
                var toolMoved = new bool[3];
                var names = new[] { "dock-janitor", "long-nose-vacuum", "kneeling-scrub" };
                float until = Time.realtimeSinceStartup + 24;
                while (Time.realtimeSinceStartup < until && (!movementChecked.All(v => v) || !inAction.All(v => v) || !toolMoved.All(v => v)))
                {
                    for (int i = 0; i < added.Length; i++)
                    {
                        var a = added[i];
                        movementChecked[i] |= Vector3.Distance(anchors[i], a.position) > .12f;
                        toolMoved[i] |= tools[i] && Vector3.Distance(tools[i].localPosition, first[i]) > .022f;
                        var player = a.GetComponentInChildren<Animation>();
                        if (inAction[i] || !player.IsPlaying("Perform") || player["Perform"].weight < .9f) continue;
                        inAction[i] = true;
                        float aim = height * (i == 2 ? .36f : .46f);
                        var look = a.position + Vector3.up * aim;
                        Capture(names[i], look + a.forward * 1.47f + a.right * .97f + Vector3.up * .26f, look);
                    }
                    yield return Wait(.18f);
                }
                for (int i = 0; i < added.Length; i++)
                    Soft(movementChecked[i] && inAction[i] && toolMoved[i], names[i] + " changes position and moves its tool in the live work clip");
            }
            finally
            {
                camera.targetTexture = null;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(image);
                Object.Destroy(camera.gameObject);
            }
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
