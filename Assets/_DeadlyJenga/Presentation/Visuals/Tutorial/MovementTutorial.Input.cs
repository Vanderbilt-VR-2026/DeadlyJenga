using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class MovementTutorial
    {
        enum Cue { None, Keys, Key, Stick, Face, Grip, Gesture }
        Cue cue;
        bool left, right, hands, standing, dominantLeft, ar, assist, fist, physical, toggle;
        bool illustratedLeft, navArmed, pinchNavigation, pointedAtSkip;
        int previousInputs = -1;
        Transform course;
        RectTransform picture, highlight, hand;
        RawImage pictureImage, clip;
        Text caption;
        readonly RectTransform[] keys = new RectTransform[4];
        readonly Text[] letters = new Text[4];
        readonly RectTransform[,] bones = new RectTransform[5,2];
        readonly Texture2D[] clips = new Texture2D[3];
        Texture2D mouse, questLeft, questRight;
        static readonly int[] Frames = {28,33,54};
        static readonly Vector2[] KeyPositions = {new(0,46),new(-48,-2),new(0,-2),new(48,-2)};
        bool Single => left != right;
        bool MoveLeft => Single ? left : !dominantLeft;
        bool JumpLeft => Single ? left : dominantLeft;
        bool Gesture => hands && standing && !(left && right);

        bool ReadInputs()
        {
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
            ar = (Session.Player as IVrClimbModeSettings)?.UseArClimb == true;
            assist = (Session.Player as IVrClimbTuning)?.GripVaultAssist == true;
            fist = Settings?.JumpGestureLabel == "Fist";
            physical = Settings?.TurnLabel == "PhysicalOnly";
            toggle = PlayerPrefs.GetInt("SurvivorVR.ClimbToggle",0) != 0;
            int flags = (left?1:0)|(right?2:0)|(hands?4:0)|(standing?8:0)|(dominantLeft?16:0)|
                (ar?32:0)|(assist?64:0)|(fist?128:0)|(physical?256:0)|(toggle?512:0);
            bool changed = flags != previousInputs;
            previousInputs = flags;
            return changed;
        }

        void ResetNavigation()
        {
            skipHeld=0; navArmed=false; pinchNavigation=false; pointedAtSkip=false;
            if (skipFill) skipFill.sizeDelta=new Vector2(0,3);
        }
        void UpdateNavigationLabel()
        {
            string select=left || right ? "trigger" : "high pinch";
            footerText.text=vr ? (inviting ? "Tap "+select+" to start" : index>0 ? "Tap "+select+" to go back" : "Movement tutorial") :
                inviting ? "Enter to start" : index>0 ? "Left arrow to go back" : "Movement tutorial";
            skipLabel.text=vr ? "Hold "+select+" to skip" : inviting ? "Backspace to skip" : "Hold Backspace to skip";
        }
        bool Navigate(Keyboard keyboard)
        {
            bool back=false, accept=false;
            bool held;
            if (vr)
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
            else
            {
                held=keyboard?.backspaceKey.isPressed==true;
                if (inviting && navArmed && keyboard?.backspaceKey.wasPressedThisFrame==true) { Stop(true); return false; }
                accept=inviting && navArmed && keyboard?.enterKey.wasPressedThisFrame==true;
                back=!inviting && keyboard?.leftArrowKey.wasPressedThisFrame==true;
            }
            float duration=inviting?.65f:1.1f;
            if (!held) { navArmed=true; skipHeld=0; }
            else if (navArmed) skipHeld+=Time.unscaledDeltaTime;
            skipFill.sizeDelta=new Vector2(111*Mathf.Clamp01(skipHeld/duration),3);
            if (skipHeld>=duration) { Stop(true); return false; }
            if (accept) { inviting=false; Show(0); }
            else if (back && index>0) Show(index-1);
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
            for(int i=0;i<keys.Length;i++)
            {
                keys[i]=Box(controls,new Vector2(44,42),KeyPositions[i],CandyHudVisuals.Panel,true);
                letters[i]=Label(keys[i],"",new Vector2(150,40),Vector2.zero,20,TextAnchor.MiddleCenter);
                letters[i].color=Color.white;
            }
            hand=Box(controls,new Vector2(63,60),new Vector2(0,-8),CandyHudVisuals.Peach,true);
            for(int i=0;i<5;i++) for(int j=0;j<2;j++)
                bones[i,j]=Box(hand,new Vector2(12,27),Vector2.zero,CandyHudVisuals.Peach,true);
            caption=Label(controls,"",new Vector2(265,45),new Vector2(0,-94),32,TextAnchor.MiddleCenter);
        }
        void ConfigureInput(Motion m)
        {
            bool obstacle=m!=Motion.Walk;
            if (!vr) cue=obstacle?Cue.Key:Cue.Keys;
            else if ((m==Motion.Climb || m==Motion.Vault) && ar) cue=left || right ? Cue.Grip : Cue.None;
            else if (obstacle) cue=Gesture?Cue.Gesture:left || right?Cue.Face:Cue.None;
            else cue=left || right?Cue.Stick:Cue.None;
            illustratedLeft=obstacle?JumpLeft:MoveLeft;
            bool controller=cue==Cue.Grip || cue==Cue.Stick || cue==Cue.Face;
            picture.gameObject.SetActive(controller);
            pictureImage.texture=illustratedLeft?questLeft:questRight;
            highlight.gameObject.SetActive(controller);
            hand.gameObject.SetActive(cue==Cue.Gesture);
            for(int i=0;i<4;i++)
            {
                keys[i].gameObject.SetActive(cue==Cue.Keys || cue==Cue.Key && i==0);
                keys[i].sizeDelta=new Vector2(cue==Cue.Key?158:44,42);
                letters[i].text=cue==Cue.Keys?"WASD"[i].ToString():"SPACE";
            }
            bool dualLook=!obstacle && vr && left && right && !physical;
            bool hybridHand=!obstacle && vr && hands && Single;
            bool pair=obstacle || !vr || dualLook || hybridHand;
            bool controlsOnLeft=!obstacle && (!vr || MoveLeft);
            float controlX=pair ? (controlsOnLeft ? -65 : 65) : 0;
            controls.anchoredPosition=new Vector2(controlX,31);
            stage.anchoredPosition=new Vector2(-controlX,31);
            titleText.rectTransform.anchoredPosition=new Vector2(-controlX,-15);
            look.gameObject.SetActive(!obstacle && (!vr || dualLook));
            look.texture=vr ? (dominantLeft?questLeft:questRight) : mouse;
            lookDot.gameObject.SetActive(dualLook);
            hand.SetParent(hybridHand?stage:controls,false);
            hand.localScale=new Vector3((hybridHand?MoveLeft:!JumpLeft)?1:-1,1,1);
            hand.gameObject.SetActive(cue==Cue.Gesture || hybridHand);
            titleText.text=obstacle?Titles[(int)m]:dualLook || !vr?"Look":"";
            string button=cue==Cue.Face?(JumpLeft?"X":"A"):cue==Cue.Gesture?(fist?"fist":"pinch"):"Space";
            caption.text=cue==Cue.None?"Connect controller":!obstacle?"Move":cue==Cue.Grip?"Grip + pull":
                m==Motion.Vault?button+" twice":m==Motion.Climb && !toggle?"Hold "+button:button;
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
            if(cue==Cue.Keys || cue==Cue.Key)
                for(int i=0;i<(cue==Cue.Keys?4:1);i++)
                {
                    bool down=cue==Cue.Keys ? (int)(age*3)%4==i && Mathf.Repeat(age*3,1)<.68f : pressed;
                    keys[i].anchoredPosition=(cue==Cue.Key?new Vector2(0,18):KeyPositions[i])+Vector2.down*(down?5:0);
                    keys[i].GetComponent<Image>().color=down?CandyHudVisuals.Mint:CandyHudVisuals.Panel;
                    letters[i].color=down?CandyHudVisuals.Ink:Color.white;
                }
            float wave=Mathf.Sin(age*3);
            picture.anchoredPosition=new Vector2(0,14+(cue==Cue.Grip?Mathf.Cos(phase*2*Mathf.PI)*24:0));
            // Pixel centers in the authored 256px Touch Plus front views.
            float mirror=illustratedLeft?-1:1;
            Vector2 point=cue==Cue.Grip?new(-.075f,-.035f):cue==Cue.Face?(new(-.016f,.19f)):new(.063f,.302f);
            highlight.anchoredPosition=new Vector2(point.x*mirror,point.y)*154;
            if(cue==Cue.Stick)
                highlight.anchoredPosition+=Vector2.up*wave*5;
            highlight.GetComponent<Image>().color=new Color(.15f,.95f,1,pressed?.95f:.32f);
            if(hand.gameObject.activeSelf) AnimateFingers(pressed);
        }

        void AnimateFingers(bool close)
        {
            float blend=Mathf.MoveTowards(fingerBlend,close?1:0,Time.unscaledDeltaTime*7);
            fingerBlend=blend;
            const int pinch=1;
            bool curl=cue==Cue.Gesture && fist;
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
