using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using DeadlyJenga.Core;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.Presentation;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class MovementTutorial
    {
        System.IDisposable traversal;
        IPlayableCharacter lessonPlayer;
        ILobbyCombatPractice practice;
        BoxCollider practiceTarget;
        bool combat, gripping, fullLap, practiceGripDrain;
        int lastHits;
        int edges;
        float previousAngle, arc, outsideSince, stageSince;
        Texture2D orbitArt, dismountArt, carouselArt, batArt;
        RawImage weaponPreview;
        float previewStart;
        bool showDismount;
        int orbitFrame;
        RectTransform burnoutGripBar, burnoutGripFill;
        const int SelectBatStep = 3, SelectGunStep = 4, PracticeCompleteStep = 5;
        const string SlotTip = "In PvP, carry one melee weapon and one gun. Pick up different weapons on each map.";
        const string OrbitTitle = "1 / Circle the crate 360°";
        const string BurnoutTitle = "2 / Hold until grip runs out";

        void BuildBurnoutGripBar()
        {
            burnoutGripBar = Box(stage,new Vector2(178,16),new Vector2(0,-87),new Color(.06f,.11f,.19f,.96f),true);
            burnoutGripFill = Box(burnoutGripBar,new Vector2(168,8),new Vector2(-84,0),Amber,true);
            burnoutGripFill.pivot = new Vector2(0,.5f);
            burnoutGripBar.gameObject.SetActive(false);
        }
        void ResetLap() { gripping=fullLap=false; arc=0; edges=0; }
        void AnimateOrbit(IMovementState motor)
        {
            float age = Time.unscaledTime - shownAt;
            AnimateInput(Motion.Climb,fullLap ? .8f : age);
            clip.texture = showDismount ? (dismountArt ??= Resources.Load<Texture2D>("MarinaControlArt/Dismount")) :
                (orbitArt ??= Resources.Load<Texture2D>("MarinaControlArt/CornerOrbit"));
            // The atlas shows movement around the corners. Once the lap counts, hold the same pose.
            if (!fullLap) orbitFrame = (int)(age*16)%64;
            clip.uvRect = new Rect(orbitFrame%8*.125f,(7-orbitFrame/8)*.125f,.125f,.125f);
            titleText.text = fullLap ? BurnoutTitle : practiceGripDrain ? OrbitTitle : "Circle the crate 360°";
            titleText.rectTransform.sizeDelta = new Vector2(268,24);
            titleText.rectTransform.anchoredPosition = new Vector2(0,-16);
            caption.enabled = false;
            clip.rectTransform.localScale = Vector3.one * .9f;

            burnoutGripBar.gameObject.SetActive(fullLap);
            if (fullLap)
                burnoutGripFill.sizeDelta = new Vector2(168*Mathf.Clamp01(motor.Stamina),8);
        }
        bool CheckLap(IMovementState motor,Vector3 feet)
        {
            var crate=crates[2];
            var local=crate.InverseTransformPoint(feet);
            float x=Mathf.Abs(local.x), z=Mathf.Abs(local.z);
            bool dismount = !motor.Climbing && local.y>=.49f && x<=.61f && z<=.61f;
            if(dismount!=showDismount) { showDismount=dismount; shownAt=Time.unscaledTime; }
            bool alongside=local.y<.51f && local.y>-.72f && x<.5f+.95f/crate.lossyScale.x &&
                z<.5f+.95f/crate.lossyScale.z && Mathf.Max(x,z)>.43f;
            if(!motor.Climbing || !alongside)
            {
                bool exhausted=gripping && fullLap && motor.Stamina<=0;
                ResetLap();
                bodyText.text=local.y>=.49f?"Hop off, face the side, and grip":"Grab the side of the purple crate";
                routeReadout.text="KEEP ONE HAND ON THE CRATE";
                return exhausted;
            }
            float angle=Mathf.Atan2(local.z,local.x)*Mathf.Rad2Deg;
            if(gripping)
            {
                float delta=Mathf.DeltaAngle(previousAngle,angle);
                if(Mathf.Abs(delta)>55) ResetLap();
                else arc+=delta;
            }
            previousAngle=angle; gripping=true;
            int side=x>z?(local.x>0?0:2):(local.z>0?1:3);
            edges|=1<<side;
            if (!fullLap && edges == 15 && Mathf.Abs(arc) >= 359)
            {
                if (!practiceGripDrain) return true;
                fullLap = true;
                Reward(false);
                TutorialSound(CandyTutorialSounds.Cue.StepComplete);
            }
            int sides = (edges & 1) + ((edges >> 1) & 1) + ((edges >> 2) & 1) + ((edges >> 3) & 1);
            bodyText.text = fullLap ? "Stop moving. Hold until you drop." : "Stay gripped around all four corners.";
            routeReadout.text = fullLap ? $"LAP COMPLETE  •  GRIP {Mathf.CeilToInt(motor.Stamina*100)}%" :
                $"{sides}/4 SIDES  •  {Mathf.Min(99,(int)(Mathf.Abs(arc)/3.6f))}% OF LAP";
            return fullLap && motor.Stamina<=0;
        }
        void Reward(bool genericSound = true)
        {
            var engine=CandyAudioEngine.Instance;
            if(genericSound && engine && engine.Listener)
                engine.Play(CandySound.UiClick,engine.Listener.position,.8f,GetInstanceID(),1.12f+.06f*index,true);
            if(vr && (left || right))
                CandyFeedback.Hand(Single?left:dominantLeft,.40f,.059f);
        }
        void ReleasePractice()
        {
            traversal?.Dispose(); traversal=null; lessonPlayer=null;
            practice?.End(); practice=null;
            if(practiceTarget) Destroy(practiceTarget.gameObject); practiceTarget=null; combat=false; outsideSince=0;
            HideArrows(); ResetLap();
        }
        void OfferCombat()
        {
            PlayerPrefs.SetInt(SeenKey+(vr?"VR":"Desktop"),1); PlayerPrefs.Save();
            check.gameObject.SetActive(false);
            foreach(var piece in confetti) piece.gameObject.SetActive(false);
            combat=true; inviting=true; index=0; confirmed=0;
            ResetNavigation(); HideArrows(); RefreshPanel();
        }
        void StartCombat()
        {
            var proxy=new GameObject("Local purple target") { layer=2 };
            proxy.transform.SetParent(crates[2],false);
            practiceTarget=proxy.AddComponent<BoxCollider>();
            practiceTarget.isTrigger=true; practiceTarget.excludeLayers=~0;
            Physics.SyncTransforms();
            if(!GetComponent<CandyEquipmentView>()) gameObject.AddComponent<CandyEquipmentView>();
            lessonPlayer=Session.Player;
            practice=lessonPlayer.gameObject.GetComponent<ILobbyCombatPractice>();
            if(practice==null || !practice.Begin(practiceTarget)) { Stop(true); return; }
            lastHits=0; index=0; stageSince=0; confirmed=0; ResetNavigation(); RefreshPanel();
        }
        void ConfigureCombat()
        {
            stage.gameObject.SetActive(false);controls.gameObject.SetActive(false);
            invitationLoop.gameObject.SetActive(false); pin.gameObject.SetActive(false);
            invitationTitle.text="Combat practice";
            bool showPreview = inviting || index==0;
            if(showPreview)
            {
                weaponPreview.texture = inviting ? (carouselArt ??= Resources.Load<Texture2D>("MarinaControlArt/WeaponCarousel"))
                    : (batArt ??= Resources.Load<Texture2D>("MarinaControlArt/BatSwing"));
                weaponPreview.rectTransform.sizeDelta = inviting ? new Vector2(155,103) : new Vector2(108,72);
                weaponPreview.rectTransform.anchoredPosition = inviting ? new Vector2(0,9) : new Vector2(-66,32);
                weaponPreview.gameObject.SetActive(weaponPreview.texture);
                previewStart=Time.unscaledTime;
                AnimateWeaponPreview();
            }
            titleText.rectTransform.sizeDelta=new Vector2(258,26);
            titleText.rectTransform.anchoredPosition=new Vector2(0,18);
            bodyText.text=inviting?"Try the weapons course?":"";
            if(!inviting && index<SelectBatStep)
            {
                controls.gameObject.SetActive(true);controls.anchoredPosition=new Vector2(65,30);
                titleText.rectTransform.sizeDelta=new Vector2(115,50);
                titleText.rectTransform.anchoredPosition=new Vector2(-64,20);
                if(index==0) titleText.rectTransform.anchoredPosition=new Vector2(-64,-12);
                bool handInput=vr && !(left || right);
                hand.SetParent(controls,false); hand.gameObject.SetActive(handInput);
                picture.gameObject.SetActive(!handInput);
                illustratedLeft=index==1 ? (Single?left:!dominantLeft) : (Single?left:dominantLeft);
                pictureImage.texture=vr?(illustratedLeft?questLeft:questRight):gamepad?padArt:index==0 || index==2?mouse:keyboardArt;
                caption.text=index==0?(vr?"Swing":gamepad?"RT":"Click"):index==1?(vr?"Grab":gamepad?"X":"E"):
                    vr?(handInput?"Pinch":"Fire"):gamepad?"RT":"Click";
                cue=handInput?Cue.Gesture:Cue.Face; cap.gameObject.SetActive(!handInput);highlight.gameObject.SetActive(!handInput);
            }
            if(!inviting) titleText.text = index switch
            {
                0 => "Hit the purple climbing crate",
                1 => "Pick up the Alien Blaster",
                2 => "Target practice",
                SelectBatStep => "Switch to the bat",
                SelectGunStep => "Switch back to the gun",
                _ => "Practice complete"
            };
            if (!inviting && index == PracticeCompleteStep) bodyText.text = SlotTip;
        }
        void AnimateCombatControl()
        {
            float rewardAge=Time.unscaledTime-stageSince;
            bool celebrating=stageSince>0 && rewardAge<.55f;
            check.gameObject.SetActive(celebrating);
            if(celebrating) {checkShort.localScale=checkLong.localScale=Vector3.one;check.localScale=Vector3.one*(1.1f+.3f*Mathf.Sin(rewardAge*5));}
            if(index>=SelectBatStep) return;
            float phase=Mathf.Repeat(Time.unscaledTime,1);
            bool press=phase>.31f && phase<.63f;
            if(hand.gameObject.activeSelf) { AnimateFingers(press); return; }
            Vector2 pt=vr?(index==1?new Vector2(109,137):new Vector2(122,112)):
                gamepad?(index==1?new Vector2(177,96):new Vector2(191,47)):
                index==1?new Vector2(67,108):new Vector2(104,77);
            if(vr && illustratedLeft) pt.x=256-pt.x;
            MoveCap(pictureImage,cap,highlight,pt,Vector2.one*24,press?Vector2.down*2:Vector2.zero,press?.79f:1,press);
            picture.localRotation=Quaternion.Euler(0,0,index==0 && vr?18*Mathf.Sin(phase*Mathf.PI*2):0);
        }
        void AnimateWeaponPreview()
        {
            int rows=inviting?10:1;
            int frame=(int)((Time.unscaledTime-previewStart)*(inviting?9:12))%(rows*12);
            weaponPreview.uvRect=new Rect(frame%12/12f,(rows-1-frame/12)/(float)rows,1/12f,1f/rows);
        }
        void TickCombat()
        {
            if(weaponPreview.gameObject.activeSelf) AnimateWeaponPreview();
            if(inviting) return;
            if(!practiceTarget || practice==null) { Stop(true); return; }
            AnimateCombatControl();
            if(CheckRange()) return;
            if(index==PracticeCompleteStep){ if(Time.unscaledTime-stageSince>4f) Stop(true); return; }
            CombatProgress();
        }
        bool CheckRange()
        {
            if (!practiceTarget) return false;
            if(index==PracticeCompleteStep) return false;
            float distance=Vector3.Distance(practiceTarget.ClosestPoint(Session.Player.transform.position),Session.Player.transform.position);
            if(distance>12)
            {
                if(outsideSince==0) outsideSince=Time.unscaledTime;
                bodyText.text="Return to the purple climbing crate · "+Mathf.Max(0,Mathf.CeilToInt(2-(Time.unscaledTime-outsideSince)))+"s";
                if(Time.unscaledTime-outsideSince>=2) Stop(true);
                return true;
            }
            outsideSince=0; return false;
        }
        void CombatProgress()
        {
            int next=index;
            if(practice.Hits>lastHits)
            {
                lastHits=practice.Hits;

                if(vr) CandyFeedback.Hand(Single?left:dominantLeft,.22f,.045f);
            }
            var equipped = lessonPlayer?.gameObject.GetComponent<IEquipmentControls>()?.Equipment;
            bool gunDrawn = practice.PistolEquipped && equipped?.drawn == true;
            bool batDrawn = equipped?.kind == EquipmentKind.BarbedBat && equipped.drawn;
            var pickup=practice as IEquipmentPickupSource;
            pin.gameObject.SetActive(index==1 && pickup!=null);
            if(index==1 && pickup!=null) pin.position=pickup.Position;
            if(index==0) { bodyText.text=vr?"Swing the bat at the purple climbing crate":gamepad?"Right trigger · hit the purple climbing crate":"Left click · hit the purple climbing crate"; if(practice.BatHit)next=1; }
            if (index == 1)
            {
                string pickupInput = vr ? "grab it" : gamepad ? "press X to pick it up" : "press E to pick it up";
                bodyText.text = "The Alien Blaster is on top of the purple climbing crate. Climb up and " + pickupInput + ".";
                if (gunDrawn) next = 2;
            }
            string swap = vr ? (!left && !right ? "Pinch with your free hand below eye level" :
                Single ? "Tap the upper face button without holding grip" :
                dominantLeft ? "Tap Y on the left controller" : "Tap B on the right controller") :
                gamepad ? "Press Y / Triangle" : "Press V";
            string drawGun = vr || gamepad ? swap : "Press 1";
            if (index == 2)
            {
                bodyText.text = gunDrawn
                    ? $"Aim at the purple crate and land three shots ({Mathf.Min(practice.Hits, 3)}/3). The blaster vents on its own."
                    : drawGun + " to draw the Alien Blaster.";
                if (practice.Hits >= 3 && gunDrawn) next = SelectBatStep;
            }
            if (index is SelectBatStep or SelectGunStep)
            {
                bodyText.text = index == SelectBatStep
                    ? (vr || gamepad ? swap : "Press 2") + " to draw the bat."
                    : drawGun + " to draw the Alien Blaster.";
                routeReadout.text = "ONE MELEE WEAPON + ONE GUN";
                if (index == SelectBatStep && batDrawn) next = SelectGunStep;
                if (index == SelectGunStep && gunDrawn) next = PracticeCompleteStep;
            }
            if(index!=next)
            {
                Reward(); actionPulse=Time.unscaledTime; index=next; stageSince=Time.unscaledTime;
                if(index==PracticeCompleteStep) practice.End();
                RefreshPanel();
            }
        }
    }
}
