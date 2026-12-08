using System;
using System.Linq;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public enum MapDisasterTier { Low, Medium, High }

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
        [Serializable]
        public sealed class TierOverride
        {
            public GameObject prefab;
            public MapDisasterTier tier;
            public string parameter;
            public float value;
        }

        [Serializable]
        public sealed class ScheduledWeight
        {
            public GameObject prefab;
            [Range(0, 10)] public float weight = 1;
        }

        public TierOverride[] tierOverrides = Array.Empty<TierOverride>();
        public ScheduledWeight[] scheduledWeights = Array.Empty<ScheduledWeight>();

        [Tooltip("Seconds between automatic warning opportunities. Busy structure can defer the next heavy event.")]
        [Range(35, 180)] public float automaticCadenceSeconds = 60;
        [Tooltip("Minimum quiet simulation time required before preparing or starting the next heavy event.")]
        [Range(3, 15)] public float automaticDebrisQuietSeconds = 3;

        internal static MapDisasterProfile AutomaticScheduleProfile() =>
            Find((Services.World as ISyncedWorld)?.SaveLayout() ?? "");

        internal float WeightFor(GameObject prefab)
        {
            foreach (var entry in scheduledWeights ?? Array.Empty<ScheduledWeight>())
                if (entry != null && entry.prefab == prefab && !float.IsNaN(entry.weight))
                    return Mathf.Clamp(entry.weight, 0, 10);
            return 1;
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
        public const MapDisasterTier AutomaticTier = MapDisasterTier.Low;

        public static void ApplyMatchTier(GameObject prefab, MapDisasterTier tier,
            IReadOnlyList<DisasterParameter> parameters, float[] values)
        {
            float strength = tier == MapDisasterTier.Low ? .75f : tier == MapDisasterTier.High ? 1.15f : 1f;
            // Reuse the map's existing tuning. A tier changes hazard pressure, not warning or timing.
            float reach = Mathf.Sqrt(strength);
            string current = (Services.World as ISyncedWorld)?.SaveLayout() ?? "";
            string preset = current.StartsWith("{", StringComparison.Ordinal) ? JsonUtility.FromJson<Layout>(current)?.layoutPreset : null;
            var profile = Find(current, preferForceTuning: true);
            float force = profile ? Mathf.Max(.1f, profile.structuralForce) : 1;
            var all = Profiles;
            string hazardId = prefab ? prefab.name : null;
            for (int i = 0; i < values.Length; i++)
            {
                var parameter = parameters[i];
                float scale = parameter.id switch
                {
                    "force" or "pull" or "slam" or "damage" or "seeds" or "density" => strength,
                    "height" or "size" or "reach" or "range" or "frequency" or "vertical" or "arms"
                        or "cycles" or "passes" => reach,
                    "grab" or "contact" or "gravity" => 1f / strength,
                    _ => 1f
                };
                if (parameter.id is "warning" or "duration" or "neverEnd") continue;
                if (parameter.id.IndexOf("force", StringComparison.OrdinalIgnoreCase) >= 0) scale *= force;
                int bestSpecificity = 0, matches = 0;
                float authored = 0;
                foreach (var candidate in all)
                {
                    if (!candidate) continue;
                    bool exactLayout = !string.IsNullOrEmpty(candidate.layoutSignature) && candidate.layoutSignature == current ||
                        !string.IsNullOrEmpty(candidate.layoutPreset) && candidate.layoutPreset == preset;
                    bool exactMap = !string.IsNullOrEmpty(MatchChoices.MapId) && candidate.mapId == MatchChoices.MapId &&
                        string.IsNullOrEmpty(candidate.layoutSignature) && string.IsNullOrEmpty(candidate.layoutPreset);
                    int specificity = exactLayout ? 2 : exactMap ? 1 : 0;
                    if (specificity == 0 || specificity < bestSpecificity) continue;
                    foreach (var row in candidate.tierOverrides ?? Array.Empty<TierOverride>())
                    {
                        if (row == null || row.prefab != prefab || row.tier != tier || row.parameter != parameter.id ||
                            float.IsNaN(row.value) || float.IsInfinity(row.value) ||
                            !Mathf.Approximately(parameter.Clamp(row.value), row.value)) continue;
                        if (specificity > bestSpecificity)
                        {
                            bestSpecificity = specificity;
                            matches = 0;
                        }
                        authored = row.value;
                        matches++;
                    }
                }
                float value = matches == 1 ? authored : parameter.Clamp(values[i] * scale);
                // Lower the automatic match settings after applying authored map and tier tuning.
                float adjustment = (hazardId, parameter.id) switch
                {
                    ("Tsunami" or "Tornado", "force") => .8f,
                    ("Tsunami" or "Tornado", "height") => .9f,
                    ("Tornado", "reach") => .85f,
                    _ => 1f
                };
                values[i] = parameter.Clamp(value * adjustment);
            }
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
