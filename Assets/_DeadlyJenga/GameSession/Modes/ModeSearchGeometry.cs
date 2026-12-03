using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public static class ModeSearchGeometry
    {
        public static void Midfield(Vector3 feet,Vector3 center,IList<Vector3> supports,bool visibleAttack,List<Vector3> result)
        {
            result.Clear();if(visibleAttack)return;
            var best=new Vector3[8];var scores=new float[8];var found=new bool[8];
            float current=Vector3.ProjectOnPlane(feet-center,Vector3.up).magnitude;
            foreach(var point in supports)
            {
                var offset=point-feet;float rise=offset.y;offset.y=0;float distance=offset.magnitude;
                float central=Vector3.ProjectOnPlane(point-center,Vector3.up).magnitude;
                if(rise>10.5f||rise< -20||distance>40||current>12&&central>=current-1||current<=12&&central>12)continue;
                int sector=Mathf.Clamp(Mathf.FloorToInt((Mathf.Atan2(point.z-center.z,point.x-center.x)+Mathf.PI)/(Mathf.PI*.25f)),0,7);
                float score=-central*.04f-distance*.01f;
                if(!found[sector]||score>scores[sector]){found[sector]=true;scores[sector]=score;best[sector]=point;}
            }
            for(int i=0;i<8;i++)if(found[i])result.Add(best[i]);
        }
        internal sealed class MidfieldSupports
        {
            readonly List<Support> points = new();
            Vector3 center;
            bool prepared;

            readonly struct Support
            {
                public readonly Vector3 point;
                public readonly float central;
                public readonly int sector;

                public Support(Vector3 point, Vector3 center)
                {
                    this.point = point;
                    central = Vector3.ProjectOnPlane(point - center, Vector3.up).magnitude;
                    sector = Mathf.Clamp(Mathf.FloorToInt((Mathf.Atan2(point.z - center.z,
                        point.x - center.x) + Mathf.PI) / (Mathf.PI * .25f)), 0, 7);
                }
            }

            public void Invalidate() => prepared = false;

            public void Select(Vector3 feet, Vector3 worldCenter, List<Vector3> supports, List<Vector3> result)
            {
                if (!prepared || !center.Equals(worldCenter))
                {
                    center = worldCenter;
                    points.Clear();
                    foreach (var point in supports) points.Add(new Support(point, center));
                    prepared = true;
                }

                result.Clear();
                Span<Vector3> best = stackalloc Vector3[8];
                Span<float> scores = stackalloc float[8];
                int found = 0;
                float current = Vector3.ProjectOnPlane(feet - center, Vector3.up).magnitude;
                foreach (var support in points)
                {
                    var offset = support.point - feet;
                    if (offset.y > 10.5f || offset.y < -20 ||
                        (current > 12 && support.central >= current - 1) ||
                        (current <= 12 && support.central > 12)) continue;

                    offset.y = 0;
                    float distance = offset.magnitude;
                    if (distance > 40) continue;
                    int sector = support.sector;
                    int bit = 1 << sector;
                    float score = -support.central * .04f - distance * .01f;
                    if ((found & bit) == 0 || score > scores[sector])
                    {
                        found |= bit;
                        scores[sector] = score;
                        best[sector] = support.point;
                    }
                }
                for (int i = 0; i < best.Length; i++)
                    if ((found & (1 << i)) != 0) result.Add(best[i]);
            }
        }

        public static void OuterCrossings(Vector3 feet,Vector3 center,IList<Vector3> supports,float safeDrop,List<Vector3> result)
        {
            result.Clear();
            var best=new Vector3[8];var scores=new float[8];var found=new bool[8];
            float current=Vector3.ProjectOnPlane(feet-center,Vector3.up).magnitude;
            foreach(var point in supports)
            {
                var delta=point-feet;float rise=delta.y;delta.y=0;
                float distance=delta.magnitude;
                var radial=Vector3.ProjectOnPlane(point-center,Vector3.up);
                if(distance<7||distance>38||rise>10||rise< -safeDrop||
                    current<13&&radial.magnitude<current+5)continue;
                int sector=Mathf.Clamp(Mathf.FloorToInt((Mathf.Atan2(delta.z,delta.x)+Mathf.PI)/(Mathf.PI*.25f)),0,7);
                float score=Mathf.Min(radial.magnitude,30)*.1f-distance*.045f-Mathf.Max(0,-rise)*.015f+rise*.035f;
                if(found[sector]&&score<=scores[sector])continue;
                found[sector]=true;scores[sector]=score;best[sector]=point;
            }
            for(int i=0;i<8;i++)if(found[i])result.Add(best[i]);
        }
        public static void Select(Vector3 feet,IList<Vector3> supports,bool visibleAttack,List<Vector3> result)
        {
            result.Clear();if(visibleAttack)return;
            var best=new Vector3[8];var scores=new float[8];var found=new bool[8];
            foreach(var point in supports)
            {
                var offset=point-feet;float rise=offset.y;offset.y=0;float distance=offset.magnitude;
                if(rise<1.5f||rise>10.5f||distance>24)continue;
                int sector=Mathf.Clamp(Mathf.FloorToInt((Mathf.Atan2(offset.z,offset.x)+Mathf.PI)/(Mathf.PI*.25f)),0,7);
                float score=AscentUtility(rise,distance);
                if(!found[sector]||score>scores[sector]){found[sector]=true;scores[sector]=score;best[sector]=point;}
            }
            for(int i=0;i<8;i++)if(found[i])result.Add(best[i]);
            if(result.Count>=8)return;
            System.Array.Clear(found,0,found.Length);

            // A floor can wrap around a wall before the next climb becomes discoverable.
            foreach(var point in supports)
            {
                var offset=point-feet;float rise=offset.y;offset.y=0;float distance=offset.magnitude;
                if(rise< -1||rise>=1.5f||distance<2.5f||distance>12)continue;
                int sector=Mathf.Clamp(Mathf.FloorToInt((Mathf.Atan2(offset.z,offset.x)+Mathf.PI)/(Mathf.PI*.25f)),0,7);
                float score=-Mathf.Abs(distance-5)-Mathf.Abs(rise);
                if(!found[sector]||score>scores[sector]){found[sector]=true;scores[sector]=score;best[sector]=point;}
            }
            int lateralLimit = result.Count == 0 ? 8 : Mathf.Min(8, result.Count+2);
            for(int i=0;i<8&&result.Count<lateralLimit;i++)if(found[i])result.Add(best[i]);
        }

        public static bool VipScoutUtility(Vector3 feet,Vector3 anchor,Vector3 point,out float utility)
        {
            Vector3 step=point-feet;
            float rise=step.y;
            step.y=0;
            float distance=step.magnitude;
            float remaining=Vector3.ProjectOnPlane(anchor-point,Vector3.up).magnitude;
            float distanceToAnchor=Vector3.ProjectOnPlane(anchor-feet,Vector3.up).magnitude;
            float progress=distanceToAnchor-remaining;
            utility=0;
            if (distance<4 || distance>28 || rise>8 || rise<-12) return false;
            // Within the public start area, circle cover and try nearby higher ground.
            if (distanceToAnchor<=9 && remaining<=10 && distance<=14 && rise>=-3)
            {
                utility=1-Mathf.Abs(distance-7)*.12f-remaining*.06f+Mathf.Clamp(rise,-3,4)*.18f;
                return true;
            }
            if (progress<2) return false;
            utility=Mathf.Clamp(progress*.17f-Mathf.Abs(distance-15)*.09f-Mathf.Abs(rise)*.12f,-3,4);
            return true;
        }

        public static float AscentUtility(float rise,float horizontalDistance)
            => .7f - Mathf.Abs(rise-4)*.095f-horizontalDistance*.035f;
    }
}
