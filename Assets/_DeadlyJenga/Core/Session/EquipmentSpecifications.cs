using UnityEngine;

namespace DeadlyJenga.Core
{
    public sealed class EquipmentSpecification
    {
        public string name;
        public float damage,cooldown,range,radius,push,spread,charge,projectileSpeed,gravity,blastRadius;
        public int pellets=1,burst=1,magazine;
        public float reloadSeconds;
        public bool power,melee,automatic,twoHanded,backHolster,modeSwitch;
    }
    public static class RocketCandy
    {
        public const int VariantCount = 6;
        public const float StickLength = 1.40f;
        public const float HeadDiameter = .375f;
        public const float HeadClearance = .20f;
        public const float StickFront = HeadClearance + .019f;
        public static Color ColorFor(int variant) => variant switch
        {
            2 => new Color(1f,.46f,.055f),
            3 => new Color(.64f,.86f,.065f),
            4 => new Color(.04f,.72f,.98f),
            5 => new Color(.61f,.25f,.94f),
            6 => new Color(1f,.25f,.57f),
            _ => new Color(.88f,.085f,.13f)
        };
    }

    // Shared authored data, never damage, input or physics execution.
    public static class EquipmentSpecifications
    {
        public const float PlasmaDamageHeight = .7f;
        public const float WeaponDamageBoost = 1.25f;
        public const float WeaponSplashBoost = 1.25f;
        public static readonly EquipmentSpecification[] All={
            new EquipmentSpecification{name="EMPTY"},new EquipmentSpecification{name="2x SPEED",power=true},new EquipmentSpecification{name="3x JUMP",power=true},
            new EquipmentSpecification{name="ALIEN BLASTER",damage=35,cooldown=.225f,range=28},
            new EquipmentSpecification{name="MURDERER SWORD",melee=true,damage=60*WeaponDamageBoost,cooldown=.9f,range=1.4f},
            new EquipmentSpecification{name="SHERIFF REVOLVER",magazine=6,reloadSeconds=2,damage=85*WeaponDamageBoost,cooldown=.75f,range=90,modeSwitch=true},
            new EquipmentSpecification{name="DUAL RIFLE / SHOTGUN",damage=55*WeaponDamageBoost,cooldown=.34f,range=65,twoHanded=true,backHolster=true,modeSwitch=true},
            new EquipmentSpecification{name="GIANT BOXING GLOVE",melee=true,damage=80*WeaponDamageBoost,cooldown=.9f,range=1.4f},
            new EquipmentSpecification{name="POWERED IRON SUIT",damage=35*WeaponDamageBoost,cooldown=.45f,range=28},
            new EquipmentSpecification{name="ROCKET LAUNCHER",damage=160*WeaponDamageBoost,cooldown=1.8f,magazine=1,reloadSeconds=3.5f,range=80,radius=.12f,push=32,projectileSpeed=14,blastRadius=8*WeaponSplashBoost,twoHanded=true,backHolster=true},
            new EquipmentSpecification{name="DUAL ALIEN SPIKERS",projectileSpeed=45,magazine=60,reloadSeconds=2.2f,damage=9*WeaponDamageBoost,cooldown=.065f,range=38,radius=.035f,push=1,spread=.025f,automatic=true},
            new EquipmentSpecification{name="CHAIN GUN",magazine=150,reloadSeconds=3.6f,damage=10*WeaponDamageBoost,cooldown=.055f,range=55,radius=.035f,push=1,spread=.035f,charge=.65f,automatic=true,twoHanded=true,backHolster=true},
            new EquipmentSpecification{name="GRENADE LAUNCHER",magazine=6,reloadSeconds=2.8f,damage=65*WeaponDamageBoost,cooldown=.8f,range=50,radius=.11f,push=10,projectileSpeed=22,gravity=13,blastRadius=3.5f*WeaponSplashBoost,twoHanded=true,backHolster=true},
            new EquipmentSpecification{name="WRIST LASER",magazine=80,reloadSeconds=2.4f,damage=6*WeaponDamageBoost,cooldown=.1f,range=35,radius=.055f,push=.3f,automatic=true},
            new EquipmentSpecification{name="NEEDLE DRILL",magazine=40,reloadSeconds=2,damage=11*WeaponDamageBoost,cooldown=.075f,range=45,radius=.025f,push=.6f,charge=1,automatic=true},
            new EquipmentSpecification{name="STOCK PISTOL",magazine=24,reloadSeconds=1.6f,spread=.018f,damage=13*WeaponDamageBoost,cooldown=.1f,range=55,radius=.035f,push=1,automatic=true,modeSwitch=true,backHolster=true,burst=3},
            new EquipmentSpecification{name="SAW WHEEL STAFF",melee=true,damage=100*WeaponDamageBoost,cooldown=2.1f,range=2.1f,radius=.25f,push=7,backHolster=true},
            new EquipmentSpecification{name="BARBED BASEBALL BAT",melee=true,damage=65*WeaponDamageBoost,cooldown=.85f,range=1.8f,radius=.2f,push=10,backHolster=true},
            new EquipmentSpecification{name="CHAINSAW / WHEEL LAUNCHER",magazine=8,reloadSeconds=2.5f,melee=true,damage=100*WeaponDamageBoost,cooldown=2.1f,range=1.6f,radius=.18f,push=2,automatic=true,modeSwitch=true,backHolster=true},
            new EquipmentSpecification{name="LASER CLAWS",melee=true,damage=60*WeaponDamageBoost,cooldown=.7f,range=1.25f,radius=.18f,push=4},
            new EquipmentSpecification{name="FLAMING MARSHMALLOW",melee=true,damage=50*WeaponDamageBoost,cooldown=.4f,range=1.5f,radius=.18f,push=3},
            new EquipmentSpecification{name="TITAN LASER AXE",magazine=8,reloadSeconds=2.5f,melee=true,damage=100*WeaponDamageBoost,cooldown=2.4f,range=2.2f,radius=.3f,push=12,modeSwitch=true,twoHanded=true,backHolster=true},
            new EquipmentSpecification{name="PVP DAGGER",melee=true,damage=34*WeaponDamageBoost,cooldown=.35f,range=1.4f,radius=.16f,push=4},
            new EquipmentSpecification{name="FLYING HAND · 30 SECONDS",power=true},
            new EquipmentSpecification{name="COMPACT SIDEARM",magazine=24,reloadSeconds=1.6f,spread=.018f,
                damage=13*WeaponDamageBoost,cooldown=.1f,range=55,radius=.035f,push=1},
            new EquipmentSpecification{name="MIDNIGHT MINT LMG", magazine=48, reloadSeconds=1.9f, damage=11, cooldown=.09f, range=55, radius=.035f, spread=.023f, push=1, automatic=true, twoHanded=true, backHolster=true},
            new EquipmentSpecification{name="JAWBREAKER LMG", magazine=36, reloadSeconds=2.4f, damage=16, cooldown=.14f, range=50, radius=.045f, spread=.032f, push=1.5f, automatic=true, twoHanded=true, backHolster=true},
            new EquipmentSpecification{name="WAFER DOUBLE", magazine=2, reloadSeconds=1.4f, damage=7, pellets=8, cooldown=.32f, range=19, radius=.025f, spread=.11f, push=2, twoHanded=true, backHolster=true},
            new EquipmentSpecification{name="CHERRY COLA RESERVE", magazine=24, reloadSeconds=1.6f, damage=15, cooldown=.12f, range=60, radius=.025f, spread=.016f, push=1, automatic=true, twoHanded=true, backHolster=true},
            new EquipmentSpecification{name="PRETZEL PINWHEEL", magazine=1, reloadSeconds=.8f, damage=18, cooldown=.8f, range=22, radius=.14f, projectileSpeed=18, push=3},
            new EquipmentSpecification{name="MAPLE WAFFLE SIX", magazine=6, reloadSeconds=1.8f, damage=42, cooldown=.58f, range=60, radius=.035f, push=2},
            new EquipmentSpecification{name="DINER DASH LONG", magazine=23, reloadSeconds=1.6f, damage=13, cooldown=.167f, range=40, radius=.035f, push=1, automatic=true, spread=.025f, twoHanded=true, backHolster=true},
            new EquipmentSpecification{name="BANANA SPLIT", magazine=3, reloadSeconds=2.2f, damage=40, cooldown=1.25f, range=35, radius=.12f, push=3, projectileSpeed=18, blastRadius=2},
            new EquipmentSpecification{name="CHERRY TWIST BONBON", magazine=2, reloadSeconds=1.4f, damage=8, pellets=8, cooldown=.4f, range=18, radius=.025f, push=2, spread=.11f},
            new EquipmentSpecification{name="BREAK TIME AR", magazine=24, reloadSeconds=2.08f, damage=14, cooldown=.125f, range=50, radius=.035f, push=1, automatic=true, spread=.018f, twoHanded=true, backHolster=true},
            new EquipmentSpecification{name="CHERRY METAL FLINTLOCK", magazine=1, reloadSeconds=2.08f, damage=65, cooldown=.75f, range=55, radius=.04f, push=3},
            new EquipmentSpecification{name="MELON RUSH", magazine=14, reloadSeconds=3, damage=11, cooldown=.1f, range=40, radius=.035f, push=1, automatic=true, spread=.025f, twoHanded=true, backHolster=true},
            new EquipmentSpecification{name="MACARON MAUL", melee=true, damage=100, cooldown=1.25f, range=1.85f, radius=.26f, push=10, backHolster=true},
            new EquipmentSpecification{name="GLAZE CHAIN", melee=true, damage=75, cooldown=.95f, range=2.1f, radius=.21f, push=6, backHolster=true},
            new EquipmentSpecification{name="GEODE POP", melee=true, damage=90, cooldown=1, range=1.75f, radius=.23f, push=8, backHolster=true},
            new EquipmentSpecification{name="FUDGE TWINS", melee=true, damage=36, cooldown=.32f, range=1.25f, radius=.15f, push=3},
            new EquipmentSpecification{name="BEAR KNUCKLES", melee=true, damage=45, cooldown=.4f, range=1.15f, radius=.18f, push=6},
            new EquipmentSpecification{name="HONEY HAVOC", melee=true, damage=80, cooldown=.9f, range=1.7f, radius=.22f, push=7, backHolster=true}
        };
        public static EquipmentSpecification Get(EquipmentKind kind)=>All[Mathf.Clamp((int)kind,0,All.Length-1)];
    }
}
