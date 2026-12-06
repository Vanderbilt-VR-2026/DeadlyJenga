using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    internal sealed class CandyEliminationFeed
    {
        const int Capacity = 4;
        const int PortraitSize = 58;
        const float Lifetime = 5, Fade = 1.2f;
        struct Notice
        {
            public MatchPlayerFrame victim, killer;
            public float expires;
            public Color? lostLife;
        }

        sealed class Row
        {
            public CanvasGroup group;
            public MatchPlayerFrame shownVictim, shownKiller;
            public Text message, action, victimName, victimInitial, killerInitial;
            public RawImage victimPortrait, killerPortrait;
            public Image lifeBadge, rim, stripe;
            public Text lifeArrow;
        }

        readonly Dictionary<string, MatchPlayerFrame> roster = new Dictionary<string, MatchPlayerFrame>();
        readonly List<Notice> notices = new List<Notice>(Capacity);
        readonly Row[] rows = new Row[Capacity];
        readonly CandyScorePortraits portraits;
        IMatchRuntime owner;
        GameModeKind mode;
        int sequence;
        string epoch;
        MatchFrame observed;

        public CandyEliminationFeed(RectTransform parent, CandyScorePortraits portraits)
        {
            this.portraits = portraits;
            for (int i = 0; i < Capacity; i++)
            {
                var text = CandyHudCards.Create(parent, "Elimination feed", new Vector2(-421, -56 - i * 99),
                    new Vector2(434, 94), 24, TextAnchor.MiddleLeft);
                var panel = text.transform.parent.gameObject;
                var background = panel.GetComponent<Image>();
                background.color = new Color(.105f, .071f, .21f, .98f);
                var rim = CandyResultsHud.Panel("Feed inset", panel.transform, new Vector2(426, 86), Vector2.zero, Color.white);
                rim.transform.SetAsFirstSibling();
                var stripe = CandyResultsHud.Panel("Event accent", panel.transform, new Vector2(5, 68), new Vector2(-210, 0), Color.white);
                stripe.transform.SetSiblingIndex(1);
                var group = panel.AddComponent<CanvasGroup>();
                group.blocksRaycasts = group.interactable = false;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 16;
                text.resizeTextMaxSize = 24;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.supportRichText = false;
                text.font=Resources.Load<Font>("Fonts/Fredoka-Bold") ?? text.font;text.fontStyle=FontStyle.Normal;
                text.lineSpacing=.9f;
                text.color=Color.white;
                var action=CandyResultsHud.Label("Elimination action",panel.transform,new Vector2(210,20),new Vector2(42,0),13);
                action.alignment=TextAnchor.MiddleLeft;action.color=new Color(.83f,.72f,1f);
                var victimName=CandyResultsHud.Label("Elimination victim",panel.transform,new Vector2(210,32),new Vector2(42,-26),24);
                victimName.alignment=TextAnchor.MiddleLeft;victimName.color=text.color;
                victimName.resizeTextForBestFit = true;
                victimName.resizeTextMinSize = 16;
                victimName.resizeTextMaxSize = 24;
                victimName.verticalOverflow = VerticalWrapMode.Overflow;
                var badge = CandyDisasterWarningCard.Panel((RectTransform)panel.transform, "Team life lost",
                    new Color32(31, 24, 47, 255), new Vector2(44, 57), new Vector2(183, 0), 1.6f);
                var arrow = CandyDisasterWarningCard.Label(badge.rectTransform, "↓", Color.white, 36,
                    new Vector2(42, 55), Vector2.zero);
                arrow.alignment = TextAnchor.MiddleCenter;
                arrow.verticalOverflow = VerticalWrapMode.Overflow;
                var victim = Portrait(panel.transform, text.font, -175, out var victimInitial);
                var killer = Portrait(panel.transform, text.font, -175, out var killerInitial);
                rows[i] = new Row
                {
                    group = group, message = text, action=action, victimName=victimName, victimPortrait = victim, victimInitial = victimInitial,
                    killerPortrait = killer, killerInitial = killerInitial, lifeBadge = badge, lifeArrow = arrow, rim = rim, stripe = stripe
                };
                panel.SetActive(false);
            }
        }

        static RawImage Portrait(Transform parent, Font font, float x, out Text initial)
        {
            var icon = new GameObject("Avatar portrait", typeof(RectTransform), typeof(RawImage));
            icon.transform.SetParent(parent, false);
            var portrait = icon.GetComponent<RawImage>();
            portrait.raycastTarget = false;
            portrait.rectTransform.sizeDelta = Vector2.one * PortraitSize;
            portrait.rectTransform.anchoredPosition = new Vector2(x, 0);
            var letter = new GameObject("Initial", typeof(RectTransform), typeof(Text));
            letter.transform.SetParent(icon.transform, false);
            initial = letter.GetComponent<Text>();
            initial.font = font;
            initial.fontStyle = FontStyle.Normal;
            initial.alignment = TextAnchor.MiddleCenter;
            initial.color = Color.white;
            initial.fontSize = 40;
            initial.raycastTarget = false;
            initial.rectTransform.sizeDelta = Vector2.one * PortraitSize;
            return portrait;
        }

        public void Update(IMatchRuntime match, bool visible)
        {
            var frame = match?.Frame;
            if (frame == null || frame.rules.mode == GameModeKind.MurderMystery)
            {
                owner = null;
                sequence = 0;
                epoch = null;
                roster.Clear();
                observed = null;
                notices.Clear();
                visible = false;
            }
            else
            {
                bool announce = owner == match && mode == frame.rules.mode;
                if (!announce)
                {
                    owner = match;
                    mode = frame.rules.mode;
                    sequence = 0;
                    epoch = null;
                    notices.Clear();
                    roster.Clear();
                }
                if (epoch != frame.eliminationEpoch)
                {
                    epoch = frame.eliminationEpoch;
                    sequence = 0;
                    notices.Clear();
                }
                bool active = frame.phase == RoundPhase.Playing || frame.phase == RoundPhase.Victory;
                visible &= active;
                if (!active) notices.Clear();
                if (observed != frame || !announce)
                {
                    Observe(match, frame, announce && active);
                    roster.Clear();
                    foreach (var player in frame.players) roster[player.id] = player;
                    observed = frame;
                }
            }

            float now = Time.unscaledTime;
            notices.RemoveAll(item => item.expires <= now);
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                bool show = visible && i < notices.Count;
                row.group.gameObject.SetActive(show);
                if (!show) continue;
                var notice = notices[notices.Count - 1 - i];
                bool paired = notice.killer != null;
                float entered = Mathf.SmoothStep(0, 1, (now - notice.expires + Lifetime) / .22f);
                row.group.alpha = entered * Mathf.Clamp01((notice.expires - now) / Fade);
                ((RectTransform)row.group.transform).anchoredPosition = new Vector2(-421 - (1 - entered) * 28, -56 - i * 99);
                row.victimPortrait.rectTransform.anchoredPosition = new Vector2(paired ? -112 : -175, 0);
                row.message.rectTransform.offsetMin = new Vector2(paired ? 151 : 80, paired ? 52 : 5);
                row.message.rectTransform.offsetMax = new Vector2(notice.lostLife.HasValue ? -63 : -12, paired ? -8 : -5);
                row.victimName.gameObject.SetActive(paired);
                row.lifeBadge.gameObject.SetActive(notice.lostLife.HasValue);
                if (notice.lostLife is Color teamColor)
                {
                    teamColor.a = 1;
                    row.lifeArrow.color = Color.Lerp(teamColor, Color.white, .35f);
                    row.lifeBadge.color = Color.Lerp(new Color(.12f, .07f, .22f), teamColor, .25f);
                }
                if (row.shownVictim != notice.victim || row.shownKiller != notice.killer)
                {
                    row.shownVictim = notice.victim;
                    row.shownKiller = notice.killer;
                    portraits.SetName(row.message, paired ? Name(notice.killer, match.LocalActorId) : Name(notice.victim, match.LocalActorId));
                    string first = row.message.text;
                    if (paired)
                    {
                        portraits.SetName(row.victimName, Name(notice.victim, match.LocalActorId));
                    }
                    else row.message.text = first + "\nwas eliminated";
                    row.action.text=paired?"ELIMINATED":"";
                    Color accent = notice.victim.id == match.LocalActorId ? new Color(1f, .52f, .58f) :
                        paired && notice.killer.id == match.LocalActorId ? new Color(.56f, 1f, .83f) : new Color(.72f, .63f, .95f);
                    row.stripe.color = accent;
                    row.rim.color = Color.Lerp(new Color(.15f, .10f, .27f), accent, .13f);
                    row.action.color = accent;
                }
                row.killerPortrait.gameObject.SetActive(paired);
                if (paired)
                    CandyScorePortraits.Show(row.killerPortrait, row.killerInitial, portraits.Get(match, notice.killer), notice.killer);
                CandyScorePortraits.Show(row.victimPortrait, row.victimInitial, portraits.Get(match, notice.victim), notice.victim);
            }
        }

        static string Name(MatchPlayerFrame player, string local) =>
            player.id == local ? "YOU" : CandyHudContent.Safe(player.name, 22);

        void Observe(IMatchRuntime match, MatchFrame frame, bool announce)
        {
            if (frame.eliminations == null || frame.eliminations.Length == 0)
            {
                return;
            }

            foreach (var entry in frame.eliminations)
            {
                if (entry.sequence <= sequence) continue;
                sequence = entry.sequence;
                if (!announce) continue;
                var victim = Find(match, frame, entry.victim, "Player");
                var killer = string.IsNullOrEmpty(entry.killer) ? null : Find(match, frame, entry.killer, "Attacker");
                if (notices.Count == Capacity) notices.RemoveAt(0);
                var team = victim.team < 0 ? null : System.Array.Find(frame.teams, row => row.id == victim.team);
                bool lostLife = mode == GameModeKind.TeamTickets ||
                    mode == GameModeKind.Vip && (victim.isVip ||
                        roster.TryGetValue(victim.id, out var prior) && prior.isVip);
                notices.Add(new Notice
                {
                    victim = victim, killer = killer, expires = Time.unscaledTime + Lifetime,
                    lostLife = lostLife && team != null ? team.color : (Color?)null
                });
            }
        }

        MatchPlayerFrame Find(IMatchRuntime match, MatchFrame frame, string id, string fallback)
        {
            var player = System.Array.Find(frame.players, item => item.id == id);
            if (player != null) return player;
            if (roster.TryGetValue(id, out player)) return player;
            var actor = match.FindActor(id);
            return new MatchPlayerFrame { id = id, name = actor?.DisplayName ?? fallback, color = actor?.Color ?? Color.white };
        }
    }
}
