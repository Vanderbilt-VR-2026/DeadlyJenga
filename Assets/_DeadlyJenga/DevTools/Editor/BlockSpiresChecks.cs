using System;
using System.Collections;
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
    public static partial class BlockSpiresChecks
    {
        const string Key = "BlockSpiresChecks";
        static IEnumerator steps;
        static int failures;
        static string Report => ProjectPath.Report(Key + (IsTwin ? "-TwinIsland" : "") + ".txt");
        static bool IsTwin => SessionState.GetBool(Key + "Twin", false);
        [Serializable] sealed class Scenes { public SceneSetup[] values; }

        static BlockSpiresChecks()
        {
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.update += Tick;
        }

        public static void Run() => Start(false);
        public static void RunTwinIsland() => Start(true);

        static void Start(bool twin)
        {
            var scenes = EditorSceneManager.GetSceneManagerSetup();
            if (scenes.Any(s => s.isLoaded && (string.IsNullOrEmpty(s.path) ||
                UnityEngine.SceneManagement.SceneManager.GetSceneByPath(s.path).isDirty)))
                throw new InvalidOperationException("Save the open scene before running the fixture.");
            if (!EditorApplication.ExecuteMenuItem("Tools/Deadly Jenga/Validate Disaster Setup"))
                throw new InvalidOperationException("Disaster validator unavailable.");
            var cube = AssetDatabase.LoadAssetAtPath<Mesh>(ProjectPath.Find(twin ? "Block Spires Twin Molded Cube.asset" : "Block Spires Molded Cube.asset"));
            var beach = AssetDatabase.LoadAssetAtPath<Mesh>(ProjectPath.Find(twin ? "Block Spires Twin Sandbank.asset" : "Block Spires Sandbank.asset"));
            bool validCube = cube && (twin
                ? cube.subMeshCount == 3 && Enumerable.Range(0, 3).Sum(i => (long)cube.GetIndexCount(i)) >= 10800
                : cube.GetIndexCount(0) == 7050);
            if (!validCube || !beach || beach.GetIndexCount(0) != (twin ? 11040 : 5520))
                throw new InvalidOperationException("Could not import the approved Blender meshes.");
            SessionState.SetString(Key + "Scenes", JsonUtility.ToJson(new Scenes { values = scenes }));
            SessionState.SetBool(Key + "Twin", twin);
            SessionState.SetBool(Key + "Passed", false);
            SessionState.SetBool(Key + "Background", Application.runInBackground);
            File.WriteAllText(Report, twin ? "Block Spires, Play Approved Lobby.unity -> Twin Island Game.unity, desktop staged inputs.\n"
                : "Block Spires, desktop Game.unity, staged gameplay inputs.\n");
            SessionState.SetBool(Key, true);
            EditorSceneManager.OpenScene(ProjectPath.Find(twin ? "Lobby.unity" : "Game.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                failures = 0;
                if (IsTwin) Application.runInBackground = true;
                steps = IsTwin ? Flatten(PlayTwinIsland()) : Play();
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.EraseBool(Key);
                if (IsTwin) Application.runInBackground = SessionState.GetBool(Key + "Background", false);
                SessionState.EraseBool(Key + "Twin");
                var previous = JsonUtility.FromJson<Scenes>(SessionState.GetString(Key + "Scenes", "")).values;
                if (previous.Any(scene => scene.isActive && !string.IsNullOrEmpty(scene.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(previous);
                int exitCode = SessionState.GetBool(Key + "Passed", false) ? 0 : 2;
                if (SessionState.GetString("DJWarm.id", "") != "")
                {
                    Directory.CreateDirectory("Logs/Warm");
                    File.WriteAllText("Logs/Warm/exit.txt", exitCode.ToString());
                }
                else if (Application.isBatchMode) EditorApplication.Exit(exitCode);
            }
        }

        static void Tick()
        {
            if (steps == null) return;
            try { if (steps.MoveNext()) return; }
            catch (Exception e) { Check(false, e.ToString()); }
            (steps as IDisposable)?.Dispose();
            steps = null;
            File.AppendAllText(Report, $"COMPLETE failures={failures}\n");
            SessionState.SetBool(Key + "Passed", failures == 0);
            EditorApplication.ExitPlaymode();
        }

        static void Check(bool pass, string note)
        {
            if (!pass) failures++;
            string line = (pass ? "PASS " : "FAIL ") + note;
            File.AppendAllText(Report, line + "\n");
            Debug.Log(line);
        }

        static IEnumerator Play()
        {
            MatchSetup.MapId = ClassicMapId;
            MatchSetup.ModeId = "demo";
            MatchSetup.FromLobby = true;
            MatchSetup.StartLocalSession = false;
            MatchSetup.BotTarget = 1;
            MatchSetup.HandCount = 0;
            EditorSceneManager.LoadSceneInPlayMode(ProjectPath.Find("Game.unity"), new UnityEngine.SceneManagement.LoadSceneParameters());
            float deadline = Time.realtimeSinceStartup + 45;
            CastleGenerator map;
            while (!(Services.World is CastleGenerator current && current.settings.layoutPreset == BlockSpiresLayout.Preset &&
                   current.Bodies.Count > 0 && Services.Session?.Player is CastleSurvivor))
            {
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Catalog map startup.");
                yield return null;
            }
            map = (CastleGenerator)Services.World;
            var session = Services.Session;
            var player = (CastleSurvivor)session.Player;
            var layout = BlockSpiresLayout.Build();
            var bodies = map.Bodies;
            Check(bodies.Count == 710 && bodies.Count == layout.Count && bodies.All(b => b.GetComponent<MagneticBlock>().Supported && b.GetComponent<CastleBlock>().CanClimb),
                $"{bodies.Count} individually supported climbable blocks");
            var beach = map.foundation.GetComponent<MeshCollider>();
            Check(beach && beach.sharedMesh && beach.sharedMesh.GetIndexCount(0) == 5520 &&
                map.foundation.GetComponent<ILethalGround>() != null, "Authored Blender sandbank supplies the lethal ground collider");
            if (beach)
            {
                var footings = layout.Where(p => p.Course == 0).ToArray();
                Check(footings.Length == 37 && footings.All(p =>
                    beach.Raycast(new Ray(map.transform.TransformPoint(p.Position), Vector3.down), out var hit, .65f) &&
                    Mathf.Abs(hit.point.y - map.transform.position.y) < .13f), "All 37 columns bear on the imported sandbank");
            }
            float end = Time.fixedTime + 3;
            while (Time.fixedTime < end) yield return null;
            float drift = bodies.Select((b,i) => Vector3.Distance(b.position, map.transform.TransformPoint(layout[i].Position))).Max();
            Check(drift < .15f, $"Three physics seconds, worst drift {drift:F3} m");
            session.SetMenu(false);
            session.SurvivorBots.AutoFill = false;
            session.SurvivorBots.Clear();
            session.HandBots.Clear();
            var wide = new GameObject("Block Spires review camera").AddComponent<Camera>();
            wide.enabled = false;
            wide.CopyFrom(session.ActiveCamera);
            wide.enabled = false;
            wide.transform.position = new Vector3(6.5f,30,-12f);
            wide.transform.LookAt(new Vector3(0,16.5f,0));
            wide.fieldOfView = 77;
            Capture(wide, "wide");
            UnityEngine.Object.Destroy(wide.gameObject);

            player.Place(new Vector3(-1.5f * BlockSpiresLayout.Pitch,25.08f,-.5f * BlockSpiresLayout.Pitch), Quaternion.Euler(0,60,0));
            yield return null;
            player.viewCamera.transform.localRotation = Quaternion.Euler(32,0,0);
            Capture(player.viewCamera, "summit");
            // Start on the first cube above lethal sand and climb the remaining landings.
            player.Teleport(new Vector3(.5f * BlockSpiresLayout.Pitch, 1.06f, 4.5f * BlockSpiresLayout.Pitch),
                Quaternion.LookRotation(Vector3.back));
            player.viewCamera.transform.localRotation = Quaternion.identity;
            bool enabled = player.enabled;
            bool externallyDriven = player.externallyDriven;
            player.externallyDriven = true;
            player.RefreshMode();
            player.enabled = false;
            bool grabbed = false, pictured = false, respawned = false;
            void TrackRespawn(GameObject who, GameObject source) { if (who == player.gameObject) respawned = true; }
            GameEvents.Eliminated += TrackRespawn;
            try
            {
                foreach (float height in new[] {5f,12f,19f,26f})
                {
                    for (int i = 0; i < 800 && !respawned && !(player.Grounded && player.FootPosition.y >= height - .12f); i++)
                    {
                        player.InputSuspended = false;
                        player.Simulate(Vector2.up, false, .02f, true);
                        grabbed |= player.Climbing;
                        if (i % 12 == 0) yield return null;
                        if (!pictured && player.Climbing && player.FootPosition.y > 8)
                        {
                            player.viewCamera.transform.localRotation = Quaternion.Euler(20,58,0);
                            Capture(player.viewCamera, "climbing");
                            player.viewCamera.transform.localRotation = Quaternion.identity;
                            pictured = true;
                        }
                    }
                    Check(!respawned && player.Grounded && player.FootPosition.y >= height - .12f, $"Climb to {height} m, feet {player.FootPosition}");
                    if (respawned || !player.Grounded || player.FootPosition.y < height - .12f) break;
                    for (int i = 0; i < 420; i++)
                    {
                        player.Simulate(Vector2.zero, false, .02f);
                        if (i % 24 == 0) yield return null;
                    }
                }
                Check(!respawned && grabbed && player.Grounded && player.FootPosition.y >= 25.8f, "Motor reached the stepped summit");
            }
            finally
            {
                GameEvents.Eliminated -= TrackRespawn;
                player.externallyDriven = externallyDriven;
                player.enabled = enabled;
            }
            if (!pictured)
            {
                // An independently staged grip view is still useful when the continuous route fails.
                player.Teleport(new Vector3(2.04f + player.Capsule.radius + .04f,17,-.52f), Quaternion.LookRotation(Vector3.left));
                player.viewCamera.transform.localRotation = Quaternion.identity;
                player.InputSuspended = false;
                for (int i = 0; i < 20 && !player.Climbing; i++) player.Simulate(Vector2.up,false,.02f,true);
                Check(player.Climbing, "Staged upper-wall grip");
                player.viewCamera.transform.localRotation = Quaternion.Euler(22,62,0);
                Capture(player.viewCamera, "climbing-staged");
            }
            int support = layout.FindIndex(p => p.Course == 1 && Mathf.Abs(p.Position.x - 8.3f) < .01f &&
                Mathf.Abs(p.Position.z - .5f) < .01f);
            if (support < 0) throw new InvalidOperationException("Missing the Blender-designated breakaway seam.");
            var adjacent = bodies[layout.FindIndex(p => p.Course == 6 && p.Position.x > 8f && p.Position.z < -2f)];
            var adjacentPosition = adjacent.position;
            var upper = bodies[support + 1];
            float initialHeight = upper.position.y;
            bodies[support].GetComponent<CastleBlock>().Push(Vector3.right * 20, player.gameObject);
            end = Time.fixedTime + 2;
            bool wentDynamic = false;
            while (Time.fixedTime < end) { wentDynamic |= !upper.isKinematic; yield return null; }
            Check(wentDynamic && upper.position.y < initialHeight - .35f, $"Satellite after support push: drop {initialHeight - upper.position.y:F3} m");
            Check(adjacent.isKinematic && Vector3.Distance(adjacent.position, adjacentPosition) < .03f,
                "Adjacent needle retained its own support after the breakaway");
            int revision = map.Revision;
            session.ResetMap();
            yield return null;
            Check(map.Revision > revision && map.Bodies.Count == layout.Count &&
                Vector3.Distance(map.Bodies[support].position,layout[support].Position) < .1f, "Session reset restores removed support");
            bool eliminated = false;
            void OnEliminated(GameObject who, GameObject source) { if (who == player.gameObject) eliminated = true; }
            GameEvents.Eliminated += OnEliminated;
            try
            {
                player.Place(new Vector3(-2,.08f,-4), Quaternion.identity);
                end = Time.fixedTime + 6;
                while (Time.fixedTime < end && (!eliminated || player.FootPosition.y < 1)) yield return null;
                Check(eliminated && player.FootPosition.y > 1, $"Sand elimination and respawn, feet {player.FootPosition}");
                eliminated = false;
                player.Place(new Vector3(14,map.oceanKillHeight - 1,0), Quaternion.identity);
                end = Time.fixedTime + 4;
                while (Time.fixedTime < end && (!eliminated || player.FootPosition.y < 1)) yield return null;
                Check(eliminated && player.FootPosition.y > 1, $"Ocean elimination and live respawn, feet {player.FootPosition}");
            }
            finally { GameEvents.Eliminated -= OnEliminated; }
        }

        static void Capture(Camera camera, string name)
        {
            var canvases = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.enabled).ToArray();
            foreach (var canvas in canvases) canvas.enabled = false;
            var old = camera.targetTexture;
            var active = RenderTexture.active;
            var target = RenderTexture.GetTemporary(1600,900,24);
            var texture = new Texture2D(1600,900,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0,0,1600,900),0,0);
                texture.Apply();
                string path = ProjectPath.Report("BlockSpires-" + name + ".png");
                File.WriteAllBytes(path, texture.EncodeToPNG());
                Debug.Log("CAPTURE FILE " + Path.GetFullPath(path));
            }
            finally
            {
                foreach (var canvas in canvases) if (canvas) canvas.enabled = true;
                camera.targetTexture = old;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(texture);
            }
        }
    }
}
