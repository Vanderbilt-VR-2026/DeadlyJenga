using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.CandyArt;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class BlockSpiresChecks
    {
        const string TwinId = BlockSpiresTwinLayout.Preset;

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
            int mapIndex = Array.FindIndex(room.Catalog.maps, map => map.id == TwinId);
            var original = room.Catalog.maps.SingleOrDefault(map => map.id == BlockSpiresLayout.Preset);
            Check(original != null && !original.walkableIsland && BlockSpiresLayout.Build().Count == 710,
                "Original 710-cube Block Spires remains separately selectable with lethal sand");
            if (demo < 0 || mapIndex < 0) throw new InvalidOperationException("Twin Island or Demo missing from Lobby");
            if (!lobby.SelectMode("demo")) throw new InvalidOperationException("Lobby rejected Demo");
            yield return WaitFor(() => room.ModeIndex == demo, 10, "Demo selection");
            if (!lobby.SelectMap(TwinId)) throw new InvalidOperationException("Lobby rejected Twin Island");
            yield return WaitFor(() => room.MapIndex == mapIndex, 10, "Twin Island selection");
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
                (map = Services.World as CastleGenerator) && map.settings.layoutPreset == TwinId && map.Bodies.Count > 0,
                120, "Real Twin Island Demo arrival");
            var player = (CastleSurvivor)session.Player;
            session.SetMenu(false);
            session.SurvivorBots.AutoFill = false;
            session.SurvivorBots.Clear();
            session.HandBots.Clear();
            Check(MatchChoices.MapId == TwinId && map.gameObject.scene.name == "Game",
                "Exact Twin Island launched through Lobby into Game.unity");

            var layout = BlockSpiresTwinLayout.Build();
            var columns = BlockSpiresTwinLayout.Columns;
            var beach = map.foundation.GetComponent<MeshCollider>();
            Check(beach && beach.sharedMesh.GetIndexCount(0) == 11040 &&
                !beach.TryGetComponent<ILethalGround>(out _) && session.Modes.Rules.island == IslandRule.Walkable,
                "Both authored sandbanks are the walkable foundation in Demo");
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
            Check(player.Alive && player.FootPosition.y > 1 && PlayerHasFloor(player),
                $"Initial Lobby launch spawn is alive and supported at {player.FootPosition}");

            var stable = map.Bodies.Select(b => b.position).ToArray();
            yield return GameTime(10);
            float drift = map.Bodies.Select((b,i) => Vector3.Distance(b.position, stable[i])).Max();
            float offset = map.Bodies.Select((b,i) => Vector3.Distance(b.position,
                map.transform.TransformPoint(layout[i].Position))).Max();
            Check(drift < .1f && offset < .015f && map.Bodies.All(b => b.isKinematic),
                $"10 physics seconds untouched. Worst drift {drift:F3} m, authored placement error {offset:F3} m");

            if (!Application.isBatchMode || SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                var visor = player.viewCamera;
                var crates = map.GetComponentsInChildren<CandyCrateVisual>();
                bool molded = false;
                var savedPose = new Pose(visor.transform.position, visor.transform.rotation);
                var camera = new GameObject("Twin Island matched review camera").AddComponent<Camera>();
                camera.CopyFrom(visor);
                camera.enabled = false;
                try
                {
                    void Shot(string name, Vector3 at, Vector3 look, float lens)
                    {
                        camera.transform.position = map.transform.TransformPoint(at);
                        camera.transform.LookAt(map.transform.TransformPoint(look));
                        camera.fieldOfView = 2 * Mathf.Atan(10.125f / lens) * Mathf.Rad2Deg;
                        visor.transform.SetPositionAndRotation(camera.transform.position, camera.transform.rotation);
                        foreach (var crate in crates) crate.Refresh();
                        molded |= crates.Any(c => c.TryGetComponent<MeshFilter>(out var filter) &&
                            filter.sharedMesh && filter.sharedMesh.name == "Block Spires Twin Molded Cube");
                        Capture(camera, "twin-" + name);
                    }
                    Shot("aerial", new Vector3(11,31,-30.5f), new Vector3(8,10.5f,0), 17);
                    Shot("crown", new Vector3(-.6f,28.2f,-.2f), new Vector3(17,20.5f,.4f), 20);
                    Shot("neck", new Vector3(7,1.35f,-5.8f), new Vector3(10,4,1.5f), 14);
                }
                finally
                {
                    visor.transform.SetPositionAndRotation(savedPose.position, savedPose.rotation);
                    foreach (var crate in crates) crate.Refresh();
                    UnityEngine.Object.Destroy(camera.gameObject);
                }
                Check(molded, "The runtime close views use the imported molded candy mesh");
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
                        $"Actual survivor motor crosses the intact sand neck west to east, feet {player.FootPosition}");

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
