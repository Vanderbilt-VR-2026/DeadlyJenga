using System;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    public sealed class NetworkDiagnosticsHud : MonoBehaviour
    {
        // DevTools supplies the reader. Presentation only owns the toggle and display.
        public static Func<Func<ISessionInfo, string>> CreateReader { get; set; }
        public static Func<ISessionInfo, (string label, string hint, Action change)[]> FusionRateControls { get; set; }
        public static Func<ISessionInfo, (bool enabled, Action toggle)?> LobbyBotTest { get; set; }
        public static Func<ISessionInfo, (string label, string hint, Action change)[]> BlockMotionControls { get; set; }
        public static Func<ISessionInfo, (bool enabled, Action toggle)?> BlockStreamTest { get; set; }
        public static Func<(string message, string detail, float at)> ReadConnectionNotice { get; set; }
        internal static bool Shown { get; private set; }
        internal static void Toggle() => Shown = !Shown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Shown = false;

        Canvas canvas;
        Text card;
        Text noticeCard;
        Camera eye;
        bool vr;
        Func<ISessionInfo, string> read;
        double nextSample;
        float peakFrameMs;

        internal void Display(ISessionInfo session, bool developerAllowed)
        {
            bool diagnostics = Shown && developerAllowed && CreateReader != null;
            var notice = ReadConnectionNotice?.Invoke() ?? default;
            bool notify = !string.IsNullOrEmpty(notice.message) && Time.unscaledTime - notice.at < 18;
            if (!diagnostics && !notify)
            {
                if (canvas) canvas.enabled = false;
                read = null;
                peakFrameMs = 0;
                return;
            }

            var view = session.ActiveCamera;
            if (!view || !view.isActiveAndEnabled)
            {
                if (canvas) canvas.enabled = false;
                return;
            }
            if (!canvas)
            {
                var root = new GameObject("Network HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvas = root.GetComponent<Canvas>();
                canvas.sortingOrder = 450;
                card = CandyHudCards.Create((RectTransform)root.transform, "Network stats",
                    new Vector2(-260, 206), new Vector2(494, 276), 18);
                noticeCard = CandyHudCards.Create((RectTransform)root.transform, "Connection notice",
                    new Vector2(0, -203), new Vector2(550, 130), 24, TextAnchor.MiddleCenter);
                eye = null;
            }
            if (eye != view || vr != session.IsVR)
            {
                eye = view;
                vr = session.IsVR;
                CandyHudLayout.Configure(canvas, transform, eye, vr);
            }
            canvas.enabled = notify || !session.MenuOpen;
            CandyHudCards.Visible(card, diagnostics && !session.MenuOpen);
            CandyHudCards.Visible(noticeCard, notify);
            if (notify)
                noticeCard.text = diagnostics && !string.IsNullOrWhiteSpace(notice.detail)
                    ? notice.message + "\n" + notice.detail : notice.message;
            if (!diagnostics)
            {
                read = null;
                peakFrameMs = 0;
                return;
            }
            if (read == null)
            {
                read = CreateReader();
                nextSample = 0;
            }
            double now = Time.unscaledTimeAsDouble;
            peakFrameMs = Mathf.Max(peakFrameMs, Time.unscaledDeltaTime * 1000);
            if (now < nextSample) return;
            nextSample = now + 1;
            card.text = read(session) + $"\nWorst local frame  {peakFrameMs:F0} ms";
            peakFrameMs = 0;
        }

        internal void Hide()
        {
            if (canvas) canvas.enabled = false;
            read = null;
        }
        void OnDisable() => Hide();

        void OnDestroy()
        {
            if (canvas) Destroy(canvas.gameObject);
        }
    }
}
