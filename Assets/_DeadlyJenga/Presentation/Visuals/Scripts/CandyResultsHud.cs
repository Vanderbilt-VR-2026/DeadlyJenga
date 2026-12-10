using System;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    public sealed class CandyResultsHud : MonoBehaviour
    {
        const int FullPage = 5, SplitPage = 5, PortraitSize = 74;
        const float XrResultsDistance = 1.3f;
        static readonly Color Ink = new Color(.075f, .049f, .17f, .99f);
        static readonly Color Gold = new Color(1f, .81f, .43f);
        static readonly Color Lavender = new Color(.69f, .62f, .91f);
        static readonly Color Mint = new Color(.58f, 1f, .83f);
        sealed class Row
        {
            public Image background, accent, rankPlate;
            public Text rank, name, stats, initial;
            public RawImage portrait;
        }

        readonly Row[] primary = new Row[FullPage], secondary = new Row[SplitPage];
        readonly Image[] buttons = new Image[4];
        readonly Text[] labels = new Text[4];
        readonly BoxCollider[] targets = new BoxCollider[4];
        MatchPlayerFrame[] sorted = Array.Empty<MatchPlayerFrame>(), infectors = Array.Empty<MatchPlayerFrame>();
        Canvas canvas;
        RectTransform resultsPanel;
        CanvasGroup resultsReveal;
        RawImage modeArt;
        float revealAt;
        GameModeKind? shownMode;
        Text title, summary, roomCode, primaryHeading, secondaryHeading, paging;
        CandyScorePortraits portraits;
        CandyScorePodium podium;
        IMatchRuntime owner;
        MatchFrame rankedFrame;
        int rankedRevision, page, infectionPage;
        bool visible, wasVr, split, rankedCurated, modalHidden, announcedRoundEnd;
        Camera camera;
        ISessionInfo source;
        Vector3 openingForward;
        readonly InputAction selectLeft=MenuAim.SelectAction("Results left select",true);
        readonly InputAction selectRight=MenuAim.SelectAction("Results right select",false);
        LineRenderer resultsBeam;
        Image resultsReticle;
        bool releaseResultsSelect,inputFocused=true;

        void OnEnable(){selectLeft.Enable();selectRight.Enable();}

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen() => GameEvents.SessionStarted += go =>
        {
            if (!go.GetComponent<CandyResultsHud>()) go.AddComponent<CandyResultsHud>();
        };

        void Awake() => source = GetComponent<ISessionInfo>();

        void Update()
        {
            if(resultsBeam)resultsBeam.enabled=false;
            if(resultsReticle)resultsReticle.gameObject.SetActive(false);
            var match = MatchRuntime.Current;
            var session = Services.Session;
            var frame = match?.Frame;
            if (ReferenceEquals(session, source))
            {
                LobbyLastRoundBoard.Observe(match, session);
                // Q83: GAME OVER plays when the round ends (Victory), not five seconds later at Results.
                bool ended = frame?.phase == RoundPhase.Victory || frame?.phase == RoundPhase.Results;
                if (ended && !announcedRoundEnd && session?.ActiveCamera)
                {
                    CandyDeathOverlay.ShowGameOver(session);
                    announcedRoundEnd = true;
                }
                else if (!ended) announcedRoundEnd = false;
            }
            bool show = frame?.phase == RoundPhase.Results && session != null && !CandyDeathOverlay.GameOverActive && !CandyDeathOverlay.GameplayHudHidden
                && (session as ILobbyMatchVisitControls)?.VisitingLobby != true;
            if (!show)
            {
                visible = false;
                modalHidden = false;
                rankedFrame = null;
                podium?.Hide();
                if (canvas) canvas.gameObject.SetActive(false);
                return;
            }

            bool modal = CandyComfortPanel.Showing(session) || CharacterPicker.Showing(session)
                || CandyWildlifePanel.Showing(session) || GameExperiencePanel.Showing(session);
            if (modal || modalHidden)
            {
                modalHidden = modal;
                if (canvas) canvas.gameObject.SetActive(false);
                return;
            }
            if (!canvas) Build();
            var eye = session.ActiveCamera;
            bool opening = !visible || owner != match;
            if (opening)
            {
                owner = match;
                revealAt = Time.unscaledTime;
                page = infectionPage = 0;
                rankedFrame = null;
                releaseResultsSelect=true;
                session.SetMenu(true);
            }
            if (opening || eye != camera || wasVr != session.IsVR)
            {
                camera = eye;
                wasVr = session.IsVR;
                CandyHudLayout.Configure(canvas, transform, eye, wasVr);
                var forward = eye ? Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up) : Vector3.forward;
                openingForward = forward.sqrMagnitude > .01f ? forward.normalized : Vector3.forward;
                foreach (var target in targets) target.enabled = wasVr;
                if(wasVr)
                {
                    if(!resultsReticle)resultsReticle=MenuAim.CreateReticle(canvas.transform);
                    MenuAim.PresentInForeground(canvas.transform);
                }
            }

            visible = true;
            canvas.gameObject.SetActive(true);
            canvas.enabled = !wasVr || eye;
            if (wasVr && eye)
            {
                var rect = (RectTransform)canvas.transform;
                if (rect.parent != transform)
                {
                    // The shared filter writes camera-local offsets. This panel uses world-space placement.
                    if (rect.TryGetComponent<CandyHudShakeFilter>(out var filter)) filter.Unbind();
                    rect.SetParent(transform, false);
                }
                rect.sizeDelta = CandyHudLayout.ReferenceSize;
                rect.SetPositionAndRotation(eye.transform.position + openingForward * XrResultsDistance,
                    Quaternion.LookRotation(openingForward, Vector3.up));
                rect.localScale = Vector3.one * .0015f;
            }

            var participants = CandyMatchHud.StandingsParticipants(frame, session as IGameExperienceControls, out bool curated);
            if (rankedFrame != frame || rankedRevision != frame.revision || rankedCurated != curated)
            {
                rankedFrame = frame;
                rankedCurated = curated;
                rankedRevision = frame.revision;
                split = frame.rules.mode == GameModeKind.Infection;
                sorted = Rank(participants, split);
                infectors = split ? Rank(participants, true, true) : Array.Empty<MatchPlayerFrame>();
                page = Mathf.Min(page, Pages(sorted.Length, PageSize) - 1);
                infectionPage = Mathf.Min(infectionPage, Pages(infectors.Length, SplitPage) - 1);
            }

            float reveal = Mathf.SmoothStep(0, 1, (Time.unscaledTime - revealAt) / .32f);
            resultsReveal.alpha = reveal;
            resultsPanel.anchoredPosition = Vector2.down * (wasVr ? 0 : 15 * (1 - reveal));
            Draw(match, frame);
            if (canvas.enabled) podium.Draw();
            var flow = session as IGameExperienceControls;
            bool curatedReturn = flow?.ProfileId?.StartsWith("play:", StringComparison.Ordinal) == true;
            buttons[0].gameObject.SetActive(!curatedReturn);
            buttons[1].rectTransform.anchoredPosition = new Vector2(curatedReturn ? 0 : 246, -294);
            labels[1].text = curatedReturn ? CuratedReturnLabel(flow) :
                MultiplayerPanel.LobbyAction(session.Multiplayer).ToUpperInvariant();
            string code = MultiplayerPanel.JoinCode(session.Multiplayer);
            roomCode.text = code.Length > 0 ? "JOIN CODE   " + code + (wasVr ? "" : "   ·   COPY") : "";
            if(!inputFocused||MenuAim.InputConsumed){releaseResultsSelect=true;return;}
            var mouse = Mouse.current;
            bool pad=MenuGamepad.UsingPointer;
            Vector2 screen=pad?MenuGamepad.Position:mouse?.position.ReadValue()??Vector2.zero;
            bool desktopPressed=pad?MenuGamepad.Pressed:mouse?.leftButton.wasPressedThisFrame==true;
            if(!wasVr&&releaseResultsSelect)
            {
                desktopPressed=false;
                if(!MenuGamepad.Held&&mouse?.leftButton.isPressed!=true)releaseResultsSelect=false;
            }
            if(MenuAim.InputConsumed)desktopPressed=false;
            if(!wasVr&&pad&&RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform,screen,null,out var localPoint))
            {
                if(!resultsReticle)resultsReticle=MenuAim.CreateReticle(canvas.transform);
                MenuGamepad.PresentPointer(resultsReticle,localPoint);
            }
            if (!wasVr && code.Length > 0 && desktopPressed
                && RectTransformUtility.RectangleContainsScreenPoint(roomCode.rectTransform, screen))
                GUIUtility.systemCopyBuffer = code;
            Ray ray=default;
            bool pressed=false,tracked=false;
            if(wasVr&&eye)
            {
                bool left=session.Player?.gameObject.GetComponent<IBlasterControls>()?.LeftHanded==true;
                ray=MenuAim.ResolveSelect(eye,eye.transform.parent,left,selectLeft,selectRight,
                    session.MenuSelectPressed,out pressed,out tracked);
                if(releaseResultsSelect)
                {
                    if(!selectLeft.IsPressed()&&!selectRight.IsPressed()&&!session.MenuSelectPressed)releaseResultsSelect=false;
                    pressed=false;
                }
                if(MenuAim.InputConsumed)pressed=false;
                PresentResultsPointer(ray,tracked,false);
            }
            for (int i = 0; i < targets.Length; i++)
            {
                bool enabled = i == 0 ? !curatedReturn && CanStartRound(match.Authority, flow) : i == 1 ||
                    (split ? i == 2 ? Pages(sorted.Length, PageSize) > 1 : Pages(infectors.Length, SplitPage) > 1
                    : i == 2 ? page > 0 : page + 1 < Pages(sorted.Length, PageSize));
                RaycastHit hit=default;
                bool hovered = enabled && (wasVr
                    ? tracked && targets[i].Raycast(ray, out hit, 4)
                    : (pad||mouse!=null) && RectTransformUtility.RectangleContainsScreenPoint(buttons[i].rectTransform, screen));
                buttons[i].color = !enabled ? new Color(.16f, .13f, .25f) : i == 1 ?
                    (hovered ? Color.white : Mint) : hovered ? new Color(.35f, .26f, .55f) : new Color(.23f, .17f, .38f);
                labels[i].color = enabled ? (i == 1 ? Ink : Color.white) : Lavender;
                if(hovered&&wasVr)
                {
                    PresentResultsPointer(ray,tracked,true);
                }
                if (hovered && (wasVr ? pressed : desktopPressed))
                {
                    MenuAim.Consume();
                    Act(i);
                    break;
                }
            }
        }

        void PresentResultsPointer(Ray ray,bool tracked,bool actionable)
        {
            bool show=wasVr&&tracked&&inputFocused&&canvas&&canvas.gameObject.activeInHierarchy&&!MenuAim.InputConsumed;
            Vector3 point=default;
            show=show&&MenuAim.TryPoint(ray,(RectTransform)canvas.transform,4,out _,out point);
            if(show&&!resultsReticle)resultsReticle=MenuAim.CreateReticle(canvas.transform);
            MenuAim.Present(resultsReticle,point,show,actionable);
            MenuAim.PresentBeam(ref resultsBeam,transform,ray,point-ray.direction*.006f,show,actionable);
        }

        int PageSize => split ? SplitPage : FullPage;
        internal static MatchPlayerFrame[] Rank(System.Collections.Generic.IEnumerable<MatchPlayerFrame> players, bool split, bool infections = false)
            => players.OrderByDescending(p => infections ? p.infections : split ? p.survivalSeconds : p.metric)
                .ThenBy(p => p.id, StringComparer.Ordinal).ToArray();

        internal static string RankStats(MatchPlayerFrame player, GameModeKind mode, bool infections)
            => infections ? player.infections + " infected" : mode == GameModeKind.Infection
                ? player.survivalSeconds.ToString("0.0") + "s survived" : CandyHudContent.ResultStats(player, mode);
        static int Pages(int count, int size) => Mathf.Max(1, (count + size - 1) / size);

        internal static bool CanStartRound(bool authority, IGameExperienceControls controls)
            => controls?.Experience == GameExperience.Game ? controls.CanConfigureExperience : authority;

        internal static string NextRoundLabel(bool authority, IGameExperienceControls controls)
        {
            if (controls?.Experience==GameExperience.Game&&controls.AutomaticRounds&&
                controls.GamePhase==RoomGamePhase.Results)
                return "NEXT LOBBY IN "+Mathf.CeilToInt(controls.CountdownSeconds)+" S";
            if (CanStartRound(authority, controls)) return "STAY / NEXT ROUND";
            return controls?.Experience == GameExperience.Game ? "STAY · WAIT FOR ROOM LEADER" : "STAY · WAIT FOR HOST";
        }

        static string CuratedReturnLabel(IGameExperienceControls controls)
        {
            if (controls.GamePhase == RoomGamePhase.LoadingLobby) return "RETURNING TO MARINA…";
            if (controls.GamePhase == RoomGamePhase.Results && controls.AutomaticRounds)
                return $"RETURN TO MARINA · {Mathf.Max(0, Mathf.CeilToInt(controls.CountdownSeconds))} S";
            return "RETURN TO MARINA";
        }

        void Act(int index)
        {
            var match = MatchRuntime.Current;
            var session = Services.Session;
            if (match == null || session == null) return;
            switch (index)
            {
                case 0: if (CanStartRound(match.Authority, session as IGameExperienceControls)) { match.StartRound(); session.SetMenu(false); } break;
                case 1: match.ReturnToLobby(); break;
                case 2: page = split ? (page + 1) % Pages(sorted.Length, PageSize) : page - 1; break;
                case 3:
                    if (split) infectionPage = (infectionPage + 1) % Pages(infectors.Length, SplitPage);
                    else page++;
                    break;
            }
        }

        void Draw(IMatchRuntime match, MatchFrame frame)
        {
            if (shownMode != frame.rules.mode)
            {
                shownMode = frame.rules.mode;
                modeArt.texture = CandyModeArtwork.Intro(frame.rules.mode);
                modeArt.enabled = modeArt.texture;
            }
            title.text = string.IsNullOrEmpty(frame.winner) ? "ROUND COMPLETE"
                : CandyHudContent.Safe(frame.winner).ToUpperInvariant() + (frame.winner == "Draw" ? "" : " WINS");
            int own = Array.FindIndex(sorted, player => player.id == match.LocalActorId);
            var local = frame.players.FirstOrDefault(player => player.id == match.LocalActorId);
            string place = CandyMatchHud.StandingsPlace(local, own, rankedCurated);
            summary.text = CandyHudContent.Mode(frame.rules.mode) + "  ·  " + CandyHudContent.Safe(frame.metricLabel)
                + "  ·  " + CandyMatchHud.StandingsCount(sorted.Length, rankedCurated)
                + (place.Length > 0 ? "  ·  " + place : "");
            bool showPodium = frame.rules.mode != GameModeKind.MurderMystery && sorted.Length > 0;
            float standingsX = showPodium ? -202 : 0;
            primaryHeading.text = split ? "LONGEST SURVIVORS" : "FINAL STANDINGS";
            primaryHeading.rectTransform.anchoredPosition = new Vector2(standingsX - (split ? 200 : 0), 196);
            secondaryHeading.rectTransform.anchoredPosition = new Vector2(standingsX + 200, 196);
            secondaryHeading.gameObject.SetActive(split);
            secondaryHeading.text = "SURVIVORS INFECTED";
            DrawRows(primary, sorted, page, PageSize, standingsX - (split ? 200 : 0), split ? 380 : 780, match, frame.rules.mode, false);
            DrawRows(secondary, infectors, infectionPage, split ? SplitPage : 0, standingsX + 200, 380, match, frame.rules.mode, true);
            podium.SetPlayers(match, sorted, showPodium && canvas.enabled);
            paging.rectTransform.anchoredPosition = new Vector2(standingsX, -232);
            buttons[2].rectTransform.anchoredPosition = new Vector2(standingsX - 290, -232);
            buttons[3].rectTransform.anchoredPosition = new Vector2(standingsX + 290, -232);
            paging.text = split
                ? $"Survivors {page + 1} / {Pages(sorted.Length, PageSize)}    ·    Infections {infectionPage + 1} / {Pages(infectors.Length, SplitPage)}"
                : $"Page {page + 1} / {Pages(sorted.Length, PageSize)}";
            labels[0].text = NextRoundLabel(match.Authority, Services.Session as IGameExperienceControls);
            labels[2].text = split ? "NEXT SURVIVORS" : "PREVIOUS";
            labels[3].text = split ? "NEXT INFECTORS" : "NEXT";
        }

        void DrawRows(Row[] pool, MatchPlayerFrame[] players, int selectedPage, int pageSize, float x, float width,
            IMatchRuntime match, GameModeKind mode, bool infections)
        {
            for (int i = 0; i < pool.Length; i++)
            {
                var row = pool[i];
                int rank = selectedPage * pageSize + i;
                bool show = i < pageSize && rank < players.Length;
                row.background.gameObject.SetActive(show);
                if (!show) continue;
                var player = players[rank];
                bool own = player.id == match.LocalActorId;
                var rect = row.background.rectTransform;
                rect.sizeDelta = new Vector2(width, 74);
                rect.anchoredPosition = new Vector2(x, 140 - i * 78);
                Color placement = rank == 0 ? Gold : rank == 1 ? Lavender : rank == 2 ? new Color(.96f, .59f, .45f) : new Color(.46f, .37f, .65f);
                row.background.color = own ? new Color(.12f, .29f, .32f) :
                    i % 2 == 0 ? new Color(.16f, .111f, .29f) : new Color(.13f, .093f, .24f);
                row.accent.color = own ? Mint : placement;
                row.rankPlate.color = rank < 3 ? placement : new Color(.25f, .19f, .39f);
                row.rank.color = rank < 3 ? Ink : Color.white;
                row.rank.text = (rank + 1).ToString();

                row.name.color = own ? Mint : Color.white;
                float nameWidth = width - 140;
                row.name.rectTransform.sizeDelta = new Vector2(nameWidth, 36);
                row.name.rectTransform.anchoredPosition = new Vector2(120 + nameWidth * .5f, 16);
                portraits.SetName(row.name, (own ? "YOU · " : "") + player.name);
                float statsWidth = width - 140;
                row.stats.rectTransform.sizeDelta = new Vector2(statsWidth, 26);
                row.stats.rectTransform.anchoredPosition = new Vector2(-width + 120 + statsWidth * .5f, -19);
                row.stats.resizeTextForBestFit = true;
                row.stats.resizeTextMinSize = 18;
                row.stats.resizeTextMaxSize = 20;
                row.stats.alignment = TextAnchor.MiddleLeft;
                row.stats.text = RankStats(player, mode, infections);
                CandyScorePortraits.Show(row.portrait, row.initial, portraits.Get(match, player), player);
            }
        }

        void Build()
        {
            var root = new GameObject("Visual - round results", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(transform, false);
            root.layer = 5;
            canvas = root.GetComponent<Canvas>();
            canvas.sortingOrder = 80;
            portraits = CandyScorePortraits.For(gameObject);
            resultsPanel = Panel("Results frame", root.transform, new Vector2(1228, 688), Vector2.zero, new Color(.43f, .34f, .63f)).rectTransform;
            resultsReveal = resultsPanel.gameObject.AddComponent<CanvasGroup>();
            resultsReveal.blocksRaycasts = false;
            var panel = Panel("Results panel", resultsPanel, new Vector2(1220, 680), Vector2.zero, Ink).transform;
            Panel("Winner banner", panel, new Vector2(1190, 102), new Vector2(0, 275), new Color(.22f, .15f, .37f));
            Panel("Winner accent", panel, new Vector2(160, 4), new Vector2(0, 319), Gold);
            modeArt = new GameObject("Mode artwork", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            modeArt.transform.SetParent(panel, false);
            modeArt.gameObject.layer = 5;
            modeArt.raycastTarget = false;
            modeArt.rectTransform.sizeDelta = new Vector2(128, 72);
            modeArt.rectTransform.anchoredPosition = new Vector2(-503, 275);
            podium = new CandyScorePodium(transform, panel, new Vector2(405, -5));
            title = Label("Winner", panel, new Vector2(846, 57), new Vector2(34, 286), 47);
            title.resizeTextForBestFit=true;title.resizeTextMinSize=27;title.resizeTextMaxSize=47;
            title.color = Gold;
            summary = Label("Mode and local rank", panel, new Vector2(846, 29), new Vector2(34, 246), 21);
            summary.color = Color.white;
            Panel("Results footer", panel, new Vector2(1184, 84), new Vector2(0, -290), new Color(.12f, .082f, .23f));
            roomCode = Label("Join code", panel, new Vector2(780, 26), new Vector2(-202, 224), 18);
            roomCode.color = Mint;
            primaryHeading = Label("Standings heading", panel, new Vector2(380, 28), new Vector2(0, 196), 19);
            secondaryHeading = Label("Infection heading", panel, new Vector2(380, 28), new Vector2(200, 196), 19);
            for (int i = 0; i < primary.Length; i++) primary[i] = BuildRow(panel);
            for (int i = 0; i < secondary.Length; i++) secondary[i] = BuildRow(panel);

            paging = Label("Page count", panel, new Vector2(360, 34), new Vector2(-202, -232), 18);
            string[] names = { "STAY / NEXT ROUND", "RETURN TO LOBBY", "PREVIOUS", "NEXT" };
            for (int i = 0; i < buttons.Length; i++)
            {
                Vector2 size = i < 2 ? new Vector2(474, 61) : new Vector2(194, 36);
                Vector2 position = i < 2 ? new Vector2(i == 0 ? -246 : 246, -294) : new Vector2(i == 2 ? -492 : 88, -232);
                buttons[i] = Panel(names[i], panel, size, position, Ink);
                labels[i] = Label(names[i], buttons[i].transform, size, Vector2.zero, i < 2 ? 23 : 16);
                labels[i].text = names[i];
                targets[i] = buttons[i].gameObject.AddComponent<BoxCollider>();
                targets[i].isTrigger = true;
                targets[i].size = new Vector3(size.x, size.y, 1);
            }
            TerminalUiStyle.Apply(root.transform);
        }

        static Row BuildRow(Transform parent)
        {
            var background = Panel("Score row", parent, new Vector2(780, 80), Vector2.zero, Ink);
            var row = background.transform;
            var accent = Panel("Row accent", row, new Vector2(5, 48), new Vector2(6, 0), Mint);
            Anchor(accent.rectTransform, 0);
            var rankPlate = Panel("Rank badge", row, new Vector2(34, 34), new Vector2(28, 0), Lavender);
            Anchor(rankPlate.rectTransform, 0);
            var rank = Label("Rank", rankPlate.transform, new Vector2(34, 34), Vector2.zero, 21);
            var portraitObject = new GameObject("Avatar portrait", typeof(RectTransform), typeof(RawImage));
            portraitObject.transform.SetParent(row, false);
            portraitObject.layer = 5;
            var portrait = portraitObject.GetComponent<RawImage>();
            portrait.raycastTarget = false;
            portrait.rectTransform.sizeDelta = Vector2.one * PortraitSize;
            portrait.rectTransform.anchoredPosition = new Vector2(77, 0);
            Anchor(portrait.rectTransform, 0);
            var initial = Label("Initial", portrait.transform, Vector2.one * PortraitSize, Vector2.zero, 36);
            var name = Label("Player name", row, new Vector2(420, 32), new Vector2(316, 0), 26);
            Anchor(name.rectTransform, 0);
            name.alignment = TextAnchor.MiddleLeft;
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            var stats = Label("Mode stats", row, new Vector2(410, 26), new Vector2(-219, 0), 20);
            Anchor(stats.rectTransform, 1);
            stats.alignment = TextAnchor.MiddleRight;
            stats.color = Lavender;
            return new Row { background = background, accent = accent, rankPlate = rankPlate, rank = rank, name = name, stats = stats, portrait = portrait, initial = initial };
        }

        static void Anchor(RectTransform rect, float x) => rect.anchorMin = rect.anchorMax = new Vector2(x, .5f);

        internal static Image Panel(string name, Transform parent, Vector2 size, Vector2 position, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.layer = 5;
            var panel = go.GetComponent<Image>();
            panel.sprite = CandyHudVisuals.Pill;
            panel.type = Image.Type.Sliced;
            panel.color = color;
            panel.raycastTarget = false;
            panel.rectTransform.sizeDelta = size;
            panel.rectTransform.anchoredPosition = position;
            return panel;
        }

        internal static Text Label(string name, Transform parent, Vector2 size, Vector2 position, int fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            go.layer = 5;
            var label = go.GetComponent<Text>();
            label.font = Resources.Load<Font>("Fonts/Fredoka-Bold") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = fontSize;
            label.fontStyle = FontStyle.Normal;
            label.supportRichText = false;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.rectTransform.sizeDelta = size;
            label.rectTransform.anchoredPosition = position;
            return label;
        }

        void OnApplicationFocus(bool focused){inputFocused=focused;releaseResultsSelect=true;if(!focused){if(resultsBeam)resultsBeam.enabled=false;if(resultsReticle)resultsReticle.gameObject.SetActive(false);}}

        void OnDisable() { selectLeft.Disable();selectRight.Disable();if(resultsBeam)resultsBeam.enabled=false;visible = false; podium?.Hide(); if (canvas) canvas.gameObject.SetActive(false); }
        void OnDestroy() { selectLeft.Dispose();selectRight.Dispose();podium?.Dispose(); if (canvas) Destroy(canvas.gameObject); }
    }
}
