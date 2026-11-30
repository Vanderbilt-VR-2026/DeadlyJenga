using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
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
        static string Report => Folder + "/needlefrost-blender.txt";

        static NeedlefrostBlenderChecks() { EditorApplication.playModeStateChanged += State; }

        public static void Run() => StartFixture(standOnly: false);

        public static void RunStand() => StartFixture(standOnly: true);

        public static void RunUpperBearing() => StartFixture(standOnly: false, upperBearing: true);

        public static void RunMoonlitArt() => StartFixture(standOnly: false, artOnly: true);

        static void StartFixture(bool standOnly, bool upperBearing = false, bool artOnly = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Start in Edit Mode");
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Report, "Needlefrost Keep (provisional Blender full-map import) normal match flow: Lobby.unity -> match settings -> Game.unity round\n");
            SessionState.SetBool(Key, true);
            SessionState.SetBool(Key + "StandOnly", standOnly);
            SessionState.SetBool(Key + "UpperBearing", upperBearing);
            SessionState.SetBool(Key + "MoonlitArt", artOnly);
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
            Application.runInBackground = true; AudioListener.volume = 0;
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
            var setup = room.Setup; setup.population = 1; setup.hands = 0;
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
            camera = new GameObject("Needlefrost check camera").AddComponent<Camera>();
            camera.enabled = false; camera.farClipPlane = 1500; camera.nearClipPlane = .05f;

            if (SessionState.GetBool(Key + "MoonlitArt", false))
            {
                for (until = Time.realtimeSinceStartup + 120; !castle.Settled && Time.realtimeSinceStartup < until;)
                    yield return null;
                Check(castle.Settled, "The imported joints finished calibrating");
                yield return Wait(20);
                Materials(map);
                var finishes = castle.GetComponentsInChildren<MeshRenderer>().SelectMany(r => r.sharedMaterials)
                    .Where(m => m && m.HasProperty("_SurfaceFinish")).Distinct().ToArray();
                Soft(finishes.Select(m => m.GetFloat("_SurfaceFinish")).Where(value => value > 0).Distinct().Count() == 13,
                    "The rendered import uses all thirteen Moonlit Sapphire finishes");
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
            var player = session.Player;
            Vector3 spawned = player.transform.position;
            bool spawnOnFloor = OnFloor(spawned, out var spawnFloor);
            Soft(AliveNow(player) && spawned.y > water + .2f && spawnOnFloor, $"Survivor spawns alive on a floor ({spawned} on {spawnFloor})");
            Begin(); yield return FallAndRespawn(session, map, water); Timed("elimination and respawn");
            if (session.Player is CastleSurvivor motor)
            {
                yield return Walk(castle, motor, "west shelf stair", new Vector3(-24.6f, 3.85f, -39.3f), new Vector3(-24.6f, 8, -25.8f));
                yield return Walk(castle, motor, "low ravine crossing", new Vector3(6.2f, 2.7f, -36), new Vector3(17.8f, 2.6f, -36));
            }
            else Soft(false, "A survivor motor is available for traversal");

            // Measure the earthquake from the standing structure through the actual round command.
            var tallest = Pieces(map).OrderByDescending(p => p.Shapes.Max(shape => shape.bounds.max.y)).First().Body;
            float topY = tallest.position.y;
            var before = map.Blocks.Select(b => b ? b.position : Vector3.zero).ToArray();
            int jointsBefore = map.GetComponentsInChildren<FixedJoint>().Length;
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
            Line($"COLLAPSE fell>1m={fell} of {before.Length} jointsBroken={broken} of {jointsBefore} tallestTop={tallest.name} drop={drop:F2}m");
            Overview("04-collapse-overview"); Close("05-collapse-close");
            Soft(fell >= 20 && broken >= 20, "Gameplay forces collapse the castle (20+ bodies fall over 1 m, 20+ joints break)");
            Soft(drop > 1, $"The tallest piece comes down (drop {drop:F2} m)");
            Soft(session.Modes.Frame.phase == RoundPhase.Playing, $"The round is still Playing after the collapse ({session.Modes.Frame.phase})");
            Check(errors == 0, "No runtime errors during the lobby-to-match run");
            Line("Desktop editor only; two-player and Quest not verified.");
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
            var player = session.Player;
            bool died = false;
            void OnDeath(GameObject who, GameObject source) { if (who == player.gameObject) died = true; }
            GameEvents.Eliminated += OnDeath;
            try
            {
                var b = map.BlenderCastle.LocalBounds;
                var drop = map.transform.TransformPoint(new Vector3(b.max.x + 30, map.oceanKillHeight - 2, b.center.z));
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
                float remaining = Vector3.Distance(motor.transform.position, worldGoal);
                bool onIce = OnFloor(motor.transform.position, out var floor);
                Soft(motor.Alive && motor.Grounded && remaining <= .65f && onIce,
                    $"{route}: walked to within {remaining:F2} m of the goal, footing {floor}, grounded {motor.Grounded}");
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
