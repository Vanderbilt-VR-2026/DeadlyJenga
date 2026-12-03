using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Polar;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Normal match flow with the provisional Blender import of the whole Needlefrost Keep switched on:
    // Lobby.unity -> match settings (Needlefrost Keep, demo) -> Launch -> a real round in Game.unity.
    // Checks a 20 s untouched stand, spawn, a fall into the sea and respawn, the round's Earthquake,
    // materials and captures. Every wait counts game time.
    // Run: DeadlyJenga.DevTools.Editor.NeedlefrostBlenderChecks.Run
    [InitializeOnLoad]
    public static class NeedlefrostBlenderChecks
    {
        const string Key = "NeedlefrostBlenderChecks", MapId = "mode-needlefrost-keep", Folder = "Logs/Captures/NeedlefrostBlender";
        const float StandSeconds = 20;
        static int errors; static bool failed;
        static Camera camera;
        const string GrottoOnly = Key + ".GrottoOnly", GrottoEvidence = Key + ".GrottoEvidence";
        static string Report => SessionState.GetBool(GrottoOnly, false)
            ? NpcFixtureEvidence.Output(GrottoEvidence, "NeedlefrostGrottoMotor.txt")
            : Folder + "/needlefrost-blender.txt";

        static NeedlefrostBlenderChecks() { EditorApplication.playModeStateChanged += State; }

        public static void Run() => StartFixture(standOnly: false);

        public static void RunStand() => StartFixture(standOnly: true);
        public static void RunGrottoMotor() => StartFixture(standOnly: false, grottoOnly: true);

        public static void RunUpperBearing() => StartFixture(standOnly: false, upperBearing: true);

        public static void RunMoonlitArt() => StartFixture(standOnly: false, artOnly: true);
        public static void RunScore() => StartFixture(standOnly: false, scoreOnly: true);
        public static void RunSoundscape() => StartFixture(standOnly: false, soundOnly: true);

        static void StartFixture(bool standOnly, bool upperBearing = false, bool artOnly = false, bool soundOnly = false, bool scoreOnly = false, bool grottoOnly = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Start in Edit Mode");
            SessionState.SetBool(GrottoOnly, grottoOnly);
            if (grottoOnly) NpcFixtureEvidence.Begin(GrottoEvidence, "NeedlefrostGrottoMotor");
            else Directory.CreateDirectory(Folder);
            File.WriteAllText(Report, "Needlefrost Keep (provisional Blender full-map import) normal match flow: Lobby.unity -> match settings -> Game.unity round\n");
            SessionState.SetBool(Key, true);
            SessionState.SetBool(Key + "StandOnly", standOnly);
            SessionState.SetBool(Key + "UpperBearing", upperBearing);
            SessionState.SetBool(Key + "MoonlitArt", artOnly);
            SessionState.SetBool(Key + "Soundscape", soundOnly);
            SessionState.SetBool(Key + "Score", scoreOnly);
            SessionState.SetBool(Key + "FromLobby", MatchSetup.FromLobby);
            SessionState.SetBool(Key + "Local", MatchSetup.StartLocalSession);
            MatchSetup.StartLocalSession = false;
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void State(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                errors = 0; failed = false; Application.logMessageReceived += Log;
                // The test switch: Game.unity builds Needlefrost from the Blender files instead of the live layout.
                NeedlefrostBlenderCastle.Enabled = true;
                var go = new GameObject("Needlefrost Blender check driver"); Object.DontDestroyOnLoad(go);
                go.AddComponent<NeedlefrostBlenderCheckDriver>().StartCoroutine(Guard());
            }
            if (state != PlayModeStateChange.EnteredEditMode) return;
            NeedlefrostBlenderCastle.Enabled = false;
            if (SessionState.GetBool(GrottoOnly, false)) NpcFixtureEvidence.Announce(GrottoEvidence, "end");
            SessionState.EraseBool(GrottoOnly);
            SessionState.SetBool(Key, false); Application.logMessageReceived -= Log;
            MatchSetup.FromLobby = SessionState.GetBool(Key + "FromLobby", false);
            MatchSetup.StartLocalSession = SessionState.GetBool(Key + "Local", false);
            int code = errors == 0 && !failed ? 0 : 2;
            if (SessionState.GetString("DJWarm.id", "") != "") { Directory.CreateDirectory("Logs/Warm"); File.WriteAllText("Logs/Warm/exit.txt", code.ToString()); }
            else EditorApplication.Exit(code);
        }

        static void Log(string value, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (value.StartsWith("FAIL ")) return;
            errors++; File.AppendAllText(Report, "ERROR " + value + "\n" + stack + "\n");
        }

        static IEnumerator Guard()
        {
            var stack = new Stack<IEnumerator>(); stack.Push(MatchFlow());
            while (stack.Count > 0)
            {
                bool next = false; object value = null;
                try { next = stack.Peek().MoveNext(); if (next) value = stack.Peek().Current; }
                catch (Exception e) { failed = true; Line("FAIL " + e.Message); File.AppendAllText(Report, e + "\n"); break; }
                if (!next) { stack.Pop(); continue; }
                if (value is IEnumerator child) { stack.Push(child); continue; }
                yield return value;
            }
            if (errors > 0) failed = true;
            Line($"COMPLETE failed={failed} runtimeErrors={errors}");
            EditorApplication.ExitPlaymode();
        }

        static void Line(string text)
        {
            File.AppendAllText(Report, text + "\n");
            if (text.StartsWith("FAIL")) Debug.LogError(text); else Debug.Log(text);
        }
        static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
            Line("PASS " + message);
        }
        // Records a failed acceptance check and carries on, so one run reports every check.
        static void Soft(bool value, string message)
        {
            if (value) { Line("PASS " + message); return; }
            failed = true; Line("FAIL " + message);
        }

        // Game-time wait with a real-time cap (20x the window, at least 60 s); hitting the cap fails.
        static IEnumerator Wait(float seconds)
        {
            float end = Time.time + seconds, cap = Time.realtimeSinceStartup + Mathf.Max(60, seconds * 20);
            while (Time.time < end && Time.realtimeSinceStartup < cap) yield return null;
            if (Time.time < end) throw new InvalidOperationException($"{seconds} s of game time did not pass within {Mathf.Max(60, seconds * 20):F0} s of real time");
        }
        static float phaseGame, phaseReal;
        static void Begin() { phaseGame = Time.time; phaseReal = Time.realtimeSinceStartup; }
        static void Timed(string label)
        {
            float g = Time.time - phaseGame, r = Time.realtimeSinceStartup - phaseReal;
            Line($"TIME {label} game={g:F1}s real={r:F1}s speed={(r > 0 ? g / r : 0):F2}x");
        }

        static CastleGenerator Map() { var m = Services.World as CastleGenerator; return m && m.BlenderCastle && m.Blocks.Count > 0 ? m : null; }
        static bool AliveNow(IPlayableCharacter p) => NetworkActors.Alive(p) && p.gameObject.activeInHierarchy && (!(p.gameObject.GetComponent<IDamageable>() is IDamageable d) || d.Health > 0);
        static IEnumerable<NeedlefrostPiece> Pieces(CastleGenerator map) => map.Blocks.Where(b => b).Select(b => b.GetComponent<NeedlefrostPiece>()).Where(p => p);

        static IEnumerator MatchFlow()
        {
            Application.runInBackground = true;
            if (!SessionState.GetBool(Key + "Score", false)) AudioListener.volume = 0;
            // 1. Lobby: the demo mode and Needlefrost Keep through the room's match settings.
            IslandLobby lobby = null;
            float until = Time.realtimeSinceStartup + 60;
            while (!((lobby = IslandLobby.Current) && lobby.Player != null && lobby.Room && lobby.Room.Catalog) && Time.realtimeSinceStartup < until) yield return null;
            Check(lobby && lobby.Room && lobby.Room.Catalog, "Lobby.unity loads with its match room");
            var room = lobby.Room;
            int mode = Array.FindIndex(room.Catalog.modes, m => m.id == "demo");
            int mapIndex = Array.FindIndex(room.Catalog.maps, m => m.id == MapId);
            Check(mode >= 0 && mapIndex >= 0, "Needlefrost Keep and the demo mode are in the lobby's match settings");
            room.SelectMode(mode);
            for (until = Time.realtimeSinceStartup + 5; room.ModeIndex != mode && Time.realtimeSinceStartup < until;) yield return null;
            room.SelectMap(mapIndex);
            for (until = Time.realtimeSinceStartup + 5; room.MapIndex != mapIndex && Time.realtimeSinceStartup < until;) yield return null;
            var setup = room.Setup; setup.population = SessionState.GetBool(GrottoOnly, false) ? 0 : 1; setup.hands = 0;
            setup.rules.countdownSeconds = 0; setup.rules.automaticDisasters = false;   // the Earthquake is started from the menu below
            room.ConfigureSetup(setup);
            yield return Wait(1);
            Check(room.MapIndex == mapIndex && room.ModeIndex == mode && room.CanLaunch, "Lobby match settings select Needlefrost Keep (demo) and can launch");
            Begin();
            room.Launch();

            // 2. Game.unity builds the whole Blender castle.
            CastlePlaySession session = null;
            for (until = Time.realtimeSinceStartup + 120; Time.realtimeSinceStartup < until;)
            {
                session = Services.Session as CastlePlaySession;
                if (session && session.Modes && session.Player != null) break;
                yield return null;
            }
            Check(session && session.Modes && session.Player != null, "Launching from the lobby loads Game.unity with a match session");
            CastleGenerator map = null;
            for (until = Time.realtimeSinceStartup + 180; !(map = Map()) && Time.realtimeSinceStartup < until;) yield return null;
            Timed("launch to built map");
            Check(map, "Game.unity builds Needlefrost Keep from the Blender import");
            var castle = map.BlenderCastle;
            Line($"IMPORT source={castle.Source} bodies={map.Blocks.Count} joints={castle.JointCount} ignoredShapePairs={castle.IgnoredPairs} statics={castle.StaticCount} visuals={castle.VisualCount} build={map.LastBuildMilliseconds:F0}ms bounds={castle.LocalBounds}");
            for (until = Time.realtimeSinceStartup + 60; session.Modes.Frame.phase != RoundPhase.Playing && Time.realtimeSinceStartup < until;) yield return null;
            Check(session.Modes.Frame.phase == RoundPhase.Playing, $"A real {session.Modes.Rules.mode} round is playing");
            session.SetMenu(false); if (session.Social != null) session.Social.VoiceEnabled = false;
            if (SessionState.GetBool(GrottoOnly, false))
            {
                for (until = Time.realtimeSinceStartup + 120; !castle.Settled && Time.realtimeSinceStartup < until;) yield return null;
                Check(castle.Settled, "The imported joints finished calibrating");
                yield return CheckGrottoMotor(castle, session.Player as CastleSurvivor);
                yield break;
            }
            if (SessionState.GetBool(Key + "Score", false))
            {
                // A warm editor runs behind other windows. Exercise the focused player's mix.
                var engine = CandyAudio.CandyAudioEngine.Instance;
                engine.SendMessage("OnApplicationFocus", true);
                var score = CandyAudio.IceCastleAmbience.Score;
                var clip = score.variants[0];
                Check(clip && Mathf.Abs(clip.length - 158.91f) < .1f && score.bus == CandyAudio.CandyBus.Music,
                    "Full Frost Race recording imported on the Music bus");
                AudioSource[] Playing() => CandyAudio.CandyAudioEngine.Instance.GetComponentsInChildren<AudioSource>()
                    .Where(source => source.clip == clip && source.isPlaying).ToArray();
                for (until = Time.realtimeSinceStartup + 15; Playing().Length == 0 && Time.realtimeSinceStartup < until;)
                    yield return null;
                var voice = Playing().Single();
                Check(voice.loop && voice.spatialBlend == 0 && voice.time < 20, "One local score plays from the opening");
                int sample = voice.timeSamples;
                for (until = Time.realtimeSinceStartup + 10; (voice.timeSamples <= sample || voice.volume == 0) && Time.realtimeSinceStartup < until;)
                    yield return null;
                Line($"AUDIO samples {sample} -> {voice.timeSamples}, DSP {AudioSettings.dspTime:F2}, volume {voice.volume:F3}, playing {voice.isPlaying}, virtual {voice.isVirtual}");
                Soft(voice.clip == clip && voice.timeSamples > sample && voice.volume > 0, "Frost Race playback advances");
                session.Modes.ReturnToLobby();
                for (until = Time.realtimeSinceStartup + 40; (!IslandLobby.Current || Playing().Length > 0) && Time.realtimeSinceStartup < until;)
                    yield return null;
                Check(IslandLobby.Current && Playing().Length == 0, "Returning to Lobby releases Frost Race");
                yield break;
            }
            if (SessionState.GetBool(Key + "Soundscape", false))
            {
                for (int i = 0; i < CandyAudio.IceCastleAmbience.Layers.Length; i++)
                {
                    var cue = CandyAudio.IceCastleAmbience.Describe(i);
                    Check(cue.loop && cue.bus == CandyAudio.CandyBus.Ambience &&
                        cue.variants[0] && cue.variants[0].length >= 17, "Loaded Ice Castle loop " + CandyAudio.IceCastleAmbience.Layers[i]);
                }
                var coast = CandyAudio.IceCastleAmbience.Describe(0).variants[0];
                bool PlayingCoast() => CandyAudio.CandyAudioEngine.Instance &&
                    CandyAudio.CandyAudioEngine.Instance.GetComponentsInChildren<AudioSource>().Any(s => s.clip == coast && s.loop && s.isPlaying);
                for (until = Time.realtimeSinceStartup + 12; !PlayingCoast() && Time.realtimeSinceStartup < until;)
                    yield return null;
                Check(PlayingCoast(), "Ice Castle coast is playing through the match audio engine");
                yield return ActionSounds(map, session.Player as CastleSurvivor);
                yield break;
            }
            camera = new GameObject("Needlefrost check camera").AddComponent<Camera>();
            camera.enabled = false; camera.farClipPlane = 1500; camera.nearClipPlane = .05f;

            if (SessionState.GetBool(Key + "MoonlitArt", false))
            {
                for (until = Time.realtimeSinceStartup + 120; !castle.Settled && Time.realtimeSinceStartup < until;)
                    yield return null;
                Check(castle.Settled, "The imported joints finished calibrating");
                yield return Wait(20);
                var atmosphere = map.GetComponent<NeedlefrostArt>();
                Soft(atmosphere && atmosphere.ConfigureDesktopCamera(camera),
                    "Needlefrost desktop practical bloom reaches the capture camera");
                var halos = map.GetComponentsInChildren<MeshFilter>()
                    .FirstOrDefault(filter => filter.name == "Needlefrost lantern halos");
                Soft(halos && halos.sharedMesh && halos.sharedMesh.vertexCount >= 24 &&
                    halos.sharedMesh.vertexCount <= 160 && halos.GetComponent<MeshRenderer>().sharedMaterial.shader.isSupported,
                    "Authored lantern halos render as one bounded, stereo-capable batch");
                Materials(map);
                var importedMaterials = castle.GetComponentsInChildren<MeshRenderer>().SelectMany(r => r.sharedMaterials)
                    .Where(m => m).Distinct().ToArray();
                var finishes = importedMaterials.Where(m => m.HasProperty("_SurfaceFinish")).ToArray();
                var surfaceIds = finishes.Select(m => m.GetFloat("_SurfaceFinish")).Where(value => value > 0).ToHashSet();
                Soft(surfaceIds.SetEquals(Enumerable.Range(1, 13).Where(id => id != 9).Select(id => (float)id)),
                    "The rendered import keeps all twelve architectural and environment finishes");
                bool figureMaterial = importedMaterials.Any(m => m.name.Contains("PC figure ", StringComparison.Ordinal) ||
                    m.name.Contains("PC villager ", StringComparison.Ordinal));
                Soft(!figureMaterial && !castle.transform.Find("Court survivor • hood") && !castle.transform.Find("Gate survivor • hood"),
                    "Decorative survivor and villager props are absent, including both brass hoods");
                Soft(map.Blocks.Count == 2959 && castle.JointCount == 3951,
                    "Removing the decorative figures preserves the imported body and joint counts");
                Soft(finishes.Any(m => m.name == "Needlefrost • main crown sapphire" && m.GetFloat("_SurfaceFinish") == 10),
                    "The tallest spire uses the faceted sapphire crown finish");
                var linkDeck = castle.transform.Find("Link bridge deck");
                bool markedDeck = linkDeck && linkDeck.GetComponentsInChildren<MeshFilter>().Any(filter =>
                    filter.sharedMesh && filter.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord0));
                bool colliderUv = linkDeck && linkDeck.GetComponentsInChildren<MeshCollider>().Any(collider =>
                    collider.sharedMesh && collider.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord0));
                Soft(markedDeck && !colliderUv, "Link bridge inlay coordinates belong to its visual mesh");
                Overview("moonlit-01-matched-overview", true);
                BoatClearance(map);
                var origin = castle.transform;
                void View(string name, Vector3 eye, Vector3 look, float fov) =>
                    Shot(name, origin.TransformPoint(eye), origin.TransformPoint(look), fov);
                View("moonlit-02-palace-approach", new Vector3(1, 6, -46), new Vector3(0, 22, -8), 64);
                View("moonlit-03-low-ravine", new Vector3(6.6f, 4.05f, -36), new Vector3(17.5f, 3.7f, -36), 64);
                View("moonlit-04-east-grotto", new Vector3(-95, 6.2f, -14), new Vector3(-99, 6.2f, -8.7f), 65);
                View("moonlit-05-upper-gallery", new Vector3(-129, 21, 4), new Vector3(-135, 23, 16), 65);
                View("moonlit-06-castle-and-brig", new Vector3(-64, 59, -131), new Vector3(-48, 39, 0), 58);
                View("moonlit-07-link-paving", new Vector3(-97, 7.16f, 8), new Vector3(-64, 4.6f, 8), 63);
                // Outward views at survivor eye height on the link deck and west shelf approach.
                View("moonlit-08-horizon-link-bridge", new Vector3(-97, 7.16f, 8), new Vector3(-76, 14, 95), 72);
                View("moonlit-09-horizon-west-shelf", new Vector3(-24.6f, 5.50f, -39.3f), new Vector3(-42, 9, -138), 72);
                yield return Wait(6);
                View("moonlit-10-horizon-bridge-later", new Vector3(-97, 7.16f, 8), new Vector3(-76, 14, 95), 72);
                yield break;
            }

            if (SessionState.GetBool(Key + "UpperBearing", false))
            {
                Begin();
                for (until = Time.realtimeSinceStartup + 120; !castle.Settled && Time.realtimeSinceStartup < until;)
                    yield return null;
                Check(castle.Settled, "The imported joints finished calibrating");
                yield return AttackUpperBearing(session, map);
                yield break;
            }

            // 3. Untouched stand: first wait for calibration, then keep the structure untouched for 20 seconds.
            Begin();
            for (until = Time.realtimeSinceStartup + 120; !castle.Settled && Time.realtimeSinceStartup < until;)
                yield return null;
            Timed("settle");
            Check(castle.Settled, $"The imported joints finished calibrating ({castle.LimitsAboveBlender} limits above Blender's nominal load estimate)");
            var authored = Pieces(map).Select(p => (body: p.Body, name: p.name,
                start: castle.transform.TransformPoint(p.AuthoredLocalPosition))).ToArray();
            StandPositions(authored, "after calibration");
            Materials(map);
            BoatClearance(map);
            Overview("01-intact-overview"); Close("02-intact-close");
            var start = map.Blocks.Select(b => b ? b.position : Vector3.zero).ToArray();
            int jointsStart = map.GetComponentsInChildren<FixedJoint>().Length;
            Begin(); yield return Wait(StandSeconds); Timed("untouched stand");
            var moved = map.Blocks.Select((b, i) => (d: b ? Vector3.Distance(b.position, start[i]) : 99f, n: b ? b.name : "(gone)")).OrderByDescending(x => x.d).ToList();
            int over2 = moved.Count(x => x.d > 2), over05 = moved.Count(x => x.d > .5f);
            int brokeAtRest = jointsStart - map.GetComponentsInChildren<FixedJoint>().Length;
            Line($"STAND {StandSeconds}s bodies={moved.Count} moved>0.5m={over05} moved>2m={over2} jointsBroken={brokeAtRest} of {jointsStart}");
            foreach (var x in moved.Take(20)) Line($"  moved {x.d:F2} m {x.n}");
            int authoredOver2 = StandPositions(authored, "end of stand");
            int totalRestBreaks = castle.JointCount - map.GetComponentsInChildren<FixedJoint>().Length;
            Soft(authoredOver2 == 0, $"No body moves more than 2 m from its authored position ({authoredOver2} did)");
            Soft(totalRestBreaks == 0, $"No seam breaks from build through the untouched stand ({totalRestBreaks} of {castle.JointCount} broke)");
            Overview("03-stand-end-overview");
            Soft(over2 == 0, $"Untouched for {StandSeconds} game seconds: no piece moves more than 2 m ({over2} did)");
            if (SessionState.GetBool(Key + "StandOnly", false)) yield break;

            // 4. Spawn where the round put the survivor, then a fall into the sea and the respawn.
            float water = map.WaterHeight(map.Center);
            Check(TraversalCollision.Unified, "Survivor traversal queries use the imported rigidbody colliders");
            CheckPhysicalBodies(map);
            var traversalJoints = map.GetComponentsInChildren<FixedJoint>().Select(j =>
                (joint: j, name: j.gameObject.name + " → " + j.connectedBody?.name)).ToArray();
            CheckSpawnSamples(castle, water, "intact");
            var player = session.Player;
            Vector3 spawned = player.transform.position;
            bool spawnOnFloor = OnFloor(spawned, out var spawnFloor);
            Soft(AliveNow(player) && spawned.y > water + .2f && spawnOnFloor, $"Survivor spawns alive on a floor ({spawned} on {spawnFloor})");
            Begin(); yield return FallAndRespawn(session, map, water); Timed("elimination and respawn");
            if (session.Player is CastleSurvivor motor)
            {
                yield return Walk(castle, motor, "west shelf stair", new Vector3(-24.6f, 3.85f, -39.3f), new Vector3(-24.6f, 8, -25.8f));
                yield return Walk(castle, motor, "low ravine crossing", new Vector3(6.2f, 2.7f, -36), new Vector3(17.8f, 2.6f, -36));
                yield return CheckClimbAndVault(castle, motor);
                yield return Walk(castle, motor, "grand stair", new Vector3(0, 3.65f, -45.25f), new Vector3(0, 14, -16.65f));
                yield return Walk(castle, motor, "link bridge deck", new Vector3(-105, 6.45f, 8), new Vector3(-58, 3.58f, 8));
                yield return Walk(castle, motor, "east switchback lower", new Vector3(22.2f, 3.58f, -37), new Vector3(35.5f, 5.5f, -37));
                yield return Walk(castle, motor, "east switchback turn", new Vector3(35.5f, 5.58f, -37), new Vector3(35.5f, 5.5f, -31));
                yield return Walk(castle, motor, "east switchback upper", new Vector3(35.5f, 5.58f, -31), new Vector3(22.2f, 8, -31));
                yield return Walk(castle, motor, "upper ravine crossing", new Vector3(6.2f, 8.1f, -21), new Vector3(18.35f, 7.6f, -21));
                yield return Walk(castle, motor, "east grotto stair", new Vector3(-96.07f, 4.98f, -11.99f), new Vector3(-97.97f, 6.65f, -9.88f));
            }
            else Soft(false, "A survivor motor is available for traversal");

            // Measure the earthquake from the standing structure through the actual round command.
            var tallest = Pieces(map).OrderByDescending(p => p.Shapes.Max(shape => shape.bounds.max.y)).First().Body;
            var crownAssembly = Pieces(map).Where(p => p.name.StartsWith("Central keep upper", StringComparison.Ordinal)).ToArray();
            CrownState(crownAssembly, "before earthquake");
            float topY = tallest.position.y;
            var before = map.Blocks.Select(b => b ? b.position : Vector3.zero).ToArray();
            var aboveWater = Pieces(map).Where(p => p.Shapes.Any(shape => shape && shape.bounds.max.y > water + .2f)).ToArray();
            int jointsBefore = map.GetComponentsInChildren<FixedJoint>().Length;
            int activeBefore = map.Blocks.Count(body => body && body.gameObject.activeInHierarchy);
            if (jointsBefore != jointsStart)
                Line("TRAVERSAL broken links: " + string.Join("; ", traversalJoints.Where(item => !item.joint).Select(item => item.name)));
            Soft(jointsBefore == jointsStart && activeBefore == before.Length,
                $"Traversal leaves all links and bodies intact (joints {jointsBefore}/{jointsStart}, active {activeBefore}/{before.Length})");
            var demo = Services.Session.Demo;
            Check(demo != null && demo.DemoMode && demo.CanCommand, "The round's disaster controls are available");
            int quake = -1;
            for (int i = 0; i < demo.DisasterCount; i++) if (demo.DisasterLabel(i).IndexOf("quake", StringComparison.OrdinalIgnoreCase) >= 0) { quake = i; break; }
            Check(quake >= 0, "The disasters menu lists the Earthquake");
            float started = -1, ended = -1;
            void OnStart(HazardType type, Vector3 at) { if (started < 0 && type && type.name.IndexOf("quake", StringComparison.OrdinalIgnoreCase) >= 0) started = Time.time; }
            void OnEnd(HazardType type, Vector3 at) { if (ended < 0 && type && type.name.IndexOf("quake", StringComparison.OrdinalIgnoreCase) >= 0) ended = Time.time; }
            GameEvents.HazardStarted += OnStart; GameEvents.HazardEnded += OnEnd;
            Begin();
            try
            {
                Line("EARTHQUAKE launch: " + demo.LaunchDisaster(quake));
                for (until = Time.realtimeSinceStartup + 60; started < 0 && Time.realtimeSinceStartup < until;) yield return null;
                Check(started >= 0, "The Earthquake starts in the round (" + demo.Status + ")");
                for (until = Time.realtimeSinceStartup + 600; ended < 0 && Time.realtimeSinceStartup < until;) yield return null;
            }
            finally { GameEvents.HazardStarted -= OnStart; GameEvents.HazardEnded -= OnEnd; }
            Timed("match earthquake");
            if (ended < 0) demo.Run(DemoCommand.StopDisasters);
            Soft(ended >= 0, "The Earthquake ends on its own in game time");
            yield return Wait(3);
            int fell = map.Blocks.Where((b, i) => b && before[i].y - b.position.y > 1).Count();
            int broken = jointsBefore - map.GetComponentsInChildren<FixedJoint>().Length;
            float drop = topY - (tallest ? tallest.position.y : topY);
            CrownState(crownAssembly, "after earthquake");
            int submerged = aboveWater.Count(p => p && p.gameObject.activeInHierarchy && p.Shapes.Count > 0 &&
                p.Shapes.All(shape => shape && shape.bounds.max.y < water));
            int retired = aboveWater.Count(p => p && !p.gameObject.activeInHierarchy);
            Soft(submerged + retired > 0,
                $"Previously exposed rigidbodies sink completely below the sea ({submerged} submerged, {retired} retired)");
            Line($"COLLAPSE fell>1m={fell} of {before.Length} jointsBroken={broken} of {jointsBefore} tallestTop={tallest.name} drop={drop:F2}m");
            Overview("04-collapse-overview"); Close("05-collapse-close");
            Soft(fell >= 20 && broken >= 20, "Gameplay forces collapse the castle (20+ bodies fall over 1 m, 20+ joints break)");
            Soft(drop > 1, $"The tallest piece comes down (drop {drop:F2} m)");
            Soft(session.Modes.Frame.phase == RoundPhase.Playing, $"The round is still Playing after the collapse ({session.Modes.Frame.phase})");
            CheckSpawnSamples(castle, water, "after earthquake");
            yield return FallAndRespawn(session, map, water);
            yield return DropDetachedPieceIntoWater(map, aboveWater, water);
            int blockCount = before.Length, revision = map.Revision;
            session.ResetMap();
            for (until = Time.realtimeSinceStartup + 150; !(Map() && map.Revision != revision && map.BlenderCastle.Settled) &&
                Time.realtimeSinceStartup < until;) yield return null;
            int resetJoints = map.GetComponentsInChildren<FixedJoint>().Length;
            int resetActive = map.Blocks.Count(body => body && body.gameObject.activeInHierarchy);
            Soft(map.Revision != revision && map.Blocks.Count == blockCount && map.BlenderCastle.Settled &&
                resetActive == blockCount && resetJoints == jointsStart,
                $"The production reset restores every imported body and joint (bodies {resetActive}/{blockCount}, joints {resetJoints}/{jointsStart})");
            CheckSpawnSamples(map.BlenderCastle, water, "after reset");
            int bots = session.SurvivorBots.Count;
            demo.Run(DemoCommand.AddSurvivor);
            yield return Wait(2);
            Soft(session.SurvivorBots.Count > bots, "Demo round spawns a survivor bot on the reset map");
            Check(errors == 0, "No runtime errors during the lobby-to-match run");
            Line("Desktop editor only; two-player and Quest not verified.");
        }

        static IEnumerator DropDetachedPieceIntoWater(CastleGenerator map, NeedlefrostPiece[] exposed, float water)
        {
            var joints = map.GetComponentsInChildren<FixedJoint>();
            var attached = new HashSet<Rigidbody>(joints.Select(j => j.connectedBody));
            foreach (var joint in joints) attached.Add(joint.GetComponent<Rigidbody>());
            var piece = exposed.FirstOrDefault(p => p && p.gameObject.activeInHierarchy &&
                !attached.Contains(p.Body) && p.Shapes.Count == 1 && p.Shapes[0].bounds.size.magnitude < 5 &&
                p.Shapes[0].bounds.min.y > water + .2f && p.AuthoredLocalPosition.y > 3);
            Soft(piece, "The earthquake leaves a detached, dry ice piece available for a controlled water drop");
            if (!piece) yield break;
            var body = piece.Body;
            var edge = map.PlayableBounds;
            body.position = new Vector3(edge.max.x + 35, water + 3, edge.center.z);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            body.WakeUp();
            bool drag = false, fullySubmerged = false;
            float end = Time.time + 8, cap = Time.realtimeSinceStartup + 90;
            while (body.gameObject.activeInHierarchy && Time.time < end && Time.realtimeSinceStartup < cap)
            {
                drag |= body.linearDamping > 2f;
                fullySubmerged |= piece.Shapes[0].bounds.max.y < water;
                yield return null;
            }
            Soft(drag && fullySubmerged && !body.gameObject.activeInHierarchy,
                $"Detached ice drop ({piece.name}) uses ocean drag, sinks completely and retires below the surface " +
                $"(drag={drag}, submerged={fullySubmerged}, retired={!body.gameObject.activeInHierarchy})");
        }

        static void CheckPhysicalBodies(CastleGenerator map)
        {
            var pieces = Pieces(map).ToArray();
            int invalid = pieces.Count(p => p.Body.isKinematic || !p.Body.useGravity || !p.Body.detectCollisions ||
                p.Shapes.Count == 0 || p.Shapes.Any(shape => !shape || !shape.enabled || shape.isTrigger ||
                    shape.attachedRigidbody != p.Body || !Climbables.TryGet(shape, out var climbable) ||
                    !ReferenceEquals(climbable, p) || !climbable.CanClimb));
            int fixedToWorld = map.GetComponentsInChildren<FixedJoint>().Count(joint => !joint.connectedBody ||
                float.IsInfinity(joint.breakForce) || float.IsInfinity(joint.breakTorque));
            Soft(pieces.Length == map.Blocks.Count && invalid == 0 && fixedToWorld == 0,
                $"All {pieces.Length} imported bodies use gravity, solid climbable colliders and finite body-to-body joints (invalid bodies={invalid}, fixed joints={fixedToWorld})");
        }

        static void CheckSpawnSamples(NeedlefrostBlenderCastle castle, float water, string phase)
        {
            const int samples = 12;
            int safe = 0;
            var locations = new HashSet<Vector3Int>();
            for (int i = 0; i < samples; i++)
                if (castle.TrySpawn(water, out var feet) && feet.y > water + .35f && OnFloor(feet, out _))
                {
                    locations.Add(Vector3Int.RoundToInt(feet));
                    safe++;
                }
            Soft(safe == samples && locations.Count >= 2,
                $"Production spawn selector {phase}: {safe}/{samples} dry supported placements across {locations.Count} locations");
        }

        static void CrownState(NeedlefrostPiece[] crown, string phase)
        {
            var joints = crown[0].GetComponentInParent<NeedlefrostBlenderCastle>().GetComponentsInChildren<FixedJoint>();
            foreach (var piece in crown)
            {
                var links = joints.Where(j => j.connectedBody == piece.Body || j.gameObject == piece.gameObject)
                    .Select(j => (j.connectedBody == piece.Body ? j.gameObject.name : j.connectedBody.name) +
                        $" F={j.currentForce.magnitude:F0}/{j.breakForce:F0} T={j.currentTorque.magnitude:F0}/{j.breakTorque:F0}");
                Line($"CROWN {phase} {piece.name} position={piece.Body.position:F2} rotation={piece.Body.rotation.eulerAngles:F1} links=[{string.Join("; ", links)}]");
            }
        }

        static IEnumerator CheckClimbAndVault(NeedlefrostBlenderCastle castle, CastleSurvivor motor)
        {
            if (!motor.Alive) { Soft(false, "A live survivor is available for climb and vault"); yield break; }
            var previous = motor.InputDriver;
            bool external = motor.externallyDriven, suspended = motor.InputSuspended;
            var driver = new LedgeDriver { facing = castle.transform.forward };
            motor.externallyDriven = true;
            motor.InputDriver = driver;
            motor.InputSuspended = false;
            try
            {
                Vector3 nearby = default, target = default;
                bool ledge = false;
                // Use the exposed sides of the grand stair, beyond the center walking ramp.
                foreach (float edge in new[] { -43, -41.5f, -40f, -38.5f })
                {
                    foreach (float side in new[] { -3.25f, 3.25f })
                    {
                        var point = castle.transform.TransformPoint(new Vector3(side, 7.2f, edge - .27f));
                        if (!Physics.Raycast(point, Vector3.down, out var floor, 3, 1 << Layers.Block,
                            QueryTriggerInteraction.Ignore) || !floor.rigidbody ||
                            !floor.rigidbody.name.StartsWith("Grand stair lower step ", StringComparison.Ordinal)) continue;
                        nearby = floor.point + Vector3.up * .08f;
                        motor.Place(nearby, Quaternion.LookRotation(driver.facing));
                        yield return Wait(.2f);
                        ledge = motor.TryFindLedge(out var top, out target, driver.facing) &&
                            top.rigidbody && top.rigidbody.name.StartsWith("Grand stair lower step ", StringComparison.Ordinal);
                        if (ledge) break;
                    }
                    if (ledge) break;
                }
                Soft(ledge, $"Grand stair side is a valid production ledge (target {target:F2})");
                int vaults = motor.VaultCount;
                if (ledge)
                {
                    // Start just above the lower tread so the normal airborne activation gate can run.
                    motor.Place(nearby + Vector3.up * .15f, Quaternion.LookRotation(driver.facing));
                    bool started = motor.TryStartVault();
                    yield return Wait(1.2f);
                    Soft(started && motor.VaultCount == vaults + 1 && motor.Grounded &&
                        Vector3.Distance(motor.transform.position, target) < .45f,
                        $"Production vault lands on the grand stair lip ({motor.transform.position:F2})");
                }
                else Soft(false, "Production vault requires the grand stair ledge");

                var stair = castle.transform.TransformPoint(new Vector3(-4.74f, 4.10f, -43.7f));
                driver.facing = -castle.transform.right;
                motor.Place(stair, Quaternion.LookRotation(driver.facing));
                yield return Wait(.25f);
                var climbBase = motor.transform.position;
                driver.climb = true;
                yield return Wait(.85f);
                bool climbed = motor.Climbing && motor.transform.position.y > climbBase.y + .15f;
                string climbState = motor.ActionStatus;
                driver.climb = false;
                driver.jump = motor.Climbing && PlayerPrefs.GetInt("SurvivorVR.ClimbToggle", 0) != 0;
                yield return Wait(.2f);
                Soft(climbed && !motor.Climbing,
                    $"Survivor climbs and releases the palace stair wall (started at {climbBase:F2}, {climbState})");
            }
            finally
            {
                motor.InputDriver = previous;
                motor.externallyDriven = external;
                motor.InputSuspended = suspended;
            }
        }

        sealed class LedgeDriver : ICastleSurvivorDriver
        {
            public Vector3 facing;
            public bool climb, jump;
            public CastleBotCommand ReadCommand(CastleSurvivor motor, float dt)
            {
                var command = new CastleBotCommand
                    { look = facing, move = climb ? facing : Vector3.zero, climbHeld = climb, jump = jump };
                jump = false;
                return command;
            }
        }

        static IEnumerator AttackUpperBearing(CastlePlaySession session, CastleGenerator map)
        {
            var parts = Pieces(map).ToDictionary(piece => piece.name);
            var spire = parts["Central keep upper • spire"];
            var bearing = parts["Central keep upper • body"];
            var balcony = parts["Central keep upper • balcony"];
            var motor = session.Player as CastleSurvivor;
            Check(motor && motor.Alive, "A live survivor is available for the production weapon check");

            const int mask = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
            const float perchRadius = 7.25f;
            var aimPoint = bearing.Body.position + Vector3.up * 2;
            var deck = balcony.Shapes[0].bounds;
            Vector3 muzzle = default, direction = default;
            bool hasShot = false;
            for (int i = 0; i < 8 && !hasShot; i++)
            {
                float angle = i * Mathf.PI / 4;
                var at = deck.center + new Vector3(Mathf.Sin(angle) * perchRadius, 0, Mathf.Cos(angle) * perchRadius);
                at.y = deck.max.y + 1;
                if (!Physics.Raycast(at, Vector3.down, out var floor, 2, mask, QueryTriggerInteraction.Ignore)
                    || floor.rigidbody != balcony.Body || floor.normal.y < .8f) continue;
                motor.Place(floor.point + Vector3.up * .08f, Quaternion.identity);
                yield return Wait(.35f);
                if (!motor.Alive || !motor.Grounded) continue;
                var eye = motor.ViewPose.position;
                direction = (aimPoint - eye).normalized;
                muzzle = eye + direction * .35f;
                hasShot = Physics.Raycast(muzzle, direction, out var hit, 20, mask, QueryTriggerInteraction.Ignore)
                    && hit.rigidbody == bearing.Body;
            }
            Check(hasShot, "A grounded balcony position has a clear shot at the upper bearing");
            Check(session.Modes.GiveEquipment(EquipmentKind.Blaster), "The live round equips an Alien Blaster");
            yield return Wait(.7f);
            float top = spire.Body.position.y;
            Vector3 before = bearing.Body.position;
            int pushes = 0, accepted = 0;
            void OnPush(GameObject target, Vector3 force) { if (target == bearing.gameObject) pushes++; }
            GameEvents.Pushed += OnPush;
            try
            {
                for (int shot = 0; shot < 6 && motor.Alive && top - spire.Body.position.y <= 1; shot++)
                {
                    var eye = motor.ViewPose.position;
                    direction = (bearing.Body.position + Vector3.up * 2 - eye).normalized;
                    muzzle = eye + direction * .35f;
                    if (session.Modes.RequestEquipmentAttack(new Pose(muzzle, Quaternion.LookRotation(direction)))) accepted++;
                    yield return Wait(1.25f);
                }
                yield return Wait(3);
            }
            finally { GameEvents.Pushed -= OnPush; }

            float drop = top - spire.Body.position.y;
            Line($"UPPER BEARING accepted={accepted} production pushes={pushes} bearing displacement={Vector3.Distance(before, bearing.Body.position):F2}m spire drop={drop:F2}m");
            Soft(accepted > 0 && pushes > 0, "Production blaster shots hit the upper bearing");
            Soft(drop > 1, $"The tallest piece comes down after a targeted bearing attack (drop {drop:F2} m)");
        }

        static int StandPositions((Rigidbody body, string name, Vector3 start)[] authored, string phase)
        {
            var moved = authored.Select(x => (x.name, x.start, end: x.body ? x.body.position : x.start,
                distance: x.body ? Vector3.Distance(x.body.position, x.start) : float.PositiveInfinity))
                .OrderByDescending(x => x.distance).ToArray();
            int over2 = moved.Count(x => x.distance > 2);
            Line($"AUTHORED {phase}: moved>2m={over2} of {authored.Length}");
            foreach (var x in moved.TakeWhile(x => x.distance > 2).Take(100))
                Line($"  authored displacement {x.distance:F2} m {x.name}: {x.start} -> {x.end}");
            return over2;
        }

        // Drop the survivor into the sea beside the castle: eliminated, then respawned alive on a floor for 3 s.
        static IEnumerator FallAndRespawn(CastlePlaySession session, CastleGenerator map, float water)
        {
            for (float cap = Time.realtimeSinceStartup + 90; !AliveNow(session.Player) &&
                Time.realtimeSinceStartup < cap;) yield return null;
            var player = session.Player;
            Soft(AliveNow(player), "A live survivor is available for the deliberate ocean fall");
            if (!AliveNow(player)) yield break;
            bool died = false;
            void OnDeath(GameObject who, GameObject source) { if (who == player.gameObject) died = true; }
            GameEvents.Eliminated += OnDeath;
            try
            {
                var b = map.BlenderCastle.LocalBounds;
                var drop = map.transform.TransformPoint(new Vector3(b.max.x + 30, 0, b.center.z));
                drop.y = water + 2f;
                player.Place(drop, Quaternion.identity);
                for (float end = Time.time + 8, cap = Time.realtimeSinceStartup + 120; Time.time < end && Time.realtimeSinceStartup < cap && !died;) yield return null;
                Soft(died, $"Falling into the sea beside the castle eliminates the survivor (water {water:F2})");
                float waited = 0;
                for (float end = Time.time + 20, cap = Time.realtimeSinceStartup + 240; Time.time < end && Time.realtimeSinceStartup < cap; waited += Time.deltaTime)
                {
                    var p = session.Player;
                    if (AliveNow(p) && p.transform.position.y > water + .2f && Vector3.ProjectOnPlane(p.transform.position - drop, Vector3.up).magnitude > 5) break;
                    yield return null;
                }
                yield return Wait(.5f);
                var back = session.Player; Vector3 landed = back.transform.position;
                Line($"RESPAWN after {waited:F1} game s at {landed}");
                died = false;
                yield return Wait(3);
                bool alive = AliveNow(back), floor = OnFloor(back.transform.position, out var under);
                Line($"RESPAWN alive={alive} now={back.transform.position} floor={under} eliminatedAgain={died}");
                Soft(alive && !died && floor && landed.y > water + .2f, "Survivor respawns alive on a floor and stays alive for 3 s");
            }
            finally { GameEvents.Eliminated -= OnDeath; }
        }

        static bool OnFloor(Vector3 feet, out string name)
        {
            bool hit = Physics.SphereCast(feet + Vector3.up * .6f, .2f, Vector3.down, out var info, 1.5f, ~(1 << Layers.Survivor), QueryTriggerInteraction.Ignore);
            var piece = hit && info.rigidbody ? info.rigidbody.GetComponent<NeedlefrostPiece>() : null;
            name = piece ? piece.name : hit ? info.collider.name : "nothing";
            return piece && info.normal.y > .7f;
        }

        static IEnumerator ActionSounds(CastleGenerator map, CastleSurvivor motor)
        {
            Check(motor, "Ice Castle action sounds have a survivor listener");
            var castle = map.BlenderCastle;
            var heard = new HashSet<AudioClip>();
            void Record(CandyAudio.CandySound id, AudioClip clip) => heard.Add(clip);
            bool Heard(CandyAudio.IceCastleAmbience.Action action) =>
                heard.Contains(CandyAudio.IceCastleAmbience.DescribeAction(action).variants[0]);
            CandyAudio.CandyAudioEngine.SoundPlayed += Record;
            GameObject probe = null;
            try
            {
                motor.Place(castle.transform.TransformPoint(new Vector3(-93,7,8)), Quaternion.identity);
                yield return Wait(34);
                Soft(Heard(CandyAudio.IceCastleAmbience.Action.Sail), "Spatial sail gust reached the listener at link bridge");
                Soft(Heard(CandyAudio.IceCastleAmbience.Action.Rope), "Spatial rigging response reached the listener at link bridge");
                yield return Walk(castle, motor, "grand stair audio", new Vector3(0,3.65f,-45.25f), new Vector3(0,14,-16.65f));
                Soft(Heard(CandyAudio.IceCastleAmbience.Action.Stair), "Grounded traversal played the frosted footstep");

                // Drop a copy of the real slab hull in clear water to exercise the production water-entry observer.
                var source = castle.GetComponentsInChildren<Rigidbody>().First(b => b.name.EndsWith(" • Slab", StringComparison.Ordinal));
                var original = source.GetComponentInChildren<MeshCollider>();
                probe = new GameObject(source.name);
                probe.transform.position = castle.transform.TransformPoint(new Vector3(10,14,-65));
                var body = probe.AddComponent<Rigidbody>();
                body.isKinematic = true;
                var hull = probe.AddComponent<MeshCollider>();
                hull.sharedMesh = original.sharedMesh;
                hull.convex = true;
                probe.AddComponent<CandyAudio.CandyBlockAudio>();
                yield return Wait(1.4f);
                body.isKinematic = false;
                yield return Wait(4);
                Soft(Heard(CandyAudio.IceCastleAmbience.Action.Slab), "Falling slab hull crossed the waterline and played its splash");
            }
            finally
            {
                CandyAudio.CandyAudioEngine.SoundPlayed -= Record;
                if (probe) Object.Destroy(probe);
            }
        }

        sealed class GrottoWalkInput : ICastleSurvivorDriver
        {
            public Vector3 Goal;
            public bool Released;
            public CastleBotCommand ReadCommand(CastleSurvivor motor, float dt)
            {
                if (!Released) return default;
                Vector3 delta = Vector3.ProjectOnPlane(Goal - motor.transform.position, Vector3.up);
                return new CastleBotCommand { move = Vector3.ClampMagnitude(delta * 3, 1), look = delta.normalized };
            }
        }

        static IEnumerator CheckGrottoMotor(NeedlefrostBlenderCastle castle, CastleSurvivor motor)
        {
            Check(motor && motor.Alive && motor.Capsule, "A real survivor motor is live");
            var start = castle.transform.TransformPoint(new Vector3(-96.07f, 4.98f, -11.99f));
            var goal = castle.transform.TransformPoint(new Vector3(-97.97f, 6.65f, -9.88f));
            int mask = TraversalCollision.Mask & Physics.DefaultRaycastLayers;
            bool Floor(Vector3 point, out RaycastHit hit) =>
                Physics.Raycast(point + Vector3.up * .55f, Vector3.down, out hit, 1.1f, mask, QueryTriggerInteraction.Ignore)
                && hit.normal.y >= Mathf.Cos(motor.Capsule.slopeLimit * Mathf.Deg2Rad)
                && hit.rigidbody && hit.rigidbody.GetComponent<NeedlefrostPiece>();
            Check(Floor(start, out var launch), "Original start has an authored slope-qualified tread");
            Check(Floor(goal, out var landing), "Original goal has an authored slope-qualified tread");
            var controller = motor.Capsule;
            float radius = controller.radius, height = controller.height, skin = Mathf.Max(.025f, controller.skinWidth);
            Check(Mathf.Abs(radius - .12f) < .001f && Mathf.Abs(height - .85f) < .001f && Mathf.Abs(skin - .025f) < .001f,
                $"Motor retains original audit profile radius={radius:F3}, height={height:F3}, auditSkin={skin:F3}, capsuleSkin={controller.skinWidth:F3}");
            float probeRadius = Mathf.Min(radius * .96f, height * .45f);
            float horizontal = Mathf.Clamp(radius * 1.8f, .16f, .30f);
            float vertical = Mathf.Clamp(Mathf.Max(skin, controller.stepOffset) + skin * 2, .075f, .13f);
            Line($"AUTHORED start={launch.point:F3} support={PathOf(launch.transform)} goal={landing.point:F3} support={PathOf(landing.transform)} arrival={horizontal:F3}/{vertical:F3}");
            Collider[] ClearanceOverlaps(Vector3 feet)
            {
                var lower = feet + Vector3.up * (probeRadius + skin);
                var upper = feet + Vector3.up * Mathf.Max(probeRadius + skin, height - probeRadius);
                return Physics.OverlapCapsule(lower, upper, probeRadius, mask, QueryTriggerInteraction.Ignore);
            }
            var overlaps = ClearanceOverlaps(launch.point);
            Line($"AUDIT start capsule overlaps={overlaps.Length}");
            foreach (var hit in overlaps)
                Line($"AUDIT OVERLAP collider={PathOf(hit.transform)} rigidbody={(hit.attachedRigidbody ? PathOf(hit.attachedRigidbody.transform) : "none")} " +
                    $"type={hit.GetType().Name} layer={hit.gameObject.layer} isStartSupport={hit == launch.collider} bounds={hit.bounds}");
            Check(ClearanceOverlaps(landing.point).Length == 0, "Exact goal passes the unchanged clearance capsule");

            var driver = new GrottoWalkInput { Goal = landing.point };
            var originalDriver = motor.InputDriver;
            bool driven = motor.externallyDriven, suspended = motor.InputSuspended;
            motor.externallyDriven = true;
            motor.RefreshMode();
            motor.InputDriver = driver;
            motor.InputSuspended = false;
            motor.Place(launch.point + Vector3.up * .035f, Quaternion.identity);
            try
            {
                yield return RequireGroundedDwell(launch, 4, "start");
                driver.Released = true;
                yield return RequireGroundedDwell(landing, 12, "goal");
            }
            finally
            {
                motor.InputDriver = originalDriver;
                motor.externallyDriven = driven;
                motor.InputSuspended = suspended;
            }

            IEnumerator RequireGroundedDwell(RaycastHit expected, float seconds, string phase)
            {
                float until = Time.time + seconds, wallCap = Time.realtimeSinceStartup + 80;
                float stable = -1, next = 0;
                while (motor.Alive && Time.time < until && Time.realtimeSinceStartup < wallCap)
                {
                    var feet = motor.transform.position;
                    var offset = feet - expected.point;
                    bool anchored = expected.collider && expected.collider.enabled && expected.collider.gameObject.activeInHierarchy
                        && motor.Grounded && motor.StandingSurface == expected.collider
                        && Mathf.Abs(offset.y) <= vertical && offset.x * offset.x + offset.z * offset.z <= horizontal * horizontal;
                    if (anchored)
                    {
                        if (stable < 0) stable = Time.time;
                        if (Time.time - stable >= .2f)
                        {
                            Check(true, $"Grotto {phase}: exact live support and {Time.time - stable:F3}s grounded dwell at {feet:F3}");
                            yield break;
                        }
                    }
                    else stable = -1;
                    if (Time.time >= next)
                    {
                        next = Time.time + .5f;
                        Line($"MOTOR {phase} feet={feet:F3} grounded={motor.Grounded} support={(motor.StandingSurface ? PathOf(motor.StandingSurface.transform) : "none")}");
                    }
                    yield return null;
                }
                Check(false, $"Grotto {phase}: no stable motor foothold at the original coordinates within {seconds}s");
            }

            static string PathOf(Transform node)
            {
                string path = node.name;
                while (node.parent) { node = node.parent; path = node.name + "/" + path; }
                return path;
            }
        }

        static IEnumerator Walk(NeedlefrostBlenderCastle castle, CastleSurvivor motor, string route, Vector3 start, Vector3 goal)
        {
            float respawnDeadline = Time.time + 8, respawnCap = Time.realtimeSinceStartup + 90;
            while (!motor.Alive && Time.time < respawnDeadline && Time.realtimeSinceStartup < respawnCap)
                yield return null;
            if (!motor.Alive)
            {
                Soft(false, $"{route}: no live survivor after the previous route");
                yield break;
            }
            Vector3 worldStart = castle.transform.TransformPoint(start);
            Vector3 worldGoal = castle.transform.TransformPoint(goal);
            if (Physics.Raycast(worldStart + Vector3.up * .55f, Vector3.down, out var startFloor, 1.1f,
                    (1 << Layers.Block) | (1 << Layers.Surface), QueryTriggerInteraction.Ignore) &&
                startFloor.rigidbody && startFloor.rigidbody.GetComponent<NeedlefrostPiece>() && startFloor.normal.y >= .72f)
                worldStart = startFloor.point + Vector3.up * .08f;
            bool externallyDriven = motor.externallyDriven;
            bool suspended = motor.InputSuspended;
            var previousDriver = motor.InputDriver;
            var driver = new MarinaWalkDriver { target = worldGoal };
            motor.externallyDriven = true;
            motor.InputDriver = driver;
            motor.InputSuspended = false;
            motor.Place(worldStart, Quaternion.identity);
            try
            {
                float deadline = Time.time + 15, cap = Time.realtimeSinceStartup + 90;
                while (motor.Alive && Time.time < deadline && Time.realtimeSinceStartup < cap
                    && Vector3.Distance(motor.transform.position, worldGoal) > .5f)
                    yield return null;
                Vector3 arrived = motor.transform.position;
                driver.target = arrived;
                yield return Wait(.6f);
                float remaining = Vector3.Distance(motor.transform.position, worldGoal);
                var feet = motor.transform.position;
                const int mask = (1 << Layers.Block) | (1 << Layers.Surface);
                bool hit = Physics.Raycast(feet + Vector3.up * .2f, Vector3.down, out var support, .4f, mask,
                    QueryTriggerInteraction.Ignore);
                var floor = hit && support.rigidbody ? support.rigidbody.GetComponent<NeedlefrostPiece>() : null;
                bool stableFooting = floor && support.normal.y >= .7f && Mathf.Abs(arrived.y - feet.y) <= .16f;
                Soft(motor.Alive && remaining <= .65f && stableFooting,
                    $"{route}: walked to within {remaining:F2} m of the goal, reached {motor.transform.position:F2}, " +
                    $"footing {(floor ? floor.name : "none")}, stable after stop {stableFooting}, motor grounded {motor.Grounded}");
            }
            finally
            {
                motor.InputDriver = previousDriver;
                motor.externallyDriven = externallyDriven;
                motor.InputSuspended = suspended;
            }
        }

        static void Materials(CastleGenerator map)
        {
            var renderers = map.BlenderCastle.GetComponentsInChildren<MeshRenderer>();
            int bad = renderers.Count(r => r.sharedMaterials.Any(m => !m || !m.shader || !m.shader.isSupported || m.shader.name.Contains("Error")));
            int empty = map.BlenderCastle.GetComponentsInChildren<MeshFilter>().Count(f => !f.sharedMesh || f.sharedMesh.vertexCount == 0);
            Soft(renderers.Length > 2000 && bad == 0 && empty == 0, $"Rendered materials: {renderers.Length} renderers, {bad} bad materials, {empty} empty meshes");
        }

        static void BoatClearance(CastleGenerator map)
        {
            var hull = map.BlenderCastle.GetComponentsInChildren<MeshCollider>()
                .FirstOrDefault(c => c.name.StartsWith("Ship hull", StringComparison.Ordinal));
            var ridges = map.GetComponentsInChildren<MeshFilter>().FirstOrDefault(m => m.name == "Offshore ice field");
            bool present = hull && ridges && ridges.sharedMesh && ridges.sharedMesh.vertexCount > 0;
            Soft(present, "Imported boat and offshore ice field both render");
            if (!present) return;

            var footprint = hull.bounds;
            float left = footprint.min.x, right = footprint.max.x, near = footprint.min.z, far = footprint.max.z;
            var mesh = ridges.sharedMesh;
            var vertices = mesh.vertices;
            var indices = mesh.triangles;
            int overlaps = 0;
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = ridges.transform.TransformPoint(vertices[indices[i]]);
                var b = ridges.transform.TransformPoint(vertices[indices[i + 1]]);
                var c = ridges.transform.TransformPoint(vertices[indices[i + 2]]);
                if (Mathf.Min(a.x, b.x, c.x) < right && Mathf.Max(a.x, b.x, c.x) > left &&
                    Mathf.Min(a.z, b.z, c.z) < far && Mathf.Max(a.z, b.z, c.z) > near)
                    overlaps++;
            }
            Soft(overlaps == 0, $"Offshore iceberg triangles inside the boat's footprint ({overlaps})");
            var look = footprint.center + Vector3.up * 6;
            Shot("boat-clearance", look + new Vector3(12, 13, -36), look, 56);
        }

        static void Shot(string name, Vector3 eye, Vector3 look, float fov, bool warmCamera = false)
        {
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye)); camera.fieldOfView = fov;
            string path = Path.GetFullPath(Folder + "/" + name + ".png");
            bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                if (warmCamera)
                {
                    // The first manual render after shader import can use stale material bindings.
                    var warmTarget = RenderTexture.GetTemporary(1440, 960, 24,
                        RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
                    try
                    {
                        camera.targetTexture = warmTarget;
                        camera.Render();
                    }
                    finally
                    {
                        camera.targetTexture = null;
                        RenderTexture.ReleaseTemporary(warmTarget);
                    }
                }
                MapLiveCapture.RenderNow(camera, 1440, 960, path);
            }
            finally { ShaderUtil.allowAsyncCompilation = asyncCompilation; }
            Debug.Log("CAPTURE FILE " + path);
        }
        static void Overview(string name, bool warmCamera = false)
        {
            var map = Map(); var b = map.BlenderCastle.LocalBounds;
            var look = map.transform.TransformPoint(b.center);
            Shot(name, look + new Vector3(0, b.extents.y + b.extents.magnitude * .35f, -b.extents.magnitude * 1.05f), look, 55, warmCamera);
        }
        static void Close(string name)
        {
            var map = Map(); var top = Pieces(map).OrderByDescending(p => p.Body.position.y).First().Body.position;
            var b = map.BlenderCastle.LocalBounds; var foot = new Vector3(top.x, map.transform.TransformPoint(b.center).y, top.z);
            Shot(name, foot + new Vector3(18, 14, -48), foot + Vector3.up * 10, 60);
        }
    }

    public sealed class NeedlefrostBlenderCheckDriver : MonoBehaviour { }
}
