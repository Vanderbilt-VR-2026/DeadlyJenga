using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    public sealed class MenuStudioControlType
    {
        public readonly string kind;
        public readonly bool interactive;
        public readonly Action<MenuStudioControl, RectTransform, Text> decorate;
        public MenuStudioControlType(string kind, bool interactive, Action<MenuStudioControl, RectTransform, Text> decorate = null)
        { this.kind = kind; this.interactive = interactive; this.decorate = decorate; }
    }

    public static class MenuStudioControlRegistry
    {
        static readonly Dictionary<string, MenuStudioControlType> types = new Dictionary<string, MenuStudioControlType>(StringComparer.Ordinal)
        {
            { "action-button", new MenuStudioControlType("action-button", true) },
            { "selection-summary", new MenuStudioControlType("selection-summary", false) }
        };
        public static void Register(MenuStudioControlType type)
        {
            if (type == null || string.IsNullOrWhiteSpace(type.kind)) throw new ArgumentException("A control kind is required.");
            if (types.ContainsKey(type.kind)) throw new InvalidOperationException("Control kind is already registered: " + type.kind);
            types.Add(type.kind, type);
        }
        public static bool TryGet(string kind, out MenuStudioControlType type)
        { type = null; return kind != null && types.TryGetValue(kind, out type); }
        public static bool Unregister(MenuStudioControlType type)
        {
            if (type == null || type.kind == "action-button" || type.kind == "selection-summary") return false;
            return types.TryGetValue(type.kind, out var current) && ReferenceEquals(current, type) && types.Remove(type.kind);
        }
    }

    public static class MenuStudioRenderer
    {
        internal static Text AddDetailsHeading(Transform parent, Font font)
        {
            var heading = new GameObject("Details heading", typeof(RectTransform), typeof(Text));
            heading.transform.SetParent(parent, false);
            var label = heading.GetComponent<Text>();
            var bounds = MenuStudioDefinition.DetailsHeadingBounds;
            label.rectTransform.anchoredPosition = bounds.center;
            label.rectTransform.sizeDelta = bounds.size;
            label.text = "MAP DETAILS";
            label.font = font;
            label.fontSize = 40;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 20;
            label.resizeTextMaxSize = 40;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.color = new Color(.25f, .96f, .76f);
            label.raycastTarget = false;
            return label;
        }

        public static void ApplyLayout(RectTransform rect, BoxCollider collider, Text label, MenuStudioControl control)
        {
            rect.anchoredPosition3D = new Vector3(control.position.x, control.position.y, 0);
            rect.sizeDelta = control.size;
            if (collider) { collider.size = new Vector3(control.size.x, control.size.y, 8); collider.center = Vector3.zero; collider.isTrigger = true; }
            if (!label) return;
            label.rectTransform.anchoredPosition = Vector2.zero;
            label.rectTransform.sizeDelta = control.size - new Vector2(32, 12);
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 16; label.resizeTextMaxSize = control.size.y >= 90 ? 30 : 24;
            label.fontSize = label.resizeTextMaxSize; label.alignment = TextAnchor.MiddleCenter;
        }

        public static MenuStudioAppearance Attach(RectTransform rect, Text label, MenuStudioControl control)
        {
            var appearance = rect.GetComponent<MenuStudioAppearance>();
            if (!appearance) appearance = rect.gameObject.AddComponent<MenuStudioAppearance>();
            appearance.Initialize(control, label);
            return appearance;
        }
    }

    public static class MenuStudioPreview
    {
        public static GameObject Build(MenuStudioDefinition document, Transform parent, string parentId = "map-actions")
        {
            var root = new GameObject("Menu Studio isolated preview - sample data", typeof(RectTransform));
            root.transform.SetParent(parent, false); ((RectTransform)root.transform).sizeDelta = new Vector2(1800, 840);
            if (!document || document.Validate().Count != 0) return root;
            if (parentId == "map-actions")
            {
                AddPreviewControl(root.transform, new MenuStudioControl { id = "retained-map-preview", title = "MAP PREVIEW\nSample context - real map remains in Lobby", position = new Vector2(420, -10), size = new Vector2(940, 630) });
                AddPreviewControl(root.transform, new MenuStudioControl { id = "retained-deselect", title = "DESELECT", position = new Vector2(-520, -315), size = new Vector2(240, 84) });
                AddPreviewControl(root.transform, new MenuStudioControl { id = "retained-cancel", title = "CANCEL", position = new Vector2(-265, -315), size = new Vector2(240, 84) });
            }
            else if (parentId == "details-actions")
            {
                MenuStudioRenderer.AddDetailsHeading(root.transform, PreviewFont());
                AddPreviewControl(root.transform, new MenuStudioControl { id = "required-return", title = "BACK TO MAPS", position = new Vector2(0, -315), size = new Vector2(420, 90) });
            }
            foreach (var control in document.controls.OrderBy(control => control.order))
            {
                if (control.parentId != parentId) continue;
                AddPreviewControl(root.transform, control);
            }
            return root;
        }
        static void AddPreviewControl(Transform parent, MenuStudioControl control)
        {
            var go = new GameObject(control.id, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent, false);
            var face = go.GetComponent<Image>(); face.sprite = DeadlyJenga.CastlePrototype.CandyHudVisuals.Pill; face.type = Image.Type.Sliced; face.raycastTarget = false;
            var textGo = new GameObject("Title", typeof(RectTransform), typeof(Text)); textGo.transform.SetParent(go.transform, false);
            var label = textGo.GetComponent<Text>(); label.font = PreviewFont(); label.raycastTarget = false;
            label.text = control.bindingKey == "studio.summary" ? control.title + " - SAMPLE MAP" : control.title;
            MenuStudioRenderer.ApplyLayout((RectTransform)go.transform, null, label, control);
            MenuStudioRenderer.Attach((RectTransform)go.transform, label, control);
        }

        static Font PreviewFont() => Resources.Load<Font>("Fonts/Fredoka-Bold") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        public static void ApplyState(GameObject root, string state)
        {
            if (!root) return;
            foreach (var appearance in root.GetComponentsInChildren<MenuStudioAppearance>(true))
                appearance.ApplyState(state == "hover", state == "pressed", state != "disabled");
        }
    }
}
