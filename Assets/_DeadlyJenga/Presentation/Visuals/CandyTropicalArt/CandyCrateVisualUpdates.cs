using Unity.Profiling;
using UnityEngine;

namespace DeadlyJenga.CandyArt
{
    // LOD still updates when instanced drawing is disabled.
    public sealed class CandyCrateVisualUpdates : MonoBehaviour
    {
        static readonly ProfilerMarker RefreshMarker = new ProfilerMarker("DJ.CrateVisualRefresh");

        void Update()
        {
            using var measurement = RefreshMarker.Auto();
            CandyCrateBatchRenderer.RefreshVisuals(Time.unscaledTime);
        }
    }
}
