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
            GameModeKind.Vip => Lobby("vip"),
            GameModeKind.Ninja => Get("LobbyPreviews/mode-ninja-temple"),
            _ => Get("RoundIntroCards/" + mode)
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
            border = Panel(parent, "Mode introduction", mint, new Vector2(582, 206), new Vector2(-320, -18), .85f);
            opacity = border.gameObject.AddComponent<CanvasGroup>();
            opacity.blocksRaycasts = false;
            opacity.interactable = false;
            var body = Panel(border.rectTransform, "Background", new Color32(23, 21, 43, 255),
                new Vector2(578, 202), Vector2.zero, .85f);
            var mask = Panel(body.rectTransform, "Art crop", Color.white, new Vector2(174, 174), new Vector2(-185, 0), 1.6f);
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            art = Child<RawImage>(mask.rectTransform, "Mode illustration", new Vector2(174, 174), Vector2.zero);
            Label(body.rectTransform, "HOW TO PLAY", mint, 19, new Vector2(350, 26), new Vector2(81, 66));
            title = Label(body.rectTransform, "", ivory, 34, new Vector2(350, 45), new Vector2(81, 29));
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 23;
            title.resizeTextMaxSize = 34;
            description = Label(body.rectTransform, "", ivory, 22, new Vector2(344, 78), new Vector2(78, -27));
            description.fontStyle = FontStyle.Normal;
            description.horizontalOverflow = HorizontalWrapMode.Wrap;
            var track = Child<Image>(body.rectTransform, "Reading time", new Vector2(344, 4), new Vector2(78, -78));
            track.color = new Color32(64, 69, 90, 255);
            progress = Child<Image>(track.rectTransform, "Time remaining", new Vector2(344, 4), Vector2.zero);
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
            root.anchoredPosition = new Vector2(425, 93);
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
            public Image border;
            public Text name, lives, breakdown;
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
                var frame = Panel(root, "Team tally", Color.white, new Vector2(120, 65), Vector2.zero, 1.15f);
                var body = Panel(frame.rectTransform, "Background", Ink, new Vector2(116, 61), Vector2.zero, 1.15f);
                var name = Label(body.rectTransform, "", Ivory, 13, new Vector2(108, 18), new Vector2(0, 19));
                name.alignment = TextAnchor.MiddleCenter;
                name.resizeTextForBestFit = true;
                name.resizeTextMinSize = 10;
                name.resizeTextMaxSize = 13;
                var lives = Label(body.rectTransform, "", Ivory, 20, new Vector2(110, 24), new Vector2(0, 0));
                lives.alignment = TextAnchor.MiddleCenter;
                var breakdown = Label(body.rectTransform, "", Ivory, 12, new Vector2(112, 18), new Vector2(0, -20));
                breakdown.alignment = TextAnchor.MiddleCenter;
                cards[i] = new ScoreCard { border = frame, name = name, lives = lives, breakdown = breakdown };
            }
            Hide();
        }

        internal void Show(MatchFrame frame, MatchPlayerFrame own)
        {
            int count = Mathf.Min(frame.teams.Length, cards.Length);
            root.gameObject.SetActive(count > 0);
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                card.border.gameObject.SetActive(i < count);
                if (i >= count) continue;
                var team = frame.teams[i];
                int alive = 0;
                foreach (var player in frame.players)
                    if (player.team == team.id && player.alive) alive++;

                bool local = own != null && own.team == team.id;
                int lives = alive + team.tickets;
                var color = Color.Lerp(team.color, Color.white, local ? .43f : .2f);
                color.a = lives > 0 ? 1 : .5f;
                card.border.color = color;
                card.border.rectTransform.anchoredPosition = new Vector2((i - (count - 1) * .5f) * 126, 0);
                card.name.text = (local ? "YOU · " : "") + CandyHudContent.Safe(team.name, 14).ToUpperInvariant();
                card.name.color = color;
                card.lives.text = lives > 0 ? lives + (lives == 1 ? " LIFE" : " LIVES") : "OUT";
                card.breakdown.text = alive + " alive · " + team.tickets + " reserve";
            }
        }

        internal void Hide() => root.gameObject.SetActive(false);
    }
}
