using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class MovementTutorial
    {
        enum Cue { None, Keys, Mouse, Key, Stick, GripStick, Face, Grip, Gesture, Head, Course, MenuGesture }
        Cue cue;
        bool left, right, hands, standing, dominantLeft, ar, assist, fist, physical, toggle;
        bool illustratedLeft, navArmed, pinchNavigation;
        int previousInputs = -1;
        Transform course;
        RectTransform picture, highlight, extraGrip, hand;
        RawImage pictureImage, clip;
        Text caption, courseIndicator;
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
        bool SprintAvailable => dominantLeft ? right : left;

        bool ReadInputs()
        {
            left = right = false;
            if (vr) CandyDemoHud.Controllers(out left,out right);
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

        string Describe(Card card)
        {
            var m = card.motion;
            if (!vr) return m == Motion.Climb && toggle ? "At the purple wall, tap Space to latch. Tap again to drop." : card.desktopBody;
            string side = MoveLeft ? "left" : "right";
            string jump = Gesture ? (fist ? "close your tracked hand into a fist" : "touch thumb to index finger") :
                "press " + (JumpLeft ? "X" : "A");
            switch (m)
            {
                case Motion.Style: return "Tablet → Movement Settings. Choose physical turning for standing play, or stick turning to stay facing forward.";
                case Motion.Walk: return left || right ? "Push the " + side + " stick in the direction you want to walk." : "Connect a controller to walk with its stick.";
                case Motion.Turn: return physical || !(left || right) ? "Turn your head to look. Turn your body to face another direction." :
                    Single ? "Hold the side grip and move your stick sideways to turn. Release grip to walk again." :
                    "Move the " + (dominantLeft?"left":"right") + " stick sideways to turn. You can also look around physically.";
                case Motion.Sprint: return SprintAvailable ? "While walking, click the " + side + " stick to toggle sprint." : "Sprint uses the movement-hand stick click. Connect the " + (dominantLeft?"right":"left") + " controller.";
                case Motion.Vault: case Motion.Climb:
                    if (ar) return !(left || right) ? "AR Climb needs a controller grip. For gesture climbing choose Simple Jump in Tablet → Movement Settings." :
                        m == Motion.Vault ? "Grip the ledge and pull your hand down. " + (assist ? "Release near the top for vault assist." : "Vault assist is off. Pull yourself over the lip.") :
                        "Reach to the wall, squeeze the SIDE grip, then pull your hand down. Release, reach higher and repeat.";
                    goto case Motion.Jump;
                case Motion.Jump:
                    if (!Gesture && !left && !right) return "Connect a controller, or select standing play and track a hand for gesture jumping.";
                    if (m == Motion.Vault) return "Face the green crate: " + jump + " to jump. Release and repeat in midair to vault.";
                    if (m == Motion.Climb) return "At the purple wall, " + jump + (toggle ? " to latch. Repeat to drop." : " and hold to climb. Release to drop.");
                    return "At the red crate, " + jump + " to jump. Release before repeating.";
                case Motion.Tablet: return (left ? "Press Y" : right ? "Hold grip and press B" : "Touch thumb to middle finger") +
                    " to open the tablet. In Movement Settings choose Simple Jump for one-input climbing or AR Climb for physical grip-and-pull.";
                default: return card.vrBody;
            }
        }

        bool Navigate(Keyboard keyboard)
        {
            bool next = false, back = false, skip = false;
            if (!vr && keyboard != null)
            {
                next = keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame;
                back = keyboard.leftArrowKey.wasPressedThisFrame;
                skip = keyboard.backspaceKey.wasPressedThisFrame;
            }
            if (vr)
            {
                // Raising the pinching hand to eye level distinguishes navigation from practicing a jump.
                var player = Session.Player;
                if (player.SelectPressed)
                {
                    var tips = player.gameObject.GetComponent<IFingerTips>();
                    var view = Session.ActiveCamera.transform;
                    bool Raised(bool isLeft) => tips != null && tips.TryIndexTip(isLeft,out var tip) &&
                        view.InverseTransformPoint(tip).y > -.04f;
                    pinchNavigation = hands && ((!left && Raised(true)) || (!right && Raised(false)));
                }
                if (!player.SelectHeld) pinchNavigation = false;
                bool held = ((left || right) && vrNext.IsPressed()) || pinchNavigation;
                if (held && navArmed) { skipHeld += Time.unscaledDeltaTime; skip = skipHeld >= 1.5f; }
                if (!held)
                {
                    next = skipHeld > 0 && skipHeld < .6f;
                    back = skipHeld >= .6f;
                    navArmed = true;
                    skipHeld = 0;
                }
            }
            if (skip || (next && index+1 == order.Length)) { Stop(true); return false; }
            if (next) Show(index+1);
            if (back && index>0) Show(index-1);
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
            extraGrip=Box(picture,new Vector2(12,20),Vector2.zero,CandyHudVisuals.Mint,true);
            for(int i=0;i<keys.Length;i++)
            {
                keys[i]=Box(controls,new Vector2(44,42),KeyPositions[i],CandyHudVisuals.Panel,true);
                letters[i]=Label(keys[i],"",new Vector2(150,40),Vector2.zero,20,TextAnchor.MiddleCenter);
                letters[i].color=Color.white;
            }
            hand=Box(controls,new Vector2(63,60),new Vector2(0,-8),CandyHudVisuals.Peach,true);
            for(int i=0;i<5;i++) for(int j=0;j<2;j++)
                bones[i,j]=Box(hand,new Vector2(12,27),Vector2.zero,CandyHudVisuals.Peach,true);
            caption=Label(controls,"",new Vector2(325,52),new Vector2(0,-83),18,TextAnchor.MiddleCenter);
            courseIndicator=Label(controls,"",new Vector2(240,95),Vector2.zero,40,TextAnchor.MiddleCenter);
        }
        void ConfigureInput(Card card)
        {
            var m=card.motion;
            bool obstacle=m>=Motion.Jump && m<=Motion.Climb;
            if (index==order.Length-1) cue=Cue.Course;
            else if (!vr) cue=m==Motion.Walk?Cue.Keys:m==Motion.Turn?Cue.Mouse:string.IsNullOrEmpty(card.desktopKey)?Cue.None:Cue.Key;
            else if ((m==Motion.Climb || m==Motion.Vault) && ar) cue=left || right ? Cue.Grip : Cue.None;
            else if (obstacle) cue=Gesture?Cue.Gesture:left || right?Cue.Face:Cue.None;
            else if (m==Motion.Walk && (left || right) || m==Motion.Sprint && SprintAvailable) cue=Cue.Stick;
            else if (m==Motion.Turn) cue=physical || !(left || right)?Cue.Head:Single?Cue.GripStick:Cue.Stick;
            else if (m==Motion.Tablet) cue=left || right?Cue.Face:Cue.MenuGesture;
            else cue=Cue.None;
            illustratedLeft=m==Motion.Tablet?left:m==Motion.Turn?JumpLeft:m==Motion.Walk||m==Motion.Sprint?MoveLeft:JumpLeft;
            bool controller=cue==Cue.Grip || cue==Cue.GripStick || cue==Cue.Stick || cue==Cue.Face;
            picture.gameObject.SetActive(controller || cue==Cue.Mouse || cue==Cue.Head);
            pictureImage.texture=controller?(illustratedLeft?questLeft:questRight):cue==Cue.Mouse?mouse:CandyHudVisuals.Icon(CandyHudIcon.Look);
            highlight.gameObject.SetActive(controller);
            extraGrip.gameObject.SetActive(cue==Cue.GripStick || (m==Motion.Tablet && !left && right));
            hand.gameObject.SetActive(cue==Cue.Gesture || cue==Cue.MenuGesture);
            for(int i=0;i<4;i++)
            {
                keys[i].gameObject.SetActive(cue==Cue.Keys || cue==Cue.Key && i==0);
                keys[i].sizeDelta=new Vector2(cue==Cue.Key?158:44,42);
                letters[i].text=cue==Cue.Keys?"WASD"[i].ToString():m==Motion.Tablet?"ESC":m==Motion.Sprint?"LEFT SHIFT":"SPACE";
            }
            caption.text=controller?(illustratedLeft?"LEFT    ·    ":"RIGHT    ·    ")+(cue==Cue.Grip?"SIDE GRIP":cue==Cue.GripStick?"GRIP + STICK":cue==Cue.Stick?(m==Motion.Sprint?"CLICK STICK":"THUMBSTICK"):m==Motion.Tablet?(left?"Y":"GRIP + B"):(JumpLeft?"X":"A")):
                cue==Cue.MenuGesture?"THUMB + MIDDLE":cue==Cue.Gesture?(fist?"CLOSE FIST":"INDEX PINCH"):cue==Cue.Course?"RED JUMP CRATE":cue==Cue.Key && m==Motion.Climb?(toggle?"TAP":"HOLD"):"";
            courseIndicator.gameObject.SetActive(cue==Cue.Course);
            clip.gameObject.SetActive(obstacle);
            if(obstacle) clip.texture=clips[(int)m-(int)Motion.Jump];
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
                mover.gameObject.SetActive(false); wall.gameObject.SetActive(false); ledge.gameObject.SetActive(false);
                stage.GetChild(0).gameObject.SetActive(false);
            }
            else { mover.gameObject.SetActive(true); stage.GetChild(0).gameObject.SetActive(true); }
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
            picture.anchoredPosition=new Vector2(cue==Cue.Mouse?wave*25:0,14+(cue==Cue.Grip?Mathf.Cos(phase*2*Mathf.PI)*24:0));
            picture.localRotation=Quaternion.Euler(0,0,cue==Cue.Head?wave*20:cue==Cue.Mouse?wave*8:0);
            // Pixel centers in the authored 256px Touch Plus front views.
            float mirror=illustratedLeft?-1:1;
            Vector2 point=cue==Cue.Grip?new(-.075f,-.035f):cue==Cue.Face?(m==Motion.Tablet?new(-.09f,.27f):new(-.016f,.19f)):new(.063f,.302f);
            highlight.anchoredPosition=new Vector2(point.x*mirror,point.y)*154;
            if(cue==Cue.Stick || cue==Cue.GripStick)
                highlight.anchoredPosition+=m==Motion.Turn?Vector2.right*wave*5:m==Motion.Walk?Vector2.up*wave*5:Vector2.zero;
            highlight.GetComponent<Image>().color=new Color(.15f,.95f,1,pressed?.95f:.32f);
            extraGrip.anchoredPosition=new Vector2(-.075f*mirror,-.035f)*154;
            if(hand.gameObject.activeSelf) AnimateFingers(pressed);
            if(cue==Cue.Course && course && Session.ActiveCamera)
            {
                var view=Session.ActiveCamera.transform;
                var direction=Vector3.ProjectOnPlane(course.position-view.position,Vector3.up);
                float bearing=Vector3.SignedAngle(Vector3.ProjectOnPlane(view.forward,Vector3.up),direction,Vector3.up);
                courseIndicator.text=Mathf.Abs(bearing)>140?"Turn around":bearing>25?"Turn right":bearing< -25?"Turn left":"Ahead";
            }
        }

        void AnimateFingers(bool close)
        {
            float blend=Mathf.MoveTowards(fingerBlend,close?1:0,Time.unscaledDeltaTime*7);
            fingerBlend=blend;
            int pinch=cue==Cue.MenuGesture?2:1;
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
