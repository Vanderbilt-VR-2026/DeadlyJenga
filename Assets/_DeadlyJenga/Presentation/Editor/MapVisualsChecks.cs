using System;
using System.IO;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DeadlyJenga.Presentation.Editor
{
    // Q32 + Q34 checks in a scratch scene (no map load).
    // Q32: the panorama sky picks its mip from wrap-free derivatives and the Extinction sky keeps detail on Quest.
    // Q34: Pileup crates keep the authored crate through the close band, and Cargo crates keep their design when far.
    // Report: Logs/Validation/MapVisualsChecks.txt. Run with -executeMethod ...MapVisualsChecks.Run
    [InitializeOnLoad]
    public static class MapVisualsChecks
    {
        const string Key = "MapVisualsChecks";
        static string Report => Path.GetFullPath("Logs/Validation/MapVisualsChecks.txt");
        static double runAt;

        static MapVisualsChecks() { EditorApplication.playModeStateChanged += PlayStateChanged; }

        public static void Run()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            File.WriteAllText(Report, "Map visuals checks (Q32, Q34)\n");
            SessionState.SetInt(Key + "Failed", 0);
            SessionState.SetInt(Key + "Passed", 0);
            SessionState.SetInt(Key + "Errors", 0);
            try { SkyChecks(); }
            catch (Exception e) { Fail("Sky checks threw " + e); }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SessionState.SetBool(Key, true);
            EditorApplication.LockReloadAssemblies();
            EditorApplication.EnterPlaymode();
        }

        static void SkyChecks()
        {
            var shader = Shader.Find("DeadlyJenga/Carnival Panorama");
            Require(shader && shader.isSupported && !ShaderUtil.ShaderHasError(shader), "Carnival Panorama sky shader compiles and is supported");
            string source = shader ? File.ReadAllText(AssetDatabase.GetAssetPath(shader)) : "";
            Require(source.Contains("SAMPLE_TEXTURE2D_GRAD") && source.Contains("round(gx.x)") && !source.Contains("SAMPLE_TEXTURE2D(_MainTex"),
                "Every panorama sample uses wrap-free gradients (no seam line at the longitude wrap)");

            var path = ProjectPath.Find("Jurassic Islands Sunset.png");
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var android = importer.GetPlatformTextureSettings("Android");
            Require(android.overridden && android.format == TextureImporterFormat.ASTC_4x4,
                $"Extinction sky uses ASTC 4x4 on Quest (overridden={android.overridden}, format={android.format})");
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Require(texture && texture.anisoLevel >= 4 && texture.wrapModeU == TextureWrapMode.Repeat && texture.mipmapCount > 1,
                $"Extinction sky filtering: {texture?.width}x{texture?.height}, aniso={texture?.anisoLevel}, wrapU={texture?.wrapModeU}, mips={texture?.mipmapCount}");
            Require(texture && texture.width >= 4096 && importer.maxTextureSize >= 4096 && android.maxTextureSize >= 4096,
                $"Extinction sky is at least 4096 wide: imported={texture?.width}, default max={importer.maxTextureSize}, Android max={android.maxTextureSize}");
            var sky = AssetDatabase.LoadAssetAtPath<Material>(ProjectPath.Find("Painted desert dusk.mat"));
            Require(sky && sky.shader == shader && sky.mainTexture == texture, "Extinction sky material uses the panorama shader and the restored painting");
        }

        static void PlayStateChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Key, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                Application.logMessageReceived -= OnLog;
                Application.logMessageReceived += OnLog;
                runAt = EditorApplication.timeSinceStartup + .5;
                EditorApplication.update += CrateChecks;
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.SetBool(Key, false);
                Application.logMessageReceived -= OnLog;
                EditorApplication.UnlockReloadAssemblies();
                Finish();
            }
        }

        static void OnLog(string message, string trace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            SessionState.SetInt(Key + "Errors", SessionState.GetInt(Key + "Errors", 0) + 1);
            Line($"ERROR {message}\n{trace}");
        }

        static void CrateChecks()
        {
            if (EditorApplication.timeSinceStartup < runAt) return;
            EditorApplication.update -= CrateChecks;
            try
            {
                var camera = new GameObject("Check camera").AddComponent<Camera>();
                camera.tag = "MainCamera";
                camera.fieldOfView = 60;
                camera.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                // Crates read the scene name, so build them inside a scene called "Game".
                var game = SceneManager.CreateScene("Game");
                var holder = new GameObject("Crates");
                holder.SetActive(false);
                SceneManager.MoveGameObjectToScene(holder, game);
                MatchChoices.MapId = "castle";
                var pileupPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPath.Find("Block Spires Crate Visual.prefab"));
                var cargoPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectPath.Find("Candy Crate Visual.prefab"));
                var pileup = Object.Instantiate(pileupPrefab, holder.transform).GetComponent<CandyArt.CandyCrateVisual>();
                var cargo = Object.Instantiate(cargoPrefab, holder.transform).GetComponent<CandyArt.CandyCrateVisual>();
                var authored = (Mesh)new SerializedObject(pileupPrefab.GetComponent<CandyArt.CandyCrateVisual>()).FindProperty("authoredNearMesh").objectReferenceValue;
                var cargoMesh = Resources.Load<GameObject>("MarinaCargoBlock")?.GetComponentInChildren<MeshFilter>()?.sharedMesh;
                Require(authored && cargoMesh, $"Reference meshes found (Pileup authored={authored?.name}, Cargo={cargoMesh?.name})");

                Mesh At(CandyArt.CandyCrateVisual crate, float metres)
                {
                    crate.transform.position = new Vector3(0, 0, metres);
                    crate.Refresh();
                    return crate.GetComponent<MeshFilter>().sharedMesh;
                }
                pileup.transform.position = new Vector3(0, 0, 400);
                cargo.transform.position = new Vector3(5, 0, 400);
                holder.SetActive(true);

                Require(At(pileup, 5) == authored, "Pileup crate at 5 m shows the authored crate");
                Require(At(pileup, 20) == authored, "Pileup crate at 20 m shows the authored crate (was procedural beyond 8 m)");
                var mid = At(pileup, 60);
                Require(mid && mid != authored, $"Pileup crate at 60 m uses the cheap distant mesh ({mid?.name})");
                Require(At(pileup, 20) == authored, "Pileup crate returns to the authored crate when the player comes back");
                Require(At(cargo, 20) == cargoMesh, "Cargo crate at 20 m shows the Marina crate design");
                Require(At(cargo, 60) == cargoMesh, "Cargo crate at 60 m shows the Marina crate design");
                Require(At(cargo, 150) == cargoMesh, "Cargo crate at 150 m keeps the Marina crate design (was a plain procedural box)");
                Pass($"Mesh sizes: authored={authored.triangles.Length / 3} tris, Pileup distant={mid.triangles.Length / 3} tris, Cargo={cargoMesh.triangles.Length / 3} tris");
            }
            catch (Exception e) { Fail("Crate checks threw " + e); }
            EditorApplication.ExitPlaymode();
        }

        static void Finish()
        {
            int failed = SessionState.GetInt(Key + "Failed", 0), errors = SessionState.GetInt(Key + "Errors", 0);
            int passed = SessionState.GetInt(Key + "Passed", 0);
            int code = failed == 0 && errors == 0 && passed > 0 ? 0 : 1;
            Line($"COMPLETE passed={passed} failed={failed} runtimeErrors={errors} exit={code}");
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
                return;
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Require(bool ok, string what) { if (ok) Pass(what); else Fail(what); }
        static void Pass(string what) { SessionState.SetInt(Key + "Passed", SessionState.GetInt(Key + "Passed", 0) + 1); Line("PASS " + what); }
        static void Fail(string what) { SessionState.SetInt(Key + "Failed", SessionState.GetInt(Key + "Failed", 0) + 1); Line("FAIL " + what); }
        static void Line(string text) => File.AppendAllText(Report, text + "\n");
    }
}
