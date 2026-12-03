using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;

namespace DeadlyJenga.CastlePrototype
{
    // A short, skippable movement tour that floats on the HUD the first time a player reaches the lobby.
    // Each card shows a small animation of the move and the controller button (or key) that does it.
    // Covers seated (two sticks) and standing (one stick) play, walk, turn, sprint, jump, vault, climb
    // and opening the tablet. Shown once per device type (VR / desktop). Reads Core only.
    public sealed partial class MovementTutorial : MonoBehaviour
    {
        const string SeenKey = "DeadlyJenga.MovementTutorialSeen.";

        static MovementTutorial instance;

        enum Motion { Idle, Style, Walk, Turn, Sprint, Jump, Vault, Climb, Tablet }

        sealed class Card
        {
            public string title, vrBody, desktopBody, desktopKey;
            public Motion motion;
            public bool vrOnly;
        }

        Card[] cards;
        int[] order = Array.Empty<int>();
        int index = -1;
        float shownAt, readyAt, skipHeld;
        bool vr;

        Canvas canvas; CanvasGroup group; Camera layoutCamera; bool layoutVR;
        RectTransform panel, stage, mover, wall, ledge, speedA, speedB;
        RawImage moverImage;
        Text titleText, bodyText, counterText, footerText;
        Image[] dots = Array.Empty<Image>();

        readonly InputAction vrNext = new InputAction("Tour next", InputActionType.Button, "<XRController>/triggerPressed");


        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen() => GameEvents.LobbyStarted += Attach;

        static void Attach(GameObject lobby)
        {
            if (lobby && !lobby.GetComponent<MovementTutorial>()) lobby.AddComponent<MovementTutorial>();
        }

        // Clears the "seen" flag so the tour plays again (the dev replay key calls this).
        public static void Replay()
        {
            PlayerPrefs.DeleteKey(SeenKey + "VR");
            PlayerPrefs.DeleteKey(SeenKey + "Desktop");
            PlayerPrefs.Save();
            if (instance) instance.Stop(false);
        }

        void Awake() { instance = this; BuildCards(); }
        void OnEnable() { vrNext.Enable(); }
        void OnDisable() { vrNext.Disable(); if (canvas) canvas.enabled = false; }
        void OnDestroy()
        {
            vrNext.Dispose();
            if (canvas) Destroy(canvas.gameObject);
            if (instance == this) instance = null;
        }

        ISessionInfo Session => Services.Session;
        ISurvivorSettings Settings => Session?.Player as ISurvivorSettings;
        bool Standing => Settings != null && Settings.StandingPlay;
        bool DominantLeft => Session?.Player?.gameObject.GetComponent<IBlasterControls>()?.LeftHanded == true;

        void BuildCards()
        {
            cards = new[]
            {
                new Card { title = "WELCOME TO DEADLY JENGA", motion = Motion.Idle,
                    vrBody = "Take the optional movement tour, or skip it and explore the marina.",
                    desktopBody = "Take the optional movement tour, or skip it and explore the marina." },
                new Card { title = "SEATED OR STANDING?", motion = Motion.Style, vrOnly = true },
                new Card { title = "WALK", motion = Motion.Walk, desktopKey = "W A S D",
                    desktopBody = "Use W A S D to walk around." },
                new Card { title = "TURN", motion = Motion.Turn, desktopKey = "MOUSE",
                    desktopBody = "Move the mouse to look around and turn." },
                new Card { title = "SPRINT", motion = Motion.Sprint, desktopKey = "LEFT SHIFT",
                    desktopBody = "Tap Left Shift while walking to sprint. Tap it again to stop. Jumping or climbing ends a sprint." },
                new Card { title = "JUMP", motion = Motion.Jump, desktopKey = "SPACE",
                    desktopBody = "Press Space to jump." },
                new Card { title = "VAULT", motion = Motion.Vault, desktopKey = "SPACE, THEN SPACE",
                    desktopBody = "Jump at a ledge, then press Space again to pull yourself up onto it." },
                new Card { title = "CLIMB", motion = Motion.Climb, desktopKey = "HOLD SPACE",
                    desktopBody = "Walk into a wall and hold Space to grab it. Move to climb, and let go to drop." },
                new Card { title = "OPEN YOUR TABLET", motion = Motion.Tablet, desktopKey = "ESC",
                    desktopBody = "Press Esc to open your tablet: settings, maps and modes. Press F1 any time to see control hints." },
                new Card { title = "TRY THE CRATE COURSE", motion = Motion.Idle,
                    vrBody = "Start at the red JUMP crate, vault onto green, then climb the tall purple stack.",
                    desktopBody = "Start at the red JUMP crate, vault onto green, then climb the tall purple stack." },
            };
        }

        void Update()
        {
            var session = Session;
            if (index < 0)
            {
                if (!ReadyToStart(session)) return;
                vr = session.IsVR;
                if (PlayerPrefs.GetInt(SeenKey + (vr ? "VR" : "Desktop"), 0) == 1) return;
                if (readyAt <= 0) { readyAt = Time.unscaledTime + 2.5f; return; }   // let the arrival settle first
                if (Time.unscaledTime < readyAt) return;
                Begin();
                return;
            }

            if (session == null || session.Player == null || !session.ActiveCamera) { Stop(false); return; }
            if (session.IsVR != vr) { vr = session.IsVR; Begin(); }
            if (ReadInputs()) Show(index);
            Layout(session);

            bool hidden = session.MenuOpen || session.PlayingHand;
            canvas.enabled = !hidden;
            if (hidden) { navArmed = false; skipHeld = 0; return; }

            var keyboard = Keyboard.current;
            if (!Navigate(keyboard)) return;
            UpdateFooter();
            Animate();
        }

        bool ReadyToStart(ISessionInfo session)
        {
            if (session == null || session.Player == null || session.PlayingHand || session.MenuOpen || !session.ActiveCamera) { readyAt = 0; return false; }
            var movement = session.Player as IMovementState;
            if (movement != null && (!movement.IsLocal || movement.InputPaused)) { readyAt = 0; return false; }
            return true;
        }

        void Begin()
        {
            if (!canvas) Build();
            course = GameObject.Find("Marina course entrance")?.transform;
            ReadInputs();
            var list = new System.Collections.Generic.List<int>();
            for (int i = 0; i < cards.Length; i++) if (vr || !cards[i].vrOnly) list.Add(i);
            order = list.ToArray();
            BuildDots();
            navArmed = false; skipHeld = 0; layoutCamera = null;
            Show(0);
        }

        void Stop(bool finished)
        {
            if (finished) { PlayerPrefs.SetInt(SeenKey + (vr ? "VR" : "Desktop"), 1); PlayerPrefs.Save(); }
            index = -1; readyAt = 0; skipHeld = 0;
            if (canvas) canvas.enabled = false;
        }

        void Show(int i)
        {
            index = i; shownAt = Time.unscaledTime;
            var card = cards[order[i]];
            titleText.text = card.title;
            bodyText.text = Describe(card);
            counterText.text = (i + 1) + " / " + order.Length;

            ConfigureInput(card);
            wall.gameObject.SetActive(card.motion == Motion.Climb);
            ledge.gameObject.SetActive(card.motion == Motion.Vault);
            speedA.gameObject.SetActive(card.motion == Motion.Sprint);
            speedB.gameObject.SetActive(card.motion == Motion.Sprint);
            moverImage.texture = CandyHudVisuals.Icon(card.motion == Motion.Turn ? CandyHudIcon.Turn :
                card.motion == Motion.Tablet ? CandyHudIcon.Menu : CandyHudIcon.Survivor);

            for (int d = 0; d < dots.Length; d++)
                dots[d].color = d < i ? CandyHudVisuals.Mint : d == i ? CandyHudCards.Accent : new Color(.80f, .72f, .90f);
            UpdateFooter();
            canvas.enabled = true;
        }

        void UpdateFooter()
        {
            footerText.text = vr
                ? "Trigger or eye-level pinch: tap Next  /  hold 0.6s Back  /  hold 1.5s Skip"
                : "Enter or →  Next       ←  Back       Backspace  Skip";
            if (vr && skipHeld >= .58f)
                footerText.text = "Release for BACK     •     Keep holding to SKIP";
        }

        // ---------- Animation ----------

        void Animate()
        {
            float age = Time.unscaledTime - shownAt;
            float pop = age < .2f ? Mathf.SmoothStep(.92f, 1, age / .2f) : 1;
            panel.localScale = Vector3.one * pop;
            group.alpha = Mathf.Clamp01(age / .15f);

            const float ground = -46;
            float t = Time.unscaledTime;
            var motion = cards[order[index]].motion;
            Vector2 at = new Vector2(0, ground + 26);
            float spin = 0, size = 1;
            switch (motion)
            {
                case Motion.Idle: case Motion.Style:
                    at.y += Mathf.Abs(Mathf.Sin(t * 2)) * 6; break;
                case Motion.Walk:
                    at.x = Mathf.Lerp(-80, 80, Mathf.PingPong(t * .45f, 1)); at.y += Mathf.Abs(Mathf.Sin(t * 7)) * 4; break;
                case Motion.Sprint:
                {
                    float x = Mathf.Repeat(t * .9f, 1);
                    at.x = Mathf.Lerp(-90, 90, x); at.y += Mathf.Abs(Mathf.Sin(t * 13)) * 5;
                    speedA.anchoredPosition = new Vector2(at.x - 40, at.y + 8);
                    speedB.anchoredPosition = new Vector2(at.x - 52, at.y - 8);
                    break;
                }
                case Motion.Turn:
                    spin = Mathf.Sin(t * 1.6f) * 70; break;
                case Motion.Jump:
                    at.y += Mathf.Abs(Mathf.Sin(t * 2.6f)) * 64; break;
                case Motion.Vault:
                {
                    float c = Mathf.Repeat(t / 2.6f, 1);
                    if (c < .4f) at.x = Mathf.Lerp(-90, -10, c / .4f);
                    else if (c < .7f) { float k = (c - .4f) / .3f; at.x = Mathf.Lerp(-10, 50, k); at.y += Mathf.Lerp(0, 46, k) + Mathf.Sin(k * Mathf.PI) * 30; }
                    else { at.x = 50; at.y += 46; }
                    break;
                }
                case Motion.Climb:
                {
                    float c = Mathf.Repeat(t / 2.8f, 1);
                    at.x = 16;
                    at.y += c < .8f ? Mathf.Lerp(0, 92, c / .8f) + Mathf.Abs(Mathf.Sin(t * 6)) * 3 : 92;
                    break;
                }
                case Motion.Tablet:
                    at.y = ground + 46; size = 1 + Mathf.Abs(Mathf.Sin(t * 2.4f)) * .18f; break;
            }
            mover.anchoredPosition = at;
            mover.localRotation = Quaternion.Euler(0, 0, spin);
            mover.localScale = Vector3.one * size;

            AnimateInput(motion, age);
        }

        // ---------- Building the card ----------

        void Layout(ISessionInfo session)
        {
            var view = session.ActiveCamera;
            if (layoutCamera == view && layoutVR == session.IsVR) return;
            layoutCamera = view; layoutVR = session.IsVR;
            CandyHudLayout.Configure(canvas, transform, view, layoutVR);
            // The close-up tour must draw in front of the world-space terminal and spectator screens.
            canvas.overrideSorting = layoutVR;
            canvas.sortingOrder = layoutVR ? 350 : 30;
        }

        void Build()
        {
            var go = new GameObject("Movement tutorial", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(CanvasScaler));
            go.transform.SetParent(transform, false);
            canvas = go.GetComponent<Canvas>(); canvas.sortingOrder = 30;
            group = go.GetComponent<CanvasGroup>(); group.blocksRaycasts = false; group.interactable = false;

            panel = Box(go.transform, new Vector2(720, 420), new Vector2(0, 60), CandyHudCards.Background, true);

            titleText = Label(panel, "", new Vector2(640, 46), new Vector2(0, 168), 32, TextAnchor.MiddleCenter);
            titleText.fontStyle = FontStyle.Bold;
            counterText = Label(panel, "", new Vector2(90, 26), new Vector2(300, 182), 16, TextAnchor.MiddleRight);
            counterText.color = CandyHudCards.Accent;

            // Left: the animated move.
            stage = Box(panel, new Vector2(300, 220), new Vector2(-180, 10), new Color(.25f, .17f, .38f, .95f), false);
            var groundBar = Box(stage, new Vector2(270, 8), new Vector2(0, -50), new Color(.78f, .64f, 1f), false);
            groundBar.name = "Ground";
            wall = Box(stage, new Vector2(26, 150), new Vector2(54, 25), new Color(.62f, .48f, .80f), false);
            ledge = Box(stage, new Vector2(110, 46), new Vector2(80, -23), new Color(.62f, .48f, .80f), false);
            speedA = Box(stage, new Vector2(34, 5), Vector2.zero, new Color(.35f, 1, .77f, .8f), false);
            speedB = Box(stage, new Vector2(24, 5), Vector2.zero, new Color(.35f, 1, .77f, .6f), false);
            var moverGo = new GameObject("Mover", typeof(RectTransform), typeof(RawImage));
            moverGo.transform.SetParent(stage, false);
            moverImage = moverGo.GetComponent<RawImage>(); moverImage.color = CandyHudVisuals.Mint; moverImage.raycastTarget = false;
            mover = moverImage.rectTransform; mover.sizeDelta = new Vector2(52, 52);

            // Right: what you press.
            var controls = new GameObject("Controls", typeof(RectTransform)).GetComponent<RectTransform>();
            controls.SetParent(panel, false); controls.sizeDelta = new Vector2(340, 220); controls.anchoredPosition = new Vector2(170, 10);
            BuildInput(controls);

            bodyText = Label(panel, "", new Vector2(660, 78), new Vector2(0, -136), 19, TextAnchor.MiddleCenter);
            footerText = Label(panel, "", new Vector2(660, 24), new Vector2(0, -192), 15, TextAnchor.MiddleCenter);
            footerText.color = CandyHudCards.Accent;
            canvas.enabled = false;
        }

        void BuildDots()
        {
            foreach (var dot in dots) if (dot) Destroy(dot.gameObject);
            dots = new Image[order.Length];
            float gap = 18, start = -(order.Length - 1) * gap * .5f;
            for (int d = 0; d < dots.Length; d++)
            {
                var r = Box(panel, new Vector2(10, 10), new Vector2(start + d * gap, 140), Color.white, true);
                dots[d] = r.GetComponent<Image>();
            }
        }

        static RectTransform Box(Transform parent, Vector2 size, Vector2 position, Color color, bool rounded)
        {
            var go = new GameObject("Tutorial box", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color; image.raycastTarget = false;
            if (rounded) { image.sprite = CandyHudVisuals.Pill; image.type = Image.Type.Sliced; }
            var r = image.rectTransform; r.sizeDelta = size; r.anchoredPosition = position;
            return r;
        }

        static Text Label(Transform parent, string value, Vector2 size, Vector2 position, int fontSize, TextAnchor anchor)
        {
            var go = new GameObject("Tutorial text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value; text.fontSize = fontSize; text.alignment = anchor; text.color = CandyHudCards.Ink;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var r = text.rectTransform; r.sizeDelta = size; r.anchoredPosition = position;
            return text;
        }
    }
}
