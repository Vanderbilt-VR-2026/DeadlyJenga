using UnityEngine;
using UnityEngine.UI;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;

namespace DeadlyJenga.CastlePrototype
{
    // One cosmetic pass for the local body. No camera FOV, physics or gameplay writes.
    [DisallowMultipleComponent, DefaultExecutionOrder(650)]
    public sealed class CandyStaminaHud : MonoBehaviour
    {
        Canvas canvas;
        Material material;
        MeshRenderer vrQuad;
        IMovementState owner;
        CandyHealthFeedback health;
        Vector4 state;
        Vector2 powerupTint;
        EffectType jumpBoost, speedBoost;
        Camera sprintView;
        float desktopSprint, recovering;
        // The revised stamina look (approved 29 Nov) is the default; off shows the original for comparisons.
        public static bool RevisedLook = true;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetLook() => RevisedLook = true;
        public float Opacity => Showing ? state.x : 0;
        public bool Showing => vrQuad && vrQuad.enabled || canvas && canvas.enabled;
        // The head-camera quad that draws the body feedback (and powerup tint) in VR, for checks.
        public MeshRenderer VrRenderer => vrQuad;
        public Material ScreenMaterial => material;
        public static float TargetOpacity(bool climbing, float grip, bool hidden) =>
            hidden ? 0 : Mathf.SmoothStep(0, 1, 1 - Mathf.Clamp01(grip));
        void Build()
        {
            var shader = Resources.Load<Shader>("CandyScenery/CandyBodyFeedback");
            if (!shader || !shader.isSupported) return;
            var root = new GameObject("Body feedback - no bars", typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>(); canvas.sortingOrder = 60;
            var go = new GameObject("Peripheral feedback", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(root.transform, false);
            var image = go.GetComponent<Image>(); image.raycastTarget = false;
            image.rectTransform.anchorMin = Vector2.zero; image.rectTransform.anchorMax = Vector2.one;
            image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
            material = new Material(shader) { name = "Local body feedback", enableInstancing = true };
            material.SetTexture("_Masks", Resources.Load<Texture2D>("CandyScenery/CandyBodyMasks"));
            material.SetTexture("_SandTex", Resources.Load<Texture2D>("CandyScenery/CatwalksSandGrain"));
            image.material = material;
        }
        void LateUpdate()
        {
            if (!(owner is Object alive && alive)) owner = GetComponent<IMovementState>();
            Present(owner, Time.unscaledDeltaTime);
        }
        public void Present(IMovementState motor, float dt)
        {
            var view = motor as IPlayerView; var body = motor as Behaviour;
            var session = Services.Session; var match = MatchRuntime.Current;
            if (view == null || !body || !body.isActiveAndEnabled || !view.ControlledHere ||
                !view.ViewCamera || !view.ViewCamera.isActiveAndEnabled || motor.InputPaused ||
                session?.MenuOpen == true || session?.PlayingHand == true ||
                (session != null && (session.Player?.gameObject != body.gameObject || session.ActiveCamera != view.ViewCamera)) ||
                (session as ILobbyMatchVisitControls)?.VisitingLobby == true ||
                body.GetComponent<IDamageable>()?.Health <= 0)
            { Hide(); return; }
            MatchPlayerFrame player = null;
            if (session?.Player?.gameObject == body.gameObject && match?.Frame != null)
            {
                foreach (var candidate in match.Frame.players)
                    if (candidate.id == match.LocalActorId) { player = candidate; break; }
                if (match.Frame.phase != RoundPhase.Playing || player == null || !player.alive ||
                    player.dying || player.role == "spectator" || !string.IsNullOrEmpty(player.spectating))
                { Hide(); return; }
            }
            if (!health) health = GetComponent<CandyHealthFeedback>() ?? gameObject.AddComponent<CandyHealthFeedback>();
            health.Sample(player, match?.Rules?.healthEnabled == true, dt);
            string action = (motor as IPlayableCharacter)?.StatusText;
            bool running = action == "SPRINTING";
            // A fast freefall reuses the sprint look: edge streaks and widen on PC, the soft comfort edge in VR.
            bool falling = !motor.Grounded && !motor.Climbing && !motor.Vaulting && motor.VerticalSpeed < -6f;
            UpdateDesktopSprint(view, session as Component, running && !motor.Climbing && !motor.Vaulting || falling, dt);
            bool comfortSprint = view.IsVR && (running || action == "CLIMB SPRINT" || falling);
            float sand = player?.sinking == true && !motor.Climbing && !motor.Vaulting
                ? Mathf.Lerp(.08f, 1, Mathf.Clamp01(player.sinkProgress)) : 0;
            var target = new Vector4(TargetOpacity(motor.Climbing, motor.Stamina, false), health.Damage, comfortSprint ? 1 : 0, sand);
            float before = state.x;
            state.x = Mathf.MoveTowards(state.x, target.x, Mathf.Max(0, dt) * (target.x > state.x ? 2.5f : .9f));
            recovering = Mathf.MoveTowards(recovering, state.x < before - .0001f ? 1 : 0, Mathf.Max(0, dt) * 2);
            state.y = health.Damage;
            state.z = Mathf.MoveTowards(state.z, target.z, Mathf.Max(0, dt) * 5);
            state.w = Mathf.MoveTowards(state.w, target.w, Mathf.Max(0, dt) * 3);
            if (!jumpBoost) jumpBoost = Resources.Load<EffectType>("Powerups/Jump3x");
            if (!speedBoost) speedBoost = Resources.Load<EffectType>("Powerups/Speed2x");
            var effects = motor as IAffectable;
            var activePowerups = new Vector2(effects?.Has(jumpBoost) == true ? 1 : 0,
                effects?.Has(speedBoost) == true ? 1 : 0);
            powerupTint = Vector2.MoveTowards(powerupTint, activePowerups, Mathf.Max(0, dt) * 3);
            if (state.sqrMagnitude < .00001f && powerupTint.sqrMagnitude < .00001f &&
                health.Healing <= 0 && health.Impact <= 0)
            { if (canvas) canvas.enabled = false; CandyScreenPlane.HideQuad(vrQuad); return; }
            if (!canvas) Build(); if (!canvas) return;
            var camera = view.ViewCamera;
            // In VR the plane rides on the head camera, on a layer that camera draws.
            bool vr = view.IsVR || camera.stereoEnabled;
            if (vr)
            {
                canvas.enabled = false;
                CandyScreenPlane.ShowQuad(ref vrQuad, material, camera, "Body feedback (VR)");
            }
            else
            {
                CandyScreenPlane.HideQuad(vrQuad);
                CandyScreenPlane.Attach(canvas, camera, transform, false);
                CandyScreenPlane.Configure(canvas, camera, false);
            }
            material.SetVector("_State", state);
            material.SetVector("_Powerups", new Vector4(powerupTint.x, powerupTint.y, 0, 0));
            material.SetColor("_Ink", player?.color ?? (body.GetComponent<IModeActor>()?.Color ?? Color.cyan));
            material.SetFloat("_Recovery", health.Healing); material.SetFloat("_Impact", health.Impact);
            material.SetVector("_Bearing", health.Bearing);
            material.SetFloat("_FeedbackTime", Time.unscaledTime % 120);
            material.SetFloat("_StaminaStyle", RevisedLook ? 1 : 0);
            material.SetFloat("_StaminaRecover", RevisedLook ? recovering * Mathf.Clamp01(state.x * 4) : 0);
            canvas.enabled = !vr;
        }
        void UpdateDesktopSprint(IPlayerView view, Component session, bool running, float dt)
        {
            if (sprintView && sprintView != view.ViewCamera) ClearDesktopSprint();
            if (view.IsVR || view.ViewCamera.stereoEnabled ||
                (session && session.TryGetComponent<CandyGunSights>(out var sights) && sights.Aiming))
            {
                ClearDesktopSprint();
                return;
            }

            desktopSprint = Mathf.MoveTowards(desktopSprint, running ? 1f : 0f,
                Mathf.Max(0, dt) * (running ? 5f : 3.5f));
            if (desktopSprint <= 0)
            {
                ClearDesktopSprint();
                return;
            }

            sprintView = view.ViewCamera;
            CandySprintCameraFx.SetView(sprintView, desktopSprint);
        }

        void ClearDesktopSprint()
        {
            if (sprintView) CandySprintCameraFx.ClearView(sprintView);
            sprintView = null;
            desktopSprint = 0;
        }

        void Hide()
        {
            ClearDesktopSprint();
            if (canvas) canvas.enabled = false;
            CandyScreenPlane.HideQuad(vrQuad);
            state = Vector4.zero;
            recovering = 0;
            powerupTint = Vector2.zero;
            if (health) health.ResetDisplay();
        }
        void OnDisable() => Hide();
        void OnDestroy() { if (canvas) Destroy(canvas.gameObject); if (vrQuad) Destroy(vrQuad.gameObject); if (material) Destroy(material); }
    }
}
