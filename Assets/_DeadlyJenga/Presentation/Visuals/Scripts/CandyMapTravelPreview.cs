using System;
using System.Collections.Generic;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeadlyJenga.Presentation
{
    internal sealed class CandyMapTravelPreview : IDisposable
    {
        const float Width = 560;
        static readonly Color Ink = new(.08f, .075f, .145f, .98f);
        readonly Canvas canvas;
        readonly CanvasGroup opacity;
        readonly Image warning;
        readonly RenderTexture backdrop;
        readonly Material frontLayer;
        static readonly int PreviewForward = Shader.PropertyToID("_PreviewForward");
        static readonly int PreviewRight = Shader.PropertyToID("_PreviewRight");

        internal Texture Backdrop => backdrop;
        internal bool Showing => canvas && canvas.gameObject.activeSelf;

        internal static CandyMapTravelPreview Create(Transform parent, GameObject lobby)
        {
            string profile = lobby.GetComponent<IGameExperienceControls>()?.ProfileId;
            var details = lobby.GetComponent<ILobbyDetails>();
            if (details == null || string.IsNullOrEmpty(profile) ||
                !profile.StartsWith("play:", StringComparison.Ordinal)) return null;

            int slash = profile.IndexOf('/');
            if (slash <= 5 || slash >= profile.Length - 1) return null;
            string mode = profile.Substring(5, slash - 5);
            string map = profile.Substring(slash + 1);
            string mapTitle = FindOption(details.Maps, map)?.title;
            var modeOption = FindOption(details.Modes, mode);
            string modeTitle = mode == "survival" ? "Disaster Survival" : modeOption?.title;
            if (mapTitle == null || modeTitle == null) return null;
            string description = mode == "survival" ? "Outlast the disasters and find safer ground as the map breaks apart." :
                modeOption?.description;
            return new CandyMapTravelPreview(parent, mapTitle, modeTitle, description, MapPreviewImages.Get(map),
                CandyModeArtwork.Lobby(mode), Surface(map, details.Setup?.rules));
        }

        static LobbyOption FindOption(IReadOnlyList<LobbyOption> options, string id)
        {
            for (int i = 0; i < options.Count; i++)
                if (options[i]?.id == id) return options[i];
            return null;
        }

        static string Surface(string map, ModeRules rules) => map switch
        {
            "mode-twin-caldera" => "LAVA",
            "fossil-basin" or "mode-needlefrost-keep" => "OCEAN",
            _ => rules?.island == IslandRule.Walkable ? "OCEAN" : "SAND"
        };

        CandyMapTravelPreview(Transform owner, string map, string mode, string description, Texture mapArt, Texture modeArt, string surface)
        {
            var root = new GameObject("Play map loading preview", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasGroup));
            root.layer = 5;
            root.transform.SetParent(owner, false);
            root.SetActive(false);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 32760;
            var rect = (RectTransform)root.transform;
            rect.sizeDelta = new Vector2(1280, 720);
            rect.localScale = Vector3.one * .0033f;
            opacity = root.GetComponent<CanvasGroup>();
            opacity.blocksRaycasts = false;
            opacity.interactable = false;

            var panel = CandyResultsHud.Panel("Dark frame", root.transform, new Vector2(Width + 24, 496), Vector2.zero, Ink);
            warning = CandyResultsHud.Panel("Lethal surface", panel.rectTransform,
                new Vector2(Width, 52), new Vector2(0, 207), Color.red);
            Label(warning.rectTransform, "TOUCHING THE " + surface + " BELOW WILL KILL YOU", 21, 0, 48);

            var modeCard = CandyResultsHud.Panel("Mode card", panel.rectTransform,
                new Vector2(Width, 112), new Vector2(0, 117), new Color(.13f,.135f,.26f,1));
            Art(modeCard.rectTransform, modeArt, new Vector2(100, 100), new Vector2(-221, 0));
            var modeLabel = CandyResultsHud.Label("Mode name", modeCard.rectTransform,
                new Vector2(432, 46), new Vector2(58, 24), 32);
            modeLabel.text = mode;
            var modeDescription = CandyResultsHud.Label("Mode description", modeCard.rectTransform,
                new Vector2(418, 52), new Vector2(58, -22), 17);
            modeDescription.text = description;
            modeDescription.resizeTextForBestFit = true;
            modeDescription.resizeTextMinSize = 12;
            modeDescription.resizeTextMaxSize = 17;

            var mapCard = CandyResultsHud.Panel("Map card", panel.rectTransform,
                new Vector2(Width, 280), new Vector2(0, -91), new Color(.1f,.10f,.23f,1));
            Art(mapCard.rectTransform, mapArt, new Vector2(Width - 14, 226), new Vector2(0, 21));
            Label(mapCard.rectTransform, map, 30, -110, 48);

            var shader = Resources.Load<Shader>("CandyScenery/CandyMenuForeground");
            if (shader)
            {
                frontLayer = new Material(shader) { name = "Travel artwork overlay", renderQueue = 4901 };
                foreach (var graphic in root.GetComponentsInChildren<Graphic>(true)) graphic.material = frontLayer;
            }

            var slide = HomeMenuView.TravelBackdropSlide;
            if (slide)
            {
                backdrop = HomeMenuView.CreateBackdropTexture();
                var blurShader = Resources.Load<Shader>("CandyHomeBlur");
                var blur = blurShader ? new Material(blurShader) : null;
                try { HomeMenuView.BlurBackdrop(slide, backdrop, HomeMenuView.BackdropCrop(slide, 16f / 9f), blur); }
                finally { if (blur) Object.Destroy(blur); }
            }
        }

        static void Label(RectTransform root, string value, int size, float y, float height)
        {
            var label = CandyResultsHud.Label(value, root, new Vector2(Width - 16, height), new Vector2(0, y), size);
            label.text = value;
        }

        static void Art(RectTransform parent, Texture texture, Vector2 size, Vector2 position)
        {
            if (!texture) return;
            float aspect = (float)texture.width / texture.height;
            size = new Vector2(Mathf.Min(size.x, size.y * aspect), Mathf.Min(size.y, size.x / aspect));
            var go = new GameObject("Artwork", typeof(RectTransform), typeof(RawImage)) { layer = 5 };
            var image = go.GetComponent<RawImage>();
            image.rectTransform.SetParent(parent, false);
            image.rectTransform.sizeDelta = size;
            image.rectTransform.anchoredPosition = position;
            image.texture = texture;
            image.raycastTarget = false;
        }

        internal void Render(Camera eye, Material curtain, float amount, float elapsed)
        {
            bool visible = amount > .001f && eye;
            if (Showing != visible) canvas.gameObject.SetActive(visible);
            if (!visible) return;

            Anchor(eye, curtain);
            opacity.alpha = amount;
            float pulse = .5f - .5f * Mathf.Cos(elapsed * 2.9f);
            warning.color = Color.Lerp(new Color(.34f, .008f, .025f), new Color(1, .10f, .14f), pulse * pulse);
        }

        internal void Anchor(Camera eye, Material curtain)
        {
            if (!Showing || !eye || canvas.worldCamera == eye) return;
            canvas.worldCamera = eye;
            Vector3 forward = Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < .001f) forward = canvas.transform.forward;
            forward.Normalize();
            canvas.transform.SetPositionAndRotation(eye.transform.position + forward * 3f,
                Quaternion.LookRotation(forward, Vector3.up));
            if (curtain)
            {
                curtain.SetVector(PreviewForward, forward);
                curtain.SetVector(PreviewRight, canvas.transform.right);
            }
        }

        public void Dispose()
        {
            if (frontLayer) Object.Destroy(frontLayer);
            if (backdrop) { backdrop.Release(); Object.Destroy(backdrop); }
        }
    }
}
