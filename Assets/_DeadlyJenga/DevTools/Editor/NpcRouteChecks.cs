using System;
using System.Globalization;
using System.IO;
using System.Linq;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class NpcRouteChecks
    {
        const string Pending = "NpcRouteChecks.Pending";
        const string Evidence = "NpcRouteChecks.Evidence";
        const string PlanKey = "NpcRouteChecks.Plan";
        const string IndexKey = "NpcRouteChecks.Index";
        const string FailureKey = "NpcRouteChecks.Failures";
        const string UnresolvedKey = "NpcRouteChecks.Unresolved";
        const string FinishedKey = "NpcRouteChecks.FinishedCase";
        const float StableSeconds = .2f;
        static string Report => NpcFixtureEvidence.Output(Evidence, "NpcRoutes.txt");
        static string Inventory => NpcFixtureEvidence.Output(Evidence, "NpcRouteInventory.txt");

        [Serializable]
        sealed class Plan
        {
            public Route[] routes;
        }

        [Serializable]
        sealed class Route
        {
            public string id, mapId, evidence, mapRelativeTo, modeId;
            public bool directClimb, isolateTravel, seedAtSpawn, directedDrop, retainOrdinarySpawn, verifyPowerupGrip;
            public bool flagCarrier = false;
            public int seed, mapSeed, spawnSerial;
            public Vector3[] walkWitness;
            public Waypoint start;
            public Waypoint[] legs;
        }

        [Serializable]
        sealed class Waypoint
        {
            public string region, supportPathSuffix, supportNameEnding, supportAncestorPrefix;
            [NonSerialized] public Collider resolvedSupport;
            public bool useHill, exactSupport;
            public Vector3 feet;
            public float radius, verticalTolerance, seconds;
        }

        static Route current;
        static CastleBotBrain bot;
        static IBotObjectives previousObjectives;
        static DirectClimbInput directInput;

        sealed class DirectClimbInput : ICastleSurvivorDriver
        {
            public Waypoint Target;

            public CastleBotCommand ReadCommand(CastleSurvivor motor, float dt)
            {
                if (Target == null || OnSupport(bot, Target)) return default;
                var delta = Target.feet - motor.transform.position;
                Vector3 direction = Vector3.ProjectOnPlane(delta, Vector3.up).normalized;
                bool climbing = motor.Climbing || delta.y > .2f;
                return new CastleBotCommand { look = direction, move = direction, climbHeld = climbing };
            }
        }
        static int legIndex, lastFrame, initialRespawns;
        static float started, stableSince, nextTrace, nextWalkWitnessSample;
        static double wallStarted;
        static bool placed;
        static bool observedDrop;
        static int jumpsAtRelease;

        static NpcRouteChecks()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Pending, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    current = CurrentRoute();
                    bot = null;
                    directInput = null;
                    previousObjectives = null;
                    placed = false;
                    nextWalkWitnessSample = 0;
                    legIndex = -1;
                    lastFrame = -1;
                    wallStarted = EditorApplication.timeSinceStartup;
                    EditorApplication.update += Tick;
                }
                else if (state == PlayModeStateChange.EnteredEditMode)
                {
                    EditorApplication.update -= Tick;
                    if (!SessionState.GetBool(FinishedKey, false))
                    {
                        File.AppendAllText(Report, "FAIL Play Mode stopped before the current case finished.\n");
                        SessionState.SetBool(Pending, false);
                        EditorApplication.delayCall += () => CompleteBatch(1);
                        return;
                    }
                    int next = SessionState.GetInt(IndexKey, 0) + 1;
                    if (next < LoadPlan().routes.Length)
                    {
                        SessionState.SetInt(IndexKey, next);
                        EditorApplication.delayCall += OpenGame;
                    }
                    else
                    {
                        SessionState.SetBool(Pending, false);
                        int failures = SessionState.GetInt(FailureKey, 0);
                        int unresolved = SessionState.GetInt(UnresolvedKey, 0);
                        File.AppendAllText(Report, $"\nCases={next}, failures={failures}, unresolved={unresolved}. Review trace and independent route inventory before making broader traversal claims.\n");
                        EditorApplication.delayCall += () => CompleteBatch(failures == 0 && unresolved == 0 ? 0 : 1);
                    }
                }
            };
        }

        public static void RunInventoryBatch()
        {
            RequireIdleBatch();
            NpcFixtureEvidence.Begin(Evidence, "NpcRouteInventory");
            WriteInventory(Array.Empty<Route>());
            CompleteBatch(0);
        }

        public static void RunPlanBatch()
        {
            RequireIdleBatch();
            string[] args = Environment.GetCommandLineArgs();
            int option = Array.IndexOf(args, "-npcRoutePlan");
            if (option == args.Length - 1) throw new ArgumentException("-npcRoutePlan requires a JSON file path.");
            string path = option >= 0 ? args[option + 1] : ProjectPath.Report("NpcRoutePlan.json");
            RunPlan(File.ReadAllText(path));
        }

        public static void RunKnownRoutesBatch()
        {
            RequireIdleBatch();
            const string tiki = "mode-tiki-resort";
            const string lookoutEvidence = "TikiRuntimeChecks.Walkable samples support and standing clearance on both named ramps and the skybridge. Positions come from TikiResortMap's authored layout.";
            const string pierEvidence = "TikiRuntimeChecks capsule-casts the pier. Mode_tiki-resort prefab has flush pier deck and landing colliders centered at z=-22.1 and z=-34.2.";

            var westRamp = Landmark("Lower west ramp", "Lookout ramp", -16.75f, .104f, 2, 15);
            var westLookout = Landmark("West lookout deck", "lookout floor", -17.35f, 3.42f, 13.2f, 16);
            var bridge = Landmark("Skybridge center", "Skybridge", 0, 3.42f, 13.2f, 18);
            var eastLookout = Landmark("East lookout deck", "lookout floor", 17.35f, 3.42f, 13.2f, 18);
            var eastRamp = Landmark("Lower east ramp", "Lookout ramp", 16.75f, .104f, 2, 17);
            var pier = Landmark("Inland pier deck", "Pier continuous walking deck", 0, 0, -13, 20);
            var landing = Landmark("Waterfront landing", "Pier landing", 0, 0, -34.4f, 25);
            var plan = new Plan
            {
                routes = new[]
                {
                    new Route { id = "tiki-lookouts-west-to-east", mapId = tiki, mapRelativeTo = "Collision",
                        evidence = lookoutEvidence, seed = 20261202, start = westRamp,
                        legs = new[] { westLookout, bridge, eastLookout, eastRamp } },
                    new Route { id = "tiki-lookouts-east-to-west", mapId = tiki, mapRelativeTo = "Collision",
                        evidence = lookoutEvidence, seed = 20261203, start = eastRamp,
                        legs = new[] { eastLookout, bridge, westLookout, westRamp } },
                    new Route { id = "tiki-pier-out-and-back", mapId = tiki, mapRelativeTo = "Collision",
                        evidence = pierEvidence, seed = 20261204, start = pier,
                        legs = new[] { landing, pier } }
                }
            };
            RunPlan(JsonUtility.ToJson(plan));
        }

        public static void RunTidalBoardwalkBatch()
        {
            RequireIdleBatch();
            var route = new Route
            {
                id = "tidal-west-boardwalk",
                mapId = "tidal-circuit",
                seed = 20261205,
                evidence = "TidalCircuitChecks.FollowRoute drives the actual survivor motor through these points. TidalCircuitMap.Layout authors the supporting members at the same positions.",
                start = Landmark("Near west island", "Near west island", -23.7f, 1.25f, -22, 6),
                legs = new[]
                {
                    Landmark("Near west turn", "Near west turn", -15.9f, 1.4f, -22, 16),
                    Landmark("Near center west", "Near center west", -7.3f, 1.65f, -20, 17),
                    Landmark("Near center", "Near center", .5f, 1.46f, -18.4f, 16),
                    Landmark("Near center east", "Near center east", 8, 1.3f, -19.5f, 16)
                }
            };
            RunPlan(JsonUtility.ToJson(new Plan { routes = new[] { route } }));
        }

        public static void RunCrownUpperTraversalBatch()
        {
            RequireIdleBatch();
            const string authored = "ModeMapLayout builds a course 18 X bridge and alternating 6×2×2 keep courses. Each intended contact is checked for the named authored course, floor clearance and ground support before the actors move.";
            var bridge = Course("East bridge at the upper keep", 18, 3.35f, 38, 0, 8);
            var first = Course("East tread", 19, 2, 40, 0, 15);
            var nextLaunch = Course("Exposed edge of the east tread", 19, 1.26f, 40, .6f, 8);
            var rotated = Course("North tread of the next rotated course", 20, .65f, 42, 1.4f, 15);
            RunPlan(JsonUtility.ToJson(new Plan { routes = new[]
            {
                new Route { id = "crown-motor-bridge-to-first-tread", mapId = "mode-koth", modeId = "hill",
                    evidence = authored, seed = 20261210, start = bridge, legs = new[] { first },
                    directClimb = true, isolateTravel = true },
                new Route { id = "crown-motor-rotated-tread", mapId = "mode-koth", modeId = "hill",
                    evidence = authored, seed = 20261211, start = nextLaunch, legs = new[] { rotated },
                    directClimb = true, isolateTravel = true },
                new Route { id = "crown-planner-two-upper-links", mapId = "mode-koth", modeId = "hill",
                    evidence = authored, seed = 20261210, start = bridge, legs = new[] { first, rotated },
                    isolateTravel = true }
            } }));
        }

        static Waypoint Course(string name, int course, float x, float y, float z, float seconds) =>
            new Waypoint { region = name, supportAncestorPrefix = $"Keep_Course{course:00}_",
                feet = new Vector3(x, y, z), radius = .42f, verticalTolerance = .28f, seconds = seconds };

        public static void RunCrownSummitJourneyBatch()
        {
            RequireIdleBatch();
            var summit = Course("Crown Summit hill", 31, 0, 64, 0, 75);
            summit.useHill = true;
            RunPlan(JsonUtility.ToJson(new Plan { routes = new[]
            {
                new Route { id = "crown-single-summit-journey", mapId = "mode-koth", modeId = "hill",
                    evidence = "The real Hill frame chooses the summit. The original bot receives only that destination from the checked course 18 bridge.",
                    seed = 20261210, start = Course("East bridge at the upper keep", 18, 3.35f, 38, 0, 8),
                    legs = new[] { summit }, isolateTravel = true }
            } }));
        }

        public static void RunCrownDirectedDropBatch()
        {
            RequireIdleBatch();
            RunPlan(JsonUtility.ToJson(new Plan { routes = new[]
            {
                new Route { id = "crown-north-bridge-directed-drop", mapId = "mode-koth", modeId = "hill",
                    seed = 20261212, seedAtSpawn = true, directedDrop = true, isolateTravel = true,
                    evidence = "ModeMapLayout places an upper X bridge and a lower north-to-center Z bridge. Test the downward connection only.",
                    start = Course("Upper north bridge lip", 18, -2.8f, 38, -10.1f, 8),
                    legs = new[] { Course("Lower north-to-center bridge", 13, .7f, 28, -5.5f, 12) } }
            } }));
        }

        public static void RunStormCathedralRefugeRoutesBatch()
        {
            RequireIdleBatch();
            const string evidence = "The live wave trace issues the same eastern high refuge from this western tower. Demo keeps the same catalog terrain and normal motor while excluding automatic Survival disasters.";
            RunPlan(JsonUtility.ToJson(new Plan { routes = new[]
            {
                new Route { id = "storm-cathedral-single-refuge", mapId = "mode-survival", modeId = "demo",
                    seed = 20261202, seedAtSpawn = true, isolateTravel = true, evidence = evidence,
                    start = StormLanding("Western tower top", "Wall_Course19_Block094", -16.21f, 40, 4.86f, 8),
                    legs = new[] { StormLanding("Eastern high refuge", "Wall_Course19_Block287", 6.992f, 40, -13.061f, 55) } },
                new Route { id = "storm-cathedral-known-approach-refuge", mapId = "mode-survival", modeId = "demo",
                    seed = 20261202, seedAtSpawn = true, isolateTravel = true, evidence = evidence,
                    start = StormLanding("Western tower top", "Wall_Course19_Block094", -16.21f, 40, 4.86f, 8),
                    legs = new[] { StormLanding("Eastern edge of the western tower", "Wall_Course19_Block095", -12.27f, 40, 2.77f, 12),
                        StormLanding("Next tower after the observed drop", "Wall_Course15_Block055", -13.002f, 32, -2.603f, 12),
                        StormLanding("Eastern high refuge", "Wall_Course19_Block287", 6.992f, 40, -13.061f, 55) } }
            } }));
        }

        public static void RunStormCathedralMiddleTransfersBatch()
        {
            RequireIdleBatch();
            const string evidence = "Storm Cathedral raster nodes 400, 413, 414 and 348 resolve the physically distinct tower surfaces. Their nearby walk links supply no claim of a climb or drop. Demo isolates the normal motor.";
            var start = StormLanding("West middle tower edge", "Wall_Course15_Block055", -12.5f, 32, -4.1667f, 8);
            var shallow = StormLanding("Central tower upper lip", "Wall_Course13_Block178", -7.5f, 28, -4.1667f, 15);
            var deep = StormLanding("Central tower lower lip", "Wall_Course11_Block174", -7.5f, 24, -4.1667f, 15);
            var upper = StormLanding("Central tower next upper step", "Wall_Course15_Block182", -7.5f, 32, -5.8333f, 20);
            RunPlan(JsonUtility.ToJson(new Plan { routes = new[]
            {
                new Route { id = "storm-middle-shallow-transfer", mapId = "mode-survival", modeId = "demo",
                    seed = 20261202, seedAtSpawn = true, isolateTravel = true, evidence = evidence, start = start, legs = new[] { shallow } },
                new Route { id = "storm-middle-deep-transfer", mapId = "mode-survival", modeId = "demo",
                    seed = 20261202, seedAtSpawn = true, isolateTravel = true, evidence = evidence, start = start, legs = new[] { deep } },
                new Route { id = "storm-middle-climb-transfer", mapId = "mode-survival", modeId = "demo",
                    seed = 20261202, seedAtSpawn = true, isolateTravel = true, evidence = evidence, start = shallow, legs = new[] { upper } }
            } }));
        }

        public static void RunStormCathedralUpperTransfersBatch()
        {
            RequireIdleBatch();
            const string evidence = "The long single route reaches the central below-crest shelf. The exact earlier staged route had already reached the eastern shelf and the search had found the next native descent. Test those links independently with the normal motor.";
            var west = StormLanding("Central tower west shelf", "Wall_Course15_Block182", -6.27f, 32, -5.67f, 8);
            var east = StormLanding("Central tower east shelf", "Wall_Course15_Block183", -3.078f, 32, -4.957f, 15);
            var edge = StormLanding("Central tower east lip", "Wall_Course15_Block183", -2.27f, 32, -5.01f, 8);
            var lower = StormLanding("Third tower west top", "Wall_Course11_Block310", 3.74f, 24, -7.22f, 15);
            RunPlan(JsonUtility.ToJson(new Plan { routes = new[]
            {
                new Route { id = "storm-central-upper-crossing", mapId = "mode-survival", modeId = "demo",
                    seed = 20261202, seedAtSpawn = true, isolateTravel = true, evidence = evidence, start = west, legs = new[] { east } },
                new Route { id = "storm-central-east-drop", mapId = "mode-survival", modeId = "demo",
                    seed = 20261202, seedAtSpawn = true, isolateTravel = true, evidence = evidence, start = edge, legs = new[] { lower } }
            } }));
        }

        static Waypoint StormLanding(string region, string owner, float x, float y, float z, float seconds)
            => new Waypoint { region = region, supportAncestorPrefix = owner, exactSupport = true,
                feet = new Vector3(x, y, z), radius = .42f, verticalTolerance = .18f, seconds = seconds };

        public static void RunBreakwaterPinnedRiserBatch()
        {
            RequireIdleBatch();
            var start = Landmark("Registered street entrance", "Flat sand foundation", -1, 0, -26, 8);
            var goal = Landmark("Original independently sampled street destination", "Flat sand foundation", 1.5417f, 0, 4.375f, 24.245f);
            start.exactSupport = goal.exactSupport = true;
            start.radius = goal.radius = .216f;
            start.verticalTolerance = goal.verticalTolerance = .075f;
            RunPlan(JsonUtility.ToJson(new Plan { routes = new[]
            {
                new Route { id = "breakwater-original-riser-route", mapId = "breakwater-village", seed = 20261203, seedAtSpawn = true,
                    start = start, legs = new[] { goal }, evidence = "Previously observed middle route from the registered entrance to independent support sample 364." }
            } }));
        }

        public static void RunCargoRoofRouteBatch()
        {
            RequireIdleBatch();
            const string support = "Candy Physics Block(Clone) [survivor surface]";
            var start = Landmark("Original local roof origin", support, 4.449f, 59.899f, 4.468f, 8);
            var goal = Landmark("Cargo roof outer block, sample 857", support, 6.435f, 59.903f, 2.145f, 9);
            start.exactSupport = goal.exactSupport = true;
            start.radius = goal.radius = .216f;
            start.verticalTolerance = goal.verticalTolerance = .075f;
            RunPlan(JsonUtility.ToJson(new Plan { routes = new[] {
                new Route { id = "cargo-roof-outer-block-857", mapId = "castle", modeId = "demo",
                    mapSeed = 20261202, seed = 20261207, spawnSerial = 5, seedAtSpawn = true, start = start, legs = new[] { goal },
                    walkWitness = new[] { new Vector3(5.005f, 59.8987f, 5.005f),
                        new Vector3(5.005f, 59.9015f, 3.575f), new Vector3(6.435f, 59.902f, 3.575f) },
                    evidence = "Ordinary Demo far miss at 53f88594. Independent directed links 1004>909>924>857 are probed on the live roof; only sample 857 is assigned to the bot." }
            } }));
        }

        public static void RunFossilWestApronBatch()
        {
            RequireIdleBatch();
            var start = new Waypoint
            {
                region = "Stego hind-foot apron deck", supportAncestorPrefix = "A2 • Stego hind-foot apron deck ",
                feet = new Vector3(-7.2f, 1.55f, -15.64492f), radius = .216f, verticalTolerance = .075f,
                exactSupport = true, seconds = 8
            };
            var goal = new Waypoint
            {
                region = "Tail cross-span deck", supportAncestorPrefix = "B2 • Tail cross-span deck ",
                feet = new Vector3(-12.52f, 5.3f, -9.18877f), radius = .216f, verticalTolerance = .075f,
                exactSupport = true, seconds = 40
            };
            RunPlan(JsonUtility.ToJson(new Plan { routes = new[] {
                new Route { id = "fossil-west-apron-tail-cross-span", mapId = "fossil-basin", seed = 20261202,
                    seedAtSpawn = true, start = start, legs = new[] { goal },
                    evidence = "FossilBasinFaceoff authors both deck centers. FossilBasinMap.BuildFaceoff constructs their West apron to tail cross-span flight." }
            } }));
        }

        public static void RunPowerupOrdinaryLedgeBatch()
        {
            RequireIdleBatch();
            const string ledge = "Tower ledge 5";
            RunPlan(JsonUtility.ToJson(new Plan { routes = new[] {
                new Route {
                    id = "powerup-normal-spawn-ledge", mapId = "mode-powerup-test", seed = 20261202,
                    seedAtSpawn = true, retainOrdinarySpawn = true,
                    start = PowerupPoint("ordinary spawning corner", ledge, 2.590f, 15.175f, 2.590f),
                    legs = new[] {
                        PowerupPoint("south ledge sample", ledge, 1.4167f, 15.175f, -1.4167f),
                        PowerupPoint("west ledge sample", ledge, -1.4167f, 15.175f, -1.4167f),
                        PowerupPoint("north ledge sample", ledge, -1.4167f, 15.175f, 1.4167f)
                    },
                    evidence = "The ordinary population spawned onto Tower ledge 5 in two prior live runs. The three destinations are from the independent collision survey."
                }
            } }));
        }

        public static void RunPowerupIslandGripBatch()
        {
            RequireIdleBatch();
            RunPlan(JsonUtility.ToJson(new Plan { routes = new[] { false, true }.Select(direct => new Route
            {
                id = direct ? "powerup-island-grip-direct-motor" : "powerup-island-grip-ordinary-bot",
                mapId = "mode-powerup-test", seed = 20261202, seedAtSpawn = true,
                verifyPowerupGrip = true, directClimb = direct,
                start = PowerupPoint("ground inside the tower grip distance", "Fixed island ground", 0, 0, -2.34f),
                legs = new[] { PowerupPoint("first body-backed tower ledge", "Tower ledge 1", 0, 3.175f, -2.26f) },
                evidence = "The authored tower reaches the island floor. A separate independent grip ray and exact clear starting/landing capsule checks qualify this short approach."
            }).ToArray() }));
        }

        static Waypoint PowerupPoint(string region, string support, float x, float y, float z) => new Waypoint
        {
            region = region, supportAncestorPrefix = support, feet = new Vector3(x, y, z),
            radius = .216f, verticalTolerance = .075f, exactSupport = true, seconds = 12
        };

        static string ModeFor(Route route) => string.IsNullOrWhiteSpace(route.modeId) ? "demo" : route.modeId;

        static Waypoint Landmark(string name, string supportNameEnding, float x, float y, float z, float seconds) =>
            new Waypoint { region = name, supportNameEnding = supportNameEnding, feet = new Vector3(x, y, z),
                radius = .8f, verticalTolerance = .3f, seconds = seconds };

        static void RunPlan(string json)
        {
            var plan = JsonUtility.FromJson<Plan>(json);
            Validate(plan);
            NpcFixtureEvidence.Begin(Evidence, "NpcRoutes");
            WriteInventory(plan.routes);
            File.WriteAllText(Report, "Desktop solo actual lobby catalog scene and real survivor bot movement. One initial placement per case; subsequent legs are continuous.\n");
            File.WriteAllText(NpcFixtureEvidence.Output(Evidence, "NpcRoutePlanUsed.json"), json);
            SessionState.SetString(PlanKey, json);
            SessionState.SetInt(IndexKey, 0);
            SessionState.SetInt(FailureKey, 0);
            SessionState.SetInt(UnresolvedKey, 0);
            SessionState.SetBool(Pending, true);
            OpenGame();
        }

        static void RequireIdleBatch()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Use an idle batch editor.");
        }

        static IslandLobbyCatalog Catalog()
        {
            var catalog = IslandLobbyCatalog.Runtime(Resources.Load<IslandLobbyCatalog>("IslandLobby/Catalog"));
            if (!catalog) throw new InvalidOperationException("Lobby map catalog missing.");
            return catalog;
        }

        static void WriteInventory(Route[] routes)
        {
            using var writer = File.CreateText(Inventory);
            var catalog = Catalog();
            writer.WriteLine("Runtime lobby map catalog. Planned route counts measure only supplied cases. Zero means untested.");
            var available = catalog.modes.Where(mode => mode != null && mode.available).Select(mode => mode.id).ToArray();
            foreach (var map in catalog.maps.Where(map => map != null))
            {
                int planned = routes.Count(route => route.mapId == map.id);
                writer.WriteLine($"{map.id}\t{map.title}\t{map.scenePath}\t{AssetDatabase.GetAssetPath(map.mapPrefab)}\t{string.Join(",", available.Where(map.SupportsMode))}\tplanned={planned}");
            }
        }

        static void Validate(Plan plan)
        {
            if (plan?.routes == null || plan.routes.Length == 0)
                throw new ArgumentException("Provide at least one independently specified route.");
            var catalog = Catalog();
            foreach (var route in plan.routes)
            {
                if (route == null || string.IsNullOrWhiteSpace(route.id) || string.IsNullOrWhiteSpace(route.evidence) ||
                    route.legs == null || route.legs.Length == 0)
                    throw new ArgumentException("Every case needs an ID, independent geometry or player evidence, and at least one leg.");
                var map = catalog.maps.FirstOrDefault(entry => entry != null && entry.id == route.mapId);
                if (map == null || !map.SupportsMode(ModeFor(route)))
                    throw new ArgumentException($"Route {route.id} needs a catalog map that supports {ModeFor(route)}.");
                if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneFor(map)))
                    throw new ArgumentException($"Route {route.id} cannot load the catalog scene for {route.mapId}.");
                if (route.flagCarrier)
                    throw new ArgumentException($"Route {route.id} requests flag carrying. This Demo fixture uses normal match rules; exercise actual flag possession in a CTF fixture.");
                if (route.directedDrop && (route.directClimb || route.legs.Length != 1))
                    throw new ArgumentException($"Route {route.id} needs a single drop under the ordinary bot driver.");
                ValidateWaypoint(route.id, route.start);
                Waypoint previous = route.start;
                foreach (var goal in route.legs)
                {
                    ValidateWaypoint(route.id, goal);
                    Vector3 separation = goal.feet - previous.feet;
                    var horizontal = new Vector2(separation.x, separation.z);
                    if (horizontal.magnitude <= previous.radius + goal.radius &&
                        Mathf.Abs(separation.y) <= previous.verticalTolerance + goal.verticalTolerance)
                        throw new ArgumentException($"Route {route.id} has overlapping consecutive arrival volumes.");
                    previous = goal;
                }
            }
            if (plan.routes.Select(route => route.id).Distinct().Count() != plan.routes.Length)
                throw new ArgumentException("Route IDs must be unique.");
        }

        static void ValidateWaypoint(string route, Waypoint waypoint)
        {
            if (waypoint == null || string.IsNullOrWhiteSpace(waypoint.region) ||
                (string.IsNullOrWhiteSpace(waypoint.supportPathSuffix) && string.IsNullOrWhiteSpace(waypoint.supportNameEnding) &&
                    string.IsNullOrWhiteSpace(waypoint.supportAncestorPrefix)) ||
                !float.IsFinite(waypoint.feet.x) || !float.IsFinite(waypoint.feet.y) || !float.IsFinite(waypoint.feet.z) ||
                !(waypoint.radius > 0 && waypoint.verticalTolerance > 0 && waypoint.seconds > StableSeconds && waypoint.seconds <= 120))
                throw new ArgumentException($"Route {route} has an invalid waypoint. Provide a named region, support collider path or name ending, feet position, positive tolerances, and a deadline up to 120 seconds.");
        }

        static Plan LoadPlan() => JsonUtility.FromJson<Plan>(SessionState.GetString(PlanKey, ""));
        static Route CurrentRoute() => LoadPlan().routes[SessionState.GetInt(IndexKey, 0)];

        static void OpenGame()
        {
            SessionState.SetBool(FinishedKey, false);
            string mapId = CurrentRoute().mapId;
            var map = Catalog().maps.First(entry => entry != null && entry.id == mapId);
            EditorSceneManager.OpenScene(SceneFor(map));
            EditorApplication.EnterPlaymode();
        }

        static string SceneFor(IslandLobbyCatalog.Map map) =>
            string.IsNullOrWhiteSpace(map.scenePath) ? ProjectPath.Find("Game.unity") : map.scenePath;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void SetMatchChoices()
        {
            if (!SessionState.GetBool(Pending, false)) return;
            var route = CurrentRoute();
            MatchSetup.FromLobby = false;
            MatchSetup.StartLocalSession = false;
            MatchChoices.ModeId = ModeFor(route);
            MatchChoices.MapId = route.mapId;
            MatchChoices.BotTarget = 0;
            MatchChoices.HandCount = 0;
            UnityEngine.Random.InitState(route.mapSeed == 0 ? route.seed : route.mapSeed);
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            try
            {
                if (!placed)
                {
                    if (EditorApplication.timeSinceStartup - wallStarted < 4) return;
                    if (current.walkWitness is { Length: > 0 } && !WaitForWalkWitnessSupports()) return;
                    PlaceBot();
                    return;
                }
                if (!bot || !bot.Motor.Alive || bot.Respawning || bot.Respawns != initialRespawns)
                    throw new InvalidOperationException("Runner died, despawned or respawned during the case.");

                if (legIndex >= 0 && directInput != null && !ReferenceEquals(bot.Motor.InputDriver, directInput))
                    throw new InvalidOperationException("A different driver replaced the ordinary motor probe.");
                Waypoint waypoint = legIndex < 0 ? current.start : current.legs[legIndex];
                if (current.directedDrop && legIndex >= 0) ObserveDrop(waypoint);
                bool movementEnabled = !current.isolateTravel || MatchRuntime.Current.RulesFor(bot.gameObject)?.moveScale > 0;
                if (OnSupport(bot, waypoint) && (legIndex >= 0 || movementEnabled))
                {
                    if (stableSince < 0) stableSince = Time.time;
                    if (Time.time - stableSince >= StableSeconds)
                    {
                        if (current.directedDrop && legIndex >= 0 && (!observedDrop || bot.Jumps != jumpsAtRelease))
                            throw new InvalidOperationException("The actor arrived without a witnessed walk-off and descent.");
                        Log(FormattableString.Invariant($"PASS {current.id} leg={legIndex} region={waypoint.region} elapsed={Time.time - started:F3}s feet={bot.transform.position:F3}"));
                        Advance();
                        return;
                    }
                }
                else stableSince = -1;

                if (Time.time >= nextTrace)
                {
                    nextTrace = Time.time + .5f;
                    string support = bot.Motor.StandingSurface ? HierarchyPath(bot.Motor.StandingSurface.transform) : "none";
                    Log(FormattableString.Invariant($"TRACE {current.id} leg={legIndex} seconds={Time.time - started:F3} feet={bot.transform.position:F3} grounded={bot.Motor.Grounded} support={support} climbing={bot.Motor.Climbing} grip={bot.Motor.GripRemaining:F3} jumps={bot.Jumps} climbs={bot.Climbs} vaults={bot.Motor.VaultCount} recoveries={bot.Recoveries} routeFailures={bot.RouteFailures} plannerAge={bot.PlannerAge:F3} state={bot.MovementState} intent={bot.Intent} goal={bot.Goal:F3} trip={bot.TripDestination:F3} plannedTarget={waypoint.feet:F3} objective={bot.ObjectiveId} routeChange={bot.LastRouteChange} routeSearch={bot.LastRouteSearch} diagnostic={bot.DebugState}"));
                }
                if (Time.time - started >= waypoint.seconds || EditorApplication.timeSinceStartup - wallStarted >= waypoint.seconds * 3 + 5)
                    throw new TimeoutException($"No stable arrival at {waypoint.region} on {waypoint.supportPathSuffix} within the declared deadline.");
            }
            catch (Exception error)
            {
                Log($"FAIL {current.id} leg={legIndex}: {error}");
                FinishCase(false);
            }
        }

        static bool WaitForWalkWitnessSupports()
        {
            const float settleLimit = 12;
            const double wallLimit = 30;
            bool timedOut = Time.time >= settleLimit || EditorApplication.timeSinceStartup - wallStarted >= wallLimit;
            if (!timedOut && Time.time < nextWalkWitnessSample) return false;
            nextWalkWitnessSample = Time.time + 2;
            int mask = TraversalCollision.Mask;
            bool exact = true;
            foreach (var waypoint in new[] { current.start }.Concat(current.legs))
            {
                var point = waypoint.feet;
                bool hasExpectedSupport = Physics.Raycast(point + Vector3.up * waypoint.verticalTolerance,
                    Vector3.down, out var hit, waypoint.verticalTolerance * 2, mask, QueryTriggerInteraction.Ignore)
                    && hit.collider.name.EndsWith(waypoint.supportNameEnding, StringComparison.Ordinal);
                exact &= hasExpectedSupport;
                if (hasExpectedSupport) continue;
                var nearest = Vector3.positiveInfinity;
                Collider support = null;
                for (int x = -2; x <= 2; x++)
                for (int z = -2; z <= 2; z++)
                {
                    var offset = new Vector3(x * .15f, 0, z * .15f);
                    if (!Physics.Raycast(point + offset + Vector3.up * 1.5f, Vector3.down,
                            out var candidate, 4.5f, mask, QueryTriggerInteraction.Ignore) ||
                        (candidate.point - point).sqrMagnitude >= (nearest - point).sqrMagnitude) continue;
                    nearest = candidate.point;
                    support = candidate.collider;
                }
                string observed = support ? FormattableString.Invariant($"{nearest:F3} collider={HierarchyPath(support.transform)}") : "none";
                Log(FormattableString.Invariant($"ROOF ENVELOPE {current.id} seconds={Time.time:F3} region={waypoint.region} original={point:F3} nearest={observed}"));
            }
            return exact || timedOut;
        }

        static void PlaceBot()
        {
            var session = Services.Session as CastlePlaySession;
            if (!session || !session.HasWorldAuthority || !session.Bots() || MatchRuntime.Current == null ||
                Services.World == null || MatchSetup.SelectedMap?.id != current.mapId)
                throw new InvalidOperationException("The selected solo catalog map or bot runtime did not initialize.");
            Time.timeScale = 1;
            session.SurvivorBots.AutoFill = false;
            if (current.isolateTravel)
            {
                previousObjectives = BotObjectives.Current;
                BotObjectives.Current = null;
            }
            session.SurvivorBots.Clear();
            session.HandBots.Clear();
            if (session.Social != null) session.Social.VoiceEnabled = false;
            var population = session.Bots();
            if (current.spawnSerial > 0)
            {
                var serial = typeof(CastleBotPopulation).GetField("serial", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (serial?.FieldType != typeof(int) || population.Count != 0)
                    throw new InvalidOperationException("Cannot reproduce the original spawn serial in an empty bot population.");
                serial.SetValue(population, current.spawnSerial - 1);
            }
            if (current.seedAtSpawn) UnityEngine.Random.InitState(current.seed);
            bot = population.SpawnBot();
            if (!bot) throw new InvalidOperationException("Survivor bot could not spawn.");
            try { ResolveLandmarks(); }
            catch (InvalidOperationException error) when (current.directedDrop || current.walkWitness is { Length: > 0 })
            {
                UnresolvedRoute(error.Message);
                return;
            }
            if (current.directClimb)
            {
                directInput = new DirectClimbInput();
                bot.Motor.InputDriver = directInput;
            }
            bot.diagnostics = true;
            bot.Motor.InputSuspended = true;
            if (current.retainOrdinarySpawn)
                Log(FormattableString.Invariant($"ORDINARY SPAWN {current.id} feet={bot.transform.position:F3} noTeleport=true"));
            else bot.Motor.Teleport(current.start.feet + Vector3.up * .035f, Quaternion.identity);
            initialRespawns = bot.Respawns;
            placed = true;
            ResetDeadline();
            Log($"CASE {current.id} map={current.mapId} scene={session.gameObject.scene.name} mode={MatchChoices.ModeId} runtimeMode={MatchRuntime.Current.Rules.mode} profile=normal driver={(current.directClimb ? "ordinary motor climb inputs" : "bot planner")} assignmentsIsolated={current.isolateTravel} world={Services.World.GetType().Name} seed={current.seed} mapSeed={(current.mapSeed == 0 ? current.seed : current.mapSeed)} spawnSerial={current.spawnSerial} brainSeed={bot.Seed:F3} evidence={current.evidence}");
        }

        static void ResolveLandmarks()
        {
            if (!(Services.World is Component world)) throw new InvalidOperationException("Active map has no scene transform.");
            Transform coordinates = string.IsNullOrWhiteSpace(current.mapRelativeTo) ? null : world.transform.Find(current.mapRelativeTo);
            if (!string.IsNullOrWhiteSpace(current.mapRelativeTo) && !coordinates)
                throw new InvalidOperationException($"Active map does not contain {current.mapRelativeTo}.");

            foreach (var waypoint in new[] { current.start }.Concat(current.legs))
            {
                if (coordinates) waypoint.feet = coordinates.TransformPoint(waypoint.feet);
                if (waypoint.useHill) waypoint.feet = MatchRuntime.Current.Frame.hill;
                bool checkCourse = !string.IsNullOrWhiteSpace(waypoint.supportAncestorPrefix);
                if (!checkCourse && string.IsNullOrWhiteSpace(waypoint.supportNameEnding)) continue;
                float tolerance = waypoint.verticalTolerance;
                int mask = checkCourse || waypoint.exactSupport ? TraversalCollision.Mask : (1 << Layers.Surface) | (1 << Layers.Block);
                if (!Physics.Raycast(waypoint.feet + Vector3.up * tolerance, Vector3.down, out var hit, tolerance * 2,
                        mask, QueryTriggerInteraction.Ignore))
                    throw new InvalidOperationException($"Independent support ray for {waypoint.region} hit nothing at {waypoint.feet}.");
                Transform owner = hit.transform;
                if (checkCourse && Climbables.TryGet(hit.collider, out var climbable) && climbable.Body)
                    owner = climbable.Body.transform;
                if (checkCourse ? !HasAncestor(owner, waypoint.supportAncestorPrefix) :
                    !hit.collider.name.EndsWith(waypoint.supportNameEnding, StringComparison.Ordinal))
                    throw new InvalidOperationException($"Independent support probe for {waypoint.region} at {hit.point:F3} hit {HierarchyPath(hit.transform)} owned by {HierarchyPath(owner)}.");
                if (checkCourse)
                {
                    var motor = bot.Motor;
                    float radius = motor.Capsule.radius * .96f;
                    var lower = hit.point + Vector3.up * (radius + .055f);
                    var upper = hit.point + Vector3.up * (motor.StandingHeight - radius + .03f);
                    if (hit.normal.y < .9f || Physics.CheckCapsule(lower, upper, radius, mask, QueryTriggerInteraction.Ignore))
                        throw new InvalidOperationException($"Independent stance check blocked for {waypoint.region} at {hit.point}.");
                    Log($"SUPPORT {current.id} region={waypoint.region} feet={hit.point:F3} collider={HierarchyPath(hit.transform)} owner={HierarchyPath(owner)}");
                }
                if (checkCourse || waypoint.exactSupport || current.directedDrop) waypoint.resolvedSupport = hit.collider;
                waypoint.feet.y = hit.point.y;
                waypoint.supportPathSuffix = HierarchyPath(hit.collider.transform);
            }
            if (current.verifyPowerupGrip) ValidatePowerupGrip();
        }

        static void ValidatePowerupGrip()
        {
            if (MatchRuntime.Current.Rules.island != IslandRule.Sink)
                throw new InvalidOperationException("Powerup grip test requires the live sinking-island rule.");
            var start = current.start.feet;
            var aim = Vector3.ProjectOnPlane(current.legs[0].feet - start, Vector3.up).normalized;
            float reach = bot.Motor.Capsule.radius + .48f * (bot.Motor.StandingHeight / 1.7f);
            if (!Physics.Raycast(start + Vector3.up * bot.Motor.StandingHeight * .62f, aim, out var grip, reach,
                    TraversalCollision.ClimbMask, QueryTriggerInteraction.Ignore))
                throw new InvalidOperationException("The independently probed floor stance could not reach the tower face.");
            float angle = Vector3.Angle(grip.normal, Vector3.up);
            if (angle < 55 || angle > 100 || !Climbables.TryGet(grip.collider, out var owner) ||
                !owner.CanClimb || owner.Grip <= 0 || !MatchRuntime.Current.CanClimb(bot.gameObject, owner) ||
                !owner.Body || !HasAncestor(owner.Body.transform, "Single climbable tower"))
                throw new InvalidOperationException($"The expected grippable tower face was obstructed by {HierarchyPath(grip.transform)}.");
            Log(FormattableString.Invariant($"GRIP {current.id} point={grip.point:F3} distance={grip.distance:F3} support={HierarchyPath(grip.transform)} sinkGrace={MatchRuntime.Current.Rules.sinkGraceSeconds:F3}"));
        }

        static bool HasAncestor(Transform support, string prefix)
        {
            for (var ancestor = support; ancestor; ancestor = ancestor.parent)
                if (ancestor.name.StartsWith(prefix, StringComparison.Ordinal)) return true;
            return false;
        }

        static bool OnSupport(CastleBotBrain runner, Waypoint waypoint)
        {
            if (!runner.Motor.Grounded || !runner.Motor.StandingSurface) return false;
            Vector3 separation = runner.transform.position - waypoint.feet;
            if (Mathf.Abs(separation.y) > waypoint.verticalTolerance ||
                separation.x * separation.x + separation.z * separation.z > waypoint.radius * waypoint.radius) return false;
            if (waypoint.resolvedSupport) return runner.Motor.StandingSurface == waypoint.resolvedSupport;
            string path = HierarchyPath(runner.Motor.StandingSurface.transform);
            return path.Equals(waypoint.supportPathSuffix, StringComparison.Ordinal) ||
                path.EndsWith("/" + waypoint.supportPathSuffix, StringComparison.Ordinal);
        }

        static string HierarchyPath(Transform support)
        {
            string path = support.name;
            while (support.parent)
            {
                support = support.parent;
                path = support.name + "/" + path;
            }
            return path;
        }

        static void Advance()
        {
            if (++legIndex >= current.legs.Length)
            {
                FinishCase(true);
                return;
            }
            var waypoint = current.legs[legIndex];
            if (current.walkWitness is { Length: > 0 } && !VerifyWalkWitness(current.start, waypoint, out string walkGeometry))
            {
                UnresolvedRoute(walkGeometry);
                return;
            }
            if (current.directedDrop && !VerifyDrop(current.start, waypoint, out string geometry))
            {
                UnresolvedRoute(geometry);
                return;
            }
            bot.Motor.InputSuspended = false;
            if (directInput != null) directInput.Target = waypoint;
            else bot.SetJourneyDestination(waypoint.feet, waypoint.seconds + 1);
            if (current.directedDrop)
            {
                observedDrop = false;
                jumpsAtRelease = bot.Jumps;
            }
            if (current.isolateTravel)
            {
                bool linked = CastleBotNavigation.TryLink(bot.Motor, bot.transform.position, waypoint.feet, out var route, out _);
                Log($"LINK {current.id} leg={legIndex} nativeEstimate={linked} route={route} from={bot.transform.position:F3} to={waypoint.feet:F3}");
            }
            ResetDeadline();
        }

        static bool VerifyWalkWitness(Waypoint start, Waypoint destination, out string reason)
        {
            var motor = bot.Motor;
            int mask = TraversalCollision.Mask;
            float radius = motor.Capsule.radius * .96f;
            Vector3 lower = Vector3.up * (radius + .055f);
            Vector3 upper = Vector3.up * (motor.StandingHeight - radius + .03f);
            Vector3 from = start.feet;
            int segment = 0;
            foreach (var to in current.walkWitness.Append(destination.feet))
            {
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(from, to) / .08f));
                Vector3 previous = from;
                for (int i = 0; i <= steps; i++)
                {
                    var probe = Vector3.Lerp(from, to, (float)i / steps);
                    if (!Physics.Raycast(probe + Vector3.up * .075f, Vector3.down, out var hit, .15f, mask, QueryTriggerInteraction.Ignore) ||
                        hit.normal.y < .9f || Mathf.Abs(previous.y - hit.point.y) > .025f ||
                        Physics.CheckCapsule(hit.point + lower, hit.point + upper, radius, mask, QueryTriggerInteraction.Ignore) ||
                        segment == current.walkWitness.Length && i == steps && hit.collider != destination.resolvedSupport)
                    {
                        reason = $"Historical walking segment {segment} no longer qualifies near {probe:F3}.";
                        return false;
                    }
                    var delta = hit.point - previous;
                    if (i > 0 && delta.sqrMagnitude > 0 && Physics.CapsuleCast(previous + lower, previous + upper, radius,
                            delta.normalized, delta.magnitude, mask, QueryTriggerInteraction.Ignore))
                    {
                        reason = $"Historical walking segment {segment} is obstructed between {previous:F3} and {hit.point:F3}.";
                        return false;
                    }
                    previous = hit.point;
                }
                Log(FormattableString.Invariant($"WALK WITNESS {current.id} segment={segment++} from={from:F3} to={to:F3} samples={steps + 1}"));
                from = to;
            }
            reason = null;
            return true;
        }

        static bool VerifyDrop(Waypoint start, Waypoint destination, out string reason)
        {
            var motor = bot.Motor;
            var rules = MatchRuntime.Current.RulesFor(bot.gameObject);
            float height = start.feet.y - destination.feet.y;
            float radius = motor.Capsule.radius;
            var horizontal = Vector3.ProjectOnPlane(destination.feet - start.feet, Vector3.up);
            float range = horizontal.magnitude;
            if (height <= motor.EffectiveJumpHeight + motor.vaultMaxRise || range <= radius || range > 8 || motor.gravity <= 0 ||
                rules == null || rules.fallDamage || destination.feet.y <= Services.World.WaterHeight(destination.feet))
            {
                reason = "Expected a dry lower support and fall-damage-free normal rules within the bounded corridor.";
                return false;
            }

            int mask = TraversalCollision.Mask;
            var direction = horizontal / range;
            var up = Vector3.up;
            float edge = 0;
            for (int i = 1; i <= 48; i++)
            {
                float distance = range * i / 48;
                var probe = start.feet + direction * distance;
                if (!Physics.Raycast(probe + up * .15f, Vector3.down, out var hit, .3f, mask, QueryTriggerInteraction.Ignore) ||
                    hit.collider != start.resolvedSupport)
                {
                    edge = distance;
                    break;
                }
            }
            float departure = edge + radius;
            float seconds = Mathf.Sqrt(2 * height / motor.gravity);
            float speed = (range - departure) / seconds;
            if (edge <= 0 || speed <= .4f || speed > motor.EffectiveWalkSpeed)
            {
                reason = $"No supported walk-off at a reachable falling speed (edge={edge:F3}, requiredSpeed={speed:F3}).";
                return false;
            }

            var aboveFeet = up * (radius + .055f);
            var belowHead = up * (motor.StandingHeight - radius + .03f);
            var last = start.feet;
            for (int i = 0; i <= 24; i++)
            {
                float progress = i / 24f;
                var point = start.feet + direction * Mathf.Lerp(departure, range, progress) - up * (height * progress * progress);
                var delta = point - last;
                if (Physics.CapsuleCast(last + aboveFeet, last + belowHead, radius * .95f, delta.normalized,
                        out var obstruction, delta.magnitude, mask, QueryTriggerInteraction.Ignore))
                {
                    reason = $"Independent drop corridor hit {HierarchyPath(obstruction.collider.transform)} at {obstruction.point:F3}.";
                    return false;
                }
                last = point;
            }
            Log($"DROP-GEOMETRY {current.id} upper={start.feet:F3} lower={destination.feet:F3} lipDistance={edge:F3} fallHeight={height:F3} requiredSpeed={speed:F3} direction=downward-only");
            reason = "";
            return true;
        }

        static void ObserveDrop(Waypoint destination)
        {
            var motor = bot.Motor;
            var feet = bot.transform.position;
            if (!motor.Grounded && motor.VerticalSpeed < -.25f && feet.y < current.start.feet.y - .25f)
                observedDrop = true;
            if (!observedDrop) return;
            var direction = Vector3.ProjectOnPlane(destination.feet - current.start.feet, Vector3.up).normalized;
            float side = Vector3.Dot(feet - current.start.feet, Vector3.Cross(direction, Vector3.up));
            if (Mathf.Abs(side) > .6f || motor.Grounded && motor.StandingSurface != destination.resolvedSupport)
                throw new InvalidOperationException("The actor left the checked drop corridor or landed on an intermediate support.");
        }

        static void UnresolvedRoute(string reason)
        {
            Log($"UNRESOLVED {current.id}: {reason}");
            FinishCase(false, true);
        }

        static void ResetDeadline()
        {
            stableSince = -1;
            started = nextTrace = Time.time;
            wallStarted = EditorApplication.timeSinceStartup;
        }

        static void FinishCase(bool success, bool unresolved = false)
        {
            if (current.isolateTravel && BotObjectives.Current == null)
                BotObjectives.Current = previousObjectives;
            previousObjectives = null;
            if (!success)
            {
                string outcomeKey = unresolved ? UnresolvedKey : FailureKey;
                SessionState.SetInt(outcomeKey, SessionState.GetInt(outcomeKey, 0) + 1);
            }
            SessionState.SetBool(FinishedKey, true);
            EditorApplication.update -= Tick;
            EditorApplication.ExitPlaymode();
        }

        static void Log(string text) => File.AppendAllText(Report, text + "\n");

        static void CompleteBatch(int result)
        {
            NpcFixtureEvidence.Announce(Evidence, $"end code={result}");
            if (string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", ""))) EditorApplication.Exit(result);
            else File.WriteAllText("Logs/Warm/exit.txt", result.ToString(CultureInfo.InvariantCulture));
        }
    }
}
