using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CastleBots
{
    // Same three-metre danger radius, indexed horizontally so distant debris is never scored.
    public sealed class FallingBlockThreats
    {
        const float CellSize = 3;
        readonly Dictionary<Vector2Int, List<(int block, Vector3 predicted)>> cells = new();
        readonly Stack<List<(int block, Vector3 predicted)>> spare = new();
        readonly Dictionary<int, (Vector2Int cell, int slot)> locations = new();
        int anonymousIndex;
        internal int Version { get; private set; }
        internal bool Any => cells.Count != 0;
        static Vector2Int Cell(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.z / CellSize));
        public void Clear()
        {
            foreach (var list in cells.Values) { list.Clear(); spare.Push(list); }
            cells.Clear();
            locations.Clear();
            anonymousIndex = 0;
            Version++;
        }
        public void Add(Vector3 predicted) => UpdatePrediction(--anonymousIndex, predicted);

        internal void UpdatePrediction(int block, Vector3 predicted)
        {
            var key = Cell(predicted);
            if (locations.TryGetValue(block, out var location))
            {
                if (location.cell == key)
                {
                    cells[key][location.slot] = (block, predicted);
                    Version++;
                    return;
                }
                RemovePrediction(block);
            }
            if (!cells.TryGetValue(key, out var list))
                cells[key] = list = spare.Count > 0 ? spare.Pop() : new();
            locations.Add(block, (key, list.Count));
            list.Add((block, predicted));
            Version++;
        }

        internal void RemovePrediction(int block)
        {
            if (!locations.TryGetValue(block, out var location)) return;
            var list = cells[location.cell];
            int last = list.Count - 1;
            if (location.slot != last)
            {
                var moved = list[last];
                list[location.slot] = moved;
                locations[moved.block] = location;
            }
            list.RemoveAt(last);
            locations.Remove(block);
            if (list.Count == 0)
            {
                cells.Remove(location.cell);
                spare.Push(list);
            }
            Version++;
        }
        public float Cost(Vector3 point)
        {
            if (!Any) return 0;
            float cost = 0; var cell = Cell(point);
            for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
            {
                if (!cells.TryGetValue(cell + new Vector2Int(x, z), out var list)) continue;
                foreach (var entry in list)
                {
                    var predicted = entry.predicted;
                    if (predicted.y < point.y - .5f || predicted.y > point.y + 8) continue;
                    float dx = predicted.x - point.x, dz = predicted.z - point.z, d2 = dx * dx + dz * dz;
                    if (d2 < 9) cost += (3 - Mathf.Sqrt(d2)) * .8f;
                }
            }
            return cost;
        }
    }
}
