using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime
    {
        readonly List<DisasterFrame> tacticalHazards=new List<DisasterFrame>();
        readonly List<WaveFrame> tacticalWaves=new List<WaveFrame>();
        readonly List<IWavePeakProfile> tacticalProfiles=new();
        readonly List<IWaveSupportForecast> tacticalSupportForecasts=new();
        readonly Dictionary<Collider,float> tacticalSupportRisk=new();
        readonly Dictionary<Collider,float> transitSupportRisk=new();
        readonly List<Vector3> tacticalPoints=new List<Vector3>();
        readonly HashSet<Vector3Int> tacticalCells = new HashSet<Vector3Int>();
        readonly List<Vector3> nearbyRefuges = new List<Vector3>(49);
        readonly List<Vector3> descendingRefuges = new List<Vector3>(21);
        float nextTacticalSample;
        bool HasTacticalHazards()
        {
            if(Services.World==null)return false;
            if(Time.time>=nextTacticalSample)
            {
                nextTacticalSample=Time.time+.5f;tacticalHazards.Clear();tacticalWaves.Clear();tacticalProfiles.Clear();
                tacticalSupportForecasts.Clear();tacticalSupportRisk.Clear();transitSupportRisk.Clear();
                foreach(var source in DisasterStates.Active){var f=source.Capture();if(f!=null&&!f.residualOnly)tacticalHazards.Add(f);}
                if(disasters.Pending=="AcidRain")
                    tacticalHazards.Add(new DisasterFrame{kind="AcidRain",warning=disasters.WarningRemaining(simulation.Elapsed)});
                foreach(var source in Tracked.Waves)
                {
                    var wave=source.Wave;
                    if(!wave.active)continue;
                    tacticalWaves.Add(wave);
                    tacticalProfiles.Add(source as IWavePeakProfile);
                    tacticalSupportForecasts.Add(source as IWaveSupportForecast);
                }
            }
            return tacticalHazards.Count>0||tacticalWaves.Count>0;
        }
        void CollectHazardTactics(IModeActor actor,List<BotObjective> goals)
        {
            if(actor==null)return;
            RefreshSupportGoals();float height=Mathf.Clamp(actor.ViewPose.position.y-actor.transform.position.y,.8f,5);
            Collider contact=null;
            bool unstable=false;
            if(tacticalWaves.Count>0 && actor.Grounded && actor.StandingBody is Rigidbody body && body && !body.isKinematic &&
                body.TryGetComponent<Collider>(out var collider))
            {
                contact=collider;
                unstable=body.GetPointVelocity(actor.transform.position).sqrMagnitude>9f;
            }
            Vector3? activeRefuge=null;
            if(tacticalWaves.Count>0 && botDirector!=null && botDirector.TryGet(actor.ActorId,out var objective,out var policy) && policy.hazardRefuge)
                activeRefuge=objective.position;
            ModeHazardTactics.Select(actor.transform.position,height,supportCandidates,tacticalHazards,tacticalWaves,Services.World.IsSheltered,tacticalPoints,nearbyRefuges,descendingRefuges,tacticalProfiles,supportWaveContacts,contact,unstable,tacticalSupportForecasts,tacticalSupportRisk,activeRefuge,!actor.Grounded,transitSupportRisk);
            tacticalCells.Clear();
            foreach (var point in tacticalPoints)
            {
                var cell = Vector3Int.RoundToInt(point);
                if (!tacticalCells.Add(cell)) continue;
                // Keep the hazard selector's order through the director's distance and lease adjustments.
                float priority = 5 - 2 * (tacticalCells.Count - 1);
                AddGoal(goals, $"hazard-safe:{cell.x}:{cell.y}:{cell.z}", BotObjectiveKind.Guard, point, null, .7f, priority);
            }
        }
    }
}
