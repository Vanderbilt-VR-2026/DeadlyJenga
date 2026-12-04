using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.CandyArt.Editor
{
    // Edit Mode and targeted Play Mode checks for the reported disaster visuals (Q16-Q20).
    // Each check asserts the concrete cause that was fixed. Report: Logs/Validation/DisasterQuestLookChecks.txt.
    // Run with -executeMethod DeadlyJenga.CandyArt.Editor.DisasterQuestLookChecks.RunBatch.
    [InitializeOnLoad]
    public static class DisasterQuestLookChecks
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static string Report => ProjectPath.Report("DisasterQuestLookChecks.txt");
        const string SplashResult = "DJDisasterQuestLook.SplashResult";
        const int Idle = -2;
        const int AwaitingSplash = -1;
        static int failures;

        static DisasterQuestLookChecks()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        sealed class FakeDisaster : IDisasterState
        {
            public DisasterFrame frame;
            public DisasterFrame Capture() => frame;
        }

        public static void RunBatch()
        {
            failures = 0;
            File.WriteAllText(Report, "Disaster Quest look checks (Q16-Q20), Edit Mode checks and Play Mode splash emission.\n");
            var steps = new (string name, System.Action run)[]
            {
                ("Q16 meteor bodies", MeteorBodies), ("Q16 meteor plume", MeteorPlume), ("Q17 tsunami splash", TsunamiSplash),
                ("Q17 rain impacts", RainImpacts), ("Q18 tornado lighting", TornadoLighting), ("Q19 fire build-up", FireBuildUp),
                ("Q20 vampire shade", VampireShade),
            };
            foreach (var step in steps)
            {
                try { step.run(); }
                catch (System.Exception e) { Check(false, step.name + " ran without an exception: " + e); }
            }
            SessionState.SetInt(SplashResult, AwaitingSplash);
            SessionState.SetInt(SplashResult + ".EditFailures", failures);
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            int result = SessionState.GetInt(SplashResult, Idle);
            if (result == Idle) return;

            if (change == PlayModeStateChange.EnteredPlayMode && result == AwaitingSplash)
            {
                EditorApplication.delayCall += RunSplashEmission;
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.EraseInt(SplashResult);
                failures = SessionState.GetInt(SplashResult + ".EditFailures", 0);
                SessionState.EraseInt(SplashResult + ".EditFailures");
                if (result == AwaitingSplash) Check(false, "Play Mode splash emission completed");
                else failures += result;

                Log(failures == 0 ? "RESULT PASS" : "RESULT FAIL (" + failures + " failed)");
                Finish(failures == 0 ? 0 : 1);
            }
        }

        static void RunSplashEmission()
        {
            if (!EditorApplication.isPlaying || SessionState.GetInt(SplashResult, Idle) != AwaitingSplash) return;

            failures = 0;
            try { TsunamiParticles(); }
            catch (System.Exception e) { Check(false, "Play Mode splash emission ran without an exception: " + e); }
            finally
            {
                SessionState.SetInt(SplashResult, failures);
                EditorApplication.ExitPlaymode();
            }
        }

        // Shaders drawn with Graphics.DrawMeshInstanced from runtime materials need a saved instanced material,
        // because Quest builds strip unused instancing variants. The v2 meteor rock had none, so the body vanished.
        static readonly string[] InstancedDisasterShaders =
            { "CandyMeteorRock", "CandyMeteorStone", "CandyMeteorTail", "CandyFireBillboard", "CandyBlockFire", "CandyDisasterSmoke", "CandyStormMist" };

        static void MeteorBodies()
        {
            foreach (var name in InstancedDisasterShaders)
            {
                var shader = Resources.Load<Shader>("CandyScenery/" + name);
                var keep = Resources.Load<Material>("InstancingKeep/" + name + " Instanced");
                Check(shader && keep && keep.shader == shader && keep.enableInstancing,
                    name + " has an instanced keep material, so its instancing variant ships in the Quest build");
            }
            var host = new GameObject("Disaster look check");
            try
            {
                var visuals = host.AddComponent<CandyDisasterVisuals>();
                Invoke(visuals, "LoadRockKit");
                var meshes = Field<Mesh[]>(visuals, "rockKit");
                var material = Field<Material>(visuals, "rockKitMaterial");
                Check(meshes != null && meshes.Length >= 2 && System.Array.TrueForAll(meshes, m => m && m.vertexCount > 0),
                    "Blender v2 rock kit loads " + (meshes?.Length ?? 0) + " body meshes (shower rocks + Planet Killer)");
                Check(material && material.shader && material.shader.isSupported && material.shader.name.Contains("Meteor Rock") && material.enableInstancing,
                    "Meteor body material uses the supported v2 rock shader with instancing on (" + (material ? material.shader.name : "none") + ")");
                Check(material && material.GetTexture("_ColorTex") && material.GetTexture("_GlowTex"), "Meteor body material has its baked crust and glow textures");
                Invoke(visuals, "DestroyRockKit");
            }
            finally { Object.DestroyImmediate(host); }
        }

        static void MeteorPlume()
        {
            var host = new GameObject("Disaster look check");
            try
            {
                var visuals = host.AddComponent<CandyDisasterVisuals>();
                Invoke(visuals, "HasMeteorTail");
                var tail = Field<Material>(visuals, "tailMaterial");
                var atlas = tail ? tail.GetTexture("_TailAtlas") as Texture2D : null;
                Check(tail && tail.renderQueue >= 3000 && tail.GetTag("RenderType", false) == "Transparent",
                    "Meteor plume material is transparent (queue " + (tail ? tail.renderQueue : 0) + ")");
                Check(atlas && atlas.width >= 512 && UnityEngine.Experimental.Rendering.GraphicsFormatUtility.HasAlphaChannel(atlas.graphicsFormat),
                    "Meteor plume plays the baked flipbook with alpha (" + (atlas ? atlas.width + "x" + atlas.height + " " + atlas.graphicsFormat : "missing") + ")");
                Invoke(visuals, "DestroyMeteorTails");
            }
            finally { Object.DestroyImmediate(host); }
        }

        static void TsunamiSplash()
        {
            var host = new GameObject("Tsunami look check");
            try
            {
                var tsunami = host.AddComponent<CandyTsunamiVisuals>();
                Invoke(tsunami, "Build");
                var spray = Field<ParticleSystem>(tsunami, "spray");
                var spindrift = Field<ParticleSystem>(tsunami, "spindrift");
                var material = Field<Material>(tsunami, "sprayMaterial");
                Check(spray && spindrift, "Tsunami splash emitters exist (crest spray and contact spindrift)");
                var shown = spray ? spray.GetComponent<ParticleSystemRenderer>().sharedMaterial : null;
                Check(shown && shown == material && shown.shader.name == "Candy Tropical/Tsunami Spray" && shown.HasProperty("_SoftDepth"),
                    "Splash particles use the spray shader with the camera-depth guard");
                Check(material && material.GetFloat("_SoftDepth") < .5f && !CandyTsunamiVisuals.CameraHasDepth(null),
                    "Without a camera depth texture (Quest) the splash skips its depth fade instead of hiding");
            }
            finally { Object.DestroyImmediate(host); }
        }

        static void TsunamiParticles()
        {
            var host = new GameObject("Tsunami Play Mode emission check");
            try
            {
                var tsunami = host.AddComponent<CandyTsunamiVisuals>();
                Invoke(tsunami, "Build");
                var spray = Field<ParticleSystem>(tsunami, "spray");
                var spindrift = Field<ParticleSystem>(tsunami, "spindrift");
                if (!spray || !spindrift)
                {
                    Check(false, "Play Mode splash has both native particle systems");
                    return;
                }

                typeof(CandyTsunamiVisuals).GetField("wave", Any).SetValue(tsunami, new WaveFrame
                {
                    active = true,
                    direction = Vector3.forward,
                    width = 40f,
                    depth = 12f,
                    height = 8f,
                });
                spray.Play();
                const float interval = .05f;
                Invoke(tsunami, "EmitCrest", interval);
                int sprayCount = spray.particleCount;
                int spindriftCount = spindrift.particleCount;
                Check(sprayCount >= 15 && spindriftCount >= 3,
                    $"Play Mode wave emits crest spray ({sprayCount}) and spindrift ({spindriftCount}) through EmitCrest");
            }
            finally { Object.Destroy(host); }
        }

        static void RainImpacts()
        {
            int light = CandyDisasterVisuals.RainLandingCasts(200, true), heavy = CandyDisasterVisuals.RainLandingCasts(2046, true);
            int desktop = CandyDisasterVisuals.RainLandingCasts(3069, false);
            Check(heavy > light, "Rain impact probes scale with droplet count on Quest (200 drops: " + light + ", 2046 drops: " + heavy + " per frame)");
            Check(heavy >= 12, "Heavy rain on Quest probes at least 4x the old fixed 3 per frame (" + heavy + ")");
            // Each drop lands once per ~2.2 s fall cycle: compare probe rate with that landing rate at 72 fps.
            float coverage = heavy * 72f / (2046 * .45f);
            Check(coverage >= .9f || heavy == 14, "Quest impact rate covers the droplet landing rate (" + coverage.ToString("0.00") + " of it, budget 14)");
            Check(desktop >= 23, "Desktop heavy rain probes " + desktop + " impacts per frame (old fixed 6)");
        }

        static void TornadoLighting()
        {
            var type = typeof(CandyHazardLighting);
            foreach (var removed in new[] { "UpdateStormSky", "ApplyStormSky", "EndStormSky" })
                Check(type.GetMethod(removed, Any) == null, "Tornado storm lighting " + removed + " is gone");
            var host = new GameObject("Lighting check");
            var tornado = new FakeDisaster { frame = new DisasterFrame { kind = "Tornado", values = new float[] { 60, 16, 2, 1, 0, 30 }, remaining = 20 } };
            var sky = RenderSettings.skybox; var ambient = RenderSettings.ambientSkyColor; var equator = RenderSettings.ambientEquatorColor;
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.25f; sun.color = Color.white;
            try
            {
                var lighting = host.AddComponent<CandyHazardLighting>();
                DisasterStates.Active.Add(tornado);
                for (int i = 0; i < 60; i++) Invoke(lighting, "LateUpdate");
                Check(RenderSettings.skybox == sky && RenderSettings.ambientSkyColor == ambient && RenderSettings.ambientEquatorColor == equator
                      && Mathf.Approximately(sun.intensity, 1.25f) && sun.color == Color.white,
                    "An active tornado leaves the sky, ambient light and sun unchanged");
            }
            finally
            {
                DisasterStates.Active.Remove(tornado);
                Object.DestroyImmediate(host); Object.DestroyImmediate(sun.gameObject);
            }
        }

        static void FireBuildUp()
        {
            CandyDisasterVisuals.FireMassGrowth(0, out float startScale, out float startFade);
            CandyDisasterVisuals.FireMassGrowth(CandyDisasterVisuals.FireKindleSeconds, out float kindleScale, out float kindleFade);
            CandyDisasterVisuals.FireMassGrowth(CandyDisasterVisuals.FireBuildSeconds, out float fullScale, out float fullFade);
            Check(startScale <= .35f && startFade <= .3f, "A new fire starts small and faint (size " + startScale.ToString("0.00") + ", strength " + startFade.ToString("0.00") + ")");
            Check(kindleScale > startScale && kindleScale < fullScale && kindleFade > startFade && kindleFade < fullFade,
                "Fire passes a kindling phase before full strength (size " + kindleScale.ToString("0.00") + " at " + CandyDisasterVisuals.FireKindleSeconds + " s)");
            Check(Mathf.Approximately(fullScale, 1) && Mathf.Approximately(fullFade, 1), "Fire reaches the full approved plume after " + CandyDisasterVisuals.FireBuildSeconds + " s");
            bool monotonic = true; float lastScale = 0, lastFade = 0;
            for (float age = 0; age <= 10; age += .25f)
            {
                CandyDisasterVisuals.FireMassGrowth(age, out float s, out float f);
                if (s < lastScale - 1e-4f || f < lastFade - 1e-4f) monotonic = false;
                lastScale = s; lastFade = f;
            }
            Check(monotonic, "Fire build-up never shrinks while it burns");

            var widths = new List<float>(); int mirrored = 0; float minOffset = 1, maxOffset = -1;
            for (int x = 0; x < 8; x++)
                for (int z = 0; z < 8; z++)
                {
                    CandyDisasterVisuals.FireMassVariation(new Vector3Int(x, 0, z), out float width, out float stretch, out bool mirror, out float offset);
                    widths.Add(width * stretch); if (mirror) mirrored++;
                    minOffset = Mathf.Min(minOffset, offset); maxOffset = Mathf.Max(maxOffset, offset);
                }
            widths.Sort();
            Check(widths[widths.Count - 1] - widths[0] >= .3f, "Neighbouring fire areas vary in size (" + widths[0].ToString("0.00") + " to " + widths[widths.Count - 1].ToString("0.00") + ")");
            Check(mirrored >= 13 && mirrored <= 51, "Fire areas are mirrored at random so copies don't repeat (" + mirrored + " of 64)");
            Check(maxOffset - minOffset >= .6f, "Fire areas shift sideways so they overlap and blend");
            var shader = Resources.Load<Shader>("CandyScenery/CandyFireBillboard");
            var source = shader ? File.ReadAllText(AssetDatabase.GetAssetPath(shader)) : "";
            Check(source.Contains("i.growth") && source.Contains("_Fps*speed"), "Fire billboard shader fades by each area's build-up and plays each at its own speed");
        }

        static void VampireShade()
        {
            float Luma(Color c) => c.r * .2126f + c.g * .7152f + c.b * .0722f;
            var baseSky = new Color(.55f, .62f, .75f); var baseEquator = new Color(.45f, .5f, .55f); var baseGround = new Color(.3f, .28f, .25f);
            const float baseSun = 1.2f;
            CandyHazardLighting.VampireLook(0, baseSky, baseEquator, baseGround, baseSun, out var shadeSky, out var shadeEquator, out var shadeGround, out float shadeSun);
            CandyHazardLighting.VampireLook(1, baseSky, baseEquator, baseGround, baseSun, out var sunSky, out _, out _, out float fullSun);
            Check(Luma(shadeSky) <= Luma(CandyHazardLighting.OutageAmbientSky) && Luma(shadeEquator) <= Luma(CandyHazardLighting.OutageAmbientEquator)
                  && Luma(shadeGround) <= Luma(CandyHazardLighting.OutageAmbientGround),
                "Vampire shade ambient is at least as dark as Power Outage (" + Luma(shadeSky).ToString("0.000") + " vs " + Luma(CandyHazardLighting.OutageAmbientSky).ToString("0.000") + ")");
            Check(shadeSun >= baseSun * 1.5f, "Sunlit surfaces burn brighter than normal while the player hides in shade (sun " + shadeSun.ToString("0.00") + ")");
            Check(fullSun >= baseSun * 2f && Luma(sunSky) > Luma(baseSky), "Standing in the sun turns everything bright and washed out (sun " + fullSun.ToString("0.00") + ")");
            Check(typeof(CandyHazardLighting).GetMethod("ReadableVampireAmbient", Any) == null, "The old ambient floor that lifted vampire shade is gone");
            // The cause on Quest: the mobile renderer has no post-processing, so the vampire view grade never showed.
            var mobileRenderer = AssetDatabase.LoadAssetAtPath<ScriptableObject>(ProjectPath.Find("Mobile_Renderer.asset"));
            var post = mobileRenderer ? new SerializedObject(mobileRenderer).FindProperty("postProcessData") : null;
            Log("INFO Quest renderer post-processing data: " + (post == null ? "unknown" : post.objectReferenceValue ? "present" : "none (vampire must not rely on post)"));
        }

        static void Invoke(object target, string method, params object[] arguments) =>
            target.GetType().GetMethod(method, Any).Invoke(target, arguments);

        static T Field<T>(object target, string name) where T : class =>
            target.GetType().GetField(name, Any)?.GetValue(target) as T;

        static void Check(bool passed, string label)
        {
            if (!passed) failures++;
            Log((passed ? "PASS " : "FAIL ") + label);
        }

        static void Log(string line)
        {
            File.AppendAllText(Report, line + "\n");
            Debug.Log("[DisasterQuestLookChecks] " + line);
        }

        static void Finish(int code)
        {
            if (SessionState.GetString("DJWarm.id", "") != "")
            {
                Directory.CreateDirectory("Logs/Warm");
                File.WriteAllText("Logs/Warm/exit.txt", code.ToString());
                return;
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
