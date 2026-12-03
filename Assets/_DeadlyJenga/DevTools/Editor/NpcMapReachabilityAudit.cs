using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static partial class NpcMapReachabilityAudit
    {
        const string Pending = "NpcMapReachabilityAudit.Pending";
        const string Evidence = "NpcMapReachabilityAudit.Evidence";
        const string Selection = "NpcMapReachabilityAudit.Selection";
        const string Index = "NpcMapReachabilityAudit.Index";
        const string Failed = "NpcMapReachabilityAudit.Failed";
        const string FinishedMap = "NpcMapReachabilityAudit.FinishedMap";
        const string Actors = "NpcMapReachabilityAudit.Actors";
        const string ExtendedActorOrigin = "NpcMapReachabilityAudit.ExtendedActorOrigin";
        const string ExtendedActorStratum = "NpcMapReachabilityAudit.ExtendedActorStratum";
        const string MovingActors = "NpcMapReachabilityAudit.MovingActors";
        const string GeometrySeconds = "NpcMapReachabilityAudit.GeometrySeconds";
        const string ModeReplayPolicy = "NpcMapReachabilityAudit.ModeReplayPolicy";
        const string OrdinarySpawnRecovery = "NpcMapReachabilityAudit.OrdinarySpawnRecovery";
        const string BatchStarted = "NpcMapReachabilityAudit.BatchStarted";
        const int ColumnsPerAxis = 24;
        const int ColumnsPerFrame = 64;
        const float MinimumCellSize = .55f;
        const float FrameBudgetMs = 3;
        const int MaximumImmediateProbeSamples = 48;
        const int Seed = 20261202;
        const double BatchLimitSeconds = 500;
        const int StandardGeometrySeconds = 60;
        static string Report => NpcFixtureEvidence.Output(Evidence, "NpcMapAudit.txt");
        static string Columns => NpcFixtureEvidence.Output(Evidence, "NpcMapColumns.csv");
        static string Nodes => NpcFixtureEvidence.Output(Evidence, "NpcMapSupports.csv");
        static string Links => NpcFixtureEvidence.Output(Evidence, "NpcMapLinks.csv");
        static string Scenario => $"{selected.id},{Seed},{avatar.gameObject.scene.name},{MatchChoices.ModeId}";
        static readonly RaycastHit[] Hits = new RaycastHit[32];
        static readonly Vector2Int[] Adjacent = { Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down };
        static readonly float[] LocalProbeRadii = { .65f, 1.3f };
        static IslandLobbyCatalog.Map selected;
        static CastleSurvivor avatar;
        static IWorldQuery world;
        static Bounds bounds;
        static float radius, height, skin, slope, step, cellX, cellZ;
        static float standingViewHeight;
        static bool walkableIsland;
        static int countX, countZ, column, edgeNode, mask, rejectedSlope, rejectedClearance, emptyColumns, overflowColumns;
        static int edgeDirection, activeEdgeTo;
        static WalkProbe activeEdge;
        static int walkProbes, unresolvedLinks;
        static double began;
        static bool configured, geometryOutputSaved, initialSpawnsProbed, recoverOrdinarySpawn;
        static bool actorPhase, actorCases;
        static bool movingActorCases;
        static int geometryLimitSeconds;
        static string extendedActorOrigin, extendedActorStratum;
        static readonly List<Support> Supports = new List<Support>(1024);
        static List<int>[] supportedCells;
        static readonly List<string> ColumnRows = new List<string>(576);
        static readonly List<string> LinkRows = new List<string>(4096);

        sealed class Support
        {
            public Vector3 feet;
            public Collider collider;
            public SupportPose pose;
            public int x, z, group, gripFaces;
            public bool sheltered, localRefinement;
            public readonly List<int> walkTo = new List<int>(4);
        }

        struct WalkProbe
        {
            public Vector3 from, to;
            public int samples, completed;
            public float previousHeight;
            public string result;
        }

        static NpcMapReachabilityAudit()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (!SessionState.GetBool(Pending, false)) return;
                if (state == PlayModeStateChange.EnteredPlayMode)
                {
                    configured = false;
                    geometryOutputSaved = false;
                    initialSpawnsProbed = false;
                    recoverOrdinarySpawn = SessionState.GetBool(OrdinarySpawnRecovery, false);
                    actorPhase = false;
                    actorCases = SessionState.GetBool(Actors, false);
                    movingActorCases = SessionState.GetBool(MovingActors, false);
                    geometryLimitSeconds = SessionState.GetInt(GeometrySeconds, StandardGeometrySeconds);
                    extendedActorOrigin = SessionState.GetString(ExtendedActorOrigin, "");
                    extendedActorStratum = SessionState.GetString(ExtendedActorStratum, "");
                    string strata = SessionState.GetString(ExtendedActorStratum + ".ByMap", "");
                    if (strata.Length > 0) extendedActorStratum = strata.Split('\n')[SessionState.GetInt(Index, 0)];
                    modeReplay = (ModeReplay)SessionState.GetInt(ModeReplayPolicy, 0);
                    PinnedOutcomes.Clear();
                    began = EditorApplication.timeSinceStartup;
                    EditorApplication.update += Tick;
                }
                else if (state == PlayModeStateChange.EnteredEditMode)
                {
                    EditorApplication.update -= Tick;
                    RestoreMovingObjective();
                    RestoreRouteObjectiveFilter();
                    if (!SessionState.GetBool(FinishedMap, false))
                    {
                        Append($"UNRESOLVED {Requested()[SessionState.GetInt(Index, 0)]}: Play Mode stopped before sampling finished.");
                        SessionState.SetBool(Failed, true);
                    }
                    SessionState.SetInt(Index, SessionState.GetInt(Index, 0) + 1);
                    EditorApplication.delayCall += OpenNextMap;
                }
            };
        }

        public static void RunRepresentativeBatch() => Begin(new[] { "mode-tiki-resort", "mode-territory" });
        public static void RunRepresentativeActorBatch() => Begin(new[] { "mode-tiki-resort", "mode-territory" }, true);

        public static void RunBreakwaterLongRoutesBatch() => Begin(new[] { "breakwater-village" }, true,
            extendedOrigin: "registered-safe-spawn");
        public static void RunTidewayLongRoutesBatch() => Begin(new[] { "epic-tideway" }, true,
            extendedOrigin: "registered-safe-spawn");
        public static void RunDoubleLoopLongRoutesBatch() => Begin(new[] { "epic-double-loop" }, true,
            extendedOrigin: "registered-safe-spawn");
        public static void RunDoubleLoopLocalLongRoutesBatch() => Begin(new[] { "epic-double-loop" }, true,
            extendedOrigin: "actual-local-foot-position");
        public static void RunLanternRavineLongRoutesBatch() => Begin(new[] { "epic-lantern-ravine" }, true,
            extendedOrigin: "registered-safe-spawn");
        public static void RunCanopyBoroughLongRoutesBatch() => Begin(new[] { "epic-canopy-borough" }, true,
            extendedOrigin: "registered-safe-spawn");
        public static void RunTidewayFarRouteBatch() => RunFarActorRoute("epic-tideway");
        public static void RunLanternRavineFarRouteBatch() => RunFarActorRoute("epic-lantern-ravine");
        public static void RunCanopyBoroughFarRouteBatch() => RunFarActorRoute("epic-canopy-borough");
        public static void RunPivotingCausewayBatch() => Begin(new[] { "sparse-prototype-pivoting-causeway" }, true);
        public static void RunMapDrafterEvan1Batch() => Begin(new[] { "MapDrafterEvan1" }, true, geometrySeconds: 250);
        public static void RunFossilCampGapCrossingsBatch() => Begin(new[] { "fossil-basin" }, true, campGapCrossings: true);
        public static void RunSphinxRailCrossingsBatch() => Begin(new[] { "mode-sphinx-junction" }, true, railCrossings: true);
        public static void RunFossilBasinCatalogBatch() => Begin(new[] { "fossil-basin" }, true);
        public static void RunBlockSpiresCatalogBatch() => Begin(new[] { "block-spires" }, true);
        public static void RunNeedlefrostKeepCatalogBatch() => Begin(new[] { "mode-needlefrost-keep" }, true);
        public static void RunCollapseOuterBypassBatch() => Begin(new[] { CollapseReplayMap }, true,
            extendedOrigin: "actual-local-foot-position", extendedStratum: "far");
        public static void RunInfectionSurvivalSpawnRoutesBatch() => Begin(new[] { "mode-infection", "mode-survival" }, true,
            extendedOrigin: "registered-safe-spawn", modePolicy: ModeReplay.ActiveRound);
        public static void RunSurvivalSpawnRoutesOnlyBatch() => Begin(new[] { "mode-survival", "mode-survival", "mode-survival" }, true,
            extendedOrigin: "registered-safe-spawn", modePolicy: ModeReplay.RouteOnly, strataByMap: new[] { "near", "middle", "far" });
        public static void RunChristmasNearRouteOnlyBatch() => Begin(new[] { "mode-christmas-town" }, true,
            extendedOrigin: "registered-safe-spawn", extendedStratum: "near", modePolicy: ModeReplay.RouteOnly);
        public static void RunSurvivalLocalRouteBatch() => Begin(new[] { "mode-survival" }, true,
            extendedOrigin: "actual-local-foot-position", extendedStratum: "near", modePolicy: ModeReplay.ActiveRound);
        public static void RunNinjaTempleLocalRouteBatch() => Begin(new[] { "mode-ninja-temple" }, true,
            extendedOrigin: "actual-local-foot-position", extendedStratum: "near", modePolicy: ModeReplay.RouteOnly);
        public static void RunInfectionLocalRoutesBatch() => Begin(new[] { "mode-infection" }, true,
            extendedOrigin: "actual-local-foot-position", modePolicy: ModeReplay.ActiveRound);
        public static void RunCargoFailedRouteBatch() => Begin(new[] { "castle" }, true,
            extendedOrigin: "actual-local-foot-position", extendedStratum: "far");
        public static void RunTwinCalderaLandingRoutesBatch() => RunTwinCalderaLandings(ModeReplay.RouteOnly);
        public static void RunTwinCalderaLandingSurvivalBatch() => RunTwinCalderaLandings(ModeReplay.ActiveRound);
        static void RunTwinCalderaLandings(ModeReplay policy) => Begin(
            new[] { "mode-twin-caldera", "mode-twin-caldera", "mode-twin-caldera" }, true,
            extendedOrigin: "registered-safe-spawn", modePolicy: policy, strataByMap: new[] { "near", "middle", "far" });

        const string FoundationOrigin = "sampled-foundation-start";
        public static void RunPrismaticFoundationRoutesBatch() => Begin(new[] { "mode-prismatic-citadel" }, true,
            extendedOrigin: FoundationOrigin, modePolicy: ModeReplay.IslandSink);
        public static void RunPrismaticWalkableFoundationBatch() => Begin(new[] { "mode-prismatic-citadel" }, true,
            extendedOrigin: FoundationOrigin, modePolicy: ModeReplay.IslandSink, walkableGround: true);
        public static void RunWalledCastleFoundationRoutesBatch() => Begin(new[] { "mode-walled-castle" }, true,
            extendedOrigin: "actual-local-foot-position");
        public static void RunWalledCastleFoundationBatch() => Begin(new[] { "mode-walled-castle" }, true,
            extendedOrigin: "actual-local-foot-position", extendedStratum: "near");
        public static void RunDrafter2FailedRoutesBatch() => Begin(new[] { "MapDrafterEvan2" }, true,
            extendedOrigin: "registered-safe-spawn");
        public static void RunCrownStudyFailedRoutesBatch() => Begin(new[] { "sparse-crown-study" }, true,
            extendedOrigin: "registered-safe-spawn");

        static void RunFarActorRoute(string map) =>
            Begin(new[] { map }, true, extendedOrigin: "registered-safe-spawn", extendedStratum: "far");

        // The shared worker invokes parameterless editor methods. The current catalog fits in these four-map parts.
        public static void RunCatalogPart01() => RunPart(0);
        public static void RunCatalogPart02() => RunPart(1);
        public static void RunCatalogPart03() => RunPart(2);
        public static void RunCatalogPart04() => RunPart(3);
        public static void RunCatalogPart05() => RunPart(4);
        public static void RunCatalogPart06() => RunPart(5);
        public static void RunCatalogPart07() => RunPart(6);
        public static void RunCatalogPart08() => RunPart(7);
        public static void RunCatalogPart09() => RunPart(8);
        public static void RunCatalogPart10() => RunPart(9);
        public static void RunCatalogPart11() => RunPart(10);
        public static void RunCatalogPart12() => RunPart(11);
        public static void RunCatalogPart13() => RunPart(12);
        public static void RunCatalogPart14() => RunPart(13);
        public static void RunCatalogPart15() => RunPart(14);
        public static void RunCatalogPart16() => RunPart(15);
        public static void RunCatalogPart17() => RunPart(16);
        public static void RunCatalogPart18() => RunPart(17);
        public static void RunCatalogPart19() => RunPart(18);
        public static void RunTycoonAndPrismaticCatalogBatch() =>
            Begin(new[] { "mode-tycoon", "mode-prismatic-citadel" }, true);
        public static void RunCatalogPart20() => RunPart(19);
        public static void RunCatalogPart21() => RunPart(20);
        public static void RunCatalogPart22() => RunPart(21);
        public static void RunCatalogPart23() => RunPart(22);
        public static void RunCatalogPart24() => RunPart(23);

        public static void RunMissingActorWorkshopBatch() => Begin(
            new[] {"workshop-terraces","workshop-viaduct","fossil-basin","andy"}, true);
        public static void RunMissingActorGrandBatch() => Begin(
            new[] {"sparse-terrace-grand","sparse-viaduct-grand","sparse-keep-grand","workshop-crown-grand"}, true);
        public static void RunMissingActorFestivalCityBatch() => Begin(
            new[] {"sparse-festival-city","sparse-festival-city-packed","sparse-festival-city-surface-mesh","sparse-festival-city-optimized"}, true);
        public static void RunMissingActorFestivalAndTerraceBatch() => Begin(
            new[] {"sparse-festival-megastructure","workshop-terraces-grand"}, true);
        public static void RunExtinctionOrdinarySpawnBatch() => Begin(
            new[] {"fossil-basin"}, true, ordinarySpawnRecovery: true);

        static void RunPart(int part)
        {
            RequireBatchEditor();
            Begin(CatalogIds().Skip(part * 4).Take(4).ToArray(), true);
        }

        public static void RunCatalogBatch()
        {
            RequireBatchEditor();
            string[] ids = CatalogIds();
            int offset = ReadOption("-npcAuditOffset", 0);
            int count = ReadOption("-npcAuditCount", 3);
            if (offset < 0 || offset >= ids.Length || count < 1 || count > 4)
                throw new ArgumentException("Use an offset within the catalog and a batch of one to four maps.");
            Begin(ids.Skip(offset).Take(count).ToArray(), true);
        }

        static string[] CatalogIds() => Catalog().maps.Where(map => map != null).Select(map => map.id).ToArray();

        static int ReadOption(string name, int fallback)
        {
            var args = Environment.GetCommandLineArgs();
            int position = Array.IndexOf(args, name);
            if (position < 0) return fallback;
            if (position + 1 < args.Length && int.TryParse(args[position + 1], out int result)) return result;
            throw new ArgumentException($"{name} requires an integer.");
        }

        static void Begin(string[] ids, bool runActors = false, ExhaustiveSelection exhaustive = null,
            string extendedOrigin = "", string extendedStratum = "", bool movingActors = false,
            int geometrySeconds = StandardGeometrySeconds, ModeReplay modePolicy = ModeReplay.None,
            bool ordinarySpawnRecovery = false, string[] strataByMap = null, bool railCrossings = false, bool campGapCrossings = false,
            bool walkableGround = false)
        {
            RequireBatchEditor();
            if (strataByMap != null && strataByMap.Length != ids.Length)
                throw new ArgumentException("Each map visit requires one route stratum.");
            var catalog = Catalog();
            NpcFixtureEvidence.Begin(Evidence, "NpcMapAudit");
            File.WriteAllText(Report, "Independent desktop collider samples over actual lobby catalog maps. Sample groups are a diagnostic denominator. Narrow, moving, climb, jump and unsampled paths are unresolved until independently checked.\n");
            foreach (var map in catalog.maps.Where(map => map != null))
                Append($"CATALOG {map.id} | {map.title} | {(ids.Contains(map.id) ? "requested" : "not requested")} | {map.recommendedMode} | {AssetDatabase.GetAssetPath(map.mapPrefab)}");
            File.WriteAllText(Columns, "map,xIndex,zIndex,x,z,status,hits,accepted,rejectedSlope,rejectedClearance,case,seed,scene,mode\n");
            File.WriteAllText(Nodes, "map,node,xIndex,zIndex,x,y,z,colliderPath,rigidbody,sheltered,nearbyGripDirections,walkProbeGroup,case,seed,scene,mode,sampling\n");
            File.WriteAllText(Links, "map,sourceNode,destinationNode,status,case,seed,scene,mode\n");
            if (runActors) StartActorOutput();
            if (movingActors) StartMovingActorOutput();
            if (extendedOrigin.Length > 0 && ids.Any(id => PinnedReplays.ContainsKey((id, extendedOrigin)))) StartPinnedOutput();
            if (modePolicy != ModeReplay.None) StartModeReplayOutput(modePolicy);
            StartExhaustiveOutput(exhaustive);
            SessionState.SetBool(Actors, runActors);
            SessionState.SetBool(Actors + ".WalkableGround", walkableGround);
            SessionState.SetBool(Actors + ".RailCrossings", railCrossings);
            SessionState.SetBool(Actors + ".CampGapCrossings", campGapCrossings);
            SessionState.SetBool(MovingActors, movingActors);
            SessionState.SetInt(GeometrySeconds, geometrySeconds);
            if (geometrySeconds != StandardGeometrySeconds)
                Append($"GEOMETRY REPLAY single-map budget={geometrySeconds}s frame-budget={FrameBudgetMs}ms.");
            SessionState.SetString(ExtendedActorOrigin, extendedOrigin);
            SessionState.SetString(ExtendedActorStratum, extendedStratum);
            SessionState.SetString(ExtendedActorStratum + ".ByMap", strataByMap == null ? "" : string.Join("\n", strataByMap));
            SessionState.SetInt(ModeReplayPolicy, (int)modePolicy);
            SessionState.SetBool(OrdinarySpawnRecovery, ordinarySpawnRecovery);
            if (extendedOrigin.Length > 0)
            {
                bool single = extendedStratum.Length > 0;
                Append($"LONG ACTOR REPLAY origin={extendedOrigin} stratum={(single ? extendedStratum : "all")} simulatedLimit={(single ? SingleLongActorSimLimitSeconds : LongActorSimLimitSeconds)}s caseWallLimit={(single ? SingleLongActorWallLimitSeconds : LongActorWallLimitSeconds)}s. Only sampled destinations outside the standard simulation budget are replayed.");
            }
            SessionState.SetFloat(BatchStarted, (float)EditorApplication.timeSinceStartup);
            SessionState.SetString(Selection, string.Join("\n", ids));
            SessionState.SetInt(Index, 0);
            SessionState.SetBool(Failed, false);
            SessionState.SetBool(Pending, true);
            OpenNextMap();
        }

        static IslandLobbyCatalog Catalog()
        {
            var catalog = IslandLobbyCatalog.Runtime(Resources.Load<IslandLobbyCatalog>("IslandLobby/Catalog"));
            if (!catalog) throw new InvalidOperationException("Runtime lobby map catalog missing.");
            return catalog;
        }

        static void RequireBatchEditor()
        {
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Use an idle batch editor.");
        }

        static string[] Requested() => SessionState.GetString(Selection, "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        static IslandLobbyCatalog.Map SelectedMap() =>
            Catalog().maps.First(map => map != null && map.id == Requested()[SessionState.GetInt(Index, 0)]);

        static string Mode(IslandLobbyCatalog.Map map)
        {
            var available = Catalog().modes.Where(mode => mode != null && mode.available && map.SupportsMode(mode.id)).ToArray();
            return available.FirstOrDefault(mode => mode.id == map.recommendedMode)?.id ?? available.FirstOrDefault()?.id;
        }

        static void OpenNextMap()
        {
            int next = SessionState.GetInt(Index, 0);
            var requested = Requested();
            if (next < requested.Length && BatchSeconds >= BatchLimitSeconds - 30)
            {
                foreach (string skipped in requested.Skip(next))
                    Append($"UNRESOLVED {skipped}: batch wall-clock budget expired before this map loaded.");
                SessionState.SetBool(Failed, true);
                next = requested.Length;
            }
            if (next >= requested.Length)
            {
                FinishBatch();
                return;
            }
            var map = SelectedMap();
            string scene = string.IsNullOrWhiteSpace(map.scenePath) ? ProjectPath.Find("Game.unity") : map.scenePath;
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(scene) || string.IsNullOrEmpty(Mode(map)))
            {
                Append($"UNRESOLVED {map.id} scene unavailable or catalog has no supported available mode");
                SessionState.SetInt(Index, SessionState.GetInt(Index, 0) + 1);
                SessionState.SetBool(Failed, true);
                EditorApplication.delayCall += OpenNextMap;
                return;
            }
            SessionState.SetBool(FinishedMap, false);
            EditorSceneManager.OpenScene(scene);
            EditorApplication.EnterPlaymode();
        }

        static double BatchSeconds => EditorApplication.timeSinceStartup - SessionState.GetFloat(BatchStarted, 0);

        static void FinishBatch()
        {
            SessionState.SetBool(Pending, false);
            int code = SessionState.GetBool(Failed, false) ? 1 : 0;
            NpcFixtureEvidence.Announce(Evidence, $"end code={code}");
            if (string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", ""))) EditorApplication.Exit(code);
            else File.WriteAllText("Logs/Warm/exit.txt", code.ToString(CultureInfo.InvariantCulture));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void SelectMap()
        {
            if (!SessionState.GetBool(Pending, false)) return;
            var map = SelectedMap();
            MatchSetup.FromLobby = false;
            MatchSetup.StartLocalSession = false;
            MatchChoices.MapId = map.id;
            MatchChoices.ModeId = Mode(map);
            MatchChoices.BotTarget = 0;
            MatchChoices.HandCount = 0;
            UnityEngine.Random.InitState(Seed);
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            try
            {
                double seconds = EditorApplication.timeSinceStartup - began;
                if (actorPhase)
                {
                    bool expired = BatchSeconds >= BatchLimitSeconds;
                    if (expired) SessionState.SetBool(Failed, true);
                    TickActorTrials(expired ? SelectedActorMapLimitSeconds : seconds);
                    return;
                }
                if (BatchSeconds >= BatchLimitSeconds) throw new TimeoutException("Catalog audit exceeded its batch wall-clock budget.");
                if (seconds >= geometryLimitSeconds)
                    throw new TimeoutException($"Map audit exceeded its {geometryLimitSeconds}-second wall clock bound.");
                if (!configured)
                {
                    if (seconds < 3) return;
                    Configure();
                }
                if (!initialSpawnsProbed)
                {
                    var elapsed = Stopwatch.StartNew();
                    int processed = 0;
                    while (column < supportedCells.Length && processed++ < ColumnsPerFrame && elapsed.Elapsed.TotalMilliseconds < FrameBudgetMs)
                        Sample(column++);
                    while (column == supportedCells.Length && edgeNode < Supports.Count && elapsed.Elapsed.TotalMilliseconds < FrameBudgetMs)
                        AdvanceEdgeProbe();
                    if (column < supportedCells.Length || edgeNode < Supports.Count) return;
                    ProbeSpawns();
                    initialSpawnsProbed = true;
                }
                if (recoverOrdinarySpawn && Trials.Count == 0 && !ProbeOrdinarySpawn()) return;
                SaveGeometry(true);
                if (actorCases && BeginActorTrials()) actorPhase = true;
                else FinishMap();
            }
            catch (Exception error)
            {
                if (configured && !geometryOutputSaved)
                {
                    try { SaveGeometry(false); }
                    catch (Exception outputError) { Append($"UNRESOLVED partial geometry output: {outputError.Message}"); }
                }
                Append($"UNRESOLVED {Requested()[SessionState.GetInt(Index, 0)]}: {error}");
                SessionState.SetBool(Failed, true);
                FinishMap();
            }
        }

        static void Configure()
        {
            selected = SelectedMap();
            var session = Services.Session as CastlePlaySession;
            avatar = session?.Survivor();
            world = Services.World;
            if (!session || !session.HasWorldAuthority || !avatar || !avatar.Capsule || world == null ||
                MatchSetup.SelectedMap?.id != selected.id)
                throw new InvalidOperationException("The active lobby map and real solo survivor motor could not be verified.");
            if (SessionState.GetBool(Actors + ".WalkableGround", false))
            {
                var rules = session.Modes.Rules.Copy();
                rules.island = IslandRule.Walkable;
                session.Modes.Configure(rules);
                if (session.Modes.Rules.island != IslandRule.Walkable)
                    throw new InvalidOperationException("The authority did not apply the requested walkable island rule.");
            }
            session.SurvivorBots.AutoFill = false;
            session.SurvivorBots.Clear();
            session.HandBots.Clear();
            bounds = world.PlayableBounds;
            if (!float.IsFinite(bounds.size.sqrMagnitude) || bounds.size.x <= 0 || bounds.size.y <= 0 || bounds.size.z <= 0)
                throw new InvalidOperationException("World reported invalid playable bounds.");
            mask = TraversalCollision.Mask & Physics.DefaultRaycastLayers;
            radius = avatar.Capsule.radius;
            height = avatar.Capsule.height;
            standingViewHeight = Mathf.Min(avatar.StandingHeight, avatar.ViewPose.position.y - avatar.transform.position.y);
            walkableIsland = session.Modes.Rules.island == IslandRule.Walkable;
            skin = Mathf.Max(.025f, avatar.Capsule.skinWidth);
            slope = Mathf.Cos(avatar.Capsule.slopeLimit * Mathf.Deg2Rad);
            step = Mathf.Max(skin, avatar.Capsule.stepOffset);
            countX = Mathf.Clamp(Mathf.CeilToInt(bounds.size.x / MinimumCellSize), 1, ColumnsPerAxis);
            countZ = Mathf.Clamp(Mathf.CeilToInt(bounds.size.z / MinimumCellSize), 1, ColumnsPerAxis);
            cellX = bounds.size.x / countX;
            cellZ = bounds.size.z / countZ;
            column = edgeNode = rejectedSlope = rejectedClearance = emptyColumns = overflowColumns = 0;
            edgeDirection = 0;
            activeEdgeTo = -1;
            walkProbes = unresolvedLinks = 0;
            Supports.Clear();
            ColumnRows.Clear();
            LinkRows.Clear();
            supportedCells = new List<int>[countX * countZ];
            ResetActorTrials(session);
            RestoreExhaustiveSelection();
            int rigidBodies = world.Blocks.Count(body => body);
            int kinematic = world.Blocks.Count(body => body && body.isKinematic);
            Append(FormattableString.Invariant($"MAP {selected.id} scene={avatar.gameObject.scene.name} type={world.GetType().Name} revision={(world as ISyncedWorld)?.Revision} mode={MatchChoices.ModeId} seed={Seed} bounds={bounds} grid={countX}x{countZ} cell={cellX:F2}x{cellZ:F2} capsule={radius:F3}/{height:F3} skin={skin:F3} maxStep={step:F3} cosSlope={slope:F3} rigidBodies={rigidBodies} kinematic={kinematic}"));
            Append(FormattableString.Invariant($"SUPPORT PROFILE {selected.id} islandRule={session.Modes.Rules.island} standingViewHeight={standingViewHeight:F3}m"));
            configured = true;
        }

        static void Sample(int i)
        {
            int x = i % countX;
            int z = i / countX;
            var origin = new Vector3(bounds.min.x + (x + .5f) * cellX, bounds.max.y + 1, bounds.min.z + (z + .5f) * cellZ);
            int hits = Physics.RaycastNonAlloc(origin, Vector3.down, Hits, bounds.size.y + 2, mask, QueryTriggerInteraction.Ignore);
            int beforeSlope = rejectedSlope;
            int beforeClearance = rejectedClearance;
            if (hits == 0) emptyColumns++;
            if (hits == Hits.Length) overflowColumns++;
            var cell = supportedCells[i] = new List<int>(2);
            if (hits < Hits.Length)
            {
                if (hits > 1 && exhaustiveSelection != null) Array.Sort(Hits, 0, hits, PinnedHitOrder.Instance);
                for (int index = 0; index < hits; index++)
                {
                    var hit = Hits[index];
                    if (hit.normal.y < slope || !AboveWaterForProfile(hit.point))
                    {
                        rejectedSlope++;
                        continue;
                    }
                    if (!Clearance(hit))
                    {
                        rejectedClearance++;
                        continue;
                    }
                    if (cell.Any(node => Mathf.Abs(Supports[node].feet.y - hit.point.y) < skin)) continue;
                    cell.Add(AddSupport(hit, x, z));
                }
            }
            string state = hits == Hits.Length ? "unknown-hit-cap" : hits == 0 ? "unknown-no-hit" : cell.Count == 0 ? "filtered" : "support-sampled";
            ColumnRows.Add(FormattableString.Invariant($"{selected.id},{x},{z},{origin.x:F4},{origin.z:F4},{state},{hits},{cell.Count},{rejectedSlope-beforeSlope},{rejectedClearance-beforeClearance},{Scenario}"));
        }

        static int AddSupport(RaycastHit hit, int x, int z, bool localRefinement = false)
        {
            int index = Supports.Count;
            Supports.Add(new Support { feet = hit.point, x = x, z = z, collider = hit.collider, group = index,
                pose = movingActorCases ? new SupportPose(hit.collider, hit.point) : default,
                sheltered = world.IsSheltered(hit.point), gripFaces = NearbyGripDirections(hit.point),
                localRefinement = localRefinement });
            return index;
        }

        static readonly Collider[] ClearanceContacts = new Collider[2];

        static bool Clearance(RaycastHit floor)
        {
            float probeRadius = Mathf.Min(radius * .96f, height * .45f);
            float lowerHeight = probeRadius + skin;
            float upperHeight = Mathf.Max(lowerHeight, height - probeRadius);
            var lower = floor.point + Vector3.up * lowerHeight;
            var upper = floor.point + Vector3.up * upperHeight;
            if (!Physics.CheckCapsule(lower, upper, probeRadius, mask, QueryTriggerInteraction.Ignore)) return true;

            // A convex support lies below its contact plane. On a steep enough face the lower sphere
            // overlaps that plane despite the vertical skin lift. Keep the upper sphere fixed.
            float normalY = floor.normal.y;
            var support = floor.collider;
            if (normalY <= 0 || lowerHeight * normalY >= probeRadius ||
                !(support is BoxCollider || support is MeshCollider mesh && mesh.convex)) return false;
            float tangentHeight = (probeRadius + .001f) / normalY;
            if (tangentHeight >= upperHeight) return false;

            // Check every original contact, including sibling shapes on the support's rigidbody.
            int count = Physics.OverlapCapsuleNonAlloc(lower, upper, probeRadius, ClearanceContacts, mask, QueryTriggerInteraction.Ignore);
            if (count != 1 || ClearanceContacts[0] != support) return false;
            lower = floor.point + Vector3.up * tangentHeight;
            return !Physics.CheckCapsule(lower, upper, probeRadius, mask, QueryTriggerInteraction.Ignore);
        }

        static int NearbyGripDirections(Vector3 feet)
        {
            int faces = 0;
            foreach (var direction in Adjacent)
            {
                var ray = new Vector3(direction.x, 0, direction.y);
                if (Physics.Raycast(feet + Vector3.up * (height * .66f), ray, out var hit,
                        radius + avatar.climbSeamReach, TraversalCollision.ClimbMask, QueryTriggerInteraction.Ignore) &&
                    Climbables.TryGet(hit.collider, out var grip) && grip.CanClimb) faces++;
            }
            return faces;
        }

        static void AdvanceEdgeProbe()
        {
            if (activeEdgeTo < 0)
            {
                if (edgeDirection == Adjacent.Length)
                {
                    edgeNode++;
                    edgeDirection = 0;
                    return;
                }
                var from = Supports[edgeNode];
                var offset = Adjacent[edgeDirection++];
                int x = from.x + offset.x;
                int z = from.z + offset.y;
                if (x < 0 || x >= countX || z < 0 || z >= countZ) return;
                var cell = supportedCells[z * countX + x];
                if (cell.Count == 0) return;
                int nearest = cell[0];
                foreach (int node in cell)
                    if (Mathf.Abs(from.feet.y - Supports[node].feet.y) < Mathf.Abs(from.feet.y - Supports[nearest].feet.y))
                        nearest = node;
                activeEdgeTo = nearest;
                activeEdge = StartWalkProbe(from.feet, Supports[nearest].feet);
            }
            AdvanceWalkProbe(ref activeEdge);
            if (activeEdge.result == null) return;
            RecordLink(edgeNode, activeEdgeTo, activeEdge.result);
            activeEdgeTo = -1;
        }

        static int Root(int index)
        {
            while (Supports[index].group != index)
            {
                Supports[index].group = Supports[Supports[index].group].group;
                index = Supports[index].group;
            }
            return index;
        }

        static string Probe(Vector3 from, Vector3 to)
        {
            var probe = StartWalkProbe(from, to);
            if (probe.samples > MaximumImmediateProbeSamples) return "unknown-spacing";
            while (probe.result == null) AdvanceWalkProbe(ref probe);
            return probe.result;
        }

        static WalkProbe StartWalkProbe(Vector3 from, Vector3 to)
        {
            float horizontal = Vector3.ProjectOnPlane(to - from, Vector3.up).magnitude;
            int samples = Mathf.CeilToInt(horizontal / Mathf.Max(.08f, radius * .75f));
            float rise = to.y - from.y;
            var probe = new WalkProbe { from = from, to = to, samples = samples, previousHeight = from.y };
            if (Mathf.Abs(rise) / Mathf.Max(1, samples) > step)
                probe.result = rise < 0 ? "unknown-drop" : "unknown-ascent";
            else if (samples == 0) probe.result = "walk-sampled";
            return probe;
        }

        static void AdvanceWalkProbe(ref WalkProbe probe)
        {
            if (probe.result != null) return;
            var point = Vector3.Lerp(probe.from, probe.to, ++probe.completed / (float)probe.samples);
            if (!Physics.Raycast(point + Vector3.up * step, Vector3.down, out var floor,
                    step * 2 + skin, mask, QueryTriggerInteraction.Ignore))
                probe.result = "unknown-gap";
            else if (floor.normal.y < slope || Mathf.Abs(floor.point.y - probe.previousHeight) > step ||
                     Mathf.Abs(floor.point.y - point.y) > step || !Clearance(floor))
                probe.result = "blocked-or-nonwalk";
            else if (probe.completed >= probe.samples)
                probe.result = "walk-sampled";
            probe.previousHeight = floor.point.y;
        }

        static void SaveGeometry(bool complete)
        {
            if (!complete && activeEdgeTo >= 0)
            {
                Append($"PARTIAL LINK {selected.id} {edgeNode}>{activeEdgeTo} samples={activeEdge.completed}/{activeEdge.samples} unresolved=unknown-budget");
                RecordLink(edgeNode, activeEdgeTo, "unknown-budget");
                activeEdgeTo = -1;
            }
            using (var writer = File.AppendText(Nodes))
            {
                for (int i = 0; i < Supports.Count; i++)
                {
                    var node = Supports[i];
                    var body = SupportBody(node.collider);
                    string motion = !body ? "static" : body.isKinematic ? "kinematic" : "dynamic";
                    writer.WriteLine(FormattableString.Invariant($"{selected.id},{i},{node.x},{node.z},{node.feet.x:F4},{node.feet.y:F4},{node.feet.z:F4},{Quote(PathOf(node.collider.transform))},{motion},{node.sheltered},{node.gripFaces},{Root(i)},{Scenario},{(node.localRefinement ? "spawn-local" : "raster")}"));
                }
            }
            File.AppendAllLines(Columns, ColumnRows);
            if (!complete)
            {
                using var columns = File.AppendText(Columns);
                for (int i = ColumnRows.Count; i < supportedCells.Length; i++)
                {
                    int x = i % countX;
                    int z = i / countX;
                    float worldX = bounds.min.x + (x + .5f) * cellX;
                    float worldZ = bounds.min.z + (z + .5f) * cellZ;
                    columns.WriteLine(FormattableString.Invariant($"{selected.id},{x},{z},{worldX:F4},{worldZ:F4},unknown-budget,0,0,0,0,{Scenario}"));
                }
            }
            File.AppendAllLines(Links, LinkRows);
            geometryOutputSaved = true;
            int groups = Enumerable.Range(0, Supports.Count).Select(Root).Distinct().Count();
            int sheltered = Supports.Count(node => node.sheltered);
            int coarseSupports = Supports.Count(node => !node.localRefinement);
            Append($"{(complete ? "SAMPLED" : "PARTIAL")} {selected.id} columns={ColumnRows.Count} unknownBudgetColumns={supportedCells.Length - ColumnRows.Count} hitCap={overflowColumns} noHit={emptyColumns} slopeOrWaterExclusions={rejectedSlope} clearanceExclusions={rejectedClearance} supports={Supports.Count} coarseSupports={coarseSupports} spawnRefinedSupports={Supports.Count - coarseSupports} weakWalkProbeGroups={groups} sheltered={sheltered} outdoor={Supports.Count-sheltered} supportsWithNearbyGrip={Supports.Count(node => node.gripFaces>0)} directedWalkProbes={walkProbes} unresolvedNeighborProbes={unresolvedLinks} supportSourcesNotProbed={coarseSupports - edgeNode}");
        }

        // The coarse raster can miss the seam between separately supported railway spans.
        // Verify the route independently with the survivor motor before asking a bot to cross.
        static void PlanRailCrossing(int from, int to)
        {
            var first = world.Blocks.First(body => body && body.name == $"Railway span {from}");
            var second = world.Blocks.First(body => body && body.name == $"Railway span {to}");
            var facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(second.position - first.position, Vector3.up));
            bool Floor(Rigidbody body, out RaycastHit hit) =>
                Physics.Raycast(body.position + Vector3.up, Vector3.down, out hit, 2, mask, QueryTriggerInteraction.Ignore) &&
                SupportBody(hit.collider) == body && hit.normal.y >= slope && Clearance(hit);
            if (!Floor(first, out var start) || !Floor(second, out var end))
                throw new InvalidOperationException($"Could not verify standing clearance on railway spans {from} and {to}.");

            if (!DrivePlayerCrossing(start.point, end.point, facing,
                () => avatar.StandingBody == first, () => avatar.StandingBody == second,
                false, out var lastFeet, out float dwell, out _))
                throw new InvalidOperationException($"Independent player traversal unresolved from span {from} to {to}, last feet {lastFeet:F3}.");
            Append($"RAIL PLAYER {from}->{to} start={start.point:F3} end={end.point:F3} groundedDwell={dwell:F3}");
            int target = AddSupport(end, -1, -1, true);
            Trials.Add(new ActorTrial { originKind = $"railway-span-{from}", stratum = $"span-{to}",
                origin = start.point, originSupport = start.collider, destination = target, seconds = 15,
                hops = 1, sampledPath = $"player-walk-{from}-to-{to}", seed = Seed + Trials.Count });
        }

        static bool DrivePlayerCrossing(Vector3 start, Vector3 end, Quaternion facing,
            Func<bool> onStart, Func<bool> onEnd, bool jump, out Vector3 lastFeet, out float stableSeconds, out float peakRise)
        {
            var original = avatar.FootPosition;
            var rotation = avatar.transform.rotation;
            var cameraRotation = avatar.viewCamera.transform.localRotation;
            bool driven = avatar.externallyDriven, suspended = avatar.InputSuspended;
            lastFeet = original;
            stableSeconds = peakRise = 0;
            try
            {
                avatar.externallyDriven = true;
                avatar.InputSuspended = false;
                avatar.Teleport(start + Vector3.up * skin, facing);
                avatar.viewCamera.transform.rotation = facing;
                for (int i = 0; i < 20; i++) avatar.Simulate(Vector2.zero, false, .02f);
                lastFeet = avatar.FootPosition;
                if (!avatar.Grounded || !onStart()) return false;
                bool jumped = false;
                int dwell = 0;
                for (int i = 0; i < 300 && dwell < 11; i++)
                {
                    var delta = Vector3.ProjectOnPlane(end - avatar.FootPosition, Vector3.up);
                    var local = Quaternion.Inverse(facing) * delta;
                    bool hold = delta.magnitude <= ArrivalRadius && onEnd();
                    var input = hold ? Vector2.zero : Vector2.ClampMagnitude(new Vector2(local.x, local.z) * 4, 1);
                    bool pressJump = jump && !jumped && avatar.Grounded &&
                        Vector3.ProjectOnPlane(avatar.FootPosition - start, Vector3.up).sqrMagnitude >= .8f * .8f;
                    jumped |= pressJump;
                    avatar.Simulate(input, pressJump, .02f);
                    peakRise = Mathf.Max(peakRise, avatar.FootPosition.y - start.y);
                    dwell = avatar.Grounded && onEnd() && Vector3.Distance(avatar.FootPosition, end) <= ArrivalRadius ? dwell + 1 : 0;
                }
                stableSeconds = dwell * .02f;
                lastFeet = avatar.FootPosition;
                return dwell >= 11;
            }
            finally
            {
                avatar.Teleport(original, rotation);
                avatar.viewCamera.transform.localRotation = cameraRotation;
                avatar.externallyDriven = driven;
                avatar.InputSuspended = suspended;
            }
        }

        static void VerifyCampGapCrossings(bool addWalksToGraph)
        {
            int verified = 0;
            for (int from = 0; from < Supports.Count; from++)
            {
                var a = Supports[from];
                if (!a.collider.name.EndsWith("Open excavation camp deck 0", StringComparison.Ordinal)) continue;
                for (int to = 0; to < Supports.Count; to++)
                {
                    var b = Supports[to];
                    if (b.z != a.z || Mathf.Abs(b.x - a.x) != 1 ||
                        !b.collider.name.EndsWith("Open excavation camp deck 1", StringComparison.Ordinal)) continue;
                    Test(from, to);
                    Test(to, from);
                }
            }
            if (verified < 6)
            {
                Append($"CAMP GAP UNRESOLVED confirmed {verified} of at least six historical directed crossings.");
                SessionState.SetBool(Failed, true);
            }

            void Test(int from, int to)
            {
                var a = Supports[from];
                var b = Supports[to];
                var facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(b.feet - a.feet, Vector3.up));
                foreach (bool jump in new[] { false, true })
                {
                    if (addWalksToGraph && jump) break;
                    bool crossed = DrivePlayerCrossing(a.feet, b.feet, facing,
                        () => avatar.StandingSurface == a.collider, () => avatar.StandingSurface == b.collider,
                        jump, out var feet, out float dwell, out float peakRise);
                    string action = jump ? "jump" : "walk";
                    Append($"CAMP GAP PLAYER {from}->{to} action={action} crossed={crossed} final={feet:F3} exactDwell={dwell:F3} peakRise={peakRise:F3}");
                    if (!crossed) continue;
                    verified++;
                    if (addWalksToGraph)
                    {
                        if (!a.walkTo.Contains(to)) RecordLink(from, to, "player-walk");
                        return;
                    }
                    Trials.Add(new ActorTrial { originKind = $"camp-node-{from}", stratum = $"node-{to}",
                        origin = a.feet, originSupport = a.collider, destination = to, seconds = 9,
                        hops = 1, sampledPath = $"player-{action}-{from}-to-{to}", seed = Seed + Trials.Count,
                        checkDirectedEdge = true, witnessJumpRise = jump ? peakRise : 0, exhaustiveKey = $"camp-player-edge-{from}-to-{to}" });
                    return;
                }
                SessionState.SetBool(Failed, true);
            }
        }

        static void ProbeSpawns()
        {
            if (SessionState.GetBool(Actors + ".CampGapCrossings", false))
            {
                VerifyCampGapCrossings(addWalksToGraph: false);
                return;
            }
            if (SessionState.GetBool(Actors + ".RailCrossings", false))
            {
                foreach (var (from, to) in new[] { (16, 17), (17, 16) })
                {
                    try { PlanRailCrossing(from, to); }
                    catch (InvalidOperationException error)
                    {
                        Append($"RAIL UNRESOLVED from span {from}: {error.Message}");
                        SessionState.SetBool(Failed, true);
                    }
                }
                return;
            }
            if (TryPinnedOrigin(FoundationOrigin, out var foundationFeet))
            {
                ReportSpawnReach(FoundationOrigin, foundationFeet);
                return;
            }
            if (exhaustiveSelection?.fossilCamp == true)
            {
                VerifyCampGapCrossings(addWalksToGraph: true);
                var deck = Supports.Where(node => node.collider.name.EndsWith("Open excavation camp deck 3", StringComparison.Ordinal))
                    .OrderBy(node => (node.feet - node.collider.bounds.center).sqrMagnitude).FirstOrDefault();
                if (deck == null) throw new InvalidOperationException("No standing sample on excavation camp deck 3.");
                ReportSpawnReach("excavation-camp-deck-3", deck.feet, deck.collider);
            }
            else if (exhaustiveSelection?.tikiSkybridge == true)
            {
                var start = Supports.FirstOrDefault(node => InExhaustiveScope(node) &&
                    node.collider.transform.parent?.name == "Signal lookout");
                if (start == null) throw new InvalidOperationException("The survey did not locate a standing sample on the Signal lookout floor.");
                ReportSpawnReach("sampled-signal-lookout-floor", start.feet, start.collider);
            }
            else if (exhaustiveSelection?.tikiPier == true)
            {
                var layout = (world as Component)?.transform.Find("Collision");
                if (!layout) throw new InvalidOperationException("The Tiki pier fixture cannot resolve the authored collision layout.");
                ReportSpawnReach("validated-tiki-pier-start", layout.TransformPoint(new Vector3(0, 0, -13)));
            }
            else
            {
                const string registered = "registered-safe-spawn";
                const string local = "actual-local-foot-position";
                ReportSpawnReach(registered, TryPinnedOrigin(registered, out var registeredFeet) ? registeredFeet : world.SafeSpawnPoint());
                ReportSpawnReach(local, TryPinnedOrigin(local, out var localFeet) ? localFeet : avatar.transform.position);
            }
        }

        static void ReportSpawnReach(string kind, Vector3 spawn, Collider expectedSupport = null)
        {
            if (!Physics.Raycast(spawn + Vector3.up * .5f, Vector3.down, out var floor,
                    1.5f, mask, QueryTriggerInteraction.Ignore) || floor.normal.y < slope ||
                !AboveWaterForProfile(floor.point) || !Clearance(floor) ||
                expectedSupport && floor.collider != expectedSupport)
            {
                Append($"SPAWN-UNKNOWN {selected.id} {kind} at {spawn}: no nearby independently sampled standing support.");
                return;
            }
            float limit = Mathf.Sqrt(cellX * cellX + cellZ * cellZ);
            int anchor = -1;
            float best = limit;
            for (int i = 0; i < Supports.Count; i++)
            {
                var node = Supports[i];
                if (!InExhaustiveScope(node)) continue;
                float distance = Vector3.Distance(floor.point, node.feet);
                if (distance >= best || Probe(floor.point, node.feet) != "walk-sampled") continue;
                best = distance;
                anchor = i;
            }
            if (actorCases && exhaustiveSelection == null && (anchor < 0 || Supports[anchor].walkTo.Count == 0))
                anchor = RefineSpawn(kind, floor, anchor);
            if (anchor < 0)
            {
                Append($"SPAWN-UNKNOWN {selected.id} {kind} at {spawn}: no sampled walk-probe link to the grid.");
                return;
            }
            var visited = new HashSet<int> { anchor };
            var pending = new Queue<int>();
            pending.Enqueue(anchor);
            while (pending.Count > 0)
                foreach (int node in Supports[pending.Dequeue()].walkTo)
                    if (InExhaustiveScope(Supports[node]) && visited.Add(node)) pending.Enqueue(node);
            Append(FormattableString.Invariant($"SPAWN-SAMPLED {selected.id} {kind} feet={floor.point:F3} node={anchor} groups={visited.Select(Root).Distinct().Count()} directedSupports={visited.Count}/{Supports.Count}"));
            if (actorCases) PlanActorTrials(kind, floor, anchor);
        }

        static int RefineSpawn(string kind, RaycastHit floor, int coarseAnchor)
        {
            int localAnchor = coarseAnchor >= 0 && Vector3.Distance(floor.point, Supports[coarseAnchor].feet) < .035f ?
                coarseAnchor : AddSupport(floor, -1, -1, true);
            if (coarseAnchor >= 0 && coarseAnchor != localAnchor)
            {
                RecordLink(coarseAnchor, localAnchor, Probe(Supports[coarseAnchor].feet, floor.point));
                RecordLink(localAnchor, coarseAnchor, Probe(floor.point, Supports[coarseAnchor].feet));
            }
            int accepted = 0;
            foreach (float distance in LocalProbeRadii)
                for (int direction = 0; direction < 8; direction++)
                {
                    float angle = direction * Mathf.PI / 4;
                    Vector3 expected = floor.point + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance;
                    if (!Physics.Raycast(expected + Vector3.up * .3f, Vector3.down, out var target, .6f,
                            mask, QueryTriggerInteraction.Ignore) || target.normal.y < slope ||
                        !AboveWaterForProfile(target.point) || !Clearance(target))
                        continue;
                    string outbound = Probe(floor.point, target.point);
                    if (outbound != "walk-sampled") continue;
                    int candidate = AddSupport(target, -1, -1, true);
                    accepted++;
                    RecordLink(localAnchor, candidate, outbound);
                    RecordLink(candidate, localAnchor, Probe(target.point, floor.point));
                }
            Append($"SPAWN LOCAL {selected.id} {kind} groundedAnchor={localAnchor} verifiedOutwardProbes={accepted}/16 radius=1.3m. Raster connectivity elsewhere remains unresolved.");
            return localAnchor;
        }

        static bool AboveWaterForProfile(Vector3 feet)
        {
            if (feet.y > world.WaterHeight(feet) + skin) return true;
            // Walkable islands can support survivors with feet below the waterline.
            var view = feet + Vector3.up * standingViewHeight;
            return walkableIsland && view.y > world.WaterHeight(view) + .25f;
        }

        static void RecordLink(int from, int to, string status)
        {
            LinkRows.Add($"{selected.id},{from},{to},{status},{Scenario}");
            if (status == "walk-sampled" || status == "player-walk")
            {
                Supports[from].walkTo.Add(to);
                Supports[Root(from)].group = Root(to);
                walkProbes++;
            }
            else unresolvedLinks++;
        }

        static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

        static string PathOf(Transform node) =>
            node.parent ? PathOf(node.parent) + "/" + node.name : node.name;

        static void Append(string line) => File.AppendAllText(Report, line + "\n");

        static void FinishMap()
        {
            if (LongActorReplay)
                FinishPinnedOutcomes(Requested()[SessionState.GetInt(Index, 0)],
                    "The current map could not verify an exact directed sample and complete this replay.");
            RestoreMovingObjective();
            RestoreRouteObjectiveFilter();
            EditorApplication.update -= Tick;
            SessionState.SetBool(FinishedMap, true);
            EditorApplication.ExitPlaymode();
        }
    }
}
