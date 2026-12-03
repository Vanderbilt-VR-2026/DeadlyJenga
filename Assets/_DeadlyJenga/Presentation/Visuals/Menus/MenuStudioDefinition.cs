using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    [Serializable]
    public sealed class MenuStudioControl
    {
        public string id = "";
        public string parentId = "map-actions";
        public string kind = "action-button";
        public string bindingKey = "studio.details.open";
        public string title = "Details";
        public Vector2 position;
        public Vector2 size = new Vector2(240, 84);
        public int order;
        public Color normal = new Color(.28f, .20f, .39f);
        public Color hover = new Color(.50f, 1f, .77f);
        public Color pressed = new Color(.90f, 1f, .94f);
        public Color disabled = new Color(.17f, .14f, .23f);
        public Texture2D picture;
        public string feedbackProfileId = "production";
    }

    [CreateAssetMenu(menuName = "Deadly Jenga/Menu Studio/Map + Mode pilot")]
    public sealed class MenuStudioDefinition : ScriptableObject
    {
        internal static readonly Rect DetailsHeadingBounds = new Rect(-800, 307, 1600, 56);

        public bool enabledInLobby;
        public int schemaVersion = 1;
        public List<MenuStudioControl> controls = new List<MenuStudioControl>();

        public static MenuStudioDefinition RuntimeOverride { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOverride() => RuntimeOverride = null;

        public static MenuStudioDefinition CreateDefault()
        {
            var document = CreateInstance<MenuStudioDefinition>();
            document.name = "Map + Mode pilot";
            document.controls.Add(new MenuStudioControl
            {
                id = "map-confirm", bindingKey = "lobby.map.confirm", title = "CONFIRM SELECTION",
                position = new Vector2(420, -370), size = new Vector2(650, 84), order = 3,
                normal = new Color(.50f, 1f, .77f)
            });
            document.controls.Add(new MenuStudioControl
            {
                id = "studio-details-open", title = "DETAILS", position = new Vector2(-775, -315),
                size = new Vector2(240, 84), order = 0
            });
            document.controls.Add(new MenuStudioControl
            {
                id = "studio-selection-summary", kind = "selection-summary", bindingKey = "studio.summary",
                title = "STAGED SELECTION", parentId = "details-actions", position = new Vector2(0, 60), size = new Vector2(1440, 400), order = 1
            });
            return document;
        }

        public List<string> Validate()
        {
            var errors = new List<string>();
            if (schemaVersion != 1) errors.Add("Unsupported document version. Copy and migrate before applying.");
            if (controls == null) { errors.Add("Controls list is missing."); return errors; }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int confirms = 0;
            foreach (var control in controls)
            {
                if (control == null) { errors.Add("A control definition is missing."); continue; }
                if (string.IsNullOrWhiteSpace(control.id) || !ids.Add(control.id)) errors.Add("Missing or duplicate control ID: " + control.id);
                if (!(control.id ?? "").StartsWith("studio-", StringComparison.Ordinal) && control.bindingKey != "lobby.map.confirm")
                    errors.Add(control.id + ": new pilot IDs must start with studio- to avoid legacy command IDs.");
                if (control.id == "studio-details-close") errors.Add("studio-details-close is reserved for the required return control.");
                if (control.parentId != "map-actions" && control.parentId != "details-actions") errors.Add(control.id + ": unsupported parent.");
                if (!MenuStudioControlRegistry.TryGet(control.kind, out var type)) errors.Add(control.id + ": unregistered control kind.");
                else if (type.interactive != (control.bindingKey != "studio.summary")) errors.Add(control.id + ": control kind and command are incompatible.");
                switch (control.bindingKey)
                {
                    case "lobby.map.confirm":
                        confirms++;
                        if (control.id != "map-confirm") errors.Add("The pilot Confirm must keep the map-confirm authoring ID.");
                        if (control.parentId != "map-actions") errors.Add(control.id + ": Confirm must remain on the map page.");
                        break;
                    case "studio.details.open":
                        if (control.parentId != "map-actions") errors.Add(control.id + ": Details navigation would trap its return page.");
                        break;
                    case "studio.details.close":
                        if (control.parentId != "details-actions") errors.Add(control.id + ": return controls belong on the Details page.");
                        break;
                    case "studio.summary": break;
                    default: errors.Add(control.id + ": unknown command binding; it will never be invoked."); break;
                }
                if (!Finite(control.position.x) || !Finite(control.position.y) || !Finite(control.size.x) || !Finite(control.size.y) ||
                    control.size.x < 60 || control.size.y < 32 || control.size.x > 1700 || control.size.y > 600)
                    errors.Add(control.id + ": layout must be finite and between 60 x 32 and 1700 x 600 units.");
                if (Mathf.Abs(control.position.x) + control.size.x * .5f > 900 || Mathf.Abs(control.position.y) + control.size.y * .5f > 420)
                    errors.Add(control.id + ": control leaves the supported pilot surface.");
                if (control.feedbackProfileId != "production") errors.Add(control.id + ": only the production feedback route is supported by this pilot.");
                var bounds = new Rect(control.position - control.size * .5f, control.size);
                if (control.parentId == "map-actions" && (bounds.yMin < -420 || bounds.yMax > -265))
                    errors.Add(control.id + ": map actions must stay in the bottom action band, away from dynamic picker controls.");
                if (control.parentId == "map-actions" && bounds.Overlaps(new Rect(-50, -325, 940, 630)))
                    errors.Add(control.id + ": overlaps the retained map preview and description frame.");
                if (control.parentId == "map-actions" && (bounds.Overlaps(new Rect(-640, -357, 240, 84)) || bounds.Overlaps(new Rect(-385, -357, 240, 84))))
                    errors.Add(control.id + ": overlaps retained Deselect or Cancel.");
                if (control.parentId == "details-actions" && bounds.Overlaps(new Rect(-210, -360, 420, 90)))
                    errors.Add(control.id + ": overlaps the required return control.");
                if (control.parentId == "details-actions" && bounds.Overlaps(DetailsHeadingBounds))
                    errors.Add(control.id + ": overlaps the retained Details heading.");
            }
            if (confirms != 1) errors.Add("Exactly one existing Confirm command is required.");
            for (int i = 0; i < controls.Count; i++)
                for (int j = i + 1; j < controls.Count; j++)
                {
                    var a = controls[i]; var b = controls[j];
                    if (a == null || b == null || a.parentId != b.parentId) continue;
                    if (new Rect(a.position - a.size * .5f, a.size).Overlaps(new Rect(b.position - b.size * .5f, b.size)))
                        errors.Add(a.id + " overlaps " + b.id + " in the same pilot state.");
                }
            return errors;
        }

        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
