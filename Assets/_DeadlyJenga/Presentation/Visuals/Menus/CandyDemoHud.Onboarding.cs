using DeadlyJenga.CandyAudio;
using DeadlyJenga.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.CastlePrototype
{
    // First-match onboarding feedback: a small toast each time a basic move is learned,
    // and a bigger one once all of them are.
    public sealed partial class CandyDemoHud
    {
        Text learnedToast;
        Canvas toastCanvas;
        Camera toastCamera;
        bool toastVR;
        float learnedShownAt = -10, learnedUntil;

        void CelebrateLearned(BasicAction before, BasicAction after)
        {
            var gained = after & ~before;
            if (gained == BasicAction.None) return;
            bool allDone = after == BasicAction.All;
            string move = (gained & BasicAction.Climb) != 0 ? "Climb" : (gained & BasicAction.Jump) != 0 ? "Jump" :
                (gained & BasicAction.Move) != 0 ? "Move" : "Look";
            if (!learnedToast)
            {
                var go = new GameObject("Learned move toast", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                go.transform.SetParent(transform, false);
                toastCanvas = go.GetComponent<Canvas>();
                toastCanvas.sortingOrder = 21;
                learnedToast = CandyHudCards.Create((RectTransform)toastCanvas.transform, "Learned move", new Vector2(0, -150), new Vector2(380, 54), 22, TextAnchor.MiddleCenter);
                CandyHudCards.Tint(learnedToast, CandyHudVisuals.Mint, .35f);
            }
            learnedToast.text = allDone ? "<size=26>YOU'RE READY!</size>\n<size=16>Survive the tower</size>" : "NICE!  ·  " + move;
            CandyHudCards.Place(learnedToast, new Vector2(0, -150), new Vector2(380, allDone ? 78 : 54));
            learnedShownAt = Time.unscaledTime;
            learnedUntil = Time.unscaledTime + (allDone ? 3f : 1.6f);
            CandyAudioEngine.Instance?.Play(allDone ? CandySound.ClaimWin : CandySound.UiClick, Vector3.zero, allDone ? .8f : .6f, 0, allDone ? 1.1f : 1.35f, true);
            if (session.IsVR) CandyFeedback.Pulse(allDone ? .45f : .2f, allDone ? .15f : .05f);
        }

        void UpdateLearnedToast()
        {
            if (!learnedToast) return;
            float now = Time.unscaledTime;
            bool show = now < learnedUntil && !session.MenuOpen;
            toastCanvas.enabled = show;
            if (!show) return;
            var camera = session.ActiveCamera;
            if (camera != toastCamera || toastVR != session.IsVR)
            {
                toastCamera = camera;
                toastVR = session.IsVR;
                CandyHudLayout.Configure(toastCanvas, transform, camera, toastVR);
            }
            CandyHudCards.Visible(learnedToast, true);
            float age = now - learnedShownAt;
            float scale = age < .18f ? Mathf.Lerp(.7f, 1.06f, age / .18f) : Mathf.Lerp(1.06f, 1f, Mathf.Clamp01((age - .18f) / .15f));
            learnedToast.transform.parent.localScale = Vector3.one * scale;
        }
    }
}
