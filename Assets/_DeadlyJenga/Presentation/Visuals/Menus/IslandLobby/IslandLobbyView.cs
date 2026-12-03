using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using DeadlyJenga.Presentation;
using UnityEngine.UI;
using DeadlyJenga.Core;
using DeadlyJenga.CandyArt;

namespace DeadlyJenga.CastlePrototype
{
    // Draws the island lobby: ocean, sand and sky, the three terminals and the giant keyboard.
    // Attaches on GameEvents.LobbyStarted; everything it shows or does goes through Core's ILobbyControls.
    [DefaultExecutionOrder(210)]
    public sealed partial class IslandLobbyView : MonoBehaviour
    {
        // Turn the retro spectator TV stack (and its big broadcast TV) back on by setting this to true.
        static readonly bool ShowSpectatorTVs = false;
        partial void BuildComfortControls();
        partial void BuildMayhemMarina();
        partial void UpdateMayhemMarina();
        partial void DisposeMayhemMarina();
        partial void MarinaInteractionRange(ref float distance);
        SessionPresentation tabletDriver;
        ILobbyControls lobby;
        ISessionInfo session;
        IPlayableCharacter Player=>session.Player;
        public CandyEnvironment Environment {get;private set;}
        CandyArtProfile localArt;
        InputAction select,wardrobeCancel;
        sealed class Choice {public MenuStudioAppearance studioAppearance;public string id;public Button button;public BoxCollider collider;public Text label;public Action action;public Func<bool> enabled;public Func<string> title;public Func<bool> visible;public bool physical;public bool candy,selectionGlyph,cabinetCandy,cabinetLink;public bool focusInitialized;public Outline focusOutline;public Shadow focusGlow;public Color faceColor,edgeColor;public Image rim;public Func<bool> selected;public Text description;public LobbyTerminalGlyph glyph;public Transform keyVisual;public Renderer keyRenderer;public MaterialPropertyBlock keyProperties;public float pressedUntil;public Color keyColor;public Image keyGlow,keyGlowSoft;public Graphic keyIcon;public Action<float> slide;public Func<bool> slideEnabled;}
        readonly List<Choice> choices=new List<Choice>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen()=>GameEvents.LobbyStarted+=Attach;
        static void Attach(GameObject lobbyObject)
        {
            var controls=lobbyObject.GetComponent<ILobbyControls>();var info=lobbyObject.GetComponent<ISessionInfo>();
            if(controls==null||info==null||!NetworkActors.Alive(info.Player))return;
            var view=lobbyObject.GetComponent<IslandLobbyView>();if(!view)view=lobbyObject.AddComponent<IslandLobbyView>();
            view.Build(info,controls);
        }
        void Build(ISessionInfo info,ILobbyControls controls)
        {
            if(session!=null)return;
            session=info;lobby=controls;
            GameEvents.Emoted+=LobbyResidenceChanged;
            BuildIsland();
            select=MenuAim.SelectAction("Lobby select",false);
            select.AddBinding("<XRController>{LeftHand}/trigger");
            MenuAim.AddSelectBindings(select,true);
            select.Enable();
            wardrobeCancel=new InputAction("Leave wardrobe",InputActionType.Button,"<XRController>{RightHand}/secondaryButton");
            wardrobeCancel.AddBinding("<XRController>{LeftHand}/secondaryButton");wardrobeCancel.Enable();
            BuildTerminals();
            BuildCandyDesign();
            BuildComfortControls();
            BuildWardrobe();
            BuildMayhemMarina();
            LoadMenuStudioDefinition();
            // The spectator TV wall is switched off for now. All its code (IslandLobbyView.TVs.cs,
            // LobbySpectatorTVWall) is kept; set ShowSpectatorTVs to true to bring it back.
            if(ShowSpectatorTVs)BuildTVWall();
            SessionPresentation.AttachLobbyTablet(this,info);
            tabletDriver = GetComponent<SessionPresentation>();
        }
        void BuildIsland()
        {
            var prefab=lobby.EnvironmentPrefab as CandyEnvironment;if(!prefab){Debug.LogError("Island lobby environment prefab needs a CandyEnvironment.",this);return;}
            var art=lobby.Art as CandyArtProfile;
            localArt=Instantiate(art?art:prefab.profile);localArt.name="Lobby art (runtime copy)";
            localArt.islandRadius=8;localArt.fitIslandToFoundation=false;localArt.alignSandToFoundation=false;
            localArt.sandHeight=.45f;localArt.sandRelief=.28f;localArt.sandMargin=.65f;localArt.sandShoreWidth=2.1f;localArt.terrainResolution=96;
            Environment=Instantiate(prefab,transform);Environment.WorldOverride=lobby as IWorldQuery;Environment.name="Island  /  castle ocean, sand and sky";Environment.profile=localArt;Environment.foundation=null;Environment.applyLighting=(lobby as ILobbyMatchVisitControls)?.VisitingLobby!=true;
            lobbySun=new GameObject("Island sunlight").AddComponent<Light>();lobbySun.transform.SetParent(transform,false);lobbySun.type=LightType.Directional;lobbySun.enabled=Environment.applyLighting;Environment.sun=lobbySun;
            if((lobby as ILobbyMatchVisitControls)?.VisitingLobby==true)
            {
                foreach(var component in Environment.GetComponents<MonoBehaviour>())component.enabled=false;
                Environment.profile=localArt;Environment.foundation=null;
                var baseline=Environment.GetComponent<CandyArtBaseline>();if(baseline)baseline.map=null;
                var terrain=Environment.sandRenderer.GetComponent<CandySandbar>();if(terrain)terrain.map=null;
            }
            Environment.Refresh();var sand=Environment.sandRenderer;
            lobby.SetFloor(sand.GetComponent<MeshFilter>().sharedMesh,sand.transform);   // the lobby makes the floor collider
        }
        Image lobbyAimDot;
        Canvas lobbyAimCanvas;
        Canvas nextMatchCanvas;
        Text nextMatchLabel;
        Camera nextMatchCamera;
        bool nextMatchVr;
        int nextMatchSeconds=-1;
        LineRenderer lobbyAimBeam;
        bool trackedLobbyPointer;
        void EnsureLobbyAimCanvas()
        {
            if(!lobbyAimCanvas)
            {
                var root=new GameObject("Lobby terminal reticle",typeof(RectTransform),typeof(Canvas));
                root.transform.SetParent(transform,false);
                lobbyAimCanvas=root.GetComponent<Canvas>();
                lobbyAimCanvas.renderMode=RenderMode.WorldSpace;
                lobbyAimCanvas.overrideSorting=true;
                lobbyAimCanvas.sortingOrder=MenuAim.PointerSortOrder+1;
                lobbyAimDot=MenuAim.CreateReticle(root.transform);
                MenuAim.PresentInForeground(root.transform);
            }
        }
        void DrawLobbyAim(Ray ray,float distance,bool hit,bool actionable=true)
        {
            if(!hit)
            {
                if(Player!=null&&!Player.IsVR&&Player.ViewCamera!=null)
                {
                    EnsureLobbyAimCanvas();
                    var centerPoint=ray.GetPoint(1.8f);
                    lobbyAimCanvas.worldCamera=Player.ViewCamera;
                    lobbyAimCanvas.transform.SetPositionAndRotation(centerPoint,Player.ViewCamera.transform.rotation);
                    lobbyAimCanvas.transform.localScale=Vector3.one*0.0013f;
                    MenuAim.Present(lobbyAimDot,centerPoint,true,false);
                }
                else if(lobbyAimDot)lobbyAimDot.gameObject.SetActive(false);
                if(lobbyAimBeam)lobbyAimBeam.enabled=false;
                return;
            }
            MenuAim.PresentBeam(ref lobbyAimBeam, transform, ray, ray.GetPoint(Mathf.Max(.1f,distance-.035f)),
                Player.IsVR && trackedLobbyPointer && distance > .03f && hit, actionable);
            EnsureLobbyAimCanvas();
            var point=ray.GetPoint(Mathf.Max(.1f,distance-.035f));
            lobbyAimCanvas.worldCamera=Player.ViewCamera;
            var reticle=lobbyAimCanvas.transform;
            reticle.SetPositionAndRotation(point,Player.ViewCamera.transform.rotation);
            reticle.localScale=Vector3.one*Mathf.Clamp(distance*.0007f,.0007f,.003f);
            MenuAim.Present(lobbyAimDot,point,true,actionable);
        }
        bool terminalRequireRelease=true,inputFocused=true;
        void OnApplicationFocus(bool focused)
        {
            inputFocused = focused;
            if(!focused){if(lobbyAimBeam)lobbyAimBeam.enabled=false;if(lobbyAimDot)lobbyAimDot.gameObject.SetActive(false);}
            terminalRequireRelease = true;
            wardrobeDragDevice = 0;
            draggingKeyboard=false;
        }
        bool TabletOwnsLobbyInput => session?.MenuOpen == true && !wardrobeOpen && lobby?.CodeFocused != true &&
            (session.IsVR || (tabletDriver && tabletDriver.TabletVisible) || SessionPresentation.LobbyDeveloperAvailable(session));

        bool LocalModalBlocked => TabletOwnsLobbyInput || MenuAim.InputConsumed ||
            GameExperiencePanel.Showing(session) || CandyComfortPanel.Showing(session) ||
            CandyWildlifePanel.Showing(session) || CharacterPicker.Showing(session);

        void Update()
        {
            UpdateNextMatchHud();
            if (lobbyAimBeam) lobbyAimBeam.enabled = false;
            if (lobbyAimDot) lobbyAimDot.gameObject.SetActive(false);
            trackedLobbyPointer = false;
            var keyboard=Keyboard.current;
            if(inputFocused&&spectatorWall&&spectatorWall.FullScreen&&
                (keyboard?.escapeKey.wasPressedThisFrame==true||session.MenuOpen))
            {
                spectatorWall.CloseFullScreen();
                terminalRequireRelease=true;
                if(session.MenuOpen)session.SetMenu(false);
                MenuAim.Consume();
                return;
            }
            if(!inputFocused||LocalModalBlocked||lobby==null||!NetworkActors.Alive(Player)||!Player.gameObject.activeInHierarchy||!Player.ViewCamera)
            {
                terminalRequireRelease=true;wardrobeDragDevice=0;draggingKeyboard=false;
                if(lobbyAimDot)lobbyAimDot.gameObject.SetActive(false);
                return;
            }
            var mouse=Mouse.current;var eye=Player.ViewCamera;
            UpdateMayhemMarina();
            if(UpdateWardrobe()){if(lobbyAimDot)lobbyAimDot.gameObject.SetActive(false);return;}
            bool vr = Player.IsVR;
            bool codePointer = !vr && lobby.CodeFocused && MenuGamepad.UsingPointer;
            bool gamepadInteract = !vr && MenuGamepad.InteractPressed;
            bool pointerHeld = vr ? select.IsPressed() || Player.SelectHeld :
                mouse?.leftButton.isPressed==true || MenuGamepad.InteractHeld || (codePointer && MenuGamepad.Held);
            bool held = pointerHeld || !vr && !lobby.CodeFocused && keyboard?.eKey.isPressed==true;
            if(terminalRequireRelease){if(!held)terminalRequireRelease=false;return;}
            bool pressed = vr ? Player.SelectPressed :
                !lobby.CodeFocused && keyboard?.eKey.wasPressedThisFrame==true || mouse?.leftButton.wasPressedThisFrame==true ||
                gamepadInteract || (codePointer && MenuGamepad.Pressed);
            int pointerDevice=0;
            Ray ray;
            if (Player.IsVR)
            {
                bool preferredLeft=Player.gameObject.GetComponent<IBlasterControls>()?.LeftHanded==true;
                ray=MenuAim.Resolve(eye,eye.transform.parent,preferredLeft,false,false,out trackedLobbyPointer,out _);
                if(!trackedLobbyPointer && (lobby as ILobbyMatchVisitControls)?.VisitingLobby==true &&
                    MenuAim.TryHandPointer(eye,Player,preferredLeft,out var visitorHandRay))ray=visitorHandRay;
                trackedLobbyPointer |= MenuAim.IsTrackedPointer(eye, ray);
                if (select.IsPressed() || select.WasPressedThisFrame())
                {
                    if (MenuAim.TryActionPointer(eye,select,out var controllerRay,out pointerDevice))
                    {
                        ray=controllerRay;
                        trackedLobbyPointer=true;
                        pressed=select.WasPressedThisFrame();
                    }
                    else
                    {
                        pressed=false;
                        pointerHeld=false;
                    }
                }
            }
            else if (codePointer)
                ray = eye.ScreenPointToRay(MenuGamepad.Position);
            else
                ray = session.MenuOpen && mouse != null && !gamepadInteract
                    ? eye.ScreenPointToRay(mouse.position.ReadValue()) : new Ray(eye.transform.position, eye.transform.forward);
            if (spectatorWall && spectatorWall.FullScreen)
            {
                if (pressed || keyboard?.escapeKey.wasPressedThisFrame == true)
                {
                    spectatorWall.CloseFullScreen();
                    terminalRequireRelease=true;
                }
                MenuAim.Consume();
                return;
            }
            if (fittingCamera && fittingVr)
                ray = new Ray(fittingOrigin + fittingRotation * (ray.origin - trackingOrigin), fittingRotation * ray.direction);
            Point(ray,pressed,pointerHeld,pointerDevice);
            UpdateStations();
        }

        void UpdateNextMatchHud()
        {
            var experience=session as IGameExperienceControls;
            var view=session?.ActiveCamera;
            bool show=view&&ReferenceEquals(Services.Session,session)&&experience?.AutomaticRounds==true&&
                experience.GamePhase==RoomGamePhase.Selected&&experience.CountdownSeconds>0&&experience.CountdownSeconds<=25f&&
                experience.ProfileId?.StartsWith("play:",StringComparison.Ordinal)==true;
            if(!show)
            {
                if(nextMatchCanvas)nextMatchCanvas.enabled=false;
                return;
            }
            if(!nextMatchCanvas)
            {
                var hud=new GameObject("Next match HUD",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
                hud.transform.SetParent(transform,false);
                nextMatchCanvas=hud.GetComponent<Canvas>();
                nextMatchCanvas.sortingOrder=26;
                nextMatchLabel=CandyHudCards.Create((RectTransform)hud.transform,"Next match",
                    new Vector2(0,334),new Vector2(270,40),18,TextAnchor.MiddleCenter);
                CandyHudCards.Badge(nextMatchLabel);
                CandyHudCards.Tint(nextMatchLabel,CandyHudVisuals.Mint,.45f);
            }
            if(nextMatchCamera!=view||nextMatchVr!=session.IsVR)
            {
                nextMatchCamera=view;
                nextMatchVr=session.IsVR;
                CandyHudLayout.Configure(nextMatchCanvas,transform,view,nextMatchVr);
            }
            nextMatchCanvas.enabled=true;
            int seconds=Mathf.CeilToInt(experience.CountdownSeconds);
            if(seconds==nextMatchSeconds)return;
            nextMatchSeconds=seconds;
            nextMatchLabel.text="NEXT MATCH IN "+seconds+" S";
        }
        readonly RoomLeaveConfirmation terminalLeave=new RoomLeaveConfirmation();
        bool ConfirmingTerminalLeave=>lobby.Connected&&!lobby.IsHost&&!lobby.Busy&&terminalLeave.Pending(lobby,lobby.HostCode,Time.unscaledTime);
        string TerminalLeaveLabel(string idle)=>ConfirmingTerminalLeave?
            "CONFIRM LEAVE · DISCONNECT FROM HOST":idle;
        void LeaveFromTerminal()
        {
            if(lobby.CanLeave&&terminalLeave.Select(lobby,lobby.HostCode,lobby.Connected&&!lobby.IsHost&&!lobby.Busy,Time.unscaledTime))
                lobby.Leave();
        }
        public bool InvokeChoice(string id) => InvokeChoice(id, 0);

        bool InvokeChoice(string id, int pointerDevice)
        {
            if (LocalModalBlocked || string.IsNullOrEmpty(id)) return false;
            bool map = id.StartsWith("map-", StringComparison.Ordinal);
            bool mode = id.StartsWith("mode-", StringComparison.Ordinal);
            if ((map || mode) && !GameExperiencePanel.CanEditRawChoices(session)) return false;

            var choice = choices.FirstOrDefault(c => c.id == id);
            if (choice == null)
            {
                if (id == "leave" && lobby.CanLeave) { MenuAim.Consume(); LeaveFromTerminal(); return true; }
                bool selected = map ? lobby.SelectMap(id.Substring(4)) : mode && lobby.SelectMode(id.Substring(5));
                if (selected) MenuAim.Consume();
                return selected;
            }
            if (!choice.button || !choice.button.transform.parent.gameObject.activeInHierarchy ||
                choice.visible?.Invoke() == false || choice.enabled?.Invoke() == false) return false;
            choice.pressedUntil = Time.unscaledTime + .16f;
            PaintCandyChoice(choice, true, true);
            if (choice.physical) UpdatePhysicalKey(choice, true);
            MenuAim.Consume();
            MenuAim.PulsePress(pointerDevice);
            choice.action();
            return true;
        }
        bool RefreshChoice(Choice choice)
        {
            bool shown=choice.visible?.Invoke()!=false;
            choice.button.gameObject.SetActive(shown);
            if(!shown)return false;
            bool raw=choice.id.StartsWith("map-",StringComparison.Ordinal)||choice.id.StartsWith("mode-",StringComparison.Ordinal);
            bool usable=choice.enabled?.Invoke()!=false&&(!raw||GameExperiencePanel.CanEditRawChoices(session));
            choice.button.interactable=usable;
            choice.collider.enabled=usable;
            if(choice.title!=null)choice.label.text=choice.title();
            return true;
        }

        public void Point(Ray ray,bool pressed,bool held=false,int pointerDevice=0)
        {
            Choice nearest=null;float distance=4;MarinaInteractionRange(ref distance);Vector3 selectionPoint=default;
            if (marina && Physics.Raycast(ray, out var obstruction, distance, 1 << Layers.Surface, QueryTriggerInteraction.Ignore))
                distance = Mathf.Min(distance,obstruction.distance+.05f);
            foreach(var choice in choices)
            {
                if(wardrobeOpen&&Player.IsVR&&choice.button&&!choice.button.transform.IsChildOf(wardrobePanel))continue;
                if(!choice.button||!choice.button.transform.parent.gameObject.activeInHierarchy)continue;
                if(!RefreshChoice(choice))continue;
                bool usable=choice.button.interactable;
                if(choice.physical && usable)
                {
                    if(Vector3.Dot(ray.direction,choice.collider.transform.forward)>0&&choice.collider.Raycast(ray,out var hit,distance)&&hit.distance<distance){nearest=choice;distance=hit.distance;selectionPoint=hit.point;}
                }
                else if(!choice.physical && MenuAim.TryPoint(ray,(RectTransform)choice.button.transform,distance,out _,out var point))
                {
                    float depth=Vector3.Distance(ray.origin,point);
                    if(depth<distance){nearest=choice;distance=depth;selectionPoint=point;}
                }
                if(choice.physical)choice.button.image.color=Color.clear;
                if(choice.physical)UpdatePhysicalKey(choice,false);
            }
            foreach(var choice in choices)
                if(choice.button&&choice.button.gameObject.activeInHierarchy)PaintCandyChoice(choice,choice==nearest,choice.button.interactable);
            PreviewMapChoice(nearest?.id);
            if (DragRoomCodeKeyboard(ray, pressed, held, pointerDevice, distance, out float keyboardDepth))
            {
                DrawLobbyAim(ray, keyboardDepth, true);
                return;
            }
            if (!wardrobeOpen && spectatorWall && spectatorWall.TryPoint(ray,distance,out int channel,out float tvDepth))
            {
                DrawLobbyAim(ray,tvDepth,true);
                if (pressed && spectatorWall.OpenFullScreen(channel))
                {
                    MenuAim.Consume();
                    MenuAim.PulsePress(pointerDevice);
                    terminalRequireRelease=true;
                }
                return;
            }
            bool actionable = nearest != null && nearest.button.interactable;
            if(actionable)
            {
                if(nearest.physical)UpdatePhysicalKey(nearest,true);
                if(nearest.slide!=null&&(nearest.slideEnabled?.Invoke()??true)&&(pressed||held)){var rect=(RectTransform)nearest.button.transform;nearest.slide(Mathf.InverseLerp(-rect.rect.width*.5f,rect.rect.width*.5f,rect.InverseTransformPoint(selectionPoint).x));}
                else if(pressed)InvokeChoice(nearest.id,pointerDevice);
            }
            bool hitStation = nearest != null;
            if (!hitStation)
            {
                RectTransform[] stations = { hostStation, setupStation, joinStation, wardrobePanel, piano };
                foreach (var station in stations)
                {
                    if (station && station.gameObject.activeInHierarchy &&
                        MenuAim.TryPoint(ray, station, distance, out _, out var stationPoint))
                    {
                        float depth = Vector3.Distance(ray.origin, stationPoint);
                        if (depth < distance)
                        {
                            distance = depth;
                            selectionPoint = stationPoint;
                            hitStation = true;
                        }
                    }
                }
            }
            DrawLobbyAim(ray,distance,hitStation,actionable);
        }
        void OnGUI()
        {
            if(lobby==null||!NetworkActors.Alive(Player)||!Player.gameObject.activeInHierarchy||Player.IsVR)return;
            if(LocalModalBlocked)return;
            if(session.MenuOpen&&GUI.Button(new Rect(490,15,330,60),"CONTROLS / LEFT OR RIGHT HAND"))DeadlyJenga.Presentation.CandyComfortPanel.Open(session);
            if (session.MenuOpen && !lobby.CodeFocused && !wardrobeOpen && GUI.Button(new Rect(490,81,330,52),"HOW TO PLAY"))
                tabletDriver.OpenLobbyControls();
            bool typing=lobby.CodeFocused;
            string escapeHint=SessionPresentation.LobbyDeveloperAvailable(session)?"Esc opens tablet":"Esc releases mouse";
            bool gamepad = MenuGamepad.Current != null;
            string controls = gamepad
                ? "ISLAND LOBBY  /  Left stick move  /  Right stick aim\nAim at a terminal button and press X"
                : "ISLAND LOBBY  /  WASD move  /  mouse look\nE / click selects  /  " + escapeHint;
            GUI.Box(new Rect(15,15,460,typing?95:70),controls+
                (typing?"\nType your code  /  Enter joins  /  Backspace erases":""));
        }
        void OnDestroy()
        {
            GameEvents.Emoted-=LobbyResidenceChanged;
            if(nextMatchCanvas)Destroy(nextMatchCanvas.gameObject);
            if(lobbySun)Destroy(lobbySun.gameObject);
            DisposeMayhemMarina();
            DisposeWardrobe();
            DisposeCandyDesign();
            DisposeControllerArtwork();
            if(codeKeyboard!=null)codeKeyboard.onTextInput-=CodeText;
            if(keyboardMaterial)Destroy(keyboardMaterial);if(keyboardMesh)Destroy(keyboardMesh);if(cabinetMesh)Destroy(cabinetMesh);if(consoleSphere)Destroy(consoleSphere);
            select?.Dispose();wardrobeCancel?.Dispose();if(Environment)Destroy(Environment.gameObject);if(localArt)Destroy(localArt);
        }
    }
}
