using System;
using System.Globalization;
using System.IO;
using System.Linq;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class BotQ06Checks
    {
        const string Key = "BotQ06Checks.Pending";
        const string FailKey = "BotQ06Checks.Failures";
        const string MapId = "castle";
        static string Report => ProjectPath.Report("BotQ06DemoPvp.txt");
        static double wallStarted;
        static int lastFrame;
        static CastleBotBrain[] demoBots;
        static Vector3 demoCenter;
        static float nextDemoCheck;
        static bool checkedPvpOff;
        static bool punchStaged;

        static BotQ06Checks() => EditorApplication.playModeStateChanged += OnPlayMode;

        static void OnPlayMode(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                wallStarted = EditorApplication.timeSinceStartup;
                lastFrame = -1;
                demoBots = null;
                checkedPvpOff = false;
                punchStaged = false;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.update -= Tick;
                SessionState.SetBool(Key, false);
                ValidationRunGate.Release(Key);
                int failures = SessionState.GetInt(FailKey, 0);
                Log($"\nRESULT {(failures == 0 ? "PASS" : "FAIL")} failures={failures}");
                EditorApplication.delayCall += () => Complete(failures == 0 ? 0 : 1);
            }
        }

        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !ValidationRunGate.TryAcquire(Key))
                throw new InvalidOperationException("The Play Mode validation editor is busy.");
            try
            {
                File.WriteAllText(Report, "Q06 Cargo Demo PvP " + DateTime.Now.ToString("s", CultureInfo.InvariantCulture) + "\n");
                SessionState.SetInt(FailKey, 0);
                PvpLogic();
                var catalog = IslandLobbyCatalog.Runtime(Resources.Load<IslandLobbyCatalog>("IslandLobby/Catalog"));
                var map = catalog ? catalog.maps.FirstOrDefault(m => m != null && m.id == MapId) : null;
                if (map == null) throw new InvalidOperationException(MapId + " missing from the lobby catalog");
                SessionState.SetBool(Key, true);
                EditorSceneManager.OpenScene(string.IsNullOrWhiteSpace(map.scenePath) ? ProjectPath.Find("Game.unity") : map.scenePath);
                EditorApplication.EnterPlaymode();
            }
            catch (Exception error)
            {
                SessionState.SetBool(Key, false);
                ValidationRunGate.Release(Key);
                Check(false, "setup: " + error.Message);
                Log("\nRESULT FAIL");
                Complete(1);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Choices()
        {
            if (!SessionState.GetBool(Key, false)) return;
            MatchSetup.FromLobby = false;
            MatchSetup.StartLocalSession = false;
            MatchChoices.ModeId = "demo";
            MatchChoices.MapId = MapId;
            MatchChoices.BotTarget = 0;
            MatchChoices.HandCount = 0;
            UnityEngine.Random.InitState(505);
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            try
            {
                if (EditorApplication.timeSinceStartup - wallStarted > 240) throw new TimeoutException("check ran over 240 s");
                TickDemo();
            }
            catch (Exception error)
            {
                Check(false, "play: " + error);
                EditorApplication.update -= Tick;
                EditorApplication.ExitPlaymode();
            }
        }

        static void PvpLogic()
        {
            ModeRules Rules(GameModeKind mode, bool ff, int teams) => new ModeRules { mode = mode, friendlyFire = ff, teamCount = teams, punchEnabled = true };
            Check(!ModeBotTactics.PlayersMayHarmEachOther(Rules(GameModeKind.Demo, false, 1)), "Q06 Demo, PvP off: players and bots may not harm each other");
            Check(ModeBotTactics.PlayersMayHarmEachOther(Rules(GameModeKind.Demo, true, 1)), "Q06 Demo, PvP on: harm allowed");
            Check(ModeBotTactics.PlayersMayHarmEachOther(Rules(GameModeKind.Demo, false, 2)), "Q06 team Demo keeps the team friendly-fire rule");
            Check(ModeBotTactics.PlayersMayHarmEachOther(Rules(GameModeKind.Survival, false, 1)), "Q06 Survival unchanged");
            Check(ModeBotTactics.PublicRelationship(GameModeKind.Demo, false, false, -1, -1, false, false) == BotRelationship.Neutral,
                "Q06 Demo bots see each other as Neutral when punches are not permitted");
        }

        static void TickDemo()
        {
            var session = Services.Session as CastlePlaySession;
            var runtime = MatchRuntime.Current as MatchModeRuntime;
            if (!session || !session.Bots() || !runtime || Services.World == null ||
                runtime.Frame?.phase != RoundPhase.Playing ||
                EditorApplication.timeSinceStartup - wallStarted < 4) return;

            var rules = runtime.Rules;
            if (!runtime.Authority || rules.mode != GameModeKind.Demo || MatchChoices.MapId != MapId ||
                ModeSimulation.TeamMode(rules))
                throw new InvalidOperationException("Q06 did not launch an authoritative non-team Cargo Demo round");

            if (demoBots == null)
            {
                Log($"MATCH map={MatchChoices.MapId} mode={rules.mode} phase={runtime.Frame.phase}");
                session.SurvivorBots.AutoFill = false;
                session.SurvivorBots.Clear();
                session.HandBots.Clear();
                if (session.Social != null) session.Social.VoiceEnabled = false;
                demoBots = new[] { session.Bots().SpawnBot(), session.Bots().SpawnBot() };
                if (demoBots.Any(x => !x || !x.Motor || !x.Motor.Alive))
                    throw new InvalidOperationException("Q06 failed to spawn two fresh live survivors");
                // Suppress autonomous attacks during the comparison. Their live motors and actor registration stay active.
                foreach (var bot in demoBots) bot.enabled = false;

                var world = Services.World;
                demoCenter = world.Center;
                demoCenter.y = Mathf.Max(world.TopHeight, world.WaterHeight(demoCenter)) + 6;
                var platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
                platform.name = "Q06 punch contact platform";
                platform.layer = Layers.Surface;
                platform.transform.position = demoCenter - Vector3.up * .5f;
                platform.transform.localScale = new Vector3(9, 1, 9);
                nextDemoCheck = Time.time + .3f;
                return;
            }

            if (Time.time < nextDemoCheck) return;
            var source = demoBots[0].Motor;
            var target = demoBots[1].Motor;
            var attacker = source.GetComponent<IModeActor>();
            var victim = target.GetComponent<IModeActor>();
            if (!source.Alive || !target.Alive || attacker?.IsBot != true || victim?.IsBot != true)
                throw new InvalidOperationException("Q06 combat pair is no longer two live bot actors");
            if (!runtime.Frame.players.Any(x => x.id == attacker.ActorId && x.alive && !x.dying) ||
                !runtime.Frame.players.Any(x => x.id == victim.ActorId && x.alive && !x.dying)) return;

            if (!punchStaged)
            {
                if (!SessionDevelopmentPolicy.CanExecuteLocal(session))
                    throw new InvalidOperationException("Q06 Demo tuning is unavailable to the local authority");

                var settings = rules.Copy();
                settings.healthEnabled = true;
                settings.punchEnabled = true;
                settings.friendlyFire = checkedPvpOff;
                // Use the Demo settings path so existing actor-rule snapshots are invalidated.
                runtime.Configure(settings);
                source.Place(demoCenter + Vector3.up * .04f - Vector3.forward * .7f, Quaternion.identity);
                target.Place(demoCenter + Vector3.up * .04f + Vector3.forward * .7f, Quaternion.identity);
                Physics.SyncTransforms();
                punchStaged = true;
                nextDemoCheck = Time.time + .15f;
                return;
            }

            var effective = runtime.RulesFor(source.gameObject);
            var held = runtime.EquipmentFor(attacker.ActorId);
            var origin = source.transform.position + Vector3.up * .6f + Vector3.forward * .25f;
            var toTarget = target.transform.position + Vector3.up * .6f - origin;
            float distance = toTarget.magnitude;
            float viewDistance = Vector3.Distance(origin, attacker.ViewPose.position);
            bool clear = !Physics.Raycast(origin, toTarget.normalized, distance,
                (1 << Layers.Block) | (1 << Layers.Surface), QueryTriggerInteraction.Ignore);
            Log(FormattableString.Invariant($"Q06 ready actor={attacker.ActorId} target={victim.ActorId} authority={runtime.Authority} basePunch={rules.punchEnabled} effectivePunch={effective.punchEnabled} health={effective.healthEnabled} basePvP={rules.friendlyFire} effectivePvP={effective.friendlyFire} carrying={effective.carryingFlag} held={held.kind} drawn={held.drawn} viewDistance={viewDistance:F2} targetDistance={distance:F2} clear={clear}"));
            if (!rules.punchEnabled || !effective.punchEnabled || !effective.healthEnabled ||
                rules.friendlyFire != checkedPvpOff || effective.friendlyFire != checkedPvpOff ||
                effective.carryingFlag || held.drawn || viewDistance > 3 || distance < .01f || distance >= 2.2f ||
                Vector3.Dot(toTarget.normalized, Vector3.forward) < .45f || !clear)
                throw new InvalidOperationException("Q06 staged bot pair does not meet the live punch prerequisites");

            float before = target.Health;
            bool pushed = false;
            void ObservePush(GameObject subject, Vector3 force) => pushed |= subject == target.gameObject && force.sqrMagnitude > .01f;
            GameEvents.Pushed += ObservePush;
            bool accepted;
            try
            {
                accepted = runtime.RequestPunch(source.gameObject, origin, Vector3.forward, 3);
            }
            finally { GameEvents.Pushed -= ObservePush; }
            float damage = before - target.Health;
            Log($"Q06 match={rules.mode} PvP={rules.friendlyFire} command={accepted} targetPush={pushed} healthLoss={damage:F2}");
            if (!checkedPvpOff)
            {
                Check(accepted && pushed && Mathf.Abs(damage) < .001f,
                    "Q06 Demo PvP off: a confirmed bot punch pushes without health loss");
                checkedPvpOff = true;
                punchStaged = false;
                nextDemoCheck = Time.time + Mathf.Max(.3f, effective.punchCooldown + .15f);
                return;
            }

            Check(accepted && pushed && damage > 0,
                "Q06 Demo PvP on: the same bot punch pushes and reduces health");
            EditorApplication.update -= Tick;
            EditorApplication.ExitPlaymode();
        }

        static void Check(bool pass, string label)
        {
            Log((pass ? "PASS " : "FAIL ") + label);
            if (!pass) SessionState.SetInt(FailKey, SessionState.GetInt(FailKey, 0) + 1);
        }

        static void Log(string text) => File.AppendAllText(Report, text + "\n");

        static void Complete(int result)
        {
            if (string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", "")))
            {
                if (Application.isBatchMode) EditorApplication.Exit(result);
                return;
            }
            Directory.CreateDirectory("Logs/Warm");
            File.WriteAllText("Logs/Warm/exit.txt", result.ToString(CultureInfo.InvariantCulture));
        }
    }
}
