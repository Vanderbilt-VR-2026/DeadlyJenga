using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.CandyArt.Marina
{
    // The Play lobby's menu on the cinema terminal (Q102). One huge AUTO PLAY, a smaller CUSTOM PLAY
    // (PvP modes and maps, Disaster Survival maps), BACK buttons, and a STOP AUTO PLAY screen while a
    // cycle runs. The rules live in GameSession (IPlayMenuControls); these buttons only call it.
    public sealed partial class MarinaScreen
    {
        enum PlayPage { Start, Custom, Pvp, PvpMaps, Survival, Running }
        const int MapSlots = 12, ModeSlots = 4;
        IPlayMenuControls play;
        PlayPage playPage;
        string playMode = "";
        readonly Dictionary<PlayPage, RectTransform> playPages = new();
        readonly LobbyOption[] pvpModeChoices = new LobbyOption[ModeSlots];
        readonly LobbyOption[] pvpMapChoices = new LobbyOption[MapSlots], survivalMapChoices = new LobbyOption[MapSlots];
        readonly RectTransform[] pvpModeButtons = new RectTransform[ModeSlots];
        readonly RectTransform[] pvpMapButtons = new RectTransform[MapSlots], survivalMapButtons = new RectTransform[MapSlots];
        readonly Text[] pvpModeLabels = new Text[ModeSlots], pvpMapLabels = new Text[MapSlots], survivalMapLabels = new Text[MapSlots];
        Text autoSubtitle, pvpSubtitle, runningNext, runningTime, runningHint, stopLabel;

        // What the menu is showing; checks and captures read it.
        public string PlayPageName => play != null && play.PlayMenuActive && playPages.Count > 0 ? playPage.ToString() : "";

        void BuildPlayMenu()
        {
            play = lobby as IPlayMenuControls;
            if (play == null) return;

            var start = PlayPageRoot(PlayPage.Start);
            var auto = Button("play-auto", new Vector2(0, 8), new Vector2(580, 138), Coral, () => play.StartAutoPlay(PlayScope.Everything),
                () => play.CanChoosePlay, start);
            ActionText("AUTO PLAY", new Vector2(560, 86), 80, auto).rectTransform.anchoredPosition = new Vector2(0, 16);
            autoSubtitle = Text("PvP or Disaster Survival · random map · keeps playing", new Vector2(0, -44), new Vector2(540, 26), 19, auto);
            autoSubtitle.color = Plum;
            var custom = Button("play-custom", new Vector2(0, -112), new Vector2(300, 46), Lilac, () => OpenPlayPage(PlayPage.Custom),
                () => play.CanChoosePlay, start);
            ActionText("CUSTOM PLAY", new Vector2(280, 42), 26, custom);

            var choose = PlayPageRoot(PlayPage.Custom);
            var pvp = Button("play-pvp", new Vector2(-170, 6), new Vector2(320, 150), Lilac, () => OpenPlayPage(PlayPage.Pvp),
                () => play.CanChoosePlay && play.PlayPvpModes.Count > 0, choose);
            ActionText("PvP", new Vector2(300, 70), 60, pvp).rectTransform.anchoredPosition = new Vector2(0, 16);
            pvpSubtitle = Text("", new Vector2(0, -46), new Vector2(296, 26), 17, pvp);
            pvpSubtitle.color = Plum;
            var survival = Button("play-survival", new Vector2(170, 6), new Vector2(320, 150), Mint, () => OpenPlayPage(PlayPage.Survival),
                () => play.CanChoosePlay && play.PlayMaps(play.PlaySurvivalMode).Count > 0, choose);
            ActionText("DISASTER SURVIVAL", new Vector2(300, 70), 34, survival).rectTransform.anchoredPosition = new Vector2(0, 16);
            Text("Outlast the disasters", new Vector2(0, -46), new Vector2(296, 26), 17, survival).color = Plum;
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
                pvpModeLabels[i] = ActionText("", new Vector2(226, 56), 30, pvpModeButtons[i]);
            }
            PlayBack("play-back-pvp", pvpPage, PlayPage.Custom);

            var pvpMaps = PlayPageRoot(PlayPage.PvpMaps);
            MapGrid(pvpMaps, "play-pvp-map-", pvpMapButtons, pvpMapLabels, pvpMapChoices, 54, () => playMode);
            PlayBack("play-back-pvp-maps", pvpMaps, PlayPage.Pvp);

            var survivalPage = PlayPageRoot(PlayPage.Survival);
            var autoSurvival = Button("play-auto-survival", new Vector2(0, 64), new Vector2(440, 36), Coral,
                () => play.StartAutoPlay(PlayScope.Survival), () => play.CanChoosePlay, survivalPage);
            ActionText("AUTO PLAY / RANDOM MAP", new Vector2(424, 32), 24, autoSurvival);
            MapGrid(survivalPage, "play-survival-map-", survivalMapButtons, survivalMapLabels, survivalMapChoices, 22, () => play.PlaySurvivalMode);
            PlayBack("play-back-survival", survivalPage, PlayPage.Custom);

            var running = PlayPageRoot(PlayPage.Running);
            runningNext = Text("", new Vector2(0, 44), new Vector2(650, 56), 44, running);
            runningNext.resizeTextForBestFit = true; runningNext.resizeTextMinSize = 20; runningNext.resizeTextMaxSize = 44;
            runningTime = Text("", new Vector2(0, -8), new Vector2(650, 40), 30, running);
            runningTime.color = Cream;
            var stop = Button("play-stop", new Vector2(0, -88), new Vector2(460, 64), Coral, StopPlay, () => play.CanStopPlay, running);
            stopLabel = ActionText("STOP AUTO PLAY", new Vector2(440, 56), 38, stop);
            runningHint = Text("", new Vector2(0, -133), new Vector2(640, 20), 14, running);
            runningHint.color = Cream;
            playPage = PlayPage.Start;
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

        // Three columns of map buttons. Each slot starts the map with the mode the page is for.
        void MapGrid(RectTransform parent, string prefix, RectTransform[] buttons, Text[] labels, LobbyOption[] choices, float top, Func<string> mode)
        {
            // Up to 4 rows of 3; rows stay clear of AUTO above and BACK below.
            bool survival = prefix.Contains("survival");
            float step = survival ? 37 : 44, height = survival ? 32 : 38;
            for (int i = 0; i < MapSlots; i++)
            {
                int slot = i;
                var at = new Vector2((i % 3 - 1) * 222, top - i / 3 * step);
                buttons[i] = Button(prefix + i, at, new Vector2(210, height), Mint,
                    () => { if (choices[slot] != null) play.StartPlay(mode(), choices[slot].id); },
                    () => play.CanChoosePlay && choices[slot] != null, parent);
                labels[i] = ActionText("", new Vector2(198, height - 4), 19, buttons[i]);
            }
        }

        void OpenPlayPage(PlayPage page)
        {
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
                    autoSubtitle.text = play.CanChoosePlay ? "PvP or Disaster Survival · random map · keeps playing" :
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
                        pvpModeLabels[i].rectTransform.sizeDelta = new Vector2(width - 14, 56);
                        pvpModeLabels[i].text = pvpModes[i].title.ToUpperInvariant();
                    }
                    break;
                case PlayPage.PvpMaps:
                    string title = playMode;
                    foreach (var mode in pvpModes) if (mode.id == playMode) title = mode.title;
                    string heading = title.ToUpperInvariant();
                    mainHeading.text = heading.Length <= 12 ? heading + " MAPS" : heading; // long mode names alone fit the header
                    FillMaps(play.PlayMaps(playMode), pvpMapButtons, pvpMapLabels, pvpMapChoices);
                    break;
                case PlayPage.Survival:
                    mainHeading.text = "DISASTER SURVIVAL";
                    FillMaps(play.PlayMaps(play.PlaySurvivalMode), survivalMapButtons, survivalMapLabels, survivalMapChoices);
                    break;
                case PlayPage.Running:
                    var scope = play.AutoPlayScope;
                    mainHeading.text = scope == PlayScope.Pvp ? "AUTO PLAY PvP" : scope == PlayScope.Survival ? "AUTO SURVIVAL" :
                        scope == PlayScope.Everything ? "AUTO PLAY" : "STARTING";
                    string next = play.PlayNextTitle;
                    runningNext.text = next.Length > 0 ? "NEXT: " + next.ToUpperInvariant() : "Choosing the next game…";
                    float seconds = play.PlayCountdown;
                    var phase = (lobby as IGameExperienceControls)?.GamePhase ?? RoomGamePhase.Idle;
                    runningTime.text = phase == RoomGamePhase.LoadingGame ? "Loading the game…" :
                        seconds > 0 ? $"Starts in {Mathf.CeilToInt(seconds)} s" : phase == RoomGamePhase.Choosing ? "" : "Get ready…";
                    stopLabel.text = scope == PlayScope.None ? "CANCEL" : "STOP AUTO PLAY";
                    runningHint.text = play.CanStopPlay ? (scope == PlayScope.None ? "Cancel goes back to the Play menu." :
                        "Stop ends Auto Play and goes back to the Play menu. You can stop from the tablet during a match too.") :
                        "Only the host can stop Auto Play. Leave the room to stop playing.";
                    break;
            }
            return true;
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
