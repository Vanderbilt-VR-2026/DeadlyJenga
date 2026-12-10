using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using DeadlyJenga.Core;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.Presentation;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class MovementTutorial : MonoBehaviour
    {
        const string SeenKey = "DeadlyJenga.MovementTutorialSeen.";
        enum Motion { Walk, Jump, Vault, Climb, Burnout, Settings }
        static readonly string[] Titles = { "Move & look", "Jump", "Vault", "Climb", "Grip burnout", "Movement Settings" };
        static readonly string[] Hints = { "Find the first gem", "Land on the red crate", "Vault onto the green crate", "Climb onto the purple crate", "Grip around all four corners", "Open your tablet" };
        static MovementTutorial instance;
        readonly Transform[] crates = new Transform[3];
        readonly InputAction vrNext = new InputAction("Tour navigation", InputActionType.Button, "<XRController>/triggerPressed");
        readonly InputAction vrStartRight = new InputAction("Tour start (right)", InputActionType.Button, "<XRController>{RightHand}/primaryButton");
        readonly InputAction vrStartLeft = new InputAction("Tour start (left)", InputActionType.Button, "<XRController>{LeftHand}/primaryButton");
        int index = -1, vaultBaseline;
        bool vr, performed, inviting;
        bool offeredThisLobby, replayRequested;
        RectTransform controls, skipTrack, skipFill, lookDot;
        Text invitationTitle, skipLabel;
        float readyAt, shownAt, confirmed, skipHeld;
        float walkingSeconds;
        bool looked, sprinted, atEntrance, sprintCue, haveSample;
        Vector3 lastFeet, firstLook;
        SessionPresentation tablet;
        RawImage invitationLoop;
        Image actionChipImage, skipChipImage;
        float actionPulse;
        Canvas canvas;
        CanvasGroup cardReveal;
        float revealedAt;
        RectTransform panel, stage;
        Text titleText, bodyText, footerText;
        RawImage look;
        readonly RectTransform[] confetti = new RectTransform[12];
        RectTransform check;
        Transform pin;
        Mesh pinMesh;
        RectTransform checkShort, checkLong;
        Material pinMaterial;
        Texture2D badgeTexture;
        Sprite badgeSprite;
        Camera layoutCamera;
        bool layoutVR;
        internal static bool GuidingTablet(ISessionInfo session) => instance && instance.Session==session && !instance.combat && instance.index==(int)Motion.Settings;
        ISessionInfo Session => Services.Session;
        ISurvivorSettings Settings => Session?.Player as ISurvivorSettings;
        bool Standing => Settings != null && Settings.StandingPlay;
        bool DominantLeft => Session?.Player?.gameObject.GetComponent<IBlasterControls>()?.LeftHanded == true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => instance = null;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen() { GameEvents.LobbyStarted -= Attach; GameEvents.LobbyStarted += Attach; }
        static void Attach(GameObject lobby)
        {
            if (lobby && !lobby.GetComponent<MovementTutorial>()) lobby.AddComponent<MovementTutorial>();
        }
        public static void Replay()
        {
            PlayerPrefs.DeleteKey(SeenKey + "VR");
            PlayerPrefs.DeleteKey(SeenKey + "Desktop");
            PlayerPrefs.Save();
            if (instance)
            {
                instance.Stop(false);
                instance.replayRequested = true;
            }
        }
        void Awake() => instance = this;
        void OnEnable() { vrNext.Enable(); vrStartRight.Enable(); vrStartLeft.Enable(); }
        void OnDisable() { vrNext.Disable(); vrStartRight.Disable(); vrStartLeft.Disable(); Stop(false); }
        void OnDestroy()
        {
            vrNext.Dispose();
            vrStartRight.Dispose();
            vrStartLeft.Dispose();
            if (canvas) Destroy(canvas.gameObject);
            if (pin) Destroy(pin.gameObject);
            if (pinMaterial) Destroy(pinMaterial);
            if (overlay) Destroy(overlay);
            if (pinMesh) Destroy(pinMesh);
            if (badgeSprite) Destroy(badgeSprite);
            if (badgeTexture) Destroy(badgeTexture);
            if (arrowMesh) Destroy(arrowMesh);
            if (gemBurstMesh) Destroy(gemBurstMesh);
            if (instance == this) instance = null;
        }
        void Stop(bool remember)
        {
            if (remember) { PlayerPrefs.SetInt(SeenKey + (vr ? "VR" : "Desktop"), 1); PlayerPrefs.Save(); }
            ReleasePractice();
            index = -1; readyAt = 0; skipHeld = 0; navArmed = false;
            HideLessonVisuals();
        }
        void Update()
        {
            var session = Session;
            if (!(session is ILobbyControls) || session.Player?.gameObject == null || !session.Player.gameObject.activeInHierarchy) { Stop(false); return; }
            if (!(session?.Player is IMovementState motor) || !motor.IsLocal || !session.ActiveCamera) { Stop(false); return; }
            if (session.IsVR != vr) { vr = session.IsVR; ResetNavigation(); previousInputs = -1; }
            if (index >= 0 && (!(session is ILobbyControls) || session.PlayingHand || lessonPlayer != null && lessonPlayer != session.Player)) { Stop(false); return; }
            bool settingsStep=!combat && index==(int)Motion.Settings;
            bool hidden = CandySessionTravel.TutorialViewCovered ||
                session.PlayingHand || (!settingsStep && (session.MenuOpen || motor.InputPaused));
            if (hidden)
            {
                if(combat && !inviting) CheckRange();
                HideLessonVisuals();
                ResetLap();
                if (index < 0) readyAt = 0;
                ResetNavigation(); haveSample=false; return;
            }
            if (index < 0)
            {
                bool seen = PlayerPrefs.GetInt(SeenKey + (vr ? "VR" : "Desktop")) == 1;
                bool offerAgain = !offeredThisLobby &&
                    session is IGameExperienceControls { Experience: GameExperience.Game };
                if (!replayRequested && seen && !offerAgain) return;
                if (readyAt == 0) readyAt = Time.unscaledTime + (replayRequested ? 0 : .48f);
                if (Time.unscaledTime < readyAt) return;
                course = GameObject.Find("Marina course entrance")?.transform;
                if (!course) { readyAt = Time.unscaledTime + 1; return; }
                crates[0] = course.parent.Find("Tutorial Red - Jump");
                crates[1] = course.parent.Find("Tutorial Green - Vault");
                crates[2] = course.parent.Find("Tutorial Purple - Climb");
                if (!crates[0] || !crates[1] || !crates[2]) return;
                if (!canvas) Build();
                ReadInputs();
                inviting = true;
                offeredThisLobby = true;
                replayRequested = false;
                Show(0);
            }
            if (!canvas.enabled)
            {
                revealedAt = Time.unscaledTime;
                cardReveal.alpha = 0;
                canvas.enabled = true;
                layoutCamera = null;
            }
            var expectedMode = vr ? RenderMode.WorldSpace : RenderMode.ScreenSpaceOverlay;
            if (layoutCamera != session.ActiveCamera || layoutVR != vr || canvas.renderMode != expectedMode)
            {
                layoutCamera = session.ActiveCamera; layoutVR = vr;
                CandyHudLayout.Configure(canvas, transform, layoutCamera, vr);
                if (vr) FloatInWorld(); else PinToScreen();
                canvas.overrideSorting = vr; canvas.sortingOrder = vr ? 350 : 30;
            }
            cardReveal.alpha = Mathf.SmoothStep(0, 1, (Time.unscaledTime - revealedAt) / .24f);
            if (vr) FollowHead(session.ActiveCamera.transform);
            if (ReadInputs()) { ResetNavigation(); haveSample=false; RefreshPanel(); }

            if (settingsStep && !tablet) tablet = GetComponent<SessionPresentation>();
            bool tabletGuiding = settingsStep && tablet && tablet.TabletVisible;
            if (tabletGuiding)
            {
                cardReveal.alpha = 0;
                ResetNavigation();
            }
            // Tablet selection belongs to the tablet while it is visible.
            if (!tabletGuiding && !Navigate(Keyboard.current)) return;
            if (combat) { TickCombat(); return; }
            if(inviting)
            {
                int frame=(int)((Time.unscaledTime-shownAt)*16)%256;
                invitationLoop.uvRect=new Rect((frame%16)/16f,(15-frame/16)/16f,1/16f,1/16f);
                return;
            }
            pin.gameObject.SetActive(confirmed == 0 && index < GemCount);
            if (pin.gameObject.activeSelf) UpdateGemMarker();
            UpdateArrows(motor);
            UpdateGemBurst();
            UpdateRouteReadout(session.ActiveCamera);
            if(settingsStep)
            {
                if(confirmed==0) bodyText.text=session.MenuOpen?"Select Movement Settings":"Open your tablet";
                if(confirmed==0) titleText.text=session.MenuOpen?"Movement Settings":vr?(left?"Press Y":right?"Grip + B":"Thumb + middle"):gamepad?"Press Menu":"Press Esc";
            }
            else if(index!=(int)Motion.Burnout) AnimateInput((Motion)index, Time.unscaledTime - shownAt);
            bool reached = confirmed == 0 && Reached(motor);
            if (!reached && confirmed == 0 && index == (int)Motion.Burnout) AnimateOrbit(motor);
            if (reached)
            {
                Reward(false);
                if (!settingsStep)
                    TutorialSound(CandyTutorialSounds.Cue.StepComplete);
                if (pin.gameObject.activeSelf) BeginGemBurst();
                confirmed = Time.unscaledTime;
                UpdateLessonHeader();
                check.gameObject.SetActive(true);
                pin.gameObject.SetActive(false);
                stage.gameObject.SetActive(false);
                controls.gameObject.SetActive(false);
                titleText.gameObject.SetActive(false);
                if (settingsStep)
                {
                    bodyText.text = "Adjust your movement settings here";
                    PlayerPrefs.SetInt(SeenKey+(vr?"VR":"Desktop"),1);
                    PlayerPrefs.Save();
                    TutorialSound(CandyTutorialSounds.Cue.Complete);
                }
            }
            if (confirmed == 0) return;
            float age = Time.unscaledTime - confirmed;
            checkShort.localScale=new Vector3(1,Mathf.SmoothStep(0,1,age/.13f),1);
            checkLong.localScale=new Vector3(1,Mathf.SmoothStep(0,1,(age-.09f)/.18f),1);
            check.localScale=Vector3.one*(2.45f+.50f*Mathf.Sin(Mathf.Clamp01(age/.28f)*Mathf.PI));
            if (settingsStep)
            {
                for (int i=0;i<confetti.Length;i++)
                {
                    var bit=confetti[i];
                    bit.gameObject.SetActive(true);
                    float angle=i*2.4f;
                    bit.anchoredPosition=new Vector2(Mathf.Cos(angle)*86*age, 22+Mathf.Sin(angle)*54*age+95*age-125*age*age);
                    bit.localRotation=Quaternion.Euler(0,0,i*29+age*150);
                }
                if (age >= 2 && !session.MenuOpen) OfferCombat();
            }
            else if (age >= .58f)
                Show(index + 1);
        }
        bool Reached(IMovementState motor)
        {
            if (index==(int)Motion.Settings) return Session.MenuOpen && tablet && tablet.MovementSettingsVisible;
            var player = Session.Player;
            var feet = LessonFeet();
            if (index==(int)Motion.Burnout) return CheckLap(motor,feet);
            if (index == 0)
            {
                var offset=feet-course.position;
                atEntrance |= motor.Grounded && Mathf.Abs(offset.y)<.65f && new Vector2(offset.x,offset.z).sqrMagnitude<1.35f*1.35f;
                var facing=Session.ActiveCamera.transform.forward;
                if (!haveSample) { firstLook=facing; lastFeet=feet; haveSample=true; }
                float dt=Time.deltaTime;
                float distance=Vector3.ProjectOnPlane(feet-lastFeet,Vector3.up).magnitude;
                if (dt>0 && motor.Grounded && distance>.08f*dt && distance<12f*dt+.015f)
                    walkingSeconds+=dt;
                lastFeet=feet;
                looked |= Vector3.Angle(firstLook,facing)>=12f;
                sprinted |= player is ISprintState sprint && sprint.Sprinting;
                bool lookReady=looked || vr && (Single || physical || !left && !right);
                bool readyToSprint=walkingSeconds>=2 && lookReady;
                bool showSprint=readyToSprint && !sprinted;
                if (showSprint!=sprintCue) { sprintCue=showSprint; ConfigureInput(Motion.Walk); }
                bodyText.text=walkingSeconds<2?"Walk toward the first gem":!lookReady?"Look around":!sprinted?
                    vr && Single && MoveLeft==dominantLeft?"Use your non-dominant controller":"Sprint while moving":
                    !atEntrance?"Reach the first gem":Hints[0];
                return readyToSprint && sprinted && atEntrance;
            }
            var goal = crates[index-1];
            var local = goal.InverseTransformPoint(feet);
            bool onTop = Mathf.Abs(local.x) <= .5f && Mathf.Abs(local.z) <= .5f &&
                Mathf.Abs((local.y-.5f)*goal.lossyScale.y) <= .22f;
            if (index == 1 && !motor.Grounded && motor.VerticalSpeed > .3f ||
                index == 2 && (motor.VaultCount > vaultBaseline || motor.Vaulting || (ar && motor.Climbing)) ||
                index == 3 && motor.Climbing) performed = true;
            if (motor.Grounded && !motor.Climbing && !motor.Vaulting && !onTop)
            { performed = false; vaultBaseline = motor.VaultCount; }
            return performed && motor.Grounded && onTop && !motor.Climbing && !motor.Vaulting;
        }
        void Show(int step)
        {
            traversal?.Dispose(); traversal=null;
            lessonPlayer=Session.Player;
            if (!inviting && !combat && step < (int)Motion.Settings &&
                (vr || step is (int)Motion.Jump or (int)Motion.Vault))
                traversal = (lessonPlayer as ITutorialTraversal)?.LimitTraversal(
                    step != (int)Motion.Jump, vr && step != (int)Motion.Jump);
            ResetLap();
            practiceGripDrain = step == (int)Motion.Burnout && Settings?.CurrentRules.drainRate > 0;
            confirmationUntil=0; index = step; shownAt = Time.unscaledTime; confirmed = 0; performed = false;
            nextTrailAt = 0;
            if(step==0) { atEntrance=sprintCue=false; if(inviting) { walkingSeconds=0; looked=sprinted=false; } }
            haveSample=false;
            vaultBaseline = ((IMovementState)Session.Player).VaultCount;
            foreach (var bit in confetti) bit.gameObject.SetActive(false);
            check.gameObject.SetActive(false);
            RefreshPanel();
        }
        void RefreshPanel()
        {
            stage.gameObject.SetActive(!inviting && confirmed==0);
            controls.gameObject.SetActive(!inviting && confirmed==0);
            titleText.gameObject.SetActive(!inviting && confirmed==0);
            invitationTitle.gameObject.SetActive(inviting);
            bodyText.rectTransform.anchoredPosition = new Vector2(0,-37);
            UpdateLessonHeader();
            edgeArrow.SetActive(false);
            invitationLoop.gameObject.SetActive(inviting);
            weaponPreview.gameObject.SetActive(false);
            burnoutGripBar.gameObject.SetActive(false);
            caption.enabled = true;
            clip.rectTransform.localScale = Vector3.one;
            if (!combat) invitationTitle.text="Movement tutorial";
            if(combat) { ConfigureCombat(); UpdateNavigationLabel(); return; }
            bodyText.text = inviting ? "Try the crate course?" : confirmed!=0 && index==(int)Motion.Settings ? "Adjust your movement settings here" : Hints[index];
            if (index==(int)Motion.Settings)
            {
                controls.gameObject.SetActive(false); stage.gameObject.SetActive(false);
                titleText.rectTransform.anchoredPosition=new Vector2(0,18);
                titleText.rectTransform.sizeDelta=new Vector2(258,26);
            }
            else if (!inviting)
            {
                titleText.rectTransform.sizeDelta=new Vector2(103,24);
                ConfigureInput(index==(int)Motion.Burnout?Motion.Climb:(Motion)index);
                if (index == (int)Motion.Burnout) AnimateOrbit((IMovementState)Session.Player);
            }
            UpdateNavigationLabel();
        }
        void Build()
        {
            var go = new GameObject("Movement tutorial", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(CanvasScaler));
            go.transform.SetParent(transform,false);
            canvas = go.GetComponent<Canvas>();
            cardReveal=go.GetComponent<CanvasGroup>();
            cardReveal.blocksRaycasts=false;
            cardReveal.interactable=false;
            canvas.enabled=false;
            panel=Box(go.transform,new Vector2(288,192),new Vector2(-286,-143),Color.white,false);
            panel.localScale=Vector3.one*1.18f;
            const int width=144,height=96;
            badgeTexture=new Texture2D(width,height,TextureFormat.RGBA32,false) { wrapMode=TextureWrapMode.Clamp };
            var pixels=new Color32[width*height];
            for(int y=0;y<height;y++) for(int x=0;x<width;x++)
            {
                // A rounded glass face, a fine luminous rim and a restrained top-edge highlight.
                var q=new Vector2(Mathf.Abs(x+.5f-width*.5f)-width*.5f+10,Mathf.Abs(y+.5f-height*.5f)-height*.5f+10);
                float edge=7.8f-Vector2.Max(q,Vector2.zero).magnitude-Mathf.Min(Mathf.Max(q.x,q.y),0);
                float diagonal=(x/(float)width+y/(float)height)*.5f;
                var glass=Color.Lerp(new Color(.045f,.05f,.12f,.99f),new Color(.07f,.19f,.24f,.98f),diagonal);
                glass=Color.Lerp(glass,new Color(.19f,.07f,.23f,.99f),Mathf.Pow(x/(float)width,3)*.75f);
                var rim=Color.Lerp(new Color(.35f,.95f,.87f,.97f),new Color(.74f,.43f,.93f,.93f),x/(float)width);
                var pixel=Color.Lerp(rim,glass,Mathf.Clamp01(edge-.3f));
                if (edge<.5f)
                    pixel.a*=Mathf.Exp(-Mathf.Max(0,.5f-edge)*1.7f);
                pixels[y*width+x]=pixel;
            }
            badgeTexture.SetPixels32(pixels); badgeTexture.Apply(false,true);
            badgeSprite=Sprite.Create(badgeTexture,new Rect(0,0,width,height),new Vector2(.5f,.5f));
            panel.GetComponent<Image>().sprite=badgeSprite;
            stage=Box(panel,new Vector2(120,100),new Vector2(-63,34),Color.clear,false);
            stage.localScale=Vector3.one*.42f;
            controls=new GameObject("Controls",typeof(RectTransform)).GetComponent<RectTransform>();
            controls.SetParent(panel,false); controls.anchoredPosition=new Vector2(63,34); controls.localScale=Vector3.one*.49f;
            BuildInput(controls);
            BuildBurnoutGripBar();
            look=Picture(stage,"Look control",new Vector2(146,146));
            titleText=Label(panel,"",new Vector2(103,24),new Vector2(-63,-15),17,TextAnchor.MiddleCenter);
            bodyText=Label(panel,"",new Vector2(274,18),new Vector2(0,-37),15,TextAnchor.MiddleCenter);
            lookCap=Picture(look.transform,"Moving look stick",Vector2.one);
            lookDot=Box(look.transform,new Vector2(18,18),Vector2.zero,CandyHudVisuals.Mint,true);
            invitationLoop=Picture(panel,"Scrolling course preview",new Vector2(184,76));
            invitationLoop.rectTransform.anchoredPosition=new Vector2(0,9);
            invitationLoop.texture=Resources.Load<Texture2D>("MarinaControlArt/CourseLoop");
            invitationLoop.uvRect=new Rect(0,15/16f,1/16f,1/16f);
            weaponPreview=Picture(panel,"Weapon lesson preview",new Vector2(155,103));
            weaponPreview.gameObject.SetActive(false);
            invitationTitle=Label(panel,"Movement tutorial",new Vector2(260,28),new Vector2(0,62),22,TextAnchor.MiddleCenter);
            invitationTitle.fontStyle=FontStyle.Bold;
            BuildJourneyReadout();
            Box(panel,new Vector2(258,1),new Vector2(0,-63),new Color(.34f,.8f,.84f,.45f),false);
            var actionChip=Box(panel,new Vector2(133,25),new Vector2(-69,-78),new Color(.09f,.30f,.34f,.97f),true);
            var skipChip=Box(panel,new Vector2(133,25),new Vector2(69,-78),new Color(.07f,.18f,.23f,.97f),true);
            actionChipImage=actionChip.GetComponent<Image>(); skipChipImage=skipChip.GetComponent<Image>();
            footerText=Label(actionChip,"",new Vector2(131,24),Vector2.zero,14,TextAnchor.MiddleCenter);
            skipLabel=Label(skipChip,"",new Vector2(131,24),Vector2.zero,13,TextAnchor.MiddleCenter);
            skipLabel.color=new Color(.76f,.96f,1);
            skipTrack=Box(skipChip,new Vector2(111,2),new Vector2(0,-10),new Color(.28f,.52f,.60f,.65f),true);
            skipFill=Box(skipTrack,new Vector2(0,3),new Vector2(-55.5f,0),CandyHudVisuals.Mint,false);
            skipFill.pivot=new Vector2(0,.5f);
            check=Box(panel,new Vector2(21,21),new Vector2(0,24),Color.clear,false);
            checkShort=Box(check,new Vector2(4,10),new Vector2(-4,-2),new Color(.47f,1f,.79f),true);
            checkShort.localRotation=Quaternion.Euler(0,0,44);
            checkLong=Box(check,new Vector2(4,18),new Vector2(3,1),new Color(.47f,1f,.79f),true);
            checkLong.localRotation=Quaternion.Euler(0,0,-40);
            for(int i=0;i<confetti.Length;i++)
                confetti[i]=Box(panel,new Vector2(3,6),Vector2.zero,Color.HSVToRGB(i/(float)confetti.Length,.55f,1),false);
            // Local presentation only. One marker moves between the active course targets.
            pin=new GameObject("Course waypoint",typeof(MeshFilter),typeof(MeshRenderer)).transform;
            pin.SetParent(transform,false);
            const int sides=8;
            float[] heights={0,.18f,.37f,.56f}, radii={.007f,.17f,.21f,.007f};
            var verts=new Vector3[sides*heights.Length];
            var indices=new int[sides*(heights.Length-1)*6];
            var colors=new Color[verts.Length];
            for(int row=0;row<heights.Length;row++) for(int i=0;i<sides;i++)
            {
                int k=row*sides+i, next=row*sides+(i+1)%sides;
                float angle=i*2*Mathf.PI/sides;
                verts[k]=new Vector3(Mathf.Cos(angle)*radii[row],heights[row],Mathf.Sin(angle)*radii[row]);
                colors[k]=Color.Lerp(new Color(.28f,.30f,.73f),new Color(.78f,1f,.91f),
                    .25f+.5f*(row/(float)(heights.Length-1))+.2f*Mathf.Cos(angle));
                if(row==heights.Length-1)continue;
                int j=k*6;
                indices[j]=k; indices[j+1]=k+sides; indices[j+2]=next;
                indices[j+3]=next; indices[j+4]=k+sides; indices[j+5]=next+sides;
            }
            pinMesh=new Mesh{name="Local course pin",vertices=verts,triangles=indices,colors=colors};
            pinMesh.RecalculateBounds();
            pin.GetComponent<MeshFilter>().sharedMesh=pinMesh;
            pinMaterial=new Material(Shader.Find("Sprites/Default"));
            pin.GetComponent<MeshRenderer>().sharedMaterial=pinMaterial;
            pin.gameObject.SetActive(false);
        }
        static RectTransform Box(Transform parent, Vector2 size, Vector2 position, Color color, bool rounded)
        {
            var go = new GameObject("Tutorial box", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color; image.raycastTarget = false;
            if (rounded) { image.sprite = CandyHudVisuals.Pill; image.type = Image.Type.Sliced; }
            var r = image.rectTransform; r.sizeDelta = size; r.anchoredPosition = position;
            return r;
        }

        static Text Label(Transform parent, string value, Vector2 size, Vector2 position, int fontSize, TextAnchor anchor)
        {
            var go = new GameObject("Tutorial text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = value; text.fontSize = fontSize; text.alignment = anchor; text.color = Color.white;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var r = text.rectTransform; r.sizeDelta = size; r.anchoredPosition = position;
            return text;
        }
    }
}
