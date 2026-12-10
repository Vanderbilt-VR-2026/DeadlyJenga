using System.Collections.Generic;
using DeadlyJenga.Core;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CastlePrototype;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

namespace DeadlyJenga.Presentation
{
    public sealed partial class CandyEquipmentView:MonoBehaviour
    {
        sealed class WeaponReadout
        {
            static readonly Color Cream = new Color(1f, .95f, .84f);
            static readonly Color Amber = new Color(1f, .68f, .20f);
            static readonly Color Lavender = new Color(.75f, .64f, 1f);
            static readonly Color Dark = new Color(.10f, .08f, .17f, .86f);

            static readonly Color Hot = new Color(1f, .22f, .12f);

            readonly Image pill, modeBadge, reloadTrack, reloadFill, heatTrack, heatFill;
            readonly Image hintPlate;
            readonly Text value, mode, caption, hint;
            EquipmentKind lastKind;
            bool wasVisible, wasDrawn, lastAlternate, lastVr;
            float hintUntil, modeUntil;

            public WeaponReadout(RectTransform parent)
            {
                pill = Plate(parent, "Weapon readout", Dark);
                value = Label(pill.rectTransform, "Ammo or mode", 26, TextAnchor.MiddleCenter);
                modeBadge = Plate(pill.rectTransform, "Mode highlight", Lavender);
                Place(modeBadge.rectTransform, 58, 0, 96, 28);
                mode = Label(pill.rectTransform, "Firing mode", 17, TextAnchor.MiddleCenter);
                Place(mode.rectTransform, 58, 0, 90, 28);
                mode.resizeTextForBestFit = true;
                mode.resizeTextMinSize = 14;
                mode.resizeTextMaxSize = 17;
                caption = Label(pill.rectTransform, "Ammo status", 14, TextAnchor.MiddleCenter);
                Place(caption.rectTransform, 0, -14, 136, 20);
                caption.text = "LOW AMMO";
                caption.resizeTextForBestFit = true;
                caption.resizeTextMinSize = 10;
                caption.resizeTextMaxSize = 14;
                reloadTrack = Plate(pill.rectTransform, "Reload track", new Color(.35f, .30f, .50f));
                reloadFill = Plate(reloadTrack.rectTransform, "Reload progress", Amber);
                Place(reloadTrack.rectTransform, 0, -12, 142, 6);
                reloadFill.rectTransform.anchorMin = reloadFill.rectTransform.anchorMax = new Vector2(0, .5f);
                reloadFill.rectTransform.pivot = new Vector2(0, .5f);
                // Q98: the Chaingun shows heat as a bar, never as a count.
                heatTrack = Plate(pill.rectTransform, "Heat gauge", new Color(.35f, .30f, .50f));
                heatFill = Plate(heatTrack.rectTransform, "Heat gauge fill", Amber);
                Place(heatTrack.rectTransform, 0, -12, 142, 8);
                heatFill.rectTransform.anchorMin = heatFill.rectTransform.anchorMax = new Vector2(0, .5f);
                heatFill.rectTransform.pivot = new Vector2(0, .5f);
                heatTrack.enabled = heatFill.enabled = false;
                hintPlate = Plate(pill.rectTransform, "Weapon controls background", Dark);
                hint = Label(hintPlate.rectTransform, "Weapon controls", 16, TextAnchor.MiddleCenter);
                hint.resizeTextForBestFit = true;
                hint.resizeTextMinSize = 13;
                hint.resizeTextMaxSize = 16;
                hintPlate.gameObject.SetActive(false);
                pill.gameObject.SetActive(false);
            }

            public void Hide()
            {
                wasVisible = false;
                if (pill != null && pill.gameObject.activeSelf) pill.gameObject.SetActive(false);
            }

            public void OnPickup(EquipmentKind kind)
            {
                if (kind == lastKind) wasVisible = false;
            }

            public void Present(EquipmentState equipment, bool vr)
            {
                EquipmentKind kind = equipment?.kind ?? EquipmentKind.None;
                bool drawn = equipment?.drawn == true;
                bool alternate = equipment?.shotgun == true;
                float now = Time.unscaledTime;
                if (!wasVisible || kind != lastKind || drawn != wasDrawn || vr != lastVr)
                {
                    hintUntil = now + (drawn ? 4.5f : 2.25f);
                    modeUntil = 0;
                }
                else if (alternate != lastAlternate && drawn)
                {
                    modeUntil = now + .8f;
                    hintUntil = now + 4.5f;
                }
                wasVisible = true;
                lastKind = kind;
                wasDrawn = drawn;
                lastAlternate = alternate;
                lastVr = vr;

                bool isWeapon = kind >= EquipmentKind.Blaster && kind != EquipmentKind.PoweredArmor && kind != EquipmentKind.FlyingHand;
                pill.gameObject.SetActive(isWeapon && (drawn || now < hintUntil));
                if (!pill.gameObject.activeSelf) return;

                var spec = EquipmentSpecifications.Get(kind);
                string firingMode = Mode(kind, alternate);
                bool heatWeapon = kind == EquipmentKind.ChainGun;
                bool hasAmmo = !heatWeapon && spec.magazine > 0 && (!spec.melee || alternate);
                int rounds = Mathf.Clamp(equipment.magazineInitialized ? equipment.rounds : spec.magazine, 0, spec.magazine);
                bool reloading = !heatWeapon && drawn && spec.reloadSeconds > 0 && equipment.reloadRemaining > 0;
                bool venting = drawn && kind == EquipmentKind.Blaster && equipment.reloadRemaining > 0;
                bool empty = drawn && hasAmmo && rounds == 0 && !reloading;
                int handCapacity = spec.magazine / 2;
                int leftRounds = handCapacity - equipment.spikerLeftSpent;
                int rightRounds = handCapacity - equipment.spikerRightSpent;
                bool pairedAmmo = vr && kind == EquipmentKind.DualUzi && leftRounds >= 0 && rightRounds >= 0 &&
                    leftRounds <= handCapacity && rightRounds <= handCapacity && leftRounds + rightRounds == rounds;
                int currentAmmo = pairedAmmo ? Mathf.Min(leftRounds, rightRounds) : rounds;
                int ammoCapacity = pairedAmmo ? handCapacity : spec.magazine;
                bool low = drawn && hasAmmo && !reloading && rounds > 0 && rounds < spec.magazine &&
                    currentAmmo <= Mathf.CeilToInt(ammoCapacity * .15f);
                bool showMode = drawn && hasAmmo && !reloading && !empty && !low && firingMode.Length > 0;
                bool flashMode = now < modeUntil;
                value.fontSize = 26;
                value.color = empty || low ? Amber : Cream;
                float width = showMode ? 232 : 158;

                if (!drawn)
                {
                    value.fontSize = 17;
                    value.text = DrawButton(equipment, vr, vr ? null : MenuGamepad.Current) + "  DRAW";
                }
                else if (heatWeapon)
                {
                    // rounds is the host's spare heat capacity. While locked, the bar drains as the gun cools.
                    bool overheated = equipment.reloadRemaining > 0;
                    float heat = overheated && spec.reloadSeconds > 0
                        ? Mathf.Clamp01(equipment.reloadRemaining / spec.reloadSeconds)
                        : Mathf.Clamp01((float)(spec.magazine - rounds) / Mathf.Max(1, spec.magazine));
                    value.fontSize = 17;
                    value.color = overheated ? Hot : heat > .75f ? Amber : Cream;
                    value.text = overheated ? "OVERHEATED" : heat > .75f ? "HEAT  HIGH" : "HEAT";
                    width = 174;
                    heatFill.rectTransform.sizeDelta = new Vector2(142 * heat, 8);
                    heatFill.color = overheated ? Hot : Color.Lerp(Amber, Hot, Mathf.InverseLerp(.5f, 1, heat));
                }
                else if (reloading)
                {
                    value.fontSize = 17;
                    value.text = "RELOADING";
                    width = 174;
                    float progress = Mathf.Clamp01(1 - equipment.reloadRemaining / spec.reloadSeconds);
                    reloadFill.rectTransform.sizeDelta = new Vector2(142 * progress, 6);
                }
                else if (venting)
                {
                    value.fontSize = 17;
                    value.color = Amber;
                    value.text = "VENTING";
                }
                else if (empty)
                    value.text = "EMPTY";
                else if (hasAmmo)
                    value.text = pairedAmmo
                        ? "<size=16>L</size> " + leftRounds + "  <size=16>R</size> " + rightRounds
                        : rounds + "<size=19>/" + spec.magazine + "</size>";
                else
                {
                    if (firingMode.Length == 0 && now >= hintUntil)
                    {
                        pill.gameObject.SetActive(false);
                        return;
                    }
                    value.text = firingMode.Length > 0 ? firingMode : Name(kind);
                    value.fontSize = 17;
                    width = Mathf.Max(100, value.preferredWidth + 28);
                    if (flashMode) value.color = Lavender;
                }

                bool heatGauge = drawn && heatWeapon;
                float height = low || reloading || heatGauge ? 58 : 48;
                pill.rectTransform.sizeDelta = new Vector2(width, height);
                float rightEdge = vr ? 492 : 588;
                // Leave room for the first-use tablet hint below the XR weapon controls.
                pill.rectTransform.anchoredPosition = new Vector2(rightEdge - width * .5f, vr ? -150 : -225);
                Place(value.rectTransform, showMode ? -44 : 0, low || reloading || heatGauge ? 9 : 0, showMode ? 116 : width - 16, 32);
                reloadTrack.enabled = reloading;
                reloadFill.enabled = reloading;
                heatTrack.enabled = heatGauge;
                heatFill.enabled = heatGauge;
                caption.enabled = low;
                if (low)
                {
                    bool manual = ManualReload(equipment, spec);
                    caption.text = manual ? ReloadButton(equipment, spec, vr, vr ? null : MenuGamepad.Current) + " RELOAD" : "LOW AMMO";
                    Place(caption.rectTransform, 0, -14, width - 12, 20);
                }
                mode.enabled = showMode;
                modeBadge.enabled = showMode && flashMode;
                if (showMode)
                {
                    mode.text = firingMode;
                    mode.color = flashMode ? Dark : Lavender;
                }
                hintPlate.gameObject.SetActive(drawn && now < hintUntil);
                if (hintPlate.gameObject.activeSelf)
                {
                    hint.text = ControlHint(equipment, spec, vr);
                    float hintWidth = Mathf.Clamp(Mathf.CeilToInt(hint.preferredWidth) + 24, 130, 450);
                    float hintHeight = vr && spec.modeSwitch ? 42 : 28;
                    Place(hintPlate.rectTransform, (width - hintWidth) * .5f,
                        -(height + hintHeight) * .5f - 5, hintWidth, hintHeight);
                    Place(hint.rectTransform, 0, 0, hintWidth - 16, hintHeight - 4);
                }
            }

            static string DrawButton(EquipmentState equipment, bool vr, Gamepad pad) =>
                vr ? (equipment.leftHanded ? "Y" : "B") : pad?.buttonNorth.shortDisplayName ?? pad?.buttonNorth.displayName ?? "V";

            static string ControlHint(EquipmentState equipment, EquipmentSpecification spec, bool vr)
            {
                var pad = vr ? null : MenuGamepad.Current;
                string triggerButton = vr ? "Trigger" : pad?.rightTrigger.shortDisplayName ?? pad?.rightTrigger.displayName ?? "Click";
                string holdButton = !vr && pad == null ? "left click" : triggerButton;
                string action;
                if (equipment.kind == EquipmentKind.Chainsaw)
                    action = "Hold " + holdButton + (equipment.shotgun ? " to launch" : " to saw");
                else if (equipment.kind == EquipmentKind.ChainGun)
                    action = "Hold " + holdButton + " to fire, release to cool";
                else if (spec.charge > 0)
                    action = "Hold " + holdButton + " to fire";
                else if (vr && equipment.kind == EquipmentKind.DualUzi)
                    action = "Either trigger fires";
                else if (spec.melee && !(spec.modeSwitch && equipment.shotgun))
                    action = vr ? "Swing" : triggerButton + " swing";
                else
                    action = triggerButton + " fire";
                string controls = action + " · " + DrawButton(equipment, vr, pad) + " holster";
                if (ManualReload(equipment, spec))
                    controls += " · " + ReloadButton(equipment, spec, vr, pad) + " reload";
                if (spec.modeSwitch)
                    controls += vr
                        ? "\nMode · Off-hand trigger (two) / Grip + A/X (solo)"
                        : " · " + (pad?.rightShoulder.shortDisplayName ?? pad?.rightShoulder.displayName ?? "R") + " mode";
                return controls;
            }

            // Q24: weapons the player may reload early. The rocket launcher and chain gun reload by themselves.
            static bool ManualReload(EquipmentState equipment, EquipmentSpecification spec) =>
                equipment.kind != EquipmentKind.ChainGun && equipment.kind != EquipmentKind.Blaster &&
                equipment.kind != EquipmentKind.RocketLauncher && !equipment.builtIn &&
                spec.magazine > 0 && (!spec.melee || equipment.shotgun);

            // Matches CandyEquipment: off-hand A/X in VR, D-pad down on a gamepad, R (or U where R is mode) on keyboard.
            static string ReloadButton(EquipmentState equipment, EquipmentSpecification spec, bool vr, Gamepad pad) =>
                vr ? (equipment.leftHanded ? "A" : "X") : pad != null ? "D-PAD DOWN" : spec.modeSwitch ? "U" : "R";

            static string Mode(EquipmentKind kind, bool alternate) => kind switch
            {
                EquipmentKind.DualRifle => alternate ? "SHOTGUN" : "RIFLE",
                EquipmentKind.SheriffHammer => alternate ? "SCATTER" : "PRECISION",
                EquipmentKind.StockPistol => alternate ? "BURST" : "AUTO",
                EquipmentKind.Chainsaw => alternate ? "LAUNCH" : "SAW",
                EquipmentKind.LaserAxe => alternate ? "LIGHTNING" : "AXE",
                _ => ""
            };

            static Image Plate(RectTransform parent, string name, Color color)
            {
                var panel = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                panel.transform.SetParent(parent, false);
                panel.sprite = CandyHudVisuals.Pill;
                panel.type = Image.Type.Sliced;
                panel.pixelsPerUnitMultiplier = .45f;
                panel.color = color;
                panel.raycastTarget = false;
                return panel;
            }

            static Text Label(RectTransform parent, string name, int size, TextAnchor alignment)
            {
                var text = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                text.transform.SetParent(parent, false);
                text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                text.fontSize = size;
                text.fontStyle = FontStyle.Bold;
                text.alignment = alignment;
                text.color = Cream;
                text.raycastTarget = false;
                text.supportRichText = true;
                return text;
            }

            static void Place(RectTransform rect, float x, float y, float width, float height)
            {
                rect.anchoredPosition = new Vector2(x, y);
                rect.sizeDelta = new Vector2(width, height);
            }
        }

        sealed class PickupVisual
        {
            public Transform root, model, orb, innerOrb, outerOrb;
            public float orbRadius;
            public bool usesPickupIcon;
            public TextMesh label, labelShadow;
            public LineRenderer ring, beam;
            public EquipmentKind kind;
            public bool dropped;
            // Approved pickup look (weapon bubble, speed bolt, jump arrow). Classic = the old two-shell orb.
            public PickupLook look;
            public Transform fx, pad, core, spinA, spinB;
            public Quaternion tiltA, tiltB;
            public Renderer shell, padRenderer, coreRenderer;
            public int style = -1;
            public bool ready;
            public float expiresIn;
        }
        enum PickupLook { Classic, Weapon, Speed, Jump }
        readonly Dictionary<int,PickupVisual> pickups=new Dictionary<int,PickupVisual>();
        readonly HashSet<int> visible=new HashSet<int>();
        readonly List<int> removedPickups=new List<int>();
        Canvas canvas;Text status,receiptNotice;Image weaponOutline;Camera eye;bool vr;
        WeaponReadout weaponReadout;
        readonly CandyEquipmentActionCursor actionCursor=new CandyEquipmentActionCursor();
        IMatchRuntime actionMatch;
        System.Action<EquipmentActionFrame> onEquipmentAction;
        string localActor,receipt;
        float receiptUntil,dropReceiptAt=float.NegativeInfinity;
        static readonly Dictionary<EquipmentKind,Texture2D> outlines=new();
        public static Texture2D Outline(EquipmentKind kind)
        {
            if(outlines.TryGetValue(kind,out var cached))return cached;
            if(!EquipmentModelData.Parts.TryGetValue(kind,out var parts))return null;
            const int width=100,height=54;
            var vertices=new List<Vector2>();var indices=new List<int>();
            var min=new Vector2(float.PositiveInfinity,float.PositiveInfinity);var max=-min;
            foreach(var part in parts)
            {
                if(!part.mesh||!part.mesh.isReadable)continue;
                int start=vertices.Count;
                foreach(var vertex in part.mesh.vertices)
                {
                    var point=part.local.MultiplyPoint3x4(vertex);
                    var projected=new Vector2(point.z+point.x*.28f,point.y+point.x*.12f);
                    vertices.Add(projected);min=Vector2.Min(min,projected);max=Vector2.Max(max,projected);
                }
                foreach(int index in part.mesh.triangles)indices.Add(index+start);
            }
            if(vertices.Count==0)return null;
            var size=max-min;
            float scale=Mathf.Min((width-6)/Mathf.Max(.01f,size.x),(height-6)/Mathf.Max(.01f,size.y));
            var center=(min+max)*.5f;
            for(int i=0;i<vertices.Count;i++)vertices[i]=(vertices[i]-center)*scale+new Vector2(width,height)*.5f;
            var mask=new bool[width*height];
            for(int i=0;i+2<indices.Count;i+=3)
            {
                Vector2 a=vertices[indices[i]],b=vertices[indices[i+1]],c=vertices[indices[i+2]];
                float winding=Edge(a,b,c);
                if(Mathf.Abs(winding)<.0001f)continue;
                for(int y=Mathf.Max(1,Mathf.FloorToInt(Mathf.Min(a.y,b.y,c.y)));y<=Mathf.Min(height-2,Mathf.CeilToInt(Mathf.Max(a.y,b.y,c.y)));y++)
                for(int x=Mathf.Max(1,Mathf.FloorToInt(Mathf.Min(a.x,b.x,c.x)));x<=Mathf.Min(width-2,Mathf.CeilToInt(Mathf.Max(a.x,b.x,c.x)));x++)
                {
                    var point=new Vector2(x+.5f,y+.5f);
                    if(Edge(a,b,point)*winding>=0&&Edge(b,c,point)*winding>=0&&Edge(c,a,point)*winding>=0)
                        mask[y*width+x]=true;
                }
            }
            var pixels=new Color32[mask.Length];
            for(int y=1;y<height-1;y++)
            for(int x=1;x<width-1;x++)
            {
                int i=y*width+x;
                if(!mask[i])continue;
                bool edge=!mask[i-1]||!mask[i+1]||!mask[i-width]||!mask[i+width];
                pixels[i]=new Color32(255,255,255,edge?(byte)255:(byte)70);
            }
            var texture=new Texture2D(width,height,TextureFormat.RGBA32,false){name=kind+" outline",hideFlags=HideFlags.HideAndDontSave};
            texture.SetPixels32(pixels);texture.Apply(false,true);outlines[kind]=texture;
            return texture;
        }
        static float Edge(Vector2 a,Vector2 b,Vector2 p)=>(b.x-a.x)*(p.y-a.y)-(b.y-a.y)*(p.x-a.x);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen()=>GameEvents.SessionStarted+=go=>{if(!go.GetComponent<CandyEquipmentView>())go.AddComponent<CandyEquipmentView>();};
        public static string Name(EquipmentKind kind)
        {
            return EquipmentSpecifications.Get(kind).name;
        }
        void ReadEquipmentActions(IMatchRuntime match)
        {
            if(!ReferenceEquals(actionMatch,match)||localActor!=match.LocalActorId)
            {
                ClearPickupViews();
                actionMatch=match;
                localActor=match.LocalActorId;
                receipt=null;
                dropReceiptAt=float.NegativeInfinity;
                actionCursor.Baseline(match.Frame);
            }
            onEquipmentAction??=ShowEquipmentReceipt;
            actionCursor.Read(match.Frame,onEquipmentAction);
        }
        void ShowEquipmentReceipt(EquipmentActionFrame action)
        {
            var message = EquipmentReceipt(action, localActor);
            if (message == null) return;
            if (action.action is EquipmentAction.Pickup or EquipmentAction.Swap)
                weaponReadout?.OnPickup(action.kind);
            if(action.action==EquipmentAction.Swap&&Time.unscaledTime-dropReceiptAt<.12f)
                message += " · " + receipt;
            dropReceiptAt=action.action==EquipmentAction.Drop?Time.unscaledTime:float.NegativeInfinity;
            receipt = message;
            receiptUntil = Time.unscaledTime + 2.2f;
        }
        static void PhysicalControllers(out bool left, out bool right)
        {
            left = right = false;
            foreach (var device in InputSystem.devices)
            {
                if (!(device is XRController controller) || !controller.isTracked.isPressed
                    || controller.layout.IndexOf("HandInteraction", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                foreach (var usage in controller.usages)
                {
                    left |= usage == CommonUsages.LeftHand;
                    right |= usage == CommonUsages.RightHand;
                }
            }
        }

        public static string SwapInputHint(ISessionInfo session)
        {
            if (session?.IsVR != true)
            {
                var pad = Gamepad.current;
                int mode = PlayerPrefs.GetInt("DeadlyJenga.PreferredControlMode", 0);
                return pad != null && pad.enabled && mode is 0 or 4
                    ? "E / " + pad.buttonWest.displayName
                    : "E";
            }
            PhysicalControllers(out bool left, out bool right);
            var fingers=session.Player?.gameObject.GetComponent<IFingerTips>();
            bool hasBareHand=fingers!=null&&(!left&&fingers.TryIndexTip(true,out _)||
                !right&&fingers.TryIndexTip(false,out _));
            if(hasBareHand)return left||right?"Reach and squeeze grip or pinch":"Reach and pinch";
            return SwapInputHint(true, left, right);
        }

        internal static string SwapInputHint(bool vr, bool left, bool right)
        {
            if (!vr) return "E";
            if (!left && !right) return "Track a hand or controller to pick up";
            return "Reach and squeeze grip";
        }

        static string SuitInputHint(ISessionInfo session)
        {
            if (session?.IsVR != true) return SuitInputHint(false, false, false, false);
            PhysicalControllers(out bool left, out bool right);
            bool otherTracked = false;
            if (left != right)
            {
                var fingers = session.Player?.gameObject.GetComponent<IFingerTips>();
                otherTracked = fingers != null && fingers.TryIndexTip(!left, out _);
            }
            return SuitInputHint(true, left, right, otherTracked);
        }

        internal static string SuitInputHint(bool vr, bool left, bool right, bool otherTracked)
        {
            if (!vr) return "V: take off / land · WASD: fly\nQ / E: down / up · Left click: fire";
            if (!left && !right) return "Controller needed for flight and take off / land";
            string hint = "Flight stick: fly · Dominant grip: rise · Offhand grip: descend\nLeft Grip+Y / Right B: take off / land";
            hint += "\nEither trigger fires that palm";
            if (otherTracked) hint += " · Pinch with tracked hand to fire";
            return hint;
        }

        internal static string EquipmentReceipt(EquipmentActionFrame action, string actor)
        {
            if (action == null || string.IsNullOrEmpty(actor) || action.actor != actor) return null;
            if (action.action == EquipmentAction.Pickup) return "Picked up " + Name(action.kind);
            if (action.action == EquipmentAction.Swap) return "Equipped " + Name(action.kind);
            if (action.action == EquipmentAction.Drop) return "Dropped " + Name(action.kind);
            return null;
        }

        readonly EquipmentPickup trainingPickup=new EquipmentPickup { id=-1, station=true };
        void Update()
        {
            var match=MatchRuntime.Current;var session=Services.Session;
            if (session is ILobbyControls && PresentGiftShopCandy(session)) return;
            if (match?.Frame==null && session is ILobbyControls && session.Player!=null)
            {
                var source=session.Player.gameObject.GetComponent<ILobbyCombatPractice>() as IEquipmentPickupSource;
                if(source!=null && source.Kind!=EquipmentKind.None)
                {
                    trainingPickup.kind=source.Kind;
                    if(!pickups.TryGetValue(-1,out var pickup)) pickups[-1]=pickup=CreatePickup(trainingPickup.kind,false);
                    UpdatePickupModel(pickup);
                    trainingPickup.position=source.Position;
                    ShowPickup(pickup,trainingPickup,session,session.Player.gameObject.GetComponent<IEquipmentControls>()?.Equipment,false);
                    return;
                }
            }
            if(match?.Frame==null||session==null)
            {
                if(canvas)canvas.enabled=false;
                weaponReadout?.Hide();
                HidePickupTag();
                if(pickups.Count>0)ClearPickupViews();
                actionMatch=null;
                return;
            }
            ReadEquipmentActions(match);
            if(!canvas)
            {
                var go=new GameObject("Equipment HUD",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));go.transform.SetParent(transform,false);canvas=go.GetComponent<Canvas>();canvas.sortingOrder=35;
                weaponReadout = new WeaponReadout(go.GetComponent<RectTransform>());
                status=CandyHudCards.Create(go.GetComponent<RectTransform>(),"Equipped item",new Vector2(272,-217),new Vector2(360,75),16,TextAnchor.MiddleCenter);

                receiptNotice=CandyHudCards.Create(go.GetComponent<RectTransform>(),"Equipment receipt",
                    new Vector2(0,-89),new Vector2(530,42),16,TextAnchor.MiddleCenter);
                CandyHudCards.Badge(receiptNotice);
                weaponOutline=new GameObject("Weapon outline",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
                weaponOutline.transform.SetParent(status.transform.parent,false);
                weaponOutline.rectTransform.anchoredPosition=new Vector2(-140,0);
                weaponOutline.rectTransform.sizeDelta=new Vector2(58,36);
                weaponOutline.color=Color.white;
                weaponOutline.preserveAspect=true;
                weaponOutline.raycastTarget=false;
            }
            if(eye!=session.ActiveCamera||vr!=session.IsVR){eye=session.ActiveCamera;vr=session.IsVR;CandyHudLayout.Configure(canvas,transform,eye,vr);}
            var controls=session.Player?.gameObject.GetComponent<IEquipmentControls>();var equipment=controls?.Equipment;
            int pendingId=controls?.PendingPickup??0;
            var pending=pendingId>0?System.Array.Find(match.Frame.pickups,p=>p!=null&&p.id==pendingId&&p.availableIn<=0):null;
            bool visiting=(session as ILobbyMatchVisitControls)?.VisitingLobby==true;
            bool watching=(session.Demo as ISpectatorControls)?.Spectating==true;
            bool showReceipt=!string.IsNullOrEmpty(receipt)&&Time.unscaledTime<receiptUntil;
            canvas.enabled=eye&&eye.isActiveAndEnabled&&!CandyDeathOverlay.GameplayHudHidden&&!session.MenuOpen&&!EmoteWheel.IsOpen&&!CandyMatchHud.Expanded&&!visiting&&!watching&&
                ((!session.PlayingHand&&equipment!=null)||showReceipt);
            bool showPickup = canvas.enabled && !session.PlayingHand &&
                session.Player?.InputSuspended == false && match.Frame.phase == RoundPhase.Playing && pending != null;
            bool showPickupTag = false;
            if(showReceipt)
            {
                receiptNotice.text=receipt;
                CandyHudCards.Tint(receiptNotice,CandyHudVisuals.Peach,.52f);
            }
            CandyHudCards.Visible(receiptNotice,showReceipt);
            if (canvas.enabled && !session.PlayingHand) weaponReadout.Present(equipment, vr);
            else weaponReadout.Hide();
            bool suit = equipment?.kind == EquipmentKind.PoweredArmor;
            bool flyingHand = equipment?.kind == EquipmentKind.FlyingHand;
            if (suit || flyingHand)
            {
                CandyHudCards.Place(status, suit ? new Vector2(298,-244) : new Vector2(272,-217),
                    suit ? new Vector2(430,112) : new Vector2(360,75));
                status.text = suit ? "POWERED IRON SUIT · " + (equipment.drawn ? "FLIGHT ON" : "STANDBY") + "\n" + SuitInputHint(session)
                    : "Flying Hand   " + Mathf.CeilToInt(equipment.remaining) + "s";
                weaponOutline.sprite = CandyWeaponIcons.Get(equipment.kind, equipment.shotgun);
                weaponOutline.enabled = weaponOutline.sprite;
                status.rectTransform.offsetMin = new Vector2(weaponOutline.enabled ? 66 : 10, 4);
            }
            CandyHudCards.Visible(status, !session.PlayingHand && (suit || flyingHand));
            visible.Clear();
            foreach(var pickup in match.Frame.pickups)
            {
                if(pickup==null)continue;
                visible.Add(pickup.id);
                if(pickups.TryGetValue(pickup.id,out var view)&&view.kind!=pickup.kind)
                {
                    Destroy(view.root.gameObject);
                    pickups.Remove(pickup.id);
                    view=null;
                }
                if(view==null)
                {
                    view=CreatePickup(pickup.kind,!pickup.station&&pickup.availableIn>0);
                    pickups[pickup.id]=view;
                }
                UpdatePickupModel(view);
                bool focused = showPickup && pickup.id == pendingId;
                showPickupTag |= ShowPickup(view,pickup,session,equipment,focused);
            }
            if (!showPickupTag) HidePickupTag();
            removedPickups.Clear();
            foreach(var pair in pickups)
                if(!visible.Contains(pair.Key))
                {
                    if(match.Frame.phase==RoundPhase.Playing)PlayCollectBurst(pair.Value);
                    Destroy(pair.Value.root.gameObject);
                    removedPickups.Add(pair.Key);
                }
            foreach(int id in removedPickups)pickups.Remove(id);
        }

        void ClearPickupViews()
        {
            foreach(var view in pickups.Values)if(view.root)Destroy(view.root.gameObject);
            pickups.Clear();
        }

        void OnDisable()
        {
            if (canvas) canvas.enabled = false;
            weaponReadout?.Hide();
            HidePickupTag();
        }

        void OnDestroy()
        {
            if(canvas)Destroy(canvas.gameObject);
            DestroyPickupTag();
            ClearPickupViews();
            if(pickupMarkerMaterial)Destroy(pickupMarkerMaterial);
            if (weaponOrbMaterial) Destroy(weaponOrbMaterial);
            if (weaponOrbMesh) Destroy(weaponOrbMesh);
        }
    }
}
