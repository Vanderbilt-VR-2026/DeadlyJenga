using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // Q54: the lobby's sand and wood get their own footsteps. The lobby art registers here;
    // a step looks up which art surface is under the foot. Nothing registered = old sounds everywhere.
    // Uses only the visual meshes (no colliders), so gameplay and Core are untouched.
    public static class CandyLobbyFootsteps
    {
        public enum Surface { None, Sand, Wood }

        sealed class Area
        {
            public Transform owner;
            public readonly List<Vector3> corners = new();          // 3 per upward face, in owner space
            public readonly List<Surface> kinds = new();
            public readonly Dictionary<long, List<int>> cells = new();
            public readonly List<(Vector3 center, float radius, Surface kind)> disks = new();
        }

        const float Cell = 2f, Below = .35f, Above = .45f, DiskHeight = .8f;
        static readonly List<Area> areas = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => areas.Clear();

        public static int Registered => areas.Count;

        // Art meshes under root named after a sand or wood finish ("... Sand", "... Wood", "... DarkWood")
        // become footstep surfaces. Boats are skipped. Optional wood disks cover round decks (owner space).
        public static void Register(Transform root, params (Vector3 center, float radius)[] woodDisks)
        {
            if (!root) return;
            Unregister(root);
            var area = new Area { owner = root };
            var toRoot = root.worldToLocalMatrix;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var kind = Classify(filter.name);
                var mesh = filter.sharedMesh;
                if (kind == Surface.None || !mesh || !mesh.isReadable || filter.GetComponentInParent<CandyBoatAudio>(true)) continue;
                var m = toRoot * filter.transform.localToWorldMatrix;
                var vertices = mesh.vertices;
                var triangles = mesh.triangles;
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    Vector3 a = m.MultiplyPoint3x4(vertices[triangles[i]]), b = m.MultiplyPoint3x4(vertices[triangles[i + 1]]),
                        c = m.MultiplyPoint3x4(vertices[triangles[i + 2]]);
                    var normal = Vector3.Cross(b - a, c - a);
                    if (normal.y <= .6f * normal.magnitude) continue;   // only faces you can stand on
                    Add(area, a, b, c, kind);
                }
            }
            foreach (var disk in woodDisks) area.disks.Add((disk.center, disk.radius, Surface.Wood));
            areas.Add(area);
        }

        public static void Unregister(Transform root) => areas.RemoveAll(a => !a.owner || a.owner == root);

        public static Surface Classify(string name)
        {
            if (string.IsNullOrEmpty(name)) return Surface.None;
            if (name.EndsWith("Sand")) return Surface.Sand;
            if (name.EndsWith("Wood")) return Surface.Wood;
            return Surface.None;
        }

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        static void Add(Area area, Vector3 a, Vector3 b, Vector3 c, Surface kind)
        {
            int index = area.kinds.Count;
            area.corners.Add(a); area.corners.Add(b); area.corners.Add(c); area.kinds.Add(kind);
            int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / Cell), x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / Cell);
            int z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / Cell), z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / Cell);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    long key = Key(x, z);
                    if (!area.cells.TryGetValue(key, out var list)) area.cells[key] = list = new List<int>(8);
                    list.Add(index);
                }
        }

        // Which registered surface is under this world point (the floor hit of a footstep check).
        public static Surface At(Vector3 point)
        {
            for (int i = areas.Count - 1; i >= 0; i--)
            {
                var area = areas[i];
                if (!area.owner) { areas.RemoveAt(i); continue; }
                if (!area.owner.gameObject.activeInHierarchy) continue;
                var p = area.owner.InverseTransformPoint(point);
                foreach (var disk in area.disks)
                    if (Mathf.Abs(p.y - disk.center.y) < DiskHeight &&
                        new Vector2(p.x - disk.center.x, p.z - disk.center.z).sqrMagnitude < disk.radius * disk.radius) return disk.kind;
                if (!area.cells.TryGetValue(Key(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.z / Cell)), out var list)) continue;
                var best = Surface.None;
                float closest = float.MaxValue;
                foreach (int t in list)
                {
                    if (!HeightAt(area.corners[t * 3], area.corners[t * 3 + 1], area.corners[t * 3 + 2], p, out float y)) continue;
                    float dy = y - p.y;
                    if (dy < -Below || dy > Above || Mathf.Abs(dy) >= closest) continue;
                    closest = Mathf.Abs(dy);
                    best = area.kinds[t];
                }
                if (best != Surface.None) return best;
            }
            return Surface.None;
        }

        // The lobby footstep cue for this floor point, or null to keep the usual footstep.
        public static CandyAudioCue CueAt(Vector3 point)
        {
            if (areas.Count == 0) return null;
            return At(point) switch
            {
                Surface.Sand => MarinaHarborSounds.Describe(MarinaHarborSounds.Sound.SandStep),
                Surface.Wood => MarinaHarborSounds.Describe(MarinaHarborSounds.Sound.WoodStep),
                _ => null
            };
        }

        static bool HeightAt(Vector3 a, Vector3 b, Vector3 c, Vector3 p, out float y)
        {
            y = 0;
            float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(d) < 1e-8f) return false;
            float u = ((b.z - c.z) * (p.x - c.x) + (c.x - b.x) * (p.z - c.z)) / d;
            float v = ((c.z - a.z) * (p.x - c.x) + (a.x - c.x) * (p.z - c.z)) / d;
            float w = 1 - u - v;
            if (u < -.001f || v < -.001f || w < -.001f) return false;
            y = u * a.y + v * b.y + w * c.y;
            return true;
        }
    }
}
