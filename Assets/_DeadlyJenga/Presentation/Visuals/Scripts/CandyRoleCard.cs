using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    // Pops up when you turn into the giant hand: who you are now and what to do.
    internal sealed class CandyRoleCard
    {
        const float Seconds = 4.5f;
        readonly Text text;
        readonly RectTransform card;
        readonly CanvasGroup fade;
        bool wasHand;
        float shownAt = -10;

        public CandyRoleCard(RectTransform parent)
        {
            text = CandyHudCards.Create(parent, "Role change", new Vector2(0, 150), new Vector2(560, 110), 40, TextAnchor.MiddleCenter);
            card = (RectTransform)text.transform.parent;
            fade = card.gameObject.AddComponent<CanvasGroup>();
            CandyHudCards.Tint(text, CandyHudVisuals.Lavender, .45f);
            text.text = "YOU'RE THE GIANT HAND\n<size=19><color=#C9A2FF>Pull blocks out and knock the survivors off the tower!</color></size>";
            CandyHudCards.Visible(text, false);
        }

        public void Update(ISessionInfo session, bool visible, bool vr)
        {
            bool hand = session != null && session.PlayingHand;
            if (hand && !wasHand)
            {
                shownAt = Time.unscaledTime;
                CandyAudioEngine.Instance?.Play(CandySound.LobbyLaunch, Vector3.zero, .8f, 0, .8f, true);
                if (vr) CandyFeedback.Pulse(.5f, .2f);
            }
            wasHand = hand;
            float age = Time.unscaledTime - shownAt;
            bool show = visible && hand && age < Seconds;
            CandyHudCards.Visible(text, show);
            if (!show) return;
            fade.alpha = Mathf.Clamp01(Mathf.Min(age * 5, (Seconds - age) * 3));
            float scale = age < .2f ? Mathf.Lerp(.7f, 1.06f, age / .2f) : Mathf.Lerp(1.06f, 1f, Mathf.Clamp01((age - .2f) / .15f));
            card.localScale = Vector3.one * scale;
        }
    }
}
