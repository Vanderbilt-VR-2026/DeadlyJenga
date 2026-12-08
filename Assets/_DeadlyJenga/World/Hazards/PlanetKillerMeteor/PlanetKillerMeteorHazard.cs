using DeadlyJenga.Core;

namespace DeadlyJenga.World.Hazards
{
    public sealed class PlanetKillerMeteorHazard : BasicDisaster, IScheduledHazardPreparation
    {
        protected override string Kind => "PlanetKillerMeteor";

        bool IScheduledHazardPreparation.TryPrepareLaunch(IWorldQuery world, int seed, float[] parameters, out string payload)
            => PrepareMeteorLaunch(world, seed, parameters, out payload);

        bool IScheduledHazardPreparation.ApplyPreparedLaunch(int seed, string payload)
            => ApplyMeteorLaunch(seed, payload);
    }
}
