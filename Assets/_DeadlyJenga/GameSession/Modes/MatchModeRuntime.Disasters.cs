using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime
    {
        readonly ModeDisasterClock disasters=new ModeDisasterClock();
        readonly System.Random disasterRandom=new System.Random();
        const float SurvivalDisasterDuration=60;
        const float PublicPvpDisasterDuration=30;
        const float CustomTeamDisasterDuration=18;
        readonly List<(IHazard hazard,float end)> timedDisasters=new List<(IHazard,float)>();
        readonly List<GameObject> disasterChoices=new List<GameObject>();
        readonly List<GameObject> freshDisasters=new List<GameObject>();
        readonly HashSet<string> playedDisasters=new HashSet<string>();
        readonly HashSet<HazardType> runningDisasters=new HashSet<HazardType>();
        string lastDisaster="";
        MapDisasterProfile.ScheduledHazard[] survivalSchedule = System.Array.Empty<MapDisasterProfile.ScheduledHazard>();
        float[] nextMapHazard = System.Array.Empty<float>();
        IHazard[] continuousMapHazards = System.Array.Empty<IHazard>();
        string mapHazardWarning = "";
        float mapHazardNext = float.PositiveInfinity;

        bool InPlayPlaylist=>RoomGameExperience.ForManagedMatch(session)?.PlayerPlaylist==true;
        bool PlayDisasters=>InPlayPlaylist;
        bool PublicPvpDisasters => InPlayPlaylist && Rules.mode is (GameModeKind.TeamTickets or GameModeKind.Vip);
        bool CircuitOpenerDisasters => PublicPvpDisasters && Rules.mode == GameModeKind.TeamTickets &&
            MatchChoices.MapId == PlayMenuRules.OpenerMap;
        float PvpDisasterDuration => CircuitOpenerDisasters ? PlayMenuRules.OpenerDisasterDuration : PublicPvpDisasterDuration;
        static bool StructuralDisaster(string key)=>key.Contains("earthquake")||key.Contains("tornado")||key.Contains("tsunami")||key.Contains("catattack")||key.Contains("evilsanta");
        static bool PausedRotationDisaster(string id)=>id=="Vampire"||id=="Icey"||id=="Flying Dragon"||id=="Dragon Attack";

        void ResetDisasterRotation()
        {
            playedDisasters.Clear();
            lastDisaster="";
            ResetAutomaticSchedule();
            RestoreMapSurvivalSchedule(false);
        }

        void RestoreMapSurvivalSchedule(bool resumed)
        {
            survivalSchedule = Rules.mode == GameModeKind.Survival
                ? MapDisasterProfile.SurvivalScheduleFor(MatchChoices.MapId)
                : System.Array.Empty<MapDisasterProfile.ScheduledHazard>();
            nextMapHazard = new float[survivalSchedule.Length];
            continuousMapHazards = new IHazard[survivalSchedule.Length];
            for (int i = 0; i < survivalSchedule.Length; i++)
            {
                var item = survivalSchedule[i];
                nextMapHazard[i] = resumed && !item.continuous
                    ? item.NextAfter(simulation.Elapsed) : item.firstSeconds;
            }
            mapHazardWarning = "";
            mapHazardNext = float.PositiveInfinity;
        }

        void TickMapSurvivalSchedule(float elapsed)
        {
            for (int i = 0; i < survivalSchedule.Length; i++)
            {
                var item = survivalSchedule[i];
                if (elapsed < nextMapHazard[i] || continuousMapHazards[i]?.Active == true) continue;
                if (!item.continuous) nextMapHazard[i] = item.NextAfter(elapsed);
                if (!item.prefab) continue;
                var parameters = DemoDisasters.Parameters(item.prefab);
                var values = new float[parameters.Count];
                for (int p = 0; p < values.Length; p++)
                {
                    var parameter = parameters[p];
                    values[p] = parameter.id == "warning" ? parameter.min :
                        item.continuous && parameter.id == "duration" ? parameter.max : parameter.initial;
                }
                MapDisasterProfile.ApplyMatchTier(item.prefab, MapDisasterProfile.AutomaticTier,
                    parameters, values);
                if (!DemoDisasters.ExecuteForMode(session, item.prefab.name, values, out var hazard, item.continuous))
                {
                    if (item.continuous) nextMapHazard[i] = elapsed + 1;
                    continue;
                }
                if (item.continuous) continuousMapHazards[i] = hazard;
            }

            string warning = "";
            mapHazardNext = float.PositiveInfinity;
            for (int i = 0; i < survivalSchedule.Length; i++)
            {
                var item = survivalSchedule[i];
                if (!item.prefab || item.continuous && elapsed >= item.firstSeconds || nextMapHazard[i] >= mapHazardNext)
                    continue;
                mapHazardNext = nextMapHazard[i];
                warning = item.prefab.name;
            }
            if (mapHazardNext - elapsed > Rules.disasterWarningSeconds) warning = "";
            if (warning.Length > 0 && warning != mapHazardWarning)
                GameEvents.RaiseEmoted(gameObject, "DisasterWarning");
            mapHazardWarning = warning;
        }
        string ChooseDisaster()
        {
            disasterChoices.Clear();freshDisasters.Clear();runningDisasters.Clear();
            foreach(var component in session.GetComponentsInChildren<MonoBehaviour>())
                if(component is IHazard active&&active.Active)runningDisasters.Add(active.Type);
            bool play=InPlayPlaylist;
            bool opening=play&&simulation.Elapsed<60;
            bool freshActive=false;
            foreach(var prefab in DemoDisasters.Prefabs)
            {
                if(!prefab||PausedRotationDisaster(prefab.name)||ExcludedFromPublicSurvival(prefab.name)||!(prefab.GetComponent<IHazard>() is IMapHazard definition)||
                    !definition.TryValidate(Services.World,out _))continue;
                string key=prefab.name.ToLowerInvariant();
                if(opening&&!StructuralDisaster(key)&&!(PublicDisasterSurvival&&FeaturedDisaster(prefab.name)))continue;
                if(play&&ModeSimulation.TeamMode(Rules.mode)&&simulation.Elapsed<180&&
                    (key.Contains("fire")||key.Contains("meteor")||key.Contains("ornament")||key.Contains("acid")||key.Contains("antigravity")))continue;

                bool fresh=!playedDisasters.Contains(prefab.name);
                if(runningDisasters.Contains(definition.Type)){freshActive|=fresh;continue;}
                disasterChoices.Add(prefab);
                if(fresh)freshDisasters.Add(prefab);
            }
            if(freshDisasters.Count>0)return freshDisasters[disasterRandom.Next(freshDisasters.Count)].name;
            if(freshActive||disasterChoices.Count==0)return null;
            if(!opening)playedDisasters.Clear();
            if(disasterChoices.Count>1)disasterChoices.RemoveAll(prefab=>prefab.name==lastDisaster);
            return disasterChoices[disasterRandom.Next(disasterChoices.Count)].name;
        }
        float[] BuildModeDisasterValues(GameObject prefab)
        {
            bool play=InPlayPlaylist;
            bool publicPvp = PublicPvpDisasters;
            bool structural=StructuralDisaster(prefab.name.ToLowerInvariant());
            var parameters=DemoDisasters.Parameters(prefab);var values=new float[parameters.Count];
            for(int i=0;i<values.Length;i++)
            {
                values[i]=parameters[i].initial;
                if(parameters[i].id=="warning")values[i]=parameters[i].min;
                if(Rules.mode==GameModeKind.Survival&&parameters[i].id=="duration")values[i]=parameters[i].Clamp(SurvivalDisasterDuration);
                if(ModeSimulation.TeamMode(Rules.mode))
                {
                    string parameter=parameters[i].id.ToLowerInvariant();
                    float scale=play&&structural&&!parameter.Contains("damage")?.85f:.55f;
                    if(parameter.Contains("force")||parameter.Contains("pull")||parameter.Contains("damage"))values[i]=parameters[i].Clamp(values[i]*scale);
                    if(parameter=="duration")
                        values[i]=parameters[i].Clamp(publicPvp ? PvpDisasterDuration : Mathf.Min(values[i],CustomTeamDisasterDuration));
                }
            }
            MapDisasterProfile.ApplyMatchTier(prefab, MapDisasterProfile.AutomaticTier,
                parameters, values);
            return values;
        }

        bool LaunchScheduled(string id) => LaunchScheduled(id, null, null, null);

        bool LaunchScheduled(string id, float[] values, int? seed, string payload, GameObject prepared = null)
        {
            var prefab = Array.Find(DemoDisasters.Prefabs, candidate => candidate && candidate.name == id);
            if (PausedRotationDisaster(id) || ExcludedFromPublicSurvival(id) || !prefab ||
                prefab.GetComponent<IHazard>() is not IMapHazard definition)
            {
                if (prepared) Destroy(prepared);
                return false;
            }
            foreach (var component in session.GetComponentsInChildren<MonoBehaviour>())
            {
                if (component is not IHazard active || !active.Active || active.Type != definition.Type) continue;
                if (prepared) Destroy(prepared);
                return false;
            }
            values ??= BuildModeDisasterValues(prefab);
            bool started = prepared
                ? DemoDisasters.LaunchPreloadedForMode(session, prepared, out var hazard)
                : DemoDisasters.ExecuteForMode(session, id, values, out hazard, seed: seed, payload: payload);
            if(started&&hazard!=null)
            {
                if (PublicPvpDisasters)
                    timedDisasters.Add((hazard, simulation.Elapsed + PvpDisasterDuration));
                else if(Rules.mode==GameModeKind.Survival||prefab.GetComponent<IDemoHazard>()?.Toggle==true)
                    timedDisasters.Add((hazard,simulation.Elapsed+SurvivalDisasterDuration));
                playedDisasters.Add(id);lastDisaster=id;
            }
            return started;
        }
        int ActiveDisasters()
        {int count=0;foreach(var component in session.GetComponentsInChildren<MonoBehaviour>())if(component is IHazard hazard&&hazard.Active)count++;return count;}
        void TickDisasters()
        {
            if(!Authority||simulation.Phase!=RoundPhase.Playing)return;
            // Retire the oldest hazard before checking the overlap cap for the next activation.
            for(int i=timedDisasters.Count-1;i>=0;i--)
            {
                var scheduled=timedDisasters[i];
                if(!(scheduled.hazard is Component owner)||!owner||!scheduled.hazard.Active)
                    timedDisasters.RemoveAt(i);
                else if(simulation.Elapsed>=scheduled.end)
                {
                    scheduled.hazard.End();
                    timedDisasters.RemoveAt(i);
                }
            }
            if(!Rules.automaticDisasters)return;
            DemoDisasters.WarmCatalog();
            float elapsed=simulation.Elapsed;
            if (UseAutomaticSchedule)
            {
                TickAutomaticSchedule(elapsed);
                return;
            }
            if (survivalSchedule.Length > 0)
            {
                TickMapSurvivalSchedule(elapsed);
                return;
            }
            if(disasters.NextIn(elapsed)>0||disasters.WarningRemaining(elapsed)>0)return;

            string before=disasters.Pending;
            disasters.Tick(Rules,elapsed,ActiveDisasters(),ChooseDisaster,LaunchScheduled);
            if(before!=disasters.Pending&&disasters.Pending.Length>0)GameEvents.RaiseEmoted(gameObject,"DisasterWarning");
        }
        void WriteDisasterFrame()
        {
            if(simulation.Phase!=RoundPhase.Playing){frame.disasterWarning="";frame.disasterWarningRemaining=frame.disasterNextIn=0;return;}
            if (UseAutomaticSchedule)
            {
                frame.disasterWarning = automaticSchedule.Warning?.id ?? "";
                frame.disasterWarningRemaining = automaticSchedule.WarningIn(simulation.Elapsed);
                frame.disasterNextIn = automaticSchedule.NextIn(simulation.Elapsed);
                return;
            }
            if (survivalSchedule.Length > 0)
            {
                float remaining = float.IsPositiveInfinity(mapHazardNext) ? 0 : Mathf.Max(0, mapHazardNext - simulation.Elapsed);
                frame.disasterWarning = mapHazardWarning;
                frame.disasterWarningRemaining = mapHazardWarning.Length == 0 ? 0 : remaining;
                frame.disasterNextIn = mapHazardWarning.Length == 0 ? remaining : 0;
                return;
            }
            frame.disasterWarning=disasters.Pending;
            // A zero-second pending name means the warning ended and authority is waiting for a disaster slot.
            frame.disasterWarningRemaining=disasters.WarningWaitingForSlot?0:disasters.WarningRemaining(simulation.Elapsed);
            frame.disasterNextIn=disasters.NextIn(simulation.Elapsed);
        }
    }
}
