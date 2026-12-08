using System.Collections.Generic;
using UnityEngine;
using F = DeadlyJenga.CandyArt.Marina.MarinaFinish;

namespace DeadlyJenga.CandyArt.Marina
{
    // The winners' podium metals (gold, silver, reddish bronze) and the "1st/2nd/3rd" plates
    // engraved into the front of each step. The engraving is real geometry: a raised metal skin
    // with the letters cut out, over a dark groove floor, so it reads as cut metal in stereo.
    public static class MarinaPodium
    {
        public static readonly string[] Labels = { "1st", "2nd", "3rd" };
        public static readonly F[] Metals = { F.PodiumGold, F.PodiumSilver, F.PodiumBronze };
        public const float PlateWidth = .46f, PlateHeight = .17f, PlateDepth = .03f, PlateEmbed = .012f;
        public const float CutDepth = .004f;
        const float FloorLift = .0006f, CapHeight = .11f, Stroke = .06f;

        public static bool IsPodiumFinish(F finish) => finish >= F.PodiumGold && finish <= F.PodiumEngraving;

        // One shared material per metal for the whole lobby (steps, plates and piston drums).
        static readonly Dictionary<F, Material> shared = new();
        static Texture2D brushed;

        public static Material Material(F finish)
        {
            if (shared.TryGetValue(finish, out var cached) && cached) return cached;
            bool engraved = finish == F.PodiumEngraving;
            var lustre = engraved ? null : Resources.Load<Shader>("MayhemMarina/MarinaPodiumLustre");
            var shader = lustre && lustre.isSupported ? lustre : Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(shader) { name = "Marina " + finish, enableInstancing = true };
            // Keep enough diffuse colour for the lobby's mobile lighting as well as the brushed metal highlight.
            (Color color, float metal, float gloss) look = finish switch
            {
                F.PodiumGold => (new Color(1f, .72f, .23f), .22f, .72f),
                F.PodiumSilver => (new Color(.82f, .86f, .91f), .20f, .76f),
                F.PodiumBronze => (new Color(.79f, .42f, .23f), .24f, .67f),
                _ => (new Color(.13f, .10f, .085f), 0f, .34f),
            };
            m.SetColor("_BaseColor", look.color);
            m.SetFloat("_Metallic", look.metal);
            m.SetFloat("_Smoothness", look.gloss);
            if (!engraved)
            {
                m.SetTexture("_BumpMap", Brushed());
                m.SetFloat("_BumpScale", .40f);
                m.SetTextureScale("_BumpMap", new Vector2(4, 4));
                if (m.HasProperty("_Lustre")) m.SetFloat("_Lustre", .46f);
                else
                {
                    m.SetTextureScale("_BaseMap", new Vector2(4, 4));
                    m.EnableKeyword("_NORMALMAP");
                }
            }
            shared[finish] = m;
            return m;
        }

        // A tiling brushed-metal normal map: fine streaks running along U.
        static Texture2D Brushed()
        {
            if (brushed) return brushed;
            const int size = 256;
            var random = new System.Random(67);
            var height = new float[size * size];
            var row = new float[size];
            var phase = new float[size];
            for (int y = 0; y < size; y++) { row[y] = (float)random.NextDouble(); phase[y] = (float)random.NextDouble() * 6.283f; }
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float along = Mathf.Sin(x * 6.283f / size * 3 + phase[y]) * .25f + Mathf.Sin(x * 6.283f / size * 7 + phase[(y + 31) % size]) * .12f;
                height[y * size + x] = row[y] * .8f + row[(y + 1) % size] * .2f + along * .35f;
            }
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = height[y * size + (x + 1) % size] - height[y * size + (x + size - 1) % size];
                float dy = height[(y + 1) % size * size + x] - height[(y + size - 1) % size * size + x];
                var n = new Vector3(-dx * .6f, -dy * .6f, 1).normalized;
                pixels[y * size + x] = new Color32((byte)(n.x * 127.5f + 127.5f), (byte)(n.y * 127.5f + 127.5f), (byte)(n.z * 127.5f + 127.5f), 255);
            }
            brushed = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
                { name = "Marina brushed metal", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            brushed.SetPixels32(pixels);
            brushed.Apply(true, true);
            return brushed;
        }

        // A metal plate on the front face of a step with its label engraved into it.
        // faceCenter is the middle of the step's front face; outward points away from the step.
        public static void Plate(MarinaMesh mesh, Vector3 faceCenter, Vector3 outward, F metal, string label)
        {
            // The viewer's right while facing the plate.
            var right = Vector3.Cross(outward, Vector3.up).normalized;
            var up = Vector3.up;
            // The plate's back is buried in the step so no face of it lies on the step's surface.
            float front = PlateDepth - PlateEmbed;
            mesh.Box(faceCenter + outward * (front - PlateDepth * .5f), new Vector3(PlateWidth, PlateHeight, PlateDepth), metal, .003f, false,
                Quaternion.LookRotation(-outward, up));
            var face = faceCenter + outward * front;
            Vector3 At(Vector2 p, float depth) => face + right * p.x + up * p.y + outward * depth;
            Vector2 Uv(Vector2 p) => p * .28f;
            void Poly(List<Vector2> points, float depth, F finish)
            {
                if (points.Count < 3) return;
                var world = new Vector3[points.Count];
                var uvs = new Vector2[points.Count];
                for (int i = 0; i < points.Count; i++) { world[i] = At(points[i], depth); uvs[i] = Uv(points[i]); }
                mesh.Polygon(world, uvs, outward, finish);
            }
            void Rect(float u0, float v0, float u1, float v1, float depth, F finish) =>
                Poly(new List<Vector2> { new(u0, v0), new(u1, v0), new(u1, v1), new(u0, v1) }, depth, finish);

            // Lay the label out in glyph units (cap height 1), then scale and centre it.
            var strokes = new List<(Vector2 a, Vector2 b)>();
            float pen = 0;
            foreach (char c in label)
            {
                var lines = Glyph(c, out float width);
                foreach (var line in lines)
                    for (int i = 0; i + 1 < line.Count; i++)
                        strokes.Add((line[i] + Vector2.right * pen, line[i + 1] + Vector2.right * pen));
                pen += width + .1f;
            }
            pen -= .1f;
            var offset = new Vector2(-pen * .5f, -.5f);
            for (int i = 0; i < strokes.Count; i++)
                strokes[i] = ((strokes[i].a + offset) * CapHeight, (strokes[i].b + offset) * CapHeight);
            float half = Stroke * CapHeight, cell = CapHeight / 18;
            float Field(Vector2 p)
            {
                float best = float.MaxValue;
                foreach (var (a, b) in strokes)
                {
                    var ab = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-9f));
                    best = Mathf.Min(best, (p - (a + ab * t)).magnitude);
                }
                float f = best - half;
                return Mathf.Abs(f) < 1e-6f ? 1e-6f : f;
            }

            // The engraved block: a grid just big enough for the letters (plus one clear cell all round).
            int nx = Mathf.CeilToInt((pen * CapHeight + 2 * half) / cell) + 2, ny = Mathf.CeilToInt((CapHeight + 2 * half) / cell) + 2;
            var origin = new Vector2(-nx * cell * .5f, -ny * cell * .5f);
            var values = new float[nx + 1, ny + 1];
            for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= ny; j++)
                values[i, j] = Field(origin + new Vector2(i, j) * cell);
            Vector2 Node(int i, int j) => origin + new Vector2(i, j) * cell;
            int Kind(int i, int j)
            {
                int inside = (values[i, j] < 0 ? 1 : 0) + (values[i + 1, j] < 0 ? 1 : 0) + (values[i, j + 1] < 0 ? 1 : 0) + (values[i + 1, j + 1] < 0 ? 1 : 0);
                return inside == 0 ? 0 : inside == 4 ? 1 : 2;
            }
            void Triangle((int i, int j) a, (int i, int j) b, (int i, int j) c)
            {
                var corners = new[] { a, b, c };
                List<Vector2> outer = new(), inner = new(), cut = new();
                var groove = Vector2.zero;
                int grooveCorners = 0;
                for (int k = 0; k < 3; k++)
                {
                    var p = corners[k];
                    var q = corners[(k + 1) % 3];
                    float fp = values[p.i, p.j], fq = values[q.i, q.j];
                    if (fp < 0) { inner.Add(Node(p.i, p.j)); groove += Node(p.i, p.j); grooveCorners++; }
                    else outer.Add(Node(p.i, p.j));
                    if (fp < 0 != fq < 0)
                    {
                        var x = Vector2.Lerp(Node(p.i, p.j), Node(q.i, q.j), fp / (fp - fq));
                        outer.Add(x); inner.Add(x); cut.Add(x);
                    }
                }
                Poly(outer, CutDepth, metal);
                Poly(inner, FloorLift, F.PodiumEngraving);
                if (cut.Count != 2) return;
                var middle = (cut[0] + cut[1]) * .5f;
                var along = cut[1] - cut[0];
                var across = new Vector2(-along.y, along.x).normalized;
                if (Vector2.Dot(across, groove / grooveCorners - middle) < 0) across = -across;
                var normal = (right * across.x + up * across.y).normalized;
                mesh.Polygon(new[] { At(cut[0], FloorLift), At(cut[1], FloorLift), At(cut[1], CutDepth), At(cut[0], CutDepth) },
                    new[] { Uv(cut[0]), Uv(cut[1]), Uv(cut[1]) + Vector2.up * .002f, Uv(cut[0]) + Vector2.up * .002f }, normal, metal);
            }
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx;)
                {
                    int kind = Kind(i, j);
                    if (kind == 2)
                    {
                        Triangle((i, j), (i + 1, j), (i + 1, j + 1));
                        Triangle((i, j), (i + 1, j + 1), (i, j + 1));
                        i++;
                        continue;
                    }
                    int start = i;
                    while (i < nx && Kind(i, j) == kind) i++;
                    var low = Node(start, j);
                    var high = Node(i, j + 1);
                    if (kind == 0) Rect(low.x, low.y, high.x, high.y, CutDepth, metal);
                    else Rect(low.x, low.y, high.x, high.y, FloorLift, F.PodiumEngraving);
                }

            // The rest of the raised skin around the engraved block, one millimetre wider than the plate
            // so its edge walls never share a plane with the plate's sides.
            float pu = PlateWidth * .5f + .001f, pv = PlateHeight * .5f + .001f;
            var g0 = Node(0, 0);
            var g1 = Node(nx, ny);
            Rect(-pu, -pv, pu, g0.y, CutDepth, metal);
            Rect(-pu, g1.y, pu, pv, CutDepth, metal);
            Rect(-pu, g0.y, g0.x, g1.y, CutDepth, metal);
            Rect(g1.x, g0.y, pu, g1.y, CutDepth, metal);
            void Edge(Vector2 a, Vector2 b, Vector2 facing) =>
                mesh.Polygon(new[] { At(a, 0), At(b, 0), At(b, CutDepth), At(a, CutDepth) }, new[] { Uv(a), Uv(b), Uv(b), Uv(a) },
                    (right * facing.x + up * facing.y).normalized, metal);
            Edge(new(-pu, -pv), new(pu, -pv), Vector2.down);
            Edge(new(pu, pv), new(-pu, pv), Vector2.up);
            Edge(new(-pu, pv), new(-pu, -pv), Vector2.left);
            Edge(new(pu, -pv), new(pu, pv), Vector2.right);
        }

        // Single-stroke glyphs in a box one unit tall; lowercase letters are 0.62 tall.
        static List<List<Vector2>> Glyph(char c, out float width)
        {
            static List<Vector2> Arc(float cx, float cy, float r, float from, float to, List<Vector2> into = null)
            {
                into ??= new List<Vector2>();
                int steps = Mathf.Max(4, Mathf.CeilToInt(Mathf.Abs(to - from) / 12));
                for (int i = 0; i <= steps; i++)
                {
                    float a = Mathf.Lerp(from, to, i / (float)steps) * Mathf.Deg2Rad;
                    into.Add(new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r));
                }
                return into;
            }
            static List<Vector2> Line(params float[] xy)
            {
                var points = new List<Vector2>();
                for (int i = 0; i + 1 < xy.Length; i += 2) points.Add(new Vector2(xy[i], xy[i + 1]));
                return points;
            }
            switch (c)
            {
                case '1':
                    width = .62f;
                    return new() { Line(.1f, .78f, .34f, 1, .34f, 0), Line(.08f, 0, .6f, 0) };
                case '2':
                {
                    width = .64f;
                    var line = Arc(.31f, .70f, .27f, 165, -35);
                    line.Add(new Vector2(.04f, 0)); line.Add(new Vector2(.6f, 0));
                    return new() { line };
                }
                case '3':
                    width = .6f;
                    return new() { Arc(.29f, .755f, .235f, 155, -90), Arc(.29f, .265f, .255f, 90, -155) };
                case 's':
                {
                    width = .48f;
                    var line = Arc(.24f, .465f, .155f, 25, 270);
                    Arc(.24f, .155f, .155f, 90, -155, line);
                    return new() { line };
                }
                case 't':
                {
                    width = .44f;
                    var stem = Line(.17f, .88f, .17f, .13f);
                    Arc(.30f, .13f, .13f, 180, 270, stem);
                    stem.Add(new Vector2(.40f, .02f));
                    return new() { stem, Line(.03f, .62f, .38f, .62f) };
                }
                case 'n':
                {
                    width = .5f;
                    var arch = Arc(.25f, .40f, .18f, 180, 0);
                    arch.Add(new Vector2(.43f, 0));
                    return new() { Line(.07f, .62f, .07f, 0), arch };
                }
                case 'd':
                    width = .58f;
                    return new() { Arc(.25f, .30f, .25f, 0, 360), Line(.5f, 1, .5f, 0) };
                case 'r':
                    width = .44f;
                    return new() { Line(.07f, .62f, .07f, 0), Arc(.27f, .38f, .2f, 180, 55) };
                default:
                    width = .4f;
                    return new();
            }
        }
    }
}
