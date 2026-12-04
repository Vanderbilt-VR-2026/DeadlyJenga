using System;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CandyAudio.Editor;
using UnityEditor;
using UnityEngine;
using S = DeadlyJenga.CandyAudio.MarinaHarborSounds.Sound;

namespace DeadlyJenga.DevTools.Editor
{
    // Q53 boat audio and Q54 lobby footsteps: one static edit-mode check (no Play Mode, no scene saves).
    // Imported clips, boat emitters on the real boat builders, voice caps, and footstep surface lookup.
    public static class MarinaHarborAudioChecks
    {
        static string report;

        public static void Run()
        {
            report = ProjectPath.Report("MarinaHarborAudio.txt");
            File.WriteAllText(report, "Q53 boat audio + Q54 lobby footsteps (edit-mode asset and wiring checks; not headset loudness)\n");
            int code = 1;
            GameObject scratch = null;
            try
            {
                scratch = new GameObject("Marina harbor audio check (temporary)");
                Clips();
                Boats(scratch.transform);
                Footsteps(scratch.transform);
                Catalog();
                WaterparkScore();
                Log("COMPLETE");
                code = 0;
            }
            catch (Exception error) { Log("FAIL " + error); Debug.LogException(error); }
            finally { if (scratch) UnityEngine.Object.DestroyImmediate(scratch); }
            Finish(code);
        }

        static void Clips()
        {
            foreach (S sound in Enum.GetValues(typeof(S)))
            {
                int i = (int)sound;
                var cue = MarinaHarborSounds.Describe(sound);
                bool loop = sound <= S.CruiseDrone;
                Check(cue.variants.Length == MarinaHarborSounds.Counts[i] && cue.variants.Length >= 3 && cue.variants.Length <= 6,
                    sound + ": " + cue.variants.Length + " variations");
                Check(cue.loop == loop && cue.volume > 0 && cue.enabled, sound + ": loop=" + loop);
                Check(loop ? cue.maxVoices == 1 : cue.maxVoices <= 5, sound + ": voice cap " + cue.maxVoices);
                foreach (var clip in cue.variants)
                {
                    var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip)) as AudioImporter;
                    Check(clip && clip.samples > 0 && clip.channels == 1 && importer && importer.forceToMono,
                        clip.name + ": mono, " + (clip ? clip.length.ToString("0.00") : "?") + " s");
                    var settings = importer.defaultSampleSettings;
                    Check(settings.compressionFormat == AudioCompressionFormat.Vorbis &&
                          settings.loadType == (loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad),
                        clip.name + ": Vorbis " + settings.loadType);
                }
            }
        }

        static void Boats(Transform scratch)
        {
            var fleetType = typeof(MarinaCruiseShips).Assembly.GetType("DeadlyJenga.CandyArt.CandyBenchyFleet", true);
            var moored = new GameObject("Moored Benchy (check)").transform; moored.SetParent(scratch, false);
            Activator.CreateInstance(fleetType, moored, true);
            var sea = new GameObject("Toy fleet (check)").transform; sea.SetParent(scratch, false);
            Activator.CreateInstance(fleetType, sea, false);
            var ships = new GameObject("Cruise ships (check)"); ships.transform.SetParent(scratch, false);
            ships.AddComponent<MarinaCruiseShips>().Build(null, -.12f);

            Expect(moored, "^Harbor launch$", 1, CandyBoatAudio.Kind.Moored);
            Expect(sea, "^Toy boat [0-9]+$", 4, CandyBoatAudio.Kind.Boat);
            Expect(ships.transform, "^Cruise ship · ", 3, CandyBoatAudio.Kind.CruiseShip);
            Check(CandyBoatAudio.LoopingBoats == 1 && CandyBoatAudio.EventBoats == 2 && CandyBoatAudio.LoopingShips == 1,
                "Voice cap: 1 looping boat, 2 boats with one-shots, 1 looping cruise ship");
            Check(MarinaHarborSounds.Describe(S.HullLap).maxDistance <= 40 && MarinaHarborSounds.Describe(S.CruiseDrone).maxDistance >= 400,
                "Distance attenuation: boat loops local, cruise drone carries offshore");
        }

        static void Expect(Transform parent, string pattern, int count, CandyBoatAudio.Kind kind)
        {
            var boats = parent.GetComponentsInChildren<Transform>(true)
                .Where(t => System.Text.RegularExpressions.Regex.IsMatch(t.name, pattern)).ToArray();   // boat roots only
            Check(boats.Length == count, pattern + ": " + boats.Length + " boats built");
            foreach (var boat in boats)
            {
                var audio = boat.GetComponent<CandyBoatAudio>();
                Check(audio && audio.kind == kind, boat.name + ": emitter " + kind);
            }
        }

        static void Footsteps(Transform scratch)
        {
            var lobby = new GameObject("Visual · lobby (check)").transform; lobby.SetParent(scratch, false);
            Quad(lobby, "Marina · Sand", new Vector3(5, 0, 5), 10);
            Quad(lobby, "Marina · Wood", new Vector3(25, 1.24f, 5), 10);
            Quad(lobby, "Marina · Stone", new Vector3(45, 1.2f, 5), 10);
            var under = Quad(lobby, "Marina · DarkWood", new Vector3(45, 1.4f, 5), 10);
            under.transform.localRotation = Quaternion.Euler(180, 0, 0);   // a ceiling: not a floor
            var sand = MarinaHarborSounds.Describe(S.SandStep);
            var wood = MarinaHarborSounds.Describe(S.WoodStep);
            CandyLobbyFootsteps.Register(lobby, (new Vector3(70, 1.33f, 5), 5.35f));
            try
            {
                Check(CandyLobbyFootsteps.CueAt(new Vector3(4, .02f, 6)) == sand, "Lobby sand resolves to the new sand footsteps");
                Check(CandyLobbyFootsteps.CueAt(new Vector3(24, 1.24f, 3)) == wood, "Lobby dock wood resolves to the new wood footsteps");
                Check(CandyLobbyFootsteps.CueAt(new Vector3(72, 1.33f, 6)) == wood, "Lobby couch circle resolves to wood");
                Check(CandyLobbyFootsteps.CueAt(new Vector3(45, 1.2f, 5)) == null, "Lobby stone (and a downward face above it) keeps the usual footstep");
                Check(CandyLobbyFootsteps.CueAt(new Vector3(500, 3, 500)) == null, "Non-lobby candy surface keeps the usual footstep");
                Check(sand.variants.Length >= 3 && wood.variants.Length >= 3 && sand.sound != wood.sound &&
                      sand.variants.Intersect(wood.variants).Count() == 0, "Sand and wood banks are separate");
            }
            finally { CandyLobbyFootsteps.Unregister(lobby); }
            Check(CandyLobbyFootsteps.CueAt(new Vector3(24, 1.24f, 3)) == null, "Without the lobby registered nothing changes");

            var bank = Resources.Load<CandyAudioBank>("CandyAudio/Default");
            var candy = CandySoundCatalog.Authored(bank, CandySound.FootstepCandy) ?? CandyAudioDefaults.Find(CandySound.FootstepCandy);
            Check(candy != null && candy.enabled && candy.variants.Length == 4 && candy.variants.All(c => c && c.name.StartsWith("FootstepCandy")) &&
                  !candy.variants.Intersect(sand.variants.Concat(wood.variants)).Any(), "Candy footstep bank unchanged (4 FootstepCandy clips)");
        }

        static MeshFilter Quad(Transform parent, string name, Vector3 center, float size)
        {
            var go = new GameObject(name, typeof(MeshFilter));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            float h = size * .5f;
            var mesh = new Mesh { vertices = new[] { new Vector3(-h, 0, -h), new Vector3(-h, 0, h), new Vector3(h, 0, h), new Vector3(h, 0, -h) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 } };
            var filter = go.GetComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            return filter;
        }

        static void Catalog()
        {
            var entries = CandySoundCatalog.Build(Resources.Load<CandyAudioBank>("CandyAudio/Default"));
            foreach (S sound in Enum.GetValues(typeof(S)))
                Check(entries.Count(e => e.id == MarinaHarborSounds.Id(sound)) == 1, "Sound Studio lists " + sound);
        }

        // Q79: the Waterpark score is about 3-4 dB louder than its old 0.7 bank volume, without passing unity gain.
        static void WaterparkScore()
        {
            var bank = Resources.Load<CandyAudioBank>("CandyAudio/Default");
            var score = CandySoundCatalog.Authored(bank, CandySound.WaterparkMusic);
            float boost = score != null ? 20 * Mathf.Log10(score.volume / .7f) : 0;
            float output = score != null ? score.volume * bank.master * bank.music : 1;
            Check(score != null && score.bus == CandyBus.Music && score.loop && score.variants.Length == 1 && score.variants[0] &&
                  boost >= 3 && boost <= 4 && score.volume <= 1 && output < bank.master * bank.world,
                "Waterpark score +" + boost.ToString("0.0") + " dB (volume " + score?.volume + ", output " + output.ToString("0.00") + " under world SFX bus)");
        }

        static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            Log("PASS " + label);
        }

        static void Log(string line) => File.AppendAllText(report, line + "\n");

        static void Finish(int code)
        {
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
                return;
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
