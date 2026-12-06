using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Launches real lobby matches with a full population and records where every
    // participant's feet are once the round is Playing. Fails when a spawn misses the
    // structure on a map whose structure is the footing, or when spawns stack up.
    [InitializeOnLoad]
    public static partial class SpawnSpreadChecks
    {
        const string Key = "SpawnSpreadChecks";
        const int Population = 8;
        // Tidal Circuit's closest separate spawn decks are 7.6 m apart, so "about 8 m" is checked as 7.5 m.
        const float MinimumSpread = 7.5f;
        static string Report => ProjectPath.Report("SpawnSpreadChecks.report.txt");
        static int failures;
        static string context;

        // map:mode:expectation[:sand]. "structure" fails off-block spawns and tight spawns; "sand" also checks lethal sand.
        static readonly string[] Scenarios =
        {
            "mode-twin-caldera:survival:structure",
            "tidal-circuit:demo:structure:sand",
            "tidal-circuit:hill:structure",
            "mode-walled-castle:survival:structure",
        };

        // Evan, Dec 4: Tidal Circuit sand sinks you to death in every mode (Murder Mystery is shelved),
        // and the ocean kills as usual. The priority modes are VIP and team slayer (Last Team Standing).
        static readonly string[] TidalSandScenarios =
        {
            "tidal-circuit:vip:spread:sand",
            "tidal-circuit:teamtickets:spread:sand",
        };
        static readonly string[] TidalDemoSurvivalScenarios =
        {
            "tidal-circuit:demo:spread:sand",
            "tidal-circuit:survival:spread:sand",
        };
        // Q101: Gingerbread survivors must start on the houses (roofs and decks), not the street.
        static readonly string[] GingerbreadScenarios =
        {
            "mode-gingerbread-kingdom:survival:structure",
            "mode-gingerbread-kingdom:teamtickets:structure",
        };
        static readonly string[] PileupSandScenarios =
        {
            "block-spires:demo:spread:sand",
            "block-spires:survival:spread:sand",
        };
        static readonly string[] CargoPvpSandScenarios =
        {
            "castle:vip:spread:sand",
            "castle:teamtickets:spread:sand",
        };
        enum Scope { General, TidalPriority, TidalDemoSurvival, TidalFourModes, Gingerbread, PileupSand, CargoPvpSand, RagnarokPlay }
        const string TidalSand = "Sand lobes and submerged channels";

        static SpawnSpreadChecks() => EditorApplication.playModeStateChanged += OnState;

        public static void Run() => Begin(Scope.General);
        public static void RunTidalSand() => Begin(Scope.TidalPriority);
        public static void RunTidalSandDemoSurvival() => Begin(Scope.TidalDemoSurvival);
        public static void RunTidalSandFourModes() => Begin(Scope.TidalFourModes);
        public static void RunGingerbread() => Begin(Scope.Gingerbread);
        public static void RunPileupSand() => Begin(Scope.PileupSand);
        public static void RunCargoPvpSand() => Begin(Scope.CargoPvpSand);
        public static void RunRagnarokPlaySurvival() => Begin(Scope.RagnarokPlay);

        static void Begin(Scope scope)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !ValidationRunGate.TryAcquire(Key))
                throw new InvalidOperationException("The Play Mode validation editor is busy.");
            SessionState.SetInt(Key + "Scope", (int)scope);
            File.WriteAllText(Report, $"Desktop Play Mode. Normal lobby launch, population {Population}, spawn footing and spread.\n");
            SessionState.SetInt(Key + "Exit", 1);
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene(ProjectPath.Find(scope == Scope.RagnarokPlay ? "Home.unity" : "Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                failures = 0;
                context = "startup";
                Application.logMessageReceived += CaptureError;
                var driver = new GameObject("Spawn spread checks");
                Object.DontDestroyOnLoad(driver);
                driver.AddComponent<ApprovedMapMatchDriver>().StartCoroutine(RunAll());
            }
            if (state != PlayModeStateChange.EnteredEditMode) return;
            Application.logMessageReceived -= CaptureError;
            SessionState.SetBool(Key, false);
            ValidationRunGate.Release(Key);
            int code = SessionState.GetInt(Key + "Exit", 1);
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
            }
            else if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void CaptureError(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                Check(false, message + "\n" + stack);
        }

        static bool Check(bool pass, string detail)
        {
            if (!pass) failures++;
            File.AppendAllText(Report, $"{(pass ? "PASS" : "FAIL")} [{context}] {detail}\n");
            return pass;
        }

        static void Note(string detail) => File.AppendAllText(Report, $"INFO [{context}] {detail}\n");

        static IEnumerator RunAll()
        {
            Application.runInBackground = true;
            var scope = (Scope)SessionState.GetInt(Key + "Scope", (int)Scope.General);
            IEnumerable<string> scenarios = scope switch
            {
                Scope.RagnarokPlay => new[] { "mode-twin-caldera:survival:public" },
                Scope.TidalPriority => TidalSandScenarios,
                Scope.TidalDemoSurvival => TidalDemoSurvivalScenarios,
                Scope.TidalFourModes => TidalSandScenarios.Concat(TidalDemoSurvivalScenarios),
                Scope.Gingerbread => GingerbreadScenarios,
                Scope.PileupSand => PileupSandScenarios,
                Scope.CargoPvpSand => CargoPvpSandScenarios,
                _ => Scenarios,
            };
            foreach (var scenario in scenarios)
            {
                context = scenario;
                var parts = scenario.Split(':');
                var steps = new Stack<IEnumerator>();
                steps.Push(scope == Scope.RagnarokPlay ? RagnarokPlaySurvival() :
                    Match(parts[0], parts[1], parts[2] == "structure", parts.Length > 3 && parts[3] == "sand"));
                while (steps.Count > 0)
                {
                    object step;
                    try
                    {
                        var sequence = steps.Peek();
                        if (!sequence.MoveNext()) { steps.Pop(); continue; }
                        step = sequence.Current;
                    }
                    catch (Exception e)
                    {
                        Check(false, e.ToString());
                        steps.Clear();
                        break;
                    }
                    if (step is IEnumerator child) steps.Push(child);
                    else yield return step;
                }
            }
            Note($"COMPLETE failures={failures}");
            Debug.Log($"Spawn spread checks finished with {failures} failures. Detailed report: {Report}");
            SessionState.SetInt(Key + "Exit", failures == 0 ? 0 : 2);
            EditorApplication.ExitPlaymode();
        }

        static IEnumerator Match(string mapId, string modeId, bool structure, bool lethalSand)
        {
            float deadline = Time.realtimeSinceStartup + 40;
            IslandLobby lobby = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                lobby = IslandLobby.Current;
                if (lobby && lobby.Player != null && lobby.Room && lobby.Room.Catalog) break;
                yield return null;
            }
            if (!Check(lobby && lobby.Room && lobby.Room.Catalog, "Lobby match setup available")) yield break;

            var room = lobby.Room;
            var catalog = room.Catalog;
            int mapIndex = Array.FindIndex(catalog.maps, map => map.id == mapId);
            if (!Check(mapIndex >= 0, "map present in lobby catalog")) yield break;
            var map = catalog.maps[mapIndex];
            var selected = catalog.modes.FirstOrDefault(mode => mode.available && map.SupportsMode(mode.id) && mode.id == modeId);
            if (!Check(selected != null, $"{mapId} supports {modeId}")) yield break;
            int modeIndex = Array.IndexOf(catalog.modes, selected);

            room.SelectMode(modeIndex);
            deadline = Time.realtimeSinceStartup + 10;
            while (room.ModeIndex != modeIndex && Time.realtimeSinceStartup < deadline) yield return null;
            room.SelectMap(mapIndex);
            deadline = Time.realtimeSinceStartup + 10;
            while ((room.MapIndex != mapIndex || room.ModeIndex != modeIndex || !room.CanLaunch) &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            if (!Check(room.MapIndex == mapIndex && room.ModeIndex == modeIndex && room.CanLaunch,
                "selected map and mode can launch from lobby")) yield break;

            var setup = room.Setup;
            setup.population = Population;
            setup.hands = 0;
            setup.rules.countdownSeconds = 0;
            setup.rules.automaticDisasters = false;
            setup.rules.roundSeconds = 60;
            room.ConfigureSetup(setup);
            yield return null;
            spawns.Clear();
            MatchModeRuntime.SpawnChosen -= Record;
            MatchModeRuntime.SpawnChosen += Record;
            room.Launch();

            CastlePlaySession session = null;
            deadline = Time.realtimeSinceStartup + 80;
            while (Time.realtimeSinceStartup < deadline)
            {
                session = Services.Session as CastlePlaySession;
                if (session && session.Modes && session.Survivor() && Services.World?.Blocks?.Count > 0 &&
                    session.Modes.Frame?.phase == RoundPhase.Playing) break;
                yield return null;
            }
            if (!Check(session && session.Modes && session.Survivor() && Services.World?.Blocks?.Count > 0 &&
                       session.Modes.Frame?.phase == RoundPhase.Playing && MatchSetup.MapId == mapId,
                       "active Game session has the selected world and a playing round")) yield break;
            session.SetMenu(false);
            if (session.Social != null) session.Social.VoiceEnabled = false;

            // Spawn points were recorded as the mode chose them (including bots that joined late).
            // Wait until everyone is present and has one, then let the local arrival settle.
            var modes = session.Modes;
            deadline = Time.realtimeSinceStartup + 8;
            while ((Present(modes).Count < Population + 1 || Present(modes).Any(p => !spawns.ContainsKey(p.id))) &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            var arrival = session.GetComponent<PlayerSpawnArrival>();
            var player = session.Survivor();
            deadline = Time.realtimeSinceStartup + 20;
            while (player && player.Alive && ((arrival && arrival.Active) || !player.Grounded) &&
                   Time.realtimeSinceStartup < deadline) yield return null;
            Physics.SyncTransforms();

            var present = Present(modes);
            Note($"mode={modes.Rules.mode}, spawn={modes.Rules.spawn}, island={modes.Rules.island}, participants={present.Count}");
            Check(present.Count >= Population, $"{present.Count} participants present (want at least {Population})");
            var points = new List<(string name, Vector3 point)>();
            int offBlock = 0, unrecorded = 0;
            foreach (var p in present)
            {
                string settled = Footing(p.point, out _);
                if (!spawns.TryGetValue(p.id, out var spawn))
                {
                    unrecorded++;
                    Note($"{(p.bot ? "bot" : "player")} {p.name} NO MODE SPAWN (placed only by bot fill); settled={p.point:F2} on {settled}");
                    continue;
                }
                if (!spawn.block) offBlock++;
                points.Add((p.name, spawn.point));
                Note($"{(p.bot ? "bot" : "player")} {p.name} spawn={spawn.point:F2} on {spawn.surface} (spawns={spawn.count}); settled={p.point:F2} on {settled}");
            }
            float closest = float.PositiveInfinity;
            string pair = "";
            for (int a = 0; a < points.Count; a++)
            for (int b = a + 1; b < points.Count; b++)
            {
                float d = Vector3.Distance(points[a].point, points[b].point);
                if (d < closest) { closest = d; pair = points[a].name + " / " + points[b].name; }
            }
            int tight = 0;
            for (int a = 0; a < points.Count; a++)
                if (points.Where((other, b) => b != a).Any(other => Vector3.Distance(other.point, points[a].point) < MinimumSpread)) tight++;
            string summary = $"spawn-time closest pair {closest:F2} m ({pair}); {tight}/{points.Count} have a neighbour under {MinimumSpread} m; " +
                $"{offBlock}/{points.Count} spawns off Block; {unrecorded} without a mode spawn";
            if (structure)
            {
                Check(unrecorded == 0, $"every participant got a mode spawn ({unrecorded} placed only by bot fill)");
                Check(offBlock == 0, $"every spawn-time point stands on a Block collider ({offBlock} off it)");
                Check(closest >= MinimumSpread, "spawns are spread: " + summary);
            }
            else Note("information only: " + summary);
            if (lethalSand)
            {
                bool pileup = mapId == "block-spires";
                string sandName = TidalSand;
                if (pileup)
                {
                    var castle = Services.World as CastleGenerator;
                    if (!Check(castle && castle.settings.layoutPreset == BlockSpiresTwinLayout.Preset &&
                               castle.foundation && castle.foundation.TryGetComponent<MeshCollider>(out _),
                               "the live Pileup variant uses its authored Twin Island sandbanks")) yield break;
                    sandName = castle.foundation.name;
                }
                if (mapId == "castle")
                {
                    var castle = Services.World as CastleGenerator;
                    if (!Check(castle && castle.foundation, "The real Cargo match supplies its island foundation")) yield break;
                    sandName = castle.foundation.name;
                }
                int onSand = spawns.Count(s => s.Value.surface.StartsWith(sandName + " (", StringComparison.Ordinal));
                Check(onSand == 0, $"no spawn-time point is on the sand ({onSand} are)");
                if (modeId == "demo" || modeId == "survival")
                {
                    string footing = Footing(player.transform.position, out bool block);
                    Check(player.Grounded && block, $"local initial arrival is grounded on the structure: {footing}");
                }
                if (modeId == "survival")
                {
                    // Survival sends the eliminated player to spectator. Use the live local player on sand first.
                    yield return CheckSinkingSand(modes, session, Services.World, sandName, expectSpectator: true);
                    if (pileup) yield return CheckOcean(modes, session, Services.World, requireLocalRespawn: false);
                }
                else
                {
                    yield return CheckOcean(modes, session, Services.World, requireLocalRespawn: modeId == "demo");
                    yield return CheckSinkingSand(modes, session, Services.World, sandName, expectRespawn: pileup && modeId == "demo");
                }
            }
            MatchModeRuntime.SpawnChosen -= Record;
            modes.ReturnToLobby();
            deadline = Time.realtimeSinceStartup + 45;
            while (!(IslandLobby.Current && Services.Session is IslandLobby) && Time.realtimeSinceStartup < deadline)
                yield return null;
            Check(IslandLobby.Current && Services.Session is IslandLobby, "match returns through the real lobby flow");
        }

        // Latest mode spawn per actor id, with its footing judged at the moment it was chosen.
        static readonly Dictionary<string, (Vector3 point, string surface, bool block, int count)> spawns = new();
        static void Record(string id, Vector3 point)
        {
            Physics.SyncTransforms();
            string surface = Footing(point, out bool block);
            int count = spawns.TryGetValue(id, out var old) ? old.count + 1 : 1;
            spawns[id] = (point, surface, block, count);
        }

        // Someone alive to test with: the local survivor, or a bot when the survivor is waiting to respawn.
        static GameObject Subject(MatchModeRuntime modes, CastlePlaySession session, out string id, bool localOnly)
        {
            id = null;
            foreach (var frame in modes.Frame.players)
            {
                if (frame == null || !frame.alive || frame.dying || frame.role == "hand" || frame.role == "spectator") continue;
                var actor = modes.FindActor(frame.id);
                if (actor == null || !actor.Alive || !actor.Grounded || !actor.gameObject.TryGetComponent<ITeleportable>(out _)) continue;
                bool local = session.Survivor() && actor.gameObject == session.Survivor().gameObject;
                if (localOnly && !local) continue;
                if (id == null || local) { id = frame.id; if (local) break; }
            }
            return id == null ? null : modes.FindActor(id).gameObject;
        }

        static IEnumerator WaitForSubject(MatchModeRuntime modes, CastlePlaySession session, Action<GameObject, string> found,
            bool localOnly = false)
        {
            float deadline = Time.realtimeSinceStartup + 20;
            GameObject subject = null; string id = null;
            while ((subject = Subject(modes, session, out id, localOnly)) == null && Time.realtimeSinceStartup < deadline) yield return null;
            found(subject, id);
        }

        // Teleports the subject and reports how it was eliminated: seconds taken and whether it sank first.
        static IEnumerator PlaceAndWatch(MatchModeRuntime modes, GameObject subject, string id, Vector3 point, float limit,
            Action<bool, float, bool> done, string sandName = null)
        {
            bool verifySand = sandName != null;
            bool eliminated = false, sank = false, stoodOnSand = false;
            void OnEliminated(GameObject target, GameObject source) => eliminated |= target == subject;
            GameEvents.Eliminated += OnEliminated;
            float started = Time.realtimeSinceStartup;
            float gameStarted = Time.time;
            float wallLimit = verifySand ? 35 : limit;
            try
            {
                subject.GetComponent<ITeleportable>().Teleport(point, Quaternion.identity);
                while (!eliminated && Time.time < gameStarted + limit && Time.realtimeSinceStartup < started + wallLimit)
                {
                    var frame = modes.Frame.players.FirstOrDefault(p => p != null && p.id == id);
                    if (frame != null && frame.sinking) sank = true;
                    if (frame != null && !frame.alive) eliminated = true;
                    if (verifySand && !stoodOnSand && modes.FindActor(id) is { Grounded: true } actor &&
                        !actor.StandingBody && Vector3.ProjectOnPlane(actor.transform.position - point, Vector3.up).sqrMagnitude <= .25f)
                    {
                        stoodOnSand = Footing(actor.transform.position, out _).StartsWith(sandName + " (", StringComparison.Ordinal);
                        if (stoodOnSand) Note($"{id} grounded on dry sand at {actor.transform.position:F2}; actor rule {modes.RulesFor(subject).island}");
                    }
                    yield return null;
                }
            }
            finally { GameEvents.Eliminated -= OnEliminated; }
            if (verifySand)
            {
                Check(stoodOnSand, $"{id} actually stood on the target sand after placement");
                var actor = modes.FindActor(id);
                Note($"sand sample: game={Time.time - gameStarted:F2}s, phase={modes.Frame.phase}, final feet={subject.transform.position:F2}, " +
                    $"grounded={actor?.Grounded}, standing body={actor?.StandingBody}, footing={Footing(subject.transform.position, out _)}");
            }
            done(eliminated, Time.realtimeSinceStartup - started, sank);
        }

        // Ocean contact kills, as on every island map.
        static IEnumerator CheckOcean(MatchModeRuntime modes, CastlePlaySession session, IWorldQuery world,
            bool requireLocalRespawn)
        {
            int mask = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
            var bounds = world.PlayableBounds;
            Vector3 water = default; bool found = false;
            for (float x = bounds.min.x - 10; x < bounds.max.x + 10 && !found; x += 2)
            for (float z = bounds.min.z - 10; z < bounds.max.z + 10 && !found; z += 2)
            {
                var top = new Vector3(x, bounds.max.y + 20, z);
                float level = world.WaterHeight(top);
                bool deep = !Physics.Raycast(top, Vector3.down, out var hit, bounds.size.y + 80, mask, QueryTriggerInteraction.Ignore) ||
                    hit.point.y < level - 3;
                if (!deep) continue;
                water = new Vector3(x, level - 1, z); found = true;
            }
            if (!Check(found, "found open ocean at least 3 m deep")) yield break;
            GameObject subject = null; string id = null;
            yield return WaitForSubject(modes, session, (s, i) => { subject = s; id = i; }, localOnly: requireLocalRespawn);
            if (!Check(subject, "someone alive to drop into the ocean")) yield break;
            int priorSpawns = spawns.TryGetValue(id, out var prior) ? prior.count : 0;
            bool eliminated = false; float seconds = 0;
            yield return PlaceAndWatch(modes, subject, id, water, 6, (e, s, _) => { eliminated = e; seconds = s; });
            if (!Check(eliminated, $"{subject.name} in the ocean at {water:F1} is eliminated ({seconds:F2}s wall)")) yield break;

            yield return CheckGroundDeathOutcome(modes, id, priorSpawns, "ocean", requireLocalRespawn);
        }

        static IEnumerator CheckGroundDeathOutcome(MatchModeRuntime modes, string id, int priorSpawns, string hazard,
            bool requireRespawn)
        {
            // Respawn outcomes keep frame.alive set while the authoritative death transition is still running.
            float deadline = Time.realtimeSinceStartup + 25;
            while (Time.realtimeSinceStartup < deadline)
            {
                var frame = modes.Frame.players.FirstOrDefault(p => p != null && p.id == id);
                if (frame is { alive: false, role: "spectator" })
                {
                    if (requireRespawn) Check(false, $"Demo local participant must respawn after {hazard} death");
                    else Note($"{id} became a spectator under the selected mode's elimination rules");
                    yield break;
                }
                if (frame is { alive: true, dying: false } && modes.FindActor(id) is { Alive: true, Grounded: true } actor &&
                    spawns.TryGetValue(id, out var spawn) && spawn.count > priorSpawns)
                {
                    string footing = Footing(actor.transform.position, out bool block);
                    Check(spawn.block && block, $"{id} respawned and grounded on the structure after {hazard} death: {footing}");
                    yield break;
                }
                yield return null;
            }
            Check(false, $"{id} completed the mode respawn after {hazard} death");
        }

        static IEnumerator CheckSinkingSand(MatchModeRuntime modes, CastlePlaySession session, IWorldQuery world,
            string sandName, bool expectSpectator = false, bool expectRespawn = false)
        {
            Check(modes.Rules.island == IslandRule.Sink, $"{modes.Rules.mode} island rule is {modes.Rules.island} (want Sink)");
            int mask = (1 << Layers.Block) | (1 << Layers.Surface) | 1;
            var bounds = world.PlayableBounds;
            Vector3 sand = default;
            bool found = false;
            for (float x = bounds.min.x + 2; x < bounds.max.x - 2 && !found; x += 1.5f)
            for (float z = bounds.min.z + 2; z < bounds.max.z - 2 && !found; z += 1.5f)
            {
                if (!Physics.Raycast(new Vector3(x, bounds.max.y + 20, z), Vector3.down, out var hit, bounds.size.y + 60, mask, QueryTriggerInteraction.Ignore))
                    continue;
                // Require dry sand beneath and around the capsule.
                float dryClearance = MatchSetup.MapId == "castle" ? -.12f : .15f;
                if (hit.collider.name != sandName || hit.normal.y < .85f || hit.point.y < world.WaterHeight(hit.point) + dryClearance)
                    continue;
                if (Physics.CheckCapsule(hit.point + Vector3.up * .45f, hit.point + Vector3.up * 1.7f, .35f, mask, QueryTriggerInteraction.Ignore))
                    continue;
                bool DrySandAt(Vector3 offset) =>
                    Physics.Raycast(hit.point + offset + Vector3.up, Vector3.down, out var edge, 2, mask, QueryTriggerInteraction.Ignore) &&
                    edge.collider == hit.collider && edge.point.y >= world.WaterHeight(edge.point) + dryClearance;
                if (!DrySandAt(Vector3.right * .5f) || !DrySandAt(Vector3.left * .5f) ||
                    !DrySandAt(Vector3.forward * .5f) || !DrySandAt(Vector3.back * .5f))
                    continue;
                sand = hit.point; found = true;
            }
            if (!Check(found, "found a clear sand support surrounded by the same foundation")) yield break;
            GameObject subject = null; string id = null;
            yield return WaitForSubject(modes, session, (s, i) => { subject = s; id = i; }, localOnly: expectSpectator || expectRespawn);
            if (!Check(subject, expectSpectator ? "live local survivor ready for sand" : "someone alive to stand on the sand")) yield break;
            int priorSpawns = spawns.TryGetValue(id, out var prior) ? prior.count : 0;
            float grace = modes.Rules.sinkGraceSeconds;
            bool eliminated = false, sank = false; float seconds = 0;
            yield return PlaceAndWatch(modes, subject, id, sand + Vector3.up * .1f, grace + 8,
                (e, s, k) => { eliminated = e; seconds = s; sank = k; }, sandName);
            Check(sank, $"{subject.name} on the sand at {sand:F2} starts sinking");
            Check(eliminated, $"{subject.name} sinks to elimination ({seconds:F2}s wall, grace {grace:F1}s)");
            if (expectSpectator && eliminated)
            {
                bool BecameSpectator() => modes.Frame.players.Any(p => p is { alive: false, role: "spectator" } && p.id == id);
                float deadline = Time.realtimeSinceStartup + 10;
                while (!BecameSpectator() && Time.realtimeSinceStartup < deadline) yield return null;
                Check(BecameSpectator() && (!spawns.TryGetValue(id, out var after) || after.count == priorSpawns),
                    "Survival sand elimination puts the local player in spectator without a respawn");
            }
            else if (expectRespawn && eliminated)
                yield return CheckGroundDeathOutcome(modes, id, priorSpawns, "sand", requireRespawn: true);
        }
        static List<(string id, string name, bool bot, Vector3 point)> Present(MatchModeRuntime modes)
        {
            var list = new List<(string, string, bool, Vector3)>();
            foreach (var frame in modes.Frame.players)
            {
                if (frame == null || !frame.alive || frame.role == "hand" || frame.role == "spectator") continue;
                var actor = modes.FindActor(frame.id);
                if (actor == null) continue;
                list.Add((frame.id, frame.name, actor.IsBot, actor.transform.position));
            }
            return list;
        }

        static string Footing(Vector3 feet, out bool block)
        {
            block = false;
            // Surface-layer survivor contact proxies are skipped so the ray reaches what is really underneath.
            int mask = (1 << Layers.Block) | 1;
            if (!Physics.Raycast(feet + Vector3.up * .3f, Vector3.down, out var hit, 1.3f, mask, QueryTriggerInteraction.Ignore))
                return "nothing within 1 m";
            var owner = hit.collider.attachedRigidbody;
            block = hit.collider.gameObject.layer == Layers.Block || owner && owner.gameObject.layer == Layers.Block;
            return $"{hit.collider.name} ({LayerMask.LayerToName(hit.collider.gameObject.layer)}, y={hit.point.y:F2})";
        }
    }
}
