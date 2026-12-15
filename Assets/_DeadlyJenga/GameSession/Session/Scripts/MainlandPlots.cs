using System;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public static class MainlandPlots
    {
        public struct Plot
        {
            public Rect pad;
            public bool north;
            public bool blocked;
            public float elevation;
        }

        static int[] Order(int count, System.Random random)
        {
            var order = new int[count];
            for (int i = 0; i < count; i++)
            {
                int j = random.Next(i+1);
                order[i] = order[j];
                order[j] = i;
            }
            return order;
        }

        public static Plot[] Streets(Rect[] buildings, int seed)
        {
            var lots = new Plot[buildings.Length];
            var order = Order(lots.Length, new System.Random(seed));
            const int columns = 9;
            int rows = (order.Length + columns - 1) / columns;
            float depth = 0;
            foreach (var b in buildings) depth = Mathf.Max(depth,b.height+2);
            for (int row = 0; row < rows; row++)
            {
                int first = row*columns, end = Math.Min(first+columns,order.Length);
                float x = 0;
                for (int j = first; j < end; j++) x -= Mathf.Ceil(buildings[order[j]].width+6)*.5f;
                float z = (row-(rows-1)*.5f)*(depth+11);
                for (int j = first; j < end; j++)
                {
                    float width = Mathf.Ceil(buildings[order[j]].width+6);
                    lots[j] = new Plot {pad=new Rect(x+2,z-depth*.5f,width-4,depth),north=row%2==0};
                    x += width;
                }
            }
            return lots;
        }

        // Re-home flexible occupants when a later building needs their lot.
        public static bool Fit(Rect[] buildings, Plot[] lots, int seed, out int[] assignment)
        {
            assignment = null;
            var random = new System.Random(seed);
            var order = Order(lots.Length,random);
            var owner = new int[lots.Length];
            var seen = new int[lots.Length];
            for (int i=0;i<lots.Length;i++)
            {
                owner[i]=-1;
                if (lots[i].blocked) continue;
                var pad=lots[i].pad;
                if (!(pad.width>0 && pad.height>0) || !float.IsFinite(pad.center.sqrMagnitude+lots[i].elevation)) return false;
                for(int j=0;j<i;j++) if(!lots[j].blocked && lots[j].pad.Overlaps(pad)) return false;
            }
            bool Place(int id,int stamp)
            {
                var size = buildings[id].size;
                if (!(size.x>0 && size.y>0)) return false;
                foreach(int j in order)
                {
                    if(seen[j]==stamp || lots[j].blocked || lots[j].pad.width<size.x || lots[j].pad.height<size.y) continue;
                    seen[j]=stamp;
                    if(owner[j]>=0 && !Place(owner[j],stamp)) continue;
                    owner[j]=id;
                    return true;
                }
                return false;
            }
            foreach(int id in Order(buildings.Length,random)) if(!Place(id,id+1)) return false;
            assignment=new int[buildings.Length];
            for(int i=0;i<owner.Length;i++) if(owner[i]>=0) assignment[owner[i]]=i;
            return true;
        }
    }
}
