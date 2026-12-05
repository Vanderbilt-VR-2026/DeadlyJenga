using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DeadlyJenga.Core;
using UnityEngine.SceneManagement;

namespace DeadlyJenga.CastlePrototype
{
    // Rules for the Play menu: which map + mode pairs players may start, and how Auto Play draws one.
    // The pairs follow Evan's December 2 map-mode sheet, limited to Play Approved maps.
    public static class PlayMenuRules
    {
        // What START does. Auto Play draws a pair; Manual plays the map + mode the player picked.
        public const string Auto = "auto", AutoPvp = "auto:pvp", AutoSurvival = "auto:survival", Manual = "manual";
        public const string Pvp = "pvp", Survival = "survival";
        public const double ManualStartSeconds = 3, AutoRepeatSeconds = 30;

        // Held back from Play even while Core still lists it as approved (Bushido is paused).
        static readonly string[] paused = { "mode-shrine-city" };

        // Map id -> sheet modes available with the current match rules.
        static readonly Dictionary<string, string[]> sheet = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["castle"] = new[] { "survival", "teamtickets" },                    // Cargo
            ["block-spires"] = new[] { "survival", "teamtickets" },              // Pileup
            ["mode-tycoon"] = new[] { "survival", "teamtickets" },               // Waterpark
            ["mode-walled-castle"] = new[] { "survival", "teamtickets", "vip" },  // Castle
            ["tidal-circuit"] = new[] { "survival", "teamtickets" },             // Obstacle Circuit
            ["fossil-basin"] = new[] { "survival" },                             // Extinction Event (custom Survival)
            ["mode-gingerbread-kingdom"] = new[] { "survival", "teamtickets" },
            ["mode-twin-caldera"] = new[] { "survival", "teamtickets" },         // Ragnarok
            ["mode-sphinx-junction"] = new[] { "survival", "teamtickets", "vip" }, // Egyptian Cowboy, once approved
            ["mode-needlefrost-keep"] = new[] { "survival", "teamtickets" },     // Ice Castle (Q90)
            ["mode-shrine-city"] = new[] { "survival" },                         // Bushido, paused
        };

        public static IEnumerable<string> SheetMaps => sheet.Keys;
        public static bool IsPaused(string mapId) => Array.IndexOf(paused, mapId) >= 0;

        public static string Family(string modeId) =>
            modeId == "survival" ? Survival : modeId == "teamtickets" || modeId == "vip" ? Pvp : "";

        public static string FamilyOf(string choice) =>
            choice == AutoPvp ? Pvp : choice == AutoSurvival ? Survival : "";

        public static bool ValidChoice(string choice) =>
            choice == Auto || choice == AutoPvp || choice == AutoSurvival || choice == Manual;

        // A pair is offered in Play when its map is approved, not paused, and the sheet lists the mode.
        public static bool Allows(string mapId, string modeId) =>
            !string.IsNullOrEmpty(mapId) && PlayApprovedMaps.Contains(mapId) && !IsPaused(mapId) &&
            sheet.TryGetValue(mapId, out var modes) && Array.IndexOf(modes, modeId) >= 0;

        // Whether Play offers this catalog pair: allowed above, the mode is on, and the map can load in this build.
        public static bool Offers(IslandLobbyCatalog.Map map, IslandLobbyCatalog.Mode mode) =>
            map != null && mode != null && mode.available && map.SupportsMode(mode.id) && Allows(map.id, mode.id) &&
            (map.mapPrefab || map.id == "castle") && SceneUtility.GetBuildIndexByScenePath(map.scenePath) >= 0;

        // Auto Play draws in this order (Q102): main Auto Play picks PvP or Survival 50/50;
        // PvP then picks a PvP mode, then a map for that mode; Survival picks a map.
        // Family Auto Play skips the first step. The seed keeps the draw the same on every machine.
        public static T Pick<T>(IReadOnlyList<T> pairs, Func<T, string> map, Func<T, string> mode, string choice, string seed)
            where T : class
        {
            if (pairs == null || !ValidChoice(choice) || choice == Manual) return null;
            string family = FamilyOf(choice);
            var usable = pairs.Where(p => p != null && Family(mode(p)) != "" && (family == "" || Family(mode(p)) == family)).ToList();
            if (usable.Count == 0) return null;
            var families = usable.Select(p => Family(mode(p))).Distinct().OrderBy(f => f, StringComparer.Ordinal).ToList();
            string chosen = families[Roll(seed + "/family", families.Count)];
            var inFamily = usable.Where(p => Family(mode(p)) == chosen).ToList();
            var modes = inFamily.Select(mode).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToList();
            string modeId = modes[Roll(seed + "/mode", modes.Count)];
            var onMode = inFamily.Where(p => mode(p) == modeId).OrderBy(map, StringComparer.Ordinal).ToList();
            return onMode[Roll(seed + "/map", onMode.Count)];
        }

        public static bool IsAuto(string choice) => choice == Auto || choice == AutoPvp || choice == AutoSurvival;

        public static int Roll(string seed, int count)
        {
            if (count <= 1) return 0;
            using (var hash = SHA256.Create())
            {
                var bytes = hash.ComputeHash(Encoding.UTF8.GetBytes(seed ?? ""));
                uint value = ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
                return (int)(value % (uint)count);
            }
        }
    }
}
