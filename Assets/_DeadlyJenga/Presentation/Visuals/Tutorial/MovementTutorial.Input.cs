using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using DeadlyJenga.CandyAudio;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class MovementTutorial
    {
        enum Cue { None, Keys, Key, Stick, Face, Grip, Gesture }
        Cue cue;
        bool left, right, hands, standing, dominantLeft, ar, assist, fist, physical, toggle;
        bool illustratedLeft, navArmed, pinchNavigation, pointedAtSkip;
        float confirmationUntil;
        int pressingDevice;
        bool gamepad;
        RawImage cap, lookCap;
        Texture2D keyboardArt, padArt;
        int previousInputs = -1;
        Transform course;
        RectTransform picture, highlight, hand;
        RawImage pictureImage, clip;
        Text caption;
        readonly RectTransform[,] bones = new RectTransform[5,2];
        readonly Texture2D[] clips = new Texture2D[3];
        Texture2D mouse, questLeft, questRight;
        static readonly int[] Frames = {28,33,54};
        bool Single => left != right;
        bool MoveLeft => Single ? left : !dominantLeft;
        bool JumpLeft => Single ? left : dominantLeft;
        bool Gesture => hands && standing && !(left && right);

        bool ReadInputs()
        {
            var pad=MenuGamepad.Current;
            if (vr || pad==null) gamepad=false;
            else if (PlayerPrefs.GetInt("DeadlyJenga.PreferredControlMode")==4) gamepad=true;
            else if (Keyboard.current?.anyKey.wasPressedThisFrame==true || Mouse.current?.delta.ReadValue().sqrMagnitude>4 || Mouse.current?.leftButton.wasPressedThisFrame==true || Mouse.current?.rightButton.wasPressedThisFrame==true) gamepad=false;
            else if (pad.leftStick.ReadValue().sqrMagnitude>.04f || pad.rightStick.ReadValue().sqrMagnitude>.04f ||
                pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame || pad.rightTrigger.wasPressedThisFrame ||
                pad.leftTrigger.wasPressedThisFrame || pad.leftStickButton.wasPressedThisFrame || pad.selectButton.wasPressedThisFrame) gamepad=true;
            left = right = false;
            if (vr && Session.Player is IXrControllerLayout layout)
            {
                left=layout.UsesController(true);
                right=layout.UsesController(false);
            }
            else if (vr) CandyDemoHud.Controllers(out left,out right);
            hands = vr && Session.Player.HasHandTracking;
            standing = Standing;
            dominantLeft = DominantLeft;
            ar = vr && PlayerPrefs.GetInt("SurvivorVR.Climb.UseArClimb", 0) != 0;
            assist = (Session.Player as IVrClimbTuning)?.GripVaultAssist == true;
            fist = Settings?.JumpGestureLabel == "Fist";
            physical = Settings?.TurnLabel == "PhysicalOnly";
            toggle = PlayerPrefs.GetInt("SurvivorVR.ClimbToggle",0) != 0;
            int flags = (left?1:0)|(right?2:0)|(hands?4:0)|(standing?8:0)|(dominantLeft?16:0)|
                (ar?32:0)|(assist?64:0)|(fist?128:0)|(physical?256:0)|(toggle?512:0)|(gamepad?1024:0);
            bool changed = flags != previousInputs;
            previousInputs = flags;
            return changed;
        }

        void ResetNavigation()
        {
            confirmationUntil=0; skipHeld=0; navArmed=false; pinchNavigation=false; pointedAtSkip=false;
            if (skipFill) skipFill.sizeDelta=new Vector2(0,3);
        }
        void UpdateNavigationLabel()
        {
            string select=left || right ? "trigger" : "high pinch";
            footerText.text=vr ? (inviting ? "Tap "+select+" to start" : index>0 ? "Tap "+select+" to go back" : "Movement tutorial") :
                inviting ? "Enter to start" : index>0 ? "Left arrow to go back" : "Movement tutorial";
            if(gamepad) footerText.text=inviting?"Tap View to start":index>0?"Tap View to go back":"Movement tutorial";
            if(combat && !inviting) footerText.text=index==0?"Combat practice":vr?"Tap stick to go back":gamepad?"Tap View to go back":"Left arrow to go back";
            if(confirmationUntil>0) footerText.text=inviting?"Begin Tutorial?":combat?"Restart practice?":"Go Back?";
            skipLabel.text=gamepad?"Hold View to skip":vr ? "Hold "+select+" to skip" : inviting ? "Backspace to skip" : "Hold Backspace to skip";
            if(vr && combat && !inviting) skipLabel.text=left || right?"Hold stick to exit":"Hold high pinch to exit";
        }
        bool RaisedForExit(bool handLeft)
        {
            var tips=Session.Player.gameObject.GetComponent<IFingerTips>();
            return tips!=null && tips.TryIndexTip(handLeft,out var tip) && Session.ActiveCamera.transform.InverseTransformPoint(tip).y>-.04f;
        }
        bool Navigate(Keyboard keyboard)
        {
            float pulse=Mathf.Clamp01(1-(Time.unscaledTime-actionPulse)/.38f);
            bool armed=confirmationUntil>Time.unscaledTime;
            actionChipImage.color=Color.Lerp(new Color(.09f,.3f,.34f,.97f),new Color(.10f,.64f,.57f,1),armed?.65f:pulse);
            actionChipImage.rectTransform.localScale=Vector3.one*(1+.08f*pulse);
            if(confirmationUntil>0 && Time.unscaledTime>=confirmationUntil)
            { confirmationUntil=0; UpdateNavigationLabel(); }
            bool wasHolding=skipHeld>0;
            bool back=false, accept=false;
            bool held;
            if (vr && combat && !inviting)
            {
                // Combat owns the fire trigger. Use a raised, off-hand pinch or controller menu button to exit.
                var pad=UnityEngine.InputSystem.InputSystem.GetDevice<UnityEngine.InputSystem.XR.XRController>(
                    MoveLeft?"LeftHand":"RightHand");
                held=(pad?.TryGetChildControl<UnityEngine.InputSystem.Controls.ButtonControl>("thumbstickClicked") ?? pad?.TryGetChildControl<UnityEngine.InputSystem.Controls.ButtonControl>("primary2DAxisClick"))?.isPressed==true ||
                    hands && !left && !right && Session.Player.SelectHeld && RaisedForExit(!dominantLeft);
                back=!held && navArmed && skipHeld>0;
            }
            else if (vr)
            {
                var player=Session.Player;
                if (player.SelectPressed)
                {
                    var tips=player.gameObject.GetComponent<IFingerTips>();
                    bool Raised(bool isLeft) => tips!=null && tips.TryIndexTip(isLeft,out var tip) &&
                        Session.ActiveCamera.transform.InverseTransformPoint(tip).y>-.04f;
                    pinchNavigation=hands && ((!left && Raised(true)) || (!right && Raised(false)));
                }
                if (!player.SelectHeld) pinchNavigation=false;
                held=((left || right) && vrNext.IsPressed()) || pinchNavigation;
                if(held && navArmed && skipHeld==0) pressingDevice=vrNext.activeControl?.device.deviceId ?? 0;
                if (inviting && held && navArmed && skipHeld==0)
                {
                    Ray ray;
                    bool aimed=MenuAim.TryActionPointer(Session.ActiveCamera,vrNext,out ray,out _);
                    if (!aimed && pinchNavigation)
                        aimed=MenuAim.TryHandPointer(Session.ActiveCamera,player,!left && (right || dominantLeft),out ray);
                    pointedAtSkip=aimed && MenuAim.TryPoint(ray,skipTrack.parent as RectTransform,2,out _,out _);
                }
                if (!held && navArmed && skipHeld>0 && inviting && pointedAtSkip) { Stop(true); return false; }
                if (!held && navArmed && skipHeld>0)
                {
                    accept=inviting;
                    back=!inviting;
                }
            }
            else if(gamepad)
            {
                held=MenuGamepad.Current?.selectButton.isPressed==true;
                accept=inviting && !held && navArmed && skipHeld>0;
                back=!inviting && !held && navArmed && skipHeld>0;
            }
            else
            {
                held=keyboard?.backspaceKey.isPressed==true;
                if (inviting && navArmed && keyboard?.backspaceKey.wasPressedThisFrame==true) { Stop(true); return false; }
                accept=inviting && navArmed && keyboard?.enterKey.wasPressedThisFrame==true;
                back=!inviting && keyboard?.leftArrowKey.wasPressedThisFrame==true;
            }
            float duration=inviting?.65f:1.1f;
            if (!held) { navArmed=true; skipHeld=0; }
            else if (navArmed)
            {
                // A short tap is a press; only a real hold starts the 1 s skip sweep.
                bool tapping=skipHeld<.15f;
                skipHeld+=Time.unscaledDeltaTime;
                if (tapping && skipHeld>=.15f) TutorialSound(CandyTutorialSounds.Cue.SkipHold);
            }
            float fill=Mathf.Clamp01(skipHeld/duration);
            skipFill.sizeDelta=new Vector2(111*fill,3);
            skipChipImage.color=Color.Lerp(new Color(.07f,.18f,.23f,.97f),new Color(.52f,.21f,.09f,1),fill);
            skipChipImage.rectTransform.localScale=Vector3.one*(1-.06f*fill);
            if(fill>0) skipLabel.text="Skipping "+Mathf.RoundToInt(fill*100)+"%";
            else if(wasHolding) UpdateNavigationLabel();
            if (skipHeld>=duration) { if(vr) MenuAim.PulsePress(pressingDevice); Stop(true); return false; }
            if ((accept || back && index>0) && confirmed==0)
            {
                actionPulse=Time.unscaledTime;
                if(vr) MenuAim.PulsePress(pressingDevice);
                if(confirmationUntil==0) { confirmationUntil=Time.unscaledTime+4; UpdateNavigationLabel(); }
                else if(accept) { inviting=false; TutorialSound(CandyTutorialSounds.Cue.Start); if(combat) StartCombat(); else Show(0); }
                else if (!combat) Show(index == (int)Motion.Settings && vr && !ar ? (int)Motion.Climb : index - 1);
                else { ReleasePractice(); OfferCombat(); }
            }
            return true;
        }

        static RawImage Picture(Transform parent,string name,Vector2 size)
        {
            var image = new GameObject(name,typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(parent,false);
            image.rectTransform.sizeDelta = size;
            image.raycastTarget = false;
            return image;
        }

        void BuildInput(RectTransform controls)
        {
            Texture2D Art(string name) => Resources.Load<Texture2D>("MarinaControlArt/"+name);
            mouse=Art("Mouse"); questLeft=Art("Quest-left"); questRight=Art("Quest-right");
            clips[0]=Art("Jump"); clips[1]=Art("Vault"); clips[2]=Art("Climb");
            clip=Picture(stage,"Player and training crate",new Vector2(208,208));
            pictureImage=Picture(controls,"Input device",new Vector2(154,154)); picture=pictureImage.rectTransform;
            highlight=Box(picture,new Vector2(17,17),Vector2.zero,CandyHudVisuals.Mint,true);
            keyboardArt=Art("Keyboard"); padArt=Art("XboxPad");
            cap=Picture(picture,"Moving control surface",Vector2.one);
            cap.transform.SetAsFirstSibling();
            hand=Box(controls,new Vector2(63,60),new Vector2(0,-8),CandyHudVisuals.Peach,true);
            for(int i=0;i<5;i++) for(int j=0;j<2;j++)
                bones[i,j]=Box(hand,new Vector2(12,27),Vector2.zero,CandyHudVisuals.Peach,true);
            caption=Label(controls,"",new Vector2(265,45),new Vector2(0,-94),32,TextAnchor.MiddleCenter);
        }
        void ConfigureInput(Motion m)
        {
            bool obstacle=m!=Motion.Walk;
            if (!vr) cue=obstacle?Cue.Key:Cue.Keys;
            else if (m==Motion.Climb && ar) cue=left || right ? Cue.Grip : Cue.None;
            else if (obstacle) cue=Gesture?Cue.Gesture:left || right?Cue.Face:Cue.None;
            else cue=left || right?Cue.Stick:Cue.None;
            illustratedLeft=obstacle?JumpLeft:MoveLeft;
            bool controller=cue==Cue.Grip || cue==Cue.Stick || cue==Cue.Face;
            bool keyArt=!vr && !gamepad;
            picture.gameObject.SetActive(controller || !vr);
            pictureImage.texture=gamepad?padArt:keyArt?keyboardArt:illustratedLeft?questLeft:questRight;
            highlight.gameObject.SetActive(controller || !vr);
            hand.gameObject.SetActive(cue==Cue.Gesture);
            bool dualLook=!obstacle && vr && left && right && !physical;
            bool hybridHand=!obstacle && vr && hands && Single;
            bool pair=obstacle || !vr || dualLook || hybridHand;
            bool controlsOnLeft=!obstacle && (!vr || MoveLeft);
            float controlX=pair ? (controlsOnLeft ? -65 : 65) : 0;
            controls.anchoredPosition=new Vector2(controlX,31);
            stage.anchoredPosition=new Vector2(-controlX,31);
            titleText.rectTransform.anchoredPosition=new Vector2(-controlX,-15);
            look.gameObject.SetActive(!obstacle && (!vr || dualLook));
            look.texture=gamepad?padArt:vr ? (dominantLeft?questLeft:questRight) : mouse;
            lookDot.gameObject.SetActive(dualLook || gamepad && !obstacle);
            lookCap.gameObject.SetActive(dualLook || gamepad && !obstacle);
            hand.SetParent(hybridHand?stage:controls,false);
            hand.localScale=new Vector3((hybridHand?MoveLeft:!JumpLeft)?1:-1,1,1);
            hand.gameObject.SetActive(cue==Cue.Gesture || hybridHand);
            titleText.text=obstacle?Titles[(int)m]:dualLook || !vr?"Look":"";
            string button=gamepad?"A":cue==Cue.Face?(JumpLeft?"X":"A"):cue==Cue.Gesture?(fist?"fist":"pinch"):"Space";
            caption.text=cue==Cue.None?"Connect controller":!obstacle?"Move":cue==Cue.Grip?"Grip + pull":
                m==Motion.Vault?button+" twice":m==Motion.Climb && !toggle?"Hold "+button:button;
            if(m==Motion.Walk && sprintCue)
            {
                caption.text=vr || gamepad?"Click stick":"Left Shift";
                titleText.text="Sprint";
                look.gameObject.SetActive(false);
                hand.gameObject.SetActive(false);
                controls.anchoredPosition=new Vector2(65,31);
                titleText.rectTransform.anchoredPosition=new Vector2(-65,12);
            }
            // Select a single atlas cell before enabling the graphic, including the transition frame.
            if(obstacle)
            {
                clip.uvRect=new Rect(0,.875f,.125f,.125f);
                clip.texture=clips[(int)m-(int)Motion.Jump];
            }
            clip.gameObject.SetActive(obstacle);
            AnimateInput(m,Mathf.Max(0,Time.unscaledTime-shownAt));
        }
        void AnimateInput(Motion m,float age)
        {
            bool obstacle=m>=Motion.Jump && m<=Motion.Climb;
            float phase=Mathf.Repeat(age/1.6f,1);
            if(obstacle)
            {
                int count=Frames[(int)m-(int)Motion.Jump];
                int tick=(int)(age/.075f)%(count+7), frame=Mathf.Min(tick,count-1);
                clip.uvRect=new Rect(frame%8*.125f,(7-frame/8)*.125f,.125f,.125f);
                phase=(float)tick/(count+7);

            }
            else
            {
                float sway=Mathf.Sin(age*3);
                look.rectTransform.localRotation=Quaternion.Euler(0,0,vr?0:sway*9);
                lookDot.anchoredPosition=new Vector2((dominantLeft?-1:1)*.063f*146+sway*5,.302f*146);
            }
            bool pressed=m==Motion.Vault && cue!=Cue.Grip ? (phase>.2f && phase<.31f || phase>.43f && phase<.58f):
                m==Motion.Climb && !toggle || cue==Cue.Grip ? phase>.17f && phase<.81f : phase>.22f && phase<.46f;
            float wave=Mathf.Sin(age*4.5f);
            picture.anchoredPosition=new Vector2(0,14+(cue==Cue.Grip?Mathf.Cos(phase*2*Mathf.PI)*24:0));
            if (picture.gameObject.activeSelf)
            {
                bool stick=!obstacle && (vr || gamepad);
                Vector2 point, extent;
                if (gamepad)
                { point=obstacle?new Vector2(193,111):new Vector2(68,95); extent=Vector2.one*(obstacle?16:32); }
                else if (!vr)
                {
                    int key=(int)(age*3)%4;
                    point=obstacle?new Vector2(117,158):KeyboardCenters[key];
                    extent=obstacle?new Vector2(96,13):new Vector2(13,13);
                    if(!obstacle) pressed=Mathf.Repeat(age*3,1)<.65f;
                }
                else
                {
                    point=cue==Cue.Grip?new Vector2(109,137):cue==Cue.Face?new Vector2(125,79):new Vector2(145,51);
                    if(illustratedLeft)point.x=256-point.x;
                    extent=Vector2.one*(stick?25:15);
                }
                bool clickStick=sprintCue && !obstacle && stick;
                bool sprintKey=sprintCue && !obstacle && !vr && !gamepad;
                if(sprintKey) { point=new Vector2(22,140); extent=new Vector2(27,13); }
                if(clickStick || sprintKey) pressed=phase>.27f && phase<.63f;
                var drift=clickStick ? (pressed?Vector2.down*3:Vector2.zero) : stick?new Vector2(Mathf.Sin(age*3.1f)*2,wave*4):Vector2.down*(pressed?2:0);
                MoveCap(pictureImage,cap,highlight,point,extent,drift,clickStick && pressed?.70f:stick || !pressed?1:.86f,stick && !clickStick || pressed);
            }
            if(lookCap.gameObject.activeInHierarchy)
            {
                var point=gamepad?new Vector2(153,137):new Vector2(dominantLeft?111:145,51);
                MoveCap(look,lookCap,lookDot,point,Vector2.one*(gamepad?32:25),new Vector2(wave*4,Mathf.Cos(age*3)*1.5f),1,true);
            }
            if(hand.gameObject.activeSelf) AnimateFingers(obstacle && pressed);
        }

        static readonly Vector2[] KeyboardCenters={new(56,105),new(45,123),new(60,123),new(76,123)};
        // Move the illustrated key, stick or button itself. Its light rides on that same surface.
        static void MoveCap(RawImage device,RawImage surface,RectTransform light,Vector2 pixel,Vector2 size,Vector2 offset,float scale,bool lit)
        {
            Vector2 uv=new Vector2(pixel.x/256,1-pixel.y/256);
            Vector2 span=size/256;
            surface.texture=device.texture;
            surface.uvRect=new Rect(uv-span*.5f,span);
            var frame=device.rectTransform.sizeDelta;
            var pos=Vector2.Scale(uv-Vector2.one*.5f,frame)+offset;
            surface.rectTransform.sizeDelta=Vector2.Scale(span,frame)*scale;
            surface.rectTransform.anchoredPosition=pos;
            light.anchoredPosition=pos;
            light.sizeDelta=surface.rectTransform.sizeDelta*.68f;
            light.GetComponent<Image>().color=new Color(.15f,1,.86f,lit?.52f:.13f);
        }
        void AnimateFingers(bool close)
        {
            float blend=Mathf.MoveTowards(fingerBlend,close?1:0,Time.unscaledDeltaTime*7);
            fingerBlend=blend;
            const int pinch=1;
            bool curl=cue==Cue.Gesture && fist && !combat;
            for(int i=0;i<5;i++)
            {
                var root=i==0?new Vector2(-27,0):new Vector2(-25+(i-1)*16,23);
                var mid=root+(i==0?new Vector2(-15,13):new Vector2(i-2,24-Mathf.Abs(i-2)*3));
                var end=mid+(i==0?new Vector2(-5,18):new Vector2(i-2,19));
                var contact=new Vector2(-27,38);
                if(i==0 || i==pinch || curl)
                {
                    end=Vector2.Lerp(end,curl?root+new Vector2(-2,4):contact,blend);
                    mid+=new Vector2(i==0?15:-6,-4)*blend;
                }
                Segment(bones[i,0],root,mid); Segment(bones[i,1],mid,end);
            }
        }
        float fingerBlend;
        static void Segment(RectTransform bone,Vector2 a,Vector2 b)
        {
            bone.anchoredPosition=(a+b)*.5f;
            bone.sizeDelta=new Vector2(12,(b-a).magnitude+6);
            bone.localEulerAngles=new Vector3(0,0,Mathf.Atan2(b.y-a.y,b.x-a.x)*Mathf.Rad2Deg-90);
        }
    }
}
