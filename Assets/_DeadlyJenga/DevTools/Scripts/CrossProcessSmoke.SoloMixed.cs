#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CrossProcessSmoke
    {
        static bool StackSolo => Environment.GetCommandLineArgs().Contains("--dj-mixed-stack-solo");
        bool soloStackPassed = true;

        void CheckStackOutcome(bool ok, string message, bool solo)
        {
            if (!solo)
            {
                Require(ok, message);
                return;
            }

            // Preserve the actual Lobby return even when the measured workload misses a gate.
            File.AppendAllText(Report, (ok ? "PASS " : "FAIL ") + message + "\n");
            soloStackPassed &= ok;
        }

        IEnumerator CheckSoloMixedStack()
        {
            var args = Environment.GetCommandLineArgs();
            Require(role == "solo" && !ScaleTest && !FullRound && !MatchTest && !VipMatch &&
                PlayApprovedMaps.Contains(StackMap) && args.Contains("--dj-frame-profile") &&
                args.Contains("--dj-frame-profile-match-hold"),
                "Solo mixed stack needs role solo, one Play Approved map, and both frame-hold flags");
            Require(Application.platform == RuntimePlatform.WindowsPlayer && Debug.isDebugBuild &&
                !Application.isBatchMode && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null,
                "A graphical Windows development player owns this solo observation");
            int bots = ScaleArg("--dj-match-bots", 0);
            Require(bots >= 0 && bots <= 99, "Requested solo bot count is within the game population range");
            bool nearProfile = args.Contains("--dj-walled-near-profile");
            bool nearBatch = args.Contains("--dj-walled-near-batch");
            if (nearProfile || nearBatch)
                Require(nearProfile && StackMap == "mode-walled-castle", "Walled Castle near crate experiment owns this run");

            HomeSession home = null;
            yield return Until(() => (home = FindFirstObjectByType<HomeSession>()) && !string.IsNullOrEmpty(home.Region),
                "Home initializes its room connection", 90);
            CrossProcessFrameEvidence.BeginAdmission();
            home.Demo();
            yield return Until(() => IslandLobby.Current && NetworkActors.Alive(IslandLobby.Current.Player) &&
                IslandLobby.Current.CanConfigure, "Home Developer enters the configurable private local Lobby", 90);

            var lobby = IslandLobby.Current;
            var room = lobby.Room;
            Require(room && !room.Connected, "The local Demo Lobby has no connected multiplayer room");
            Require(lobby.SelectMode("demo"), "Lobby terminal accepts Demo");
            yield return Until(() => lobby.SelectedModeId == "demo", "Lobby selects Demo", 30);
            Require(lobby.SelectMap(StackMap), "Lobby terminal accepts " + StackMap);
            yield return Until(() => lobby.SelectedMapId == StackMap, "Lobby selects " + StackMap, 30);

            var setup = room.Setup;
            setup.population = 1 + bots;
            setup.hands = 0;
            setup.rules.healthEnabled = true;
            setup.rules.countdownSeconds = 0;
            setup.rules.automaticDisasters = false;
            room.ConfigureSetup(setup);
            yield return Until(() => lobby.CanStart && !lobby.StartPending &&
                room.Setup.population == 1 + bots,
                "Local Lobby is ready to launch the configured workload", 30);
            lobby.StartOrCancel();

            CastlePlaySession session = null;
            yield return Until(() => (session = Services.Session as CastlePlaySession) &&
                session.Modes?.Frame?.phase == RoundPhase.Playing && session.HasWorldAuthority &&
                MatchSetup.MapId == StackMap && Services.World?.Blocks?.Count > 0 && !room.Connected,
                "Selected map and production Demo round are active in the native player", 100);
            Require(!session.IsVR && !session.Modes.Rules.automaticDisasters,
                "Solo measures desktop rendering with only the explicitly triggered hazard stack");
            session.SetMenu(false);

            var survivor = session.Player as CastleSurvivor;
            var arrival = session.GetComponent<PlayerSpawnArrival>();
            yield return Until(() => survivor && survivor.Alive && survivor.Grounded &&
                survivor.StandingSurface && (!arrival || !arrival.Active) &&
                session.ActiveCamera && session.ActiveCamera.isActiveAndEnabled && !session.ActiveCamera.targetTexture,
                "A live survivor reached authored footing and its desktop camera targets the backbuffer", 60);
            yield return Until(() => session.SurvivorBots.Count == bots,
                $"Production population reaches {bots} local survivor bots", 80);

            var roster = new Dictionary<string, (int instance, Vector3 origin)>(StringComparer.Ordinal);
            string ActorId(GameObject bot) =>
                bot.GetComponent<ISocialBot>()?.NetworkId ?? bot.GetComponent<IModeActor>()?.ActorId;
            foreach (var bot in session.SurvivorBots.Members)
                if (bot && ActorId(bot) is { Length: > 0 } id)
                    roster[id] = (bot.GetInstanceID(), bot.transform.position);
            Require(roster.Count == bots, "All requested starting bots have distinct actor identities");

            var moved = new HashSet<string>(StringComparer.Ordinal);
            bool sameCohort = true;
            void SampleBots()
            {
                int seen = 0;
                foreach (var bot in session.SurvivorBots.Members)
                {
                    if (!bot || ActorId(bot) is not { Length: > 0 } id ||
                        !roster.TryGetValue(id, out var original) || original.instance != bot.GetInstanceID()) continue;
                    seen++;
                    if ((bot.transform.position - original.origin).sqrMagnitude > 1f) moved.Add(id);
                }
                sameCohort &= seen == bots && session.SurvivorBots.Count == bots;
            }

            File.AppendAllText(Report,
                $"SOLO map={StackMap} tier={StackTier} bots={bots} {Application.unityVersion} " +
                $"fixture={GetType().Assembly.ManifestModule.ModuleVersionId} gfx={SystemInfo.graphicsDeviceType} " +
                $"screen={Screen.width}x{Screen.height} targetFrameRate={Application.targetFrameRate} vSync={QualitySettings.vSyncCount} " +
                $"walledNear={(nearBatch ? "treatment" : nearProfile ? "control" : "off")}\n");
            yield return CheckMixedStack(room, session, bots, SampleBots, () => roster.Keys, solo: true);
            CheckStackOutcome(sameCohort && (bots == 0 || moved.Count > 0),
                $"Original solo roster stayed present and {moved.Count}/{bots} bots moved", solo: true);

            Require(room.ReturnMatchToLobby(), "Local game requests normal return to Lobby");
            yield return Until(() => SceneManager.GetActiveScene().name == "Lobby" && IslandLobby.Current &&
                NetworkActors.Alive(IslandLobby.Current.Player) && !FindFirstObjectByType<CastlePlaySession>() &&
                !room.Connected, "Native player returned to the usable local Lobby", 90);
            Require(soloStackPassed, "All standalone mixed-disaster phase gates passed");
        }

        sealed class SoloStackCameraEvidence : IDisposable
        {
            readonly CastlePlaySession session;
            int lastFrame = -1;
            public string Phase { get; set; } = "approach";
            public int Total { get; private set; }
            public int Approach { get; private set; }
            public int Overlap { get; private set; }
            public int Recovery { get; private set; }

            public SoloStackCameraEvidence(CastlePlaySession session)
            {
                this.session = session;
                RenderPipelineManager.endCameraRendering += OnCameraRendered;
            }

            void OnCameraRendered(ScriptableRenderContext _, Camera camera)
            {
                if (!session || camera != session.ActiveCamera || camera.targetTexture ||
                    camera.cameraType != CameraType.Game || lastFrame == Time.frameCount) return;
                lastFrame = Time.frameCount;
                Total++;
                switch (Phase)
                {
                    case "approach": Approach++; break;
                    case "overlap": Overlap++; break;
                    case "recovery": Recovery++; break;
                }
            }

            public void Dispose() => RenderPipelineManager.endCameraRendering -= OnCameraRendered;
        }
    }
}
#endif
