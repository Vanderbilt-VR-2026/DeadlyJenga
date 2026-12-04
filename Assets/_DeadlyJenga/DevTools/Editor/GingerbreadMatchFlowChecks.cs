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
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Normal match flow with the Blender physics import of Gingerbread Kingdom switched on:
    // Lobby.unity -> lobby match settings (Gingerbread, demo) -> Launch -> a real round in Game.unity.
    // Checks spawn, a fall onto the lethal snow floor, respawn, collapse through gameplay forces, materials,
    // and that the round keeps playing. Every wait counts game time, with a real-time cap.
    // Run: DeadlyJenga.DevTools.Editor.GingerbreadMatchFlowChecks.Run
    [InitializeOnLoad]
    public static partial class GingerbreadMatchFlowChecks
    {
        const string Key = "GingerbreadMatchFlowChecks", MapId = "mode-gingerbread-kingdom";
        const string NutmegWorkshop = "Nutmeg Workshop";
        static bool Imported => SessionState.GetBool(Key + "Import", true);
        static bool VisualOnly => SessionState.GetBool(Key + "VisualOnly", false);
        static bool RenderAudit => SessionState.GetBool(Key + "RenderAudit", false);
        static bool UseProductionDefault => SessionState.GetBool(Key + "UseProductionDefault", false);
        static bool FacadeCoverage => SessionState.GetBool(Key + "FacadeCoverage", false);
        static bool FacadeOnly => SessionState.GetBool(Key + "FacadeOnly", false);
        static bool WholeCoverage => SessionState.GetBool(Key + "WholeCoverage", false);
        static bool NutmegOnly => SessionState.GetBool(Key + "NutmegOnly", false);
        static string Folder => NutmegOnly ? "Logs/Captures/GingerbreadNutmeg"
            : SessionState.GetBool(Key + "Soundscape", false) ? "Logs/Captures/GingerbreadSoundscape"
            : SessionState.GetBool(Key + "Bakery", false) ? "Logs/Captures/GingerbreadBakery"
            : FacadeCoverage ? "Logs/Captures/GingerbreadFacadeChecks"
            : WholeCoverage ? "Logs/Captures/GingerbreadWholeTownCoverage"
            : RenderAudit ? "Logs/Captures/GingerbreadRenderAudit"
            : UseProductionDefault ? "Logs/Captures/GingerbreadPlayableTown"
            : !Imported ? "Logs/Captures/GingerbreadStandardReference"
            : VisualOnly ? "Logs/Captures/GingerbreadImportedReference" : "Logs/Captures/GingerbreadMatchFlow";
        const int ExpectedBodies = 463;
        static int errors; static bool failed;
        static Camera camera;
        static string Report => RoofXr ? RoofReport : Folder + "/matchflow.txt";

        static GingerbreadMatchFlowChecks() { EditorApplication.playModeStateChanged += State; }

        public static void Run() => RunLayout(true);

        public static void RunSoundscape() => RunLayout(true, useProductionDefault: true, soundscape: true);

        public static void RunBakeryReview() => RunLayout(true, useProductionDefault: true, bakery: true);
        public static void RunNutmegStreet() => RunLayout(true, useProductionDefault: true, nutmegOnly: true);

        public static void RunWinterReview() => RunLayout(true, renderAudit: true, useProductionDefault: true, bakery: true);

        public static void RunPlayableTown() => RunLayout(true, useProductionDefault: true);

        public static void RunWholeTownCoverage() => RunLayout(true, useProductionDefault: true, wholeCoverage: true);

        public static void RunFacadeReproduction() => RunLayout(true, useProductionDefault: true, facadeCoverage: true, facadeOnly: true);

        public static void RunFacadeAcceptance() => RunLayout(true, useProductionDefault: true, wholeCoverage: true, facadeCoverage: true);

        public static void RunImportedReference() => RunLayout(true, visualOnly: true);

        public static void RunStandardReference() => RunLayout(false);

        public static void RunRenderAudit() => RunLayout(false, renderAudit: true);

        static void RunLayout(bool imported, bool visualOnly = false, bool renderAudit = false, bool useProductionDefault = false, bool wholeCoverage = false,
            bool facadeCoverage = false, bool facadeOnly = false, bool bakery = false, bool soundscape = false, bool nutmegOnly = false,
            bool roofXr = false)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Start in Edit Mode");
            SessionState.SetBool(Key + "Import", imported);
            SessionState.SetBool(Key + "VisualOnly", visualOnly);
            SessionState.SetBool(Key + "RenderAudit", renderAudit);
            SessionState.SetBool(Key + "UseProductionDefault", useProductionDefault);
            SessionState.SetBool(Key + "WholeCoverage", wholeCoverage);
            SessionState.SetBool(Key + "FacadeCoverage", facadeCoverage);
            SessionState.SetBool(Key + "FacadeOnly", facadeOnly);
            SessionState.SetBool(Key + "Bakery", bakery);
            SessionState.SetBool(Key + "Soundscape", soundscape);
            SessionState.SetBool(Key + "NutmegOnly", nutmegOnly);
            SessionState.SetBool(Key + "RoofXr", roofXr);
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            var layout = imported ? "Blender physics import" : "default playable layout";
            File.WriteAllText(Report, $"Gingerbread Kingdom ({layout}): Lobby.unity -> match settings -> Game.unity round\n");
            SessionState.SetBool(Key, true);
            SessionState.SetBool(Key + "FromLobby", MatchSetup.FromLobby);
            SessionState.SetBool(Key + "Local", MatchSetup.StartLocalSession);
            MatchSetup.StartLocalSession = false;
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            if (roofXr) SetRoofXrPreference();
            EditorApplication.EnterPlaymode();
        }

        static void State(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                errors = 0; failed = false; Application.logMessageReceived += Log;
                SessionState.SetBool(Key + "PriorLayoutSelection", GingerbreadKingdom.UseBlenderPhysicsTown);
                if (!UseProductionDefault)
                    GingerbreadKingdom.UseBlenderPhysicsTown = Imported;
                var go = new GameObject("Gingerbread match flow driver"); Object.DontDestroyOnLoad(go);
                go.AddComponent<GingerbreadMatchFlowDriver>().StartCoroutine(Guard());
            }
            if (state != PlayModeStateChange.EnteredEditMode) return;
            GingerbreadKingdom.UseBlenderPhysicsTown = SessionState.GetBool(Key + "PriorLayoutSelection", true);
            SessionState.SetBool(Key, false); Application.logMessageReceived -= Log;
            MatchSetup.FromLobby = SessionState.GetBool(Key + "FromLobby", false);
            MatchSetup.StartLocalSession = SessionState.GetBool(Key + "Local", false);
            int code = errors == 0 && !failed ? 0 : 2;
            if (RoofXr) RestoreRoofXrPreference();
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

        static GingerbreadKingdom Map() { var m = Services.World as GingerbreadKingdom; return m && m.BuiltFromBlender == Imported && m.Blocks.Count > 0 ? m : null; }
        // Alive = present, active and (when it has health) above zero health.
        static bool AliveNow(IPlayableCharacter p) => NetworkActors.Alive(p) && p.gameObject.activeInHierarchy && (!(p.gameObject.GetComponent<IDamageable>() is IDamageable d) || d.Health > 0);
        static IEnumerable<GingerbreadPiece> Pieces(GingerbreadKingdom map) => map.Blocks.Where(b => b).Select(b => b.GetComponent<GingerbreadPiece>()).Where(p => p);

        static IEnumerator MatchFlow()
        {
            Application.runInBackground = true; AudioListener.volume = 0;
            // 1. Lobby: choose the demo mode, then Gingerbread Kingdom, through the room's match settings.
            IslandLobby lobby = null;
            float until = Time.realtimeSinceStartup + 60;
            while (!((lobby = IslandLobby.Current) && lobby.Player != null && lobby.Room && lobby.Room.Catalog) && Time.realtimeSinceStartup < until) yield return null;
            Check(lobby && lobby.Room && lobby.Room.Catalog, "Lobby.unity loads with its match room");
            var room = lobby.Room;
            int mode = Array.FindIndex(room.Catalog.modes, m => m.id == "demo");
            int mapIndex = Array.FindIndex(room.Catalog.maps, m => m.id == MapId);
            Check(mode >= 0 && mapIndex >= 0, "Gingerbread Kingdom and the demo mode are in the lobby's match settings");
            room.SelectMode(mode);
            for (until = Time.realtimeSinceStartup + 5; room.ModeIndex != mode && Time.realtimeSinceStartup < until;) yield return null;
            room.SelectMap(mapIndex);
            for (until = Time.realtimeSinceStartup + 5; room.MapIndex != mapIndex && Time.realtimeSinceStartup < until;) yield return null;
            var setup = room.Setup; setup.population = 1; setup.hands = 0;
            setup.rules.countdownSeconds = 0; setup.rules.automaticDisasters = false;   // the Earthquake is started from the menu below
            room.ConfigureSetup(setup);
            yield return Wait(1);
            Check(room.MapIndex == mapIndex && room.ModeIndex == mode && room.CanLaunch, "Lobby match settings select Gingerbread Kingdom (demo) and can launch");
            Begin();
            room.Launch();

            // 2. Game.unity builds Gingerbread from the lobby choice with the Blender physics import.
            CastlePlaySession session = null;
            for (until = Time.realtimeSinceStartup + 120; Time.realtimeSinceStartup < until;)
            {
                session = Services.Session as CastlePlaySession;
                if (session && session.Modes && session.Player != null) break;
                yield return null;
            }
            Check(session && session.Modes && session.Player != null, "Launching from the lobby loads Game.unity with a match session");
            GingerbreadKingdom map = null;
            for (until = Time.realtimeSinceStartup + 120; !(map = Map()) && Time.realtimeSinceStartup < until;) yield return null;
            Timed("launch to built map");
            Line($"IMPORT UseBlenderPhysicsTown={GingerbreadKingdom.UseBlenderPhysicsTown} BuiltFromBlender={(map ? map.BuiltFromBlender : false)} bodies={(map ? map.Blocks.Count : 0)} map={MatchSetup.MapId} layout={(map ? map.SaveLayout() : "none")}");
            Check(map, "Game.unity builds the requested Gingerbread layout");
            if (Imported)
                Check(map.Blocks.Count == ExpectedBodies, $"Blender import has {ExpectedBodies} bodies");
            else
                Check(map.SaveLayout() == "gingerbread-kingdom-v2", "Game.unity selected the default Gingerbread layout");
            for (until = Time.realtimeSinceStartup + 60; session.Modes.Frame.phase != RoundPhase.Playing && Time.realtimeSinceStartup < until;) yield return null;
            Check(session.Modes.Frame.phase == RoundPhase.Playing, $"A real {session.Modes.Rules.mode} round is playing");
            session.SetMenu(false); if (session.Social != null) session.Social.VoiceEnabled = false;
            if (RoofXr)
            {
                yield return Wait(4);
                yield return DiagnoseRoofXr(session, map);
                yield break;
            }
            if (SessionState.GetBool(Key + "Soundscape", false))
            {
                yield return CheckVillageSounds(session, map);
                yield break;
            }
            camera = new GameObject("Gingerbread match camera").AddComponent<Camera>();
            camera.allowHDR = true;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            camera.enabled = false; camera.farClipPlane = 500; camera.nearClipPlane = .05f;
            int jointsStart = map.GetComponentsInChildren<FixedJoint>().Length;
            Line($"MATCH mode={session.Modes.Rules.mode} bodies={map.Blocks.Count} joints={jointsStart} starting overlaps ignored={map.StartingOverlapCount} bots={session.SurvivorBots?.Members?.Count() ?? 0}");
            // Stand: 10 s of game time untouched (glue calibrates after 2.5 s).
            var standStart = map.Blocks.Select(b => b.position).ToArray();
            Begin(); yield return Wait(10); Timed("untouched stand");
            if (NutmegOnly)
            {
                yield return ReviewEaves(session, map, NutmegWorkshop);
                yield break;
            }
            var standTravel = map.Blocks.Select((b, i) => (d: Vector3.Distance(b.position, standStart[i]), drop: standStart[i].y - b.position.y)).ToList();
            int standJoints = map.GetComponentsInChildren<FixedJoint>().Length;
            Line($"STAND dropped>0.5m={standTravel.Count(t => t.drop > .5f)} maxTravel={standTravel.Max(t => t.d):F3}m joints={standJoints} of {jointsStart}");
            bool settled = standTravel.Count(t => t.drop > .5f) == 0 &&
                standTravel.Max(t => t.d) < 1 && standJoints >= jointsStart * .97f;
            const string StandCheck = "Town stands untouched for 10 game s in the round (no body drops 0.5 m, max travel under 1 m, 97% of glue kept)";
            if (!settled)
                for (int i = 0; i < standTravel.Count; i++)
                    if (standTravel[i].drop > .5f || standTravel[i].d >= 1)
                        Line($"STAND MOVED {map.Blocks[i].name} from {standStart[i]} to {map.Blocks[i].position}");
            if (!VisualOnly && !UseProductionDefault) Check(settled, StandCheck);
            Materials(map);
            if (!Imported)
            {
                var playerCamera = session.Player.ViewCamera;
                Check(playerCamera, "The default map has a live survivor camera");
                if (!RenderAudit)
                {
                    Overview("10-standard-overview");
                    Shot("11-standard-player-eye", playerCamera.transform.position, new Vector3(0, 3, -8), 65);
                    Shot("12-standard-clock-court", new Vector3(-4.4f, 1.6f, -8), new Vector3(0, 2, -8), 70);
                }
                CheckDefaultClockCourt(map);
            }
            else
            {
                Views(map, "intact");
                if (FacadeCoverage || SessionState.GetBool(Key + "Bakery", false))
                {
                    Shot("shoveled-walk-player-eye", map.transform.TransformPoint(new Vector3(.1f, 1.62f, -22.9f)),
                        map.transform.TransformPoint(new Vector3(-.25f, .12f, -20.56f)), 67);
                    ShopWindow(map, "shop-sugarplum-grocer", new Vector3(-15.4f, 1.18f, -22.29f), new Vector3(.963f, 0, -.269f));
                    ShopWindow(map, "shop-holly-and-hearth", new Vector3(.45f, 1.61f, -10.8f), new Vector3(.319f, 0, -.948f));
                }
                if (UseProductionDefault)
                {
                    if (!FacadeOnly) AuditActiveTown(map);
                    if (WholeCoverage) AuditWholeTown(map, "intact");
                    Check(settled, StandCheck);
                }
            }
            if (SessionState.GetBool(Key + "Bakery", false))
            {
                var bell = map.GetComponentsInChildren<Rigidbody>().FirstOrDefault(rb => rb.name.Contains("body 00052") && rb.name.Contains("belfry"));
                if (bell) Shot("16-sugar-bell", bell.worldCenterOfMass + new Vector3(3, -.85f, -5.0f), bell.worldCenterOfMass, 58);
                BigBen("17-clock-from-rooftops");
                CheckWindowCollection(map);
                CheckFinishMaps(map.GetComponentsInChildren<MeshRenderer>(), map.SafeSpawnPoint());
                if (RenderAudit)
                {
                    var outside = map.SafeSpawnPoint() + Vector3.up * 1.6f;
                    var weather = map.GetComponent<DeadlyJenga.CandyArt.KingdomSnowfall>();
                    var roof = map.Blocks.Single(b => b.name == WorkshopRoof);
                    var cap = roof.GetComponentsInChildren<Collider>().First(FindSurface);
                    var under = cap.bounds.center - Vector3.up * (cap.bounds.extents.y + .3f);
                    Check(weather && !weather.HasOpenSky(under) && weather.HasOpenSky(outside + Vector3.up * 40),
                        "The workshop roof blocks new flakes and open sky admits them");
                    var flakes = weather.GetComponentInChildren<ParticleSystem>();
                    Check(flakes && flakes.particleCount > 0 && flakes.collision.enabled && flakes.collision.enableDynamicColliders,
                        "Snow is falling with moving roof collision enabled");
                    var score = Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)
                        .FirstOrDefault(a => a.clip && a.clip.name == "SnowfallOverTheGables" && a.isPlaying);
                    Check(score && score.loop && score.timeSamples > 0 && Mathf.Abs(score.clip.length - 120) < .1f,
                        "The full two-minute Gingerbread score is playing and looping");
                    Shot("winter-mountain-village", outside, map.transform.TransformPoint(new Vector3(-53, 7,-109)), 58);
                    Shot("winter-city", map.transform.TransformPoint(new Vector3(21,9,-12)), map.transform.TransformPoint(new Vector3(99,9,-10)), 62);
                    var north = map.transform.TransformPoint(new Vector3(0, 34, 113));
                    var ray = new Ray(map.transform.TransformPoint(new Vector3(6.63f, 75, 34.66f)), Vector3.down);
                    Check(Physics.Raycast(ray, out var keepRoof, 90, 1 << Layers.Block, QueryTriggerInteraction.Ignore),
                        "Northern vista camera has a physical castle rooftop beneath it");
                    Shot("winter-kingdom", keepRoof.point + Vector3.up * 1.6f, north, 56);
                    Check(map.Blocks.All(b => b && !b.isKinematic && b.GetComponentsInChildren<Collider>()
                        .Any(c => c.enabled && !c.isTrigger && c.attachedRigidbody == b)), "Every production piece has a dynamic body and a bonded solid collider");
                    Check(AliveNow(session.Player) && OnFloor(session.Player.transform.position, out _), "The actual lobby survivor spawns alive on solid ground");
                    yield return AuditRenderTiers(map, outside);
                    yield return WalkTownStreet(session, map);
                    yield return FallAndRespawn(session, map, map.WaterHeight(map.Center));
                }
                yield return ReviewEaves(session, map);
                yield break;
            }
            if (FacadeCoverage)
            {
                yield return AuditFacades(session, map);
                if (FacadeOnly) yield break;
            }
            SpillCount(map, "intact");
            if (VisualOnly || !Imported)
            {
                var ground = map.GetComponentsInChildren<MeshRenderer>();
                Check(ground.Any(r => r.name == "Ground window spill" && r.enabled && r.sharedMaterial.shader.isSupported),
                    "The Gingerbread ground pools render with a supported shader");
                Check(ground.Any(r => r.sharedMaterials.Any(m => m && m.name == "Moonlit Snow" &&
                        m.mainTexture && m.mainTexture.name == "Moonlit snow surface")),
                    "The Moonlit Sugar snow surface is assigned on the selected map layout");
                var windowField = Shader.GetGlobalTexture("_KingdomWindowField") as Texture3D;
                var surfaceShader = Shader.Find("DeadlyJenga/Gingerbread Kingdom/Surface");
                Check(windowField && Shader.GetGlobalFloat("_KingdomWindowStrength") > 0 &&
                    surfaceShader && surfaceShader.isSupported && !ShaderUtil.ShaderHasError(surfaceShader),
                    "The Gingerbread surface shader and directional window field loaded");
                CheckFinishMaps(ground, map.SafeSpawnPoint());
                CheckWinterSky();
            }
            if (RenderAudit) yield return AuditRenderTiers(map, session.Player.ViewCamera.transform.position);
            if (VisualOnly)
            {
                // An unstable piece still fails the fixture, but retain the frames for art review.
                Check(settled, StandCheck);
                yield break;
            }

            // 3. Spawn where the round put the survivor, then a fall onto the lethal snow floor and the respawn.
            float water = map.WaterHeight(map.Center);
            var player = session.Player;
            Vector3 spawned = player.transform.position;
            bool spawnOnFloor = OnFloor(spawned, out var spawnFloor);
            Check(AliveNow(player) && spawned.y > water + .2f && spawnOnFloor,
                $"Survivor spawns alive on a floor ({spawned} on {spawnFloor})");
            if (UseProductionDefault) yield return WalkTownStreet(session, map);
            if (WholeCoverage) yield return AuditUpperRoutes(session, map);
            Begin(); yield return FallAndRespawn(session, map, water); Timed("elimination and respawn");

            if (!Imported)
            {
                int bodies = map.Blocks.Count;
                int revision = map.Revision;
                map.Rebuild();
                Check(!map.BuiltFromBlender && map.Blocks.Count == bodies && map.Revision == revision + 1,
                    "Reset rebuilds the default layout with the same body count");
                yield break;
            }

            // 4. Collapse through gameplay forces: hand pulls on Big Ben's supports, blaster volleys up both towers,
            // then the round's own Earthquake from the disasters menu.
            if (UseProductionDefault)
            {
                var localHand = session.Hand != null ? session.Hand.gameObject : camera.gameObject;
                yield return DropWestBridge(map, localHand);
                if (FacadeCoverage) yield return PullRepairedTowerWall(map, localHand);
                int revision = map.Revision;
                map.Rebuild();
                yield return Wait(4);
                Check(map.BuiltFromBlender && map.Blocks.Count == ExpectedBodies && map.Revision == revision + 1,
                    "Reset restores all imported bodies after the local collapse");
            }

            var ben = Pieces(map).Where(p => p.name.StartsWith("Big Ben")).ToList();
            var keep = Pieces(map).Where(p => p.name.StartsWith("Great keep")).ToList();
            Check(ben.Count > 0 && keep.Count > 0, $"Big Ben ({ben.Count}) and castle keep ({keep.Count}) pieces present");
            var benTop = ben.OrderByDescending(p => p.Body.position.y).First().Body; float benTopY = benTop.position.y;
            var keepTop = keep.OrderByDescending(p => p.Body.position.y).First().Body; float keepTopY = keepTop.position.y;
            var before = map.Blocks.Select(b => b.position).ToArray();
            int jointsBefore = map.GetComponentsInChildren<FixedJoint>().Length;
            var hand = session.Hand != null ? session.Hand.gameObject : camera.gameObject;
            Begin();
            foreach (var piece in ben.OrderBy(p => p.Body.worldCenterOfMass.y).Take(4))
            {
                var grab = piece.Body.worldCenterOfMass;
                Check(piece.TryStartGrab(hand, grab), "hand grabs Big Ben support " + piece.name);
                for (float start = Time.time, cap = Time.realtimeSinceStartup + 60; Time.time - start < 1.5f && Time.realtimeSinceStartup < cap;)
                { piece.Hold(grab + Vector3.back * Mathf.Min(6, (Time.time - start) * 4)); yield return null; }
                piece.Release();
                Line($"  pulled {piece.name} moved {Vector3.Distance(grab, piece.Body.worldCenterOfMass):F2} m");
            }
            Timed("hand pulls");
            var benBase = ben.OrderBy(p => p.Body.worldCenterOfMass.y).First().Body.worldCenterOfMass; benBase.y = 1.2f; benBase += Vector3.back * 2.5f;
            var keepBase = keep.OrderBy(p => p.Body.worldCenterOfMass.y).First().Body.worldCenterOfMass + Vector3.back * 2.5f;
            Begin();
            for (int shot = 0; shot < 6; shot++)
            {
                Blast(map, benBase, hand); Blast(map, keepBase, hand);
                Blast(map, new Vector3(benBase.x, 12, benBase.z), hand); Blast(map, new Vector3(benBase.x, 22, benBase.z), hand);
                Blast(map, keepBase + Vector3.up * 10, hand); Blast(map, keepBase + Vector3.up * 20, hand);
                yield return Wait(.5f);
            }
            Timed("blaster volleys");
            // Players keep shooting the keep until it comes down: up to 12 more volleys up its height.
            Begin(); int extra = 0;
            while (keepTopY - keepTop.position.y < 1 && extra < 12)
            {
                Blast(map, keepBase, hand); Blast(map, keepBase + Vector3.up * 10, hand); Blast(map, keepBase + Vector3.up * 20, hand);
                extra++; yield return Wait(.5f);
            }
            yield return Wait(2);
            Line($"KEEP extra volleys until the keep top dropped 1 m: {extra} (drop {keepTopY - keepTop.position.y:F2} m)");
            Timed("keep volleys");
            if (WholeCoverage && keepTopY - keepTop.position.y < 1)
                yield return PullKeepCarrier(map, hand);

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
                for (until = Time.realtimeSinceStartup + 300; ended < 0 && Time.time - started < 10 && Time.realtimeSinceStartup < until;) yield return null;
                Overview("20-mid-collapse-overview"); Street("21-mid-collapse-street");
                for (until = Time.realtimeSinceStartup + 600; ended < 0 && Time.realtimeSinceStartup < until;) yield return null;
            }
            finally { GameEvents.HazardStarted -= OnStart; GameEvents.HazardEnded -= OnEnd; }
            Timed("match earthquake");
            if (ended < 0) demo.Run(DemoCommand.StopDisasters);
            Check(ended >= 0, "The Earthquake ends on its own in game time");
            yield return Wait(3);

            int fell = map.Blocks.Select((b, i) => b && Vector3.Distance(b.position, before[i]) > 1 ? 1 : 0).Sum();
            int broken = jointsBefore - map.GetComponentsInChildren<FixedJoint>().Length;
            float benDrop = benTopY - benTop.position.y, keepDrop = keepTopY - keepTop.position.y;
            Line($"COLLAPSE fell>1m={fell} of {before.Length} jointsBroken={broken} of {jointsBefore} bigBenTopDrop={benDrop:F2}m keepTopDrop={keepDrop:F2}m");
            Views(map, "post-collapse"); SpillCount(map, "post-collapse"); BigBen("34-post-collapse-bigben");
            if (FacadeCoverage)
                Shot("34b-fallen-clock-from-west", new Vector3(-22, 4, -35), new Vector3(-8, 7, -16), 67);
            Castle("35-post-collapse-castle");
            Check(fell >= 20 && broken >= 20, "Gameplay forces collapse the town (20+ bodies fall over 1 m, 20+ glue joints break)");
            const string towers = "Big Ben and the castle keep both come down (top drop over 1 m)";
            if (WholeCoverage) AuditCheck(benDrop > 1 && keepDrop > 1, towers);
            else Check(benDrop > 1 && keepDrop > 1, towers);
            Check(session.Modes.Frame.phase == RoundPhase.Playing, $"The round is still Playing after the collapse ({session.Modes.Frame.phase})");
            if (WholeCoverage)
            {
                int revision = map.Revision;
                map.Rebuild();
                yield return Wait(4);
                Check(map.Blocks.Count == ExpectedBodies && map.Revision == revision + 1,
                    "Second reset restores the production town after the broad collapse");
                var spawn = map.SafeSpawnPoint();
                Check(spawn.y > map.WaterHeight(spawn) + .2f && OnFloor(spawn, out _),
                    "Second reset restores a safe street spawn contact");
                AuditWholeTown(map, "second-reset");
            }
            Check(errors == 0, "No runtime errors during the lobby-to-match run");
            Line("Desktop editor only; two-player and Quest not verified.");
        }

        [Serializable] sealed class EaveLayout { public EaveRoute[] sideClimbs; }
        [Serializable] sealed class EaveRoute { public string body, house, marker; public Vector3 eave, outward, landing, roofSample; }

        static IEnumerator CheckVillageSounds(CastlePlaySession session, GingerbreadKingdom map)
        {
            var ear = session.Player.ViewCamera;
            var hearth = map.Blocks.First(b => b.name.StartsWith("Holly & Hearth") && b.name.Contains("joined shell"));
            var bell = map.Blocks.First(b => b.name.Contains("belfry") && b.name.EndsWith("body 00052"));
            var heard = new HashSet<string>();
            session.Player.Place(map.transform.TransformPoint(new Vector3(-2, .5f, -14)), Quaternion.identity);
            var voices = DeadlyJenga.CandyAudio.CandyAudioEngine.Instance.GetComponentsInChildren<AudioSource>();
            float end = Time.time + 125, timeout = Time.realtimeSinceStartup + 350;
            while (Time.time < end && Time.realtimeSinceStartup < timeout && heard.Count < 5)
            {
                foreach (var voice in voices)
                {
                    if (!voice.isPlaying || !voice.clip || voice.timeSamples <= 0 || voice.volume <= 0) continue;
                    string clip = voice.clip.name;
                    if (heard.Contains(clip)) continue;
                    bool matched = clip switch
                    {
                        "GingerPineWind" => voice.loop && voice.spatialBlend == 0,
                        "GingerTavernHearth" => voice.loop && voice.spatialBlend == 1 &&
                            Vector3.Distance(voice.transform.position, hearth.position) < 1,
                        "GingerClockToll" => !voice.loop && voice.spatialBlend == 1 &&
                            Vector3.Distance(voice.transform.position, bell.worldCenterOfMass) < 2,
                        "GingerEaveSlip" => !voice.loop && voice.spatialBlend == 1 &&
                            Vector3.Distance(voice.transform.position, ear.transform.position) < 22,
                        "SnowfallOverTheGables" => voice.loop && voice.spatialBlend == 0,
                        _ => false
                    };
                    if (matched) { heard.Add(clip); Line("PASS Active match voice " + clip + " at " + voice.transform.position); }
                }
                yield return null;
            }
            Check(heard.Count == 5, "All four authored ambience cues and score play in the village; observed " + string.Join(", ", heard));
        }

        static IEnumerator ReviewEaves(CastlePlaySession session, GingerbreadKingdom map, string address = null)
        {
            var routes = JsonUtility.FromJson<EaveLayout>(Resources.Load<TextAsset>("GingerbreadPhysicsTown").text).sideClimbs;
            if (address != null) routes = routes.Where(route => route.house == address).ToArray();
            var survivor = session.Survivor();
            var saved = (position: survivor.transform.position, rotation: survivor.transform.rotation);
            var previous = survivor.InputDriver;
            bool driven = survivor.externallyDriven, suspended = survivor.InputSuspended;
            try
            {
                var houses = routes.GroupBy(route => route.house).ToArray();
                var blocks = map.GetComponentsInChildren<BoxCollider>();
                survivor.externallyDriven = true;
                survivor.InputDriver = null;
                var successfulStreet = new Dictionary<string, (BoxCollider cap, Vector3 crest, Vector3 face)>();
                foreach (var route in routes.Where(r => r.roofSample != Vector3.zero))
                {
                    // Adjacent addresses can share one imported roof body. Check the original tile inside
                    // the authored footprint as well as the marked climb face on this building.
                    var point = map.transform.TransformPoint(route.roofSample);
                    var tile = Physics.RaycastAll(point + Vector3.up * .8f, Vector3.down, 1.6f, 1 << Layers.Block,
                            QueryTriggerInteraction.Ignore)
                        .Where(hit => hit.rigidbody && hit.normal.y > .25f && hit.normal.y < .995f)
                        .OrderBy(hit => Mathf.Abs(hit.point.y - point.y)).FirstOrDefault();
                    Check(tile.collider && Mathf.Abs(tile.point.y - point.y) < .50f,
                        $"Original pitched roof meets the gutter at {route.house} on {tile.rigidbody?.name} in its own footprint");
                }
                int streetPass = 0, eavePass = 0;
                var streetOptions = address == null ? new[] { false, true } : new[] { true };
                foreach (var house in houses)
                {
                    foreach (bool street in streetOptions)
                    {
                        bool arrived = false;
                        foreach (var route in house)
                        {
                            var intended = map.transform.TransformPoint(route.landing);
                            var cap = blocks.FirstOrDefault(c => c.name == route.marker && c.enabled && c.attachedRigidbody);
                            if (!cap) continue;
                            var normal = cap.transform.forward;
                            var lip = cap.transform.TransformPoint(new Vector3(0, cap.size.y/2, cap.size.z/2));
                            if (lip.y < intended.y - .65f)
                            {
                                Line($"Eave below its authored level on {house.Key}: {lip.y:F2} vs {intended.y:F2}");
                                continue;
                            }
                            bool chimney = cap.name.IndexOf("chimney", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                cap.name.StartsWith("Wafer rainspout", StringComparison.Ordinal);
                            foreach (int side in chimney ? new[] { 0, -1, 1 } : new[] { 0 })
                            {
                                foreach (float shift in new[] { 0f, -.20f, .20f })
                                {
                                    var face = side == 0 ? normal : side * cap.transform.right;
                                    var across = Vector3.Cross(Vector3.up, face).normalized;
                                    var crest = side == 0 ? lip : cap.transform.TransformPoint(
                                        new Vector3(side * cap.size.x * .5f, cap.size.y * .5f, .09f));
                                    crest += across * shift;
                                    arrived = ClimbFromSide(survivor, map, cap, house.Key, street, crest, face);
                                    if (arrived && street)
                                        successfulStreet[house.Key] = (cap, cap.transform.InverseTransformPoint(crest),
                                            cap.transform.InverseTransformDirection(face));
                                    if (arrived) break;
                                }
                                if (arrived) break;
                            }
                            if (arrived) break;
                        }
                        if (arrived && street) streetPass++;
                        if (arrived && !street) eavePass++;
                    }
                    // A settled snapshot gives each address the same intact structure. All input still runs
                    // through the live survivor motor, CharacterController, real colliders and normal vault.
                }
                yield return null;
                Line($"CLIMB TOTAL eave={eavePass}, street={streetPass}, addresses={houses.Length}");
                if (address != null)
                {
                    bool found = successfulStreet.TryGetValue(address, out var path);
                    Check(found,
                        $"Real survivor reaches the supported roof from the street at {address}");
                    if (found)
                        yield return LiveBakeryClimb(survivor, map, path.cap, address, path.crest, path.face);
                    yield break;
                }
                foreach (var house in new[] { "Holly & Hearth", "Peppermint Stack" })
                {
                    if (!successfulStreet.TryGetValue(house, out var path)) continue;
                    yield return LiveBakeryClimb(survivor, map, path.cap, house, path.crest, path.face);
                }
                Check(eavePass == 44 && streetPass == 44 && houses.Length == 44,
                    $"Real survivor reaches the supported roof on {eavePass}/44 final eaves and {streetPass}/44 street-to-roof routes");
            }
            finally
            {
                survivor.InputDriver = previous;
                survivor.externallyDriven = driven;
                survivor.InputSuspended = suspended;
                survivor.Place(saved.position, saved.rotation);
            }
        }

        static bool ClimbFromSide(CastleSurvivor survivor, GingerbreadKingdom map, BoxCollider cap,
            string house, bool street, Vector3 crest, Vector3 face)
        {
            var start = crest + face * (survivor.Capsule.radius + .04f);
            start.y = street ? map.transform.position.y + .16f : crest.y - 1.35f;
            survivor.Place(start, Quaternion.LookRotation(-face));
            survivor.InputSuspended = false;
            bool held = false, vaulted = false, arrived = false;
            float peak = start.y;
            int lastGain = 0;
            string support = "";
            for (int step = 0; step < (street ? 1100 : 320); step++)
            {
                survivor.Simulate(Vector2.up, false, .02f, !survivor.Vaulting);
                var feet = survivor.transform.position;
                held |= survivor.Climbing;
                vaulted |= survivor.Vaulting;
                if (feet.y > peak + .02f) { peak = feet.y; lastGain = step; }
                if (step - lastGain > 115 && !survivor.Vaulting) break;
                if ((!held && !vaulted) || !survivor.Grounded || feet.y < crest.y - .22f ||
                    !Physics.Raycast(feet + Vector3.up * .18f, Vector3.down, out var floor, .50f,
                        1 << Layers.Block, QueryTriggerInteraction.Ignore)) continue;
                support = floor.rigidbody ? floor.rigidbody.name : floor.collider.name;
                if (floor.rigidbody != cap.attachedRigidbody || Vector3.Dot(feet - crest, -face) < .025f) continue;
                arrived = true;
                break;
            }
            if (house == NutmegWorkshop && street)
            {
                var feet = survivor.transform.position;
                var host = cap.attachedRigidbody;
                var hasFloor = Physics.Raycast(feet + Vector3.up * .18f, Vector3.down, out var hit,
                    1.2f, (1 << Layers.Block) | (1 << Layers.Surface), QueryTriggerInteraction.Ignore);
                var floorName = hasFloor ? hit.collider.name : "none";
                Line($"NUTMEG marker={cap.name} host={host.name} hostPos={host.position:F3} hostRot={host.rotation.eulerAngles:F2} start={start:F3} crest={crest:F3} face={face:F3} grounded={survivor.Grounded} inward={Vector3.Dot(feet - crest, -face):F3} floor={floorName} floorBody={hit.rigidbody?.name} floorDistance={hit.distance:F3}");
            }
            Line($"{(street ? "STREETCLIMB" : "EAVE")} {house} | {cap.name} | landed={arrived}, grip={held}, vault={vaulted}, feet peak={peak:F2}, lip={crest.y:F2}, end={survivor.transform.position}, status={survivor.ActionStatus}, support={support}");
            return arrived;
        }

        static IEnumerator LiveBakeryClimb(CastleSurvivor survivor, GingerbreadKingdom map, BoxCollider cap, string house, Vector3 crest, Vector3 face)
        {
            Vector3 Lip() => cap.transform.TransformPoint(crest);
            var normal = cap.transform.TransformDirection(face);
            var start = Lip() + normal * (survivor.Capsule.radius + .04f);
            start.y = map.transform.position.y + .16f;
            var drive = new StreetWalkDriver { direction = -normal, climb = true };
            survivor.Place(start, Quaternion.LookRotation(-normal));
            survivor.InputDriver = drive;
            bool latched = false, arrived = false;
            for (float end = Time.time + 22f, limit = Time.realtimeSinceStartup + 60f;
                Time.time < end && Time.realtimeSinceStartup < limit;)
            {
                survivor.InputSuspended = false;
                drive.direction = -cap.transform.TransformDirection(face);
                drive.climb = !survivor.Vaulting;
                latched |= survivor.Climbing;
                var feet = survivor.transform.position;
                if (latched && survivor.Grounded && feet.y >= Lip().y - .22f &&
                    Physics.Raycast(feet + Vector3.up * .18f, Vector3.down, out var floor, .5f, 1 << Layers.Block,
                        QueryTriggerInteraction.Ignore) && floor.rigidbody == cap.attachedRigidbody)
                {
                    arrived = true;
                    break;
                }
                yield return null;
            }
            if (arrived)
            {
                var eye = survivor.ViewCamera.transform.position;
                var clock = map.transform.TransformPoint(new Vector3(-7, 17, -13));
                var shot = house == NutmegWorkshop ? "nutmeg-roof-player-eye"
                    : house == "Peppermint Stack" ? "19-tower-roof-player-eye" : "18-tavern-roof-player-eye";
                Shot(shot, eye, clock, 72);
            }
            survivor.InputDriver = null;
            Check(arrived && drive.reads > 0, $"Live round street-to-roof climb at {house} with ordinary frame input and dynamic supports");
        }

        sealed class StreetWalkDriver : DeadlyJenga.CastleBots.ICastleSurvivorDriver
        {
            public Vector3 direction;
            public int reads;
            public bool climb;
            public DeadlyJenga.CastleBots.CastleBotCommand ReadCommand(CastleSurvivor motor, float dt)
            {
                reads++;
                return new DeadlyJenga.CastleBots.CastleBotCommand { move = direction, look = direction, climbHeld = climb };
            }
        }

        static IEnumerator WalkTownStreet(CastlePlaySession session, GingerbreadKingdom map)
        {
            var survivor = session.Survivor();
            Check(survivor, "The town route uses the real survivor motor");
            var start = survivor.transform.position;
            var direction = map.transform.TransformDirection(new Vector3(-.4f, 0, 1).normalized);
            bool driven = survivor.externallyDriven;
            bool suspended = survivor.InputSuspended;
            var driver = survivor.InputDriver;
            var route = new StreetWalkDriver { direction = direction };
            survivor.externallyDriven = true;
            survivor.InputDriver = route;
            try
            {
                // The unfocused editor can reopen its menu on any frame. Keep the fixture motor input live.
                for (float walkUntil = Time.time + 1.6f, cap = Time.realtimeSinceStartup + 60;
                    Time.time < walkUntil && Time.realtimeSinceStartup < cap &&
                    Vector3.Dot(survivor.transform.position - start, direction) < 2.5f;)
                {
                    survivor.InputSuspended = false;
                    yield return null;
                }
            }
            finally
            {
                survivor.InputDriver = driver;
                survivor.externallyDriven = driven;
                survivor.InputSuspended = suspended;
            }
            var end = survivor.transform.position;
            int mask = (1 << Layers.Block) | (1 << Layers.Surface);
            bool blocked = Physics.CapsuleCast(end + Vector3.up * .55f, end + Vector3.up * 1.2f, .23f,
                direction, out var obstacle, .8f, mask, QueryTriggerInteraction.Ignore);
            Line($"STREET inputFrames={route.reads} nearbyObstacle={(blocked ? obstacle.collider.name : "none")}");
            Check(route.reads > 5 && AliveNow(survivor) && OnFloor(end, out _) && Vector3.Dot(end - start, direction) > 2,
                $"Live survivor walks from the street spawn onto the restored town approach ({start} to {end})");
        }

        const string CoverageBody = " | coverage body ";
        const string WorkshopRoof = "Independent sloped roof slab 1.010 | body 00102";

        static readonly HashSet<string> RestoredDoorReturns = new()
        {
            "Independent walls, door returns and roof slabs.0 | body 00298",
            "Independent walls, door returns and roof slabs.0 | body 00301",
            "Independent walls, door returns and roof slabs.0 | body 00312",
            "Independent walls, door returns and roof slabs.0 | body 00322",
        };

        static void AuditActiveTown(GingerbreadKingdom map)
        {
            Check(!map.Blocks.Any(b => b.name.Contains(CoverageBody)),
                "The hidden replacement cottages do not load in the production town");
            var roof = map.Blocks.Single(b => b.name == WorkshopRoof);
            Check(roof.GetComponentInChildren<MeshRenderer>() && roof.GetComponentsInChildren<Collider>().Any(FindSurface),
                "The original Nutmeg Workshop sloped roof remains visible and solid");
            Check(RestoredDoorReturns.All(name => map.Blocks.Any(b => b.name == name)),
                "The previously repaired active doorway returns remain independent");
            var frame = RestoredFrame(map, roof);
            Shot("15-restored-workshop-roof", frame.eye, frame.target, 62);
        }

        static bool FindSurface(Collider shape)
        {
            Bounds bounds = shape.bounds;
            float distance = bounds.extents.magnitude + .5f;
            foreach (var direction in new[] { Vector3.up, Vector3.right, Vector3.forward })
                if (shape.Raycast(new Ray(bounds.center + direction * distance, -direction), out var hit, 2 * distance) &&
                    hit.distance > 0 && hit.collider == shape)
                    return true;
            return false;
        }

        static (Vector3 eye, Vector3 target) RestoredFrame(GingerbreadKingdom map, Rigidbody subject)
        {
            Bounds bounds = subject.GetComponentInChildren<MeshRenderer>().bounds;
            Vector3 target = bounds.center;
            Vector3 direction = Vector3.ProjectOnPlane(map.SafeSpawnPoint() - target, Vector3.up).normalized;
            if (direction.sqrMagnitude < .01f) direction = Vector3.back;
            float distance = Mathf.Max(9, bounds.extents.magnitude + 3);
            float eyeY = bounds.max.y + 3;
            int mask = (1 << Layers.Block) | (1 << Layers.Surface);
            Vector3 eye = target + direction * distance;
            foreach (int angle in new[] { 0, -30, 30, -60, 60, -90, 90, 120, -120, 180 })
            {
                eye = target + Quaternion.AngleAxis(angle, Vector3.up) * direction * distance;
                eye.y = eyeY;
                if (Physics.CheckSphere(eye, .3f, mask, QueryTriggerInteraction.Ignore)) continue;
                if (!Physics.Linecast(eye, target, out var hit, mask, QueryTriggerInteraction.Ignore) ||
                    hit.collider.attachedRigidbody == subject) return (eye, target);
            }
            return (eye, target);
        }

        // Drop the survivor onto the lethal snow floor beside the town: eliminated, then respawned alive on a floor for 3 s.
        static IEnumerator FallAndRespawn(CastlePlaySession session, GingerbreadKingdom map, float water)
        {
            var player = session.Player;
            bool died = false;
            void OnDeath(GameObject who, GameObject source) { if (who == player.gameObject) died = true; }
            GameEvents.Eliminated += OnDeath;
            try
            {
                var drop = map.transform.TransformPoint(new Vector3(95, -7, 0));
                player.Place(drop, Quaternion.identity);
                for (float end = Time.time + 8, cap = Time.realtimeSinceStartup + 120; Time.time < end && Time.realtimeSinceStartup < cap && !died;) yield return null;
                Check(died, $"Falling onto the snow floor below the town eliminates the survivor (water {water:F2})");
                float waited = 0;
                for (float end = Time.time + 20, cap = Time.realtimeSinceStartup + 240; Time.time < end && Time.realtimeSinceStartup < cap; waited += Time.deltaTime)
                {
                    var p = session.Player;
                    if (AliveNow(p) && p.transform.position.y > water + .2f &&
                        Vector3.ProjectOnPlane(p.transform.position - drop, Vector3.up).magnitude > 5) break;
                    yield return null;
                }
                yield return Wait(.5f);
                var back = session.Player; Vector3 landed = back.transform.position;
                Line($"RESPAWN after {waited:F1} game s at {landed}");
                died = false;
                yield return Wait(3);
                bool alive = AliveNow(back);
                bool floor = OnFloor(back.transform.position, out var under);
                Line($"RESPAWN alive={alive} now={back.transform.position} floor={under} eliminatedAgain={died}");
                Check(alive && !died && floor && landed.y > water + .2f, "Survivor respawns alive on a floor and stays alive for 3 s");
            }
            finally { GameEvents.Eliminated -= OnDeath; }
        }

        static bool OnFloor(Vector3 feet, out string name)
        {
            bool hit = Physics.SphereCast(feet + Vector3.up * .6f, .2f, Vector3.down, out var info, 1.5f, ~(1 << Layers.Survivor), QueryTriggerInteraction.Ignore) && info.normal.y > .7f;
            name = hit ? info.collider.name : "nothing";
            return hit;
        }

        // One blaster shot: the same push and falloff MatchModeRuntime.Blaster gives every block in range.
        static void Blast(GingerbreadKingdom map, Vector3 point, GameObject source)
        {
            const float radius = 6;
            foreach (var p in Pieces(map))
            {
                var delta = p.Body.worldCenterOfMass - point; float distance = delta.magnitude;
                if (distance > radius) continue;
                p.Push((delta.normalized + Vector3.up * .2f) * Mathf.Lerp(4, 1, distance / radius), source);
            }
        }

        // Realtime point lights are costly on Quest: log how many window-spill lights exist and how many are on.
        static void SpillCount(GingerbreadKingdom map, string label)
        {
            var lights = map.GetComponentsInChildren<Light>(true).Where(l => l.type == LightType.Point).ToList();
            int pools = map.GetComponentsInChildren<MeshRenderer>().Count(r => r.name == "Ground window spill" && r.enabled);
            Line($"SPILL {label}: point lights={lights.Count} enabled={lights.Count(l => l.enabled && l.gameObject.activeInHierarchy)} ground pools={pools} (desktop)");
        }

        static void CheckDefaultClockCourt(GingerbreadKingdom map)
        {
            var clock = map.transform.Find("Sugar valley/Clock Court | Gingerbread Big Ben");
            Check(clock && clock.GetComponentInChildren<MeshFilter>(), "Default Clock Court tower renders");
            foreach (var direction in new[] { clock.right, clock.forward })
            {
                var center = clock.position + clock.up * .85f;
                Check(!Physics.Raycast(center - direction * 2.25f, direction, 4.5f, ~0, QueryTriggerInteraction.Ignore),
                    "Clock Court remains clear along " + direction);
            }
        }

        static void Materials(GingerbreadKingdom map)
        {
            var renderers = map.GetComponentsInChildren<MeshRenderer>();
            int bad = renderers.Count(r => r.sharedMaterials.Any(m => !m || !m.shader || !m.shader.isSupported || m.shader.name.Contains("Error")));
            int empty = map.GetComponentsInChildren<MeshFilter>().Count(f => !f.sharedMesh || f.sharedMesh.vertexCount == 0);
            // The authored coverage audit checks actual surface bindings for the production fixture.
            int minimum = Imported ? map.Blocks.Count : 0;
            Check(renderers.Length > minimum && bad == 0 && empty == 0, $"rendered materials in the match: {renderers.Length} renderers, {bad} bad materials, {empty} empty meshes");
        }

        static IEnumerator AuditRenderTiers(GingerbreadKingdom map, Vector3 survivorEye)
        {
            var desktop = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(ProjectPath.Find("PC_RPAsset.asset"));
            var mobile = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(ProjectPath.Find("Mobile_RPAsset.asset"));
            Check(desktop && mobile, "Both shipping render pipeline assets are available");
            var oldPipeline = QualitySettings.renderPipeline;
            try
            {
                foreach (var (tier, pipeline) in new[] { ("desktop", desktop), ("mobile", mobile) })
                {
                    QualitySettings.renderPipeline = pipeline;
                    yield return null;
                    Check(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == pipeline, "The " + tier + " pipeline is active");
                    var data = camera.GetUniversalAdditionalCameraData();
                    bool desktopTier = pipeline == desktop;
                    camera.allowHDR = desktopTier && pipeline.supportsHDR;
                    data.renderPostProcessing = desktopTier;
                    Line($"RENDER {tier} api={SystemInfo.graphicsDeviceType} target={EditorUserBuildSettings.activeBuildTarget} hdr={camera.allowHDR} stereo={camera.stereoEnabled}");
                    Materials(map);
                    CheckWinterSky();
                    Overview("audit-" + tier + "-overview");
                    Shot("audit-" + tier + "-survivor", survivorEye, new Vector3(0, 3, -8), 65);
                    Shot("audit-" + tier + "-clock-court", new Vector3(-4.4f, 1.6f, -8), new Vector3(0, 2, -8), 70);
                    foreach (string view in new[] { "overview", "survivor", "clock-court" })
                        AuditPixels("audit-" + tier + "-" + view);
                }
            }
            finally
            {
                QualitySettings.renderPipeline = oldPipeline;
            }
        }

        static void AuditPixels(string view)
        {
            var image = new Texture2D(2, 2);
            try
            {
                Check(image.LoadImage(File.ReadAllBytes(Path.Combine(Folder, view + ".png"))), view + " rendered a readable frame");
                var pixels = image.GetPixels32();
                int pink = 0, white = 0, dark = 0;
                foreach (var c in pixels)
                {
                    if (c.r >= 248 && c.b >= 248 && c.g <= 12) pink++;
                    if (c.r >= 249 && c.g >= 249 && c.b >= 249) white++;
                    if (c.r <= 8 && c.g <= 8 && c.b <= 8) dark++;
                }
                float count = pixels.Length;
                Line($"PIXELS {view} pink={pink / count:P3} clippedWhite={white / count:P3} nearBlack={dark / count:P3}");
                Check(pink / count < .0005f && white / count < .18f && dark / count < .65f,
                    view + " shows no pink shader coverage, broad whiteout, or missing frame");
            }
            finally
            {
                Object.Destroy(image);
            }
        }

        static void CheckWinterSky()
        {
            var sky = RenderSettings.skybox;
            Check(sky && sky.IsKeywordEnabled("_WINTER_MOUNTAINS") && !ShaderUtil.ShaderHasError(sky.shader),
                "The Gingerbread mountain skybox is active and its shader compiled");
            int expected = EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android ? 2048 : 4096;
            foreach (var (slot, aspect) in new[] { ("_MountainPanorama", 2), ("_NightPanorama", 2), ("_MoonFace", 1) })
            {
                var texture = sky.GetTexture(slot);
                var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture)) as TextureImporter;
                Check(texture && importer, slot + " is bound");
                importer.GetSourceTextureWidthAndHeight(out int width, out int height);
                Line($"SKY {slot} source={width}x{height} editor={texture.width}x{texture.height} target={EditorUserBuildSettings.activeBuildTarget}");
                Check(width == 4096 && height == 4096 / aspect && texture.width == expected && texture.height == expected / aspect,
                    slot + " loads at the target resolution");
            }
        }

        static void CheckFinishMaps(MeshRenderer[] renderers, Vector3 spawn)
        {
            var surfaces = renderers.SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().ToArray();
            foreach (string finish in new[] { "Moonlit Roof Tile", "Moonlit Icing", "Moonlit Biscuit", "Cherry Hard Candy" })
            {
                var material = surfaces.FirstOrDefault(m => m.name == finish);
                Check(material, finish + " is bound to visible geometry");
                if (!material) continue;
                foreach (string slot in new[] { "_BaseMap", "_BumpMap" })
                {
                    var texture = material.GetTexture(slot);
                    var path = AssetDatabase.GetAssetPath(texture);
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    Check(importer && texture, finish + " has a texture in " + slot);
                    if (!importer || !texture) continue;
                    importer.GetSourceTextureWidthAndHeight(out int width, out int height);
                    int Target(string platform)
                    {
                        var settings = importer.GetPlatformTextureSettings(platform);
                        return settings.overridden ? settings.maxTextureSize : importer.GetDefaultPlatformTextureSettings().maxTextureSize;
                    }
                    int pc = Target("Standalone"), android = Target("Android");
                    File.AppendAllText(Report, $"TEXTURE {finish} {slot} {System.IO.Path.GetFileName(path)} " +
                        $"source={width}x{height} editor={texture.width}x{texture.height} " +
                        $"editorTarget={EditorUserBuildSettings.activeBuildTarget} standaloneCap={pc} androidCap={android}\n");
                    int target = EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android ? android : pc;
                    Check(width == 4096 && height == 4096 && pc == 4096 && android == 1024 &&
                        texture.width == target && texture.height == target, finish + " imports its authored 4K " + slot + " at the target tier");
                }
            }

            var roof = renderers.Where(r => r.sharedMaterials.Any(m => m && m.name == "Moonlit Roof Tile"))
                .OrderBy(r => (r.bounds.center - spawn).sqrMagnitude).FirstOrDefault();
            if (!roof) return;
            var center = roof.bounds.center;
            var direction = Vector3.ProjectOnPlane(spawn - center, Vector3.up).normalized;
            var eye = center + direction * Mathf.Max(5.5f, roof.bounds.extents.magnitude + 2);
            eye.y = spawn.y + 1.6f;
            Shot(Imported ? "14-intact-roof-material" : "13-standard-roof-material", eye, center, 54);
        }

        static void Shot(string name, Vector3 eye, Vector3 look, float fov)
        {
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye)); camera.fieldOfView = fov;
            string path = Path.GetFullPath(Folder + "/" + name + ".png");
            // Menus (the in-world dev tablet) are hidden for the picture only.
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.enabled).ToList();
            // The tablet's frame is a mesh beside its canvas: hide renderers under each canvas's parent too.
            // The menu panel hangs off the player rig, so the rig is hidden as well.
            var roots = canvases.Where(c => c.transform.parent).Select(c => c.transform.parent).ToList();
            var rig = Services.Session?.Player?.transform; if (rig) roots.Add(rig.root);
            var view = Services.Session?.ActiveCamera; if (view) roots.Add(view.transform.root);
            // Anything else right in front of the lens (the menu panel) is hidden too.
            var near = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.bounds.SqrDistance(eye) < 16);
            var pickups = VisualOnly
                ? Object.FindObjectsByType<DeadlyJenga.Presentation.CandyEquipmentView>(FindObjectsSortMode.None)
                    .SelectMany(p => p.GetComponentsInChildren<Transform>())
                    .Where(t => t.name.StartsWith("Visual - ", System.StringComparison.Ordinal) &&
                        t.name.EndsWith(" pickup", System.StringComparison.Ordinal))
                    .SelectMany(t => t.GetComponentsInChildren<Renderer>())
                : Enumerable.Empty<Renderer>();
            var frames = roots.SelectMany(t => t.GetComponentsInChildren<Renderer>()).Concat(near).Concat(pickups)
                .Where(r => r.enabled && !r.GetComponentInParent<GingerbreadKingdom>()).Distinct().ToList();
            foreach (var c in canvases) c.enabled = false;
            foreach (var r in frames) r.enabled = false;
            int width = RenderAudit ? 1440 : VisualOnly || !Imported ? 3840 : 1440;
            try { MapLiveCapture.RenderNow(camera, width, width * 2 / 3, path); }
            finally { foreach (var c in canvases) if (c) c.enabled = true; foreach (var r in frames) if (r) r.enabled = true; }
            Debug.Log("CAPTURE FILE " + path);
        }
        // The approved Moonlit Sugar reference is painted over the Overview camera (1440x960, fov 55).
        static void Views(GingerbreadKingdom map, string label)
        {
            (Services.Session as CastlePlaySession)?.SetMenu(false);
            string n = label == "intact" ? "1" : "3";
            Overview(n + "0-" + label + "-overview");
            Street(n + "1-" + label + "-street");
            Shot(n + "2-" + label + "-path-to-castle", new Vector3(2, 1.7f, -14), new Vector3(7, 5, 22), 70);
            // A lit window at player height: the window piece nearest the street spawn, seen from 5 m.
            var spawn = map.SafeSpawnPoint();
            if (VisualOnly || ((FacadeCoverage || SessionState.GetBool(Key + "Bakery", false)) && label == "intact"))
            {
                var horizonEye = spawn + Vector3.up * 1.6f;
                Shot("15-intact-mountain-horizon", horizonEye, horizonEye + new Vector3(-.55f, .10f, -1), 70);
            }
            var window = map.GetComponentsInChildren<MeshRenderer>()
                .Where(r => r.sharedMaterials.Any(m => m && m.name.Contains("amber")))
                .OrderBy(r => Vector3.Distance(r.bounds.center, spawn)).FirstOrDefault();
            if (!window) { Line("VIEW no window renderer found"); return; }
            var c = window.bounds.center; var away = Vector3.ProjectOnPlane(spawn - c, Vector3.up).normalized;
            if (away.sqrMagnitude < .1f) away = Vector3.back;
            var eye = c + away * (window.bounds.extents.magnitude + 5); eye.y = Mathf.Max(1.7f, window.bounds.min.y + 1.7f);
            Shot(n + "3-" + label + "-window", eye, new Vector3(c.x, eye.y + 1, c.z), 65);
        }
        static void CheckWindowCollection(GingerbreadKingdom map)
        {
            var designs = new HashSet<int>();
            var coordinates = new List<Vector4>();
            foreach (var filter in map.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (!mesh || !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord2)) continue;
                mesh.GetUVs(2, coordinates);
                foreach (var uv in coordinates)
                    if (uv.z > .5f) designs.Add(Mathf.RoundToInt(uv.z));
            }
            var missing = Enumerable.Range(1, 40).Where(id => !designs.Contains(id)).ToArray();
            Check(missing.Length == 0, "All 40 window paintings appear on the production town; missing IDs: " + string.Join(",", missing));
        }

        static void ShopWindow(GingerbreadKingdom map, string name, Vector3 localCenter, Vector3 outward)
        {
            var center = map.transform.TransformPoint(localCenter);
            var direction = map.transform.TransformDirection(outward).normalized;
            var start = center + direction * .65f;
            start.y = map.transform.position.y + 1.62f;
            // Narrow lanes can have another shop directly across from the glass.
            float setback = Physics.SphereCast(start, .14f, direction, out var hit, 3.4f, ~0,
                QueryTriggerInteraction.Ignore) ? Mathf.Max(.25f, hit.distance - .2f) : 3.4f;
            Shot(name, start + direction * setback, center, 72);
        }

        static void Street(string name) => Shot(name, new Vector3(-4.8f, 1.6f, -33.2f), new Vector3(-6, 6, -5), 70);
        static void BigBen(string name) => Shot(name, new Vector3(-3, 9, -44), new Vector3(-9, 22, -14), 62);
        static void Castle(string name) => Shot(name, new Vector3(8.6f, 9, -2), new Vector3(8.6f, 14, 33), 60);
        static void Overview(string name) => Shot(name, new Vector3(22, 30, -78), new Vector3(2, 8, 0), 55);
    }

    public sealed class GingerbreadMatchFlowDriver : MonoBehaviour { }
}
