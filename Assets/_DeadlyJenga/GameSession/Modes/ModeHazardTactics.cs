using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public static class ModeHazardTactics
    {
        internal readonly struct MovingLanding
        {
            readonly Rigidbody body;
            readonly Vector3 localLanding;
            internal readonly Vector3 bottom;

            internal MovingLanding(Rigidbody body,Vector3 landing,Vector3 bottom)
            {
                this.body=body;
                this.bottom=bottom;
                localLanding=Quaternion.Inverse(body.rotation)*(landing-body.position);
            }

            internal bool StillUsable(Vector3 landing)
            {
                if(!body || !body.gameObject.activeInHierarchy)return false;
                var current=body.position+body.rotation*localLanding;
                return (current-landing).sqrMagnitude<=.25f && body.GetPointVelocity(current).sqrMagnitude<=9f;
            }
        }

        public static float Risk(Vector3 feet,float height,bool sheltered,IList<DisasterFrame> hazards,IList<WaveFrame> waves)
            => Risk(feet,height,sheltered,hazards,waves,null);
        static float Risk(Vector3 feet,float height,bool sheltered,IList<DisasterFrame> hazards,IList<WaveFrame> waves,
            IList<IWavePeakProfile> profiles, Vector3? supportContact=null)
        {
            float risk=0;
            for (int h = 0; h < hazards.Count; h++)
            {
                var f = hazards[h];
                if(f.warning>4)continue;
                if(f.kind=="AcidRain"&&!sheltered)risk+=3;
                if(f.kind=="Tornado")
                {
                    float reach=f.values!=null&&f.values.Length>3?f.values[3]:20;
                    risk+=Mathf.Max(0,1-Vector3.ProjectOnPlane(feet-f.center,Vector3.up).magnitude/Mathf.Max(1,reach))*4;
                }
                if((f.kind=="MeteorShower"||f.kind=="PlanetKillerMeteor")&&f.points!=null)
                    for(int i=0;i<Mathf.Min(128,f.points.Length);i++)
                    {
                        var p=f.points[i];float distance=Vector3.Distance(feet+Vector3.up*(height*.5f),p.position+p.velocity*.5f);
                        risk+=Mathf.Max(0,1-distance/Mathf.Max(2,p.size+2))*4;
                    }
            }
            float waterRisk=WaveRisk(feet,waves,profiles);
            // A dry actor can be thrown when water catches the unanchored block underneath.
            if(supportContact.HasValue)waterRisk=Mathf.Max(waterRisk,WaveRisk(supportContact.Value,waves,profiles));
            return risk+waterRisk;
        }
        static float WaveRisk(Vector3 feet,IList<WaveFrame> waves,IList<IWavePeakProfile> profiles)
        {
            float risk=0;
            for (int w = 0; w < waves.Count; w++)
            {
                var wave = waves[w];
                var profile = profiles?[w];
                if (wave.active && profile != null && wave.depth > 0 && wave.width > 0)
                {
                    var forward = Vector3.ProjectOnPlane(wave.direction,Vector3.up).normalized;
                    var offset = feet - wave.center;
                    float normalizedAlong = Vector3.Dot(offset,forward) / wave.depth;
                    float lateral = Vector3.Dot(offset,Vector3.Cross(Vector3.up,forward)) / wave.width;
                    // Crossing half a wide crest can take longer than the local motor's warning.
                    float leadSeconds = Mathf.Clamp(8f + wave.width / 7f, 8f, 24f);
                    float travel = Mathf.Max(0,wave.speed) * leadSeconds / wave.depth;
                    if (forward.sqrMagnitude < .5f || Mathf.Abs(lateral) >= .5f || normalizedAlong <= -.5f || normalizedAlong - travel >= .5f) continue;
                    float crest = profile.PeakAlong(normalizedAlong-travel,normalizedAlong,lateral);
                    float lead = wave.speed > 0 ? Mathf.Clamp((normalizedAlong-crest)*wave.depth/wave.speed,0,1.5f) : 0;
                    float surface = wave.waterHeight + (wave.height + Mathf.Max(0,wave.heightRate)*lead)*profile.SurfaceFraction(crest,lateral);
                    float depthAboveFeet = surface - feet.y;
                    if (depthAboveFeet > 0) risk += 3 + depthAboveFeet * .5f;
                    continue;
                }
                if(!wave.active||wave.warningRemaining>8||feet.y>wave.waterHeight+wave.height+.5f)continue;
                var delta=feet-wave.center;var direction=Vector3.ProjectOnPlane(wave.direction,Vector3.up).normalized;
                float along=Vector3.Dot(delta,direction),across=Vector3.ProjectOnPlane(delta-direction*along,Vector3.up).magnitude;
                if(across<wave.width*.5f+1&&along> -wave.depth*.5f-2&&along<wave.depth*.5f+wave.speed*3)risk+=3;
            }
            return risk;
        }
        public static void Select(Vector3 feet,float height,IList<Vector3> candidates,IList<DisasterFrame> hazards,IList<WaveFrame> waves,Func<Vector3,bool> sheltered,List<Vector3> result)
        {
            Select(feet, height, candidates, hazards, waves, sheltered, result, new List<Vector3>(49), new List<Vector3>(21));
        }

        internal static void Select(Vector3 feet, float height, IList<Vector3> candidates, IList<DisasterFrame> hazards,
            IList<WaveFrame> waves, Func<Vector3, bool> sheltered, List<Vector3> result, List<Vector3> nearest, List<Vector3> descent,
            IList<IWavePeakProfile> profiles = null, Dictionary<Vector3,MovingLanding> supportContacts = null, Vector3? currentSupport = null, bool supportUnstable = false)
        {
            result.Clear();
            nearest.Clear();
            descent.Clear();
            bool rain = false;
            for (int i = 0; i < hazards.Count; i++)
                if (hazards[i].kind == "AcidRain") { rain = true; break; }
            float coverHeight=height*.55f;
            bool cover=rain && sheltered(feet+Vector3.up*coverHeight);
            float current=Risk(feet,height,cover,hazards,waves,profiles,currentSupport);
            if(supportUnstable)current+=3f;
            if(current<.2f)
            {
                if(rain&&cover)result.Add(feet);
                if(!rain||cover)return;
            }
            bool seekWaveExit=waves.Count>0;
            bool rainOnly=rain && !seekWaveExit && hazards.Count==1;
            var across=seekWaveExit ? Vector3.Cross(Vector3.up,waves[0].direction).normalized : Vector3.zero;
            Vector3 left=feet,right=feet,high=feet;
            float leftExtent=0,rightExtent=0;
            float waveReach=seekWaveExit?Mathf.Clamp(waves[0].width*.5f+8,24,64):24;
            float waveSide=seekWaveExit?Vector3.Dot(feet-waves[0].center,across):0;
            float margin=seekWaveExit?waves[0].width*.5f+1:0;
            for (int i = 0; i < candidates.Count; i++)
            {
                var p = candidates[i];
                var d=p-feet;
                float lateral=d.x*d.x+d.z*d.z;
                if(seekWaveExit && lateral<=waveReach*waveReach && d.y>=-12 && d.y<=24)
                {
                    float side=Vector3.Dot(d,across);
                    // Once outside the crest, prefer the nearer dry exit on that side.
                    float toLeft=Mathf.Min(-side,Mathf.Max(0,margin+waveSide));
                    float toRight=Mathf.Min(side,Mathf.Max(0,margin-waveSide));
                    if(toLeft>leftExtent || toLeft>0 && toLeft==leftExtent && d.sqrMagnitude<(left-feet).sqrMagnitude)
                    {leftExtent=toLeft;left=p;}
                    if(toRight>rightExtent || toRight>0 && toRight==rightExtent && d.sqrMagnitude<(right-feet).sqrMagnitude)
                    {rightExtent=toRight;right=p;}
                    if(p.y>high.y)high=p;
                }
                if(d.y>12||d.y< (rain?-42:-12)||lateral>(rain?40*40:24*24))continue;
                var list=rain&&d.y< -4?descent:nearest;
                int cap=list==descent?20:seekWaveExit?25:28;
                int at=0;while(at<list.Count&&(list[at]-feet).sqrMagnitude<d.sqrMagnitude)at++;
                if(at<cap){list.Insert(at,p);if(list.Count>cap)list.RemoveAt(cap);}
            }
            nearest.AddRange(descent);
            if(seekWaveExit)
            {
                if(leftExtent>0 && !nearest.Contains(left))nearest.Add(left);
                if(rightExtent>0 && !nearest.Contains(right))nearest.Add(right);
                if(high.y>feet.y && !nearest.Contains(high))nearest.Add(high);
            }
            float CandidateRisk(Vector3 point,bool covered)
            {
                Vector3? contact=null;
                if(seekWaveExit && supportContacts!=null && supportContacts.TryGetValue(point,out var landing))
                {
                    if(!landing.StillUsable(point))return float.PositiveInfinity;
                    contact=landing.bottom;
                }
                return Risk(point,height,covered,hazards,waves,profiles,contact);
            }
            float first=float.PositiveInfinity,second=float.PositiveInfinity,third=float.PositiveInfinity;
            foreach(var point in nearest)
            {
                bool covered=rain && sheltered(point+Vector3.up*coverHeight);
                if(rainOnly && !covered)continue;
                float danger=CandidateRisk(point,covered);
                // A roof can be inside another hazard. Compare the total risk at each landing.
                bool shelterBeforeRain=rain && !cover && covered && danger<.2f;
                if(!shelterBeforeRain && danger>=current-.15f)continue;
                float score=danger*10+Vector3.Distance(feet,point)*.04f;
                if(score<first){third=second;second=first;first=score;result.Insert(0,point);}
                else if(score<second){third=second;second=score;result.Insert(1,point);}
                else if(score<third){third=score;result.Insert(2,point);}
                if(result.Count>3)result.RemoveAt(3);
            }
            if(rain && !cover && result.Count==0)
            {
                // A lower deck gives the journey planner a reachable intermediate landing.
                foreach(var point in descent)
                {
                    var delta=point-feet;
                    if(-delta.y>11||delta.sqrMagnitude>18*18||delta.x*delta.x+delta.z*delta.z<1)continue;
                    if(!rainOnly && CandidateRisk(point,false)>current+.15f)continue;
                    bool overlaps = false;
                    foreach (var prior in result)
                        if ((prior - point).sqrMagnitude < 9) { overlaps = true; break; }
                    if (overlaps) continue;
                    result.Add(point);
                    if(result.Count==3)break;
                }
            }
        }
    }
}
