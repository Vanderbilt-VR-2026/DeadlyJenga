using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype.Editor
{
    public static class CrossProcessPeerBuild
    {
        [Serializable]
        sealed class PlayerArtifact
        {
            public string path;
            public string sha256;
        }

        [Serializable]
        sealed class Receipt
        {
            public string result;
            public string unity;
            public string player;
            public bool scriptsOnly;
            public string[] enabledScenes;
            public PlayerArtifact[] retainedArtifacts;
            public PlayerArtifact[] artifacts;
        }

        const string FixtureAssembly = "DeadlyJenga_Data/Managed/DeadlyJenga.DevTools.dll";
        static readonly string[] artifactPaths =
        {
            "DeadlyJenga.exe",
            FixtureAssembly,
            "DeadlyJenga_Data/Managed/DeadlyJenga.GameSession.dll",
            "DeadlyJenga_Data/Managed/DeadlyJenga.Core.dll",
            "DeadlyJenga_Data/Managed/DeadlyJenga.Characters.dll",
            "DeadlyJenga_Data/Managed/Fusion.Runtime.dll",
            "DeadlyJenga_Data/globalgamemanagers"
        };

        static PlayerArtifact[] HashArtifacts(string output) => Array.ConvertAll(artifactPaths, path =>
        {
            using var stream = File.OpenRead(Path.Combine(output, path));
            using var hash = SHA256.Create();
            return new PlayerArtifact
            {
                path = path,
                sha256 = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant()
            };
        });

        public static void RunBatch() => BuildAndExit(false);
        public static void RunScriptsOnlyBatch() => BuildAndExit(true);

        public static void RunDeathWorldLabelControlPayloadBatch()
        {
            if (!Application.isBatchMode)
                throw new InvalidOperationException("Use a checked cold editor for the standalone script payload.");
            try
            {
                WriteDeathWorldLabelControlPayload();
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        static void WriteDeathWorldLabelControlPayload()
        {
            string root = Path.GetFullPath(Path.Combine("Logs", "Validation", "DeathWorldLabelControlPayload",
                Guid.NewGuid().ToString("N")));
            string output = Path.Combine(root, "Compiled");
            var disk = new DriveInfo(Path.GetPathRoot(root));
            if (disk.AvailableFreeSpace < (1L << 30))
                throw new IOException("World-label control payload compilation needs at least 1 GiB free.");
            Directory.CreateDirectory(output);
            var settings = new UnityEditor.Build.Player.ScriptCompilationSettings
            {
                target = BuildTarget.StandaloneWindows64,
                group = BuildTargetGroup.Standalone,
                options = UnityEditor.Build.Player.ScriptCompilationOptions.DevelopmentBuild
            };
            var result = UnityEditor.Build.Player.PlayerBuildInterface.CompilePlayerScripts(settings, output);
            const string name = "DeadlyJenga.Presentation.dll";
            var files = Directory.GetFiles(output, name, SearchOption.AllDirectories);
            if (result.assemblies == null || !result.assemblies.Any(item => Path.GetFileName(item) == name) || files.Length != 1)
                throw new InvalidOperationException("Unity did not return an unambiguous Presentation player assembly.");
            using var stream = File.OpenRead(files[0]);
            using var hash = SHA256.Create();
            var artifact = new PlayerArtifact
            {
                path = files[0],
                sha256 = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant()
            };
            var receipt = Path.Combine(root, "payload-receipt.json");
            File.WriteAllText(receipt, JsonUtility.ToJson(artifact, true));
            Debug.Log("Death world-label control payload receipt " + receipt);
        }

        public static void RunCandyComparisonPlayerBatch()
        {
            const long retainedPlayerBytes = 2122544319L;
            const long reserveBytes = 1L << 30;
            long minimum = retainedPlayerBytes * 2 + reserveBytes;
            var volume = new DriveInfo(Path.GetPathRoot(Path.GetFullPath("Builds")));
            long free = volume.AvailableFreeSpace;
            Debug.Log($"Candy player storage free={free} bytes minimum={minimum} bytes");
            if (free < minimum)
                throw new IOException("Candy comparison needs room for a fresh player, one staging copy, and a 1 GiB reserve.");
            RunNpcPlayersBatch();
        }

        // Keep the NPC candidate separate from previously retained player builds.
        public static void RunNpcPlayersBatch()
        {
            string id = SessionState.GetString("DJWarm.id", "");
            if (!Guid.TryParseExact(id, "N", out _)) id = Guid.NewGuid().ToString("N");
            BuildAndExit(false, Path.Combine("Builds", "NpcPeerChecks", id));
        }

        static void BuildAndExit(bool scriptsOnly, string npcOutput = null)
        {
            var output = Path.GetFullPath(npcOutput ?? "Builds/IntegrationSweep");
            var player = Path.Combine(output, "DeadlyJenga.exe");
            var receipt = new Receipt
            {
                unity = Application.unityVersion,
                player = player,
                scriptsOnly = scriptsOnly,
                enabledScenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray()
            };
            int exitCode = 1;
            try
            {
                if (scriptsOnly) receipt.retainedArtifacts = HashArtifacts(output);
                receipt.result = CrossProcessBuild.BuildSmokePlayer(player, scriptsOnly);
                if (!receipt.result.StartsWith("Succeeded ", StringComparison.Ordinal) || !File.Exists(player))
                    throw new InvalidOperationException(receipt.result);
                receipt.artifacts = HashArtifacts(output);
                if (scriptsOnly)
                {
                    for (int i = 0; i < receipt.artifacts.Length; i++)
                    {
                        var artifact = receipt.artifacts[i];
                        bool changed = artifact.sha256 != receipt.retainedArtifacts[i].sha256;
                        if (artifact.path == FixtureAssembly && !changed)
                            throw new InvalidOperationException("Scripts-only build did not update the fixture assembly.");
                        if (artifact.path != FixtureAssembly && changed)
                            throw new InvalidOperationException("Scripts-only build changed retained player artifact " + artifact.path);
                    }
                }
                exitCode = 0;
            }
            catch (Exception error)
            {
                receipt.result = error.ToString();
                Debug.LogError(error);
            }
            finally
            {
                Directory.CreateDirectory("Logs/Validation");
                var json = JsonUtility.ToJson(receipt, true);
                if (npcOutput == null)
                {
                    File.WriteAllText("Logs/Validation/CrossProcessPeerBuild.json", json);
                    EditorApplication.Exit(exitCode);
                }
                else
                {
                    Directory.CreateDirectory(output);
                    File.WriteAllText(Path.Combine(output, "build-receipt.json"), json);
                    Debug.Log("NPC peer player build receipt " + Path.Combine(output, "build-receipt.json"));
                    if (string.IsNullOrEmpty(SessionState.GetString("DJWarm.id", ""))) EditorApplication.Exit(exitCode);
                    else
                    {
                        Directory.CreateDirectory("Logs/Warm");
                        File.WriteAllText("Logs/Warm/exit.txt", exitCode.ToString());
                    }
                }
            }
        }
    }
}
