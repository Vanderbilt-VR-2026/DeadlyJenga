using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    [DefaultExecutionOrder(660)]
    public sealed class CandyDeathOverlay : MonoBehaviour
    {
        const float SpreadSeconds = .28f;
        const float WipeSeconds = .65f;
        // The paint waits a moment so a game-ending death can become GAME OVER instead.
        const float DecideSeconds = .12f;
        const float GameOverSeconds = 1.35f;
        static CandyDeathOverlay active;
        internal static bool GameplayHudHidden => EliminationEffects.LocalBannerVisible ||
            active && active.gameOverAt < 0 && ReferenceEquals(active.deathSession, Services.Session);

        public static bool GameOverActive => active && active.gameOverAt >= 0 && !active.lobbyArrival;

        ISessionInfo deathSession;
        IMatchRuntime deathMatch;
        Camera deathView;
        string actorId, deathRole, deathSpectating;
        int initialDeaths, confirmedDeaths;
        bool sawDeadFrame, sawAliveAfterDeath, localEventSeen, menuAtDeath;
        float began, wipeAt = -1, gameOverAt = -1;
        Canvas bannerCanvas;
        Image bannerDim;
        CanvasGroup bannerGroup;
        RectTransform bannerRect;
        bool lobbyArrival;
        Color tint;
        int environment;
        Canvas canvas;
        Image paint;
        Material material;

        public static void Show(Color color) => Request(color, false);
        public static void ShowLocalDeath(Color color) => Request(color, true);

        public static void ShowGameOver(ISessionInfo session)
        {
            var camera = session?.ActiveCamera;
            if (!camera || GameOverActive) return;
            if (active && active.lobbyArrival)
            {
                active.bannerCanvas.enabled = false;
                Destroy(active.gameObject);
                active = null;
            }
            ShowBanner(session, camera, false);
        }

        internal static bool ShowLobbyArrival(ISessionInfo session)
        {
            var camera = session?.ActiveCamera;
            if (!camera || active) return false;
            ShowBanner(session, camera, true);
            return true;
        }

        static void ShowBanner(ISessionInfo session, Camera camera, bool arriving)
        {
            if (!active)
            {
                var root = new GameObject("Candy death overlay", typeof(RectTransform), typeof(Canvas));
                DontDestroyOnLoad(root);
                active = root.AddComponent<CandyDeathOverlay>();
                active.Begin(Color.clear);
            }
            active.StartGameOver(session, camera, arriving);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen()
        {
            GameEvents.MatchSound += EnvironmentDeath;
            GameEvents.Eliminated += LobbyDeath;
        }

        // Matches show the paint through CandyMatchVisuals; the lobby has no match, so the local player's own
        // elimination shows it here. Paint only: the death sound and haptics already come from Audio.
        static void LobbyDeath(GameObject who, GameObject source)
        {
            if (MatchRuntime.Current != null || !who) return;
            var session = Services.Session;
            if (session?.Player == null || session.PlayingHand || who != session.Player.gameObject) return;
            Request(who.GetComponent<IModeActor>()?.Color ?? Color.cyan, true);
        }

        public static bool LobbyDeathShowing => active && active.deathMatch == null && active.gameOverAt < 0;

        static void EnvironmentDeath(MatchSoundCue cue, Vector3 point)
        {
            int kind = cue == MatchSoundCue.IslandDeath ? 1 : cue == MatchSoundCue.DrowningDeath ? 2 : 0;
            var session = Services.Session;
            if (kind == 0 || session?.Player == null || session.PlayingHand ||
                (session as ILobbyMatchVisitControls)?.VisitingLobby == true ||
                MatchRuntime.Current?.Frame?.phase != RoundPhase.Playing) return;
            // These cues are addressed to the victim; bystanders receive NearbyDeath instead.
            var actor = session.Player.gameObject.GetComponent<IModeActor>();
            Request(actor?.Color ?? Color.cyan, false, kind);
        }

        static void Request(Color color, bool localEvent, int kind = 0)
        {
            var phase = MatchRuntime.Current?.Frame?.phase;
            if (phase == RoundPhase.Victory || phase == RoundPhase.Results) return;
            if (active)
            {
                if (!active.IsAnotherDeath(localEvent))
                {
                    if (kind > 0) active.SetEnvironment(kind);
                    return;
                }
                active.canvas.enabled = false;
                Destroy(active.gameObject);
                active = null;
            }
            var root = new GameObject("Candy death overlay", typeof(RectTransform), typeof(Canvas));
            DontDestroyOnLoad(root);
            active = root.AddComponent<CandyDeathOverlay>();
            active.Begin(color);
            if (kind > 0) active.SetEnvironment(kind);
            active.localEventSeen = localEvent;
        }

        bool IsAnotherDeath(bool localEvent)
        {
            if (!ReferenceEquals(Services.Session, deathSession) || !ReferenceEquals(MatchRuntime.Current, deathMatch)) return true;
            if (localEvent)
            {
                // The character raises this once per life, after setting its eliminated flag.
                bool another = localEventSeen || sawAliveAfterDeath;
                localEventSeen = true;
                return another;
            }
            var player = FindPlayer();
            if (player == null || !player.dying) return false;
            if (localEventSeen && !sawAliveAfterDeath)
            {
                confirmedDeaths = Mathf.Max(confirmedDeaths, player.deaths);
                sawDeadFrame = true;
                return false;
            }
            if (!sawDeadFrame)
            {
                confirmedDeaths = player.deaths;
                sawDeadFrame = true;
                return false;
            }
            return player.deaths > confirmedDeaths || sawAliveAfterDeath && LocalCharacterDead();
        }

        void Begin(Color color)
        {
            began = Time.unscaledTime;
            deathSession = Services.Session;
            deathView = deathSession?.ActiveCamera;
            if (!deathView) deathView = Camera.main;
            menuAtDeath = deathSession?.MenuOpen == true;
            deathMatch = MatchRuntime.Current;
            actorId = deathMatch?.LocalActorId;
            var player = FindPlayer();
            initialDeaths = confirmedDeaths = player?.deaths ?? 0;
            deathRole = player?.role;
            deathSpectating = player?.spectating;
            sawDeadFrame = player != null && (player.dying || !player.alive);

            tint = new Color(color.r, color.g, color.b, 1);
            canvas = GetComponent<Canvas>();
            canvas.sortingOrder = 500;
            var image = new GameObject("Splat", typeof(RectTransform), typeof(Image));
            image.transform.SetParent(transform, false);
            paint = image.GetComponent<Image>();
            paint.raycastTarget = false;
            paint.color = tint;
            var rect = paint.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            int kind = 0;
            if (player?.sinking == true && player.sinkProgress >= .98f) kind = 1;
            var world = Services.World;
            if (deathView && world != null && deathView.transform.position.y <= world.WaterHeight(deathView.transform.position) + .25f) kind = 2;
            SetEnvironment(kind);
        }

        void SetEnvironment(int kind)
        {
            if (material && environment == kind) return;
            environment = kind;
            if (material) Destroy(material);
            var shader = Resources.Load<Shader>(kind == 0 ? "CandyScenery/CandyDeathPaint" : "CandyScenery/CandyBodyFeedback");
            if (!shader || !shader.isSupported) return;
            material = new Material(shader);
            if (kind > 0)
            {
                material.SetTexture("_SandTex", Resources.Load<Texture2D>("CandyScenery/CatwalksSandGrain"));
                material.SetFloat("_DeathKind", kind);
                material.SetVector("_State", new Vector4(0, 0, 0, kind == 1 ? 1 : 0));
            }
            paint.material = material;
            paint.color = kind == 0 ? tint : Color.white;
        }

        MatchPlayerFrame FindPlayer()
        {
            var frame = deathMatch?.Frame;
            if (frame == null || string.IsNullOrEmpty(actorId)) return null;
            foreach (var player in frame.players)
                if (player.id == actorId) return player;
            return null;
        }

        bool LocalCharacterDead()
        {
            var player = deathSession?.Player;
            return NetworkActors.Alive(player) && player.gameObject.GetComponent<IDamageable>()?.Health <= 0;
        }

        bool LocalCharacterAlive()
        {
            var player = deathSession?.Player;
            return NetworkActors.Alive(player) && player.gameObject.GetComponent<IDamageable>()?.Health > 0;
        }

        bool IsNextView(ISessionInfo session, Camera camera)
        {
            if (!ReferenceEquals(session, deathSession) || !ReferenceEquals(MatchRuntime.Current, deathMatch) ||
                !ReferenceEquals(deathView, camera)) return true;
            if (session?.MenuOpen != true) menuAtDeath = false;
            else if (!menuAtDeath) return true;

            // Lobby: no player frame, so clear once the character is back (or after a few seconds).
            if (deathMatch == null) return LocalCharacterAlive() || Time.unscaledTime - began > 4;

            var frame = deathMatch?.Frame;
            if (frame?.phase == RoundPhase.Results || frame?.phase == RoundPhase.Victory) return true;

            var player = FindPlayer();
            if (player == null) return false;
            bool dead = player.dying || !player.alive;
            if (!sawDeadFrame && (dead || player.deaths > initialDeaths))
            {
                confirmedDeaths = player.deaths;
                sawDeadFrame = true;
            }
            bool revived = !dead && LocalCharacterAlive();
            if (sawDeadFrame && revived) sawAliveAfterDeath = true;
            // A local elimination can arrive before the host has published its dying frame.
            return (revived && (sawDeadFrame || player.deaths > initialDeaths))
                || (player.role == "spectator" && deathRole != "spectator")
                || (!string.IsNullOrEmpty(player.spectating) && player.spectating != deathSpectating);
        }

        void LateUpdate()
        {
            var session = Services.Session;
            var camera = session?.ActiveCamera;
            if (!camera) camera = Camera.main;
            if (!camera)
            {
                canvas.enabled = false;
                return;
            }

            float now = Time.unscaledTime;
            var phase = deathMatch?.Frame?.phase;
            // Q83: the round's end turns a pending death paint straight into GAME OVER.
            if (gameOverAt < 0 && (phase == RoundPhase.Victory || phase == RoundPhase.Results)) StartGameOver(session, camera);
            if (gameOverAt >= 0)
            {
                TickGameOver(now);
                return;
            }
            if (now - began < DecideSeconds)
            {
                canvas.enabled = false;
                return;
            }
            float age = now - began - DecideSeconds;
            bool nextView = IsNextView(session, camera);
            if (wipeAt < 0 && age >= SpreadSeconds && nextView) wipeAt = now;
            float wipe = wipeAt < 0 ? 0 : Mathf.Clamp01((now - wipeAt) / WipeSeconds);
            if (wipe >= 1)
            {
                canvas.enabled = false;
                Destroy(gameObject);
                return;
            }

            bool vr = session?.IsVR ?? camera.stereoEnabled;
            var renderMode = vr ? RenderMode.WorldSpace : RenderMode.ScreenSpaceOverlay;
            if (canvas.renderMode != renderMode) canvas.renderMode = renderMode;
            if (canvas.worldCamera != (vr ? camera : null)) canvas.worldCamera = vr ? camera : null;
            float aspect = Mathf.Max(.1f, camera.aspect);
            if (vr) aspect = CandyScreenPlane.Fit((RectTransform)transform, camera);

            if (material)
            {
                material.SetFloat("_Age", Mathf.Min(age, 4));
                material.SetFloat("_Wipe", wipe);
                if (environment == 0) material.SetFloat("_Aspect", aspect);
                else material.SetFloat("_FeedbackTime", Time.unscaledTime % 120);
            }
            else paint.color = new Color(tint.r, tint.g, tint.b, 1 - wipe);
            canvas.enabled = true;
        }

        // GAME OVER plays as soon as the round ends (Victory), before the winner and results.
        void StartGameOver(ISessionInfo session, Camera camera, bool arriving = false)
        {
            gameOverAt = Time.unscaledTime;
            paint.enabled = false;
            lobbyArrival = arriving;
            var go = new GameObject("Candy game over", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            DontDestroyOnLoad(go);
            bannerCanvas = go.GetComponent<Canvas>();
            bannerCanvas.overrideSorting = true;
            bannerCanvas.sortingOrder = 520;
            bool vr = session?.IsVR ?? camera.stereoEnabled;
            CandyHudLayout.Configure(bannerCanvas, null, camera, vr);
            // The desktop dim covers the whole screen. In VR the canvas is a small plane, so a dim
            // there looked like a dark square behind the words (Q83); VR has no backing.
            if (!vr)
            {
                var dimObject = new GameObject("Dim", typeof(RectTransform), typeof(Image));
                dimObject.transform.SetParent(go.transform, false);
                bannerDim = dimObject.GetComponent<Image>();
                bannerDim.raycastTarget = false;
                bannerDim.color = new Color(.09f, .03f, .2f, 0);
                var dimRect = bannerDim.rectTransform;
                dimRect.anchorMin = Vector2.zero;
                dimRect.anchorMax = Vector2.one;
                dimRect.offsetMin = dimRect.offsetMax = Vector2.zero;
            }
            Color accent = arriving ? new Color(.58f, 1f, .83f) : new Color(1f, .81f, .43f);
            var plate = CandyResultsHud.Panel(arriving ? "Lobby arrival" : "Game over title", go.transform,
                new Vector2(800, 162), Vector2.zero, new Color(.09f, .061f, .19f, .98f));
            bannerRect = plate.rectTransform;
            bannerGroup = plate.gameObject.AddComponent<CanvasGroup>();
            bannerGroup.blocksRaycasts = bannerGroup.interactable = false;
            CandyResultsHud.Panel("Transition highlight", plate.transform, new Vector2(104, 5), new Vector2(0, 62), accent);
            var title = CandyResultsHud.Label("Transition title", plate.transform, new Vector2(760, 86), new Vector2(0, 13), arriving ? 50 : 57);
            title.color = accent;
            title.verticalOverflow = VerticalWrapMode.Overflow;
            title.text = arriving ? "BACK AT THE MARINA" : "GAME OVER";
            var detail = CandyResultsHud.Label("Transition detail", plate.transform, new Vector2(684, 35), new Vector2(0, -41), 22);
            string winner = MatchRuntime.Current?.Frame?.winner;
            detail.text = arriving ? "Last match results in the Hall of Fame"
                : string.IsNullOrEmpty(winner) ? "Final standings" : winner == "Draw" ? "Draw" : CandyHudContent.Safe(winner) + " wins";
            TickGameOver(gameOverAt);
        }

        void TickGameOver(float now)
        {
            float t = now - gameOverAt;
            float duration = lobbyArrival ? 2.2f : GameOverSeconds;
            if (t >= duration || !bannerCanvas || !bannerRect || !bannerGroup ||
                lobbyArrival && !ReferenceEquals(Services.Session, deathSession))
            {
                Destroy(gameObject);
                return;
            }
            canvas.enabled = false;
            float reveal = Mathf.SmoothStep(0, 1, t / .22f);
            float fade = 1 - Mathf.SmoothStep(0, 1, (t - duration + .32f) / .32f);
            bannerGroup.alpha = reveal * fade;
            bannerRect.anchoredPosition = new Vector2(0, (lobbyArrival ? -183 : 83) - (1 - reveal) * 7);
            if (bannerDim) bannerDim.color = new Color(.09f, .03f, .2f, (lobbyArrival ? .15f : .44f) * reveal * fade);
        }

        void OnDestroy()
        {
            if (active == this) active = null;
            if (bannerCanvas) Destroy(bannerCanvas.gameObject);
            if (material) Destroy(material);
        }
    }
}
