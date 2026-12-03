using System;
using System.Text;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public static class HudStudioMatchPreview
    {
        static (string label, string map) WarningSample(string scenario) =>
            scenario == "power-outage" ? ("Power Outage", "") :
            scenario == "lava" ? ("Tsunami", "twin-caldera") : ("Tsunami", "");

        public static string WarningVariant(string scenario)
        {
            var (label, map) = WarningSample(scenario);
            return CandyDisasterWarningCard.ImageKey(label, map);
        }

        public static string WarningDefaultTitle(string scenario)
        {
            var (label, map) = WarningSample(scenario);
            return CandyDisasterWarningCard.DisplayName(label, map);
        }

        public static Texture2D WarningDefaultImage(string scenario) =>
            CandyDisasterWarningCard.GetImageForKey(WarningVariant(scenario));

        public static Action<float> Create(string id, RectTransform parent, string scenario, HudStudioLayoutProfile profile)
        {
            switch (id)
            {
                case "active-disasters":
                    var list = CandyMatchHud.BuildActiveDisasters(parent);
                    var copy = new StringBuilder();
                    var labels = scenario switch
                    {
                        "single" => new[] { "Fire" },
                        "together" => new[] { "Fire", "Power Outage" },
                        _ => new[] { "Fire", "Power Outage", "Tsunami" }
                    };
                    return _ => CandyMatchHud.ShowActiveDisasters(list, labels, copy, "");
                case "disaster-warning":
                    var warning = new CandyDisasterWarningCard(parent, profile);
                    var (label, mapId) = WarningSample(scenario);
                    return elapsed =>
                    {
                        if (elapsed >= 8) warning.Hide();
                        else warning.ShowVisual(label, 8 - elapsed, mapId);
                    };
                case "kill-feed":
                    return CreateFeed(parent, scenario);
                default:
                    return null;
            }
        }

        static Action<float> CreateFeed(RectTransform parent, string scenario)
        {
            const string local = "preview-local";
            var feed = new CandyEliminationFeed(parent, null);
            var player = new MatchPlayerFrame { id = local, name = "Sprout", color = CandyHudVisuals.Mint };
            var victim = new MatchPlayerFrame { id = "preview-victim", name = "Berry", color = CandyHudVisuals.Lavender };
            var hazardVictim = new MatchPlayerFrame { id = "preview-hazard", name = "Peach", color = CandyHudVisuals.Peach };
            if (scenario == "environment") feed.AddNotice(player, null, 0);
            else feed.AddNotice(victim, player, 0);
            bool showSecond = scenario == "stacked";
            return elapsed =>
            {
                if (showSecond && elapsed >= 1)
                {
                    feed.AddNotice(hazardVictim, null, 1);
                    showSecond = false;
                }
                feed.ShowPreview(local, elapsed);
            };
        }
    }
}
