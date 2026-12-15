using System;
using System.Linq;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;



namespace DeadlyJenga.CastlePrototype

{

    public sealed partial class IslandLobbyView

    {

        const int WardrobePageSize=12;
        static readonly string[] wardrobeCategories={"Skin","Hair","Headgear","Eyewear","Outfit","Back","Extras"};
        enum WardrobeSlot { Skin, Hair, Headgear, Eyewear, Outfit, Back, Extras }
        static readonly string[] cosmeticShadeLabels = { "Original", "Dark", "Match", "Light" };
        Text wardrobeCosmeticShadeLabel, desktopCosmeticShadeLabel;
        readonly RectTransform[] desktopCosmeticShadeButtons = new RectTransform[cosmeticShadeLabels.Length];
        readonly struct WardrobeItem
        {
            public readonly string name;
            public readonly AvatarAccessory accessory;
            public readonly AvatarClothing clothing;
            public readonly int style;
            public readonly bool armor;
            public WardrobeItem(string name,AvatarAccessory accessory=0,AvatarClothing clothing=0,int style=0,bool armor=false)
            {this.name=name;this.accessory=accessory;this.clothing=clothing;this.style=style;this.armor=armor;}
        }
        static readonly WardrobeItem[][] wardrobeItems=BuildWardrobeItems();
        int wardrobeCategory,wardrobePage;
        int WardrobePages=>(AvailableItems(wardrobeCategory).Length+WardrobePageSize-1)/WardrobePageSize;

        [Serializable]
        sealed class WardrobeCatalog
        {
            public AvatarAppearance[] skins, hair, headgear, eyewear, outfits, back, extras;
        }

        static WardrobeItem[][] BuildWardrobeItems()
        {
            var asset = Resources.Load<TextAsset>("WardrobeCatalog");
            var catalog = (asset ? JsonUtility.FromJson<WardrobeCatalog>(asset.text) : null) ?? new WardrobeCatalog();
            WardrobeItem[] Items(AvatarAppearance[] group, WardrobeSlot slot) =>
                (group ?? Array.Empty<AvatarAppearance>()).Select(item =>
                {
                    if (item.accessories != 0)
                        return new WardrobeItem(PrettyName(item.accessories.ToString()), accessory:item.accessories);
                    if (item.clothing != 0)
                        return new WardrobeItem(PrettyName(item.clothing.ToString()), clothing:item.clothing);
                    if (slot == WardrobeSlot.Skin)
                        return new WardrobeItem(PrettyName(item.skin.ToString()), style:(int)item.skin);
                    if (slot == WardrobeSlot.Hair)
                        return new WardrobeItem(PrettyName(item.hair.ToString()), style:(int)item.hair);
                    return new WardrobeItem(PrettyName(item.eyewear.ToString()), style:(int)item.eyewear);
                }).ToArray();
            return new[]
            {
                Items(catalog.skins,WardrobeSlot.Skin),
                Items(catalog.hair,WardrobeSlot.Hair),
                Items(catalog.headgear,WardrobeSlot.Headgear),
                Items(catalog.eyewear,WardrobeSlot.Eyewear),
                Items(catalog.outfits,WardrobeSlot.Outfit),
                Items(catalog.back,WardrobeSlot.Back),
                Items(catalog.extras,WardrobeSlot.Extras)
            };
        }

        Vector3 wardrobeCenter=new Vector3(0,.65f,-5.3f);
        const float WardrobeEnterRadius=1.25f, WardrobeExitRadius=1.65f;
        bool wardrobeVisited, wardrobeWaitingForFloor;

        readonly System.Collections.Generic.List<Tuple<RectTransform,Action>> wardrobeButtons=new System.Collections.Generic.List<Tuple<RectTransform,Action>>();

        RectTransform wardrobePanel,wardrobeDesktop;
        Image wardrobePadCursor;

        Camera wardrobeCamera, fittingCamera, fittingEye, fittingCameraCache;
        Quaternion originalFacing, fittingRotation, fittingTrackingBasis, fittingVisualRotation;
        Transform fittingVisual;
        readonly InputAction fittingStick = new InputAction("Wardrobe orbit", binding: "<XRController>{RightHand}/primary2DAxis");
        bool fittingStickHeld;
        float fittingHomeYaw, fittingGalleryDistance;
        const float FittingYawLimit = 60, FittingPitchDown = -7, FittingPitchUp = 60;
        const int FittingSolidMask = 1 | (1 << Layers.Surface) | (1 << Layers.Block);
        Vector3 fittingOrigin, trackingOrigin;
        Vector3 panelLocalPosition, panelLocalScale;
        Quaternion panelLocalRotation;
        bool originalEyeEnabled, fittingVr;
        int originalEyeMask;
        CameraClearFlags originalEyeClear;
        Color originalEyeBackground;
        Camera originalPanelViewer, originalPanelCamera;
        public bool InThirdPersonFitting => fittingCamera;
        GameObject fittingSign;
        const int FittingLayer = 31;
        readonly System.Collections.Generic.List<Renderer> fittingRenderers = new();
        readonly System.Collections.Generic.List<(GameObject node, int layer)> fittingGalleryLayers = new();
        readonly System.Collections.Generic.List<(GameObject node, int layer)> fittingLayers = new();

        void StartFittingView()
        {
            fittingEye = wardrobePlayer.ViewCamera;
            if (!fittingEye) return;
            fittingVr = wardrobePlayer.IsVR;
            var actor = wardrobePlayer.transform;
            originalFacing = actor.rotation;
            var outward = -transform.right;
            var facing = Quaternion.LookRotation(outward, Vector3.up);
            var landing = WardrobePosition;
            if (fittingVr)
            {
                // The showcase follows the tracked eye horizontally, including a room-scale offset.
                var eyeOffset = Quaternion.Inverse(originalFacing) * (fittingEye.transform.position - actor.position);
                landing -= Vector3.ProjectOnPlane(facing * eyeOffset, Vector3.up);
            }
            if (wardrobePlayer is ITeleportable mover &&
                Vector3.ProjectOnPlane(landing - actor.position, Vector3.up).sqrMagnitude > .000001f)
                mover.Teleport(landing, facing);
            else
                actor.rotation = facing;
            trackingOrigin = fittingEye.transform.position;
            var gaze = Vector3.ProjectOnPlane(fittingEye.transform.forward, Vector3.up);
            fittingTrackingBasis = Quaternion.Inverse(Quaternion.LookRotation(gaze.sqrMagnitude > .001f ? gaze : outward));
            fittingStickHeld = false;
            // Look in from the open plaza, with the avatar facing the camera.
            fittingHomeYaw = Quaternion.LookRotation(-outward).eulerAngles.y;
            wardrobeOrbit.Reset(fittingHomeYaw, 2.65f);
            wardrobeOrbit.Pitch = 5;
            if (fittingVr) fittingStick.Enable();
            if (!fittingCameraCache)
            {
                var go = new GameObject("Wardrobe third-person scene camera");
                go.transform.SetParent(transform, false);
                fittingCameraCache = go.AddComponent<Camera>();
            }
            fittingCamera = fittingCameraCache;
            fittingCamera.CopyFrom(fittingEye);
            fittingCamera.enabled = true;
            fittingCamera.targetTexture = null;
            fittingCamera.cullingMask = fittingEye.cullingMask | (1 << FittingLayer);
            fittingCamera.nearClipPlane = Mathf.Max(.035f, fittingEye.nearClipPlane);
            fittingCamera.fieldOfView = 57;
            fittingCamera.GetUniversalAdditionalCameraData().allowXRRendering = fittingVr;
            originalEyeEnabled = fittingEye.enabled;
            originalEyeMask = fittingEye.cullingMask;
            originalEyeClear = fittingEye.clearFlags;
            originalEyeBackground = fittingEye.backgroundColor;
            if (fittingVr)
            {
                // Q105: the headset camera stays enabled and tracked (controller rays and the HUD are
                // measured from it) but draws nothing; the third-person camera draws over it.
                fittingEye.cullingMask = 0;
                fittingEye.clearFlags = CameraClearFlags.SolidColor;
                fittingEye.backgroundColor = Color.black;
                fittingCamera.depth = fittingEye.depth + 1;
            }
            else fittingEye.enabled = false;
            UpdateFittingOrbit();
            UpdateFittingCamera();
            if (fittingVr)
            {
                panelLocalPosition = wardrobePanel.localPosition;
                panelLocalRotation = wardrobePanel.localRotation;
                panelLocalScale = wardrobePanel.localScale;
                wardrobePanel.localScale = Vector3.one * .00077f;
                var galleryCanvas = wardrobePanel.GetComponent<Canvas>();
                originalPanelCamera = galleryCanvas.worldCamera;
                galleryCanvas.worldCamera = fittingCamera;
                foreach (var node in wardrobePanel.GetComponentsInChildren<Transform>(true))
                {
                    fittingGalleryLayers.Add((node.gameObject, node.gameObject.layer));
                    node.gameObject.layer = FittingLayer;
                }
                PlaceFittingGallery();
                // Q105: the panel shows its face to the camera that draws it. Judged from the eye (which
                // stands behind the panel here) the face turned itself invisible.
                var faces = wardrobePanel.GetComponent<LobbyTerminalFaces>();
                if (faces) { originalPanelViewer = faces.Viewer; faces.Viewer = fittingCamera; }
            }
            if (fittingSign) fittingSign.SetActive(false);
            Application.onBeforeRender += UpdateFittingCamera;
            RenderPipelineManager.beginCameraRendering += BeginFittingRender;
            RenderPipelineManager.endCameraRendering += EndFittingRender;
        }

        void UpdateFittingCamera()
        {
            if (!fittingCamera || !fittingEye) return;
            if (fittingVr)
            {
                var trackedPosition = fittingOrigin + fittingRotation * (fittingEye.transform.position - trackingOrigin);
                trackedPosition.y = Mathf.Max(trackedPosition.y, wardrobePlayer.transform.position.y + .16f);
                trackedPosition = FitAgainstRoom(fittingOrigin, trackedPosition, .09f);
                fittingCamera.transform.SetPositionAndRotation(trackedPosition, fittingRotation * fittingEye.transform.rotation);
            }
            else fittingCamera.transform.SetPositionAndRotation(fittingOrigin, fittingRotation);
        }

        void UpdateWardrobeOrbit()
        {
            if (!fittingCamera || !inputFocused) return;
            if (fittingVr)
            {
                Vector2 stick = fittingStick.ReadValue<Vector2>();
                if (stick.magnitude < .33f) fittingStickHeld = false;
                if (!fittingStickHeld && stick.magnitude > .67f)
                {
                    fittingStickHeld = true;
                    if (Mathf.Abs(stick.x) >= Mathf.Abs(stick.y)) wardrobeOrbit.Yaw += Mathf.Sign(stick.x) * 30;
                    else wardrobeOrbit.Pitch += Mathf.Sign(stick.y) * 10;
                }
            }
            else
            {
                var mouse = Mouse.current;
                bool previewSide = mouse != null && mouse.position.ReadValue().x < Screen.width * .5f &&
                    !wardrobeButtons.Any(button => button.Item1.gameObject.activeInHierarchy &&
                        RectTransformUtility.RectangleContainsScreenPoint(button.Item1, mouse.position.ReadValue()));
                wardrobeOrbit.ReadDesktop(previewSide);
                if (MenuGamepad.Current is Gamepad pad && !MenuGamepad.UsingPointer)
                    wardrobeOrbit.ApplyStick(pad.rightStick.ReadValue());
            }

            UpdateFittingOrbit();
            UpdateFittingCamera();
            if (fittingVr) PlaceFittingGallery();
        }

        void UpdateFittingOrbit()
        {
            wardrobeOrbit.Yaw = fittingHomeYaw + Mathf.Clamp(Mathf.DeltaAngle(fittingHomeYaw, wardrobeOrbit.Yaw),
                -FittingYawLimit, FittingYawLimit);
            wardrobeOrbit.Pitch = Mathf.Clamp(wardrobeOrbit.Pitch, FittingPitchDown, FittingPitchUp);

            var feet = WardrobePosition;
            feet.y = wardrobePlayer.transform.position.y;
            var target = feet + Vector3.up * .66f;
            var aim = Quaternion.Euler(wardrobeOrbit.Pitch, wardrobeOrbit.Yaw, 0);
            float distance = fittingVr ? 2.65f : Mathf.Clamp(wardrobeOrbit.Distance, 2.8f, 4.2f);
            var desired = target - aim * Vector3.forward * distance + aim * Vector3.right * .67f;
            desired.y = Mathf.Max(desired.y, feet.y + .19f);
            fittingOrigin = FitAgainstRoom(target, desired, .16f);
            fittingGalleryDistance = Mathf.Clamp(Vector3.Dot(target - fittingOrigin, aim * Vector3.forward) * .56f, .51f, 1.43f);
            fittingGalleryFacing = aim;
            fittingRotation = fittingVr ? aim * fittingTrackingBasis : aim;
        }

        static Vector3 FitAgainstRoom(Vector3 start, Vector3 desired, float radius)
        {
            var delta = desired - start;
            float length = delta.magnitude;
            if (length < .01f) return desired;
            var direction = delta / length;
            if (Physics.SphereCast(start, radius, direction, out var hit, length, FittingSolidMask, QueryTriggerInteraction.Ignore))
                return start + direction * Mathf.Max(0, hit.distance - .045f);
            return desired;
        }

        Quaternion fittingGalleryFacing;

        void PlaceFittingGallery()
        {
            // Keep the same angular size and separation even when a wall shortens the orbit.
            float scale = fittingGalleryDistance / 1.43f;
            var offset = new Vector3(.51f * scale, .02f, fittingGalleryDistance);
            wardrobePanel.localScale = Vector3.one * (.00077f * scale);
            wardrobePanel.SetPositionAndRotation(fittingOrigin + fittingGalleryFacing * offset, fittingGalleryFacing);
        }

        void BeginFittingRender(ScriptableRenderContext context, Camera cam)
        {
            if (cam != fittingCamera) return;
            var visual = wardrobePlayer?.gameObject.GetComponent<IModeActor>()?.Visual;
            if (visual && visual != wardrobePlayer.transform)
            {
                // Showcase follows the player’s tracked heading; turn only the fitting camera’s avatar.
                fittingVisual = visual;
                fittingVisualRotation = visual.rotation;
                visual.rotation = Quaternion.Euler(0, fittingHomeYaw + 180, 0);
                fittingRenderers.Clear();
                visual.GetComponentsInChildren(false, fittingRenderers);
                foreach (var renderer in fittingRenderers) MoveToFittingLayer(renderer.gameObject);
            }
            if (!fittingVr) return;
            if (lobbyAimBeam) MoveToFittingLayer(lobbyAimBeam.gameObject);
            if (lobbyAimDot) MoveToFittingLayer(lobbyAimDot.gameObject);
        }

        void MoveToFittingLayer(GameObject node)
        {
            if (node.layer == FittingLayer) return;
            fittingLayers.Add((node, node.layer));
            node.layer = FittingLayer;
        }

        void EndFittingRender(ScriptableRenderContext context, Camera cam)
        {
            if (cam != fittingCamera) return;
            if (fittingVisual) fittingVisual.rotation = fittingVisualRotation;
            fittingVisual = null;
            foreach (var saved in fittingLayers)
                if (saved.node) saved.node.layer = saved.layer;
            fittingLayers.Clear();
        }

        void EndFittingView()
        {
            if (!fittingCamera) return;
            fittingStick.Disable();
            Application.onBeforeRender -= UpdateFittingCamera;
            RenderPipelineManager.beginCameraRendering -= BeginFittingRender;
            RenderPipelineManager.endCameraRendering -= EndFittingRender;
            EndFittingRender(default, fittingCamera);
            if (fittingEye)
            {
                fittingEye.enabled = originalEyeEnabled;
                fittingEye.cullingMask = originalEyeMask;
                fittingEye.clearFlags = originalEyeClear;
                fittingEye.backgroundColor = originalEyeBackground;
            }
            if (NetworkActors.Alive(wardrobePlayer)) wardrobePlayer.transform.rotation = originalFacing;
            if (fittingVr && wardrobePanel)
            {
                wardrobePanel.SetLocalPositionAndRotation(panelLocalPosition, panelLocalRotation);
                wardrobePanel.localScale = panelLocalScale;
                wardrobePanel.GetComponent<Canvas>().worldCamera = originalPanelCamera;
                foreach (var saved in fittingGalleryLayers)
                    if (saved.node) saved.node.layer = saved.layer;
                var faces = wardrobePanel.GetComponent<LobbyTerminalFaces>();
                if (faces) faces.Viewer = originalPanelViewer ? originalPanelViewer : fittingEye;
            }
            fittingGalleryLayers.Clear();
            if (fittingSign) fittingSign.SetActive(true);
            fittingCamera.enabled=false;
            fittingEye = null;
            fittingCamera=null;
        }
        readonly System.Collections.Generic.List<Renderer> wardrobeRenderers=new System.Collections.Generic.List<Renderer>();
        readonly System.Collections.Generic.List<int> wardrobeLayers=new System.Collections.Generic.List<int>();

        RenderTexture wardrobeTexture;

        Material wardrobeMaterial;

        IAvatarAppearance wardrobeAvatar;
        RectTransform fallbackWardrobeMirror;
        int wardrobeDragDevice;
        Vector2 wardrobeDragPoint;
        bool desktopWardrobeDrag;
        RectTransform WardrobeMirror=>marinaMirror?marinaMirror:fallbackWardrobeMirror;

        IPlayableCharacter wardrobePlayer;

        IAvatarShowcase wardrobeShowcase;

        bool wardrobeWasShowcasing;
        IAvatarInspectionPose wardrobePose;
        bool wardrobeWasNeutral;
        bool wardrobePivotReady;
        int wardrobeFramingReadyAt;
        bool wardrobeGeometryDirty;
        readonly WardrobeFraming.GeometrySampler wardrobeGeometry=new WardrobeFraming.GeometrySampler();
        Vector3 wardrobePivotOffset;
        float wardrobeFitDistance;

        bool wardrobeOpen,wardrobePaused;

        CursorLockMode wardrobeCursor;

        bool wardrobeCursorVisible;

        readonly CandyOrbitView wardrobeOrbit = new CandyOrbitView();

        RectTransform wardrobePreview;

        AvatarAppearance wardrobeLastAppearance;
        AvatarWardrobeResolution wardrobeResolution;
        int wardrobeLastCategory=-1,wardrobeLastPage=-1;
        Text wardrobeStatus,desktopWardrobeStatus;

        public bool WardrobeOpen=>wardrobeOpen;

        public Vector3 WardrobePosition=>transform.TransformPoint(wardrobeCenter);



        void BuildWardrobe()

        {

            wardrobeMaterial=new Material(Resources.Load<Material>("CandyUtilityGlow")){color=new Color(.2f,1,.85f)};

            var pod=new GameObject("Visual - wardrobe pod");pod.transform.SetParent(transform,false);pod.transform.position=WardrobePosition;

            var ring=pod.AddComponent<LineRenderer>();ring.sharedMaterial=wardrobeMaterial;ring.useWorldSpace=false;ring.loop=true;ring.widthMultiplier=.035f;ring.positionCount=48;

            for(int i=0;i<48;i++){float a=i*Mathf.PI*2/48;ring.SetPosition(i,new Vector3(Mathf.Cos(a)*.9f,0,Mathf.Sin(a)*.9f));}

            for(int side=-1;side<=1;side+=2)

            {

                var go=new GameObject("Pod arch");go.transform.SetParent(pod.transform,false);var line=go.AddComponent<LineRenderer>();line.sharedMaterial=wardrobeMaterial;line.useWorldSpace=false;line.widthMultiplier=.05f;line.positionCount=3;

                line.SetPositions(new[]{new Vector3(side*.9f,0,.4f),new Vector3(side*.9f,2.4f,.4f),new Vector3(0,2.65f,.4f)});

            }

            wardrobePanel=Terminal("Wardrobe",WardrobePosition+new Vector3(.7f,1.65f,1.35f),25,new Vector2(1120,910),CandyHudVisuals.Mint);
            for(int category=0;category<wardrobeCategories.Length;category++)
            {
                int selected=category;
                var tab=Add(wardrobePanel,"wardrobe-category-"+category,()=>wardrobeCategories[selected],260,
                    ()=>SetWardrobeCategory(selected),()=>wardrobeOpen && CanChooseWardrobeCategory(selected),(category-3)*150,142,54);
                tab.selected=()=>wardrobeCategory==selected;
                CandyStyle(tab);
            }
            wardrobeCosmeticShadeLabel=Label(wardrobePanel,"Cosmetic shade",211,21,168,34);
            wardrobeCosmeticShadeLabel.rectTransform.anchoredPosition=new Vector2(-419,211);
            for(int i=0;i<cosmeticShadeLabels.Length;i++)
            {
                var shade=(AvatarHairShade)i;
                string label=cosmeticShadeLabels[i];
                var choice=Add(wardrobePanel,"wardrobe-cosmetic-shade-"+i,()=>label,211,
                    ()=>SetCosmeticShade(shade),()=>wardrobeOpen,(i-1.5f)*163,153,34,CanChooseCosmeticShade);
                choice.selected=()=>wardrobeAvatar?.Appearance.hairShade==shade;
                CandyStyle(choice);
            }
            for(int i=0;i<WardrobePageSize;i++)
            {
                int item=i;
                var choice=Add(wardrobePanel,"wardrobe-"+i,()=>ItemName(item),162-(i/2)*66,
                    ()=>ChooseWardrobeEntry(item),()=>wardrobeOpen,i%2==0?-263:263,506,56,()=>HasWardrobeItem(item));
                choice.selected=()=>HasWardrobeItem(item)&&IsEquipped(wardrobeResolution.effective,(WardrobeSlot)wardrobeCategory,ItemAt(item));
                CandyStyle(choice);
                wardrobeItemButtons[i]=choice.button.transform;
            }
            CandyStyle(Add(wardrobePanel,"wardrobe-clear",()=>"Previous",-240,()=>ChangeWardrobePage(-1),()=>wardrobePage>0,-263,250,48,()=>CanChooseWardrobeItems()&&WardrobePages>1));
            CandyStyle(Add(wardrobePanel,"wardrobe-reset",()=>"Next",-240,()=>ChangeWardrobePage(1),()=>wardrobePage+1<WardrobePages,263,250,48,()=>CanChooseWardrobeItems()&&WardrobePages>1));
            wardrobePageLabel=Label(wardrobePanel,"",-240,23,240,48);
            CandyStyle(Add(wardrobePanel,"wardrobe-player-name",()=>"Player name: "+(DeadlyJenga.Presentation.NearbyRoomUi.Controls?.PlayerName??"Player"),-315,()=>{SetWardrobeOpen(false);DeadlyJenga.Presentation.NearbyRoomUi.OpenProfile();},()=>wardrobeOpen,0,1032,56));
            wardrobeStatus=Label(wardrobePanel,"",-309,24,1020,62);
            CandyStyle(Add(wardrobePanel,"wardrobe-clear-look",()=>"Reset outfit",-389,ClearAccessories,()=>wardrobeOpen,-263,506,62));
            var done=Add(wardrobePanel,"wardrobe-open",()=>"Done",-389,()=>SetWardrobeOpen(false),()=>wardrobeOpen,263,506,62);
            CandyStyle(done);CandyPrimary(done);

            wardrobeTexture=new RenderTexture(768,768,24){name="Wardrobe third person preview"};
            var mirror=new GameObject("Wardrobe mirror preview",typeof(RectTransform),typeof(Canvas),typeof(RawImage));
            mirror.transform.SetParent(transform,false);
            fallbackWardrobeMirror=(RectTransform)mirror.transform;
            fallbackWardrobeMirror.SetPositionAndRotation(WardrobePosition+new Vector3(-1.55f,1.65f,1.2f),Quaternion.Euler(0,-52,0));
            fallbackWardrobeMirror.localScale=Vector3.one*.0022f;
            fallbackWardrobeMirror.sizeDelta=new Vector2(670,670);
            mirror.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;
            var raw=mirror.GetComponent<RawImage>();raw.texture=wardrobeTexture;raw.raycastTarget=false;
            BuildMirrorRotateIcon(fallbackWardrobeMirror,-275,95);
            mirror.SetActive(false);

            var cameraObject=new GameObject("Visual - wardrobe camera");cameraObject.transform.SetParent(transform,false);wardrobeCamera=cameraObject.AddComponent<Camera>();wardrobeCamera.enabled=false;wardrobeCamera.targetTexture=wardrobeTexture;wardrobeCamera.fieldOfView=44;wardrobeCamera.nearClipPlane=.05f;wardrobeCamera.farClipPlane=60;wardrobeCamera.cullingMask=1<<31;wardrobeCamera.clearFlags=CameraClearFlags.SolidColor;wardrobeCamera.backgroundColor=new Color(.07f,.045f,.12f);wardrobeCamera.GetUniversalAdditionalCameraData().allowXRRendering=false;

            foreach(var t in wardrobePanel.GetComponentsInChildren<Transform>(true))t.gameObject.layer=5;
            wardrobePanel.gameObject.SetActive(false);
            var rear=transform.Cast<Transform>().FirstOrDefault(child=>child.name=="Wardrobe / readable back");
            if(rear)rear.gameObject.SetActive(false);
            PolishWardrobeLayout(false);

        }

        IAvatarAppearance AppearanceTarget()=>Player?.gameObject.GetComponent<IAvatarAppearance>()??Player?.gameObject.GetComponentInChildren<IAvatarAppearance>();

        Text wardrobePageLabel;
        WardrobeItem[][] fittedItems;
        AvatarSkin fittedSkin;

        WardrobeItem[] AvailableItems(int category)
        {
            var skin = wardrobeAvatar?.Appearance.skin ?? AvatarSkin.Default;
            if (category == (int)WardrobeSlot.Skin || skin == AvatarSkin.Default ||
                wardrobeAvatar is not IAvatarWardrobePreview preview) return wardrobeItems[category];
            if (fittedItems == null || fittedSkin != skin)
            {
                fittedItems = new WardrobeItem[wardrobeItems.Length][];
                fittedSkin = skin;
            }
            if (fittedItems[category] != null) return fittedItems[category];
            var slot = (WardrobeSlot)category;
            return fittedItems[category] = wardrobeItems[category].Where(item =>
            {
                if (item.clothing != 0 || item.armor) return false;
                var look = SetItem(new AvatarAppearance { skin = skin }, slot, item, true);
                return IsEquipped(preview.EvaluateAppearance(look).effective, slot, item);
            }).ToArray();
        }

        bool CanChooseWardrobeCategory(int category) => wardrobeAvatar != null &&
            (category == (int)WardrobeSlot.Skin || wardrobeAvatar.Appearance.skin == AvatarSkin.Default ||
                (!wardrobeAvatar.Appearance.poweredArmor && category != (int)WardrobeSlot.Outfit && AvailableItems(category).Length > 0));
        bool CanChooseWardrobeItems() => CanChooseWardrobeCategory(wardrobeCategory);
        bool HasWardrobeItem(int slot) => CanChooseWardrobeItems() && wardrobePage*WardrobePageSize+slot < AvailableItems(wardrobeCategory).Length;
        WardrobeItem ItemAt(int slot) => AvailableItems(wardrobeCategory)[wardrobePage*WardrobePageSize+slot];
        string ItemName(int index)
        {
            if(!HasWardrobeItem(index))return "";
            var item=ItemAt(index);
            var slot=(WardrobeSlot)wardrobeCategory;
            bool hidden=IsEquipped(wardrobeAvatar.Appearance,slot,item)&&!IsEquipped(wardrobeResolution.effective,slot,item);
            return hidden?$"{item.name} (hidden)":item.name;
        }

        static string PrettyName(string name)=>System.Text.RegularExpressions.Regex.Replace(
            name=="HoneyBear"?"WinnieThePooh":name=="Sailor"?"Popeye":name=="RagDoll"?"RaggedyAnn":name=="Reindeer"?"Rudolph":name,
            "([a-z])([A-Z])","$1 $2");

        static bool IsEquipped(AvatarAppearance value,WardrobeSlot slot,WardrobeItem item)
        {
            if(item.accessory!=0)return (value.accessories&item.accessory)!=0;
            if(item.clothing!=0)return (value.clothing&item.clothing)!=0;
            if(item.armor)return value.poweredArmor;
            return slot==WardrobeSlot.Skin?(int)value.skin==item.style:
                slot==WardrobeSlot.Hair?(int)value.hair==item.style:(int)VisibleEyewear(value.eyewear)==item.style;
        }
        static AvatarEyewear VisibleEyewear(AvatarEyewear eyewear)=>eyewear switch
        {
            AvatarEyewear.SkiGoggles or AvatarEyewear.VRVisor=>AvatarEyewear.Visor,
            AvatarEyewear.SafetyGoggles or AvatarEyewear.RoundSunglasses or AvatarEyewear.HalfMoon=>AvatarEyewear.Round,
            _=>eyewear
        };
        static AvatarAppearance SetItem(AvatarAppearance value,WardrobeSlot slot,WardrobeItem item,bool equip)
        {
            if(slot==WardrobeSlot.Skin){value.skin=(AvatarSkin)item.style;return value;}
            if (value.skin != AvatarSkin.Default && (item.clothing != 0 || item.armor)) return value;
            if(!equip)
            {
                value.accessories&=~item.accessory;
                value.clothing&=~item.clothing;
                if(slot==WardrobeSlot.Hair&&item.accessory==0)value.hair=AvatarHair.None;
                if(slot==WardrobeSlot.Eyewear&&item.accessory==0)value.eyewear=AvatarEyewear.None;
                if(item.armor)value.poweredArmor=false;
                return value;
            }
            if(slot==WardrobeSlot.Hair)value.hair=AvatarHair.None;
            if(slot==WardrobeSlot.Eyewear)value.eyewear=AvatarEyewear.None;
            const AvatarClothing otherOuterLayers = AvatarClothing.MonkRobe | AvatarClothing.Tuxedo |
                AvatarClothing.BomberJacket | AvatarClothing.SailorShirt | AvatarClothing.PufferVest;
            if (item.clothing == AvatarClothing.Hoodie) value.clothing &= ~otherOuterLayers;
            if (slot == WardrobeSlot.Outfit)
            {
                value.poweredArmor = false;
                if ((item.clothing & otherOuterLayers) != 0) value.clothing &= ~AvatarClothing.Hoodie;
            }
            foreach(var other in wardrobeItems[(int)slot])
            {
                value.accessories&=~other.accessory;
                if (value.skin == AvatarSkin.Default) value.clothing&=~other.clothing;
            }
            value.accessories|=item.accessory;
            value.clothing|=item.clothing;
            if(item.armor)value.poweredArmor=true;
            if(slot==WardrobeSlot.Hair&&item.accessory==0)value.hair=(AvatarHair)item.style;
            if(slot==WardrobeSlot.Eyewear&&item.accessory==0)value.eyewear=(AvatarEyewear)item.style;
            return value;
        }
        void SetWardrobeCategory(int category)
        {
            if (!CanChooseWardrobeCategory(category)) return;
            wardrobeCategory=category;wardrobePage=0;RefreshWardrobeLabels();
        }
        void ChangeWardrobePage(int delta){if(!CanChooseWardrobeItems())return;wardrobePage=Mathf.Clamp(wardrobePage+delta,0,WardrobePages-1);RefreshWardrobeLabels();}
        bool ChooseWardrobeEntry(int index)
        {
            if(!wardrobeOpen||index<0||index>=WardrobePageSize||!HasWardrobeItem(index))return false;
            EquipWardrobeItem((WardrobeSlot)wardrobeCategory,ItemAt(index));
            return true;
        }
        void EquipWardrobeItem(WardrobeSlot slot,WardrobeItem item)
        {
            var value=wardrobeAvatar.Appearance;
            wardrobeAvatar.ApplyAppearance(SetItem(value,slot,item,!IsEquipped(value,slot,item)));
            RefreshWardrobeLabels();
        }

        bool CanChooseCosmeticShade() => wardrobeAvatar != null && !wardrobeAvatar.Appearance.poweredArmor;

        void SetCosmeticShade(AvatarHairShade shade)
        {
            if (!wardrobeOpen || !CanChooseCosmeticShade()) return;
            var look = wardrobeAvatar.Appearance;
            if (look.hairShade == shade) return;
            look.hairShade = shade;
            wardrobeAvatar.ApplyAppearance(look);
            RefreshWardrobeLabels();
        }
        public bool ToggleAccessory(int index)
        {
            if(!wardrobeOpen||!CanChooseCosmeticShade()||index<0||index>=12)return false;
            var accessory=(AvatarAccessory)(1u<<index);
            for(int i=0;i<wardrobeItems.Length;i++)
            {
                foreach(var item in AvailableItems(i))
                {
                    if(item.accessory!=accessory)continue;
                    EquipWardrobeItem((WardrobeSlot)i,item);
                    return true;
                }
            }
            return false;
        }

        void ClearAccessories(){if(wardrobeAvatar==null)return;wardrobeAvatar.ApplyAppearance(default);RefreshWardrobeLabels();}

        float DistanceToWardrobe()
        {
            var location=Player.IsVR&&Player.ViewCamera?Player.ViewCamera.transform.position:Player.transform.position;
            var offset=location-WardrobePosition;
            return new Vector2(offset.x,offset.z).magnitude;
        }
        public void SetWardrobeOpen(bool open)

        {

            if (!open) wardrobeWaitingForFloor = false;
            if(open==wardrobeOpen)return;

            if(open)

            {

                if(!NetworkActors.Alive(Player)||DistanceToWardrobe()>WardrobeEnterRadius)return;
                if (UsesMayhemMarina && Player is IMovementState { Grounded: false })
                {
                    wardrobeWaitingForFloor = true;
                    return;
                }
                wardrobeWaitingForFloor = false;
                wardrobeAvatar=AppearanceTarget();if(wardrobeAvatar==null)return;

                ReleaseFollowView();
                wardrobePlayer=Player;wardrobePaused=Player.InputSuspended;wardrobeCursor=Cursor.lockState;wardrobeCursorVisible=Cursor.visible;ResetWardrobeView();

                wardrobeOpen=true;wardrobeVisited=true;wardrobeLastCategory=-1;wardrobeResetUntil=0;Player.InputSuspended=true;

                wardrobeShowcase=Player.gameObject.GetComponent<IAvatarShowcase>();

                if(wardrobeShowcase!=null){wardrobeWasShowcasing=wardrobeShowcase.Showcasing;wardrobeShowcase.Showcasing=true;}
                wardrobePose=Player.gameObject.GetComponent<IAvatarInspectionPose>();
                if(wardrobePose!=null){wardrobeWasNeutral=wardrobePose.NeutralInspection;wardrobePose.NeutralInspection=true;}

                // Q14 had kept VR in first person because the fitting camera switched the eye camera off
                // and the controller rays stopped reaching the panel. Q105: VR uses the third-person view
                // too; the eye camera stays on (drawing nothing) and Update maps the rays into the view.
                if(UsesMayhemMarina)StartFittingView();
                if(!Player.IsVR){Cursor.lockState=CursorLockMode.None;Cursor.visible=true;BuildDesktopWardrobe();}

                wardrobePanel.gameObject.SetActive(Player.IsVR);
                fallbackWardrobeMirror.gameObject.SetActive(Player.IsVR&&!marinaMirror);
                // In the Marina lobby the wardrobe stays on its tablet stand; elsewhere it floats beside the player.
                if(Player.IsVR&&!UsesMayhemMarina)PlaceVrWardrobe();
                RefreshWardrobeLabels();
                PresentWardrobe();

            }

            else

            {

                EndFittingView();
                wardrobeOpen=false;portraitReady=false;wardrobeDragDevice=0;desktopWardrobeDrag=false;
                if(fallbackWardrobeMirror)fallbackWardrobeMirror.gameObject.SetActive(false);
                if(wardrobePanel)wardrobePanel.gameObject.SetActive(false);

                if(wardrobeShowcase!=null&&NetworkActors.Alive(wardrobePlayer))wardrobeShowcase.Showcasing=wardrobeWasShowcasing;

                wardrobeShowcase=null;
                if(wardrobePose!=null&&NetworkActors.Alive(wardrobePlayer))wardrobePose.NeutralInspection=wardrobeWasNeutral;
                wardrobePose=null;wardrobePivotReady=false;wardrobeFitDistance=0;

                if(NetworkActors.Alive(wardrobePlayer))wardrobePlayer.InputSuspended=wardrobePaused;

                if(wardrobeDesktop){wardrobeDesktop.gameObject.SetActive(false);Destroy(wardrobeDesktop.gameObject);wardrobeDesktop=null;}

                wardrobeButtons.Clear();Cursor.lockState=wardrobeCursor;Cursor.visible=wardrobeCursorVisible;wardrobeAvatar=null;wardrobePlayer=null;

            }

        }

        void BuildDesktopWardrobe()
        {
            wardrobeLastCategory=-1;
            var go=new GameObject("Visual - wardrobe desktop",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(Image));
            go.transform.SetParent(transform,false);
            wardrobeDesktop=go.GetComponent<RectTransform>();
            var canvas=go.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=1000;
            var scaler=go.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1280,800);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            go.GetComponent<Image>().color=fittingCamera?Color.clear:CandyHudVisuals.Ink;

            var preview=new GameObject("Wardrobe mirror",typeof(RectTransform),typeof(RawImage));
            preview.transform.SetParent(wardrobeDesktop,false);
            var raw=preview.GetComponent<RawImage>();raw.texture=wardrobeTexture;raw.raycastTarget=false;
            wardrobePreview=raw.rectTransform;wardrobePreview.sizeDelta=new Vector2(530,530);wardrobePreview.anchoredPosition=new Vector2(-315,15);
            BuildMirrorRotateIcon(wardrobePreview,-221,70);
            if(fittingCamera)preview.SetActive(false);

            var panel=new GameObject("Options",typeof(RectTransform)).GetComponent<RectTransform>();
            panel.SetParent(wardrobeDesktop,false);panel.anchoredPosition=new Vector2(305,0);panel.sizeDelta=new Vector2(590,760);
            if(fittingCamera)panel.gameObject.AddComponent<Image>().color=CandyHudVisuals.Ink;
            Label(panel,"Wardrobe",312,44,570,64).fontStyle=FontStyle.Bold;
            for(int i=0;i<wardrobeCategories.Length;i++)
            {
                int category=i;
                DesktopButton(panel,wardrobeCategories[i],242,(i-3)*82,79,46,()=>SetWardrobeCategory(category),"Category "+i);
            }
            desktopCosmeticShadeLabel=Label(panel,"Cosmetic shade",202,15,102,30);
            desktopCosmeticShadeLabel.rectTransform.anchoredPosition=new Vector2(-240,202);
            for(int i=0;i<cosmeticShadeLabels.Length;i++)
            {
                var shade=(AvatarHairShade)i;
                desktopCosmeticShadeButtons[i]=DesktopButton(panel,cosmeticShadeLabels[i],202,-137+i*108,102,32,
                    ()=>SetCosmeticShade(shade),"Cosmetic shade "+i);
            }
            for(int i=0;i<WardrobePageSize;i++)
            {
                int item=i;
                DesktopButton(panel,ItemName(i),155-i/2*56,i%2==0?-145:145,277,49,()=>ChooseWardrobeEntry(item),"Accessory "+i);
            }
            DesktopButton(panel,"Previous",-192,-145,180,46,()=>ChangeWardrobePage(-1),"Previous category");
            DesktopButton(panel,"Next",-192,145,180,46,()=>ChangeWardrobePage(1),"Next category");
            desktopPageLabel=Label(panel,"",-192,21,110,46);
            desktopWardrobeStatus=Label(panel,"",-254,22,560,70);
            DesktopButton(panel,"Reset outfit",-327,-145,277,54,ClearAccessories,"Clear");
            var done=DesktopButton(panel,"Done",-327,145,277,54,()=>SetWardrobeOpen(false),"Done");
            done.GetComponent<Image>().color=CandyHudVisuals.Mint;
            done.GetComponentInChildren<Text>().color=CandyHudVisuals.Ink;
            PolishWardrobeLayout(true);
        }

        // VR: put the mirror straight ahead and the controls just beside it, both facing the player,
        // so choosing items and checking the result need only a small glance instead of a neck turn.
        void PlaceVrWardrobe()
        {
            var eye=Player.ViewCamera;if(!eye||!wardrobePanel)return;
            var head=eye.transform.position;
            var mirror=WardrobeMirror;
            var ahead=mirror&&marinaMirror?mirror.position-head:eye.transform.forward;
            ahead.y=0;if(ahead.sqrMagnitude<.0001f)ahead=Vector3.forward;ahead.Normalize();
            if(!marinaMirror&&fallbackWardrobeMirror)
            {
                var mirrorPoint=head+Quaternion.Euler(0,-14,0)*ahead*1.55f+Vector3.down*.1f;
                fallbackWardrobeMirror.SetPositionAndRotation(mirrorPoint,Quaternion.LookRotation(mirrorPoint-head));
            }
            var side=Quaternion.Euler(0,30,0)*ahead;
            var panelPoint=head+side*1.3f+Vector3.down*.28f;
            wardrobePanel.SetPositionAndRotation(panelPoint,Quaternion.LookRotation(panelPoint-head));
            wardrobePanel.localScale=Vector3.one*.00105f;
        }
        void BuildMirrorRotateIcon(RectTransform mirror,float y,float size)
        {
            var badge=CandyPanel(mirror,"Mirror rotation",0,y-size*.1f,size,size*.65f,CandyHudVisuals.Ink);
            CandyIcon(badge,LobbyTerminalGlyph.Symbol.Rotate,0,0,size*.68f,CandyHudVisuals.Mint);
        }

        RectTransform DesktopButton(RectTransform parent,string title,float y,float x,float width,float height,Action action,string name)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(Image));
            go.transform.SetParent(parent,false);
            var rect=go.GetComponent<RectTransform>();rect.sizeDelta=new Vector2(width,height);rect.anchoredPosition=new Vector2(x,y);
            var image=go.GetComponent<Image>();image.sprite=CandyHudVisuals.Pill;image.type=Image.Type.Sliced;image.color=CandyHudVisuals.Card;
            Label(rect,title,0,23,width-8,height-6);
            var feedback=go.AddComponent<Outline>();feedback.effectDistance=new Vector2(3,-3);feedback.effectColor=CandyHudVisuals.Mint;feedback.enabled=false;
            wardrobeButtons.Add(Tuple.Create(rect,action));
            return rect;
        }

        Text desktopPageLabel;
        void RefreshWardrobeLabels()
        {
            if(wardrobeAvatar==null)return;
            if (!CanChooseWardrobeCategory(wardrobeCategory)) { wardrobeCategory = 0; wardrobePage = 0; }
            wardrobePage = Mathf.Clamp(wardrobePage, 0, Mathf.Max(0, WardrobePages - 1));
            RefreshWardrobeLayout();
            bool showItems=CanChooseWardrobeItems();
            string page=showItems&&WardrobePages>1?$"{wardrobePage+1} / {WardrobePages}":"";
            wardrobePageLabel.text=page;
            var current=wardrobeAvatar.Appearance;
            bool showCosmeticShade=CanChooseCosmeticShade();
            wardrobeCosmeticShadeLabel.gameObject.SetActive(showCosmeticShade);
            if(wardrobeLastCategory==wardrobeCategory&&wardrobeLastPage==wardrobePage&&wardrobeLastAppearance.Equals(current))return;
            if(wardrobeLastCategory<0||!wardrobeLastAppearance.Equals(current))InvalidateWardrobeGeometry();
            wardrobeLastCategory=wardrobeCategory;wardrobeLastPage=wardrobePage;wardrobeLastAppearance=current;
            RefreshWardrobeThumbs();
            wardrobeResolution=(wardrobeAvatar as IAvatarWardrobePreview)?.EvaluateAppearance(current)
                ??new AvatarWardrobeResolution{effective=current};
            bool hasHiddenItems=wardrobeResolution.hiddenHair||wardrobeResolution.hiddenAccessories!=0||
                wardrobeResolution.hiddenClothing!=0||wardrobeResolution.effective.eyewear!=current.eyewear;
            wardrobeStatus.text=hasHiddenItems||current.skin!=AvatarSkin.Default?wardrobeResolution.reason:"";
            if(!wardrobeDesktop)return;
            desktopCosmeticShadeLabel.gameObject.SetActive(showCosmeticShade);
            for(int i=0;i<desktopCosmeticShadeButtons.Length;i++)
            {
                var button=desktopCosmeticShadeButtons[i];
                button.gameObject.SetActive(showCosmeticShade);
                if(showCosmeticShade)Paint(button,(AvatarHairShade)i==current.hairShade);
            }
            desktopWardrobeStatus.text=wardrobeStatus.text;
            var options=wardrobeDesktop.Find("Options");
            desktopPageLabel.text=page;
            options.Find("Previous category").gameObject.SetActive(showItems&&wardrobePage>0);
            options.Find("Next category").gameObject.SetActive(showItems&&wardrobePage+1<WardrobePages);
            for (int i = 0; i < wardrobeCategories.Length; i++)
            {
                var tab = options.Find("Category " + i);
                bool enabled = CanChooseWardrobeCategory(i);
                Paint(tab, wardrobeCategory == i);
                var image = tab.GetComponent<Image>();
                image.raycastTarget = enabled;
                if (!enabled)
                {
                    image.color = new Color(.14f, .15f, .21f, 1);
                    tab.GetComponentInChildren<Text>().color = new Color(.61f, .63f, .69f, 1);
                }
            }
            for(int i=0;i<WardrobePageSize;i++)
            {
                var button=options.Find("Accessory "+i);
                bool shown=HasWardrobeItem(i);
                button.gameObject.SetActive(shown);
                if(!shown)continue;
                button.GetComponentInChildren<Text>().text=ItemName(i);
                Paint(button,IsEquipped(wardrobeResolution.effective,(WardrobeSlot)wardrobeCategory,ItemAt(i)));
            }

            static void Paint(Transform button,bool selected)
            {
                button.GetComponent<Image>().color=selected?CandyHudVisuals.Mint:CandyHudVisuals.Card;
                button.GetComponentInChildren<Text>().color=selected?CandyHudVisuals.Ink:Color.white;
            }
        }

        RawImage lobbyPortrait;
        Text lobbyPortraitName;
        bool portraitReady;
        AvatarAppearance portraitAppearance;
        string portraitName;
        float nextPortraitCheck;
        LobbyParticipant LocalPortraitIdentity=>Details?.Participants.FirstOrDefault(p=>p.id==Details.LocalParticipantId);
        void BuildLobbyPortrait()
        {
            lobbyPortraitName=Label(hostStation,"My avatar",294,24,190,48);
            lobbyPortraitName.rectTransform.anchoredPosition=new Vector2(-312,294);lobbyPortraitName.alignment=TextAnchor.MiddleLeft;lobbyPortraitName.resizeTextForBestFit=true;lobbyPortraitName.resizeTextMinSize=16;lobbyPortraitName.resizeTextMaxSize=24;
            var image=new GameObject("Your portrait",typeof(RectTransform),typeof(RawImage));
            image.transform.SetParent(hostStation,false);
            lobbyPortrait=image.GetComponent<RawImage>();
            lobbyPortrait.raycastTarget=false;
            lobbyPortrait.rectTransform.sizeDelta=new Vector2(60,60);
            lobbyPortrait.rectTransform.anchoredPosition=new Vector2(-452,294);
        }
        void RefreshLobbyPortrait()
        {
            if(!lobbyPortrait||!wardrobeTexture||wardrobeOpen||Time.unscaledTime<nextPortraitCheck)return;
            nextPortraitCheck=Time.unscaledTime+.5f;
            var avatar=AppearanceTarget();var identity=LocalPortraitIdentity;
            if(avatar==null||!NetworkActors.Alive(Player)||identity==null)return;
            var appearance=avatar.Appearance;
            if(portraitReady&&portraitAppearance.Equals(appearance)&&portraitName==identity.displayName)return;
            var previousPlayer=wardrobePlayer;wardrobePlayer=Player;
            try
            {
                PresentWardrobe(true);
                lobbyPortrait.texture=wardrobeTexture;portraitAppearance=appearance;
                portraitName=identity.displayName;lobbyPortraitName.text=portraitName;portraitReady=true;
            }
            finally{wardrobePlayer=previousPlayer;}
        }
        bool UpdateWardrobe()

        {

            if(wardrobePadCursor)wardrobePadCursor.gameObject.SetActive(false);
            if(!wardrobePanel)return false;

            float distance=DistanceToWardrobe();
            if(distance>WardrobeExitRadius)wardrobeVisited=false;
            if (wardrobeWaitingForFloor)
            {
                if (lobby.CodeFocused || distance > WardrobeEnterRadius || !NetworkActors.Alive(Player))
                    wardrobeWaitingForFloor = false;
                else if (Player is not IMovementState { Grounded: false })
                    SetWardrobeOpen(true);
            }
            if(!wardrobeOpen&&!wardrobeVisited&&distance<=(UsesMayhemMarina ? .79f : WardrobeEnterRadius)&&!lobby.CodeFocused)
                SetWardrobeOpen(true);
            if(!wardrobeOpen)return false;
            if(Player.IsVR&&(Player.MenuPressed||wardrobeCancel?.WasPressedThisFrame()==true)){SetWardrobeOpen(false);return true;}
            if(Keyboard.current?.escapeKey.wasPressedThisFrame==true||!Player.IsVR&&MenuGamepad.Cancel){SetWardrobeOpen(false);return true;}

            if(!ReferenceEquals(Player,wardrobePlayer)||distance>WardrobeExitRadius||(fittingCamera&&Player.IsVR!=fittingVr)){SetWardrobeOpen(false);return false;}

            UpdateWardrobeOrbit();
            RefreshWardrobeLabels();
            if(Player.IsVR){PresentWardrobe();return false;}
            if(Keyboard.current?.fKey.wasPressedThisFrame==true){SetWardrobeOpen(false);return true;}
            var mouse=Mouse.current;
            bool pad=MenuGamepad.UsingPointer;
            if(mouse!=null||pad)
            {
                var point=pad?MenuGamepad.Position:mouse.position.ReadValue();
                if(pad&&wardrobeDesktop&&RectTransformUtility.ScreenPointToLocalPointInRectangle(wardrobeDesktop,point,null,out var localPoint))
                {
                    if(!wardrobePadCursor)wardrobePadCursor=MenuAim.CreateReticle(wardrobeDesktop);
                    MenuGamepad.PresentPointer(wardrobePadCursor,localPoint);
                }
                bool pressed=pad?MenuGamepad.Pressed:mouse.leftButton.wasPressedThisFrame;
                PaintWardrobePointer(point,pressed);
                if(pressed)
                {
                    desktopWardrobeDrag=!fittingCamera&&wardrobePreview&&RectTransformUtility.RectangleContainsScreenPoint(wardrobePreview,point,null);
                    if(!desktopWardrobeDrag)
                        foreach(var button in wardrobeButtons)
                            if(button.Item1.gameObject.activeInHierarchy&&button.Item1.GetComponent<Image>().raycastTarget&&
                                RectTransformUtility.RectangleContainsScreenPoint(button.Item1,point,null))
                            {button.Item2();break;}
                }
                if(!(pad?MenuGamepad.Held:mouse.leftButton.isPressed))desktopWardrobeDrag=false;
                if(desktopWardrobeDrag)
                {
                    var delta=pad?(MenuGamepad.Current.leftStick.ReadValue()+MenuGamepad.Current.rightStick.ReadValue())*Time.unscaledDeltaTime*600:mouse.delta.ReadValue();
                    wardrobeOrbit.Yaw+=delta.x*.25f;
                    wardrobeOrbit.Pitch-=delta.y*.2f;
                }
            }
            if(wardrobeOpen)PresentWardrobe();
            return true;
        }

        void PaintWardrobePointer(Vector2 point,bool pressed)
        {
            foreach(var button in wardrobeButtons)
            {
                var rect=button.Item1;
                if(!rect)continue;
                var rim=rect.GetComponent<Outline>();
                if(!rim)continue;
                bool hover=rect.gameObject.activeInHierarchy&&rect.GetComponent<Image>().raycastTarget&&
                    RectTransformUtility.RectangleContainsScreenPoint(rect,point,null);
                rim.enabled=hover;
                rim.effectColor=pressed?CandyHudVisuals.Peach:CandyHudVisuals.Mint;
            }
        }

        float WardrobePanelHit(Ray ray,float range)
        {
            float controls=MenuPointer.PanelHit(ray,wardrobePanel,range);
            float mirror=MenuPointer.PanelHit(ray,WardrobeMirror,range);
            return mirror>0&&(controls<=0||mirror<controls)?mirror:controls;
        }
        bool BeginWardrobeDrag(MenuPointer.Sample input)
        {
            if(!wardrobeOpen||!input.Pressed||input.Device==0)return false;
            var mirror=WardrobeMirror;
            float hit=MenuPointer.PanelHit(input.Ray,mirror);
            if(hit<=0)return false;
            float controls=MenuPointer.PanelHit(input.Ray,wardrobePanel);
            if(controls>0&&controls<hit)return false;
            wardrobeDragDevice=input.Device;
            wardrobeDragPoint=MirrorDragPoint(mirror,input.Ray.GetPoint(hit));
            return true;
        }
        bool UpdateWardrobeDrag(Camera eye)
        {
            if(wardrobeDragDevice==0)return false;
            if(!wardrobeOpen||!MenuPointer.TryReadDevice(eye,wardrobeDragDevice,out var input)||!input.Held)
            {wardrobeDragDevice=0;return false;}
            var mirror=WardrobeMirror;
            if(!mirror||!new Plane(mirror.forward,mirror.position).Raycast(input.Ray,out float hit)||hit>MenuPointer.PanelRange)return true;
            var point=MirrorDragPoint(mirror,input.Ray.GetPoint(hit));
            var delta=point-wardrobeDragPoint;
            wardrobeDragPoint=point;
            wardrobeOrbit.Yaw+=delta.x*210;
            wardrobeOrbit.Pitch-=delta.y*100;
            return true;
        }
        static Vector2 MirrorDragPoint(RectTransform mirror,Vector3 point)
        {
            var local=mirror.InverseTransformPoint(point);
            return new Vector2(Mathf.Clamp(local.x/mirror.rect.width,-1,1),Mathf.Clamp(local.y/mirror.rect.height,-1,1));
        }

        void PresentLobbyPortrait()
        {
            if(!wardrobeCamera||!NetworkActors.Alive(wardrobePlayer))return;
            var visual=wardrobePlayer.gameObject.GetComponent<IModeActor>()?.Visual;if(!visual)return;
            var eye=wardrobePlayer.ViewCamera;var feet=wardrobePlayer.transform.position;
            float height=eye?Mathf.Clamp(eye.transform.position.y-feet.y,.7f,2.8f):1.6f;
            float yaw=eye?eye.transform.eulerAngles.y:wardrobePlayer.transform.eulerAngles.y;
            var rotation=Quaternion.Euler(0,yaw+180,0);
            var target=new Vector3(eye?eye.transform.position.x:feet.x,feet.y+height*.91f,eye?eye.transform.position.z:feet.z);
            var position=target-rotation*Vector3.forward*(height*.77f);
            var renderers=visual.GetComponentsInChildren<Renderer>(false);
            var layers=new int[renderers.Length];var hidden=new bool[renderers.Length];
            for(int i=0;i<renderers.Length;i++)
            {layers[i]=renderers[i].gameObject.layer;hidden[i]=renderers[i].forceRenderingOff;}
            var previousPosition=wardrobeCamera.transform.position;var previousRotation=wardrobeCamera.transform.rotation;
            try
            {
                for(int i=0;i<renderers.Length;i++)
                {renderers[i].gameObject.layer=31;renderers[i].forceRenderingOff=false;}
                wardrobeCamera.transform.SetPositionAndRotation(position,rotation);
                wardrobeCamera.Render();
            }
            finally
            {
                for(int i=renderers.Length-1;i>=0;i--)if(renderers[i])
                {renderers[i].gameObject.layer=layers[i];renderers[i].forceRenderingOff=hidden[i];}
                if(wardrobeCamera)wardrobeCamera.transform.SetPositionAndRotation(previousPosition,previousRotation);
            }
        }

        void PresentWardrobe(bool portrait=false)

        {
            if(portrait){PresentLobbyPortrait();return;}
            if(fittingCamera){UpdateFittingCamera();return;}

            if(!wardrobeCamera||!NetworkActors.Alive(wardrobePlayer))return;

            var eye=wardrobePlayer.ViewCamera;var feet=wardrobePlayer.transform.position;float height=eye?Mathf.Clamp(eye.transform.position.y-feet.y,.7f,2.8f):1.6f;

            var target=new Vector3(eye?eye.transform.position.x:feet.x,feet.y+height*.58f,eye?eye.transform.position.z:feet.z);

            var visual=wardrobePlayer.gameObject.GetComponent<IModeActor>()?.Visual;if(!visual)return;
            wardrobeRenderers.Clear();wardrobeLayers.Clear();visual.GetComponentsInChildren(false,wardrobeRenderers);
            if (wardrobeGeometryDirty && Time.frameCount >= wardrobeFramingReadyAt)
            {
                wardrobeGeometry.Refresh(wardrobeRenderers);
                wardrobeGeometryDirty=false;
            }
            Bounds bounds = default;
            bool fitted = !wardrobeGeometryDirty && wardrobeGeometry.TryBounds(wardrobeRenderers, out bounds, out _);
            if(fitted)
            {
                // Some skinned meshes can bake to only part of the visible avatar. Always fit
                // the neutral body between the player's feet and just above their eye line.
                var bodyCenter=new Vector3(target.x,feet.y+height*.58f,target.z);
                var bodyEnvelope=new Bounds(bodyCenter,new Vector3(height*.72f,height*1.24f,height*.52f));
                bounds.Encapsulate(bodyEnvelope);
                if(!wardrobePivotReady&&Time.frameCount>=wardrobeFramingReadyAt)
                {wardrobePivotOffset=bounds.center-feet;wardrobePivotReady=true;}
                target=wardrobePivotReady?feet+wardrobePivotOffset:bounds.center;
            }
            var position=wardrobeOrbit.Position(target,fitted?1:height,out var rotation);
            if(fitted)
            {
                float aspect=(float)wardrobeTexture.width/wardrobeTexture.height;
                float required=WardrobeFraming.RequiredDistance(bounds,target,rotation,wardrobeCamera.fieldOfView,aspect,wardrobeCamera.nearClipPlane,out float minimum);
                if(required>wardrobeFitDistance||wardrobeFitDistance<=0)wardrobeFitDistance=required;
                else wardrobeFitDistance=Mathf.Lerp(wardrobeFitDistance,required,1-Mathf.Exp(-12*Time.unscaledDeltaTime));
                float zoom=Vector3.Distance(position,target)/2.15f;
                float distance=Mathf.Max(minimum,wardrobeFitDistance*zoom);
                position=target-rotation*Vector3.forward*distance;
                wardrobeCamera.farClipPlane=Mathf.Max(60,distance+Vector3.Distance(bounds.center,target)+bounds.extents.magnitude+1);
            }
            wardrobeCamera.transform.SetPositionAndRotation(position,rotation);
            try
            {
                foreach(var renderer in wardrobeRenderers){wardrobeLayers.Add(renderer.gameObject.layer);renderer.gameObject.layer=31;}
                wardrobeCamera.Render();
            }
            finally
            {
                for(int i=wardrobeLayers.Count-1;i>=0;i--)if(wardrobeRenderers[i])wardrobeRenderers[i].gameObject.layer=wardrobeLayers[i];
            }

        }

        void InvalidateWardrobeGeometry()
        {
            wardrobeGeometryDirty=true;
            wardrobeFramingReadyAt=Time.frameCount+2;
        }

        void ResetWardrobeView()
        {
            wardrobePivotReady=false;wardrobeFitDistance=0;
            InvalidateWardrobeGeometry();
            if (fittingCamera)
            {
                wardrobeOrbit.Reset(Quaternion.LookRotation(transform.right).eulerAngles.y, 2.65f);
                wardrobeOrbit.Pitch = 5;
            }
            else wardrobeOrbit.Reset((Player?.ViewCamera?Player.ViewCamera.transform.eulerAngles.y:0)+180,2.15f);
        }

        void OnDisable(){ReleaseFollowView();SetWardrobeOpen(false);if(lobbyAimBeam)lobbyAimBeam.enabled=false;if(lobbyAimDot)lobbyAimDot.gameObject.SetActive(false);}

        void DisposeWardrobe()

        {

            SetWardrobeOpen(false);fittingStick.Dispose();wardrobeGeometry.Dispose();if(fittingCameraCache)Destroy(fittingCameraCache.gameObject);if(wardrobeCamera)Destroy(wardrobeCamera.gameObject);if(wardrobeTexture){wardrobeTexture.Release();Destroy(wardrobeTexture);}if(wardrobeMaterial)Destroy(wardrobeMaterial);

        }

    }

}

