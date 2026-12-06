using System;
using System.Collections.Generic;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;
using static DeadlyJenga.Presentation.CandyDisasterWarningCard;

namespace DeadlyJenga.Presentation
{
    internal static class CandyModeArtwork
    {
        static readonly Dictionary<string, Texture2D> Images = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Images.Clear();

        internal static Texture2D Lobby(string id) => Get("LobbyModePictures/" + id);

        internal static Texture2D Intro(GameModeKind mode) => mode switch
        {
            GameModeKind.KingOfHill => Lobby("hill"),
            GameModeKind.CaptureFlag => Lobby("ctf"),
            GameModeKind.MurderMystery => Lobby("mystery"),
            GameModeKind.Ninja => Get("LobbyPreviews/mode-ninja-temple"),
            _ => Lobby(mode.ToString().ToLowerInvariant())
        };

        static Texture2D Get(string path)
        {
            if (!Images.TryGetValue(path, out var texture))
                Images[path] = texture = Resources.Load<Texture2D>(path);
            return texture;
        }
    }

    internal sealed class CandyModeIntro
    {
        internal const float Duration = 9f;

        readonly Image border;
        readonly RawImage art;
        readonly Text title, description;
        readonly Image progress;
        readonly CanvasGroup opacity;

        internal bool Visible => border.gameObject.activeSelf;

        internal CandyModeIntro(RectTransform parent)
        {
            var mint = new Color32(123, 241, 219, 255);
            var ivory = new Color32(255, 248, 237, 255);
            border = Panel(parent, "Mode introduction", mint, new Vector2(736, 258), new Vector2(-237, -47), .85f);
            opacity = border.gameObject.AddComponent<CanvasGroup>();
            opacity.blocksRaycasts = false;
            opacity.interactable = false;
            var body = Panel(border.rectTransform, "Background", new Color32(23, 21, 43, 255),
                new Vector2(732, 254), Vector2.zero, .85f);
            var mask = Panel(body.rectTransform, "Art crop", Color.white, new Vector2(216, 216), new Vector2(-245, 0), 1.6f);
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            art = Child<RawImage>(mask.rectTransform, "Mode illustration", new Vector2(216, 216), Vector2.zero);
            Label(body.rectTransform, "HOW TO PLAY", mint, 21, new Vector2(438, 28), new Vector2(105, 87));
            title = Label(body.rectTransform, "", ivory, 40, new Vector2(438, 50), new Vector2(105, 43));
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 23;
            title.resizeTextMaxSize = 40;
            description = Label(body.rectTransform, "", ivory, 27, new Vector2(432, 105), new Vector2(102, -34));
            description.fontStyle = FontStyle.Normal;
            description.horizontalOverflow = HorizontalWrapMode.Wrap;
            var track = Child<Image>(body.rectTransform, "Reading time", new Vector2(432, 5), new Vector2(102, -99));
            track.color = new Color32(64, 69, 90, 255);
            progress = Child<Image>(track.rectTransform, "Time remaining", new Vector2(432, 5), Vector2.zero);
            progress.color = mint;
            progress.type = Image.Type.Filled;
            progress.fillMethod = Image.FillMethod.Horizontal;
            progress.sprite = CandyHudVisuals.Pill;
            border.gameObject.SetActive(false);
        }

        internal void SetMode(GameModeKind mode)
        {
            title.text = mode == GameModeKind.Survival ? "DISASTER SURVIVAL" : CandyHudContent.Mode(mode);
            description.text = mode switch
            {
                GameModeKind.Demo => "Explore the map and try its tools. Open the tablet to start disasters or reset the arena.",
                GameModeKind.Survival => "Outlast the disasters. Keep moving as structures break and find safer ground before the next hit.",
                GameModeKind.KingOfHill => "Reach the marked hill and stay inside it to score time. Rivals are trying to hold the same spot.",
                GameModeKind.BlockControl => "Stand on blocks to claim them. Your team earns points while it controls those blocks.",
                GameModeKind.CaptureFlag => "Steal an enemy flag and carry it home. Protect your own flag to keep scoring open.",
                GameModeKind.Infection => "Survivors must stay uninfected. Infected players try to spread the infection before time runs out.",
                GameModeKind.TeamTickets => "Eliminate rivals and protect your shared respawns. Be the last team with players standing.",
                GameModeKind.MurderMystery => "Check your private role. Investigate clues, report bodies and work toward your role's objective.",
                GameModeKind.Ninja => "Find and hold the Shadow Lantern to earn points. Steal it from rivals and watch for the gong.",
                GameModeKind.Vip => "Protect your team's marked VIP and hunt the opposing VIPs. Watch for the designation to rotate.",
                _ => ""
            };
            art.texture = CandyModeArtwork.Intro(mode);
            art.uvRect = art.texture ? SquareCrop(art.texture) : new Rect(0, 0, 1, 1);
            art.transform.parent.gameObject.SetActive(art.texture);
        }

        internal void Update(float remaining)
        {
            bool show = remaining > 0;
            if (Visible != show) border.gameObject.SetActive(show);
            if (!show) return;
            opacity.alpha = Mathf.Clamp01(Mathf.Min((Duration - remaining) * 5, remaining * 3));
            progress.fillAmount = Mathf.Clamp01(remaining / Duration);
        }

        static Rect SquareCrop(Texture texture)
        {
            float width = Mathf.Min(1, (float)texture.height / texture.width);
            float height = Mathf.Min(1, (float)texture.width / texture.height);
            return new Rect((1 - width) / 2, (1 - height) / 2, width, height);
        }
    }

    internal sealed class CandyActiveDisasterCards
    {
        const int MaxRows = 6;
        static readonly Color32 Peach = new(255, 208, 136, 255);
        static readonly Color32 Ivory = new(255, 248, 237, 255);

        sealed class Card
        {
            public Image border;
            public RawImage art;
            public Text title;
            public string label;
        }

        readonly RectTransform root;
        readonly Card[] cards = new Card[MaxRows];
        readonly Text overflow;

        internal CandyActiveDisasterCards(RectTransform parent)
        {
            root = new GameObject("Active disasters", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchoredPosition = new Vector2(425, 67);
            root.sizeDelta = new Vector2(220, 328);
            for (int i = 0; i < cards.Length; i++)
            {
                var frame = Panel(root, "Active disaster card", Peach, new Vector2(220, 49),
                    new Vector2(0, 139 - i * 52), 1.3f);
                var body = Panel(frame.rectTransform, "Background", new Color32(23, 21, 43, 255), new Vector2(217, 46),
                    Vector2.zero, 1.3f);
                var thumb = Panel(body.rectTransform, "Art crop", Color.white, new Vector2(59, 39),
                    new Vector2(-74, 0), 2f);
                thumb.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                var illustration = Child<RawImage>(thumb.rectTransform, "Illustration", new Vector2(59, 39), Vector2.zero);
                Label(body.rectTransform, "ACTIVE", Peach, 11, new Vector2(102, 15), new Vector2(3, 11));
                var title = Label(body.rectTransform, "", Ivory, 17, new Vector2(136, 24), new Vector2(30, -8));
                title.resizeTextForBestFit = true;
                title.resizeTextMinSize = 12;
                title.resizeTextMaxSize = 17;
                cards[i] = new Card { border = frame, art = illustration, title = title };
            }
            overflow = Label(root, "", Peach, 13, new Vector2(216, 18), new Vector2(0, -155));
            overflow.alignment = TextAnchor.MiddleRight;
            Hide();
        }

        internal void Show(List<string> labels)
        {
            root.gameObject.SetActive(labels.Count != 0);
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                bool show = i < labels.Count;
                card.border.gameObject.SetActive(show);
                if (!show || card.label == labels[i]) continue;
                card.label = labels[i];
                card.title.text = DisplayName(card.label);
                card.art.texture = GetImage(card.label);
                card.art.transform.parent.gameObject.SetActive(card.art.texture);
            }
            overflow.text = labels.Count > MaxRows ? "+" + (labels.Count - MaxRows) + " active" : "";
        }

        internal void Hide() => root.gameObject.SetActive(false);
    }

    internal sealed class CandyTeamScoreStrip
    {
        const int MaxTeams = 8;
        static readonly Color32 Ink = new(23, 21, 43, 255);
        static readonly Color32 Ivory = new(255, 248, 237, 255);

        sealed class ScoreCard
        {
            public Image border, body, localTab;
            public Text name, lives, breakdown, localTabLabel;
        }

        readonly RectTransform root;
        readonly ScoreCard[] cards = new ScoreCard[MaxTeams];

        internal CandyTeamScoreStrip(RectTransform parent)
        {
            root = new GameObject("Team Slayer score strip", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchoredPosition = new Vector2(0, 271);
            for (int i = 0; i < cards.Length; i++)
            {
                var frame = Panel(root, "Team tally", Color.white, new Vector2(158, 73), Vector2.zero, 1.15f);
                var body = Panel(frame.rectTransform, "Background", Ink, new Vector2(154, 69), Vector2.zero, 1.15f);
                var name = Label(body.rectTransform, "", Ivory, 16, new Vector2(145, 20), new Vector2(0, 22));
                name.alignment = TextAnchor.MiddleCenter;
                name.resizeTextForBestFit = true;
                name.resizeTextMinSize = 10;
                name.resizeTextMaxSize = 16;
                var lives = Label(body.rectTransform, "", Ivory, 25, new Vector2(145, 33), new Vector2(0, 0));
                lives.name = "Lives total";
                lives.alignment = TextAnchor.MiddleCenter;
                lives.verticalOverflow = VerticalWrapMode.Overflow;
                var breakdown = Label(body.rectTransform, "", Ivory, 15, new Vector2(146, 20), new Vector2(0, -24));
                breakdown.alignment = TextAnchor.MiddleCenter;
                var tab = Panel(frame.rectTransform, "Your team tab", Color.white, new Vector2(139, 24),
                    new Vector2(0, -47), 1.7f);
                var tabLabel = Label(tab.rectTransform, "YOUR TEAM", Ink, 15, new Vector2(130, 24), Vector2.zero);
                tabLabel.alignment = TextAnchor.MiddleCenter;
                cards[i] = new ScoreCard
                {
                    border = frame, body = body, localTab = tab, localTabLabel = tabLabel,
                    name = name, lives = lives, breakdown = breakdown
                };
            }
            Hide();
        }

        internal void Show(MatchFrame frame, MatchPlayerFrame own, CandyVipHudFeedback feedback)
        {
            bool vipMode = frame.rules.mode == GameModeKind.Vip;
            bool rotatingVip = vipMode && frame.rules.teamCount == 4;
            root.name = vipMode ? "VIP score strip" : "Team Slayer score strip";
            int count = Mathf.Min(frame.teams.Length, cards.Length);
            root.gameObject.SetActive(count > 0);
            float tileScale = Mathf.Min(1, 6f / Mathf.Max(1, count));
            int ownIndex = vipMode && own != null ? System.Array.FindIndex(frame.teams, team => team.id == own.team) : -1;
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                card.border.gameObject.SetActive(i < count);
                if (i >= count) continue;
                int index = ownIndex > 0 && ownIndex < count && i <= ownIndex
                    ? i == 0 ? ownIndex : i - 1
                    : i;
                var team = frame.teams[index];
                bool local = own != null && own.team == team.id;
                int alive = 0;
                MatchPlayerFrame vip = null;
                foreach (var player in frame.players)
                {
                    if (player.team != team.id) continue;
                    if (player.alive) alive++;
                    if (player.isVip) vip = player;
                }
                int lives = alive + team.tickets;
                int hp = Mathf.RoundToInt(Mathf.Clamp(rotatingVip ? (vip?.health ?? 0) * 100 : team.points, 0, 100));
                var color = Color.Lerp(team.color, Color.white, local ? .43f : .18f);
                int flash = vipMode ? feedback.FlashFor(team.id) : 0;
                color.a = (vipMode ? hp : lives) > 0 || flash != 0 ? 1 : .65f;
                card.border.color = color;
                var onColor = (.2126f * color.r + .7152f * color.g + .0722f * color.b) > .54f ? Ink : Ivory;
                card.body.color = flash != 0 ? color : vipMode && local ? Color.Lerp(Ink, team.color, .24f) : Ink;
                card.localTab.gameObject.SetActive(vipMode && local);
                card.localTab.color = color;
                card.localTabLabel.color = onColor;
                card.border.rectTransform.localScale = Vector3.one * tileScale;
                card.border.rectTransform.anchoredPosition = new Vector2((i - (count - 1) * .5f) * 166 * tileScale, 0);
                string teamName = CandyHudContent.Safe(team.name, 14).ToUpperInvariant();
                card.name.text = vipMode ? "VIP · " + teamName : (local ? "YOU · " : "") + teamName;
                card.name.color = flash == 0 ? color : onColor;
                card.lives.color = card.breakdown.color = flash == 0 ? Ivory : onColor;
                card.lives.name = rotatingVip ? "VIP points" : vipMode ? "VIP health" : "Lives total";
                card.lives.text = flash != 0 ? flash > 0 ? "+1" : "-1"
                    : rotatingVip ? team.points.ToString("0") + " PTS" : vipMode ? vip == null ? "—" : hp + "% HP"
                    : lives > 0 ? lives + (lives == 1 ? " LIFE" : " LIVES") : "OUT";
                card.breakdown.text = vipMode
                    ? vip == null ? "Awaiting assignment" : vip.id == own?.id ? "YOU ARE THE VIP" : CandyHudContent.Safe(vip.name, 18)
                    : alive + " alive · " + team.tickets + " reserve";
            }
        }

        internal void Hide() => root.gameObject.SetActive(false);
    }
}
