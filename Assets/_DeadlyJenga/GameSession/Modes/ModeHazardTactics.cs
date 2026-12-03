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
            internal readonly Collider collider;

            internal MovingLanding(Rigidbody body,Vector3 landing,Collider collider)
            {
                this.body=body;
                this.collider=collider;
                localLanding=Quaternion.Inverse(body.rotation)*(landing-body.position);
            }

            internal bool StillUsable(Vector3 landing)
            {
                if(!body || !collider || !collider.enabled || !body.gameObject.activeInHierarchy)return false;
                var current=body.position+body.rotation*localLanding;
                return (current-landing).sqrMagnitude<=.25f && body.GetPointVelocity(current).sqrMagnitude<=9f;
            }
        }

        public static float Risk(Vector3 feet,float height,bool sheltered,IList<DisasterFrame> hazards,IList<WaveFrame> waves)
            => Risk(feet,height,sheltered,hazards,waves,null);
        static float Risk(Vector3 feet,float height,bool sheltered,IList<DisasterFrame> hazards,IList<WaveFrame> waves,
            IList<IWavePeakProfile> profiles, float supportRisk=0, float? waveLead=null)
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
            float waterRisk=0;
            for (int w = 0; w < waves.Count; w++) waterRisk+=WaveRisk(feet,waves[w],profiles?[w],waveLead);
            // A dry actor can be thrown when water catches the unanchored block underneath.
            waterRisk=Mathf.Max(waterRisk,supportRisk);
            return risk+waterRisk;
        }
        static float WaveRisk(Vector3 feet,WaveFrame wave,IWavePeakProfile profile,float? waveLead=null)
        {
            if(profile is IWaveTrajectoryForecast forecast)
            {
                float wet = forecast.PointContactDepth(feet,wave,waveLead??TrajectoryLead(wave));
                return wet > 0 ? 3 + wet * .5f : 0;
            }
            if (wave.active && profile != null && wave.depth > 0 && wave.width > 0)
            {
                var forward = Vector3.ProjectOnPlane(wave.direction,Vector3.up).normalized;
                var offset = feet - wave.center;
                float normalizedAlong = Vector3.Dot(offset,forward) / wave.depth;
                float lateral = Vector3.Dot(offset,Vector3.Cross(Vector3.up,forward)) / wave.width;
                // Crossing half a wide crest can take longer than the local motor's warning.
                float travel = Mathf.Max(0,wave.speed) * (waveLead??WaveLead(wave)) / wave.depth;
                if (forward.sqrMagnitude < .5f || Mathf.Abs(lateral) >= .5f || normalizedAlong <= -.5f || normalizedAlong - travel >= .5f) return 0;
                float crest = profile.PeakAlong(normalizedAlong-travel,normalizedAlong,lateral);
                float lead = wave.speed > 0 ? Mathf.Clamp((normalizedAlong-crest)*wave.depth/wave.speed,0,1.5f) : 0;
                float surface = wave.waterHeight + (wave.height + Mathf.Max(0,wave.heightRate)*lead)*profile.SurfaceFraction(crest,lateral);
                float depthAboveFeet = surface - feet.y;
                return depthAboveFeet > 0 ? 3 + depthAboveFeet * .5f : 0;
            }
            if(!wave.active||wave.warningRemaining>8||feet.y>wave.waterHeight+wave.height+.5f)return 0;
            var delta=feet-wave.center;var direction=Vector3.ProjectOnPlane(wave.direction,Vector3.up).normalized;
            float along=Vector3.Dot(delta,direction),across=Vector3.ProjectOnPlane(delta-direction*along,Vector3.up).magnitude;
            return across<wave.width*.5f+1&&along> -wave.depth*.5f-2&&along<wave.depth*.5f+wave.speed*3 ? 3 : 0;
        }

        static float WaveLead(WaveFrame wave) => Mathf.Clamp(8f + wave.width / 7f, 8f, 24f);
        // The director's journey can span several climbs; the motor retains its short reaction horizon.
        static float TrajectoryLead(WaveFrame wave) => Mathf.Clamp(12f + wave.width * .25f, 18f, 36f);

        static float SupportRisk(Collider collider, IList<WaveFrame> waves, IList<IWavePeakProfile> profiles,
            IList<IWaveSupportForecast> forecasts, Dictionary<Collider,float> cache, float? waveLead=null)
        {
            if(!collider || waves.Count==0)return 0;
            if(cache!=null&&cache.TryGetValue(collider,out var prior))return prior;
            float risk=0;
            for(int i=0;i<waves.Count;i++)
            {
                var wave=waves[i];
                var forecast=forecasts?[i];
                if(forecast==null)
                {
                    var bounds=collider.bounds;
                    risk+=WaveRisk(new Vector3(bounds.center.x,bounds.min.y,bounds.center.z),wave,profiles?[i],waveLead);
                    continue;
                }
                float lead=waveLead??(forecast is IWaveTrajectoryForecast ? TrajectoryLead(wave) : WaveLead(wave));
                float depth=forecast.SupportContactDepth(collider,wave,lead);
                if(forecast is IWaveBearingSupportForecast bearing)
                    depth=Mathf.Max(depth,bearing.BearingContactDepth(collider,wave,lead)*.5f);
                if(depth>.02f)risk+=3+depth*.5f;
            }
            if(cache!=null)cache[collider]=risk;
            return risk;
        }
        public static void Select(Vector3 feet,float height,IList<Vector3> candidates,IList<DisasterFrame> hazards,IList<WaveFrame> waves,Func<Vector3,bool> sheltered,List<Vector3> result)
        {
            Select(feet, height, candidates, hazards, waves, sheltered, result, new List<Vector3>(49), new List<Vector3>(21));
        }

        internal static void Select(Vector3 feet, float height, IList<Vector3> candidates, IList<DisasterFrame> hazards,
            IList<WaveFrame> waves, Func<Vector3, bool> sheltered, List<Vector3> result, List<Vector3> nearest, List<Vector3> descent,
            IList<IWavePeakProfile> profiles = null, Dictionary<Vector3,MovingLanding> supportContacts = null, Collider currentSupport = null,
            bool supportUnstable = false, IList<IWaveSupportForecast> forecasts = null, Dictionary<Collider,float> supportRiskCache = null,
            Vector3? activeRefuge = null, bool betweenSupports = false, Dictionary<Collider,float> transitSupportRisk = null)
        {
            result.Clear();
            nearest.Clear();
            descent.Clear();
            bool rain = false;
            for (int i = 0; i < hazards.Count; i++)
                if (hazards[i].kind == "AcidRain") { rain = true; break; }
            float coverHeight=height*.55f;
            bool cover=rain && sheltered(feet+Vector3.up*coverHeight);
            float current=Risk(feet,height,cover,hazards,waves,profiles,SupportRisk(currentSupport,waves,profiles,forecasts,supportRiskCache));
            if(supportUnstable)current+=3f;
            if(current<.2f && !activeRefuge.HasValue)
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
            var refugeCell = activeRefuge.HasValue ? Vector3Int.RoundToInt(activeRefuge.Value) : default;
            const float airborneLookAhead = 8;
            float retainedDistance = float.PositiveInfinity;
            Vector3 retained = default;
            for (int i = 0; i < candidates.Count; i++)
            {
                var p = candidates[i];
                var d=p-feet;
                float lateral=d.x*d.x+d.z*d.z;
                if(activeRefuge.HasValue)
                {
                    float distance=(p-activeRefuge.Value).sqrMagnitude;
                    if(distance<Mathf.Min(3,retainedDistance) && Vector3Int.RoundToInt(p)==refugeCell &&
                        CandidateRisk(p,rain&&sheltered(p+Vector3.up*coverHeight),betweenSupports?airborneLookAhead:null)<=.2f)
                    {retained=p;retainedDistance=distance;}
                }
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
            float CandidateRisk(Vector3 point,bool covered,float? waveLead=null)
            {
                Collider contact=null;
                if(seekWaveExit && supportContacts!=null && supportContacts.TryGetValue(point,out var landing))
                {
                    if(!landing.StillUsable(point))return float.PositiveInfinity;
                    contact=landing.collider;
                }
                // The short transit check must stay separate from the usual per-support strategic cache.
                float supportRisk=SupportRisk(contact,waves,profiles,forecasts,waveLead.HasValue?transitSupportRisk:supportRiskCache,waveLead);
                return Risk(point,height,covered,hazards,waves,profiles,supportRisk,waveLead);
            }
            float first=float.PositiveInfinity,second=float.PositiveInfinity,third=float.PositiveInfinity;
            if(!float.IsPositiveInfinity(retainedDistance))
            {
                // Reassess the full forecast once the actor is on a support again.
                result.Add(retained);
                first=float.NegativeInfinity;
            }
            else if(current<.2f && (!rain||cover))
            {
                if(cover)result.Add(feet);
                return;
            }
            foreach(var point in nearest)
            {
                if(result.Count>0 && first==float.NegativeInfinity && Vector3Int.RoundToInt(point)==refugeCell)continue;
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
