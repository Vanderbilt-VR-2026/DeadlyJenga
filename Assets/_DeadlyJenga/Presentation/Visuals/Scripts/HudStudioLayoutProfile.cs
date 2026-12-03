using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    [CreateAssetMenu(menuName = "Deadly Jenga/HUD Studio Layout")]
    public sealed class HudStudioLayoutProfile : ScriptableObject
    {
        [Serializable]
        public sealed class Placement
        {
            public string id;
            public Vector2 offset;
            public float scale = 1;
        }

        [Serializable]
        public sealed class WarningArtwork
        {
            public string variant;
            public string title;
            public Texture2D image;
        }

        public const string Resource = "HUDStudio/HudLayout";
        public bool enabledInGame;
        public List<Placement> placements = new List<Placement>();

        public List<WarningArtwork> warnings = new List<WarningArtwork>();

        public WarningArtwork FindWarning(string variant) =>
            warnings?.Find(item => item != null && item.variant == variant);

        public Placement Find(string id) => placements?.Find(item => item != null && item.id == id);

        public string ValidationError()
        {
            if (placements == null || warnings == null) return "Layout data is missing.";
            var seen = new HashSet<string>();
            foreach (var item in placements)
            {
                if (item == null || !IsMovable(item.id) || !seen.Add(item.id))
                    return "Each placement needs a unique, supported HUD element.";
                if (!IsValidPlacement(item))
                    return item.id + ": use horizontal offsets from -1280 to 1280, vertical offsets from -800 to 800, and scale from 0.5 to 1.5.";
                if (enabledInGame && GamePlacementError(item) is string placementError)
                    return placementError;
            }
            if (enabledInGame && PlacedBounds("active-disasters", Find("active-disasters"))
                .Overlaps(PlacedBounds("disaster-warning", Find("disaster-warning"))))
                return "Separate Active Disasters and Disaster Warning before applying to Game.";
            seen.Clear();
            foreach (var warning in warnings)
            {
                if (warning == null || string.IsNullOrWhiteSpace(warning.variant) || !seen.Add(warning.variant))
                    return "Each warning design needs a unique variant.";
                if (warning.title != null && (warning.title.Length > 39 ||
                    warning.title.Contains("\r") || warning.title.Contains("\n")))
                    return "Use a warning title of up to 39 characters on one line.";
            }
            return null;
        }

        public static bool IsMovable(string id) => id is "active-disasters" or "disaster-warning" or
            "weapon" or "kill-feed" or "equipment-receipt";

        public static bool IsValidPlacement(Placement item) => item != null && IsMovable(item.id) &&
            Finite(item.offset.x) && Finite(item.offset.y) &&
            Mathf.Abs(item.offset.x) <= 1280 && Mathf.Abs(item.offset.y) <= 800 &&
            Finite(item.scale) && item.scale >= .5f && item.scale <= 1.5f;

        public static string GamePlacementError(Placement item)
        {
            if (!IsValidPlacement(item)) return "Use a valid offset and scale.";
            if (item.offset == Vector2.zero && item.scale == 1) return null;

            var bounds = PlacedBounds(item.id, item);
            var half = CandyHudLayout.ReferenceSize * .5f;
            if (bounds.xMin < -half.x || bounds.yMin < -half.y || bounds.xMax > half.x || bounds.yMax > half.y)
                return "Move " + item.id + " inside the HUD frame before applying to Game.";
            if (bounds.Overlaps(CandyMatchHud.RoundStatusBounds))
                return "Move " + item.id + " away from the round clock before applying to Game.";
            return null;
        }

        static Rect PlacedBounds(string id, Placement item)
        {
            // Include optional content such as weapon hints and all elimination rows.
            Rect footprint = id switch
            {
                "active-disasters" => Rect.MinMaxRect(227, -43, 537, 127),
                "disaster-warning" => Rect.MinMaxRect(-240, 139, 240, 287),
                "weapon" => Rect.MinMaxRect(42, -302, 588, -121),
                "kill-feed" => CandyEliminationFeed.LayoutBounds,
                _ => Rect.MinMaxRect(-265, -110, 265, -68)
            };
            var offset = item?.offset ?? Vector2.zero;
            float scale = item?.scale ?? 1;
            var min = offset + footprint.min * scale;
            var max = offset + footprint.max * scale;
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        public static bool FitsGameFrame(Placement item) => GamePlacementError(item) == null;

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    public static class HudStudioLayout
    {
        static HudStudioLayoutProfile active;
        static bool loaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            loaded = false;
            if (active) UnityEngine.Object.Destroy(active);
            active = null;
        }

        internal static HudStudioLayoutProfile ActiveProfile()
        {
            if (!loaded)
            {
                loaded = true;
                var candidate = Resources.Load<HudStudioLayoutProfile>(HudStudioLayoutProfile.Resource);
                if (candidate && candidate.enabledInGame && candidate.ValidationError() == null)
                    active = UnityEngine.Object.Instantiate(candidate);
            }
            return active;
        }

        public static RectTransform LiveContainer(RectTransform parent, string id)
        {
            var profile = ActiveProfile();
            var placement = profile ? profile.Find(id) : null;
            if (placement == null || (placement.offset == Vector2.zero && placement.scale == 1)) return parent;
            var group = Container(parent, id);
            Apply(group, placement.offset, placement.scale);
            return group;
        }

        public static RectTransform Container(RectTransform parent, string id)
        {
            var group = new GameObject("HUD layout – " + id, typeof(RectTransform)).GetComponent<RectTransform>();
            group.SetParent(parent, false);
            group.anchorMin = Vector2.zero;
            group.anchorMax = Vector2.one;
            group.offsetMin = group.offsetMax = Vector2.zero;
            return group;
        }

        public static void Apply(RectTransform group, Vector2 offset, float scale)
        {
            group.anchoredPosition = offset;
            group.localScale = new Vector3(scale, scale, 1);
        }
    }
}
