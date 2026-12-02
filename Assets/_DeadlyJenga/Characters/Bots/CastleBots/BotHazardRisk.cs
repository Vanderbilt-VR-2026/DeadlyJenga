using System.Collections.Generic;
using UnityEngine;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastleBots
{
    public static class BotHazardRisk
    {
        const float CellSize=4;
        static readonly Dictionary<Vector3Int,float> cells=new Dictionary<Vector3Int,float>();
        static readonly List<DisasterFrame> tornadoes=new List<DisasterFrame>();
        static readonly List<WaveFrame> waves=new List<WaveFrame>();
        static readonly List<Bounds> largeRegions=new List<Bounds>();
        static float refreshAt=-1;
        static IWorldQuery sampledWorld;
        static int sampledRevision;
        static int sampleVersion;
        static Vector3Int Cell(Vector3 p)=>new Vector3Int(Mathf.FloorToInt(p.x/CellSize),Mathf.FloorToInt(p.y/CellSize),Mathf.FloorToInt(p.z/CellSize));
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset(){refreshAt=-1;sampledWorld=null;sampleVersion++;cells.Clear();tornadoes.Clear();waves.Clear();largeRegions.Clear();}
        static void Add(Bounds bounds,float cost)
        {
            var min=Cell(bounds.min);var max=Cell(bounds.max);
            // Very large meteors cover the arena, so bound raster work to its playable volume.
            var world=Services.World;
            if(world!=null){var area=world.PlayableBounds;area.Expand(8);min=Vector3Int.Max(min,Cell(area.min));max=Vector3Int.Min(max,Cell(area.max));}
            long volume=(long)(max.x-min.x+1)*(max.y-min.y+1)*(max.z-min.z+1);if(volume>256){largeRegions.Add(bounds);return;}
            for(int x=min.x;x<=max.x;x++)for(int y=min.y;y<=max.y;y++)for(int z=min.z;z<=max.z;z++)
            {var key=new Vector3Int(x,y,z);if(!cells.TryGetValue(key,out float old)||cost>old)cells[key]=cost;}
        }
        static void Refresh()
        {
            var world = Services.World;
            int revision = (world as ISyncedWorld)?.Revision ?? 0;
            if (ReferenceEquals(world, sampledWorld) && sampledRevision == revision && Time.time < refreshAt) return;
            sampledWorld = world;
            sampledRevision = revision;
            refreshAt = Time.time + .5f;
            sampleVersion++;
            cells.Clear(); tornadoes.Clear(); waves.Clear(); largeRegions.Clear();
            foreach(var source in DisasterStates.Active)
            {
                var frame=source.Capture();if(frame==null)continue;
                if(frame.kind=="Fire"&&frame.blocks!=null&&world!=null)
                    foreach(int index in frame.blocks)
                    {
                        if(index<0||index>=world.Blocks.Count)continue;var body=world.Blocks[index];if(!body)continue;
                        var collider=body.GetComponent<Collider>();if(!collider)continue;var b=collider.bounds;b.Expand(1.2f);Add(b,8);
                    }
                else if(frame.kind=="Tornado")tornadoes.Add(frame);
                else if((frame.kind=="MeteorShower"||frame.kind=="PlanetKillerMeteor")&&frame.points!=null)
                    foreach(var point in frame.points)
                    {
                        var predicted=point.position+point.velocity*.5f;float diameter=Mathf.Max(2,point.size+3);
                        Add(new Bounds(predicted,Vector3.one*diameter),7);
                    }
            }
            foreach(var source in Tracked.Waves){var wave=source.Wave;if(wave.active)waves.Add(wave);}
        }
        // Sample intermediate exposure even when both landings are outside the danger.
        // For nonwalking links these are conservative corridor samples, not a physics forecast.
        public static float CorridorCost(Vector3 start, Vector3 end) => CorridorCost(start, end, null);
        internal static float CorridorCost(Vector3 start, Vector3 end, FallingBlockThreats debris)
        {
            Refresh();
            if (cells.Count == 0 && largeRegions.Count == 0 && tornadoes.Count == 0 && waves.Count == 0 &&
                (debris == null || !debris.Any)) return 0;
            int segments = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(start, end) / 1.5f), 2, 8);
            float peak = 0;
            for (int i = 1; i <= segments; i++)
            {
                Vector3 point = Vector3.Lerp(start, end, (float)i / segments);
                peak = Mathf.Max(peak, SampledCost(point) + (debris?.Cost(point) ?? 0));
            }
            return peak;
        }
        public static float Cost(Vector3 point)
        {
            Refresh();
            return SampledCost(point);
        }
        internal static int PreparePointSampling()
        {
            Refresh();
            return sampleVersion;
        }
        internal static bool HasSampledRisk => cells.Count != 0 || largeRegions.Count != 0 || tornadoes.Count != 0 || waves.Count != 0;
        internal static float SampledCost(Vector3 point)
        {
            float risk=cells.TryGetValue(Cell(point),out float cell)?cell:0;
            foreach(var region in largeRegions)if(region.Contains(point))risk=Mathf.Max(risk,7);
            foreach(var tornado in tornadoes)
            {
                float reach=tornado.values!=null&&tornado.values.Length>3?tornado.values[3]:10;
                float distance=Vector3.ProjectOnPlane(point-tornado.center,Vector3.up).magnitude;
                if(distance<reach+2)risk+=Mathf.Max(0,1-distance/(reach+2))*7;
            }
            foreach(var wave in waves)
            {
                if(point.y>wave.waterHeight+wave.height+1)continue;
                var forward=Vector3.ProjectOnPlane(wave.direction,Vector3.up).normalized;if(forward.sqrMagnitude<.5f)continue;
                var delta=point-wave.center;float along=Vector3.Dot(delta,forward),across=Mathf.Abs(Vector3.Dot(delta,Vector3.Cross(Vector3.up,forward)));
                float sideDistance = wave.width * .5f + 1 - across;
                float rearDistance = along + wave.depth * .5f + 1;
                if (sideDistance <= 0 || rearDistance <= 0 || along >= wave.depth * .5f + wave.speed * .6f + 1) continue;
                // Even a landing still inside the wave can make progress toward a safe exit.
                float climbDistance = wave.waterHeight + wave.height + 1 - point.y;
                float escapeDistance = Mathf.Min(sideDistance, Mathf.Min(rearDistance, climbDistance));
                risk += 6 + .5f * escapeDistance;
            }
            return risk;
        }
    }
}
