using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    // Bottom-center card while you spectate: who you are watching, their portrait, and how to switch.
    internal sealed class CandySpectatorCard
    {
        readonly Text name, hint;
        readonly RectTransform card;
        readonly RawImage portrait;
        readonly CandyScorePortraits portraits;
        string shownId = "";

        public CandySpectatorCard(RectTransform parent, CandyScorePortraits portraits)
        {
            this.portraits = portraits;
            hint = CandyHudCards.Create(parent, "Spectating", new Vector2(0, -250), new Vector2(460, 92), 16, TextAnchor.LowerCenter);
            card = (RectTransform)hint.transform.parent;
            CandyHudCards.Tint(hint, CandyHudVisuals.Lavender, .3f);
            hint.rectTransform.offsetMin = new Vector2(96, 10);
            hint.alignment = TextAnchor.LowerLeft;
            hint.color = CandyHudCards.Accent;

            var label = new GameObject("Watched name", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(card, false);
            name = label.GetComponent<Text>();
            name.font = CandyHudCards.Font;
            name.fontSize = 28;
            name.color = CandyHudCards.Ink;
            name.alignment = TextAnchor.MiddleLeft;
            name.raycastTarget = false;
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            name.rectTransform.anchorMin = name.rectTransform.anchorMax = new Vector2(0, .5f);
            name.rectTransform.pivot = new Vector2(0, .5f);
            name.rectTransform.sizeDelta = new Vector2(340, 40);
            name.rectTransform.anchoredPosition = new Vector2(96, 12);

            var face = new GameObject("Watched portrait", typeof(RectTransform), typeof(RawImage));
            face.transform.SetParent(card, false);
            portrait = face.GetComponent<RawImage>();
            portrait.raycastTarget = false;
            portrait.rectTransform.anchorMin = portrait.rectTransform.anchorMax = new Vector2(0, .5f);
            portrait.rectTransform.sizeDelta = new Vector2(66, 66);
            portrait.rectTransform.anchoredPosition = new Vector2(50, 0);
            card.gameObject.SetActive(false);
        }

        public void Update(IMatchRuntime match, ISpectatorControls spectator, bool visible, bool vr)
        {
            bool show = visible && spectator != null && spectator.Spectating;
            if (card.gameObject.activeSelf != show) card.gameObject.SetActive(show);
            if (!show) return;
            string watched = spectator.WatchedName(0);
            if (string.IsNullOrEmpty(watched)) watched = "the tower";
            if (watched == shownId) return;
            shownId = watched;
            name.text = "<size=15><color=#C9A2FF>WATCHING</color></size>\n" + CandyHudContent.Safe(watched, 20);
            name.rectTransform.sizeDelta = new Vector2(340, 64);
            name.rectTransform.anchoredPosition = new Vector2(96, 10);
            hint.text = vr ? "Right stick  ·  switch player" : "← / →  ·  switch player";
            MatchPlayerFrame player = null;
            if (match != null) foreach (var p in match.Frame.players) if (p.name == watched) { player = p; break; }
            portrait.texture = player != null && portraits ? portraits.Get(match, player) : null;
            portrait.enabled = portrait.texture;
            card.localScale = Vector3.one * 1.06f;
        }
    }
}
