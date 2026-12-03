using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class MovementTutorial : MonoBehaviour
    {
        const string SeenKey = "DeadlyJenga.MovementTutorialSeen.";
        enum Motion { Walk, Jump, Vault, Climb }
        static readonly string[] Titles = { "Move & look", "Jump", "Vault", "Climb" };
        static readonly string[] Hints = { "Walk to the course pin", "Land on the red crate", "Vault onto the green crate", "Climb onto the purple crate" };
        static MovementTutorial instance;
        readonly Transform[] crates = new Transform[3];
        readonly InputAction vrNext = new InputAction("Tour navigation", InputActionType.Button, "<XRController>/triggerPressed");
        int index = -1, vaultBaseline;
        bool vr, performed;
        float readyAt, shownAt, confirmed, skipHeld;
        Canvas canvas;
        RectTransform panel, stage;
        Text titleText, bodyText, footerText;
        RawImage look;
        readonly RectTransform[] confetti = new RectTransform[12];
        RectTransform check;
        Transform pin;
        Material pinMaterial;
        Texture2D badgeTexture;
        Sprite badgeSprite;
        Camera layoutCamera;
        bool layoutVR;
        ISessionInfo Session => Services.Session;
        ISurvivorSettings Settings => Session?.Player as ISurvivorSettings;
        bool Standing => Settings != null && Settings.StandingPlay;
        bool DominantLeft => Session?.Player?.gameObject.GetComponent<IBlasterControls>()?.LeftHanded == true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => instance = null;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen() => GameEvents.LobbyStarted += Attach;
        static void Attach(GameObject lobby)
        {
            if (lobby && !lobby.GetComponent<MovementTutorial>()) lobby.AddComponent<MovementTutorial>();
        }
        public static void Replay()
        {
            PlayerPrefs.DeleteKey(SeenKey + "VR");
            PlayerPrefs.DeleteKey(SeenKey + "Desktop");
            PlayerPrefs.Save();
            if (instance) instance.Stop(false);
        }
        void Awake() => instance = this;
        void OnEnable() => vrNext.Enable();
        void OnDisable() { vrNext.Disable(); Stop(false); }
        void OnDestroy()
        {
            vrNext.Dispose();
            if (canvas) Destroy(canvas.gameObject);
            if (pin) Destroy(pin.gameObject);
            if (pinMaterial) Destroy(pinMaterial);
            if (badgeSprite) Destroy(badgeSprite);
            if (badgeTexture) Destroy(badgeTexture);
            if (instance == this) instance = null;
        }
        void Stop(bool remember)
        {
            if (remember) { PlayerPrefs.SetInt(SeenKey + (vr ? "VR" : "Desktop"), 1); PlayerPrefs.Save(); }
            index = -1; readyAt = 0; skipHeld = 0; navArmed = false;
            if (canvas) canvas.enabled = false;
            if (pin) pin.gameObject.SetActive(false);
        }
        void Update()
        {
            var session = Session;
            if (!(session?.Player is IMovementState motor) || !motor.IsLocal || !session.ActiveCamera) { Stop(false); return; }
            if (session.IsVR != vr) { Stop(false); vr = session.IsVR; }
            bool hidden = session.MenuOpen || session.PlayingHand || motor.InputPaused;
            if (hidden)
            {
                if (canvas) canvas.enabled = false;
                if (pin) pin.gameObject.SetActive(false);
                skipHeld = 0; navArmed = false; return;
            }
            if (index < 0)
            {
                if (PlayerPrefs.GetInt(SeenKey + (vr ? "VR" : "Desktop")) == 1) return;
                if (readyAt == 0) readyAt = Time.unscaledTime + 2.5f;
                if (Time.unscaledTime < readyAt) return;
                course = GameObject.Find("Marina course entrance")?.transform;
                if (!course) { readyAt = Time.unscaledTime + 1; return; }
                crates[0] = course.parent.Find("Tutorial Red - Jump");
                crates[1] = course.parent.Find("Tutorial Green - Vault");
                crates[2] = course.parent.Find("Tutorial Purple - Climb");
                if (!crates[0] || !crates[1] || !crates[2]) return;
                if (!canvas) Build();
                ReadInputs();
                Show(0);
            }
            if (layoutCamera != session.ActiveCamera || layoutVR != vr)
            {
                layoutCamera = session.ActiveCamera; layoutVR = vr;
                CandyHudLayout.Configure(canvas, transform, layoutCamera, vr);
                canvas.overrideSorting = vr; canvas.sortingOrder = vr ? 350 : 30;
            }
            canvas.enabled = true;
            if (ReadInputs()) ConfigureInput((Motion)index);
            if (!Navigate(Keyboard.current)) return;
            pin.gameObject.SetActive(index == 0 && confirmed == 0);
            if (pin.gameObject.activeSelf)
            {
                pin.position = course.position + Vector3.up * (1.35f + .07f * Mathf.Sin(Time.time * 3));
                pin.rotation = layoutCamera.transform.rotation;
                var bearing = layoutCamera.transform.InverseTransformPoint(course.position);
                bodyText.text = bearing.z < 0 ? "Turn toward the course pin" : Hints[0];
            }
            AnimateInput((Motion)index, Time.unscaledTime - shownAt);
            if (confirmed == 0 && Reached(motor))
            {
                confirmed = Time.unscaledTime;
                check.gameObject.SetActive(true);
                if (index == 3) bodyText.text = "Course complete!";
            }
            if (confirmed == 0) return;
            float age = Time.unscaledTime - confirmed;
            if (index == 3)
            {
                for (int i=0;i<confetti.Length;i++)
                {
                    var bit=confetti[i];
                    bit.gameObject.SetActive(true);
                    float angle=i*2.4f;
                    bit.anchoredPosition=new Vector2(Mathf.Cos(angle)*86*age, 22+Mathf.Sin(angle)*54*age+95*age-125*age*age);
                    bit.localRotation=Quaternion.Euler(0,0,i*29+age*150);
                }
                if (age >= 1) Stop(true);
            }
            else if (age >= .45f) Show(index+1);
        }
        bool Reached(IMovementState motor)
        {
            var player = Session.Player;
            var capsule = player.gameObject.GetComponent<CharacterController>();
            var feet = capsule ? capsule.bounds.center - Vector3.up * capsule.bounds.extents.y : player.transform.position;
            if (index == 0)
            {
                var offset = feet - course.position;
                return motor.Grounded && Mathf.Abs(offset.y)<.65f && new Vector2(offset.x,offset.z).sqrMagnitude<1.35f*1.35f;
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
            index = step; shownAt = Time.unscaledTime; confirmed = 0; performed = false;
            vaultBaseline = ((IMovementState)Session.Player).VaultCount;
            titleText.text = Titles[step]; bodyText.text = Hints[step];
            footerText.text = vr ? "Hold trigger/pinch: Back · Skip" : "← Back     Backspace Skip";
            foreach (var bit in confetti) bit.gameObject.SetActive(false);
            check.gameObject.SetActive(false);
            ConfigureInput((Motion)step);
        }
        void Build()
        {
            var go = new GameObject("Movement tutorial", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(CanvasScaler));
            go.transform.SetParent(transform,false);
            canvas = go.GetComponent<Canvas>();
            var group=go.GetComponent<CanvasGroup>(); group.blocksRaycasts=false; group.interactable=false;
            panel=Box(go.transform,new Vector2(248,204),new Vector2(-252,-135),new Color(.045f,.10f,.15f,.70f),true);
            badgeTexture=new Texture2D(64,64,TextureFormat.RGBA32,false) { wrapMode=TextureWrapMode.Clamp };
            var pixels=new Color32[64*64];
            for(int y=0;y<64;y++) for(int x=0;x<64;x++)
            {
                float edge=32f-Vector2.Distance(new Vector2(x,y),new Vector2(31.5f,31.5f));
                pixels[y*64+x]=new Color(1,1,1,Mathf.Clamp01(edge));
            }
            badgeTexture.SetPixels32(pixels); badgeTexture.Apply(false,true);
            badgeSprite=Sprite.Create(badgeTexture,new Rect(0,0,64,64),new Vector2(.5f,.5f));
            var background=panel.GetComponent<Image>();
            background.sprite=badgeSprite; background.type=Image.Type.Simple;
            stage=Box(panel,new Vector2(120,100),new Vector2(-49,12),Color.clear,false);
            stage.localScale=Vector3.one*.42f;
            var controls=new GameObject("Controls",typeof(RectTransform)).GetComponent<RectTransform>();
            controls.SetParent(panel,false); controls.anchoredPosition=new Vector2(49,12); controls.localScale=Vector3.one*.49f;
            BuildInput(controls);
            look=Picture(stage,"Look control",new Vector2(146,146));
            titleText=Label(panel,"",new Vector2(103,24),new Vector2(-49,-35),17,TextAnchor.MiddleCenter);
            bodyText=Label(panel,"",new Vector2(220,24),new Vector2(0,-58),15,TextAnchor.MiddleCenter);
            footerText=Label(panel,"",new Vector2(216,20),new Vector2(0,70),12,TextAnchor.MiddleCenter);
            footerText.color=CandyHudVisuals.Muted;
            check=Box(panel,new Vector2(21,21),new Vector2(0,39),Color.clear,false);
            var a=Box(check,new Vector2(4,10),new Vector2(-4,-2),CandyHudVisuals.Mint,false);
            a.localRotation=Quaternion.Euler(0,0,44);
            var b=Box(check,new Vector2(4,18),new Vector2(3,1),CandyHudVisuals.Mint,false);
            b.localRotation=Quaternion.Euler(0,0,-40);
            for(int i=0;i<confetti.Length;i++)
                confetti[i]=Box(panel,new Vector2(3,6),Vector2.zero,Color.HSVToRGB(i/(float)confetti.Length,.55f,1),false);
            pin=new GameObject("Course waypoint",typeof(LineRenderer)).transform;
            pin.SetParent(transform,false);
            var line=pin.GetComponent<LineRenderer>();
            line.useWorldSpace=false; line.loop=true; line.widthMultiplier=.044f; line.numCornerVertices=3;
            pinMaterial=new Material(Shader.Find("Sprites/Default")); line.sharedMaterial=pinMaterial;
            line.startColor=line.endColor=CandyHudVisuals.Mint;
            line.positionCount=23;
            line.SetPosition(0,Vector3.down*.29f);
            for(int i=1;i<23;i++)
            {
                float angle=Mathf.Lerp(-.7f,Mathf.PI+.7f,(i-1)/21f);
                line.SetPosition(i,new Vector3(Mathf.Cos(angle)*.17f,.10f+Mathf.Sin(angle)*.17f));
            }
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
