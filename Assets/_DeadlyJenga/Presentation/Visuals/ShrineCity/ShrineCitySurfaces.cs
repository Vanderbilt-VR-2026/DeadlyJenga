using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.NinjaArt
{
    // Map-local material replacement. The generated hierarchy and every mesh are owned by World.
    sealed class ShrineCitySurfaces : IDisposable
    {
        readonly Material[] finishes = new Material[6];
        readonly Dictionary<MeshRenderer, Material> originals = new Dictionary<MeshRenderer, Material>();
        int revision = int.MinValue;
        int bodyCount = -1;

        public ShrineCitySurfaces(Shader shader, Texture2D ceramic, Texture2D timber, Texture2D mineral, Texture2D shoji)
        {
            for (int i=0;i<finishes.Length;i++)
            {
                var material = new Material(shader) {name="Shrine City surface "+i, enableInstancing=true};
                material.SetTexture("_Ceramic",ceramic);
                material.SetTexture("_Timber",timber);
                material.SetTexture("_Mineral",mineral);
                material.SetTexture("_Shoji",shoji);
                material.SetFloat("_Surface",i);
                finishes[i]=material;
            }
        }

        public void Apply(Transform map, IWorldQuery world)
        {
            if (world == null) return;
            int next = (world as ISyncedWorld)?.Revision ?? 0;
            if (next == revision && bodyCount == world.Blocks.Count) return;
            bool found = false;
            foreach (var renderer in map.GetComponentsInChildren<MeshRenderer>(true))
            {
                int finish;
                if (renderer.gameObject.name == "Shrine art")
                {
                    found = true;
                    finish = 0;
                }
                else if (renderer.transform.parent && renderer.transform.parent.name == "Shrine City ground")
                    finish = GroundFinish(renderer.name);
                else continue;

                if (!originals.ContainsKey(renderer))
                    originals.Add(renderer,renderer.sharedMaterial);
                renderer.sharedMaterial=finishes[finish];
            }
            // The environment can enable before World creates the renderers.
            if (!found) return;
            revision=next;
            bodyCount=world.Blocks.Count;
            var expired = new List<MeshRenderer>();
            foreach (var renderer in originals.Keys)
                if (!renderer) expired.Add(renderer);
            foreach (var renderer in expired) originals.Remove(renderer);
        }

        static int GroundFinish(string label)
        {
            if (label.StartsWith("Torii upright",StringComparison.Ordinal) || label.StartsWith("Torii tie",StringComparison.Ordinal)) return 1;
            if (label.Contains("torii crown") || label.StartsWith("Torii dark",StringComparison.Ordinal)) return 2;
            if (label.Contains("mud") || label.StartsWith("Lake islet",StringComparison.Ordinal) ||
                label.StartsWith("Bamboo clearing",StringComparison.Ordinal)) return 4;
            if (label.StartsWith("Bamboo culm",StringComparison.Ordinal)) return 5;
            return 3;
        }

        public void Dispose()
        {
            foreach (var pair in originals)
                if (pair.Key) pair.Key.sharedMaterial = pair.Value;
            originals.Clear();
            foreach (var material in finishes) UnityEngine.Object.Destroy(material);
        }
    }
}
