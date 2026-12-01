using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    internal sealed class CandyEliminationFeed
    {
        const int Capacity = 4;
        const int PortraitSize = 40;
        const float Lifetime = 4, Fade = .8f;
        struct Notice
        {
            public MatchPlayerFrame victim, killer;
            public float expires;
        }

        sealed class Row
        {
            public CanvasGroup group;
            public MatchPlayerFrame shownVictim, shownKiller;
            public Text message, action, victimName, victimInitial, killerInitial;
            public RawImage victimPortrait, killerPortrait;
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
                // Top-right stack, newest first, like most multiplayer kill feeds.
                var text = CandyHudCards.Create(parent, "Elimination feed", new Vector2(430, 112 - i * 82),
                    new Vector2(380, 76), 21, TextAnchor.MiddleLeft);
                var panel = text.transform.parent.gameObject;
                var group = panel.AddComponent<CanvasGroup>();
                group.blocksRaycasts = group.interactable = false;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.resizeTextForBestFit = false;
                text.supportRichText = false;
                text.font=Resources.Load<Font>("Fonts/Fredoka-Bold") ?? text.font;text.fontStyle=FontStyle.Normal;
                text.lineSpacing=.9f;
                var action=CandyResultsHud.Label("Elimination action",panel.transform,new Vector2(262,18),new Vector2(53,-1),13);
                action.alignment=TextAnchor.MiddleLeft;action.color=CandyHudCards.Accent;
                var victimName=CandyResultsHud.Label("Elimination victim",panel.transform,new Vector2(262,26),new Vector2(53,-22),21);
                victimName.alignment=TextAnchor.MiddleLeft;victimName.color=text.color;
                var victim = Portrait(panel.transform, text.font, -160, out var victimInitial);
                var killer = Portrait(panel.transform, text.font, -160, out var killerInitial);
                rows[i] = new Row
                {
                    group = group, message = text, action=action, victimName=victimName, victimPortrait = victim, victimInitial = victimInitial,
                    killerPortrait = killer, killerInitial = killerInitial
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
            initial.fontSize = 34;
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
                row.group.alpha = Mathf.Clamp01((notice.expires - now) / Fade);
                row.victimPortrait.rectTransform.anchoredPosition = new Vector2(paired ? -114 : -160, 0);
                row.message.rectTransform.offsetMin = new Vector2(paired ? 108 : 60, paired ? 46 : 5);
                row.message.rectTransform.offsetMax = new Vector2(-12, paired ? -3 : -5);
                row.victimName.gameObject.SetActive(paired);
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
                    bool died=notice.victim.id==match.LocalActorId, scored=paired&&notice.killer.id==match.LocalActorId;
                    var face=row.group.GetComponent<Image>();
                    face.color=died?new Color(.32f,.07f,.13f,.94f):scored?new Color(.07f,.20f,.17f,.94f):CandyHudCards.Background;
                    CandyHudCards.Trim(face,died?CandyHudCards.Coral:scored?new Color(.35f,1f,.77f,.95f):new Color(.67f,.36f,.87f,.85f));
                    row.action.color=died?new Color(1f,.62f,.60f):scored?new Color(.45f,1f,.80f):CandyHudCards.Accent;
                }
                row.killerPortrait.gameObject.SetActive(paired);
                if (paired)
                    CandyScorePortraits.Show(row.killerPortrait, row.killerInitial, portraits.Get(match, notice.killer), notice.killer);
                CandyScorePortraits.Show(row.victimPortrait, row.victimInitial, portraits.Get(match, notice.victim), notice.victim);
            }
        }

        static string Name(MatchPlayerFrame player, string local) =>
            player.id == local ? "YOU" : CandyHudContent.Safe(player.name, 64);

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
                notices.Add(new Notice { victim = victim, killer = killer, expires = Time.unscaledTime + Lifetime });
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
