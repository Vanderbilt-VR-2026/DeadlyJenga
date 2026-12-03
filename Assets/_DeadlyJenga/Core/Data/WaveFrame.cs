using System;
using UnityEngine;

namespace DeadlyJenga.Core
{
    [Serializable]
    public struct WaveFrame
    {
        public bool active;
        public Vector3 center, direction;
        public float width, depth, height, waterHeight, speed, heightRate, warningRemaining, remaining, carriedSpeedLimit;
    }
    public interface IWaveState { WaveFrame Wave { get; } }
    // Coordinates are fractions of full depth and width from the wave center.
    public interface IWaveSurfaceProfile
    {
        float CrestAlong { get; }
        float SurfaceFraction(float along, float lateral);
    }
    public interface IWavePeakProfile : IWaveSurfaceProfile
    {
        // Along coordinate of the highest surface within this interval at the given lateral coordinate.
        float PeakAlong(float fromAlong, float toAlong, float lateral);
    }
    public interface IWaveSupportForecast
    {
        // Estimated water depth on a support collider above its lowest point.
        // A zero horizon samples current contact only.
        float SupportContactDepth(Collider support, WaveFrame wave, float horizonSeconds);
    }
    public interface IWaveBearingSupportForecast : IWaveSupportForecast
    {
        // Contact depth on a nearby dynamic piece carrying this support.
        float BearingContactDepth(Collider support, WaveFrame wave, float horizonSeconds);
    }
    public interface IWaveTrajectoryForecast : IWaveSupportForecast
    {
        // Estimated peak depth at a fixed point during the upcoming part of the actual wave schedule.
        float PointContactDepth(Vector3 point, WaveFrame wave, float horizonSeconds);
    }
    public interface IWorldAuthority { bool HasWorldAuthority { get; } }
    public interface IHazardMotion { Vector3 HazardVelocity { get; } }
    public interface IWaterResistance { float WaterResistance { get; } }
}
