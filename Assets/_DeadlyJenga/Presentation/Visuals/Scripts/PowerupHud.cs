using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEngine;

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
        Material material;
        Camera attached;
        MeshRenderer shell;
        Vector2 strength;
        bool triedBuild, loggedShow;
        string lastBlock;

        // The head-camera mesh that draws the effect, on PC and in VR (for checks).
        public MeshRenderer VrRenderer => shell;
        public bool Showing => shell && shell.enabled;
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
                CandyScreenPlane.HideShell(shell);
                return;
            }

            if (!triedBuild) Build();
            if (!material) return;
            bool vr = view.IsVR || camera.stereoEnabled;
            material.SetVector(Boosts, new Vector4(strength.x, strength.y, 0, 0));
            material.SetFloat(Phase, time);
            // One path for PC and VR: a mesh on the player's camera (drawn after the body feedback below it).
            CandyScreenPlane.ShowShell(ref shell, material, camera, "Powerup screen effects", vr, 4001);
            if (!loggedShow)
            {
                loggedShow = true;
                Debug.Log($"[PowerupHud] showing on '{camera.name}' vr={vr} stereo={camera.stereoEnabled} layer={shell.gameObject.layer}");
            }
        }

        // Null when this player owns the view, otherwise why not (logged once on device).
        string Blocked(ISessionInfo session, Camera camera)
        {
            if (session == null) return null;
            if (CandyDeathOverlay.GameplayHudHidden) return "death presentation";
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
            if (!shader || !shader.isSupported)
            {
                Debug.LogWarning("[PowerupHud] powerup screen shader " + (shader ? "is not supported here" : "is missing"));
                return;
            }
            material = new Material(shader) { name = "Local powerup screen effects", enableInstancing = true };
        }

        void Hide()
        {
            CandyScreenPlane.HideShell(shell);
            strength = Vector2.zero;
            attached = null;
            ShownSpeedSeconds = ShownJumpSeconds = 0;
        }

        void OnDisable() => Hide();

        void OnDestroy()
        {
            if (shell) Destroy(shell.gameObject);
            if (material) Destroy(material);
        }
    }
}
