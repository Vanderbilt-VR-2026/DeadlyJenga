using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace DeadlyJenga.CandyArt
{
    // A directional light field shared by the map's opaque finishes. It works without URP additional lights.
    sealed class KingdomWindowBounce
    {
        const int Width = 100, Height = 56;
        const float Spacing = 1.45f, Range = 6.2f;
        static readonly int Field = Shader.PropertyToID("_KingdomWindowField");
        static readonly int Origin = Shader.PropertyToID("_KingdomWindowOrigin");
        static readonly int InverseSize = Shader.PropertyToID("_KingdomWindowInverseSize");
        static readonly int Strength = Shader.PropertyToID("_KingdomWindowStrength");
        readonly List<(Renderer renderer, Vector3 local, Vector3 position)> windows = new();
        Vector4[] sums;
        Color32[] pixels;
        Texture3D texture;
        Vector3 origin;
        bool active;

        public void Build(Vector3 center, List<(Renderer first, Vector3 sum, int count)> clusters)
        {
            if (!SystemInfo.supports3DTextures || clusters.Count == 0) return;
            windows.Clear();
            origin = center + new Vector3(-Width * Spacing / 2, -2, -Width * Spacing / 2);
            foreach (var cluster in clusters)
            {
                var position = cluster.sum / cluster.count;
                windows.Add((cluster.first, cluster.first.transform.InverseTransformPoint(position), position));
            }
            if (!texture)
            {
                texture = new Texture3D(Width, Height, Width, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.None)
                {
                    name = "Gingerbread window light",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
            }
            sums ??= new Vector4[Width * Height * Width];
            pixels ??= new Color32[sums.Length];
            Upload();
        }

        static readonly Unity.Profiling.ProfilerMarker UploadMarker = new Unity.Profiling.ProfilerMarker("DJ.KingdomWindowBounce");

        // A window that fell away is subtracted from the field and only the cells it lit are
        // re-encoded. Rebuilding the whole 100x56x100 field on every break froze Quest.
        public void RemoveDisplacedWindows()
        {
            if (!texture) return;
            using var marker = UploadMarker.Auto();
            var dirtyMin = new Vector3Int(int.MaxValue, int.MaxValue, int.MaxValue);
            var dirtyMax = new Vector3Int(-1, -1, -1);
            for (int i = windows.Count - 1; i >= 0; i--)
            {
                var w = windows[i];
                if (w.renderer && (w.renderer.transform.TransformPoint(w.local) - w.position).sqrMagnitude <= 2.25f) continue;
                AddWindow(w.position, -1, ref dirtyMin, ref dirtyMax);
                windows[i] = windows[windows.Count - 1];
                windows.RemoveAt(windows.Count - 1);
            }
            if (dirtyMax.x < 0) return;
            Encode(dirtyMin, dirtyMax);
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        void Upload()
        {
            using var marker = UploadMarker.Auto();
            Array.Clear(sums, 0, sums.Length);
            var dirtyMin = new Vector3Int(int.MaxValue, int.MaxValue, int.MaxValue);
            var dirtyMax = new Vector3Int(-1, -1, -1);
            foreach (var window in windows) AddWindow(window.position, 1, ref dirtyMin, ref dirtyMax);
            Encode(Vector3Int.zero, new Vector3Int(Width - 1, Height - 1, Width - 1));
            texture.SetPixels32(pixels);
            texture.Apply(false);
            Shader.SetGlobalTexture(Field, texture);
            Shader.SetGlobalVector(Origin, origin);
            Shader.SetGlobalVector(InverseSize, new Vector3(1f / Width, 1f / Height, 1f / Width) / Spacing);
        }

        void Encode(Vector3Int min, Vector3Int max)
        {
            for (int z = min.z; z <= max.z; z++)
            for (int y = min.y; y <= max.y; y++)
            for (int x = min.x; x <= max.x; x++)
            {
                int i = x + Width * (y + Height * z);
                var sample = sums[i];
                // Subtraction can leave a tiny remainder where a window used to be.
                if (sample.w < 1e-4f) { sample = Vector4.zero; sums[i] = sample; }
                float scale = sample.w > 0 ? 127f / sample.w : 0;
                pixels[i] = new Color32((byte)(128 + sample.x * scale), (byte)(128 + sample.y * scale),
                    (byte)(128 + sample.z * scale), (byte)(255 * Mathf.Clamp01(sample.w)));
            }
        }

        void AddWindow(Vector3 position, float sign, ref Vector3Int dirtyMin, ref Vector3Int dirtyMax)
        {
            var center = (position - origin) / Spacing - Vector3.one * .5f;
            const float reach = Range / Spacing;
            int firstX = Mathf.Max(0, Mathf.FloorToInt(center.x - reach));
            int lastX = Mathf.Min(Width - 1, Mathf.CeilToInt(center.x + reach));
            int firstY = Mathf.Max(0, Mathf.FloorToInt(center.y - reach));
            int lastY = Mathf.Min(Height - 1, Mathf.CeilToInt(center.y + reach));
            int firstZ = Mathf.Max(0, Mathf.FloorToInt(center.z - reach));
            int lastZ = Mathf.Min(Width - 1, Mathf.CeilToInt(center.z + reach));
            if (firstX > lastX || firstY > lastY || firstZ > lastZ) return;
            dirtyMin = Vector3Int.Min(dirtyMin, new Vector3Int(firstX, firstY, firstZ));
            dirtyMax = Vector3Int.Max(dirtyMax, new Vector3Int(lastX, lastY, lastZ));
            for (int z = firstZ; z <= lastZ; z++)
            for (int y = firstY; y <= lastY; y++)
            for (int x = firstX; x <= lastX; x++)
            {
                var ray = center - new Vector3(x, y, z);
                float distance = ray.magnitude;
                if (distance >= reach) continue;
                float fade = 1 - distance / reach;
                float weight = sign * fade * fade * (1.05f + .22f * Mathf.Max(0, ray.y / reach));
                var direction = ray / Mathf.Max(distance, .25f);
                sums[x + Width * (y + Height * z)] +=
                    new Vector4(direction.x * weight, direction.y * weight, direction.z * weight, weight);
            }
        }

        public void SetActive(bool enabled)
        {
            bool render = enabled && texture;
            if (render == active) return;
            active = render;
            Shader.SetGlobalFloat(Strength, active ? 1.55f : 0f);
        }

        public void Clear()
        {
            SetActive(false);
            windows.Clear();
            if (texture) UnityEngine.Object.Destroy(texture);
            texture = null;
        }
    }
}
