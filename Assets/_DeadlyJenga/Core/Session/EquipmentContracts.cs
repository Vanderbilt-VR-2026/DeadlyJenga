using System;
using UnityEngine;

namespace DeadlyJenga.Core
{
    public enum EquipmentAction { Shot, Draw, Holster, Pickup, Swap, Drop, ModeSwitch, Impact, Reload, Bash = 9 }
    [Serializable] public sealed class EquipmentActionFrame
    {
        public int id;
        public string actor;
        public EquipmentKind kind;
        public EquipmentAction action;
        public int rocketCandyVariant;
        public int spikerCrystal;
        public bool shotgun;
        public Vector3 position;
        public Vector3[] endpoints=Array.Empty<Vector3>();
        public float remaining;
    }
    public enum EquipmentKind { None, Speed, Jump, Blaster, MurderSword, SheriffHammer, DualRifle, BoxingGlove, PoweredArmor, RocketLauncher, DualUzi, ChainGun, GrenadeLauncher, WristLaser, NeedleDrill, StockPistol, SawStaff, BarbedBat, Chainsaw, LaserClaws, FlamingMarshmallow, LaserAxe, Dagger, FlyingHand, CompactSidearm = 24,
        MidnightMintLMG = 25, JawbreakerLMG = 26, WaferDouble = 27, CherryColaReserve = 28, PretzelPinwheel = 29,
        MapleWaffleSix = 30, DinerDashLong = 31, BananaSplit = 32, CherryTwistBonbon = 33,
        BreakTimeAR = 34, CherryMetalFlintlock = 35, MelonRush = 36,
        MacaronMaul = 37, GlazeChain = 38, GeodePop = 39, FudgeTwins = 40, BearKnuckles = 41, HoneyHavoc = 42 }
    [Serializable] public sealed class EquipmentState
    {
        public string actor;
        public EquipmentKind kind;
        public bool drawn,leftHanded,shotgun,roleIssued;
        public bool thrust;
        public bool builtIn,triggerHeld;
        public EquipmentKind activePower;
        public float charge;
        public int rounds;
        public int spikerLeftSpent, spikerRightSpent;
        public bool magazineInitialized;
        public int rocketCandyVariant;
        public float reloadRemaining;
        public string embeddedVictim;
        public Vector3 embeddedPoint;
        public float embedRemaining;
        public float remaining;
        // Seconds left on activePower. A movement power runs beside the slot, so `remaining` stays the held item's.
        public float powerRemaining;
        public EquipmentState Copy()=>(EquipmentState)MemberwiseClone();

        // The running movement power, whether it rides beside an item (activePower) or is all the player carries.
        public EquipmentKind Power => activePower != EquipmentKind.None ? activePower :
            kind is EquipmentKind.Speed or EquipmentKind.Jump ? kind : EquipmentKind.None;
        public float PowerSecondsLeft => activePower != EquipmentKind.None ? (powerRemaining > 0 ? powerRemaining : remaining) :
            kind is EquipmentKind.Speed or EquipmentKind.Jump ? remaining : 0;

        public void CopyTo(EquipmentState destination)
        {
            destination.actor = actor;
            destination.kind = kind;
            destination.drawn = drawn;
            destination.leftHanded = leftHanded;
            destination.shotgun = shotgun;
            destination.roleIssued = roleIssued;
            destination.thrust = thrust;
            destination.builtIn = builtIn;
            destination.triggerHeld = triggerHeld;
            destination.activePower = activePower;
            destination.charge = charge;
            destination.rounds = rounds;
            destination.spikerLeftSpent = spikerLeftSpent;
            destination.spikerRightSpent = spikerRightSpent;
            destination.magazineInitialized = magazineInitialized;
            destination.rocketCandyVariant = rocketCandyVariant;
            destination.reloadRemaining = reloadRemaining;
            destination.embeddedVictim = embeddedVictim;
            destination.embeddedPoint = embeddedPoint;
            destination.embedRemaining = embedRemaining;
            destination.remaining = remaining;
            destination.powerRemaining = powerRemaining;
        }
    }
    [Serializable] public sealed class EquipmentPickup
    {
        public int id;
        public int rounds=-1;
        public int rocketCandyVariant;
        public EquipmentKind kind;
        public Vector3 position;
        public float remaining=20,availableIn;
        public bool station;
        public bool randomSpawn;
        public int supportBlock=-1;
        public Vector3 supportLocal;
        public float expiresIn;
    }
    public interface IEquipmentRuntime
    {
        EquipmentState EquipmentFor(string actor);
        bool RequestPickup(int pickup,bool swap);
        bool RequestEquipment(bool drawn,bool leftHanded,bool shotgun);
        bool RequestEquipmentAttack(Pose muzzle);
        bool SpawnEquipment(EquipmentKind kind);
        int RegisterPickup(IEquipmentPickupSource source);
    }
    public interface IEquipmentStateReader
    {
        void ReadEquipment(string actor, EquipmentState destination);
    }
    public interface IPairedEquipmentRuntime
    {
        bool RequestHandAttack(Pose muzzle, bool left);
    }
    public interface IXrMeleeRuntime
    {
        bool RequestXrMeleeStrike(Pose pose, bool left);
    }
    public interface IBotPvpEquipmentRuntime
    {
        bool SelectBotPvpWeapon(GameObject bot, bool secondary);
    }
    public interface IPvpLoadoutRuntime
    {
        bool RequestPvpWeapon(bool secondary);
    }
    public interface IEquipmentDropRuntime
    {
        bool RequestDropEquipment();
    }
    // Asks to reload the held weapon before its magazine is empty. The host decides if it is allowed.
    public interface IReloadEquipmentRuntime
    {
        bool RequestEquipmentReload();
    }
    public interface IHeldEquipmentRuntime
    {
        bool RequestEquipmentTrigger(bool held,Pose muzzle);
    }
    [Serializable] public sealed class EquipmentProjectileFrame
    {
        public int id;
        public EquipmentKind kind;
        public string owner;
        public int rocketCandyVariant;
        public int spikerCrystal;
        public Vector3 position,velocity;
        public float remaining;
    }
    public interface IPoweredEquipmentRuntime
    {
        bool RequestThrust(bool active);
    }
    public interface IWeaponAim
    {
        Pose WeaponAim { get; }
    }
    public interface IEquipmentControls
    {
        EquipmentState Equipment {get;}
        bool BlocksTraversal {get;}
        void SetEquipped(bool drawn);
        void SetWeaponHand(bool left);
        void ToggleRifleMode();
        int PendingPickup {get;}
        void ConfirmSwap(bool accept);
    }
    // With the slot already full, a pickup needs a held press (a tap never swaps by accident).
    // Characters reports the hold; Presentation draws its progress.
    public interface IEquipmentSwapHold
    {
        bool PickupNeedsHold {get;}      // the focused pickup would replace the carried item
        float PickupHoldProgress {get;}  // 0 to 1 while the pickup button is held, else 0
    }
    // Authored pickups register their identity and position; the session owns collection.
    public interface IEquipmentPickupSource
    {
        EquipmentKind Kind {get;}
        Vector3 Position {get;}
        float Duration {get;}
    }
}
