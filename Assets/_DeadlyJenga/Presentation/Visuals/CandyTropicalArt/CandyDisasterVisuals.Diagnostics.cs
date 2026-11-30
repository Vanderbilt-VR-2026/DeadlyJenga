namespace DeadlyJenga.CandyArt
{
    // Read-outs and layer switches for the capture tools. Nothing in gameplay uses these.
    public sealed partial class CandyDisasterVisuals
    {
        // Which fire layers draw: 1 = fire masses, 2 = block shells, 4 = flame tongues, 8 = smoke. 15 = all.
        public static int FireLayers = 15;
        int lastTailCount, lastShardCount;
        public int ImpactCount => impacts.Count;
        public int ImpactTotal { get; private set; }
        public UnityEngine.Vector3 LastImpact => impacts.Count > 0 ? impacts[impacts.Count - 1].position : default;
        public bool TryMeteor(out UnityEngine.Vector3 position)
        {
            position = default; float best = float.MaxValue; bool found = false;
            foreach (var look in meteorLooks.Values)
            {
                if (look.hit || UnityEngine.Time.time - look.seen > .35f) continue;
                float height = look.point.position.y; if (height >= best) continue;
                best = height; position = look.point.position; found = true;
            }
            return found;
        }

        public string FireDebug =>
            "subjects=" + flameSubjects.Count + " masses=" + fireMasses.Count + " shells=" + fireShells.Count +
            " tongues=" + fireTips.Count + " cheapTongues=" + fireLowTips.Count + " smoke=" + (smoulders.Count + fireSmokePuffs.Count) +
            " massMaterial=" + (fireMassMaterial ? "flipbook" : "MISSING") + " charred=" + charred.Count;

        public string MeteorDebug =>
            "tails=" + lastTailCount + " tailMaterial=" + (tailMaterial ? "flipbook " + (tailMaterial.GetTexture("_TailAtlas") ? tailMaterial.GetTexture("_TailAtlas").name : "no-atlas") : "MISSING(fallback puffs)") +
            " shardKit=" + (shardKit == null ? "MISSING(round chips)" : shardKit.Length + " meshes") + " shardsDrawn=" + lastShardCount +
            " blast=" + (blastMaterial ? "flipbook" : "MISSING(flash puff)") + " impacts=" + impacts.Count + " stones=" + stones.Count + " chips=" + chips.Count;
    }
}
