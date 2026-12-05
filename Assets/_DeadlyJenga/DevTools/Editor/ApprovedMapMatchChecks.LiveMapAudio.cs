using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Q111: the Showtime Plaza miniature plays what you would hear in the live match.
    public static partial class ApprovedMapMatchChecks
    {
        public static void RunMarinaLiveAudio() => Start("castle::marina-audio");

        static readonly (string hazard, CandySound loop)[] LiveMapDisasters =
        {
            ("Earthquake", CandySound.EarthRumble), ("Tornado", CandySound.CycloneWind),
            ("Fire", CandySound.FireCrackle), ("Icey", CandySound.FrostCreak), ("AcidRain", CandySound.AcidSizzle),
        };

        static IEnumerator CheckMarinaLiveAudio(CastlePlaySession session)
        {
            var engine = CandyAudioEngine.Instance;
            if (!Check(engine, "Candy audio engine running")) yield break;
            var voices = new List<(CandySound sound, AudioSource source, bool bed)>();
            int RemoteCount() { engine.CollectRemote(voices); return voices.Count; }

            yield return null;
            Check(engine.RemoteEar == null && RemoteCount() == 0, "In the match itself the miniature plays nothing");

            session.VisitLobby();
            yield return null;
            var annex = Object.FindObjectsByType<IslandLobby>(FindObjectsSortMode.None).FirstOrDefault(lobby => lobby.VisitingLobby);
            if (!Check(annex, "Live lobby visit created")) yield break;
            var rig = annex.GetComponentInChildren<LobbyLiveMapAudio>(true);
            if (!Check(rig, "Live map audio rig attached to the miniature")) { session.ReturnToMatch(); yield break; }
            var table = rig.transform.position;
            int peak = 0;
            try
            {
                annex.Player.Place(annex.transform.TransformPoint(new Vector3(0, 1.92f, 5.2f)), annex.transform.rotation);
                float until = Time.realtimeSinceStartup + 6;
                while (Time.realtimeSinceStartup < until && !(rig.Live && RemoteCount() > 0 && voices.Any(v => v.bed))) yield return null;
                float wait = Time.realtimeSinceStartup + .8f;
                while (Time.realtimeSinceStartup < wait) { peak = Mathf.Max(peak, RemoteCount()); yield return null; }
                RemoteCount();
                var bed = voices.Where(v => v.bed).ToArray();
                Note($"listener-to-table={(engine.Listener ? Vector3.Distance(engine.Listener.position, table) : -1):F1}m ear={rig.Ear} " +
                     $"followed={rig.Followed?.DisplayName ?? "(map centre)"} bed=[{string.Join(", ", bed.Select(v => v.sound + " vol " + v.source.volume.ToString("F2")))}]");
                Check(rig.Live && ReferenceEquals(engine.RemoteEar, rig) && bed.Length > 0 && bed.Length <= 2 &&
                      bed.All(v => v.source.isPlaying && v.source.volume > 0 && v.source.spatialBlend > .99f &&
                                   Vector3.Distance(v.source.transform.position, table) < 1.6f &&
                                   v.source.maxDistance <= 25.01f && v.source.rolloffMode == AudioRolloffMode.Linear),
                      $"Bed plays 3D at the miniature ({bed.Length} loops, rolloff {rig.MinDistance}-{rig.MaxDistance} m)");

                var choice = LiveMapDisasters.FirstOrDefault(d => DemoDisasters.Prefabs.Any(p => p && p.name == d.hazard));
                if (Check(choice.hazard != null, "map offers a looping disaster for the miniature"))
                {
                    var prefab = DemoDisasters.Prefabs.First(p => p && p.name == choice.hazard);
                    var settings = DemoDisasters.Values(session, prefab);
                    var options = prefab.GetComponent<IDemoHazard>();
                    for (int i = 0; options != null && i < options.Parameters.Count; i++)
                        if (options.Parameters[i].id == "warning") settings[i] = options.Parameters[i].Clamp(0);
                    float started = Time.realtimeSinceStartup;
                    bool began = Check(DemoDisasters.ExecuteForMode(session, choice.hazard, settings),
                        $"{choice.hazard} starts in the match during the visit");
                    (CandySound sound, AudioSource source, bool bed) heard = default;
                    while (began && Time.realtimeSinceStartup < started + 3)
                    {
                        peak = Mathf.Max(peak, RemoteCount());
                        heard = voices.FirstOrDefault(v => !v.bed && v.sound == choice.loop && v.source.volume > 0);
                        if (heard.source) break;
                        yield return null;
                    }
                    float latency = Time.realtimeSinceStartup - started;
                    Check(heard.source && latency <= 1.25f && Vector3.Distance(heard.source.transform.position, table) < 1.6f &&
                          heard.source.spatialBlend > .99f,
                          $"{choice.hazard} loop {choice.loop} plays at the miniature after {latency:F2}s");
                    float sample = Time.realtimeSinceStartup + 3;
                    while (Time.realtimeSinceStartup < sample) { peak = Mathf.Max(peak, RemoteCount(), engine.RemoteVoices); yield return null; }
                    RemoteCount();
                    Note($"during {choice.hazard}: remote=[{string.Join(", ", voices.Select(v => v.sound + (v.bed ? "(bed)" : "")))}] " +
                         $"engine active voices={engine.ActiveVoices}");
                    DemoDisasters.StopAll(session);
                }
                Check(peak > 0 && peak <= LobbyLiveMapAudio.VoiceCap, $"Remote voices stay within the cap: peak {peak} of {LobbyLiveMapAudio.VoiceCap}");
            }
            finally { session.ReturnToMatch(); }

            float quiet = Time.realtimeSinceStartup + 2;
            while (Time.realtimeSinceStartup < quiet && (engine.RemoteEar != null || RemoteCount() > 0)) yield return null;
            Check(engine.RemoteEar == null && RemoteCount() == 0, "Leaving the lobby fades the miniature to silence");

            yield return ReturnFromMatch(session);
            var lobby = IslandLobby.Current;
            if (lobby && lobby.Player != null)
                lobby.Player.Place(lobby.transform.TransformPoint(new Vector3(0, 1.92f, 5.2f)), lobby.transform.rotation);
            float idle = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < idle) { peak = Mathf.Max(peak, RemoteCount()); yield return null; }
            var lobbyRig = lobby ? lobby.GetComponentInChildren<LobbyLiveMapAudio>(true) : null;
            Check(engine.RemoteEar == null && RemoteCount() == 0 && (!lobbyRig || !lobbyRig.Live),
                "With no live match the miniature is silent");
        }
    }
}
