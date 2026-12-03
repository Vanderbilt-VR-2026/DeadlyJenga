using System;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UI;
using DeadlyJenga.Core;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.Destruction;

namespace DeadlyJenga.CastlePrototype
{
    // When a survivor is eliminated: they burst into candy pieces, a shockwave ring and flash go off,
    // a glowing wisp rises into the sky, and "OUT!" floats up.
    // The eliminated player also gets a banner in front of their eyes.
    public sealed class EliminationEffects : MonoBehaviour
    {
        static EliminationEffects instance;
        static readonly ProfilerMarker BurstMarker=new ProfilerMarker("DJ.Death.BodyBurst");
        const string OutSuffix = " is OUT!";
        const string LocalOut = "YOU'RE OUT!";
        const int OutFontSize = 64;
        static readonly ProfilerMarker WorldGlyphWarmupMarker = new ProfilerMarker("DJ.Death.WorldGlyphs.Warmup");
        Font effectFont;
        bool outGlyphsReady;
        IMatchRuntime glyphMatch;
        int nextGlyphActor;
        static readonly ProfilerMarker PiecesMarker=new ProfilerMarker("DJ.Death.CandyPieces");
        static readonly ProfilerMarker PaletteWarmupMarker = new ProfilerMarker("DJ.Death.CandyPalette.Warmup");

        sealed class Fx { public GameObject go; public float born, life; public Action<Fx, float> tick; public Vector3 a, b; }
        readonly List<Fx> effects = new List<Fx>();
        readonly Material[] sharedPieceSwatches = new Material[3];
        readonly List<PiecePalette> piecePalettes = new List<PiecePalette>(2);
        int readySwatches;
        bool palettePoolReady;

        sealed class PiecePalette
        {
            public Material main, highlight;
            public int flying;
        }
        const int BurstPieces = 26;
        sealed class CandyPiece
        {
            public Rigidbody body;
            public MeshFilter mesh;
            public MeshRenderer renderer;
            public PiecePalette palette;
            public float size, born, life;
        }
        readonly Stack<CandyPiece> sparePieces = new Stack<CandyPiece>(BurstPieces * 2);
        readonly List<CandyPiece> flyingPieces = new List<CandyPiece>(BurstPieces * 2);
        Mesh cube, sphere, disc;
        Material ring, flash, wisp;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance) return;
            var go = new GameObject("Elimination effects");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<EliminationEffects>();
        }

        void Awake()
        {
            cube = DestructionPresentation.PrimitiveMesh(PrimitiveType.Cube);
            sphere = DestructionPresentation.PrimitiveMesh(PrimitiveType.Sphere);
            disc = DestructionPresentation.PrimitiveMesh(PrimitiveType.Cylinder);
            ring = DestructionPresentation.MakeMaterial(new Color(1, .95f, .7f, .6f), true);
            flash = DestructionPresentation.MakeMaterial(new Color(1, 1, 1, .8f), true);
            wisp = DestructionPresentation.MakeMaterial(new Color(.75f, 1, .95f, 1), false);
        }

        void OnEnable() => GameEvents.BodyBurst += OnBurst;
        void OnDisable() => GameEvents.BodyBurst -= OnBurst;

        void OnBurst(GameObject who, Vector3 feet, Color color, string name, bool local)
        {
            using var measurement=BurstMarker.Auto();
            var center = feet + Vector3.up * .9f;
            using (PiecesMarker.Auto())
            {
                var palette = AcquirePiecePalette(color);
                for (int i = 0; i < BurstPieces; i++)
                {
                    int swatch = i % 5;
                    var material = swatch switch
                    {
                        0 => palette.main,
                        1 => palette.highlight,
                        _ => sharedPieceSwatches[swatch - 2]
                    };
                    Piece(center + UnityEngine.Random.insideUnitSphere * .35f, material, palette);
                }
            }
            Shockwave(feet + Vector3.up * .1f);
            Flash(center);
            Wisp(center, color);
            Label(center + Vector3.up * 1.4f, local ? LocalOut : name + OutSuffix, color);
            if (local) Banner();
            var engine = CandyAudioEngine.Instance;
            if (engine)
            {
                engine.Play(CandySound.BlockSmash, center, 1, GetInstanceID(), 1.4f);
                engine.Play(CandySound.Respawn, center, 1, GetInstanceID() + 1, .8f);
            }
        }

        Fx Add(GameObject go, float life, Action<Fx, float> tick)
        {
            go.transform.SetParent(transform, true);
            var fx = new Fx { go = go, born = Time.time, life = life, tick = tick };
            effects.Add(fx);
            return fx;
        }

        GameObject Shape(string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        CandyPiece CreatePiece()
        {
            var go = new GameObject("Candy piece");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            var piece = new CandyPiece();
            piece.mesh = go.AddComponent<MeshFilter>();
            piece.renderer = go.AddComponent<MeshRenderer>();
            piece.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var col = go.AddComponent<BoxCollider>();
            col.excludeLayers = (1 << Layers.Block) | (1 << Layers.Survivor) | (1 << Layers.Surface);
            piece.body = go.AddComponent<Rigidbody>();
            piece.body.mass = .05f;
            return piece;
        }

        void PreparePieceSwatch()
        {
            var color = readySwatches switch
            {
                0 => Color.white,
                1 => new Color(1, .5f, .75f),
                _ => new Color(.35f, 1, .8f)
            };
            sharedPieceSwatches[readySwatches] = DestructionPresentation.MakeMaterial(color, false, true);
            readySwatches++;
        }

        PiecePalette AcquirePiecePalette(Color color)
        {
            while (readySwatches < sharedPieceSwatches.Length) PreparePieceSwatch();
            PiecePalette palette = null;
            foreach (var available in piecePalettes)
            {
                if (available.flying != 0) continue;
                palette = available;
                break;
            }
            if (palette == null)
            {
                palette = new PiecePalette();
                piecePalettes.Add(palette);
            }
            TintPieceMaterial(ref palette.main, color);
            TintPieceMaterial(ref palette.highlight, Color.Lerp(color, Color.white, .5f));
            return palette;
        }

        static void TintPieceMaterial(ref Material material, Color color)
        {
            if (material) DestructionPresentation.SetColor(material, color);
            else material = DestructionPresentation.MakeMaterial(color, false, true);
        }

        void Piece(Vector3 at, Material material, PiecePalette palette)
        {
            var piece = sparePieces.Count > 0 ? sparePieces.Pop() : CreatePiece();
            var body = piece.body;
            piece.mesh.sharedMesh = UnityEngine.Random.value < .5f ? cube : sphere;
            piece.renderer.sharedMaterial = material;
            body.transform.SetPositionAndRotation(at, UnityEngine.Random.rotation);
            piece.size = UnityEngine.Random.Range(.08f, .2f);
            body.transform.localScale = Vector3.one * piece.size;
            body.gameObject.SetActive(true);
            var dir = (UnityEngine.Random.insideUnitSphere + Vector3.up * .8f).normalized;
            body.linearVelocity = dir * UnityEngine.Random.Range(3f, 7f);
            body.angularVelocity = UnityEngine.Random.insideUnitSphere * 10;
            piece.born = Time.time;
            piece.life = UnityEngine.Random.Range(2.5f, 4f);
            flyingPieces.Add(piece);
            piece.palette = palette;
            palette.flying++;
        }

        bool PreparePieceResources()
        {
            // Build only one resource per frame alongside the ordinary spare-piece pool.
            if (sparePieces.Count + flyingPieces.Count < BurstPieces)
            {
                sparePieces.Push(CreatePiece());
                return true;
            }
            if (palettePoolReady) return false;
            using var measurement = PaletteWarmupMarker.Auto();
            if (readySwatches < sharedPieceSwatches.Length)
            {
                PreparePieceSwatch();
                return true;
            }
            if (piecePalettes.Count == 0) piecePalettes.Add(new PiecePalette());
            var reserve = piecePalettes[0];
            if (!reserve.main)
            {
                TintPieceMaterial(ref reserve.main, Color.white);
                return true;
            }
            bool prepared = !reserve.highlight;
            if (prepared) TintPieceMaterial(ref reserve.highlight, Color.white);
            palettePoolReady = true;
            return prepared;
        }

        void UpdatePieces()
        {
            for (int i = flyingPieces.Count - 1; i >= 0; i--)
            {
                var piece = flyingPieces[i];
                float t = (Time.time - piece.born) / piece.life;
                if (piece.body && t < 1)
                {
                    if (t > .8f) piece.body.transform.localScale = Vector3.one * piece.size * ((1 - t) / .2f);
                    continue;
                }
                flyingPieces.RemoveAt(i);
                piece.palette.flying--;
                piece.palette = null;
                if (!piece.body) continue;
                var go = piece.body.gameObject;
                if (sparePieces.Count >= BurstPieces * 2) Destroy(go);
                else
                {
                    go.SetActive(false);
                    sparePieces.Push(piece);
                }
            }
        }

        void Shockwave(Vector3 at)
        {
            var go = Shape("Shockwave", disc, ring);
            go.transform.position = at;
            Add(go, .6f, (fx, t) =>
            {
                float s = Mathf.Lerp(.5f, 9, 1 - (1 - t) * (1 - t));
                fx.go.transform.localScale = new Vector3(s, .02f, s);
                DestructionPresentation.SetColor(ring, new Color(1, .95f, .7f, .6f * (1 - t)));
            });
        }

        void Flash(Vector3 at)
        {
            var go = Shape("Flash", sphere, flash);
            go.transform.position = at;
            Add(go, .3f, (fx, t) =>
            {
                fx.go.transform.localScale = Vector3.one * Mathf.Lerp(.3f, 2.5f, t);
                DestructionPresentation.SetColor(flash, new Color(1, 1, 1, .8f * (1 - t)));
            });
        }

        void Wisp(Vector3 at, Color color)
        {
            var go = Shape("Wisp", sphere, wisp);
            go.transform.position = at; go.transform.localScale = Vector3.one * .35f;
            var trail = go.AddComponent<TrailRenderer>();
            trail.time = .9f; trail.widthMultiplier = .3f; trail.sharedMaterial = flash;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.Lerp(color, Color.white, .5f), 0), new GradientColorKey(color, 1) }, new[] { new GradientAlphaKey(.9f, 0), new GradientAlphaKey(0, 1) });
            trail.colorGradient = g;
            var fx = Add(go, 2.8f, (f, t) =>
            {
                float rise = t * t * 45;
                var side = new Vector3(Mathf.Sin(t * 14) * 1.2f * (1 - t), 0, Mathf.Cos(t * 11) * 1.2f * (1 - t));
                f.go.transform.position = f.a + Vector3.up * (rise + t * 2) + side;
                f.go.transform.localScale = Vector3.one * Mathf.Lerp(.35f, .12f, t);
            });
            fx.a = at;
        }

        void Label(Vector3 at, string text, Color color)
        {
            var go = new GameObject("Out label", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
            ((RectTransform)go.transform).sizeDelta = new Vector2(600, 100);
            var group = go.AddComponent<CanvasGroup>();
            var t = Text(go.transform, text, OutFontSize, Color.Lerp(color, Color.white, .3f));
            t.rectTransform.sizeDelta = new Vector2(600, 100);
            var outline = t.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(0, 0, 0, .8f); outline.effectDistance = new Vector2(3, -3);
            go.transform.position = at;
            var fx = Add(go, 2.6f, (f, k) =>
            {
                var cam = Services.Session?.ActiveCamera; if (!cam) cam = Camera.main;
                f.go.transform.position = f.a + Vector3.up * k * 1.5f;
                if (cam) f.go.transform.rotation = Quaternion.LookRotation(f.go.transform.position - cam.transform.position, Vector3.up);
                float pop = k < .08f ? Mathf.SmoothStep(0, 1.2f, k / .08f) : 1;
                f.go.transform.localScale = Vector3.one * .006f * pop;
                group.alpha = Mathf.Clamp01((1 - k) / .25f);
            });
            fx.a = at;
        }

        void Banner()
        {
            var go = new GameObject("Eliminated banner", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
            ((RectTransform)go.transform).sizeDelta = new Vector2(900, 260);
            var bg = go.AddComponent<Image>(); bg.sprite = CandyHudVisuals.Pill; bg.type = Image.Type.Sliced; bg.color = new Color(.35f, .03f, .12f, .9f);
            var group = go.AddComponent<CanvasGroup>();
            var big = Text(go.transform, "ELIMINATED", 96, Color.white); big.rectTransform.anchoredPosition = new Vector2(0, 35); big.rectTransform.sizeDelta = new Vector2(900, 130);
            Add(go, 3.2f, (f, k) =>
            {
                var cam = Services.Session?.ActiveCamera; if (!cam) cam = Camera.main;
                if (!cam) return;
                var forward = cam.transform.forward;
                var target = cam.transform.position + forward * 1.6f;
                f.go.transform.position = k < .01f ? target : Vector3.Lerp(f.go.transform.position, target, .15f);
                f.go.transform.rotation = Quaternion.LookRotation(f.go.transform.position - cam.transform.position, Vector3.up);
                float pop = k < .06f ? Mathf.SmoothStep(0, 1.1f, k / .06f) : Mathf.Lerp(1.1f, 1, Mathf.Clamp01((k - .06f) / .05f));
                f.go.transform.localScale = Vector3.one * .0011f * pop;
                group.alpha = Mathf.Clamp01((1 - k) / .2f);
            });
        }

        Font EffectFont => effectFont ? effectFont : effectFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        void WarmOutGlyphs()
        {
            var match = MatchRuntime.Current;
            if (!ReferenceEquals(glyphMatch, match))
            {
                glyphMatch = match;
                nextGlyphActor = 0;
                outGlyphsReady = false;
            }
            var players = match?.Frame?.players;
            if (players == null) return;
            if (!outGlyphsReady)
            {
                using var measurement = WorldGlyphWarmupMarker.Auto();
                RequestOutGlyphs(LocalOut + "A player" + OutSuffix);
                outGlyphsReady = true;
                return;
            }
            if (nextGlyphActor > players.Length) nextGlyphActor = 0;
            if (nextGlyphActor == players.Length) return;

            // Prime one registered survivor per update, using the name shown by the world label.
            var player = players[nextGlyphActor++];
            if (player.id == match.LocalActorId) return;
            var actor = match.FindActor(player.id)?.gameObject;
            if (!actor) return;
            using var actorMeasurement = WorldGlyphWarmupMarker.Auto();
            RequestOutGlyphs(actor.name.Replace(" [AI]", ""));
        }

        void RequestOutGlyphs(string value)
        {
            var font = EffectFont;
            if (!font || !font.dynamic) return;
            foreach (char glyph in value)
            {
                if (char.IsWhiteSpace(glyph) || font.GetCharacterInfo(glyph, out _, OutFontSize, FontStyle.Bold))
                    continue;
                font.RequestCharactersInTexture(value, OutFontSize, FontStyle.Bold);
                break;
            }
        }

        Text Text(Transform parent, string value, int size, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>(); t.text = value; t.font = EffectFont;
            t.fontSize = size; t.fontStyle = FontStyle.Bold; t.alignment = TextAnchor.MiddleCenter; t.color = color; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }

        void Update()
        {
            bool preparedResource = PreparePieceResources();
            UpdatePieces();
            if (!preparedResource) WarmOutGlyphs();
            for (int i = effects.Count - 1; i >= 0; i--)
            {
                var fx = effects[i];
                float t = (Time.time - fx.born) / fx.life;
                if (!fx.go || t >= 1) { if (fx.go) Destroy(fx.go); effects.RemoveAt(i); continue; }
                fx.tick?.Invoke(fx, t);
            }
        }
    }
}
