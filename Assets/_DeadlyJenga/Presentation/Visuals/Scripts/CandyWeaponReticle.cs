using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;
namespace DeadlyJenga.Presentation
{
    public sealed class CandyWeaponReticle:MonoBehaviour
    {
        CandyGunSights sights;
        Canvas canvas;Text glyph;Camera camera;bool vr;float nextQuery;Color color=Color.white;
        readonly RaycastHit[] hits=new RaycastHit[24];
        EquipmentKind sampledWeapon;
        float aimDepth;
        static readonly Color EnemyMarker = new Color(1,.23f,.15f);
        static readonly Color SurfaceMarker = new Color(.68f,1f,.86f);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen()=>GameEvents.SessionStarted+=go=>go.AddComponent<CandyWeaponReticle>();
        void OnDestroy(){if(canvas)Destroy(canvas.gameObject);}
        void LateUpdate()
        {
            if((Services.Session as ILobbyMatchVisitControls)?.VisitingLobby==true){if(canvas)canvas.enabled=false;return;}
            var session=Services.Session;var player=session?.Player;if(player==null){if(canvas)canvas.enabled=false;return;}var equipment=player.gameObject.GetComponent<IEquipmentControls>()?.Equipment;
            if(!sights)sights=GetComponent<CandyGunSights>();
            bool active=equipment?.drawn==true&&CandyGunSights.SupportsAim(equipment)&&
                !CandyDeathOverlay.GameplayHudHidden&&!session.MenuOpen&&!session.PlayingHand&&!player.InputSuspended&&!(sights&&sights.DrawsScopeOverlay);
            if(!canvas){var go=new GameObject("Weapon reticle",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));go.transform.SetParent(transform,false);canvas=go.GetComponent<Canvas>();canvas.sortingOrder=34;var text=new GameObject("Precision / spread reticle",typeof(RectTransform),typeof(Text));text.transform.SetParent(go.transform,false);glyph=text.GetComponent<Text>();glyph.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");glyph.alignment=TextAnchor.MiddleCenter;glyph.raycastTarget=false;glyph.rectTransform.sizeDelta=new Vector2(48,48);}
            if(camera!=session.ActiveCamera||vr!=session.IsVR){camera=session.ActiveCamera;vr=session.IsVR;CandyHudLayout.Configure(canvas,transform,camera,vr);}canvas.enabled=active;if(!active||!camera)return;
            bool spread=equipment.kind==EquipmentKind.RocketLauncher||equipment.kind==EquipmentKind.GrenadeLauncher||equipment.kind==EquipmentKind.Blaster||equipment.kind==EquipmentKind.PoweredArmor||equipment.kind==EquipmentKind.ChainGun||equipment.kind==EquipmentKind.DualUzi||equipment.kind==EquipmentKind.DualRifle&&equipment.shotgun||equipment.kind==EquipmentKind.StockPistol&&!equipment.shotgun;
            glyph.text=spread?"○":"+";glyph.fontSize=sights&&sights.Aiming?(spread?28:23):(spread?36:27);
            var aim=player.gameObject.GetComponent<IWeaponAim>()?.WeaponAim??new Pose(camera.transform.position,camera.transform.rotation);
            var specification = EquipmentSpecifications.Get(equipment.kind);
            // A lobbed projectile drops below the barrel line. Keep its direction cue without promising a straight impact.
            bool useContactDepth = specification.gravity <= .01f;
            if (Time.unscaledTime >= nextQuery || sampledWeapon != equipment.kind)
            {
                sampledWeapon = equipment.kind;
                nextQuery = Time.unscaledTime + .05f;
                SampleContact(aim, player.gameObject.GetComponent<IModeActor>(),
                    Mathf.Clamp(specification.range, 6f, 120f));
            }
            if (vr)
            {
                // Aim from the muzzle at the actual first contact range, then project into the stable HUD.
                var eye = camera.transform;
                float distance = useContactDepth ? Mathf.Max(.18f, aimDepth) : 12f;
                var target = aim.position + aim.rotation * Vector3.forward * distance;
                var line = new Ray(eye.position, target - eye.position);
                var plane = new Plane(eye.forward, canvas.transform.position);
                bool onHud = plane.Raycast(line, out float depth);
                var rect = (RectTransform)canvas.transform;
                var local = onHud ? rect.InverseTransformPoint(line.GetPoint(depth)) : Vector3.zero;
                glyph.enabled = onHud && rect.rect.Contains(local);
                glyph.rectTransform.anchoredPosition = local;
            }
            else
            {
                glyph.enabled = true;
                glyph.rectTransform.anchoredPosition = Vector2.zero;
            }
            glyph.color=Color.Lerp(glyph.color,color,1-Mathf.Exp(-20*Time.unscaledDeltaTime));
        }
        void SampleContact(Pose aim, IModeActor self, float range)
        {
            color = Color.white;
            aimDepth = range;
            int count = Physics.RaycastNonAlloc(aim.position, aim.rotation * Vector3.forward, hits, range,
                (1 << Layers.Block) | (1 << Layers.Surface) | (1 << Layers.Survivor) | 1, QueryTriggerInteraction.Collide);
            IModeActor target = null;
            if (count == hits.Length) return;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                var actor = hit.collider.GetComponentInParent<IModeActor>();
                if (self != null && (actor == self || hit.collider.transform.IsChildOf(self.gameObject.transform)) ||
                    hit.collider.isTrigger && actor == null || hit.distance >= aimDepth) continue;
                aimDepth = hit.distance;
                target = actor;
            }
            if (target != null && target.Alive && (self == null || self.Team < 0 || target.Team != self.Team))
                color = EnemyMarker;
            else if (target == null && aimDepth < range)
                color = SurfaceMarker;
        }
    }
}
