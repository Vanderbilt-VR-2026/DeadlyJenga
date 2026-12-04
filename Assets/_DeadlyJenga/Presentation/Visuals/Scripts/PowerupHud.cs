using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace DeadlyJenga.CastlePrototype
{
    [DisallowMultipleComponent, DefaultExecutionOrder(650)]
    public sealed class PowerupHud : MonoBehaviour
    {
        static readonly int Boosts = Shader.PropertyToID("_Boosts");
        static readonly int Phase = Shader.PropertyToID("_Phase");

        IPlayerView view;
        ITimedEffects effects;
        IDamageable health;
        EffectType speedType, jumpType;
        Canvas canvas;
        Material material;
        Camera attached;
        MeshRenderer vrQuad;
        Vector2 strength;
        bool triedBuild;
        string lastBlock;

        // The head-camera quad that draws the effect in VR (for checks).
        public MeshRenderer VrRenderer => vrQuad;
        public bool Showing => vrQuad && vrQuad.enabled || canvas && canvas.enabled;
        public Material ScreenMaterial => material;

        public float ShownSpeedSeconds { get; private set; }
        public float ShownJumpSeconds { get; private set; }

        void Awake()
        {
            view = GetComponent<IPlayerView>();
            effects = GetComponent<ITimedEffects>();
            health = GetComponent<IDamageable>();
            speedType = Resources.Load<EffectType>("Powerups/Speed2x");
            jumpType = Resources.Load<EffectType>("Powerups/Jump3x");
        }

        void LateUpdate() => Present(Time.unscaledDeltaTime, (float)(Time.unscaledTimeAsDouble % 120));

        void Present(float dt, float time)
        {
            var session = Services.Session;
            var camera = view?.ViewCamera;
            string block = effects == null ? "no timers" : view?.ControlledHere != true ? "not controlled here" :
                !camera || !camera.isActiveAndEnabled ? "no active camera" :
                health != null && health.Health <= 0 ? "dead" : Blocked(session, camera);
            if (block != null)
            {
                // One device log line when a boost is running but the screen effect is held back.
                if (effects != null && block != lastBlock &&
                    (effects.SecondsRemaining(speedType) > 0 || effects.SecondsRemaining(jumpType) > 0))
                    Debug.Log("[PowerupHud] boost active but hidden: " + block);
                lastBlock = block;
                Hide();
                return;
            }
            lastBlock = null;

            if (attached != camera)
            {
                strength = Vector2.zero;
                attached = camera;
            }

            ShownSpeedSeconds = effects.SecondsRemaining(speedType);
            ShownJumpSeconds = effects.SecondsRemaining(jumpType);
            strength.x = Ease(strength.x, ShownSpeedSeconds > 0, dt);
            strength.y = Ease(strength.y, ShownJumpSeconds > 0, dt);
            if (strength == Vector2.zero)
            {
                if (canvas) canvas.enabled = false;
                CandyScreenPlane.HideQuad(vrQuad);
                return;
            }

            if (!triedBuild) Build();
            if (!material) return;
            bool vr = view.IsVR || camera.stereoEnabled;
            material.SetVector(Boosts, new Vector4(strength.x, strength.y, 0, 0));
            material.SetFloat(Phase, time);
            if (vr)
            {
                if (canvas) canvas.enabled = false;
                CandyScreenPlane.ShowQuad(ref vrQuad, material, camera, "Powerup screen effects (VR)");
                return;
            }
            CandyScreenPlane.HideQuad(vrQuad);
            if (!canvas) return;
            CandyScreenPlane.Attach(canvas, camera, transform, false);
            CandyScreenPlane.Configure(canvas, camera, false);
            canvas.enabled = true;
        }

        // Null when this player owns the view, otherwise why not (logged once on device).
        string Blocked(ISessionInfo session, Camera camera)
        {
            if (session == null) return null;
            if (session.MenuOpen) return "menu open";
            if (session.PlayingHand) return "playing the hand";
            if (session.Player?.gameObject != gameObject) return "not the session player";
            if (session.Player.InputSuspended) return "input suspended";
            if (session.ActiveCamera != camera) return "session camera differs";
            if ((session as ILobbyMatchVisitControls)?.VisitingLobby == true) return "visiting lobby";
            if ((session.Demo as ISpectatorControls)?.Spectating == true) return "spectating";

            var match = MatchRuntime.Current;
            var frame = match?.Frame;
            if (frame == null) return null;
            if (frame.phase != RoundPhase.Playing) return "phase " + frame.phase;
            foreach (var player in frame.players)
                if (player.id == match.LocalActorId)
                    return player.alive && !player.dying && player.role != "spectator" &&
                        string.IsNullOrEmpty(player.spectating) ? null : "local player not alive in frame";
            return "local player missing from frame";
        }

        static float Ease(float value, bool active, float dt) =>
            Mathf.MoveTowards(value, active ? 1 : 0, dt * (active ? 6 : 3.5f));

        void Build()
        {
            triedBuild = true;
            var shader = Resources.Load<Shader>("CandyScenery/CandyPowerupScreenFx");
            if (!shader || !shader.isSupported) return;
            material = new Material(shader) { name = "Local powerup screen effects", enableInstancing = true };

            var root = new GameObject("Powerup screen effects", typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>();
            canvas.sortingOrder = 32;
            var image = new GameObject("Powerup light", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(root.transform, false);
            image.raycastTarget = false;
            image.rectTransform.anchorMin = Vector2.zero;
            image.rectTransform.anchorMax = Vector2.one;
            image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
            image.material = material;
        }

        void Hide()
        {
            if (canvas) canvas.enabled = false;
            CandyScreenPlane.HideQuad(vrQuad);
            strength = Vector2.zero;
            attached = null;
            ShownSpeedSeconds = ShownJumpSeconds = 0;
        }

        void OnDisable() => Hide();

        void OnDestroy()
        {
            if (canvas) Destroy(canvas.gameObject);
            if (vrQuad) Destroy(vrQuad.gameObject);
            if (material) Destroy(material);
        }
    }
}
