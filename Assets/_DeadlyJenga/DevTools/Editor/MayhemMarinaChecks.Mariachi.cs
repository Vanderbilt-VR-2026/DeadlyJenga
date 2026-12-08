using System.Collections;
using System.Collections.Generic;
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
            bool IsTrack(AudioClip c) => c && (c.name == "MariachiSet" || MarinaResidentAudio.ExtraBandTracks.Contains(c.name));
            float until = Time.realtimeSinceStartup + 110;
            while (Time.realtimeSinceStartup < until)
            {
                band = trumpet.GetComponent<AudioSource>();
                if (band && band.isPlaying && IsTrack(band.clip)) break;
                yield return Wait(.25f);
            }
            Soft(band && band.isPlaying && IsTrack(band.clip), "One of the supplied Mariachi recordings is playing");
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
            bool suppliedAlternate = clip.name != "MariachiSet";  // the added songs ship pre-levelled, like the alternate
            Soft(suppliedAlternate ? !Normalized(importer) && peak > .63f : Normalized(importer) && peak > .85f,
                $"The active Mariachi recording preserves its intended sample level ({clip.name}, peak {peak:F2})");

            // Near the band the 2D lobby music steps back so the band leads the plaza.
            Note($"MARIACHI lobby music duck={CandyLobbyMusic.Duck:F2} (1 = no duck; depends on where the listener is)");
            yield return CheckAddedResidents(lobby, band);
            var firstTrack = clip;
            until = Time.realtimeSinceStartup + 100;
            while (Time.realtimeSinceStartup < until && (!band.isPlaying || !IsTrack(band.clip) || band.clip == firstTrack))
                yield return Wait(.25f);
            Soft(band.isPlaying && IsTrack(band.clip) && band.clip != firstTrack,
                $"The same spatial source plays both tracks on successive sets ({firstTrack.name} then {band.clip?.name})");
            if (!band.isPlaying || band.clip == firstTrack || !IsTrack(band.clip)) yield break;
            Soft(Mathf.Abs(band.volume - MarinaResidentAudio.BandVolume(CandyAudioEngine.Instance?.bank)) < .005f,
                "Both recordings use the same existing band gain and user volume mix");
            Soft(CandyLobbyMusic.Duck < 1 || Vector3.Distance(lobby.Player.transform.position, band.transform.position) >= 70,
                $"The alternate also ducks lobby music in range ({CandyLobbyMusic.Duck:F2})");
            var alternate = Resources.Load<AudioClip>("MarinaFoley/MariachiAlternate");
            var original = Resources.Load<AudioClip>("MarinaFoley/MariachiSet");
            float Rms(AudioClip music)
            {
                if (!music || music.loadState != AudioDataLoadState.Loaded) return 0;
                var data = new float[music.samples * music.channels];
                return music.GetData(data, 0) ? Mathf.Sqrt((float)data.Average(value => (double)value * value)) : 0;
            }
            float originalRms = Rms(original), alternateRms = Rms(alternate);
            float importDifference = 20 * Mathf.Log10(Mathf.Max(1e-5f, alternateRms) / Mathf.Max(1e-5f, originalRms));
            Soft(originalRms > .01f && alternateRms > .01f && Mathf.Abs(importDifference) < 4.0f,
                $"Unity import preserves comparable RMS on both loaded tracks ({importDifference:F2} dB difference, offline reference is loudness matched)");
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
            bool HasTwoSidedFinish(Transform actor, string finish) => actor.GetComponentsInChildren<SkinnedMeshRenderer>()
                .SelectMany(renderer => renderer.sharedMaterials)
                .Any(material => material && material.name.Contains(finish) && material.HasProperty("_Cull") &&
                    material.GetFloat("_Cull") == (float)UnityEngine.Rendering.CullMode.Off);
            for (int i = 3; i < residents.Length; i++)
            {
                Soft(HasFinish(residents[i], sextet[i] + ":Midnight charro wool"), sextet[i] + " wears the authored color");
                var skin = residents[i].GetComponentsInChildren<SkinnedMeshRenderer>()
                    .SelectMany(r => r.sharedMaterials)
                    .FirstOrDefault(m => DeadlyJenga.Characters.MarinaCast.IsSkin(m) &&
                        m.name.StartsWith(sextet[i] + ":"));
                Color color = skin ? skin.GetColor("_BaseColor") : Color.black;
                bool matching = i switch
                {
                    3 => color.g > color.r && color.g > color.b,
                    4 => color.b > color.g && color.g > color.r,
                    _ => color.b > color.r && color.r > color.g
                };
                Soft(skin && matching, sextet[i] + " has the matching candy skin on the authored skin surfaces");
            }
            Soft(residents.All(actor => HasTwoSidedFinish(actor, "Midnight charro wool") &&
                HasTwoSidedFinish(actor, "Vanilla silk")), "All six costumes have visible jacket and shirt backs");
            var janitor = Find("Janitor");
            Soft(janitor && new[] { janitor, added[0] }.All(actor =>
                HasTwoSidedFinish(actor, "Matte midnight blueberry beard") &&
                HasTwoSidedFinish(actor, "Indigo whisker roots")),
                "Both mop janitors retain the filled beard and whisker surfaces");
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

            // Observe the live set before rendering a cold capture. A synchronous
            // camera capture can spend the remainder of the audio clip compiling shaders.
            var pivots = residents.Select(actor => actor.Find("Cast motion pivot")).ToArray();
            bool anchoredRigs = pivots.All(pivot => pivot &&
                pivot.GetComponentsInChildren<Transform>().Any(bone => bone.name == "Instrument") &&
                pivot.GetComponentsInChildren<Transform>().Any(bone => bone.name == "Left palm") &&
                pivot.GetComponentsInChildren<Transform>().Any(bone => bone.name.StartsWith("Right finger")));
            var performers = residents.Select(actor => actor.GetComponentInChildren<Animation>()).ToArray();
            bool Playing() => recording.isPlaying && performers.All(animation => animation.IsPlaying("Perform"));
            float deadline = Time.realtimeSinceStartup + 45;
            while (!Playing() && Time.realtimeSinceStartup < deadline) yield return null;
            var firstTurns = pivots.Select(pivot => pivot ? pivot.localRotation : Quaternion.identity).ToArray();
            var swings = new float[pivots.Length];
            float cleanerTilt = 0;
            var cleanerPivots = new[] { janitor, added[0], added[1], added[2] }
                .Where(actor => actor).Select(actor => actor.Find("Cast motion pivot")).ToArray();
            float watchUntil = Time.realtimeSinceStartup + 1.15f;
            int observedFrames = 0;
            while (Time.realtimeSinceStartup < watchUntil && Playing())
            {
                yield return null;
                if (!Playing()) break;
                observedFrames++;
                for (int i = 0; i < pivots.Length; i++)
                    if (pivots[i]) swings[i] = Mathf.Max(swings[i], Quaternion.Angle(firstTurns[i], pivots[i].localRotation));
                foreach (var pivot in cleanerPivots)
                    if (pivot) cleanerTilt = Mathf.Max(cleanerTilt, Vector3.Angle(Vector3.up, pivot.localRotation * Vector3.up));
            }
            var swingsReport = string.Join(", ", swings.Select(swing => swing.ToString("F1")));
            Soft(anchoredRigs && observedFrames > 2 && swings.All(swing => swing > 8),
                $"Each musician swings its contact rig during the set ({swingsReport} degrees across {observedFrames} frames)");
            Soft(cleanerPivots.Length == 4 && cleanerPivots.All(pivot => pivot) && cleanerTilt < .1f,
                "The four cleaning rigs exaggerate movement without tilting the tool contact plane");

            Note($"MARIACHI profile target={EditorUserBuildSettings.activeBuildTarget} pipeline={UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline?.name}");
            var output = new CaptureOutput("marina-expanded-cast");
            var camera = new GameObject("Marina cast review").AddComponent<Camera>();
            camera.fieldOfView = 43;
            camera.nearClipPlane = .03f;
            var target = new RenderTexture(1440, 960, 24) { antiAliasing = 4 };
            var image = new Texture2D(1440, 960, TextureFormat.RGB24, false);
            camera.targetTexture = target;
            float Capture(string name, Vector3 eye, Vector3 look, bool inspectStage = false, bool waitForShaders = false)
            {
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                var active = RenderTexture.active;
                bool asyncShaders = ShaderUtil.allowAsyncCompilation;
                try
                {
                    if (waitForShaders) ShaderUtil.allowAsyncCompilation = false;
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
                    image.Apply();
                    string path = output.PathFor(name + ".png");
                    File.WriteAllBytes(path, image.EncodeToPNG());
                    output.Add(path, name, "image", image.width, image.height);
                    Note("CAPTURE FILE " + Path.GetFullPath(path));
                    if (!inspectStage) return 0;
                    var pixels = image.GetPixels32();
                    int pink = 0, sampled = 0;
                    for (int y = 330; y < 625; y += 2)
                    for (int x = 210; x < 1160; x += 2)
                    {
                        var pixel = pixels[y * image.width + x];
                        sampled++;
                        if (pixel.r > 180 && pixel.b > 175 && pixel.g < 36) pink++;
                    }
                    return pink / (float)sampled;
                }
                finally
                {
                    ShaderUtil.allowAsyncCompilation = asyncShaders;
                    RenderTexture.active = active;
                }
            }
            try
            {
                var stage = lobby.transform;
                var stageEye = stage.TransformPoint(new Vector3(3.95f,2.27f,-.95f));
                var stageTarget = stage.TransformPoint(new Vector3(4.35f,1.15f,-6.48f));
                float firstPink = Capture("mariachi-first-view", stageEye, stageTarget, inspectStage: true);
                float secondPink = Capture("mariachi-sextet", stageEye, stageTarget, inspectStage: true, waitForShaders: true);
                Note($"MARIACHI unexpected pink coverage at first sight {firstPink:P2}, after compiling {secondPink:P2}");
                Soft(secondPink < .009f, "The composed stage shot has no error-magenta cast surfaces");
                var priorFinish = new Dictionary<SkinnedMeshRenderer,Material[]>();
                var emitted = new Dictionary<Material,Material>();
                try
                {
                    foreach (var r in residents.SelectMany(a => a.GetComponentsInChildren<SkinnedMeshRenderer>()))
                    {
                        var original = r.sharedMaterials;
                        priorFinish.Add(r, original);
                        r.sharedMaterials = original.Select(m =>
                        {
                            if (!m || (!m.name.Contains("candy glaze") && !m.name.Contains("charro wool"))) return m;
                            if (emitted.TryGetValue(m, out var found)) return found;
                            var probe = new Material(m);
                            probe.EnableKeyword("_EMISSION");
                            probe.SetColor("_EmissionColor", m.GetColor("_BaseColor") * .07f);
                            emitted.Add(m, probe);
                            return probe;
                        }).ToArray();
                    }
                    float legacyPink = Capture("mariachi-legacy-emission-control", stageEye, stageTarget, inspectStage: true, waitForShaders: true);
                    Note($"MARIACHI same-camera prior emission control has {legacyPink:P2} magenta coverage");
                }
                finally
                {
                    foreach (var entry in priorFinish) entry.Key.sharedMaterials = entry.Value;
                    foreach (var material in emitted.Values) Object.Destroy(material);
                }
                var anchors = added.Select(actor => actor.position).ToArray();
                var inAction = new bool[3];
                var tools = added.Select(actor => actor.GetComponentsInChildren<Transform>()
                    .FirstOrDefault(bone => bone.name == "Mop")).ToArray();
                var cleaners = added.Select(actor => actor.GetComponentInChildren<Animation>()).ToArray();
                Vector3 LocalTool(int i) => tools[i] ?
                    Quaternion.Inverse(added[i].rotation) * (tools[i].position - added[i].position) : Vector3.zero;
                var first = Enumerable.Range(0, added.Length).Select(LocalTool).ToArray();
                var routeMetres = new float[3];
                var toolMetres = new float[3];
                var names = new[] { "dock-janitor", "long-nose-vacuum", "kneeling-scrub" };
                // Check an entire normal work cycle on the simulation clock. Manual
                // captures below can block the editor and must not consume this window.
                float routeStart = Time.fixedTime;
                float routeDeadline = Time.realtimeSinceStartup + 80;
                while (Time.fixedTime - routeStart < 20 && Time.realtimeSinceStartup < routeDeadline)
                {
                    for (int i = 0; i < added.Length; i++)
                    {
                        routeMetres[i] = Mathf.Max(routeMetres[i], Vector3.Distance(anchors[i], added[i].position));
                        toolMetres[i] = Mathf.Max(toolMetres[i], Vector3.Distance(LocalTool(i), first[i]));
                        inAction[i] |= cleaners[i].IsPlaying("Perform") && cleaners[i]["Perform"].weight >= .9f;
                    }
                    if (routeMetres.All(metres => metres > .12f) && inAction.All(active => active) &&
                        toolMetres.All(metres => metres > .007f)) break;
                    yield return null;
                }
                for (int i = 0; i < added.Length; i++)
                {
                    Soft(routeMetres[i] > .12f, $"{names[i]} changes world position on its route ({routeMetres[i]:F3} m over {Time.fixedTime - routeStart:F1} simulated seconds)");
                    Soft(inAction[i], names[i] + " enters the intended work animation");
                    Soft(tools[i] && toolMetres[i] > .007f,
                        $"{names[i]} moves the bound tool in actor space ({toolMetres[i]:F3} m, bone={tools[i]})");
                }

                var photographed = new bool[3];
                float photoDeadline = Time.realtimeSinceStartup + 33;
                while (Time.realtimeSinceStartup < photoDeadline && !photographed.All(done => done))
                {
                    for (int i = 0; i < added.Length; i++)
                    {
                        if (photographed[i] || !cleaners[i].IsPlaying("Perform") || cleaners[i]["Perform"].weight < .9f) continue;
                        photographed[i] = true;
                        var actor = added[i];
                        float aim = height * (i == 2 ? .36f : .46f);
                        var look = actor.position + Vector3.up * aim;
                        float heightOffset = i == 2 ? .17f : .26f;
                        Capture(names[i], look + actor.forward * 1.28f + actor.right * .94f + Vector3.up * heightOffset, look);
                        if (i == 1)
                            Capture("long-nose-vacuum-operator-side", look + actor.forward * 1.04f - actor.right * .9f + Vector3.up * .21f, look);
                    }
                    yield return null;
                }
                output.SaveManifest();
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
