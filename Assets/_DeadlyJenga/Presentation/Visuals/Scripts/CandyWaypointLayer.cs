using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    // A bounded pool; fixed HUD panels and other markers reserve their screen space.
    public sealed class CandyWaypointLayer
    {
        readonly RectTransform root;
        readonly List<Text> labels=new List<Text>();
        readonly List<Text> vipDetails = new();
        readonly List<(int distance, string direction, string level)> vipReadouts = new();
        readonly List<Text> vipArrows = new();
        readonly List<Image> vipUnderlines = new List<Image>();
        readonly List<Rect> occupied=new List<Rect>();
        readonly Vector2 size=new Vector2(238,68);
        static readonly Vector2 VipSize = new(232, 91);
        static readonly Vector2 AnchoredVipSize = new(166, 84);
        int used;
        bool introObscuresCenter;
        static readonly Rect ModeIntroArea = new(-605, -176, 736, 258);
        public CandyWaypointLayer(RectTransform root){this.root=root;}
        public void Begin(bool mystery,bool choices=false)
        {
            used=0;occupied.Clear();
            introObscuresCenter = false;
            occupied.Add(new Rect(255,-145,375,450));
            if(!mystery)occupied.Add(new Rect(-630,90,420,245));
            if(mystery){occupied.Add(new Rect(-172,147,344,72));occupied.Add(new Rect(-630,-200,420,550));occupied.Add(new Rect(-235,-70,470,110));if(choices)occupied.Add(new Rect(-235,40,470,120));}
        }
        public void BeginVip(bool introVisible)
        {
            Begin(false);
            introObscuresCenter = introVisible;
            if (introVisible) occupied.Add(ModeIntroArea);
            occupied.Add(new Rect(-215, 170, 430, 66));
        }

        public void End(){for(int i=used;i<labels.Count;i++)CandyHudCards.Visible(labels[i],false);}
        public bool Show(Camera eye,Vector3 world,string title,Color accent,string vipRole=null)
        {
            if(!eye||used>=8)return false;
            bool vip = vipRole != null;
            var delta = eye.transform.InverseTransformPoint(world);
            var canvas = root.GetComponent<Canvas>();
            Vector2 local = default;
            bool projectedFromWorld;
            if (vip && canvas.renderMode == RenderMode.WorldSpace)
            {
                // Intersect one head-centered ray with the actual HUD plane. Each eye renders
                // the same geometry, with the same depth as the rest of the headset HUD.
                var plane = new Plane(root.forward, root.position);
                var ray = new Ray(eye.transform.position, (world - eye.transform.position).normalized);
                float distance = 0;
                projectedFromWorld = delta.z > .01f && plane.Raycast(ray, out distance);
                if (projectedFromWorld) local = root.InverseTransformPoint(ray.GetPoint(distance));
            }
            else
            {
                projectedFromWorld = delta.z > 0 && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    root, eye.WorldToScreenPoint(world, Camera.MonoOrStereoscopicEye.Mono),
                    canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : eye, out local);
            }
            var safeArea = new Rect(-550, -282, 1100, 485);
            bool anchoredVip = vip && projectedFromWorld && safeArea.Contains(local) &&
                (!introObscuresCenter || !ModeIntroArea.Contains(local));
            var cardSize = anchoredVip ? AnchoredVipSize : vip ? VipSize : size;
            // Behind the player, keep the sideways component of the bearing. An exactly
            // rearward target points down until the player picks a direction to turn.
            Vector2 bearing = new(delta.x, delta.z > 0 ? delta.y : -Mathf.Max(Mathf.Abs(delta.y), -delta.z * .65f));
            if (bearing.sqrMagnitude < .0001f) bearing = Vector2.down;
            Vector2 projected = vip && !anchoredVip
                ? bearing.normalized * new Vector2(680, 345)
                : projectedFromWorld ? local : new Vector2(delta.x >= 0 ? 580 : -580, -105);
            var bounds = vip ? safeArea : new Rect(-600,-145,1200,325);
            // The emblem is 14 units down from the card's top edge. Place it on the actual projection.
            Vector2 anchoredCenter = projected - Vector2.up * (cardSize.y * .5f - 14);
            Rect placed = anchoredVip ? new Rect(anchoredCenter - cardSize * .5f, cardSize) : default;
            bool found = anchoredVip;
            for(int attempt=0;!found&&attempt<11;attempt++)
            {
                float nudge = cardSize.y + 6;
                var point=projected+new Vector2(0,attempt==0?0:((attempt+1)/2)*(attempt%2==1?nudge:-nudge));
                point.x=Mathf.Clamp(point.x,bounds.xMin+cardSize.x/2,bounds.xMax-cardSize.x/2);point.y=Mathf.Clamp(point.y,bounds.yMin+cardSize.y/2,bounds.yMax-cardSize.y/2);
                var candidate=new Rect(point-cardSize/2,cardSize);bool overlaps=false;foreach(var reserved in occupied)if(reserved.Overlaps(candidate)){overlaps=true;break;}
                if(overlaps)
                {
                    point.x=Mathf.Clamp(point.x, -90,120);candidate=new Rect(point-cardSize/2,cardSize);overlaps=false;
                    foreach(var reserved in occupied)if(reserved.Overlaps(candidate)){overlaps=true;break;}
                }
                if(!overlaps){placed=candidate;found=true;break;}
            }
            if(!found)return false;
            Text label;
            if (used == labels.Count)
            {
                label = CandyHudCards.Create(root, "Objective waypoint", Vector2.zero, size, 16, TextAnchor.MiddleCenter);
                CandyHudCards.Emblem(label, "gem", Color.white, true);
                labels.Add(label);
                var gemOutline = label.transform.parent.GetChild(1).gameObject.AddComponent<Outline>();
                gemOutline.effectColor = new Color(.09f,.04f,.16f,.95f);
                gemOutline.effectDistance = new Vector2(2,-2);
                var parent = (RectTransform)label.transform.parent;
                var line = CandyDisasterWarningCard.Child<Image>(parent, "Friendly VIP underline",
                    new Vector2(92, 3), new Vector2(0, -10));
                vipUnderlines.Add(line);
                var arrow = CandyDisasterWarningCard.Child<Text>(parent, "VIP bearing arrow", new Vector2(43, 47), new Vector2(-89, 10));
                arrow.font = label.font;
                arrow.text = "▲";
                arrow.fontSize = 37;
                arrow.alignment = TextAnchor.MiddleCenter;
                arrow.raycastTarget = false;
                var arrowOutline = arrow.gameObject.AddComponent<Outline>();
                arrowOutline.effectColor = new Color(.025f,.02f,.05f,1);
                arrowOutline.effectDistance = new Vector2(2,-2);
                vipArrows.Add(arrow);
                var detail = CandyDisasterWarningCard.Child<Text>(parent, "VIP distance and direction", new Vector2(248, 25), new Vector2(0, -25));
                detail.font = label.font;
                detail.fontStyle = FontStyle.Bold;
                detail.fontSize = 18;
                detail.alignment = TextAnchor.MiddleCenter;
                detail.color = Color.white;
                var outline = detail.gameObject.AddComponent<Outline>();
                outline.effectColor = Color.black;
                outline.effectDistance = new Vector2(1.5f, -1.5f);
                vipDetails.Add(detail);
                vipReadouts.Add((-1, null, null));
            }
            else label = labels[used];
            int slot = used++;
            var arrowCue = vipArrows[slot];
            var underline = vipUnderlines[slot];
            var readout = vipDetails[slot];
            label.name = vipRole ?? "Objective waypoint";
            label.fontSize = vip ? 26 : 16;
            label.verticalOverflow = vip ? VerticalWrapMode.Overflow : VerticalWrapMode.Truncate;
            label.rectTransform.offsetMin = new Vector2(5, anchoredVip ? 6 : vip ? 29 : 3);
            label.rectTransform.offsetMax = new Vector2(-5, vip ? -33 : -19);
            CandyHudCards.Place(label, placed.center, cardSize);
            label.text = vip ? title : title + "\n<color=#F4DCFF><size=14>" + CandyHudContent.Direction(eye, world) + "</size></color>";
            var emblem = label.transform.parent.GetChild(1).GetComponent<Image>();
            bool friendly = vipRole == "Friendly VIP blip";
            var markerColor = Color.Lerp(accent, Color.white, friendly ? .35f : .17f);
            markerColor.a = 1;
            emblem.color = vip ? markerColor : Color.Lerp(Color.white, accent, .42f);
            emblem.rectTransform.anchoredPosition = new Vector2(0, vip ? -14 : -9);
            emblem.rectTransform.sizeDelta = Vector2.one * (vip ? friendly ? 57 : 50 : 20);
            label.color = friendly ? markerColor : Color.white;
            arrowCue.gameObject.SetActive(vip && !anchoredVip);
            if (vip && !anchoredVip)
            {
                arrowCue.color = markerColor;
                arrowCue.rectTransform.localRotation = Quaternion.Euler(0, 0, Vector2.SignedAngle(Vector2.up, bearing));
            }
            underline.color = markerColor;
            underline.rectTransform.anchoredPosition = new Vector2(0, anchoredVip ? -20 : -10);
            underline.gameObject.SetActive(friendly);
            readout.gameObject.SetActive(vip && !anchoredVip);
            if (vip && !anchoredVip)
            {
                var difference = world - eye.transform.position;
                float angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up),
                    Vector3.ProjectOnPlane(difference, Vector3.up), Vector3.up);
                string direction = Mathf.Abs(angle) > 140 ? "BEHIND" : angle > 35 ? "RIGHT" : angle < -35 ? "LEFT" : "AHEAD";
                string level = difference.y > 3 ? " · ABOVE" : difference.y < -3 ? " · BELOW" : "";
                var detail = (Mathf.RoundToInt(difference.magnitude), direction, level);
                if (!vipReadouts[slot].Equals(detail))
                {
                    vipReadouts[slot] = detail;
                    readout.text = $"{detail.Item1} m · {direction}{level}";
                }
            }
            CandyHudCards.Visible(label,true);occupied.Add(placed);return true;
        }
    }
}
