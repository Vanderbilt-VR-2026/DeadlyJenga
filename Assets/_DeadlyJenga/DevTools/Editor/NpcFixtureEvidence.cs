using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    internal static class NpcFixtureEvidence
    {
        public static void Begin(string sessionKey, string fixture)
        {
            string run = SessionState.GetString("DJWarm.id", "");
            if (!Guid.TryParseExact(run, "N", out _)) run = Guid.NewGuid().ToString("N");
            string directory = ProjectPath.Report(Path.Combine(fixture, run));
            Directory.CreateDirectory(directory);
            SessionState.SetString(sessionKey, directory);
            Announce(sessionKey, "begin");
        }

        public static string Output(string sessionKey, string fileName) =>
            Path.Combine(SessionState.GetString(sessionKey, ""), fileName);

        public static void Announce(string sessionKey, string stage)
        {
            Debug.Log($"NPC EVIDENCE {stage} {SessionState.GetString(sessionKey, "")}");
        }
    }
}
