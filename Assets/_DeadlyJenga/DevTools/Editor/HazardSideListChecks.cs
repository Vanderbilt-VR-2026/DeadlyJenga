using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Q15: a running disaster shows in the HUD's side "ACTIVE DISASTERS" list in every mode, not only
    // Survival. Real Game.unity in Play Mode with a stand-in match frame; desktop only.
    [InitializeOnLoad]
    public static class HazardSideListChecks
    {
        const string Key = "HazardSideListChecks";
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static string Output => Path.GetFullPath("Logs/Validation/HazardSideList");
        static bool failed;

        static HazardSideListChecks() => EditorApplication.playModeStateChanged += State;

        [MenuItem("Tools/Deadly Jenga/Validation/Check ongoing disaster side list (Q15)")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output, "report.txt"), "Q15 ongoing disaster side list: real Game.unity Play Mode, stand-in match frame. No headset claim.\n");
            SessionState.SetBool(Key + "Lobby", MatchSetup.FromLobby);
            SessionState.SetBool(Key + "Local", MatchSetup.StartLocalSession);
            SessionState.SetString(Key + "Mode", MatchSetup.ModeId ?? "");
            SessionState.SetString(Key + "Map", MatchSetup.MapId ?? "");
            SessionState.SetInt(Key + "Bots", MatchSetup.BotTarget);
            SessionState.SetInt(Key + "Hands", MatchSetup.HandCount);
            MatchSetup.FromLobby = true; MatchSetup.StartLocalSession = false; MatchSetup.ModeId = "demo";
            MatchSetup.MapId = "mode-christmas-town"; MatchSetup.BotTarget = 1; MatchSetup.HandCount = 0;
            SessionState.SetBool(Key + "Failed", false);
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void State(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                failed = false;
                Application.logMessageReceived += OnLog;
                var go = new GameObject("Hazard side list check");
                Object.DontDestroyOnLoad(go);
                go.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Application.logMessageReceived -= OnLog;
                SessionState.SetBool(Key, false);
                MatchSetup.FromLobby = SessionState.GetBool(Key + "Lobby", false);
                MatchSetup.StartLocalSession = SessionState.GetBool(Key + "Local", false);
                MatchSetup.ModeId = SessionState.GetString(Key + "Mode", "");
                MatchSetup.MapId = SessionState.GetString(Key + "Map", "");
                MatchSetup.BotTarget = SessionState.GetInt(Key + "Bots", 0);
                MatchSetup.HandCount = SessionState.GetInt(Key + "Hands", 0);
                failed |= SessionState.GetBool(Key + "Failed", false);
                int exitCode = failed ? 2 : 0;
                Log("COMPLETE " + (failed ? "FAIL" : "PASS"));
                if (SessionState.GetString("DJWarm.id", "") != "")
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt", exitCode.ToString());
                }
                else if (Application.isBatchMode) EditorApplication.Exit(exitCode);
            }
        }

        static void OnLog(string message, string stack, LogType kind)
        {
            if (kind is LogType.Error or LogType.Exception or LogType.Assert)
            {
                failed = true;
                SessionState.SetBool(Key + "Failed", true);
                Log("ERROR " + message + "\n" + stack);
            }
        }

        static void Log(string message)
        {
            File.AppendAllText(Path.Combine(Output, "report.txt"), message + "\n");
            Debug.Log(message);
        }

        static void Check(bool pass, string description)
        {
            Log((pass ? "PASS " : "FAIL ") + description);
            if (!pass) { failed = true; SessionState.SetBool(Key + "Failed", true); }
        }

        static IEnumerator Guard()
        {
            var run = Checks();
            while (true)
            {
                bool next;
                try { next = run.MoveNext(); }
                catch (Exception e) { failed = true; Log("FAIL " + e); break; }
                if (!next) break;
                yield return run.Current;
            }
            SessionState.SetBool(Key + "Failed", failed);
            EditorApplication.ExitPlaymode();
        }

        sealed class FakeDisaster : IDisasterState
        {
            public float warning;
            public DisasterFrame Capture() => new DisasterFrame { kind = "Earthquake", label = "Earthquake", warning = warning, remaining = 20 };
        }

        sealed class Fixture : IMatchRuntime
        {
            readonly IMatchRuntime source;
            public Fixture(IMatchRuntime source) { this.source = source; }
            public MatchFrame Frame { get; set; }
            public ModeRules Rules => Frame.rules;
            public string LocalActorId => source.LocalActorId;
            public bool Authority => true;
            public IModeActor FindActor(string id) => source.FindActor(id);
            public Transform FindParticipantRoot(string id) => source.FindParticipantRoot(id);
            public ModeRules RulesFor(GameObject actor) => Rules;
            public bool CanClimb(GameObject actor, IClimbable climbable) => true;
            public bool RequestPunch(GameObject source, Vector3 origin, Vector3 direction, float speed) => false;
            public void Configure(ModeRules rules) { }
            public void StartRound() { }
            public void ReturnToLobby() { }
            public void NextSpectator(int step) { }
            public void ActivateHandPower(float seconds) { }
        }

        static IEnumerator Checks()
        {
            Application.runInBackground = true;
            AudioListener.volume = 0;
            float deadline = Time.realtimeSinceStartup + 60;
            while (!(Services.Session is CastlePlaySession s && s.Modes) && Time.realtimeSinceStartup < deadline) yield return null;
            var session = Services.Session as CastlePlaySession;
            if (!session || !session.Modes) throw new InvalidOperationException("Game did not initialize");
            float settle = Time.realtimeSinceStartup + 3;
            while (Time.realtimeSinceStartup < settle) yield return null;
            var original = MatchRuntime.Current;
            var hud = session.GetComponent<CandyMatchHud>();
            Check(hud, "Match HUD present");
            if (!hud) yield break;
            // The incoming-disaster popup plays DisasterWarningTone; it should resolve to the approved siren clip.
            var engine = DeadlyJenga.CandyAudio.CandyAudioEngine.Instance;
            DeadlyJenga.CandyAudio.CandyAudioCue warningCue = null;
            bool hasCue = engine && engine.TryGetCue(DeadlyJenga.CandyAudio.CandySound.DisasterWarningTone, out warningCue);
            var siren = hasCue && warningCue.variants != null && warningCue.variants.Length > 0 ? warningCue.variants[0] : null;
            Check(siren && siren.name == "DisasterPopupSiren" && siren.length > 1.5f && siren.length < 3f,
                $"Disaster popup cue uses the DisasterPopupSiren resource clip: engine={(bool)engine} clip={(siren ? siren.name : "none")} length={(siren ? siren.length : 0):0.00}s");
            var fixture = new Fixture(original);
            var disaster = new FakeDisaster();
            DisasterStates.Active.Add(disaster);
            try
            {
                foreach (var mode in new[] { GameModeKind.Survival, GameModeKind.TeamTickets, GameModeKind.Vip, GameModeKind.Demo })
                {
                    fixture.Frame = JsonUtility.FromJson<MatchFrame>(JsonUtility.ToJson(original.Frame));
                    fixture.Frame.rules = ModeSimulation.Defaults(mode);
                    fixture.Frame.phase = RoundPhase.Playing;
                    fixture.Frame.disasterWarning = null;
                    fixture.Frame.remaining = 120;
                    MatchRuntime.Current = fixture;
                    disaster.warning = 0;
                    var list = Refresh(session, hud);
                    string expected = (string)typeof(CandyMatchHud).Assembly.GetType("DeadlyJenga.Presentation.CandyDisasterWarningCard").GetMethod("DisplayName", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Invoke(null, new object[] { "Earthquake" });
                    Check(list.enabled && list.text.Contains(expected), $"{mode}: running Earthquake is listed at the side: enabled={list.enabled} text='{list.text.Replace('\n', '|')}'");
                    disaster.warning = 5;
                    list = Refresh(session, hud);
                    Check(!list.enabled, $"{mode}: a disaster still counting down is not listed as ongoing");
                }
            }
            finally
            {
                DisasterStates.Active.Remove(disaster);
                MatchRuntime.Current = original;
            }
        }

        static Text Refresh(CastlePlaySession session, CandyMatchHud hud)
        {
            session.SetMenu(false);
            typeof(CandyMatchHud).GetField("sampleAt", Any).SetValue(hud, 0f);
            typeof(CandyMatchHud).GetMethod("Update", Any).Invoke(hud, null);
            Canvas.ForceUpdateCanvases();
            return (Text)typeof(CandyMatchHud).GetField("activeDisasters", Any).GetValue(hud);
        }
    }
}
