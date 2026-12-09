using UnityEngine;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastlePrototype
{
    // When a session starts, Presentation adds its menu and body feedback, and runs the VR menu.
    // GameSession never names any of these; it only raises GameEvents.SessionStarted.
    public sealed class SessionPresentation : MonoBehaviour
    {
        ISessionInfo session;
        CastleWorldMenu worldMenu;
        CandyDemoHud demoHud;
        DeadlyJenga.Presentation.NetworkDiagnosticsHud networkHud;
        bool shown, lastHand, lastVr, inputFocused=true;
        IslandLobbyView lobbyView;
        Camera lastCamera;
        IPlayableCharacter staminaOwner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen() => GameEvents.SessionStarted += Attach;

        static void Attach(GameObject sessionObject)
        {
            var info = sessionObject.GetComponent<ISessionInfo>();
            if (info == null) return;
            if (!sessionObject.GetComponent<DeadlyJenga.NinjaArt.NinjaLanternView>()) sessionObject.AddComponent<DeadlyJenga.NinjaArt.NinjaLanternView>();
            if (!sessionObject.GetComponent<CandyDemoHud>()) sessionObject.AddComponent<CandyDemoHud>();
            if (!sessionObject.GetComponent<DeadlyJenga.CandyArt.ScaffoldPresentation>()) sessionObject.AddComponent<DeadlyJenga.CandyArt.ScaffoldPresentation>();
            if(info.Player!=null&&!info.Player.gameObject.GetComponent<PowerupHud>())info.Player.gameObject.AddComponent<PowerupHud>();
            if(info.Player!=null&&!info.Player.gameObject.GetComponent<DeadlyJenga.Presentation.CandyDesktopCameraMotion>())info.Player.gameObject.AddComponent<DeadlyJenga.Presentation.CandyDesktopCameraMotion>();
            if (!sessionObject.GetComponent<DeadlyJenga.Presentation.CandyPowerupAuras>()) sessionObject.AddComponent<DeadlyJenga.Presentation.CandyPowerupAuras>();
            var driver = sessionObject.GetComponent<SessionPresentation>();
            if (!driver) driver = sessionObject.AddComponent<SessionPresentation>();
            driver.Init(info);
        }

        internal static void AttachLobbyTablet(IslandLobbyView lobby, ISessionInfo info)
        {
            var driver=lobby.GetComponent<SessionPresentation>();
            if(!driver) driver=lobby.gameObject.AddComponent<SessionPresentation>();
            driver.lobbyView=lobby;
            driver.Init(info);
        }

        void Init(ISessionInfo info)
        {
            session = info;
            AttachLocalStamina();
            demoHud=GetComponent<CandyDemoHud>();
            if (!worldMenu) { worldMenu = new GameObject("Headset player tablet").AddComponent<CastleWorldMenu>(); worldMenu.Build(session); }
        }

        void AttachLocalStamina()
        {
            var player = session?.Player;
            if (ReferenceEquals(player, staminaOwner)) return;
            staminaOwner = player;
            if (!NetworkActors.Alive(player) || player is not IPlayerView { ControlledHere: true }) return;
            if (!player.gameObject.GetComponent<CandyStaminaHud>()) player.gameObject.AddComponent<CandyStaminaHud>();
        }

        internal bool MovementSettingsVisible => TabletVisible && worldMenu.ShowingMovementSettings;
        internal bool TabletVisible => shown && worldMenu && worldMenu.isActiveAndEnabled;

        internal static bool LobbyDeveloperAvailable(ISessionInfo info) =>
            info is ILobbyControls &&
            DeadlyJenga.Presentation.GameExperiencePanel.Resolve(info)?.Experience == GameExperience.Demo;

        internal void ResetLobbyTablet()
        {
            if (worldMenu) worldMenu.ResetLobbyContext();
        }

        void LateUpdate()
        {
            if (session == null || !worldMenu) return;
            if (!networkHud && DeadlyJenga.Presentation.NetworkDiagnosticsHud.Shown)
                networkHud = gameObject.AddComponent<DeadlyJenga.Presentation.NetworkDiagnosticsHud>();
            if (networkHud && ReferenceEquals(Services.Session, session))
                networkHud.Display(session, worldMenu.DeveloperTabAvailable);
            else if (networkHud)
                networkHud.Display(session, false);
            AttachLocalStamina();
            bool lobbyAllows=lobbyView ? !lobbyView.WardrobeOpen && session is not ILobbyControls { CodeFocused: true } :
                (session as ILobbyMatchVisitControls)?.VisitingLobby!=true && MatchRuntime.Current?.Frame?.phase!=RoundPhase.Results;
            bool vr = session.IsVR;
            bool show = lobbyAllows && session.MenuOpen &&
                (vr || !demoHud || !demoHud.StudioOpen) &&
                !DeadlyJenga.Presentation.CandyWildlifePanel.Showing(session) &&
                !DeadlyJenga.Presentation.GameExperiencePanel.Showing(session) && !CharacterPicker.Showing(session) &&
                !DeadlyJenga.Presentation.CandyComfortPanel.Showing(session);
            var view = session.ActiveCamera;
            show &= view && view.isActiveAndEnabled;
            if (show != shown || show && (view != lastCamera || session.PlayingHand != lastHand || vr != lastVr))
            {
                worldMenu.Show(show, view);
                shown = show; lastCamera = view; lastHand = session.PlayingHand; lastVr = vr;
            }
            if (shown)
            {
                if (inputFocused) worldMenu.Point(view, session.MenuSelectPressed, session.MenuSelectHeld);
                worldMenu.RefreshTutorialTabletHint();
            }
        }

        void OnApplicationFocus(bool focused)
        {
            inputFocused=focused;
            if (worldMenu) worldMenu.SetInputFocused(focused);
        }

        void OnDisable()
        {
            if (worldMenu) worldMenu.Show(false,null);
            if (networkHud) networkHud.Display(session, false);
            shown=false;
        }

        void OnDestroy() { if (worldMenu) Destroy(worldMenu.gameObject); }
    }
}
