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
        bool shown, lastHand, lastVr, inputFocused=true;
        IslandLobbyView lobbyView;
        Camera lastCamera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen() => GameEvents.SessionStarted += Attach;

        static void Attach(GameObject sessionObject)
        {
            var info = sessionObject.GetComponent<ISessionInfo>();
            if (info == null) return;
            if (!sessionObject.GetComponent<DeadlyJenga.NinjaArt.NinjaLanternView>()) sessionObject.AddComponent<DeadlyJenga.NinjaArt.NinjaLanternView>();
            if (!sessionObject.GetComponent<CandyDemoHud>()) sessionObject.AddComponent<CandyDemoHud>();
            if (!sessionObject.GetComponent<DeadlyJenga.CandyArt.ScaffoldPresentation>()) sessionObject.AddComponent<DeadlyJenga.CandyArt.ScaffoldPresentation>();
            if (info.Player != null && !info.Player.gameObject.GetComponent<CandyStaminaHud>()) info.Player.gameObject.AddComponent<CandyStaminaHud>();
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
            demoHud=GetComponent<CandyDemoHud>();
            if (!worldMenu) { worldMenu = new GameObject("Headset player tablet").AddComponent<CastleWorldMenu>(); worldMenu.Build(session); }
        }

        bool controlsRequested;

        internal void OpenLobbyControls()
        {
            if (!lobbyView || !worldMenu) return;
            controlsRequested = true;
            session.SetMenu(true);
            worldMenu.OpenControls();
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
            bool lobbyAllows=lobbyView ? !lobbyView.WardrobeOpen && session is not ILobbyControls { CodeFocused: true } :
                (session as ILobbyMatchVisitControls)?.VisitingLobby!=true && MatchRuntime.Current?.Frame?.phase!=RoundPhase.Results;
            if (!session.MenuOpen) controlsRequested = false;
            bool vr = session.IsVR;
            bool show = lobbyAllows && session.MenuOpen && (vr || !lobbyView || controlsRequested || MovementTutorial.GuidingTablet(session) || LobbyDeveloperAvailable(session) || worldMenu.NearbyPanelRequested) &&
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
            if (shown && inputFocused) worldMenu.Point(view, session.MenuSelectPressed, session.MenuSelectHeld);
        }

        void OnApplicationFocus(bool focused)
        {
            inputFocused=focused;
            if (worldMenu) worldMenu.SetInputFocused(focused);
        }

        void OnDisable()
        {
            if (worldMenu) worldMenu.Show(false,null);
            shown=false;
        }

        void OnDestroy() { if (worldMenu) Destroy(worldMenu.gameObject); }
    }
}
