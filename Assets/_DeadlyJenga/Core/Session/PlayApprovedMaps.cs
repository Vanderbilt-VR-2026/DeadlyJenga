using System;
using System.Collections.Generic;

namespace DeadlyJenga.Core
{
    // Maps that are finished enough for players. The Play playlist and the
    // "Play Approved" map tab both read this list, so approve a map here once.
    public static class PlayApprovedMaps
    {
        static readonly string[] ids =
        {
            "mode-castle-catwalks", "castle-catwalks", "castle",
            "block-spires", "tidal-circuit", "fossil-basin",
            "mode-tycoon", "mode-walled-castle", "mode-twin-caldera",
            "mode-gingerbread-kingdom", "mode-shrine-city",
        };

        public static IReadOnlyList<string> Ids => ids;

        public static bool Contains(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            return Array.IndexOf(ids, id.ToLowerInvariant()) >= 0;
        }
    }
}
