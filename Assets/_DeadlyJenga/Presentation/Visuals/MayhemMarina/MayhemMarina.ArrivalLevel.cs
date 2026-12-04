using UnityEngine;

namespace DeadlyJenga.CandyArt.Marina
{
    // The arrival circle (round couches), its bridge and the boat dock sit level with Showtime Plaza,
    // so players walk straight across with no ramp. The baked Blender art for these spots was made
    // at the old heights, so it is moved down here while it loads.
    public sealed partial class MayhemMarina
    {
        // Circle stone top: just above the plaza stone (.71) and just under the plaza paving (.715).
        // Its teak floor (baked 7 mm higher) then lies a few millimetres on top of the paving.
        internal const float ArrivalTop = PlazaTop + .003f;
        internal const float ArrivalDrop = 1.33f - ArrivalTop;
        internal const float DockTop = PlazaTop + .006f;
        internal const float DockDrop = 1.24f - DockTop;
        static readonly Vector2 ArrivalCircle = new(-10, -8);
        // The bridge line the baked art was made along (the bridge itself now starts at DockBridgeJoint).
        static readonly Vector2 BridgeDockEnd = new(-18, -25), BridgeCircleEnd = new(-10, -12.3f);

        // Read by the lobby layout check.
        public static int BakedVerticesLowered { get; private set; }
        public static float BakedCircleFloor { get; private set; } = float.NaN;
        public static float BakedRockTopInCircle { get; private set; } = float.NegativeInfinity;

        // How far art at (x, z) moved down: the whole circle, the bridge and the dock, fading out at their edges.
        internal static float ArrivalLowering(float x, float z)
        {
            var at = new Vector2(x, z);
            float circle = ArrivalDrop * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(5.45f, 6.2f, Vector2.Distance(at, ArrivalCircle))));

            var along = BridgeCircleEnd - BridgeDockEnd;
            var offset = at - BridgeDockEnd;
            float t = Vector2.Dot(offset, along) / along.sqrMagnitude;
            float side = Mathf.Abs(offset.x * along.normalized.y - offset.y * along.normalized.x);
            float bridge = t < -.05f || t > 1.05f ? 0
                : Mathf.Lerp(DockDrop, ArrivalDrop, Mathf.Clamp01(t)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2f, 2.6f, side)));

            float dx = Mathf.Max(-24.4f - x, 0, x + 17.2f), dz = Mathf.Max(-26.8f - z, 0, z + 23.4f);
            float dock = DockDrop * (1 - Mathf.SmoothStep(0, 1, Mathf.Sqrt(dx * dx + dz * dz) / .4f));
            return Mathf.Max(circle, Mathf.Max(bridge, dock));
        }

        internal static void ResetBakedArrivalReport()
        {
            BakedVerticesLowered = 0;
            BakedCircleFloor = float.NaN;
            BakedRockTopInCircle = float.NegativeInfinity;
        }

        // Vertex layout of a baked batch: position, normal, uv (8 floats, 32 bytes).
        // Rock moves as a whole; other art moves only above the plaza (so plaza paving stays put).
        internal static void LowerBakedArrival(byte[] vertexBytes, bool rock)
        {
            for (int at = 0; at + 32 <= vertexBytes.Length; at += 32)
            {
                float x = System.BitConverter.ToSingle(vertexBytes, at);
                float y = System.BitConverter.ToSingle(vertexBytes, at + 4);
                float z = System.BitConverter.ToSingle(vertexBytes, at + 8);
                if (!rock && y <= .8f) continue;
                float drop = ArrivalLowering(x, z);
                if (drop <= 0) continue;
                float lowered = y - drop;
                System.BitConverter.TryWriteBytes(new System.Span<byte>(vertexBytes, at + 4, 4), lowered);
                BakedVerticesLowered++;
                float r = Vector2.Distance(new Vector2(x, z), ArrivalCircle);
                if (rock && r < 5f) BakedRockTopInCircle = Mathf.Max(BakedRockTopInCircle, lowered);
                if (!rock && r < 3f && Mathf.Abs(y - 1.337f) < .004f) BakedCircleFloor = lowered;
            }
        }
    }
}
