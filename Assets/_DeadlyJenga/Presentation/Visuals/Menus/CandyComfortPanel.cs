using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;

namespace DeadlyJenga.Presentation
{
    public sealed class CandyComfortPanel : MonoBehaviour
    {
        ISessionInfo session;
        IBlasterControls weaponHand;
        Canvas canvas;
        Image aimDot;
        LineRenderer aimBeam;
        RectTransform panel;
        Text mode,bindings,feedback,leftRoles,rightRoles;
        readonly List<GameObject> diagrams = new List<GameObject>();
        bool home; Camera homeCamera; bool homeVr,inputFocused=true;
        readonly List<Button> buttons=new List<Button>();
        readonly List<Action> actions=new List<Action>();
        InputAction rightSelect,leftSelect;
        bool open,returnToMenu,readyToSelect,wasVr,worldPoseSet;
        Camera eye;
        float nextSample,feedbackUntil;
        int controllerCount;
        bool singleLeft,lastPointerLeft;
        int tabletPointerIdentity=int.MinValue;
        ISurvivorSettings Settings=>session?.Player as ISurvivorSettings;
        bool PreferredLeft=>weaponHand?.LeftHanded==true;
        public static bool HomeShowing(GameObject owner)=>owner&&owner.GetComponent<CandyComfortPanel>()?.open==true;
        public static void OpenHome(GameObject owner,Camera camera,bool vr)
        {
            if(!owner||!camera)return;
            var view=owner.GetComponent<CandyComfortPanel>()??owner.AddComponent<CandyComfortPanel>();
            view.enabled=true;view.home=true;view.homeCamera=camera;view.homeVr=vr;
            view.weaponHand=owner.GetComponent<IBlasterControls>();
            if(!view.canvas)view.Build();
            view.open=true;view.readyToSelect=false;view.nextSample=0;view.Configure(true);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen()
        {
            GameEvents.SessionStarted+=Attach;
            GameEvents.LobbyStarted+=Attach;
        }
        static void Attach(GameObject root)
        {
            if(!root.GetComponent<CandyComfortPanel>())
                root.AddComponent<CandyComfortPanel>().session=root.GetComponent<ISessionInfo>();
        }
        public static bool Showing(ISessionInfo owner)=>(owner as Component)?.GetComponent<CandyComfortPanel>()?.open==true;
        public static void Open(ISessionInfo owner)
        {
            var view=(owner as Component)?.GetComponent<CandyComfortPanel>();
            if(!view||view.open||GameExperiencePanel.Showing(owner)||CandyWildlifePanel.Showing(owner)||
                DeadlyJenga.CastlePrototype.CharacterPicker.Showing(owner))return;
            view.enabled=true;view.home=false;view.weaponHand=owner.Player?.gameObject.GetComponent<IBlasterControls>();
            if(!view.canvas)view.Build();
            view.returnToMenu=owner.MenuOpen;
            view.open=true;
            view.readyToSelect=false;
            view.nextSample=0;
            owner.SetMenu(true);
            view.Configure(true);
        }
        void Build()
        {
            var root=new GameObject("Controls and comfort",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            root.transform.SetParent(transform,false);
            canvas=root.GetComponent<Canvas>();canvas.sortingOrder=1600;
            var scaler=root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1200,900);
            scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            panel=new GameObject("Comfort panel",typeof(RectTransform),typeof(Image)).GetComponent<RectTransform>();
            panel.SetParent(root.transform,false);panel.sizeDelta=new Vector2(1040,880);
            var back=panel.GetComponent<Image>();back.sprite=CandyHudVisuals.Pill;back.type=Image.Type.Sliced;back.color=CandyHudVisuals.Ink;back.raycastTarget=false;
            Label("CONTROLS / DOMINANT HAND",new Vector2(0,390),new Vector2(980,48),32);
            mode=Label("",new Vector2(0,345),new Vector2(980,38),21);
            Add(new Vector2(-250,270),()=>"LEFT DOMINANT"+(PreferredLeft?" / SELECTED":""),()=>SetDominant(true));
            Add(new Vector2(250,270),()=>"RIGHT DOMINANT"+(!PreferredLeft?" / SELECTED":""),()=>SetDominant(false));
            ControllerPicture(true,new Vector2(-425,157));ControllerPicture(false,new Vector2(425,157));
            leftRoles=Label("",new Vector2(-190,157),new Vector2(340,112),23);
            rightRoles=Label("",new Vector2(190,157),new Vector2(340,112),23);
            Add(new Vector2(-250,45),()=>"Look turning / "+(Settings?.TurnLabel??"Set in lobby"),()=>Settings?.CycleTurn());
            Add(new Vector2(250,45),()=>"Look speed / "+(Settings?.SmoothTurnSpeed.ToString("0")??"--")+" deg/s",()=>Settings?.CycleSmoothTurnSpeed());
            Add(new Vector2(-250,-40),()=>"Movement / "+(Settings?.MovementLabel??"Set in lobby"),()=>Settings?.CycleMovement());
            Add(new Vector2(250,-40),()=>"Play style / "+(Settings?.StandingPlay==true?"Standing":"Seated"),()=>{if(Settings?.StandingPlay==true)Settings.UseStationaryPreset();else Settings?.UseStandingPreset();});
            Add(new Vector2(-250,-125),()=>"Snap angle / "+(Settings?.SnapAngle.ToString("0")??"--")+" degrees",()=>Settings?.CycleSnapAngle());
            Add(new Vector2(250,-125),()=>"Recalibrate seated height",()=>Settings?.RecalibrateSeatedHeight());
            Add(new Vector2(-250,-210), LookDirectionLabel, CycleLookDirection);
            Add(new Vector2(130,-210),()=>SprintHold?"Sprint / Hold":"Sprint / Toggle",ToggleSprintMode,224);
            Add(new Vector2(370,-210),()=>IsVrView?(SeatedPitch?"Vertical look / On":"Vertical look / Off"):(CameraMotion?"Camera motion / On":"Camera motion / Off"),()=> { if (IsVrView) ToggleSeatedPitch(); else ToggleCameraMotion(); },224);
            bindings=Label("",new Vector2(0,-287),new Vector2(980,74),19);
            feedback=Label("",new Vector2(0,-340),new Vector2(980,30),20);
            Add(new Vector2(-250,-390),()=>home?"Back to Home":"Back",Close);
            Add(new Vector2(250,-390),()=>home?"Done":"Resume",()=>{Close();session?.SetMenu(false);});
            Add(new Vector2(-250,157), () => DesktopTitle(6), () => CycleDesktop(6));
            Add(new Vector2(250,157), () => DesktopTitle(7), () => CycleDesktop(7));
            aimDot=MenuAim.CreateReticle(panel);
            rightSelect=MenuAim.SelectAction("Comfort right select",false);
            leftSelect=MenuAim.SelectAction("Comfort left select",true);
            rightSelect.Enable();leftSelect.Enable();
        }
        readonly List<Func<string>> titles=new List<Func<string>>();
        void SetDominant(bool left)
        {
            weaponHand?.SetLeftHanded(left);
            nextSample=0;feedbackUntil=Time.unscaledTime+2;
        }
        static readonly (string key, string title, float initial, float[] values)[] DesktopOptions =
        {
            ("CandyLook.Mouse", "Mouse speed", 1f, new[] { .35f,.5f,.65f,.8f,.9f,1f,1.1f,1.25f,1.5f,2f }),
            ("DeadlyJenga.GamepadLookSpeed", "Stick speed", 225f, new[] { 90f,120f,150f,180f,225f,270f,315f,360f }),
            ("CandyLook.Aim", "Zoom sensitivity", 1f, new[] { .5f,.65f,.8f,.9f,1f,1.1f,1.25f }),
            ("CandyLook.Vertical", "Vertical stick speed", .82f, new[] { .6f,.7f,.82f,.9f,1f,1.1f }),
            ("CandyLook.Curve", "Stick curve", .62f, new[] { 0f,.35f,.62f,.85f }),
            ("CandyLook.Deadzone", "Look dead zone", .11f, new[] { .04f,.07f,.11f,.15f,.2f,.25f }),
            ("CandyLook.Fov", "Vertical FOV", 0f, new[] { 0f,55f,60f,65f,70f,75f,80f,85f,90f }),
            ("CandyLook.MoveZone", "Move dead zone", .14f, new[] { .06f,.1f,.14f,.18f,.22f,.28f })
        };

        static string DesktopTitle(int index)
        {
            var option = DesktopOptions[index];
            float value = PlayerPrefs.GetFloat(option.key, option.initial);
            string label = index == 6 ? (value == 0 ? "Default" : value.ToString("0") + " degrees") :
                index == 1 ? value.ToString("0") + " deg/s" :
                index == 4 ? (value == 0 ? "Linear" : value < .5f ? "Light" : value < .8f ? "Balanced" : "Fine") :
                Mathf.RoundToInt(value * 100) + "%";
            return option.title + " / " + label;
        }

        static void CycleDesktop(int index)
        {
            var option = DesktopOptions[index];
            float current = PlayerPrefs.GetFloat(option.key, option.initial);
            foreach (float value in option.values)
                if (value > current + .001f)
                {
                    PlayerPrefs.SetFloat(option.key, value);
                    PlayerPrefs.Save();
                    return;
                }
            PlayerPrefs.SetFloat(option.key, option.values[0]);
            PlayerPrefs.Save();
        }

        static string LookDirectionLabel()
        {
            bool x = PlayerPrefs.GetInt("SurvivorVR.InvertLookX") != 0;
            bool y = PlayerPrefs.GetInt("SurvivorVR.InvertLookY") != 0;
            return "Stick inversion / " + (x && y ? "Both" : x ? "Horizontal" : y ? "Vertical" : "Off");
        }
        static void CycleLookDirection()
        {
            const string x = "SurvivorVR.InvertLookX", y = "SurvivorVR.InvertLookY";
            int next = (PlayerPrefs.GetInt(x) + 2 * PlayerPrefs.GetInt(y) + 1) % 4;
            PlayerPrefs.SetInt(x, next & 1);
            PlayerPrefs.SetInt(y, next >> 1);
        }
        const string SeatedPitchKey = "SurvivorVR.SeatedDualPitch";
        bool IsVrView => home ? homeVr : session?.IsVR == true;
        static bool SeatedPitch => PlayerPrefs.GetInt(SeatedPitchKey,0)!=0;
        static bool SprintHold => PlayerPrefs.GetInt("SurvivorVR.SprintHold",0)!=0;
        static bool CameraMotion => PlayerPrefs.GetInt(CandyDesktopCameraMotion.PrefKey, 1) != 0;

        void ToggleCameraMotion()
        {
            PlayerPrefs.SetInt(CandyDesktopCameraMotion.PrefKey, CameraMotion ? 0 : 1);
            PlayerPrefs.Save();
            nextSample=0;
        }

        void ToggleSprintMode()
        {
            PlayerPrefs.SetInt("SurvivorVR.SprintHold",SprintHold?0:1);
            PlayerPrefs.Save();
            nextSample=0;feedbackUntil=Time.unscaledTime+2;
        }

        void ToggleSeatedPitch()
        {
            PlayerPrefs.SetInt(SeatedPitchKey,SeatedPitch?0:1);
            PlayerPrefs.Save();
            nextSample=0;
        }

        void EnableJoystickLook()
        {
            var settings=Settings;if(settings==null)return;
            var rules=JsonUtility.FromJson<MatchRules>(JsonUtility.ToJson(settings.CurrentRules));
            rules.turn="Smooth";settings.ApplyMatchRules(rules);
        }
        void ControllerPicture(bool left,Vector2 position)
        {
            var image=new GameObject(left?"Left controller":"Right controller",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            diagrams.Add(image.gameObject);
            image.transform.SetParent(panel,false);image.rectTransform.anchoredPosition=position;
            image.rectTransform.sizeDelta=new Vector2(86,112);image.texture=CandyHudVisuals.ControllerDiagram(0,left);image.raycastTarget=false;
        }
        string Roles(bool left)
        {
            string side=left?"LEFT":"RIGHT";
            return side+(left==PreferredLeft?" / DOMINANT\nStick: LOOK\n"+(left?"X":"A")+": JUMP / HOLD CLIMB\nTrigger: FIRE":" / NON-DOMINANT\nStick: MOVE\nStick click: SPRINT");
        }
        void Configure(bool anchor)
        {
            if(!canvas||!home&&session==null)return;
            worldPoseSet = false;
            eye=home?homeCamera:session.ActiveCamera;wasVr=home?homeVr:session.IsVR;
            foreach (var diagram in diagrams) diagram.SetActive(wasVr);
            leftRoles.gameObject.SetActive(wasVr);
            rightRoles.gameObject.SetActive(wasVr);
            canvas.renderMode=wasVr?RenderMode.WorldSpace:RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera=wasVr?eye:null;
            var root=(RectTransform)canvas.transform;
            if(wasVr&&eye)
            {
                MenuAim.PresentInForeground(panel);
                root.sizeDelta=new Vector2(1200,900);root.localScale=Vector3.one;
                panel.localScale=Vector3.one*.00165f;
                if(anchor)
                {
                    var forward=Vector3.ProjectOnPlane(eye.transform.forward,Vector3.up);
                    if(forward.sqrMagnitude<.001f)forward=Vector3.forward;
                    forward.Normalize();
                    panel.SetPositionAndRotation(eye.transform.position+forward*1.65f,Quaternion.LookRotation(forward,Vector3.up));
                }
            }
            else
            {
                panel.localScale=Vector3.one;panel.localRotation=Quaternion.identity;panel.anchoredPosition=Vector2.zero;
            }
        }
        void Update()
        {
            if(!open)return;
            if (aimBeam) aimBeam.enabled = false;
            if(!inputFocused||MenuAim.InputConsumed){if(aimDot)aimDot.gameObject.SetActive(false);return;}
            if((Keyboard.current?.escapeKey.wasPressedThisFrame==true||MenuGamepad.Cancel)){Close();return;}
            if(!home&&(session==null||Services.Session!=session||!session.MenuOpen)||home&&!homeCamera){open=false;canvas.gameObject.SetActive(false);return;}
            if(!home&&(eye!=session.ActiveCamera||wasVr!=session.IsVR))Configure(true);
            canvas.gameObject.SetActive(true);
            int identity=wasVr&&eye?MenuAim.PointerIdentity(eye,PreferredLeft):-1;
            if(lastPointerLeft!=PreferredLeft||tabletPointerIdentity!=identity)
            {lastPointerLeft=PreferredLeft;tabletPointerIdentity=identity;readyToSelect=false;}
            if (wasVr && eye && !worldPoseSet)
            {
                MenuAim.PlaceTablet(panel, eye, session, PreferredLeft, fixedPose: true);
                worldPoseSet = true;
            }
            if(Time.unscaledTime>=nextSample)
            {
                nextSample=Time.unscaledTime+.2f;
                var settings=Settings;if(!home)weaponHand=session.Player?.gameObject.GetComponent<IBlasterControls>();
                controllerCount=0;
                foreach(var device in InputSystem.devices)
                    if(PhysicalController(device))
                    {
                        controllerCount++;
                        singleLeft=HasUsage(device,CommonUsages.LeftHand);
                    }
                string input=!wasVr?(MenuGamepad.Current!=null?"Gamepad":"Keyboard + mouse"):controllerCount==1?"One "+(singleLeft?"LEFT":"RIGHT")+" controller"+(session?.Player?.HasHandTracking==true?" + tracked hand":""):
                    controllerCount>1?"VR controllers":session?.Player?.HasHandTracking==true?"Hand tracking":"VR / waiting for tracking";
                mode.text="Preferred dominant hand: "+(PreferredLeft?"LEFT":"RIGHT")+" / "+input;
                if (wasVr) { leftRoles.text = Roles(true); rightRoles.text = Roles(false); }
                bindings.text=!wasVr&&MenuGamepad.Current!=null?"L stick: move / click sprint. R stick: look / click bash. Start: menu.\nBottom: jump / climb. Left: interact. Top: equip. LT/RT: aim/fire. LB: drop. RB: mode.\nLobby & cities: D-pad Right switches view. Left zooms. Look orbits at low speed.":!wasVr?"WASD: move. Mouse: look. Space: jump / hold climb. Left Shift: sprint.\nClick: fire. V: equip / holster. R: weapon mode. Delete: drop. Esc: back.\nLobby & cities: F5 view. Wheel zoom. Look orbits at rest. Hold middle mouse while moving.":home?"Preference saves for Game and Demo. Look speed and comfort are also available in Lobby / Pause.":
                    controllerCount==1?"One controller: stick moves; grip + stick looks. Your preferred hand stays saved.\nJump: controller primary button. Fire: trigger. Add both controllers for the layout above.":
                    settings?.TurnLabel=="PhysicalOnly"?"JOYSTICK LOOK IS OFF: physical turning selected. Choose Enable stick look.\nTurn your head freely. Menu: bare left Y / native; right-only Grip + B.":
                    "Dominant stick looks left/right. Seated vertical look: "+(SeatedPitch?"On":"Off")+". Non-dominant stick moves.\nJump: dominant X / A. Fire: dominant trigger. Menu: bare left Y / native.";
                for(int i=0;i<buttons.Count;i++)
                {
                    buttons[i].GetComponentInChildren<Text>().text = !wasVr && i >= 2 && i < 8 ? DesktopTitle(i-2) : titles[i]();
                    buttons[i].gameObject.SetActive(!wasVr || (i < 13 && (!home || i < 2 || i >= 10)));
                    buttons[i].interactable=i<2?weaponHand!=null:!wasVr||i>=8||settings!=null;
                }
                buttons[7].interactable=!wasVr||settings!=null&&!settings.StandingPlay;
                feedback.text=Time.unscaledTime<feedbackUntil?"Preference applied locally.":weaponHand==null?"Hand preference provider unavailable.":"Select either dominant hand. This remains available in every game mode.";
            }
            if(!readyToSelect)
            {
                if(session?.MenuSelectHeld!=true&&session?.Player?.SelectHeld!=true&&!rightSelect.IsPressed()&&!leftSelect.IsPressed()&&Mouse.current?.leftButton.isPressed!=true&&!MenuGamepad.Held)readyToSelect=true;
                return;
            }
            bool pressed=false;Vector2 point;
            if(wasVr)
            {
                if(!eye)return;
                var ray=MenuAim.ResolveSelect(eye,home?transform:eye.transform.parent,PreferredLeft,leftSelect,rightSelect,
                    session?.MenuSelectPressed==true||session?.Player?.SelectPressed==true,out pressed,out bool tracked);
                if(!MenuAim.TryPoint(ray,panel,4,out point,out var hit)){aimDot.gameObject.SetActive(false);return;}
                MenuAim.Present(aimDot,hit,true,false);
                MenuAim.PresentBeam(ref aimBeam,panel,ray,hit-ray.direction*.015f,tracked,false);
            }
            else
            {
                if(Mouse.current==null&&MenuGamepad.Current==null||!RectTransformUtility.ScreenPointToLocalPointInRectangle(panel,MenuGamepad.UsingPointer?MenuGamepad.Position:Mouse.current!=null?Mouse.current.position.ReadValue():MenuGamepad.Position,null,out point))return;
                MenuGamepad.PresentPointer(aimDot,point);
                pressed=MenuGamepad.UsingPointer?MenuGamepad.Pressed:Mouse.current?.leftButton.wasPressedThisFrame==true;
            }
            for(int i=0;i<buttons.Count;i++)
            {
                if(!buttons[i].gameObject.activeInHierarchy)continue;
                var rect=(RectTransform)buttons[i].transform;
                var local=point-rect.anchoredPosition;
                bool hover=rect.rect.Contains(local)&&buttons[i].interactable;
                if(wasVr&&hover)MenuAim.Present(aimDot,aimDot.transform.position,true,true);
                bool selected=i<2&&(i==0)==PreferredLeft;
                buttons[i].image.color=hover||selected?CandyHudVisuals.Mint:buttons[i].interactable?CandyHudVisuals.Panel:new Color(.18f,.14f,.24f);
                buttons[i].GetComponentInChildren<Text>().color=hover||selected?CandyHudVisuals.Ink:Color.white;
                if(pressed&&hover)
                {
                    MenuAim.Consume();
                    actions[i]();
                    readyToSelect=false;nextSample=0;
                    if(i<8 || i>=13)feedbackUntil=Time.unscaledTime+1.5f;
                    return;
                }
            }
        }
        static bool PhysicalController(InputDevice device)=>device is XRController controller&&controller.isTracked.isPressed&&device.layout.IndexOf("HandInteraction",StringComparison.OrdinalIgnoreCase)<0;
        static bool HasUsage(InputDevice device,UnityEngine.InputSystem.Utilities.InternedString usage)
        {foreach(var value in device.usages)if(value==usage)return true;return false;}
        void Close()
        {
            if(!open)return;
            open=false;MenuAim.Consume();
            if(canvas)canvas.gameObject.SetActive(false);
            if(aimDot)aimDot.gameObject.SetActive(false);
            if(!home&&Services.Session==session)session.SetMenu(returnToMenu);
        }
        Text Label(string value,Vector2 position,Vector2 size,int fontSize)
        {
            var rect=new GameObject("Comfort label",typeof(RectTransform),typeof(Text)).GetComponent<RectTransform>();
            rect.SetParent(panel,false);rect.anchoredPosition=position;rect.sizeDelta=size;
            var label=rect.GetComponent<Text>();label.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");label.fontSize=fontSize;label.alignment=TextAnchor.MiddleCenter;label.color=Color.white;label.raycastTarget=false;label.text=value;
            return label;
        }
        void Add(Vector2 position,Func<string> title,Action action,float width=470)
        {
            var rect=new GameObject("Comfort control",typeof(RectTransform),typeof(Image),typeof(Button)).GetComponent<RectTransform>();
            rect.SetParent(panel,false);rect.anchoredPosition=position;rect.sizeDelta=new Vector2(width,76);
            var button=rect.GetComponent<Button>();button.image.sprite=CandyHudVisuals.Pill;button.image.type=Image.Type.Sliced;button.image.color=CandyHudVisuals.Panel;button.image.raycastTarget=false;
            var label=Label(title(),Vector2.zero,new Vector2(width-22,68),width<300?20:24);label.transform.SetParent(rect,false);
            int option = buttons.Count - 2;
            buttons.Add(button);
            titles.Add(title);
            if (option >= 0 && option < 6)
                actions.Add(() => { if (IsVrView) action(); else CycleDesktop(option); });
            else actions.Add(action);
        }
        void OnApplicationFocus(bool focused){inputFocused=focused;if(!focused){readyToSelect=false;if(aimDot)aimDot.gameObject.SetActive(false);}}
        void OnDisable(){Close();rightSelect?.Disable();leftSelect?.Disable();}
        void OnEnable(){rightSelect?.Enable();leftSelect?.Enable();}
        void OnDestroy()
        {
            rightSelect?.Dispose();leftSelect?.Dispose();
            if(canvas)Destroy(canvas.gameObject);
        }
    }
}
