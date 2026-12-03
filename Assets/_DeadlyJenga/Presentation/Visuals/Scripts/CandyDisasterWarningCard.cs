using System;
using System.Linq;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.CandyArt;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    internal sealed class CandyDisasterWarningCard
    {
        static readonly System.Collections.Generic.Dictionary<string, Texture2D> Images = new();
        internal static Texture2D GetImage(string label) => GetImageForKey(ImageKey(label, MatchChoices.MapId));

        internal static Texture2D GetImageForKey(string key)
        {
            if(!Images.TryGetValue(key,out var image))
                Images[key]=image=Resources.Load<Texture2D>("DisasterWarnings/"+key);
            return image;
        }

        internal static string ImageKey(string label, string mapId)
        {
            var key = new string((label ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            return key switch
            {
                "antigravity" => "lowgravity",
                "tsunami" => CandyTsunamiVisuals.SkinForMap(mapId) switch
                {
                    CandyTsunamiVisuals.WaveSkin.Sand => "sandtsunami",
                    CandyTsunamiVisuals.WaveSkin.Snow => "snowtsunami",
                    CandyTsunamiVisuals.WaveSkin.Lava => "lavatsunami",
                    _ => key
                },
                "acidrain" => CandyDisasterVisuals.RainSkinForMap(mapId) switch
                {
                    CandyDisasterVisuals.RainSkin.Lava => "lavarain",
                    CandyDisasterVisuals.RainSkin.DryIce => "dryicerain",
                    _ => key
                },
                "meteorshower" => CandyDisasterVisuals.MeteorSkinForMap(mapId) == CandyDisasterVisuals.MeteorSkin.Ice
                    ? "icemeteorshower" : key,
                "planetkillermeteor" or "meteorplanetkiller" => CandyDisasterVisuals.MeteorSkinForMap(mapId) == CandyDisasterVisuals.MeteorSkin.Ice
                    ? "iceplanetkiller" : "meteorplanetkiller",
                _ => key
            };
        }

        internal static string Description(string label, string fallback = null) =>
            Description(label, MatchChoices.MapId, fallback);

        static string Description(string label, string mapId, string fallback) => ImageKey(label, mapId) switch
        {
            "lowgravity" => "Gravity weakens across the arena. Loose blocks fall slowly and survivors spend longer in the air.",
            "sandtsunami" => "A towering wall of sand sweeps across the dunes, carrying away exposed survivors and loose blocks.",
            "snowtsunami" => "A wall of avalanche snow rushes across the map, sweeping survivors and loose blocks off low ground.",
            "lavatsunami" => "A towering wave of molten rock surges across the arena, sweeping away anyone caught low.",
            "lavarain" => "Molten drops shower the arena. Take cover to escape the heat.",
            "dryicerain" => "Frozen pellets pelt the arena and spill cold fog across the ground. Get under cover to avoid damage.",
            "icemeteorshower" => "Frozen meteors bombard the arena, smashing structures and scattering icy debris.",
            "iceplanetkiller" => "One enormous ice meteor hurtles toward the arena. Its impact can shatter whole sections of the map.",
            "catattack" => "A giant tabby prowls the room, shoving presents aside and hurting survivors it bumps into.",
            "evilsanta" => "A giant Santa grabs presents with one hand and slams the tower with the other.",
            "ornamentshower" => "Glass ornaments rain down, smashing presents and scattering shards where they hit.",
            "planetkillerornament" => "One colossal ornament drops from above, smashing through a wide section of the room.",
            "flyingdragon" => "A dragon swoops over the rooftops, knocking loose blocks and setting its targets ablaze.",
            "dragonattack" => "A bronze dragon claws at the towers from the ground and blasts whatever stays in reach with fire.",
            _ => fallback
        };

        static readonly Color32 Peach = new(255, 208, 136, 255);
        static readonly Color32 Ivory = new(255, 248, 237, 255);
        readonly Image border;
        readonly RawImage art;
        internal static string DisplayName(string label) => DisplayName(label, MatchChoices.MapId);

        internal static string DisplayName(string label, string mapId) => ImageKey(label, mapId) switch
        {
            "acidrain" => "Acid Rain",
            "lowgravity" => "Low Gravity",
            "sandtsunami" => "Sand Tsunami",
            "snowtsunami" => "Snow Tsunami",
            "lavatsunami" => "Lava Tsunami",
            "lavarain" => "Lava Rain",
            "dryicerain" => "Dry-Ice Rain",
            "meteorshower" => "Meteor Shower",
            "meteorplanetkiller" => "Planet Killer Meteor",
            "icemeteorshower" => "Ice Meteor Shower",
            "iceplanetkiller" => "Ice Planet Killer",
            "catattack" => "Cat Attack",
            "evilsanta" => "Evil Santa",
            "ornamentshower" => "Ornament Shower",
            "planetkillerornament" => "Planet Killer Ornament",
            "flyingdragon" => "Flying Dragon",
            "dragonattack" => "Dragon Attack",
            "poweroutage" => "Power Outage",
            "timeslip" => "Time Slip",
            _ => CandyHudContent.Safe(label, 39)
        };

        readonly Text eyebrow, title, countdown, description;
        readonly Image background;
        readonly HudStudioLayoutProfile profile;
        string currentLabel, currentMap, currentDefaultName;
        int displayedSeconds;

        public CandyDisasterWarningCard(RectTransform parent, HudStudioLayoutProfile profile = null)
        {
            this.profile = profile;
            border = Panel(parent, "Disaster warning", Peach, new Vector2(480, 108), new Vector2(0, 233), 0.8f);
            background = Panel(border.rectTransform, "Background", new Color32(23, 21, 43, 255),
                new Vector2(477, 105), Vector2.zero, 0.8f);

            var thumbnail = Panel(background.rectTransform, "Art crop", Color.white,
                new Vector2(135, 90), new Vector2(-163, 0), 1.6f);
            thumbnail.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            art = Child<RawImage>(thumbnail.rectTransform, "Illustration", new Vector2(135, 90), Vector2.zero);

            eyebrow = Label(background.rectTransform, "DISASTER INCOMING", Peach, 15, new Vector2(217, 22), new Vector2(26, 17));
            title = Label(background.rectTransform, "", Ivory, 29, new Vector2(217, 40), new Vector2(26, -11));
            title.gameObject.name = "Warning title";
            title.supportRichText = false;
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 18;
            title.resizeTextMaxSize = 29;
            countdown = Label(background.rectTransform, "", Peach, 27, new Vector2(77, 45), new Vector2(188, 0));
            countdown.alignment = TextAnchor.MiddleRight;
            description = Label(background.rectTransform, "", Ivory, 15, new Vector2(444, 36), new Vector2(0, -50));
            description.gameObject.name = "Description";
            description.fontStyle = FontStyle.Normal;
            description.alignment = TextAnchor.MiddleCenter;
            description.horizontalOverflow = HorizontalWrapMode.Wrap;
            UpdateDescription(null);
            Hide();
        }

        public void Show(string label, float seconds)
        {
            if (ShowVisual(label, seconds, MatchChoices.MapId))
                CandySoundSuite.Local(CandySound.DisasterWarningTone);
        }

        internal bool ShowVisual(string label, float seconds, string mapId)
        {
            if (string.IsNullOrEmpty(label))
            {
                Hide();
                return false;
            }

            bool newWarning = false;
            if (currentLabel != label || currentMap != mapId)
            {
                string variant = ImageKey(label, mapId);
                string name = DisplayName(label, mapId);
                newWarning = !string.Equals(currentDefaultName, name, StringComparison.OrdinalIgnoreCase);
                currentLabel = label;
                currentMap = mapId;
                currentDefaultName = name;
                var design = profile ? profile.FindWarning(variant) : null;
                art.texture = design != null && design.image ? design.image : GetImageForKey(variant);
                bool illustrated = art.texture != null;
                art.transform.parent.gameObject.SetActive(illustrated);
                UpdateDescription(Description(label, mapId, null), illustrated);

                title.text = string.IsNullOrWhiteSpace(design?.title) ? name : design.title.Trim();
            }

            int remaining = Mathf.CeilToInt(seconds);
            if (displayedSeconds != remaining)
            {
                displayedSeconds = remaining;
                countdown.text = remaining + " s";
            }

            bool opening = !border.gameObject.activeSelf;
            if (opening) border.gameObject.SetActive(true);
            return opening || newWarning;
        }

        void UpdateDescription(string copy, bool illustrated = true)
        {
            bool hasCopy = !string.IsNullOrEmpty(copy);
            description.text = copy ?? "";
            description.gameObject.SetActive(hasCopy);
            float extra = hasCopy ? 40 : 0;
            border.rectTransform.sizeDelta = new Vector2(480, 108 + extra);
            border.rectTransform.anchoredPosition = new Vector2(0, 233 - extra * .5f);
            background.rectTransform.sizeDelta = new Vector2(477, 105 + extra);
            art.transform.parent.GetComponent<RectTransform>().anchoredPosition = new Vector2(-163, extra * .5f);
            PlaceCopy(eyebrow, illustrated, 17 + extra * .5f);
            PlaceCopy(title, illustrated, -11 + extra * .5f);
            countdown.rectTransform.anchoredPosition = new Vector2(188, extra * .5f);
        }

        public void Hide()
        {
            if (border.gameObject.activeSelf)
                border.gameObject.SetActive(false);
        }

        static void PlaceCopy(Text text, bool illustrated, float y)
        {
            var rect = text.rectTransform;
            rect.anchoredPosition = new Vector2(illustrated ? 26 : -50, y);
            rect.sizeDelta = new Vector2(illustrated ? 217 : 369, rect.sizeDelta.y);
        }

        static Image Panel(RectTransform parent, string name, Color color, Vector2 size, Vector2 position, float cornerScale)
        {
            var image = Child<Image>(parent, name, size, position);
            image.color = color;
            image.sprite = CandyHudVisuals.Pill;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = cornerScale;
            return image;
        }

        static Text Label(RectTransform parent, string value, Color color, int fontSize, Vector2 size, Vector2 position)
        {
            var text = Child<Text>(parent, string.IsNullOrEmpty(value) ? "Value" : value, size, position);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontStyle = FontStyle.Bold;
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleLeft;
            text.supportRichText = false;
            text.color = color;
            text.text = value;
            return text;
        }

        static T Child<T>(RectTransform parent, string name, Vector2 size, Vector2 position) where T : Graphic
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(T));
            child.transform.SetParent(parent, false);
            var graphic = child.GetComponent<T>();
            graphic.raycastTarget = false;
            graphic.rectTransform.sizeDelta = size;
            graphic.rectTransform.anchoredPosition = position;
            return graphic;
        }
    }
}
