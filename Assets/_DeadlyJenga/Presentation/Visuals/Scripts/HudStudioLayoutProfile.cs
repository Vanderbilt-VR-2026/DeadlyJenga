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

        public const string Resource = "HUDStudio/HudLayout";
        public bool enabledInGame;
        public List<Placement> placements = new List<Placement>();

        public Placement Find(string id) => placements?.Find(item => item != null && item.id == id);

        public string ValidationError()
        {
            if (placements == null) return "Placements are missing.";
            var seen = new HashSet<string>();
            foreach (var item in placements)
            {
                if (item == null || string.IsNullOrEmpty(item.id) || !seen.Add(item.id))
                    return "Each placement needs a unique element ID.";
                if (!Finite(item.offset.x) || !Finite(item.offset.y) ||
                    Mathf.Abs(item.offset.x) > 640 || Mathf.Abs(item.offset.y) > 400 ||
                    !Finite(item.scale) || item.scale < .5f || item.scale > 1.5f)
                    return item.id + ": use offsets within ±640 × ±400 and a scale from 0.5 to 1.5.";
            }
            return null;
        }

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
            active = null;
        }

        public static RectTransform LiveContainer(RectTransform parent, string id)
        {
            if (!loaded)
            {
                loaded = true;
                var candidate = Resources.Load<HudStudioLayoutProfile>(HudStudioLayoutProfile.Resource);
                if (candidate && candidate.enabledInGame && candidate.ValidationError() == null)
                    active = candidate;
            }
            var placement = active ? active.Find(id) : null;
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
