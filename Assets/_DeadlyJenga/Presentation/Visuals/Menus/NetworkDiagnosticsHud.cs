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
        public static Func<ISessionInfo, (bool enabled, Action toggle)?> LobbyBotTest { get; set; }
        public static Func<ISessionInfo, (bool enabled, Action toggle)?> BlockStreamTest { get; set; }
        internal static bool Shown { get; private set; }
        internal static void Toggle() => Shown = !Shown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Shown = false;

        Canvas canvas;
        Text card;
        Camera eye;
        bool vr;
        Func<ISessionInfo, string> read;
        double nextSample;
        float peakFrameMs;

        internal void Display(ISessionInfo session, bool developerAllowed)
        {
            if (!Shown || !developerAllowed || CreateReader == null)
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
                eye = null;
            }
            if (eye != view || vr != session.IsVR)
            {
                eye = view;
                vr = session.IsVR;
                CandyHudLayout.Configure(canvas, transform, eye, vr);
            }
            canvas.enabled = !session.MenuOpen;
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

        void OnDisable()
        {
            if (canvas) canvas.enabled = false;
            read = null;
        }

        void OnDestroy()
        {
            if (canvas) Destroy(canvas.gameObject);
        }
    }
}
