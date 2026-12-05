using System;
using System.Linq;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    [CreateAssetMenu(menuName="Deadly Jenga/Map Disaster Profile")]
    public sealed class MapDisasterProfile : ScriptableObject
    {
        public string layoutSignature, layoutPreset, mapId;
        public bool includeGeneral;
        [Serializable]
        public sealed class ScheduledHazard
        {
            public GameObject prefab;
            public float firstSeconds;
            public float repeatSeconds;
            public bool continuous;

            public float NextAfter(float elapsed)
            {
                if (elapsed < firstSeconds) return firstSeconds;
                if (repeatSeconds <= 0) return float.PositiveInfinity;
                return firstSeconds + (Mathf.Floor((elapsed - firstSeconds) / repeatSeconds) + 1) * repeatSeconds;
            }
        }
        public ScheduledHazard[] survivalSchedule = Array.Empty<ScheduledHazard>();
        [Serializable] sealed class Layout { public string layoutPreset; }
        public GameObject[] excluded=Array.Empty<GameObject>();
        public GameObject[] allowed=Array.Empty<GameObject>();
        public GameObject[] mapOnly=Array.Empty<GameObject>();
        // Match disasters multiply their push forces (earthquake shake, tornado and meteor force) by this
        // on this map, so sturdier maps break up about as much as Cargo does (Quest playtest Q04).
        [Min(.1f)] public float structuralForce=1;
        static MapDisasterProfile[] profiles;
        static GameObject[] source, filtered;
        static string signature, activeMap;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset(){profiles=null;source=filtered=null;signature=null;}
        static MapDisasterProfile[] Profiles => profiles ??= Resources.LoadAll<MapDisasterProfile>("MapDisasterProfiles");

        public static ScheduledHazard[] SurvivalScheduleFor(string mapId) =>
            Array.Find(Profiles, profile => profile && profile.mapId == mapId && profile.survivalSchedule?.Length > 0)
                ?.survivalSchedule ?? Array.Empty<ScheduledHazard>();

        static MapDisasterProfile Find(string current, bool preferForceTuning = false)
        {
            var profiles = Profiles;
            string preset = current.StartsWith("{", StringComparison.Ordinal) ? JsonUtility.FromJson<Layout>(current)?.layoutPreset : null;
            var profile=Array.Find(profiles,p=>p&&((!string.IsNullOrEmpty(p.layoutSignature)&&p.layoutSignature==current)||
                (!string.IsNullOrEmpty(p.layoutPreset)&&p.layoutPreset==preset)));
            if (profile) return profile;

            string mapId = MatchChoices.MapId;
            if (string.IsNullOrEmpty(mapId)) return null;
            MapDisasterProfile fallback = null;
            foreach (var candidate in profiles)
            {
                if (!candidate || candidate.mapId != mapId) continue;
                // A schedule-only asset can share the map ID with a dedicated tuning asset.
                if (!preferForceTuning || !Mathf.Approximately(candidate.structuralForce, 1))
                    return candidate;
                if (!fallback) fallback = candidate;
            }
            return fallback;
        }
        // The active map's force multiplier (1 when the map has no profile).
        public static float ForceScale()
        {
            var profile = Find((Services.World as ISyncedWorld)?.SaveLayout() ?? "", preferForceTuning: true);
            return profile ? Mathf.Max(.1f, profile.structuralForce) : 1;
        }
        // Scales every force parameter of a match disaster for the active map, within the parameter's range.
        public static void ApplyForceScale(System.Collections.Generic.IReadOnlyList<DisasterParameter> parameters,float[] values)
        {
            float scale=ForceScale();
            if(Mathf.Approximately(scale,1)||parameters==null||values==null)return;
            for(int i=0;i<values.Length&&i<parameters.Count;i++)
                if(parameters[i].id.ToLowerInvariant().Contains("force"))values[i]=parameters[i].Clamp(values[i]*scale);
        }
        public static GameObject[] Filter(GameObject[] catalog)
        {
            var current=(Services.World as ISyncedWorld)?.SaveLayout()??"";
            if(ReferenceEquals(source,catalog)&&activeMap==MatchChoices.MapId&&signature==current&&filtered!=null)return filtered;
            var profile=Find(current);
            source=catalog;signature=current;activeMap=MatchChoices.MapId;
            return filtered=catalog.Where(p=>p&&(!profile || Array.IndexOf(profile.excluded,p)<0)&&((profile && (Array.IndexOf(profile.allowed,p)>=0 || Array.IndexOf(profile.mapOnly,p)>=0)) || ((!profile || profile.includeGeneral) && !profiles.Any(other=>other&&Array.IndexOf(other.mapOnly,p)>=0)))).ToArray();
        }
    }
}
