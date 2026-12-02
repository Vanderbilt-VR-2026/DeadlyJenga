using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    public sealed partial class CandyFeedback
    {
        readonly List<Bounds> lowGravityBounds=new List<Bounds>();
        IWorldQuery lowGravityWorld;
        bool lowGravityActive;
        int lowGravityCycle;
        float lowGravityLandingUntil;
        Vector3 lastLowGravityPoint;

        bool GravityContextMatches => ReferenceEquals(disasterSession,Services.Session)&&
            ReferenceEquals(lowGravityWorld,Services.World);

        internal static int ActiveLowGravityCycle => instance&&instance.isActiveAndEnabled&&
            instance.lowGravityActive&&instance.GravityContextMatches?instance.lowGravityCycle:0;

        internal static int LowGravityCycleAt(Vector3 point)
        {
            int cycle=ActiveLowGravityCycle;
            if(cycle!=0)
                foreach(var bounds in instance.lowGravityBounds)
                    if(bounds.Contains(point))return cycle;
            return 0;
        }

        internal static bool IsLowGravityLanding(int cycle) => cycle!=0&&instance&&instance.isActiveAndEnabled&&
            instance.GravityContextMatches&&!instance.lowGravityActive&&instance.lowGravityCycle==cycle&&
            Time.time<instance.lowGravityLandingUntil;

        void UpdateLowGravityAudio(CandyAudioEngine engine,Transform anchor,float gain,bool announce,bool sameSession)
        {
            bool sameWorld=ReferenceEquals(lowGravityWorld,Services.World);
            bool sameContext=sameSession&&sameWorld;
            if(!sameContext)
            {
                lowGravityWorld=Services.World;
                lowGravityActive=false;
                lowGravityLandingUntil=0;
            }

            if(anchor)
            {
                lastLowGravityPoint=anchor.position;
                if(!lowGravityActive)
                {
                    lowGravityCycle++;
                    lowGravityLandingUntil=0;
                    if(sameContext||announce)
                        engine.Play(CandySound.LowGravityOnset,anchor.position,.9f,GetInstanceID());
                }
                engine.Loop(CandySound.LowGravityHum,anchor,gain);
            }
            else if(lowGravityActive)
            {
                lowGravityLandingUntil=Time.time+3f;
                engine.Play(CandySound.LowGravityRestore,lastLowGravityPoint,.9f,GetInstanceID());
            }

            lowGravityActive=anchor;
        }
    }
}
