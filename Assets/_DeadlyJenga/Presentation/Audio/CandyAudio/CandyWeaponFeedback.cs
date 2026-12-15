using System;
using DeadlyJenga.Core;
using UnityEngine;
using DeadlyJenga.Presentation;

namespace DeadlyJenga.CandyAudio
{
    // One cursor per observer. Joining establishes a baseline instead of replaying old action history.
    public sealed class CandyEquipmentActionCursor
    {
        string epoch;int sequence;bool initialized;
        public void Baseline(MatchFrame frame)
        {epoch=frame?.equipmentEpoch;sequence=frame?.equipmentSequence??0;initialized=frame!=null;}
        public void Read(MatchFrame frame,Action<EquipmentActionFrame> receive)
        {
            if(frame==null)return;
            if(!initialized){Baseline(frame);return;}
            if(frame.equipmentEpoch!=epoch){Baseline(frame);return;}
            if(frame.equipmentSequence<=sequence)return;
            foreach(var item in frame.equipmentActions??Array.Empty<EquipmentActionFrame>())
                if(item!=null&&item.id>sequence&&item.id<=frame.equipmentSequence&&item.remaining>0)receive(item);
            sequence=frame.equipmentSequence;
        }
    }
    [DefaultExecutionOrder(350)]
    public sealed class CandyWeaponFeedback : MonoBehaviour
    {
        readonly CandyEquipmentActionCursor cursor=new CandyEquipmentActionCursor();
        IMatchRuntime runtime;CandyBulletTrails trails;
        ILobbyControls lobby;
        ILobbyCombatPracticeActions practice;
        CandyMeleeFeedback practiceMelee;
        CandyBarbedBatFeedback practiceBat;
        CandyPlasmaView practicePlasma;
        public int ConsumedActions {get;private set;}
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen()
        {
            GameEvents.SessionStarted += Attach;
            GameEvents.LobbyStarted += Attach;
        }
        static void Attach(GameObject host)
        {
            if (!host.GetComponent<CandyWeaponFeedback>()) host.AddComponent<CandyWeaponFeedback>();
        }
        void Awake()
        {
            lobby = GetComponent<ILobbyControls>();
            if (lobby != null) return;
            EnsureTrails();
            Bind();
        }
        void EnsureTrails()
        {
            if (!trails) trails = GetComponent<CandyBulletTrails>();
            if (!trails) trails = gameObject.AddComponent<CandyBulletTrails>();
        }
        void Bind(){runtime=MatchRuntime.Current;cursor.Baseline(runtime?.Frame);}
        void Update()
        {
            if (lobby != null)
            {
                var session = Services.Session;
                var source = ReferenceEquals(lobby, session)
                    ? session.Player?.gameObject.GetComponent<ILobbyCombatPracticeActions>() : null;
                if (!ReferenceEquals(practice, source))
                {
                    if (practice != null) practice.EquipmentAction -= PresentPractice;
                    practice = source;
                    if (practice != null) practice.EquipmentAction += PresentPractice;
                }
                return;
            }
            if(!ReferenceEquals(runtime,MatchRuntime.Current)){Bind();return;}
            cursor.Read(runtime?.Frame,Present);
        }
        void OnDestroy()
        {
            if (practice != null) practice.EquipmentAction -= PresentPractice;
        }

        void PresentPractice(EquipmentActionFrame item)
        {
            if (!practiceMelee)
            {
                EnsureTrails();
                practiceMelee = GetComponent<CandyMeleeFeedback>() ?? gameObject.AddComponent<CandyMeleeFeedback>();
                practiceBat = GetComponent<CandyBarbedBatFeedback>() ?? gameObject.AddComponent<CandyBarbedBatFeedback>();
                if (!GetComponent<CandyWeaponImpacts>()) gameObject.AddComponent<CandyWeaponImpacts>();
                if (!GetComponent<CandyGunSights>()) gameObject.AddComponent<CandyGunSights>();
            }
            Present(item, true);
            practiceMelee.Present(item);
            practiceBat.Contact(item);
        }

        readonly System.Collections.Generic.HashSet<EquipmentKind> warmedMelee = new();

        void Present(EquipmentActionFrame item) => Present(item, false);

        void Present(EquipmentActionFrame item, bool tutorial)
        {
            ConsumedActions++;
            CandyFeedback.Weapon(item);
            if (item.action is EquipmentAction.Pickup or EquipmentAction.Swap or EquipmentAction.Draw or EquipmentAction.ModeSwitch &&
                (tutorial || item.actor == runtime?.LocalActorId) && EquipmentSpecifications.Get(item.kind).melee &&
                !item.shotgun && warmedMelee.Add(item.kind))
                StartCoroutine(CandyWeaponSuite.WarmMelee(item));
            if (tutorial && item.kind == EquipmentKind.Blaster && item.action == EquipmentAction.Shot &&
                item.endpoints.Length > 0)
            {
                if (!practicePlasma)
                    practicePlasma = GetComponent<CandyPlasmaView>() ?? gameObject.AddComponent<CandyPlasmaView>();
                Vector3 direction = item.endpoints[0] - item.position;
                if (direction.sqrMagnitude > .0001f)
                    practicePlasma.PresentMuzzle(item.position, Quaternion.LookRotation(direction), 1);
                trails.Fire(item.position, item.endpoints, false, item.kind);
            }

            var waterPistol = CandyWaterPistolShots.Mounted(runtime, item);
            if (waterPistol)
            {
                if (item.action == EquipmentAction.Shot)
                    waterPistol.PresentShot(trails, waterPistol.ShotOrigin(item.position), item.endpoints, item.actor.GetHashCode());
                else if (item.action == EquipmentAction.Impact)
                    CandyWeaponSuite.PlayExtra("sheriff", "impact", item.position, item.actor.GetHashCode());
                return;
            }
            if(item.action==EquipmentAction.Bash)
            {
                if(CandyWeaponSuite.PlayHandling(item))return;
                var audio=CandyAudioEngine.Instance;
                bool contact=item.endpoints!=null&&item.endpoints.Length==1;
                if(audio)audio.Play(contact?CandySound.WeaponHammer:CandySound.WeaponSword,
                    contact?item.endpoints[0]:item.position,contact?.75f:.25f,item.actor?.GetHashCode()??0,contact?.88f:.8f);
                return;
            }
            if(item.action==EquipmentAction.Shot&&(item.kind==EquipmentKind.DualRifle||item.kind==EquipmentKind.SheriffHammer||item.kind>EquipmentKind.PoweredArmor&&!EquipmentSpecifications.Get(item.kind).melee&&item.kind!=EquipmentKind.WristLaser&&item.endpoints.Length>0))
            {
                if(CandyWeaponImpacts.VisibleToAnyCamera(item.position,90))
                {
                    var start=CandyArsenalEffects.SnapToMuzzle(runtime,item);
                    trails.Fire(start,item.endpoints,item.shotgun,item.kind,CandyWeaponImpacts.SidearmOwnerColor(runtime,item));
                }
            }
            bool global=item.action==EquipmentAction.Shot&&(item.kind==EquipmentKind.MurderSword||item.kind==EquipmentKind.SheriffHammer)&&MatchRuntime.Current?.Frame.rules.mode==GameModeKind.MurderMystery;
            if(!global&&CandyWeaponSuite.Play(item, tutorial))return;
            if(item.kind>EquipmentKind.PoweredArmor||global||item.action==EquipmentAction.Reload){CandySignatureSounds.PlayWeapon(item,global);return;}
            var engine=CandyAudioEngine.Instance;if(!engine)return;
            CandySound sound;
            switch(item.action)
            {
                case EquipmentAction.Draw:sound=item.kind==EquipmentKind.PoweredArmor?CandySound.SuitIgnition:CandySound.WeaponDraw;break;
                case EquipmentAction.Holster:sound=item.kind==EquipmentKind.PoweredArmor?CandySound.SuitShutdown:CandySound.WeaponHolster;break;
                case EquipmentAction.Pickup:sound=CandySound.WeaponPickup;break;
                case EquipmentAction.Swap:sound=CandySound.WeaponSwap;break;
                case EquipmentAction.Drop:sound=CandySound.WeaponDrop;break;
                case EquipmentAction.ModeSwitch:sound=CandySound.WeaponTransform;break;
                case EquipmentAction.Impact:sound=CandySound.WeaponPlasmaImpact;break;
                case EquipmentAction.Shot:
                    sound=item.kind>EquipmentKind.PoweredArmor?(EquipmentSpecifications.Get(item.kind).melee?CandySound.WeaponSword:item.kind==EquipmentKind.WristLaser?CandySound.WeaponBlaster:item.kind==EquipmentKind.RocketLauncher||item.kind==EquipmentKind.GrenadeLauncher?CandySound.WeaponShotgun:CandySound.WeaponRifle):item.kind==EquipmentKind.DualRifle?(item.shotgun?CandySound.WeaponShotgun:CandySound.WeaponRifle):
                        (item.kind==EquipmentKind.Blaster||item.kind==EquipmentKind.PoweredArmor)?CandySound.WeaponBlaster:item.kind==EquipmentKind.MurderSword?CandySound.WeaponSword:
                        item.kind==EquipmentKind.SheriffHammer?(item.shotgun?CandySound.WeaponShotgun:CandySound.WeaponRifle):CandySound.WeaponBoxing;break;
                default:return;
            }
            float pitch=item.action==EquipmentAction.ModeSwitch?(item.shotgun?.88f:1.12f):1;
            engine.Play(sound,item.position,1,item.actor?.GetHashCode()??0,pitch);
        }
    }
}
