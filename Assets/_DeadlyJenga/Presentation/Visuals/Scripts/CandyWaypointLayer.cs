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
        readonly List<Image> vipUnderlines = new List<Image>();
        readonly List<Rect> occupied=new List<Rect>();
        readonly Vector2 size=new Vector2(238,68);
        static readonly Vector2 VipSize = new(260, 90);
        int used;
        public CandyWaypointLayer(RectTransform root){this.root=root;}
        public void Begin(bool mystery,bool choices=false)
        {
            used=0;occupied.Clear();
            occupied.Add(new Rect(255,-145,375,450));
            if(!mystery)occupied.Add(new Rect(-630,90,420,245));
            if(mystery){occupied.Add(new Rect(-172,147,344,72));occupied.Add(new Rect(-630,-200,420,550));occupied.Add(new Rect(-235,-70,470,110));if(choices)occupied.Add(new Rect(-235,40,470,120));}
        }
        public void End(){for(int i=used;i<labels.Count;i++)CandyHudCards.Visible(labels[i],false);}
        public bool Show(Camera eye,Vector3 world,string title,Color accent,string vipRole=null)
        {
            if(!eye||used>=8)return false;
            bool vip = vipRole != null;
            var cardSize = vip ? VipSize : size;
            var p=eye.WorldToViewportPoint(world);var delta=eye.transform.InverseTransformPoint(world);
            Vector2 projected;
            var canvas=root.GetComponent<Canvas>();
            if(p.z>0&&RectTransformUtility.ScreenPointToLocalPointInRectangle(root,eye.WorldToScreenPoint(world),canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:eye,out var local))projected=local;
            else projected=new Vector2(delta.x>=0?580:-580,-105);
            var bounds=new Rect(-600,-145,1200,325);Rect placed=default;bool found=false;
            for(int attempt=0;attempt<11;attempt++)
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
                var parent = (RectTransform)label.transform.parent;
                var line = CandyDisasterWarningCard.Child<Image>(parent, "Friendly VIP underline",
                    new Vector2(92, 3), new Vector2(0, -10));
                vipUnderlines.Add(line);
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
            var underline = vipUnderlines[slot];
            var readout = vipDetails[slot];
            label.name = vipRole ?? "Objective waypoint";
            label.fontSize = vip ? 26 : 16;
            label.verticalOverflow = vip ? VerticalWrapMode.Overflow : VerticalWrapMode.Truncate;
            label.rectTransform.offsetMin = new Vector2(12, vip ? 38 : 3);
            label.rectTransform.offsetMax = new Vector2(-12, vip ? -28 : -19);
            CandyHudCards.Place(label, placed.center, cardSize);
            label.text = vip ? title : title + "\n<color=#F4DCFF><size=14>" + CandyHudContent.Direction(eye, world) + "</size></color>";
            var emblem = label.transform.parent.GetChild(1).GetComponent<Image>();
            var markerColor = Color.Lerp(accent, Color.white, .21f);
            markerColor.a = 1;
            emblem.color = vip ? markerColor : Color.Lerp(Color.white, accent, .42f);
            emblem.rectTransform.sizeDelta = Vector2.one * (vip ? 38 : 20);
            underline.color = markerColor;
            underline.gameObject.SetActive(vipRole == "Friendly VIP blip");
            readout.gameObject.SetActive(vip);
            if (vip)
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
