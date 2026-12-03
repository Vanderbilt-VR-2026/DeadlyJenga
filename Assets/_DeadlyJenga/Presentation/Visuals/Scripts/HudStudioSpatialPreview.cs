using System;
using DeadlyJenga.Presentation;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public static class HudStudioSpatialPreview
    {
        public static Action<float> Create(string id, RectTransform parent, string scenario, Camera previewCamera)
        {
            if (!parent || !previewCamera || (id != "objective-waypoints" && id != "mystery-body-guide"))
                return null;

            var surface = parent.GetComponentInParent<Canvas>();
            if (!surface) return null;
            if (!parent.GetComponent<Canvas>())
            {
                var canvas = parent.gameObject.AddComponent<Canvas>();
                canvas.renderMode = surface.renderMode;
                canvas.worldCamera = previewCamera;
            }

            return id == "objective-waypoints"
                ? CreateWaypoints(parent, scenario, previewCamera)
                : CreateBodyGuide(parent, scenario, previewCamera);
        }

        static Action<float> CreateWaypoints(RectTransform parent, string scenario, Camera camera)
        {
            var layer = new CandyWaypointLayer(parent);
            return elapsed =>
            {
                layer.Begin(false);
                float x = scenario == "off-screen" ? 1.24f : Mathf.Lerp(.45f, .66f, Mathf.Clamp01(elapsed / 2));
                var target = scenario == "behind"
                    ? camera.transform.TransformPoint(new Vector3(-3, 0, -6))
                    : camera.ViewportToWorldPoint(new Vector3(x, .52f, 12));
                layer.Show(camera, target, "CANDY FLAG", CandyHudVisuals.Lavender);
                if (scenario == "crowded")
                    layer.Show(camera, target + camera.transform.right * .18f, "RETURN TO BASE", CandyHudVisuals.Mint);
                layer.End();
            };
        }

        static Action<float> CreateBodyGuide(RectTransform parent, string scenario, Camera camera)
        {
            var guide = new CandyMysteryBodyGuide(parent);
            var kind = scenario == "revive" ? CandyMysteryBodyGuide.Kind.Revive :
                scenario == "sheriff" ? CandyMysteryBodyGuide.Kind.Sheriff : CandyMysteryBodyGuide.Kind.Evidence;
            string label = kind == CandyMysteryBodyGuide.Kind.Revive ? "REVIVE BERRY" :
                kind == CandyMysteryBodyGuide.Kind.Sheriff ? "SHERIFF SIGNAL" : "BODY SIGNAL";
            return elapsed =>
            {
                bool offScreen = scenario == "off-screen";
                bool reachable = scenario == "revive" || scenario == "report-delay";
                float x = offScreen ? 1.18f : .52f;
                float depth = reachable ? 1.8f : 4.8f;
                var target = scenario == "behind"
                    ? camera.transform.TransformPoint(new Vector3(0, 0, -depth))
                    : camera.ViewportToWorldPoint(new Vector3(x, .53f, depth));
                bool visible = scenario != "blocked";
                float reportDelay = scenario == "report-delay" ? Mathf.Max(0, 3 - elapsed) : 0;
                guide.Show(camera, target, "preview-body", label, kind, 2f, reachable, visible, false, reportDelay, elapsed);
            };
        }
    }
}
