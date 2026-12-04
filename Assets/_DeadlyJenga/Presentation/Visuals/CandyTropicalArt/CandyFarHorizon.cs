using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt
{
    // The far horizon: the approved painted island chain bent into soft, hazy arcs all the way round.
    // A far, paler layer closes the full circle; a nearer layer has gaps so the far one shows through.
    // Unlit and alpha-blended, one draw call per painting, no lights, shadows, colliders or scripts.
    internal static class CandyFarHorizon
    {
        internal const string ChainArt = "CandyScenery/CatwalksHorizon";
        const string ShaderName = "CandyScenery/CandyFarHorizon";
        // Rows of CatwalksHorizon.png holding the chain: just under its waterline, and its highest peak.
        const float ChainLow = .236f, ChainHigh = .52f;
        // Width / height of the chain painting per unit of u (1672 x 269 painted pixels).
        const float ChainAspect = 6.21f;

        // Parts of the painting. Only one part per ring shows the lighthouse (it ends at u .99).
        static readonly (float from, float to, float scale)[] Pieces =
        {
            (.01f, .80f, 1.00f),
            (.22f, .80f, .78f),
            (.01f, .48f, .92f),
            (.40f, .83f, .70f),
            (.01f, .99f, .86f),
            (.18f, .62f, .82f),
        };

        // Curved painted arcs that share one mesh. Bearings are degrees clockwise from +Z.
        internal sealed class Arcs
        {
            readonly List<Vector3> vertices = new();
            readonly List<Vector2> uvs = new();
            readonly List<Vector3> arcs = new();
            readonly List<int> triangles = new();

            // uFrom > uTo mirrors the painting. haze 0..1 is how far the arc fades into the fog colour.
            public void Add(float fromBearing, float toBearing, float radius, float bottom, float height,
                float uFrom, float uTo, float vLow, float vHigh, float haze)
            {
                int spans = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(toBearing - fromBearing) / 2));
                int start = vertices.Count;
                for (int i = 0; i <= spans; i++)
                {
                    float t = i / (float)spans;
                    var point = Quaternion.Euler(0, Mathf.Lerp(fromBearing, toBearing, t), 0) * Vector3.forward * radius + Vector3.up * bottom;
                    vertices.Add(point); vertices.Add(point + Vector3.up * height);
                    float u = Mathf.Lerp(uFrom, uTo, t);
                    uvs.Add(new Vector2(u, vLow)); uvs.Add(new Vector2(u, vHigh));
                    arcs.Add(new Vector3(t, 0, haze)); arcs.Add(new Vector3(t, 1, haze));
                    if (i == spans) continue;
                    int a = start + i * 2;
                    triangles.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
                }
            }

            public int Count => triangles.Count / 6;

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices); mesh.SetUVs(0, uvs); mesh.SetUVs(1, arcs); mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // One full ring of the chain. Gaps skip every third arc so a farther ring can show between.
        internal static void Ring(Arcs arcs, float radius, float height, float bottom, float startBearing,
            int seed, float haze, bool gaps, float stretch = 1.3f)
        {
            float bearing = startBearing, end = startBearing + 360;
            for (int i = 0; bearing < end - 2 && i < 40; i++)
            {
                var piece = Pieces[(i + seed) % Pieces.Length];
                float h = height * piece.scale * (1 + .06f * Mathf.Sin(i * 1.9f + seed));
                float width = piece.to - piece.from;
                float sweep = h * width * ChainAspect * stretch / radius * Mathf.Rad2Deg;
                float overlap = sweep * .16f;
                if (bearing + sweep > end + overlap)
                {
                    // The last arc closes the circle: show less of the painting instead of squeezing it.
                    float keep = (end + overlap - bearing) / sweep;
                    width *= keep; sweep *= keep;
                }
                bool skip = gaps && i % 3 == 2;
                if (!skip)
                {
                    bool mirrored = (i + seed) % 2 == 1;
                    float from = piece.from, to = piece.from + width;
                    float r = radius * (1 + .02f * Mathf.Sin(i * 2.3f + seed));
                    arcs.Add(bearing, bearing + sweep, r, bottom - h * .03f, h,
                        mirrored ? to : from, mirrored ? from : to, ChainLow, ChainHigh, haze);
                }
                bearing += skip ? sweep * .55f : sweep - overlap;
            }
        }

        internal static Material Material(Texture2D art, string name, float hazeBoost = 0, int queue = 2960)
        {
            var shader = Resources.Load<Shader>(ShaderName);
            if (!shader || !art) return null;
            var material = new Material(shader) { name = name, renderQueue = queue };
            material.SetTexture("_MainTex", art);
            material.SetFloat("_Haze", hazeBoost);
            return material;
        }

        internal static MeshRenderer Draw(Transform parent, string name, Vector3 localPosition, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.allowOcclusionWhenDynamic = false;
            return renderer;
        }

        // The standard two-layer chain around a map: a paler full ring behind a nearer ring with gaps.
        // Radii stay inside the player camera's 700 m far clip. faint (0..1) adds haze, e.g. for open sea.
        internal static MeshRenderer BuildChain(Transform parent, string name, Vector3 localCenter, float waterY,
            float nearRadius, float farRadius, float nearHeight, float faint, List<Mesh> meshes, List<Material> materials)
        {
            var art = Resources.Load<Texture2D>(ChainArt);
            var material = Material(art, name + " · soft painted haze", faint);
            if (!material) return null;
            var arcs = new Arcs();
            // Far layer first: within one mesh, triangles blend in order.
            Ring(arcs, farRadius, nearHeight * .74f, waterY, 17, 3, .52f, false, 1.45f);
            Ring(arcs, nearRadius, nearHeight, waterY, -24, 0, .30f, true);
            var mesh = arcs.Build(name);
            meshes?.Add(mesh); materials?.Add(material);
            return Draw(parent, name, localCenter, mesh, material);
        }
    }
}
