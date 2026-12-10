using System;
using System.Collections.Generic;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.CandyArt.Marina
{
    // The Play lobby's menu on the cinema terminal (Q102). One huge random PLAY button, a smaller CUSTOM PLAY
    // (PvP modes and maps, Disaster Survival maps), BACK buttons, and a STOP AUTO PLAY screen while a
    // cycle runs. The rules live in GameSession (IPlayMenuControls); these buttons only call it.
    public sealed partial class MarinaScreen
    {
        enum PlayPage { Start, Custom, Pvp, PvpMaps, Survival, Running }
        const int MapSlots = 12, ModeSlots = 4, SurvivalSlots = 6;
        IPlayMenuControls play;
        PlayPage playPage;
        string playMode = "";
        readonly Dictionary<PlayPage, RectTransform> playPages = new();
        readonly LobbyOption[] pvpModeChoices = new LobbyOption[ModeSlots];
        readonly LobbyOption[] pvpMapChoices = new LobbyOption[MapSlots], survivalMapChoices = new LobbyOption[SurvivalSlots];
        readonly RectTransform[] pvpModeButtons = new RectTransform[ModeSlots];
        readonly RectTransform[] pvpMapButtons = new RectTransform[MapSlots], survivalMapButtons = new RectTransform[SurvivalSlots];
        readonly Text[] pvpModeLabels = new Text[ModeSlots], pvpMapLabels = new Text[MapSlots], survivalMapLabels = new Text[SurvivalSlots];
        readonly RawImage[] pvpModePictures = new RawImage[ModeSlots];
        readonly RawImage[] pvpMapPictures = new RawImage[MapSlots], survivalMapPictures = new RawImage[SurvivalSlots];
        RectTransform survivalPrev, survivalNext;
        Text survivalPageLabel;
        int survivalPage;
        Text autoSubtitle, pvpSubtitle, runningNext, runningTime, runningHint, stopLabel;
        Text runningLastResult;
        CanvasGroup runningPreview, runningResult;
        RawImage runningModeArt, runningMapArt;
        string runningArtProfile;
        float runningResultUntil;
        int shownResultRevision;

        // What the menu is showing; checks and captures read it.
        public string PlayPageName => play != null && play.PlayMenuActive && playPages.Count > 0 ? playPage.ToString() : "";

        void BuildPlayMenu()
        {
            play = lobby as IPlayMenuControls;
            if (play == null) return;

            var start = PlayPageRoot(PlayPage.Start);
            var auto = Button("play-auto", new Vector2(0, 22), new Vector2(580, 116), Coral, () => play.StartAutoPlay(PlayScope.Everything),
                () => play.CanChoosePlay, start);
            var playFace = auto.GetComponent<Image>();
            playFace.sprite = CandyHudVisuals.GlossyPlayFace(false);
            playFace.type = Image.Type.Simple;
            var arrow = new GameObject("Marina · play arrow", typeof(RectTransform), typeof(CanvasRenderer), typeof(LobbyTerminalGlyph));
            arrow.layer = auto.gameObject.layer;
            arrow.transform.SetParent(auto, false);
            var playIcon = arrow.GetComponent<LobbyTerminalGlyph>();
            playIcon.symbol = LobbyTerminalGlyph.Symbol.Play;
            playIcon.raycastTarget = false;
            playIcon.rectTransform.anchoredPosition = new Vector2(-118, 0);
            playIcon.rectTransform.sizeDelta = new Vector2(63, 63);
            playIcon.UseVertexMesh();
            targets.Find(target => target.id == "play-auto").glyph = playIcon;
            ActionText("PLAY", new Vector2(268, 86), 72, auto).rectTransform.anchoredPosition = new Vector2(42, 0);
            autoSubtitle = Text("Team Deathmatch · Obstacle Circuit", new Vector2(0, -54), new Vector2(540, 26), 20, start);
            autoSubtitle.color = Cream;
            var custom = Button("play-custom", new Vector2(0, -112), new Vector2(300, 46), Lilac, () => OpenPlayPage(PlayPage.Custom),
                () => play.CanChoosePlay, start);
            ActionText("CUSTOM PLAY", new Vector2(280, 42), 26, custom);

            var choose = PlayPageRoot(PlayPage.Custom);
            var pvp = Button("play-pvp", new Vector2(-170, -3), new Vector2(320, 184), ProjectionInk, () => OpenPlayPage(PlayPage.Pvp),
                () => play.CanChoosePlay && play.PlayPvpModes.Count > 0, choose);
            BuildFamilyArt(pvp, "PvP family art", CandyModeArtwork.Lobby("vip"), Lilac);
            ActionText("PvP", new Vector2(286, 33), 27, pvp).rectTransform.anchoredPosition = new Vector2(0, -40);
            pvpSubtitle = Text("", new Vector2(0, -63), new Vector2(300, 23), 14, pvp);
            var survival = Button("play-survival", new Vector2(170, -3), new Vector2(320, 184), ProjectionInk, () => OpenPlayPage(PlayPage.Survival),
                () => play.CanChoosePlay && play.PlayMaps(play.PlaySurvivalMode).Count > 0, choose);
            BuildFamilyArt(survival, "Disaster Survival family art", CandyModeArtwork.Intro(GameModeKind.Survival), Mint);
            ActionText("DISASTER SURVIVAL", new Vector2(296, 33), 27, survival).rectTransform.anchoredPosition = new Vector2(0, -40);
            Text("Outlast the disasters", new Vector2(0, -63), new Vector2(296, 23), 15, survival);
            PlayBack("play-back-custom", choose, PlayPage.Start);

            var pvpPage = PlayPageRoot(PlayPage.Pvp);
            var autoPvp = Button("play-auto-pvp", new Vector2(0, 46), new Vector2(520, 80), Coral, () => play.StartAutoPlay(PlayScope.Pvp),
                () => play.CanChoosePlay, pvpPage);
            ActionText("AUTO PLAY / RANDOM", new Vector2(500, 48), 40, autoPvp).rectTransform.anchoredPosition = new Vector2(0, 8);
            Text("random PvP mode and map, every round", new Vector2(0, -24), new Vector2(480, 22), 16, autoPvp).color = Plum;
            for (int i = 0; i < ModeSlots; i++)
            {
                int slot = i;
                pvpModeButtons[i] = Button("play-pvp-mode-" + i, new Vector2(0, -48), new Vector2(240, 64), Lilac,
                    () => { if (pvpModeChoices[slot] != null) { playMode = pvpModeChoices[slot].id; OpenPlayPage(PlayPage.PvpMaps); } },
                    () => play.CanChoosePlay && pvpModeChoices[slot] != null, pvpPage);
                pvpModePictures[i] = LiveImage(pvpModeButtons[i], Vector2.zero, new Vector2(52, 52));
                pvpModePictures[i].name = "Mode picture";
                pvpModeLabels[i] = ActionText("", new Vector2(226, 56), 28, pvpModeButtons[i]);
            }
            PlayBack("play-back-pvp", pvpPage, PlayPage.Custom);

            var pvpMaps = PlayPageRoot(PlayPage.PvpMaps);
            MapGrid(pvpMaps, "play-pvp-map-", pvpMapButtons, pvpMapLabels, pvpMapChoices, 54, () => playMode);
            PlayBack("play-back-pvp-maps", pvpMaps, PlayPage.Pvp);

            var survivalRoot = PlayPageRoot(PlayPage.Survival);
            var autoSurvival = Button("play-auto-survival", new Vector2(0, 64), new Vector2(440, 36), Coral,
                () => play.StartAutoPlay(PlayScope.Survival), () => play.CanChoosePlay, survivalRoot);
            ActionText("AUTO PLAY / RANDOM MAP", new Vector2(424, 32), 24, autoSurvival);
            PictureMapGrid(survivalRoot, "play-survival-map-", survivalMapButtons, survivalMapLabels, survivalMapPictures, survivalMapChoices,
                () => play.PlaySurvivalMode);
            survivalPrev = Button("play-survival-prev", new Vector2(-96, -124), new Vector2(110, 34), Lilac, () => { survivalPage--; RefreshPlayMenu(false); },
                () => survivalPage > 0, survivalRoot);
            ActionText("< PREV", new Vector2(102, 30), 18, survivalPrev);
            survivalNext = Button("play-survival-next", new Vector2(96, -124), new Vector2(110, 34), Lilac, () => { survivalPage++; RefreshPlayMenu(false); },
                () => (survivalPage + 1) * SurvivalSlots < play.PlayMaps(play.PlaySurvivalMode).Count, survivalRoot);
            ActionText("NEXT >", new Vector2(102, 30), 18, survivalNext);
            survivalPageLabel = Text("", new Vector2(0, -124), new Vector2(80, 30), 18, survivalRoot);
            survivalPageLabel.color = Cream;
            PlayBack("play-back-survival", survivalRoot, PlayPage.Custom);

            var running = PlayPageRoot(PlayPage.Running);
            var preview = Panel("Upcoming game artwork", running, new Vector2(0, 37), new Vector2(614, 84), ProjectionInk);
            runningPreview = preview.gameObject.AddComponent<CanvasGroup>();
            runningNext = Text("", Vector2.zero, new Vector2(448, 60), 29, preview.transform);
            runningNext.resizeTextForBestFit = true; runningNext.resizeTextMinSize = 18; runningNext.resizeTextMaxSize = 29;
            runningModeArt = LiveImage(preview.rectTransform, new Vector2(-261, 0), new Vector2(70, 70));
            runningModeArt.name = "Upcoming mode picture";
            runningMapArt = LiveImage(preview.rectTransform, new Vector2(261, 0), new Vector2(70, 70));
            runningMapArt.name = "Upcoming map picture";
            var lastResult = Panel("Last result before next game", running, new Vector2(0, 37), new Vector2(614, 84), ProjectionInk);
            runningResult = lastResult.gameObject.AddComponent<CanvasGroup>();
            Text("LAST MATCH", new Vector2(0, 20), new Vector2(580, 30), 17, lastResult.transform).color = Mint;
            runningLastResult = Text("", new Vector2(0, -14), new Vector2(580, 30), 24, lastResult.transform);
            Panel("Countdown readout backing", running, new Vector2(0, -29), new Vector2(568, 40), ProjectionInk);
            runningTime = Text("", new Vector2(0, -29), new Vector2(650, 38), 30, running);
            runningTime.color = Cream;
            var stop = Button("play-stop", new Vector2(-157, -88), new Vector2(299, 60), Coral, StopPlay, () => play.CanStopPlay, running);
            stopLabel = ActionText("STOP AUTO PLAY", new Vector2(287, 54), 29, stop);
            var restart = Button("play-restart", new Vector2(157, -88), new Vector2(299, 60), Mint,
                () => play.StartAutoPlay(PlayScope.Everything),
                () => play.CanStopPlay && (lobby as IGameExperienceControls)?.GamePhase is
                    (RoomGamePhase.Choosing or RoomGamePhase.Selected or RoomGamePhase.WaitingReady), running);
            ActionText("RESTART OPENER", new Vector2(287, 54), 29, restart);
            runningHint = Text("", new Vector2(0, -133), new Vector2(640, 20), 14, running);
            runningHint.color = Cream;
            playPage = PlayPage.Start;
        }

        void BuildFamilyArt(RectTransform card, string name, Texture texture, Color accent)
        {
            var matte = Panel("Family artwork frame", card, new Vector2(0, 29), new Vector2(306, 112), accent);
            var art = LiveImage(matte.rectTransform, Vector2.zero, new Vector2(300, 106));
            art.name = name;
            art.texture = texture;
            if (texture)
            {
                float imageAspect = (float)texture.width / texture.height;
                float width = Mathf.Min(1, (300f / 106f) / imageAspect);
                float height = Mathf.Min(1, imageAspect / (300f / 106f));
                art.uvRect = new Rect((1 - width) * .5f, (1 - height) * .5f, width, height);
            }
            Panel("Family accent", card, new Vector2(0, -25), new Vector2(90, 3), accent);
        }

        RectTransform PlayPageRoot(PlayPage page)
        {
            var root = new GameObject("Play menu · " + page, typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(mainFace, false);
            root.sizeDelta = mainFace.sizeDelta;
            root.gameObject.SetActive(false);
            playPages[page] = root;
            return root;
        }

        void PlayBack(string id, RectTransform parent, PlayPage to)
        {
            var back = Button(id, new Vector2(-282, -124), new Vector2(124, 34), ProjectionInk, () => OpenPlayPage(to), () => true, parent);
            ActionText("BACK", new Vector2(116, 30), 18, back);
        }

        // Three columns of map buttons (PvP). Each slot starts the map with the mode the page is for.
        void MapGrid(RectTransform parent, string prefix, RectTransform[] buttons, Text[] labels, LobbyOption[] choices, float top, Func<string> mode)
        {
            // Up to 4 rows of 3; rows stay clear of BACK below.
            const float step = 44, height = 38;
            for (int i = 0; i < MapSlots; i++)
            {
                int slot = i;
                var at = new Vector2((i % 3 - 1) * 222, top - i / 3 * step);
                buttons[i] = Button(prefix + i, at, new Vector2(210, height), Mint,
                    () => { if (choices[slot] != null) play.StartPlay(mode(), choices[slot].id); },
                    () => play.CanChoosePlay && choices[slot] != null, parent);
                pvpMapPictures[i] = LiveImage(buttons[i], new Vector2(83, 0), new Vector2(32, 32));
                pvpMapPictures[i].name = "Map picture";
                labels[i] = ActionText("", new Vector2(160, height - 4), 19, buttons[i]);
                labels[i].rectTransform.anchoredPosition = new Vector2(-18, 0);
            }
        }

        // Two rows of three tall map buttons, each with the map's square picture on its right (Disaster Survival).
        // More maps go on further pages (PREV / NEXT).
        void PictureMapGrid(RectTransform parent, string prefix, RectTransform[] buttons, Text[] labels, RawImage[] pictures,
            LobbyOption[] choices, Func<string> mode)
        {
            const float width = 210, height = 64, picture = 56;
            for (int i = 0; i < buttons.Length; i++)
            {
                int slot = i;
                var at = new Vector2((i % 3 - 1) * 222, 10 - i / 3 * 70);
                buttons[i] = Button(prefix + i, at, new Vector2(width, height), Mint,
                    () => { if (choices[slot] != null) play.StartPlay(mode(), choices[slot].id); },
                    () => play.CanChoosePlay && choices[slot] != null, parent);
                pictures[i] = LiveImage(buttons[i], new Vector2(width * .5f - 5 - picture * .5f, 0), new Vector2(picture, picture));
                pictures[i].name = "Map picture";
                var label = ActionText("", new Vector2(width - picture - 22, height - 8), 20, buttons[i]);
                label.rectTransform.anchoredPosition = new Vector2(-(picture + 4) * .5f + 2, 0);
                label.horizontalOverflow = HorizontalWrapMode.Wrap;
                labels[i] = label;
            }
        }

        // Square crops that frame each map tightly: centre x, centre y (from the top) and side, as fractions of
        // the picture's width, height and height. Maps not listed use a centred full-height square.
        static readonly Dictionary<string, Vector3> MapCrops = new()
        {
            ["block-spires"] = new Vector3(.51f, .52f, .82f), ["castle"] = new Vector3(.50f, .47f, .80f),
            ["fossil-basin"] = new Vector3(.44f, .50f, 1f), ["mode-gingerbread-kingdom"] = new Vector3(.53f, .50f, 1f),
            ["mode-needlefrost-keep"] = new Vector3(.49f, .60f, .72f), ["mode-sphinx-junction"] = new Vector3(.55f, .52f, 1f),
            ["mode-twin-caldera"] = new Vector3(.42f, .50f, 1f), ["mode-tycoon"] = new Vector3(.48f, .53f, .78f),
            ["mode-walled-castle"] = new Vector3(.49f, .55f, .90f), ["tidal-circuit"] = new Vector3(.53f, .50f, 1f),
        };

        static void ShowMapPicture(RawImage image, string mapId)
        {
            var texture = MapPreviewImages.Get(mapId);
            image.texture = texture;
            image.enabled = texture;
            if (!texture) return;
            var crop = MapCrops.TryGetValue(mapId, out var c) ? c : new Vector3(.5f, .5f, 1f);
            float side = Mathf.Clamp01(crop.z), across = Mathf.Min(1, side * texture.height / texture.width);
            float left = Mathf.Clamp(crop.x - across * .5f, 0, 1 - across);
            float bottom = Mathf.Clamp(1 - crop.y - side * .5f, 0, 1 - side);
            image.uvRect = new Rect(left, bottom, across, side);
        }

        void OpenPlayPage(PlayPage page)
        {
            if (page == PlayPage.Survival && playPage != PlayPage.Survival) survivalPage = 0;
            playPage = page;
            RefreshPlayMenu(false);
        }

        void StopPlay()
        {
            play.StopPlay();
            playPage = PlayPage.Start;
        }

        // Called at the end of Refresh. Returns true when the Play menu owns the cinema screen.
        bool RefreshPlayMenu(bool visiting)
        {
            bool active = play != null && play.PlayMenuActive && !visiting && playPages.Count > 0;
            if (!active)
            {
                foreach (var page in playPages.Values) page.gameObject.SetActive(false);
                return false;
            }
            bool running = play.AutoPlayScope != PlayScope.None || play.PlayStarting;
            if (running) playPage = PlayPage.Running;
            else if (playPage == PlayPage.Running) playPage = PlayPage.Start;
            if (!play.CanChoosePlay && playPage != PlayPage.Running) playPage = PlayPage.Start;
            foreach (var pair in playPages) pair.Value.gameObject.SetActive(pair.Key == playPage);

            // The old cards, GO button and status line stay hidden while the Play menu is up.
            modeCard.gameObject.SetActive(false);
            mapCard.gameObject.SetActive(false);
            foreach (var target in targets)
                if (target.id is "marina-play" or "marina-settings" or "marina-style") target.face.gameObject.SetActive(false);
            if (playlistStatus) { playlistStatus.gameObject.SetActive(false); playlistStatusBacking.gameObject.SetActive(false); }
            if (launchSummary) launchSummary.gameObject.SetActive(false);

            var pvpModes = play.PlayPvpModes;
            switch (playPage)
            {
                case PlayPage.Start:
                    mainHeading.text = "PLAY";
                    autoSubtitle.text = play.CanChoosePlay ? "Team Deathmatch · Obstacle Circuit" :
                        lobby.Busy ? "Connecting…" : "The host picks the game";
                    break;
                case PlayPage.Custom:
                    mainHeading.text = "CUSTOM PLAY";
                    var names = new List<string>();
                    foreach (var mode in pvpModes) names.Add(mode.title);
                    pvpSubtitle.text = string.Join(" · ", names);
                    break;
                case PlayPage.Pvp:
                    mainHeading.text = "PvP";
                    int count = Mathf.Min(pvpModes.Count, ModeSlots);
                    float width = Mathf.Min(300, (640 - (count - 1) * 16f) / Mathf.Max(1, count));
                    for (int i = 0; i < ModeSlots; i++)
                    {
                        pvpModeChoices[i] = i < count ? pvpModes[i] : null;
                        pvpModeButtons[i].gameObject.SetActive(i < count);
                        if (i >= count) continue;
                        pvpModeButtons[i].anchoredPosition = new Vector2((i - (count - 1) * .5f) * (width + 16), -48);
                        pvpModeButtons[i].sizeDelta = new Vector2(width, 64);
                        targets.Find(t => t.face.rectTransform == pvpModeButtons[i]).collider.size = new Vector3(width, 64, 6);
                        var picture = pvpModePictures[i];
                        var label = pvpModeLabels[i].rectTransform;
                        picture.texture = CandyModeArtwork.Lobby(pvpModes[i].id);
                        picture.enabled = picture.texture;
                        picture.rectTransform.anchoredPosition = new Vector2(width * .5f - 32, 0);
                        label.sizeDelta = new Vector2(width - (picture.enabled ? 70 : 14), 56);
                        label.anchoredPosition = new Vector2(picture.enabled ? -28 : 0, 0);
                        pvpModeLabels[i].resizeTextForBestFit = true;
                        pvpModeLabels[i].resizeTextMinSize = 14;
                        pvpModeLabels[i].resizeTextMaxSize = 28;
                        pvpModeLabels[i].text = pvpModes[i].title.ToUpperInvariant();
                    }
                    break;
                case PlayPage.PvpMaps:
                    string title = playMode;
                    foreach (var mode in pvpModes) if (mode.id == playMode) title = mode.title;
                    string heading = title.ToUpperInvariant();
                    mainHeading.text = heading.Length <= 12 ? heading + " MAPS" : heading; // long mode names alone fit the header
                    FillMaps(play.PlayMaps(playMode), pvpMapButtons, pvpMapLabels, pvpMapChoices);
                    for (int i = 0; i < pvpMapChoices.Length; i++)
                        if (pvpMapChoices[i] != null) ShowMapPicture(pvpMapPictures[i], pvpMapChoices[i].id);
                    break;
                case PlayPage.Survival:
                    mainHeading.text = "DISASTER SURVIVAL";
                    var survivalMaps = play.PlayMaps(play.PlaySurvivalMode);
                    int pages = Mathf.Max(1, Mathf.CeilToInt(survivalMaps.Count / (float)SurvivalSlots));
                    survivalPage = Mathf.Clamp(survivalPage, 0, pages - 1);
                    for (int i = 0; i < SurvivalSlots; i++)
                    {
                        int index = survivalPage * SurvivalSlots + i;
                        survivalMapChoices[i] = index < survivalMaps.Count ? survivalMaps[index] : null;
                        survivalMapButtons[i].gameObject.SetActive(survivalMapChoices[i] != null);
                        if (survivalMapChoices[i] == null) continue;
                        survivalMapLabels[i].text = survivalMapChoices[i].title;
                        ShowMapPicture(survivalMapPictures[i], survivalMapChoices[i].id);
                    }
                    survivalPrev.gameObject.SetActive(pages > 1);
                    survivalNext.gameObject.SetActive(pages > 1);
                    survivalPageLabel.text = pages > 1 ? $"{survivalPage + 1} / {pages}" : "";
                    break;
                case PlayPage.Running:
                    var scope = play.AutoPlayScope;
                    mainHeading.text = scope == PlayScope.Pvp ? "AUTO PLAY PvP" : scope == PlayScope.Survival ? "AUTO SURVIVAL" :
                        scope == PlayScope.Everything ? "AUTO PLAY" : "STARTING";
                    string next = play.PlayNextTitle;
                    runningNext.text = next.Length > 0 ? "NEXT: " + next.ToUpperInvariant() : "Choosing the next game…";
                    float seconds = play.PlayCountdown;
                    var flow = lobby as IGameExperienceControls;
                    var phase = flow?.GamePhase ?? RoomGamePhase.Idle;
                    ShowRunningPreview(flow?.ProfileId, scope != PlayScope.None && phase != RoomGamePhase.LoadingGame,
                        phase == RoomGamePhase.Selected ? seconds : 0f);
                    runningTime.color = seconds > 0 && seconds <= 5 ? Coral : Cream;
                    runningTime.text = phase == RoomGamePhase.LoadingGame ? "Loading the game…" :
                        seconds > 0 ? $"Starts in {Mathf.CeilToInt(seconds)} s" : phase == RoomGamePhase.Choosing ? "" : "Get ready…";
                    stopLabel.text = scope == PlayScope.None ? "CANCEL" : "STOP AUTO PLAY";
                    runningHint.text = play.CanStopPlay ? (scope == PlayScope.None ? "Cancel goes back to the Play menu." :
                        "Restart returns to Obstacle Circuit Team Deathmatch.") :
                        "Only the host can stop Auto Play. Leave the room to stop playing.";
                    break;
            }
            return true;
        }

        void ShowRunningPreview(string profile, bool showLastResult, float nextCountdown)
        {
            if (profile != runningArtProfile)
            {
                runningArtProfile = profile;
                int delimiter = profile?.IndexOf('/') ?? -1;
                bool selected = delimiter > 5 && profile.StartsWith("play:", StringComparison.Ordinal);
                runningModeArt.texture = selected ? CandyModeArtwork.Lobby(profile.Substring(5, delimiter - 5)) : null;
                runningModeArt.enabled = runningModeArt.texture;
                ShowMapPicture(runningMapArt, selected ? profile.Substring(delimiter + 1) : "");
            }
            if (showLastResult && shownResultRevision != LobbyLastRoundBoard.LatestResultRevision)
            {
                shownResultRevision = LobbyLastRoundBoard.LatestResultRevision;
                runningLastResult.text = CandyHudContent.Safe(LobbyLastRoundBoard.LatestResultHeadline, 60);
                runningResultUntil = float.PositiveInfinity;
            }
            if (showLastResult && float.IsPositiveInfinity(runningResultUntil) && nextCountdown > 0)
                runningResultUntil = Time.unscaledTime + Mathf.Clamp(nextCountdown - 1f, 0f, 4f);
            float resultsAlpha = showLastResult && runningLastResult.text.Length > 0
                ? Mathf.Clamp01((runningResultUntil - Time.unscaledTime) / .6f) : 0f;
            runningResult.alpha = resultsAlpha;
            runningPreview.alpha = 1f - resultsAlpha;
        }

        static void FillMaps(IReadOnlyList<LobbyOption> maps, RectTransform[] buttons, Text[] labels, LobbyOption[] choices)
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                choices[i] = i < maps.Count ? maps[i] : null;
                buttons[i].gameObject.SetActive(choices[i] != null);
                if (choices[i] != null) labels[i].text = choices[i].title;
            }
        }
    }
}
