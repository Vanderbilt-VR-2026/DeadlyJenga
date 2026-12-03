using System.Collections.Generic;
using UnityEngine;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastleBots
{
    public static class BotHazardRisk
    {
        const float CellSize=4;
        struct HazardCell
        {
            public float cost;
            public int firstFire,secondFire,thirdFire,overflowFire;
        }
        static readonly Dictionary<Vector3Int,HazardCell> cells=new();
        static readonly List<ExposureRegion> fires=new();
        struct FireGroup
        {
            public Bounds bounds;
            public int head;
            public float highestRisk;
        }
        static readonly List<FireGroup> fireGroups=new();
        static readonly List<(int fire,int next)> fireLinks=new();
        static readonly List<DisasterFrame> tornadoes=new List<DisasterFrame>();
        static readonly List<WaveExposure> waves=new List<WaveExposure>();
        static readonly Dictionary<Rigidbody,float> waveSupportRisk=new();
        readonly struct WaveExposure
        {
            readonly Vector3 center,forward,across;
            readonly float halfWidth,halfDepth,top,advance,warningSeconds;
            readonly IWaveSurfaceProfile profile;
            readonly IWaveSupportForecast supportForecast;
            readonly WaveFrame frame;
            readonly float water,height,heightRate,depth,width,crest;
            public WaveExposure(WaveFrame wave,IWaveSurfaceProfile profile,IWaveSupportForecast supportForecast)
            {
                this.profile=profile;
                this.supportForecast=supportForecast;
                frame=wave;
                water=wave.waterHeight;height=wave.height;heightRate=Mathf.Max(0,wave.heightRate);
                depth=wave.depth;width=wave.width;crest=(profile?.CrestAlong??0)*depth;
                center=wave.center;
                forward=Vector3.ProjectOnPlane(wave.direction,Vector3.up).normalized;
                across=Vector3.Cross(Vector3.up,forward);
                halfWidth=wave.width*.5f+1;
                halfDepth=wave.depth*.5f+1;
                top=wave.waterHeight+wave.height+1;
                // A shaped crest can rule out dry ground and give time for several legal climbs.
                warningSeconds=profile!=null ? 8f : 1.5f;
                advance=Mathf.Max(0,wave.speed)*warningSeconds;
            }
            public float SupportRisk(Collider collider)
            {
                if(supportForecast==null)return 0;
                float wetDepth=supportForecast.SupportContactDepth(collider,frame,warningSeconds);
                if(supportForecast is IWaveBearingSupportForecast bearing)
                    wetDepth=Mathf.Max(wetDepth,bearing.BearingContactDepth(collider,frame,warningSeconds)*.5f);
                return wetDepth>.02f ? 1+wetDepth*.5f : 0;
            }
            public float Risk(Vector3 point)
            {
                if(point.y>top+(profile==null?0:heightRate*1.5f) || forward.sqrMagnitude<.5f)return 0;
                var delta=point-center;
                float along=Vector3.Dot(delta,forward);
                float sideDistance=halfWidth-Mathf.Abs(Vector3.Dot(delta,across));
                float rearDistance=Mathf.Min(along,halfDepth)+halfDepth;
                float ahead=along-halfDepth;
                if(sideDistance<=0 || rearDistance<=0 || ahead>0 && ahead>=advance)return 0;
                float ceiling=top;
                if(profile!=null && depth>0 && width>0)
                {
                    // A stationary point sees the profile pass from front to back. Check present water
                    // and the closest approach of the crest within the warning horizon.
                    float currentAlong=along/depth, lateral=Vector3.Dot(delta,across)/width;
                    float peakAlong=advance>0 && profile is IWavePeakProfile shaped
                        ? shaped.PeakAlong((along-advance)/depth,currentAlong,lateral)
                        : Mathf.Clamp(crest,along-advance,along)/depth;
                    float fraction=profile.SurfaceFraction(peakAlong,lateral);
                    float seconds=advance>0 ? Mathf.Clamp((currentAlong-peakAlong)*depth*warningSeconds/advance,0,1.5f) : 0;
                    float predicted=(height+heightRate*seconds)*fraction;
                    float present=peakAlong==currentAlong ? height*fraction : height*profile.SurfaceFraction(currentAlong,lateral);
                    float wetDepth=water+Mathf.Max(present,predicted)-point.y;
                    if(wetDepth<=0)return 0;
                    ceiling=point.y+wetDepth;
                }
                float exitDistance=Mathf.Min(sideDistance,Mathf.Min(rearDistance,ceiling-point.y));
                float risk=6+.5f*exitDistance;
                // Ahead of the crest, moving away buys time. Inside it, favor the nearest exit.
                return ahead>0 ? risk*(1-ahead/advance) : risk;
            }
        }
        static readonly List<DragonBreath> breaths=new List<DragonBreath>();
        readonly struct DragonBreath
        {
            readonly Vector3 mouth, direction;
            readonly float length, clearance;
            public DragonBreath(Vector3 mouth, Vector3 end, float scale)
            {
                this.mouth = mouth;
                var span = end - mouth;
                length = span.magnitude;
                direction = length > .001f ? span / length : Vector3.zero;
                clearance = Mathf.Clamp(scale * .075f, .1f, .6f) + .8f;
            }
            public float Risk(Vector3 feet, Vector3 destination)
            {
                // Compare the finite flame to the moving actor's torso, including short crossings.
                var offset = feet + Vector3.up * .8f - mouth;
                var route = destination - feet;
                float routeLengthSq = route.sqrMagnitude;
                float along = Vector3.Dot(offset, direction);
                float speedAlong = Vector3.Dot(route, direction);
                var lateral = route - direction * speedAlong;
                float travel = lateral.sqrMagnitude > .000001f
                    ? Mathf.Clamp01(-Vector3.Dot(offset - direction * along, lateral) / lateral.sqrMagnitude) : 0;
                float flame = Mathf.Clamp(along + travel * speedAlong, 0, length);
                if (routeLengthSq > .000001f)
                    travel = Mathf.Clamp01(Vector3.Dot(direction * flame - offset, route) / routeLengthSq);
                float distanceSq = (offset + route * travel - direction * flame).sqrMagnitude;
                return distanceSq < clearance * clearance ? 8 * (1 - distanceSq / (clearance * clearance)) : 0;
            }
        }
        const float IndexedFireStandingHeight = 1.7f;
        readonly struct ExposureRegion
        {
            public readonly Bounds bounds;
            readonly float cost;
            public readonly bool burning;
            public ExposureRegion(Bounds bounds,float cost,bool burning)
            {this.bounds=bounds;this.cost=cost;this.burning=burning;}
            public Bounds FireFeetBounds(float lift)
            {
                if (!burning || lift<=0) return bounds;
                var adjusted=bounds;
                adjusted.SetMinMax(bounds.min+Vector3.up*lift,bounds.max);
                return adjusted;
            }
            public float CrossingCost(in Ray ray, float distance,float fireFeetLift=0)
            {
                return FireFeetBounds(fireFeetLift).IntersectRay(ray, out float hit) && hit >= 0 && hit <= distance ? cost : 0;
            }
            public float Risk(Vector3 point,bool includeFireDepth=true)
            {
                if(!burning || !includeFireDepth)return cost;
                // Reward progress toward the nearest edge, even before the bot leaves the fire.
                var offset=point-bounds.center;
                var half=bounds.extents;
                float toEdge=Mathf.Min(half.x-Mathf.Abs(offset.x),half.z-Mathf.Abs(offset.z));
                return cost+.5f*Mathf.Max(0,toEdge);
            }
        }
        static readonly List<ExposureRegion> largeRegions=new();
        static float refreshAt=-1;
        static IWorldQuery sampledWorld;
        static int sampledRevision;
        static int sampleVersion;
        static Vector3Int Cell(Vector3 p)=>new Vector3Int(Mathf.FloorToInt(p.x/CellSize),Mathf.FloorToInt(p.y/CellSize),Mathf.FloorToInt(p.z/CellSize));
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset(){refreshAt=-1;sampledWorld=null;sampleVersion++;cells.Clear();fires.Clear();fireGroups.Clear();fireLinks.Clear();tornadoes.Clear();waves.Clear();waveSupportRisk.Clear();largeRegions.Clear();breaths.Clear();}
        static void Add(Bounds bounds,float cost,bool burning,(Vector3Int min,Vector3Int max)? playableCells)
        {
            var min=Cell(bounds.min);var max=Cell(bounds.max);
            // Very large meteors cover the arena, so bound raster work to its playable volume.
            if(playableCells.HasValue)
            {
                var area=playableCells.Value;
                min=Vector3Int.Max(min,area.min);
                max=Vector3Int.Min(max,area.max);
            }
            if(min.x>max.x || min.y>max.y || min.z>max.z)return;
            var region=new ExposureRegion(bounds,cost,burning);
            long volume=(long)(max.x-min.x+1)*(max.y-min.y+1)*(max.z-min.z+1);
            if(volume>256){largeRegions.Add(region);return;}
            int fireIndex=0;
            if(burning){fires.Add(region);fireIndex=fires.Count;}
            for(int x=min.x;x<=max.x;x++)for(int y=min.y;y<=max.y;y++)for(int z=min.z;z<=max.z;z++)
            {
                var key=new Vector3Int(x,y,z);
                cells.TryGetValue(key,out var cell);
                if(burning && cell.firstFire==0)cell.firstFire=fireIndex;
                else if(burning && cell.secondFire==0)cell.secondFire=fireIndex;
                else if(burning && cell.thirdFire==0)cell.thirdFire=fireIndex;
                else if(burning)
                {
                    FireGroup group;
                    if(cell.overflowFire==0)
                    {
                        group=new FireGroup{bounds=bounds};
                        fireGroups.Add(group);
                        cell.overflowFire=fireGroups.Count;
                    }
                    else
                    {
                        group=fireGroups[cell.overflowFire-1];
                        group.bounds.Encapsulate(bounds);
                    }
                    fireLinks.Add((fireIndex,group.head));
                    group.head=fireLinks.Count;
                    group.highestRisk=Mathf.Max(group.highestRisk,cost+.5f*Mathf.Min(bounds.extents.x,bounds.extents.z));
                    fireGroups[cell.overflowFire-1]=group;
                }
                else cell.cost=Mathf.Max(cell.cost,cost);
                cells[key]=cell;
            }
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
            cells.Clear();fires.Clear();fireGroups.Clear();fireLinks.Clear(); tornadoes.Clear(); waves.Clear(); waveSupportRisk.Clear(); largeRegions.Clear(); breaths.Clear();
            (Vector3Int min,Vector3Int max)? playableCells=null;
            void IndexRegion(Bounds bounds,float cost,bool burning)
            {
                if(world!=null && !playableCells.HasValue)
                {
                    var area=world.PlayableBounds;
                    area.Expand(8);
                    playableCells=(Cell(area.min),Cell(area.max));
                }
                Add(bounds,cost,burning,playableCells);
            }
            foreach(var source in DisasterStates.Active)
            {
                var frame=source.Capture();if(frame==null)continue;
                if(frame.kind=="Fire"&&frame.blocks!=null&&world!=null)
                    foreach(int index in frame.blocks)
                    {
                        if(index<0||index>=world.Blocks.Count)continue;var body=world.Blocks[index];if(!body || !body.gameObject.activeInHierarchy)continue;
                        var collider=body.GetComponent<Collider>();if(!collider || !collider.enabled)continue;
                        var bounds=collider.bounds;
                        bounds.Expand(1.2f);
                        // Queries use feet. An overhead flame can touch a standing survivor's head.
                        const float fireContact=.3f, existingMargin=.6f;
                        bounds.SetMinMax(bounds.min-Vector3.up*(IndexedFireStandingHeight+fireContact-existingMargin),bounds.max);
                        IndexRegion(bounds,8,true);
                    }
                else if(frame.kind=="Tornado")tornadoes.Add(frame);
                else if((frame.kind=="FlyingDragon"||frame.kind=="DragonAttack") && frame.points?.Length >= 2)
                {
                    var flame = frame.points[1];
                    // For dragon breath the public velocity field carries the first impact position.
                    if (flame.id == 1 && (flame.velocity-flame.position).sqrMagnitude > .000001f)
                        breaths.Add(new DragonBreath(flame.position, flame.velocity, frame.points[0].size));
                }
                else if((frame.kind=="MeteorShower"||frame.kind=="PlanetKillerMeteor")&&frame.points!=null)
                    foreach(var point in frame.points)
                    {
                        var predicted=point.position+point.velocity*.5f;float diameter=Mathf.Max(2,point.size+3);
                        IndexRegion(new Bounds(predicted,Vector3.one*diameter),7,false);
                    }
            }
            foreach(var source in Tracked.Waves){var wave=source.Wave;if(wave.active)waves.Add(new WaveExposure(wave,source as IWaveSurfaceProfile,source as IWaveSupportForecast));}
        }

        internal static float WaveSupportRisk(Rigidbody body)
        {
            if(!body||body.isKinematic)return 0;
            Refresh();
            if(waves.Count==0)return 0;
            if(waveSupportRisk.TryGetValue(body,out var risk))return risk;
            if(body.TryGetComponent<Collider>(out var collider))
                foreach(var wave in waves)risk+=wave.SupportRisk(collider);
            waveSupportRisk[body]=risk;
            return risk;
        }
        // Sample intermediate exposure even when both landings are outside the danger.
        // For nonwalking links these are conservative corridor samples, not a physics forecast.
        public static float CorridorCost(Vector3 start, Vector3 end) => CorridorCost(start, end, null);
        internal static float CorridorCost(Vector3 start, Vector3 end, FallingBlockThreats debris,float standingHeight=IndexedFireStandingHeight)
        {
            Refresh();
            return SampledCorridorCost(start,end,debris,true,FireFeetLift(standingHeight));
        }
        public static bool EscapeCorridorSafe(Vector3 start,Vector3 end) => EscapeCorridorSafe(start,end,null);
        internal static bool EscapeCorridorSafe(Vector3 start,Vector3 end,FallingBlockThreats debris,float standingHeight=IndexedFireStandingHeight)
        {
            Refresh();
            // Fire contact damage is independent of depth. A short legal exit may cross the centre
            // of a burning support. Keep the depth gradient for choosing the destination.
            float lift=FireFeetLift(standingHeight);
            float departure=SampledCost(start,default,0,false,out bool startsInFire,lift)+(debris?.Cost(start)??0);
            return SampledCorridorCost(start,end,debris,!startsInFire,lift)<=Mathf.Max(1,departure+.15f);
        }
        static float SampledCorridorCost(Vector3 start,Vector3 end,FallingBlockThreats debris,bool includeFireDepth,float fireFeetLift=0)
        {
            if (!HasSampledRisk &&
                (debris == null || !debris.Any)) return 0;
            float distance=Vector3.Distance(start,end);
            var ray=(fires.Count>0 || largeRegions.Count>0) && distance>0 ? new Ray(start,(end-start)/distance) : default;
            int segments = Mathf.Clamp(Mathf.CeilToInt(distance / 1.5f), 2, 8);
            float peak = 0;
            if (distance > 0)
                foreach (var region in largeRegions) peak = Mathf.Max(peak, region.CrossingCost(ray,distance,fireFeetLift));
            foreach (var breath in breaths) peak = Mathf.Max(peak, breath.Risk(start, end));
            for (int i = 1; i <= segments; i++)
            {
                Vector3 point = Vector3.Lerp(start, end, (float)i / segments);
                peak = Mathf.Max(peak, SampledCost(point,ray,distance,includeFireDepth,out _,fireFeetLift) + (debris?.Cost(point) ?? 0));
            }
            return peak;
        }
        public static float Cost(Vector3 point)
        {
            Refresh();
            return SampledCost(point);
        }
        internal static float Cost(Vector3 point,float standingHeight)
        {
            Refresh();
            return SampledCost(point,default,0,true,out _,FireFeetLift(standingHeight));
        }
        static float FireFeetLift(float standingHeight) => Mathf.Clamp(IndexedFireStandingHeight-standingHeight,0,IndexedFireStandingHeight);
        internal static int PreparePointSampling()
        {
            Refresh();
            return sampleVersion;
        }
        internal static bool HasSampledRisk => cells.Count != 0 || largeRegions.Count != 0 || tornadoes.Count != 0 || waves.Count != 0 || breaths.Count != 0;
        internal static bool HasWaveRisk => waves.Count != 0;
        internal static bool HasBlockFire
        {
            get
            {
                if (fires.Count!=0) return true;
                foreach (var region in largeRegions)
                    if (region.burning) return true;
                return false;
            }
        }
        internal static bool InBlockFire(Vector3 point,float standingHeight)
        {
            if (!HasBlockFire) return false;
            SampledCost(point,default,0,false,out bool burning,FireFeetLift(standingHeight));
            return burning;
        }
        static float FireCost(int index,Vector3 point,in Ray ray,float distance,bool includeFireDepth,float fireFeetLift)
        {
            var region=fires[index-1];
            var bounds=region.FireFeetBounds(fireFeetLift);
            if(bounds.Contains(point))return region.Risk(point,includeFireDepth);
            if(distance>0 && bounds.IntersectRay(ray,out var hit) && hit<=distance)return 8;
            return 0;
        }
        internal static float SampledCost(Vector3 point) => SampledCost(point,default,0,true,out _);
        static float SampledCost(Vector3 point,in Ray ray,float rayLength,bool includeFireDepth,out bool touchesFire,float fireFeetLift=0)
        {
            float risk=0;
            touchesFire=false;
            if(cells.TryGetValue(Cell(point),out var cell))
            {
                if(cell.firstFire>0)risk=Mathf.Max(risk,FireCost(cell.firstFire,point,ray,rayLength,includeFireDepth,fireFeetLift));
                if(cell.secondFire>0)risk=Mathf.Max(risk,FireCost(cell.secondFire,point,ray,rayLength,includeFireDepth,fireFeetLift));
                if(cell.thirdFire>0)risk=Mathf.Max(risk,FireCost(cell.thirdFire,point,ray,rayLength,includeFireDepth,fireFeetLift));
                if(cell.overflowFire>0)
                {
                    var group=fireGroups[cell.overflowFire-1];
                    float upperBound=includeFireDepth ? group.highestRisk : 8;
                    // The group bounds reject distant queries; only individual blocks can burn a clear gap.
                    if(risk<upperBound && (group.bounds.Contains(point) ||
                        rayLength>0 && group.bounds.IntersectRay(ray,out float hit) && hit<=rayLength))
                        for(int link=group.head;link!=0 && risk<upperBound;)
                        {
                            var entry=fireLinks[link-1];
                            risk=Mathf.Max(risk,FireCost(entry.fire,point,ray,rayLength,includeFireDepth,fireFeetLift));
                            link=entry.next;
                        }
                }
                touchesFire=risk>0;
                risk=Mathf.Max(risk,cell.cost);
            }
            foreach (var breath in breaths) risk = Mathf.Max(risk, breath.Risk(point, point));
            foreach(var region in largeRegions)if(region.FireFeetBounds(fireFeetLift).Contains(point))
            {
                touchesFire|=region.burning;
                risk=Mathf.Max(risk,region.Risk(point,includeFireDepth));
            }
            foreach(var tornado in tornadoes)
            {
                float reach=tornado.values!=null&&tornado.values.Length>3?tornado.values[3]:10;
                float distance=Vector3.ProjectOnPlane(point-tornado.center,Vector3.up).magnitude;
                if(distance<reach+2)risk+=Mathf.Max(0,1-distance/(reach+2))*7;
            }
            foreach(var wave in waves)risk+=wave.Risk(point);
            return risk;
        }
    }
}
