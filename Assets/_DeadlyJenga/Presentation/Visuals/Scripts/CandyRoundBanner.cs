using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    // Big end-of-round card: VICTORY!, DEFEAT, NAME WINS! or DRAW!
    internal sealed class CandyRoundBanner
    {
        static readonly Color Mint = new(.35f, 1f, .77f), Coral = new(1f, .37f, .40f), Lilac = new(.78f, .64f, 1f), Cream = new(1f, .96f, .86f);
        readonly RectTransform card;
        readonly Image face;
        readonly Text title, subtitle;
        IMatchRuntime match;
        RoundPhase phase = (RoundPhase)(-1);
        float shownAt;

        public CandyRoundBanner(RectTransform parent)
        {
            subtitle = CandyHudCards.Create(parent, "Round result", new Vector2(0, 40), new Vector2(720, 200), 30, TextAnchor.LowerCenter);
            card = (RectTransform)subtitle.transform.parent;
            face = card.GetComponent<Image>();
            subtitle.rectTransform.offsetMin = new Vector2(20, 26);
            var go = new GameObject("Result title", typeof(RectTransform), typeof(Text), typeof(Outline));
            go.transform.SetParent(card, false);
            title = go.GetComponent<Text>();
            title.font = CandyHudCards.Font;
            title.fontSize = 92;
            title.alignment = TextAnchor.MiddleCenter;
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            title.verticalOverflow = VerticalWrapMode.Overflow;
            title.raycastTarget = false;
            title.rectTransform.sizeDelta = new Vector2(700, 120);
            title.rectTransform.anchoredPosition = new Vector2(0, 28);
            var edge = go.GetComponent<Outline>();
            edge.effectColor = new Color(.10f, .03f, .14f, .9f);
            edge.effectDistance = new Vector2(4, -4);
            card.gameObject.SetActive(false);
        }

        public void Update(IMatchRuntime current, bool visible, bool vr)
        {
            var frame = current.Frame;
            if (!ReferenceEquals(match, current) || frame.phase != phase)
            {
                bool justWon = frame.phase == RoundPhase.Victory && ReferenceEquals(match, current) && phase == RoundPhase.Playing;
                match = current;
                phase = frame.phase;
                if (justWon && frame.rules.mode != GameModeKind.MurderMystery && frame.rules.mode != GameModeKind.Demo) Show(frame, current.LocalActorId, vr);
            }
            bool show = visible && phase == RoundPhase.Victory && shownAt > 0;
            if (card.gameObject.activeSelf != show) card.gameObject.SetActive(show);
            if (!show) return;
            float age = Time.unscaledTime - shownAt;
            float pop = Mathf.Clamp01(age / .25f);
            float scale = pop < 1 ? Mathf.Lerp(.6f, 1.08f, pop) : Mathf.Lerp(1.08f, 1f, Mathf.Clamp01((age - .25f) / .2f));
            card.localScale = Vector3.one * scale;
        }

        void Show(MatchFrame frame, string localId, bool vr)
        {
            MatchPlayerFrame own = null;
            foreach (var p in frame.players) if (p.id == localId) { own = p; break; }
            string winner = CandyHudContent.Safe(frame.winner, 24);
            bool won, lost;
            string heading, detail;
            if (frame.winnerTeam >= 0)
            {
                won = own != null && own.team == frame.winnerTeam;
                lost = !won;
                heading = won ? "VICTORY!" : "DEFEAT";
                detail = winner + " team wins the round";
            }
            else if (frame.winner == "Draw") { won = lost = false; heading = "DRAW!"; detail = "Nobody could break the tie"; }
            else if (string.IsNullOrEmpty(frame.winner) || frame.winner == "Nobody") { won = lost = false; heading = "NO SURVIVORS"; detail = "The tower claimed everyone"; }
            else
            {
                won = own != null && own.name == frame.winner;
                lost = !won;
                heading = won ? "VICTORY!" : winner.ToUpperInvariant() + " WINS!";
                detail = won ? "Last one standing!" : "Better luck next round";
            }
            var rim = won ? Mint : lost ? Coral : Lilac;
            title.text = heading;
            title.color = won ? Mint : lost && frame.winnerTeam >= 0 ? Coral : Cream;
            subtitle.text = detail;
            subtitle.color = Lilac;
            face.color = won ? new Color(.07f, .20f, .17f, .95f) : lost ? new Color(.26f, .06f, .12f, .95f) : CandyHudCards.Background;
            CandyHudCards.Trim(face, new Color(rim.r, rim.g, rim.b, .95f));
            shownAt = Time.unscaledTime;
            CandyAudioEngine.Instance?.Play(won ? CandySound.ClaimWin : CandySound.RoundResults, Vector3.zero, .9f, 0, 1, true);
            CandyAudioEngine.Instance?.DuckBackground(2.5f);
            if (vr) CandyFeedback.Pulse(won ? .6f : .35f, won ? .25f : .15f);
        }
    }
}
