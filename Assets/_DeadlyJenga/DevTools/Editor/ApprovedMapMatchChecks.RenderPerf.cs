using System;
using System.Collections;
using System.IO;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class ApprovedMapMatchChecks
    {
        public static void RunRenderedMixedExtinction() => Start("fossil-basin::mixed-render");
        public static void RunRenderedMixedCastle() => Start("mode-walled-castle::mixed-render");
        public static void RunRenderedMixedRagnarok() => Start("mode-twin-caldera::mixed-render");

        static IEnumerator MeasureRenderedMixedDisasterPerf(CastlePlaySession session, string mapId)
        {
            var camera = session.ActiveCamera;
            if (!Check(camera && camera.isActiveAndEnabled && !camera.stereoEnabled &&
                       SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null,
                       "a live mono game camera and graphics device are available")) yield break;

            using var target = new MixedRenderTarget(camera, Services.World.PlayableBounds);
            using var draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            float deadline = Time.realtimeSinceStartup + 20;
            int fullSceneFrames = 0;
            int previousCompletedFrame = -1;
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                if (target.CompletedFrame == previousCompletedFrame) continue;
                previousCompletedFrame = target.CompletedFrame;
                if (draws.Valid && triangles.Valid && draws.LastValue >= 30 && triangles.LastValue >= 10000)
                    fullSceneFrames++;
                if (target.CompletedCount >= 24 && fullSceneFrames >= 12) break;
            }

            Note($"RENDER {mapId} desktop offscreen {target.Description} batch={Application.isBatchMode} " +
                 $"completed={target.CompletedCount} fullSceneFrames={fullSceneFrames} " +
                 $"globalDraws={(draws.Valid ? draws.LastValue.ToString() : "unavailable")} " +
                 $"globalTriangles={(triangles.Valid ? triangles.LastValue.ToString() : "unavailable")}");
            if (!Check(target.CompletedCount >= 24 && fullSceneFrames >= 12,
                       "active game camera rendered a warmed full scene with usable render counters")) yield break;

            target.SaveOverview(mapId);
            // Readback synchronizes the GPU. Leave it outside the measured windows.
            for (int i = 0; i < 8; i++) yield return null;
            int cameraFramesBefore = target.CompletedCount;
            int engineFrameBefore = Time.frameCount;
            float start = Time.realtimeSinceStartup;
            yield return MeasureMixedDisasterPerf(session, mapId, MapDisasterTier.Low);
            int cameraFrames = target.CompletedCount - cameraFramesBefore;
            int engineFrames = Time.frameCount - engineFrameBefore;
            Note($"RENDER {mapId} samplingSeconds={Time.realtimeSinceStartup - start:F2} " +
                 $"cameraFrames={cameraFrames}/{engineFrames} " +
                 "render-thread instrumentation is CPU time; GPU timing requires supported capture");
            Check(cameraFrames >= Mathf.Max(24, Mathf.CeilToInt(engineFrames * .9f)) &&
                  target.CompletedFrame >= Time.frameCount - 3,
                  "the game camera continued rendering through the mixed-hazard measurement");
        }

        sealed class MixedRenderTarget : IDisposable
        {
            const int Width = 1280;
            const int Height = 720;
            readonly Camera camera;
            readonly RenderTexture target;
            readonly RenderTexture priorTarget;
            readonly Pose original;
            readonly Pose overview;

            public int CompletedFrame { get; private set; } = -1;
            public int CompletedCount { get; private set; }
            public string Description => $"{Width}x{Height} {target.graphicsFormat} MSAA={target.antiAliasing} " +
                $"quality={QualitySettings.GetQualityLevel()} renderPipeline={GraphicsSettings.currentRenderPipeline?.name} " +
                $"device={SystemInfo.graphicsDeviceType} gpu={SystemInfo.graphicsDeviceName} " +
                $"camera={camera.name} fov={camera.fieldOfView:F2} pose={overview.position:F2}/{overview.rotation.eulerAngles:F2}";

            public MixedRenderTarget(Camera camera, Bounds bounds)
            {
                this.camera = camera;
                priorTarget = camera.targetTexture;
                original = new Pose(camera.transform.position, camera.transform.rotation);
                float span = Mathf.Max(16f, bounds.size.x, bounds.size.z);
                Vector3 offset = new Vector3(.52f, .55f, -.9f) * span;
                overview = new Pose(bounds.center + offset, Quaternion.LookRotation(-offset));
                target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32)
                {
                    name = "Mixed disaster desktop overview"
                };
                if (!target.Create())
                {
                    Object.Destroy(target);
                    throw new InvalidOperationException("The mixed-disaster render target could not be created.");
                }
                camera.targetTexture = target;
                ApplyPose();
                RenderPipelineManager.beginCameraRendering += Begin;
                RenderPipelineManager.endCameraRendering += End;
            }

            void ApplyPose() => camera.transform.SetPositionAndRotation(overview.position, overview.rotation);

            void Begin(ScriptableRenderContext context, Camera rendered)
            {
                if (rendered == camera && rendered.targetTexture == target) ApplyPose();
            }

            void End(ScriptableRenderContext context, Camera rendered)
            {
                if (rendered != camera || rendered.targetTexture != target || CompletedFrame == Time.frameCount) return;
                CompletedFrame = Time.frameCount;
                CompletedCount++;
            }

            public void SaveOverview(string mapId)
            {
                var saved = RenderTexture.active;
                var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                try
                {
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                    image.Apply();
                    File.WriteAllBytes(ProjectPath.Report($"RenderedMixed-{mapId}-overview.png"), image.EncodeToPNG());
                }
                finally
                {
                    RenderTexture.active = saved;
                    Object.Destroy(image);
                }
            }

            public void Dispose()
            {
                RenderPipelineManager.beginCameraRendering -= Begin;
                RenderPipelineManager.endCameraRendering -= End;
                if (camera)
                {
                    camera.targetTexture = priorTarget;
                    camera.transform.SetPositionAndRotation(original.position, original.rotation);
                }
                target.Release();
                Object.Destroy(target);
            }
        }
    }
}
