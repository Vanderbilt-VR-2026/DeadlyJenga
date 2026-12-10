using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.CandyArt;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class BlockSpiresChecks
    {
        const string StandardMapId = "block-spires";
        const string StandardMapTitle = "Pileup";
        const string ClassicMapId = "block-spires-classic";

        public static string VerifyForecastColumn()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Run from Edit Mode.");
            var catalog = Resources.Load<IslandLobbyCatalog>("IslandLobby/Catalog");
            var previousWorld = Services.World;
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            try
            {
                var prefab = catalog.maps.Single(map => map.id == StandardMapId).mapPrefab;
                var root = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, scene);
                root.GetComponent<IRebuildable>().Rebuild();
                var blocks = root.GetComponent<IWorldQuery>().Blocks;
                var baker = new Fusion.NetworkObjectBaker();
                var first = blocks[0].position;
                if (!IslandRoomConnection.MigrationConfig().PhysicsForecast) throw new Exception("Room forecast disabled.");
                int count = 0;
                foreach (var block in blocks)
                {
                    var position = block.position;
                    if (new Vector2(position.x - first.x, position.z - first.z).sqrMagnitude > .0001f) break;
                    var instance = PileupForecastColumn.Attach(block, baker);
                    if (instance.NetworkedBehaviours.Length != 1 ||
                        instance.NetworkedBehaviours[0] is not Fusion.NetworkTransform motion ||
                        !motion.PhysicsSettings.ForecastEnabled || motion.SyncParent)
                        throw new Exception("Invalid native forecast crate.");
                    count++;
                }
                if (count != PileupForecastColumn.Count) throw new Exception("Pileup column layout changed.");
                return $"Verified native forecast configuration on {count} contiguous crates out of {blocks.Count}.";
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
                Services.World = previousWorld;
            }
        }

        static IEnumerator Flatten(IEnumerator scenario)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(scenario);
            try
            {
                while (stack.Count > 0)
                {
                    var top = stack.Peek();
                    if (!top.MoveNext()) (stack.Pop() as IDisposable)?.Dispose();
                    else if (top.Current is IEnumerator child) stack.Push(child);
                    else yield return null;
                }
            }
            finally
            {
                while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
            }
        }

        static IEnumerator WaitFor(Func<bool> ready, float seconds, string phase)
        {
            float stop = Time.realtimeSinceStartup + seconds;
            while (!ready())
            {
                if (Time.realtimeSinceStartup > stop) throw new TimeoutException(phase);
                yield return null;
            }
        }

        static IEnumerator GameTime(float seconds)
        {
            float end = Time.fixedTime + seconds;
            yield return WaitFor(() => Time.fixedTime >= end, Mathf.Max(30, seconds * 12), "Physics clock");
        }

        static IEnumerator PlayTwinIsland()
        {
            yield return WaitFor(() => IslandLobby.Current && IslandLobby.Current.Player != null &&
                IslandLobby.Current.Room && IslandLobby.Current.Room.Catalog, 95, "Lobby startup");
            var lobby = IslandLobby.Current;
            if (lobby.Experience != GameExperience.Demo) lobby.SetExperience(GameExperience.Demo);
            yield return WaitFor(() => lobby.Experience == GameExperience.Demo && lobby.CanConfigure, 15, "Developer Lobby ready");
            var room = lobby.Room;
            int demo = Array.FindIndex(room.Catalog.modes, mode => mode.id == "demo");
            int mapIndex = Array.FindIndex(room.Catalog.maps, map => map.id == StandardMapId);
            var classic = room.Catalog.maps.SingleOrDefault(map => map.id == ClassicMapId);
            if (demo < 0 || mapIndex < 0) throw new InvalidOperationException("Standard Block Spires or Demo missing from Lobby");
            Check(classic != null && !classic.walkableIsland && BlockSpiresLayout.Build().Count == 710 &&
                room.Catalog.maps.All(map => map.id != BlockSpiresTwinLayout.Preset),
                "Classic 710-cube reference retains lethal sand and the preview ID is absent from the Lobby");
            if (!lobby.SelectMode("demo")) throw new InvalidOperationException("Lobby rejected Demo");
            yield return WaitFor(() => room.ModeIndex == demo, 10, "Demo selection");
            SelectApprovedBlockSpires(lobby);
            yield return WaitFor(() => room.MapIndex == mapIndex && lobby.MapTitle == StandardMapTitle, 10,
                "Play Approved Pileup selection");
            var setup = room.Setup;
            setup.population = 1;
            setup.hands = 0;
            setup.rules.countdownSeconds = 0;
            setup.rules.automaticDisasters = false;
            room.ConfigureSetup(setup);
            yield return WaitFor(() => lobby.CanStart, 10, "Solo Demo launch");
            lobby.StartOrCancel();

            CastlePlaySession session = null;
            CastleGenerator map = null;
            yield return WaitFor(() => (session = Services.Session as CastlePlaySession) &&
                session.Modes && session.Modes.Frame.phase == RoundPhase.Playing && session.Player is CastleSurvivor &&
                (map = Services.World as CastleGenerator) && map.settings.layoutPreset == BlockSpiresTwinLayout.Preset && map.Bodies.Count > 0,
                120, "Real Twin Island Demo arrival");
            var player = (CastleSurvivor)session.Player;
            session.SetMenu(false);
            session.SurvivorBots.AutoFill = false;
            session.SurvivorBots.Clear();
            session.HandBots.Clear();
            Check(MatchChoices.MapId == StandardMapId && map.gameObject.scene.name == "Game",
                "The normal Play Approved Pileup row launched Twin Island in Game.unity");
            string savedLayout = map.SaveLayout();
            int revision = map.Revision;
            Check(savedLayout.Contains(BlockSpiresTwinLayout.Preset) &&
                !map.LoadLayout(savedLayout, 710, new Pose(map.transform.position, map.transform.rotation), map.transform.localScale) &&
                map.Revision == revision, "The expanded layout keeps its serialization token and rejects a mismatched 710-body snapshot");

            var layout = BlockSpiresTwinLayout.Build();
            var columns = BlockSpiresTwinLayout.Columns;
            var beach = map.foundation.GetComponent<MeshCollider>();
            Check(beach && beach.sharedMesh.GetIndexCount(0) == 11040 &&
                !beach.TryGetComponent<ILethalGround>(out _) && session.Modes.Rules.island == IslandRule.Sink,
                "Both authored sandbanks are the sinking foundation in Demo, with a grace period");
            if (map.Bodies.Count != layout.Count || !beach)
                throw new InvalidOperationException($"Expected the {layout.Count}-cube candidate with both sandbanks, got {map.Bodies.Count}");
            Check(columns.Count == 86 && columns.Count(c => c.Name.StartsWith("East Needle", StringComparison.Ordinal)) == 8 &&
                map.Bodies.All(b => b.GetComponent<MagneticBlock>().Supported && b.GetComponent<CastleBlock>().CanClimb),
                "All 86 columns, exactly eight east needles and 1,582 supported climbable cubes");
            Check(layout.Where(p => p.Course == 0).All(p =>
                beach.Raycast(new Ray(map.transform.TransformPoint(p.Position), Vector3.down), out var hit, .64f) &&
                Mathf.Abs(hit.point.y - map.transform.position.y) < .13f),
                "Every authored bearing reaches Twin Island sand");
            Check(layout.All(p => map.PlayableBounds.Contains(map.transform.TransformPoint(p.Position))),
                "Disaster and playable bounds include every authored cube");
            var entry = player.FootPosition;
            bool entryDeath = false;
            void EntryDeath(GameObject who, GameObject source) { if (who == player.gameObject) entryDeath = true; }
            GameEvents.Eliminated += EntryDeath;
            try
            {
                float landingDeadline = Time.fixedTime + 5;
                yield return WaitFor(() => entryDeath || player.Grounded && PlayerHasFloor(player) ||
                    Time.fixedTime >= landingDeadline, 55, "Lobby drop-in landing");
                Check(!entryDeath && player.Alive && player.Grounded && player.FootPosition.y > 1 && PlayerHasFloor(player),
                    $"Lobby drop-in lands live on a supported crown, entry {entry}, feet {player.FootPosition}");
            }
            finally { GameEvents.Eliminated -= EntryDeath; }

            var stable = map.Bodies.Select(b => b.position).ToArray();
            yield return GameTime(10);
            float drift = map.Bodies.Select((b,i) => Vector3.Distance(b.position, stable[i])).Max();
            float offset = map.Bodies.Select((b,i) => Vector3.Distance(b.position,
                map.transform.TransformPoint(layout[i].Position))).Max();
            Check(drift < .1f && offset < .015f && map.Bodies.All(b => b.isKinematic),
                $"10 physics seconds untouched. Worst drift {drift:F3} m, authored placement error {offset:F3} m");

            if (!Application.isBatchMode || SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                yield return MatchedViews(map, player);
            }

            bool eliminated = false;
            void Death(GameObject who, GameObject source) { if (who == player.gameObject) eliminated = true; }
            GameEvents.Eliminated += Death;
            try
            {
                bool originalEnabled = player.enabled, originalDrive = player.externallyDriven;
                player.externallyDriven = true;
                player.RefreshMode();
                player.enabled = false;
                try
                {
                    player.Teleport(map.transform.TransformPoint(new Vector3(3, .08f, 1.75f)), Quaternion.LookRotation(Vector3.right));
                    int grounded = 0;
                    for (int i = 0; i < 450 && !eliminated && player.FootPosition.x < map.Center.x + 5; i++)
                    {
                        player.InputSuspended = false;
                        player.Simulate(Vector2.up, false, .02f);
                        if (player.Grounded) grounded++;
                        if (i % 12 == 0) yield return null;
                    }
                    Check(!eliminated && player.FootPosition.x >= map.Center.x + 5 && grounded > 20,
                        $"Actual survivor motor crosses the intact sand neck within the sinking grace, feet {player.FootPosition}");

                    yield return Climb(player, map, "west", new Vector3(.5125f,1.06f,4.6125f), Vector3.back,
                        new[] { 5, 12, 19, 26 }, () => eliminated);
                    eliminated = false;
                    yield return Climb(player, map, "east", new Vector3(16.4875f,1.06f,-4.2125f), Vector3.forward,
                        new[] { 5, 12, 20, 24, 25 }, () => eliminated);
                    if (!eliminated && player.Grounded && player.FootPosition.y > 24.85f)
                    {
                        player.transform.rotation = Quaternion.LookRotation(map.transform.TransformDirection(Vector3.right));
                        for (int i = 0; i < 280 && !eliminated && player.FootPosition.y < 25.86f; i++)
                        {
                            player.Simulate(Vector2.up, false, .02f, true);
                            if (i % 12 == 0) yield return null;
                        }
                    }
                    Check(!eliminated && player.FootPosition.y >= 25.85f, $"East crown 26 m, feet {player.FootPosition}");
                }
                finally
                {
                    player.externallyDriven = originalDrive;
                    player.enabled = originalEnabled;
                }

                eliminated = false;
                player.Place(map.transform.TransformPoint(new Vector3(33, map.oceanKillHeight - 1, 0)), Quaternion.identity);
                float deadline = Time.fixedTime + 7;
                yield return WaitFor(() => eliminated && player.Alive && PlayerHasFloor(player) || Time.fixedTime >= deadline,
                    60, "Ocean respawn");
                Check(eliminated && player.Alive && PlayerHasFloor(player), $"Ocean elimination and live safe respawn at {player.FootPosition}");

                yield return PlayerBreakaway(session, player, map, columns);
                yield return RebuildTwin(session, map, layout, "after player breakaway");
                yield return MatchMeteorShower(session, map);
                yield return RebuildTwin(session, map, layout, "after meteor shower");
                Check(player.Alive && PlayerHasFloor(player), $"Rebuild leaves a live survivor on solid ground at {player.FootPosition}");
            }
            finally { GameEvents.Eliminated -= Death; }
        }

        static void SelectApprovedBlockSpires(IslandLobby lobby)
        {
            var view = lobby.View();
            if (!view) throw new InvalidOperationException("Production Lobby map browser missing");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(IslandLobbyView);
            type.GetMethod("OpenPicker", flags).Invoke(view, new object[] { "maps" });
            var approved = (List<LobbyOption>)type.GetMethod("GetActiveSectionMaps", flags).Invoke(view, null);
            int index = approved.FindIndex(map => map.id == StandardMapId && map.title == StandardMapTitle && map.available);
            if (index < 0) throw new InvalidOperationException("Pileup is missing from the Play Approved browser");
            var expectedApproved = new[]
            {
                "castle", StandardMapId, "tidal-circuit", "fossil-basin", "mode-tycoon",
                "mode-walled-castle", "mode-twin-caldera", "mode-sphinx-junction", "mode-needlefrost-keep"
            };
            Check(approved.Select(map => map.id).OrderBy(id => id).SequenceEqual(expectedApproved.OrderBy(id => id)),
                "The developer Play Approved browser contains the nine approved maps, including Castle and Cargo");
            var renamedMaps = new[]
            {
                (Id: "castle", Title: "Cargo"),
                (Id: StandardMapId, Title: StandardMapTitle),
                (Id: "tidal-circuit", Title: "Obstacle Circuit"),
                (Id: "mode-tycoon", Title: "Waterpark"),
                (Id: "mode-needlefrost-keep", Title: "Ice Castle"),
                (Id: "mode-shrine-city", Title: "Bushido"),
                (Id: "mode-gingerbread-kingdom", Title: "Gingerbread Kingdom"),
                (Id: "mode-twin-caldera", Title: "Ragnarok"),
                (Id: "fossil-basin", Title: "Extinction Event"),
                (Id: "mode-walled-castle", Title: "Castle"),
                (Id: "mode-sphinx-junction", Title: "Egyptian Cowboy")
            };
            var lobbyMaps = lobby.Maps;
            foreach (var (id, title) in renamedMaps)
                Check(lobbyMaps.Any(map => map.id == id && map.title == title), $"Lobby map {id} is displayed as {title}");

            foreach (var id in expectedApproved.Where(id => id != "castle"))
            {
                var image = Resources.Load<Texture2D>("LobbyPreviews/" + id);
                Check(image && image.width > image.height, $"The whole-map preview texture loads for {id}");
            }

            var picker = type.GetField("lobbyMapPicker", flags).GetValue(view);
            var sectionMaps = picker.GetType().GetMethod("GetMapsForMainTab", flags);
            var tabType = sectionMaps.GetParameters()[0].ParameterType;
            var development = (List<LobbyOption>)sectionMaps.Invoke(picker, new[] { Enum.Parse(tabType, "InDevelopment") });
            Check(development.Any(map => map.id == "mode-gingerbread-kingdom" && map.available),
                "Gingerbread Kingdom remains available in the In Development browser");
            var archived = (List<LobbyOption>)sectionMaps.Invoke(picker, new[] { Enum.Parse(tabType, "Archive") });
            Check(archived.Any(map => map.id == ClassicMapId) &&
                archived.Any(map => map.id == "mode-castle-catwalks" || map.id == "castle-catwalks"),
                "Classic Block Spires and Castle Catwalks are available from Archive");
            type.GetMethod("Pick", flags).Invoke(view, new object[] { index });
            type.GetMethod("ConfirmMapSelection", flags).Invoke(view, null);
        }

        static IEnumerator MatchedViews(CastleGenerator map, CastleSurvivor player)
        {
            var visor = player.viewCamera;
            string oldTag = visor.tag;
            var actorVisuals = player.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            var crates = map.GetComponentsInChildren<CandyCrateVisual>();
            var camera = new GameObject("Twin Island matched review camera").AddComponent<Camera>();
            camera.CopyFrom(visor);
            camera.depth = visor.depth - 1;
            visor.tag = "Untagged";
            camera.tag = "MainCamera";
            camera.enabled = true;
            foreach (var actorVisual in actorVisuals) actorVisual.enabled = false;
            try
            {
                IEnumerator Shot(string name, Vector3 at, Vector3 look, float lens)
                {
                    camera.transform.position = map.transform.TransformPoint(at);
                    camera.transform.LookAt(map.transform.TransformPoint(look));
                    camera.fieldOfView = 2 * Mathf.Atan(10.125f / lens) * Mathf.Rad2Deg;

                    float ready = Time.unscaledTime + .45f;
                    while (Time.unscaledTime < ready) yield return null;
                    foreach (var crate in crates) crate.Refresh();
                    yield return null;
                    var ray = camera.ViewportPointToRay(new Vector3(.5f, .5f, 0));
                    var blockers = Array.ConvertAll(UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                        .Where(r => r.enabled && r.bounds.IntersectRay(ray,out float distance) && distance < 1)
                        .Take(8).ToArray(), r => r.name);
                    Debug.Log($"Twin Island camera {name} near center: {string.Join(", ", blockers)}");
                    if (name == "neck")
                    {
                        int detailed = crates.Count(crate => Vector3.Distance(crate.transform.position, camera.transform.position) < 4 &&
                            crate.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh &&
                            filter.sharedMesh.name == "Block Spires Twin Molded Cube" && crate.TryGetComponent<MeshRenderer>(out var renderer) &&
                            renderer.sharedMaterials.Length == 3 && !renderer.forceRenderingOff);
                        Check(detailed >= 3, $"Near neck renders rounded studs and separate candy materials on {detailed} visible-ready cubes");
                    }
                    Capture(camera, "twin-" + name);
                }

                yield return Shot("aerial", new Vector3(11,31,-30.5f), new Vector3(8,10.5f,0), 17);
                yield return Shot("crown", new Vector3(.75f,28.7f,-.2f), new Vector3(17,20.5f,.4f), 20);
                yield return Shot("neck", new Vector3(7,1.35f,-5.8f), new Vector3(10,4,1.5f), 14);
            }
            finally
            {
                foreach (var actorVisual in actorVisuals) if (actorVisual) actorVisual.enabled = true;
                camera.tag = "Untagged";
                camera.enabled = false;
                visor.tag = oldTag;
                UnityEngine.Object.Destroy(camera.gameObject);
            }
        }

        static bool PlayerHasFloor(CastleSurvivor player)
        {
            return Physics.Raycast(player.FootPosition + Vector3.up * .2f, Vector3.down, .85f,
                (1 << Layers.Block) | (1 << Layers.Surface) | 1, QueryTriggerInteraction.Ignore);
        }

        static IEnumerator Climb(CastleSurvivor player, CastleGenerator map, string side, Vector3 start,
            Vector3 forward, int[] heights, Func<bool> eliminated)
        {
            player.Teleport(map.transform.TransformPoint(start), Quaternion.LookRotation(map.transform.TransformDirection(forward)));
            player.viewCamera.transform.localRotation = Quaternion.identity;
            bool grab = false;
            foreach (int height in heights)
            {
                for (int i = 0; i < 800 && !eliminated() &&
                    !(player.Grounded && player.FootPosition.y >= map.transform.position.y + height - .12f); i++)
                {
                    player.InputSuspended = false;
                    player.Simulate(Vector2.up, false, .02f, true);
                    grab |= player.Climbing;
                    if (i % 12 == 0) yield return null;
                }
                bool reached = !eliminated() && player.Grounded && player.FootPosition.y >= map.transform.position.y + height - .12f;
                Check(reached, $"{side} motor landing {height} m, feet {player.FootPosition}");
                if (!reached) break;
                for (int i = 0; i < 360; i++)
                {
                    player.Simulate(Vector2.zero, false, .02f);
                    if (i % 24 == 0) yield return null;
                }
            }
            Check(grab && !eliminated(), $"{side} route uses a real climb grip");
        }

        static IEnumerator PlayerBreakaway(CastlePlaySession session, CastleSurvivor player, CastleGenerator map,
            IReadOnlyList<BlockSpiresTwinLayout.Column> columns)
        {
            int IndexOf(string name)
            {
                int index = 0;
                foreach (var column in columns)
                {
                    if (column.Name == name) return index;
                    index += column.Colors.Length;
                }
                throw new InvalidOperationException(name);
            }
            int target = IndexOf("East Needle 04");
            var support = map.Bodies[target];
            var above = map.Bodies[target + 6];
            var other = map.Bodies[IndexOf("Needle 20") + 4];
            var impact = support.position + Vector3.up;
            var stand = impact + Vector3.back * 3.3f;
            stand.y = map.transform.position.y + .08f;
            player.Place(stand, Quaternion.LookRotation(Vector3.forward));
            yield return GameTime(.35f);
            bool pushed = false;
            void OnPush(GameObject body, Vector3 velocity) { if (body == support.gameObject && velocity.sqrMagnitude > 0) pushed = true; }
            GameEvents.Pushed += OnPush;
            var before = above.position;
            var unchanged = other.position;
            bool accepted = false, released = false;
            try
            {
                for (int i = 0; i < 3 && !released; i++)
                {
                    player.Place(stand, Quaternion.LookRotation(Vector3.forward));
                    bool armed = session.Modes.GiveEquipment(EquipmentKind.RocketLauncher);
                    var origin = player.ViewPose.position;
                    accepted |= armed && session.Modes.RequestEquipmentAttack(new Pose(origin, Quaternion.LookRotation(impact - origin)));
                    float until = Time.fixedTime + 1.35f;
                    while (Time.fixedTime < until)
                    {
                        released |= !above.isKinematic;
                        yield return null;
                    }
                }
            }
            finally { GameEvents.Pushed -= OnPush; }
            Check(accepted && pushed, "Local player's production equipment attack reaches the designated east support");
            Check(released && before.y - above.position.y > .5f,
                $"East satellite progressively falls above player impact, drop {before.y - above.position.y:F2} m");
            Check(other.isKinematic && Vector3.Distance(unchanged, other.position) < .03f,
                "The independent west needle holds during the local east collapse");
        }

        static IEnumerator RebuildTwin(CastlePlaySession session, CastleGenerator map, List<CastlePlacement> layout, string reason)
        {
            int revision = map.Revision;
            session.ResetMap();
            yield return GameTime(.6f);
            Check(map.Revision > revision && map.Bodies.Count == layout.Count && map.Bodies.Select((b,i) =>
                b && b.isKinematic && Vector3.Distance(b.position,map.transform.TransformPoint(layout[i].Position)) < .02f).All(v => v),
                $"Full 1,582-cube rebuild {reason} restores the original supports and placements");
        }

        static IEnumerator MatchMeteorShower(CastlePlaySession session, CastleGenerator map)
        {
            var demo = session.Demo;
            const string hazard = "Meteor Shower";
            int shower = Enumerable.Range(0, demo.DisasterCount).Where(i =>
                string.Equals(demo.DisasterLabel(i), hazard, StringComparison.OrdinalIgnoreCase)).DefaultIfEmpty(-1).First();
            if (shower < 0) throw new InvalidOperationException("Demo Meteor Shower missing");
            var parameters = demo.DisasterParameters(shower);
            for (int i = 0; i < parameters.Count; i++)
            {
                if (parameters[i].id == "duration") demo.SetDisasterValue(shower, i, 12);
            }
            bool started = false, ended = false;
            bool IsShower(HazardType type) => type && type.name.Replace(" ", "").Contains("MeteorShower");
            void Start(HazardType type, Vector3 at) { if (IsShower(type)) started = true; }
            void End(HazardType type, Vector3 at) { if (IsShower(type)) ended = true; }
            GameEvents.HazardStarted += Start;
            GameEvents.HazardEnded += End;
            var before = map.Bodies.Select(b => b.position).ToArray();
            var previousRandom = UnityEngine.Random.state;
            UnityEngine.Random.InitState(429037);
            int Moved() => map.Bodies.Select((b,i) => b && Vector3.Distance(b.position,before[i]) > .5f).Count(v => v);
            try
            {
                Debug.Log("Twin Island Meteor Shower: " + demo.LaunchDisaster(shower));
                yield return WaitFor(() => started, 30, "Meteor Shower start event");
                yield return GameTime(5);
                int early = Moved();
                yield return WaitFor(() => ended, 180, "Meteor Shower end event");
                yield return GameTime(2);
                int late = Moved();
                int intact = map.Bodies.Count(b => b && b.GetComponent<MagneticBlock>().Supported);
                Check(ended && late > early && late > 10 && intact > 0,
                    $"Production Meteor Shower progressive and bounded collapse. Early moved {early}, late moved {late}, intact {intact}");
            }
            finally
            {
                GameEvents.HazardStarted -= Start;
                GameEvents.HazardEnded -= End;
                UnityEngine.Random.state = previousRandom;
            }
        }
    }
}
