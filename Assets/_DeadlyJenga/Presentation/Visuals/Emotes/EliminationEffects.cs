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
#if ENABLE_MONO
        static readonly ProfilerMarker WarmPieceMarker=new ProfilerMarker("DJ.Death.CandyPieces.Warmup");
        bool piecePathReady;
        int burstWarmupStep;
        static readonly ProfilerMarker WarmBurstMarker = new ProfilerMarker("DJ.Death.BodyBurst.Warmup");
#endif

        sealed class Fx { public GameObject go; public float born, life; public Action<Fx, float> tick; public Vector3 a, b; }
        readonly List<Fx> effects = new List<Fx>();
        readonly Dictionary<Color, Material> pieceMaterials = new Dictionary<Color, Material>();
        const int BurstPieces = 26;
        sealed class CandyPiece
        {
            public Rigidbody body;
            public MeshFilter mesh;
            public MeshRenderer renderer;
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
            Color[] palette = { color, Color.Lerp(color, Color.white, .5f), Color.white, new Color(1, .5f, .75f), new Color(.35f, 1, .8f) };
            using (PiecesMarker.Auto())
                for (int i = 0; i < BurstPieces; i++) Piece(center + UnityEngine.Random.insideUnitSphere * .35f, palette[i % palette.Length]);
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

        void Piece(Vector3 at, Color color)
        {
            if (!pieceMaterials.TryGetValue(color, out var m)) pieceMaterials[color] = m = DestructionPresentation.MakeMaterial(color, false, true);
            var piece = sparePieces.Count > 0 ? sparePieces.Pop() : CreatePiece();
            var body = piece.body;
            piece.mesh.sharedMesh = UnityEngine.Random.value < .5f ? cube : sphere;
            piece.renderer.sharedMaterial = m;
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
#if ENABLE_MONO
            piecePathReady = true;
#endif
        }

#if ENABLE_MONO
        void WarmPiece()
        {
            using var measurement = WarmPieceMarker.Auto();
            var randomState = UnityEngine.Random.state;
            int index = flyingPieces.Count;
            try
            {
                Piece(transform.position, Color.white);
            }
            finally
            {
                UnityEngine.Random.state = randomState;
            }

            // Return the rehearsal piece before any physics step or frame can see it.
            var piece = flyingPieces[index];
            flyingPieces.RemoveAt(index);
            piece.body.gameObject.SetActive(false);
            sparePieces.Push(piece);
        }
#endif

#if ENABLE_MONO
        void WarmBurstMethods()
        {
            using var measurement = WarmBurstMarker.Auto();
            switch (burstWarmupStep++)
            {
                case 0:
                    ((Action<GameObject, Vector3, Color, string, bool>)OnBurst).Method.MethodHandle.GetFunctionPointer();
                    break;
                case 1:
                    ((Action<Vector3>)Shockwave).Method.MethodHandle.GetFunctionPointer();
                    break;
                case 2:
                    ((Action<Vector3>)Flash).Method.MethodHandle.GetFunctionPointer();
                    break;
                case 3:
                    ((Action<Vector3, Color>)Wisp).Method.MethodHandle.GetFunctionPointer();
                    break;
                case 4:
                    ((Action<Vector3, string, Color>)Label).Method.MethodHandle.GetFunctionPointer();
                    break;
                case 5:
                    ((Action)Banner).Method.MethodHandle.GetFunctionPointer();
                    break;
            }
        }
#endif

        void UpdatePieces()
        {
            // Prepare the first ordinary burst over separate frames, including time spent in the lobby.
            if (sparePieces.Count + flyingPieces.Count < BurstPieces)
            {
                sparePieces.Push(CreatePiece());
#if ENABLE_MONO
                if (!piecePathReady) WarmPiece();
                else if (burstWarmupStep < 6) WarmBurstMethods();
#endif
            }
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
            }
            var players = match?.Frame?.players;
            if (!outGlyphsReady)
            {
                using var measurement = WorldGlyphWarmupMarker.Auto();
                RequestOutGlyphs(LocalOut + "A player" + OutSuffix);
                outGlyphsReady = true;
                return;
            }
            if (players == null || nextGlyphActor >= players.Length) return;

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
            ObserveDeathGlyphs("world label", t);
            return t;
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        static bool? observeDeathGlyphs;
#endif

        [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        internal static void ObserveDeathGlyphs(string label, Text text, string value = null)
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            observeDeathGlyphs ??= Array.IndexOf(Environment.GetCommandLineArgs(), "--dj-glyph-witness") >= 0;
            if (!observeDeathGlyphs.Value || !text.font || !text.font.dynamic)
                return;

            value ??= text.text;
            if (string.IsNullOrEmpty(value)) return;

            var missing = new System.Text.StringBuilder();
            for (int i = 0; i < value.Length; i++)
            {
                char glyph = value[i];
                if (char.IsWhiteSpace(glyph) || value.IndexOf(glyph) != i ||
                    text.font.GetCharacterInfo(glyph, out _, text.fontSize, text.fontStyle))
                    continue;
                if (missing.Length > 0) missing.Append(' ');
                missing.Append(((int)glyph).ToString("X4"));
            }

            Debug.Log($"[DeathGlyphWitness] frame={Time.frameCount} label={label} font={text.font.name} " +
                $"size={text.fontSize} style={text.fontStyle} cachedMisses={missing} text={value.Replace("\n", "\\n")}");
#endif
        }

        void Update()
        {
            UpdatePieces();
            if (sparePieces.Count + flyingPieces.Count >= BurstPieces) WarmOutGlyphs();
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
