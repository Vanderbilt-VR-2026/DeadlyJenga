using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    // Big 3 · 2 · 1 during the round countdown, then GO! when the round starts.
    internal sealed class CandyRoundCountdown
    {
        const float GoSeconds = 1.1f;
        static readonly Color Cream = new(1f, .96f, .86f);
        static readonly Color GoColor = new(.52f, 1f, .78f);

        readonly Text label;
        readonly Outline outline;
        IMatchRuntime match;
        RoundPhase phase = (RoundPhase)(-1);
        int shown = -1;
        float punchAt = -10, goUntil, pendingSince;
        bool pendingGo;

        public CandyRoundCountdown(RectTransform parent)
        {
            var go = new GameObject("Round countdown", typeof(RectTransform), typeof(Text), typeof(Outline), typeof(Shadow));
            go.transform.SetParent(parent, false);
            label = go.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 150;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            label.rectTransform.sizeDelta = new Vector2(600, 220);
            label.rectTransform.anchoredPosition = new Vector2(0, 70);
            outline = go.GetComponent<Outline>();
            outline.effectColor = new Color(.30f, .075f, .22f, .95f);
            outline.effectDistance = new Vector2(5, -5);
            var shadow = go.GetComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, .35f);
            shadow.effectDistance = new Vector2(0, -12);
            label.enabled = false;
        }

        public void Update(IMatchRuntime current, bool visible, bool vr)
        {
            var frame = current.Frame;
            float now = Time.unscaledTime;
            bool newMatch = !ReferenceEquals(match, current);
            if (newMatch || frame.phase != phase)
            {
                bool started = frame.phase == RoundPhase.Playing && (phase == RoundPhase.Countdown || newMatch && frame.elapsed < 1.5f);
                match = current;
                phase = frame.phase;
                shown = -1;
                pendingGo = started && frame.rules.mode != GameModeKind.Demo;
                pendingSince = now;
            }

            // Wait for the arrival curtain to lift so the player actually sees GO!
            if (pendingGo && phase == RoundPhase.Playing && (CandySessionTravel.CurrentFade < .05f || now - pendingSince > 6))
            {
                pendingGo = false;
                Go(now, vr);
            }

            if (phase == RoundPhase.Countdown)
            {
                int seconds = Mathf.CeilToInt(frame.remaining);
                if (seconds > 0 && seconds != shown)
                {
                    shown = seconds;
                    punchAt = now;
                    label.text = seconds.ToString();
                    label.color = Cream;
                    CandyAudioEngine.Instance?.Play(CandySound.UiClick, Vector3.zero, .8f, 0, 1f + (3 - Mathf.Min(seconds, 3)) * .12f, true);
                    CandyAudioEngine.Instance?.DuckBackground(1.1f);
                    if (vr) CandyFeedback.Pulse(.22f, .05f);
                }
            }

            bool counting = phase == RoundPhase.Countdown && shown > 0;
            bool going = now < goUntil;
            label.enabled = visible && (counting || going);
            if (!label.enabled) return;

            float age = now - punchAt;
            float scale = 1 + .45f * Mathf.Exp(-age * 9);
            label.rectTransform.localScale = Vector3.one * scale;
            float alpha = going && !counting ? Mathf.Clamp01((goUntil - now) / .35f) : 1;
            var color = label.color; color.a = alpha; label.color = color;
            var edge = outline.effectColor; edge.a = .95f * alpha; outline.effectColor = edge;
        }

        void Go(float now, bool vr)
        {
            punchAt = now;
            goUntil = now + GoSeconds;
            label.text = "GO!";
            label.color = GoColor;
            CandyAudioEngine.Instance?.Play(CandySound.LobbyLaunch, Vector3.zero, .9f, 0, 1.1f, true);
            CandyAudioEngine.Instance?.DuckBackground(1f);
            if (vr) CandyFeedback.Pulse(.5f, .14f);
        }
    }
}
