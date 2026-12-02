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
    public interface IWorldAuthority { bool HasWorldAuthority { get; } }
    public interface IHazardMotion { Vector3 HazardVelocity { get; } }
    public interface IWaterResistance { float WaterResistance { get; } }
}
