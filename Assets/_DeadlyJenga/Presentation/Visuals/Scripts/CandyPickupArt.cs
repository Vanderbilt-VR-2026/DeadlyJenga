using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    // Shared materials, textures and meshes for the weapon, speed and jump pickups.
    // Everything is built once and shared by every pickup; per-pickup colour goes through property blocks.
    static class CandyPickupArt
    {
        // Palette (sRGB), from the approved pickup study.
        public static readonly Color Cyan = new Color(.25f, .90f, 1f);
        public static readonly Color Pink = new Color(1f, .45f, .78f);
        public static readonly Color Sugar = new Color(1f, .83f, .45f);
        public static readonly Color Lime = new Color(.66f, 1f, .12f);
        public static readonly Color Lemon = new Color(.95f, 1f, .55f);
        public static readonly Color LimeHot = new Color(.976f, 1f, .784f);
        public static readonly Color Ice = new Color(.62f, .95f, 1f);
        public static readonly Color LimeInk = new Color(.03f, .10f, .06f);
        public static readonly Color Violet = new Color(.61f, .27f, 1f);
        public static readonly Color Magenta = new Color(1f, .35f, .92f);
        public static readonly Color MagentaHot = new Color(1f, .54f, .94f);
        public static readonly Color VioletInk = new Color(.10f, .03f, .22f);

        static Material bubble, core, ribbon, sparkle, column, rings, weaponPad, speedPad, jumpPad;
        static Texture2D dot, weaponPadTexture, speedPadTexture, jumpPadTexture;
        static Mesh cometCyan, cometPink, lattice, speedStreaks, halo, flatRing, quad, shard, bolt, arrow;
        static Mesh speedColumn, jumpColumn;

        public static bool Ready => Bubble && Ribbon;

        static Material Make(ref Material cached, string shader, string name)
        {
            if (cached) return cached;
            var found = Resources.Load<Shader>(shader);
            if (!found) return null;
            cached = new Material(found) { name = name };
            return cached;
        }

        static Material Fx(ref Material cached, string name, float mode, Texture texture = null)
        {
            if (cached) return cached;
            if (!Make(ref cached, "CandyPickupFx", name)) return null;
            cached.SetFloat("_Mode", mode);
            if (texture) cached.SetTexture("_MainTex", texture);
            return cached;
        }

        public static Material Bubble => Make(ref bubble, "CandyPickupBubble", "Pickup bubble");
        public static Material Core => Make(ref core, "CandyPickupCore", "Pickup candy core");
        public static Material Ribbon => Fx(ref ribbon, "Pickup ribbons", 1);
        public static Material Sparkle => Fx(ref sparkle, "Pickup sparkles", 0, Dot);
        public static Material WeaponPad => Fx(ref weaponPad, "Weapon pickup pad", 0, WeaponPadTexture);
        public static Material SpeedPad => Fx(ref speedPad, "Speed pickup pad", 0, SpeedPadTexture);
        public static Material JumpPad => Fx(ref jumpPad, "Jump pickup pad", 0, JumpPadTexture);

        public static Material Column
        {
            get
            {
                if (column) return column;
                if (Fx(ref column, "Pickup light column", 2)) column.SetFloat("_Near", 1.4f);
                return column;
            }
        }

        public static Material Rings
        {
            get
            {
                if (rings) return rings;
                if (Fx(ref rings, "Jump halo rings", 3)) rings.SetVector("_Rise", new Vector4(.32f, -.38f, .62f, .45f));
                return rings;
            }
        }

        // ---------- Textures ----------

        delegate Color Pixel(float x, float y, float r);

        static Texture2D Paint(string name, int size, Pixel pixel)
        {
            var pixels = new Color32[size * size];
            for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float x = (i + .5f) / size * 2 - 1, y = (j + .5f) / size * 2 - 1;
                pixels[j * size + i] = pixel(x, y, Mathf.Sqrt(x * x + y * y));
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        static float Band(float r, float at, float width)
        {
            float d = (r - at) / width;
            return Mathf.Exp(-d * d);
        }

        static Color Glow(Color ink, float inkAlpha, Color light)
        {
            // Premultiplied: rgb glows on top, alpha darkens what is behind.
            var rgb = ink * inkAlpha + light;
            return new Color(Mathf.Clamp01(rgb.r), Mathf.Clamp01(rgb.g), Mathf.Clamp01(rgb.b), inkAlpha);
        }

        static Texture2D Dot => dot ? dot : dot = Paint("Pickup sparkle dot", 32, (x, y, r) =>
        {
            float v = Mathf.Clamp01(1 - r);
            v *= v;
            return new Color(v, v, v, 0);
        });

        // Soft cyan glow, two thin rings and 12 ticks. White, so it can be tinted (ready, dropped, focused).
        static Texture2D WeaponPadTexture => weaponPadTexture ? weaponPadTexture : weaponPadTexture =
            Paint("Weapon pad pattern", 128, (x, y, r) =>
            {
                if (r > 1) return Color.clear;
                float glow = (1 - r) * (1 - r) * .5f;
                float rings = Band(r, .80f, .02f) * .95f + Band(r, .93f, .014f) * .75f;
                float tick = Mathf.Atan2(y, x) / (Mathf.PI * 2) * 12;
                float across = Mathf.Abs(tick - Mathf.Round(tick));
                float tickMark = Mathf.Clamp01(1 - (across - .04f) / .03f) * Band(r, .865f, .028f);
                float v = Mathf.Clamp01(glow + rings + tickMark * .9f) * (1 - Mathf.SmoothStep(.97f, 1, r));
                return new Color(v, v, v, 0);
            });

        // Ink disc, ice ring, lime glow and four chevrons pointing along +x.
        static Texture2D SpeedPadTexture => speedPadTexture ? speedPadTexture : speedPadTexture =
            Paint("Speed pad pattern", 128, (x, y, r) =>
            {
                float ink = .92f * (1 - Mathf.SmoothStep(.95f, .99f, r));
                if (ink <= 0) return Color.clear;
                var light = Lime * (Mathf.Pow(1 - Mathf.Min(r, 1), 1.5f) * .45f) + Ice * Band(r, .86f, .016f);
                float chevrons = 0;
                for (int k = 0; k < 4; k++)
                {
                    float local = x - (-.36f + k * .24f);
                    float v = local + Mathf.Abs(y) * .9f;
                    if (Mathf.Abs(y) < .2f) chevrons = Mathf.Max(chevrons, Band(v, 0, .035f) * (.55f + k * .15f));
                }
                light += Lemon * chevrons;
                return Glow(LimeInk, ink, light);
            });

        // Ink disc, ice ring, violet glow and three bounce rings.
        static Texture2D JumpPadTexture => jumpPadTexture ? jumpPadTexture : jumpPadTexture =
            Paint("Jump pad pattern", 128, (x, y, r) =>
            {
                float ink = .92f * (1 - Mathf.SmoothStep(.95f, .99f, r));
                if (ink <= 0) return Color.clear;
                float bounce = Band(r, .26f, .025f) * .95f + Band(r, .46f, .025f) * .75f + Band(r, .66f, .025f) * .55f;
                var light = Violet * ((1 - r) * (1 - r) * .45f) + Ice * Band(r, .86f, .016f) +
                    Color.Lerp(Violet, Magenta, .35f) * bounce;
                return Glow(VioletInk, ink, light);
            });

        // ---------- Meshes ----------

        sealed class Builder
        {
            public readonly List<Vector3> positions = new();
            public readonly List<Vector3> normals = new();
            public readonly List<Color> colors = new();
            public readonly List<Vector2> uvs = new();
            public readonly List<Vector2> uvs2 = new();
            public readonly List<int> indices = new();

            public int Add(Vector3 position, Vector3 normal, Color color, Vector2 uv, float phase = 0)
            {
                positions.Add(position);
                normals.Add(normal);
                colors.Add(color);
                uvs.Add(uv);
                uvs2.Add(new Vector2(phase, 0));
                return positions.Count - 1;
            }

            public void Triangle(int a, int b, int c)
            {
                indices.Add(a);
                indices.Add(b);
                indices.Add(c);
            }

            public void Quad(int a, int b, int c, int d)
            {
                Triangle(a, b, c);
                Triangle(a, c, d);
            }

            public Mesh Build(string name, MeshTopology topology = MeshTopology.Triangles, Bounds? bounds = null)
            {
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                mesh.SetVertices(positions);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                mesh.SetUVs(0, uvs);
                mesh.SetUVs(1, uvs2);
                mesh.SetIndices(indices, topology, 0);
                if (bounds is Bounds box) mesh.bounds = box;
                else mesh.RecalculateBounds();
                return mesh;
            }
        }

        // A glowing strip along an arc around the Y axis, built as two crossed ribbons so it reads from any side.
        static void Arc(Builder b, float radius, float start, float sweep, float y0, float y1, float width,
            Color color, int segments, float tail = .25f)
        {
            int first = b.positions.Count;
            for (int s = 0; s <= segments; s++)
            {
                float u = s / (float)segments;
                float angle = (start + sweep * u) * Mathf.Deg2Rad;
                var radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                var point = radial * radius + Vector3.up * Mathf.Lerp(y0, y1, u);
                float half = width * (tail + (1 - tail) * u) * .5f;
                b.Add(point - Vector3.up * half, radial, color, new Vector2(u, 0));
                b.Add(point + Vector3.up * half, radial, color, new Vector2(u, 1));
                b.Add(point - radial * half, Vector3.up, color, new Vector2(u, 0));
                b.Add(point + radial * half, Vector3.up, color, new Vector2(u, 1));
            }
            for (int s = 0; s < segments; s++)
            {
                int a = first + s * 4, n = a + 4;
                b.Quad(a, n, n + 1, a + 1);
                b.Quad(a + 2, n + 2, n + 3, a + 3);
            }
        }

        // A flat ring plus a thin upright band, at full ribbon brightness (u = .92).
        static void Ring(Builder b, float radius, float width, float band, Color color, int segments, float phase)
        {
            int first = b.positions.Count;
            for (int s = 0; s <= segments; s++)
            {
                float angle = s * Mathf.PI * 2 / segments;
                var radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                b.Add(radial * (radius - width * .5f), Vector3.up, color, new Vector2(.92f, 0), phase);
                b.Add(radial * (radius + width * .5f), Vector3.up, color, new Vector2(.92f, 1), phase);
                b.Add(radial * radius - Vector3.up * band * .5f, radial, color, new Vector2(.92f, 0), phase);
                b.Add(radial * radius + Vector3.up * band * .5f, radial, color, new Vector2(.92f, 1), phase);
            }
            for (int s = 0; s < segments; s++)
            {
                int a = first + s * 4, n = a + 4;
                b.Quad(a, n, n + 1, a + 1);
                b.Quad(a + 2, n + 2, n + 3, a + 3);
            }
        }

        static Mesh Comet(Color color, string name)
        {
            var b = new Builder();
            Arc(b, 1, 0, 150, 0, 0, .05f, color.linear, 28, .15f);
            return b.Build(name);
        }

        // Unit-radius comets; scale them to the orb.
        public static Mesh CometCyan => cometCyan ? cometCyan : cometCyan = Comet(Cyan * 1.3f, "Pickup comet cyan");
        public static Mesh CometPink => cometPink ? cometPink : cometPink = Comet(Pink * 1.3f, "Pickup comet pink");

        // Faint geodesic sugar lattice (unit radius, line mesh). Uses the sparkle material at full brightness.
        public static Mesh Lattice
        {
            get
            {
                if (lattice) return lattice;
                float t = (1 + Mathf.Sqrt(5)) / 2;
                var corners = new List<Vector3>
                {
                    new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                    new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                    new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1)
                };
                int[] faces =
                {
                    0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                    3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
                };
                var points = new List<Vector3>();
                foreach (var corner in corners) points.Add(corner.normalized);
                var middles = new Dictionary<long, int>();
                int Middle(int a, int c)
                {
                    long key = a < c ? (long)a << 32 | (uint)c : (long)c << 32 | (uint)a;
                    if (middles.TryGetValue(key, out int found)) return found;
                    points.Add(((points[a] + points[c]) * .5f).normalized);
                    middles[key] = points.Count - 1;
                    return points.Count - 1;
                }
                var edges = new HashSet<long>();
                var b = new Builder();
                var faint = new Color(.26f, .53f, .60f).linear;
                void Edge(int a, int c)
                {
                    long key = a < c ? (long)a << 32 | (uint)c : (long)c << 32 | (uint)a;
                    if (!edges.Add(key)) return;
                    b.indices.Add(a);
                    b.indices.Add(c);
                }
                var triangles = new List<int>();
                for (int f = 0; f < faces.Length; f += 3)
                {
                    int a = faces[f], c = faces[f + 1], d = faces[f + 2];
                    int ac = Middle(a, c), cd = Middle(c, d), da = Middle(d, a);
                    triangles.AddRange(new[] { a, ac, da, c, cd, ac, d, da, cd, ac, cd, da });
                }
                for (int i = 0; i < triangles.Count; i += 3)
                {
                    Edge(triangles[i], triangles[i + 1]);
                    Edge(triangles[i + 1], triangles[i + 2]);
                    Edge(triangles[i + 2], triangles[i]);
                }
                foreach (var point in points) b.Add(point, point, faint, new Vector2(.5f, .5f));
                return lattice = b.Build("Pickup sugar lattice", MeshTopology.Lines);
            }
        }

        // Nine tapered streaks wrapping the bolt in a helix. The parent leans forward and spins.
        public static Mesh SpeedStreaks
        {
            get
            {
                if (speedStreaks) return speedStreaks;
                var b = new Builder();
                Color[] tones = { Lime, Lemon, Ice };
                for (int k = 0; k < 9; k++)
                {
                    float radius = .22f + .05f * (k % 3) + .01f * k;
                    float sweep = 100 + 25 * ((k * 7) % 4);
                    float y = -.32f + k * .075f;
                    var tone = (tones[k % 3] * (k % 3 == 2 ? 1.1f : 1.4f)).linear;
                    Arc(b, radius, k * 137, sweep, y - .07f, y + .07f, .035f + .01f * (k % 2), tone, 18, .1f);
                }
                return speedStreaks = b.Build("Speed streaks");
            }
        }

        // Four violet halo rings; the shader makes them climb, shrink and fade.
        public static Mesh Halo
        {
            get
            {
                if (halo) return halo;
                var b = new Builder();
                for (int k = 0; k < 4; k++)
                {
                    var tone = (Color.Lerp(Violet, Magenta, k % 2 * .45f) * 1.5f).linear;
                    Ring(b, .30f, .022f, .018f, tone, 40, k * .25f);
                }
                return halo = b.Build("Jump halo rings", MeshTopology.Triangles,
                    new Bounds(new Vector3(0, .12f, 0), new Vector3(.75f, 1.2f, .75f)));
            }
        }

        // A white unit ring for bursts, tinted with a property block.
        public static Mesh FlatRing
        {
            get
            {
                if (flatRing) return flatRing;
                var b = new Builder();
                Ring(b, 1, .05f, .03f, Color.white, 48, 0);
                return flatRing = b.Build("Pickup burst ring");
            }
        }

        // A unit quad lying flat on the ground (for pads and pad flashes).
        public static Mesh Quad
        {
            get
            {
                if (quad) return quad;
                var b = new Builder();
                int a = b.Add(new Vector3(-.5f, 0, -.5f), Vector3.up, Color.white, new Vector2(0, 0));
                int c = b.Add(new Vector3(.5f, 0, -.5f), Vector3.up, Color.white, new Vector2(1, 0));
                int d = b.Add(new Vector3(.5f, 0, .5f), Vector3.up, Color.white, new Vector2(1, 1));
                int e = b.Add(new Vector3(-.5f, 0, .5f), Vector3.up, Color.white, new Vector2(0, 1));
                b.Quad(a, e, d, c);
                return quad = b.Build("Pickup ground quad");
            }
        }

        // A small bent sliver: shell shards and bolt shards in the collect bursts.
        public static Mesh Shard
        {
            get
            {
                if (shard) return shard;
                var b = new Builder();
                var mid = new Vector2(.5f, .5f);
                int a = b.Add(new Vector3(-.5f, -.3f, 0), Vector3.back, Color.white, mid);
                int c = b.Add(new Vector3(.5f, -.25f, .12f), Vector3.back, Color.white, mid);
                int d = b.Add(new Vector3(.15f, .5f, .05f), Vector3.back, Color.white, mid);
                int e = b.Add(new Vector3(-.2f, .2f, .15f), Vector3.back, Color.white, mid);
                b.Quad(a, e, d, c);
                return shard = b.Build("Pickup shard");
            }
        }

        static Mesh ColumnMesh(float width, float bottom, float top, Color color, string name)
        {
            var b = new Builder();
            var tone = color.linear;
            tone.a = 1;
            int a = b.Add(new Vector3(-width * .5f, bottom, 0), Vector3.back, tone, new Vector2(0, 0));
            int c = b.Add(new Vector3(width * .5f, bottom, 0), Vector3.back, tone, new Vector2(1, 0));
            int d = b.Add(new Vector3(width * .5f, top, 0), Vector3.back, tone, new Vector2(1, 1));
            int e = b.Add(new Vector3(-width * .5f, top, 0), Vector3.back, tone, new Vector2(0, 1));
            b.Quad(a, e, d, c);
            return b.Build(name, MeshTopology.Triangles, new Bounds(new Vector3(0, (top + bottom) * .5f, 0),
                new Vector3(width, top - bottom, width)));
        }

        // Light columns in pickup-root space (the pickup point is about 0.2 m above the ground).
        public static Mesh SpeedColumn => speedColumn ? speedColumn :
            speedColumn = ColumnMesh(.55f, -.2f, 3.2f, Lime * .38f, "Speed light column");
        public static Mesh JumpColumn => jumpColumn ? jumpColumn :
            jumpColumn = ColumnMesh(.42f, .86f, 3.6f, Violet * .42f, "Jump light column");

        // ---------- Candy cores ----------

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static Vector2[] CounterClockwise(Vector2[] polygon)
        {
            float area = 0;
            for (int i = 0; i < polygon.Length; i++)
                area += Cross(polygon[i], polygon[(i + 1) % polygon.Length]);
            if (area < 0) System.Array.Reverse(polygon);
            return polygon;
        }

        static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c) =>
            Cross(b - a, p - a) > 0 && Cross(c - b, p - b) > 0 && Cross(a - c, p - c) > 0;

        // Ear clipping for a small counter-clockwise polygon.
        static List<int> Triangulate(Vector2[] p)
        {
            var left = new List<int>();
            for (int i = 0; i < p.Length; i++) left.Add(i);
            var result = new List<int>();
            int guard = 0;
            while (left.Count > 3 && guard++ < 100)
            {
                for (int k = 0; k < left.Count; k++)
                {
                    int a = left[(k + left.Count - 1) % left.Count], b = left[k], c = left[(k + 1) % left.Count];
                    if (Cross(p[b] - p[a], p[c] - p[b]) <= 0) continue;
                    bool blocked = false;
                    foreach (int j in left)
                        if (j != a && j != b && j != c && Inside(p[j], p[a], p[b], p[c])) { blocked = true; break; }
                    if (blocked) continue;
                    result.Add(a);
                    result.Add(b);
                    result.Add(c);
                    left.RemoveAt(k);
                    break;
                }
            }
            if (left.Count == 3)
            {
                result.Add(left[0]);
                result.Add(left[1]);
                result.Add(left[2]);
            }
            return result;
        }

        // Moves every edge of a counter-clockwise polygon outward (positive) or inward (negative).
        static Vector2[] Offset(Vector2[] p, float distance)
        {
            var result = new Vector2[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                var previous = p[(i + p.Length - 1) % p.Length];
                var next = p[(i + 1) % p.Length];
                var e0 = (p[i] - previous).normalized;
                var e1 = (next - p[i]).normalized;
                var n0 = new Vector2(e0.y, -e0.x);
                var n1 = new Vector2(e1.y, -e1.x);
                var miter = (n0 + n1).normalized;
                float cos = Mathf.Max(.35f, Vector2.Dot(miter, n0));
                result[i] = p[i] + miter * (distance / cos);
            }
            return result;
        }

        // Front face at -z, back face at +z, and the sides. Inside-out flips it for the ink shell.
        static void Prism(Builder b, Vector2[] p, float half, Color face, Color side, bool insideOut)
        {
            var tris = Triangulate(p);
            float flip = insideOut ? -1 : 1;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int first = b.positions.Count;
                foreach (var point in p)
                    b.Add(new Vector3(point.x, point.y, sign * half), new Vector3(0, 0, sign * flip), face, Vector2.zero);
                for (int t = 0; t < tris.Count; t += 3)
                {
                    bool reverse = (sign < 0) != insideOut;
                    if (reverse) b.Triangle(first + tris[t], first + tris[t + 2], first + tris[t + 1]);
                    else b.Triangle(first + tris[t], first + tris[t + 1], first + tris[t + 2]);
                }
            }
            for (int i = 0; i < p.Length; i++)
            {
                var a = p[i];
                var c = p[(i + 1) % p.Length];
                var edge = (c - a).normalized;
                var normal = new Vector3(edge.y, -edge.x, 0) * flip;
                int v0 = b.Add(new Vector3(a.x, a.y, -half), normal, side, Vector2.zero);
                int v1 = b.Add(new Vector3(c.x, c.y, -half), normal, side, Vector2.zero);
                int v2 = b.Add(new Vector3(c.x, c.y, half), normal, side, Vector2.zero);
                int v3 = b.Add(new Vector3(a.x, a.y, half), normal, side, Vector2.zero);
                if (insideOut) b.Quad(v0, v3, v2, v1);
                else b.Quad(v0, v1, v2, v3);
            }
        }

        // A flat inlay sitting just proud of both faces.
        static void Inlay(Builder b, Vector2[] p, float z, Color color)
        {
            var tris = Triangulate(p);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int first = b.positions.Count;
                foreach (var point in p)
                    b.Add(new Vector3(point.x, point.y, sign * z), new Vector3(0, 0, sign), color, Vector2.zero);
                for (int t = 0; t < tris.Count; t += 3)
                {
                    if (sign < 0) b.Triangle(first + tris[t], first + tris[t + 2], first + tris[t + 1]);
                    else b.Triangle(first + tris[t], first + tris[t + 1], first + tris[t + 2]);
                }
            }
        }

        // Candy body + white-hot inlay + ink outline shell, all in one mesh.
        static void CandyPiece(Builder b, Vector2[] outline, float half, Color body, Color edge, Color hot, Color ink,
            float inset, float rim)
        {
            var shape = CounterClockwise(outline);
            // Vertex alpha = glow amount (see CandyPickupCore.shader).
            Prism(b, shape, half, Tint(body, .35f), Tint(edge, .85f), false);
            Inlay(b, Offset(shape, -inset), half + .004f, Tint(hot, 1));
            Prism(b, Offset(shape, rim), half + rim, Tint(ink, 0), Tint(ink, 0), true);
        }

        static Color Tint(Color color, float glow)
        {
            var linear = color.linear;
            linear.a = glow;
            return linear;
        }

        static Vector2[] Scaled(Vector2[] points, float sx, float sy, Vector2 offset)
        {
            var result = new Vector2[points.Length];
            for (int i = 0; i < points.Length; i++)
                result[i] = new Vector2(points[i].x * sx, points[i].y * sy) + offset;
            return result;
        }

        // Chunky zig-zag bolt, about 0.78 m tall, in the XY plane.
        public static Mesh Bolt
        {
            get
            {
                if (bolt) return bolt;
                Vector2[] unit =
                {
                    new(-.02f, .50f), new(.26f, .50f), new(.08f, .10f), new(.25f, .10f),
                    new(-.14f, -.50f), new(-.05f, -.04f), new(-.23f, -.04f)
                };
                var b = new Builder();
                CandyPiece(b, Scaled(unit, .78f * 1.2f, .78f, Vector2.zero), .045f, Lime, Ice, LimeHot, LimeInk, .032f, .018f);
                return bolt = b.Build("Speed bolt core");
            }
        }

        // Two stacked chevrons on a small candy spring, in the XY plane.
        public static Mesh Arrow
        {
            get
            {
                if (arrow) return arrow;
                Vector2[] chevron =
                {
                    new(0, .30f), new(.48f, -.18f), new(.48f, -.44f), new(0, .04f), new(-.48f, -.44f), new(-.48f, -.18f)
                };
                var b = new Builder();
                var edge = new Color(.80f, .66f, 1f);
                CandyPiece(b, Scaled(chevron, .40f, .40f, new Vector2(0, .12f)), .045f, Violet, edge, MagentaHot, VioletInk, .026f, .016f);
                CandyPiece(b, Scaled(chevron, .34f, .34f, new Vector2(0, -.14f)), .04f, Violet, edge, MagentaHot, VioletInk, .022f, .014f);
                Spring(b, -.44f, -.29f, .065f, .011f, 3, Tint(Color.Lerp(Pink, Violet, .3f), .3f));
                return arrow = b.Build("Jump arrow core");
            }
        }

        // A helix tube.
        static void Spring(Builder b, float bottom, float top, float radius, float thickness, int turns, Color color)
        {
            const int sides = 6;
            int segments = turns * 16;
            int first = b.positions.Count;
            for (int s = 0; s <= segments; s++)
            {
                float u = s / (float)segments;
                float angle = u * turns * Mathf.PI * 2;
                var radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                var center = radial * radius + Vector3.up * Mathf.Lerp(bottom, top, u);
                for (int k = 0; k < sides; k++)
                {
                    float a = k * Mathf.PI * 2 / sides;
                    var normal = radial * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                    b.Add(center + normal * thickness, normal, color, Vector2.zero);
                }
            }
            for (int s = 0; s < segments; s++)
            for (int k = 0; k < sides; k++)
            {
                int a = first + s * sides + k;
                int c = first + s * sides + (k + 1) % sides;
                b.Quad(a, c, c + sides, a + sides);
            }
        }
    }
}
