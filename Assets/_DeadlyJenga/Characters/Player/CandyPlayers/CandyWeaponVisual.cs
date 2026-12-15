using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyWeaponVisual
    {
        bool wasEmbedded;
        Transform indexedBit;
        int lastDrillRounds = -1;
        float drillIndexedAt = float.NegativeInfinity;
        IMatchRuntime pickupRuntime;
        string pickupEpoch;
        int pickupSequence = -1;
        readonly EquipmentState slungFeedState = new EquipmentState();
        readonly Transform parent;readonly Material material;Transform root,barrel;EquipmentKind kind;float barrelAngle,barrelTarget,barrelSpeed=600;bool barrelMode,barrelInitialized;
        readonly CandyPlayerRig owningRig;
        public CandyWeaponVisual(Transform parent,Material material,CandyPlayerRig owningRig=null)
        {
            this.parent=parent;
            this.material=material;
            this.owningRig=owningRig;
            PreparePickupModels();
        }
        public void Hide(){if(root)root.gameObject.SetActive(false);if(paired)paired.gameObject.SetActive(false);ResetMotion();}
        public static Pose Holster(EquipmentKind kind,Vector3 feet,Vector3 head,Quaternion yaw,float scale,bool left)
        {
            bool back=EquipmentSpecifications.Get(kind).backHolster||kind==EquipmentKind.FlamingMarshmallow;
            var position=back?new Vector3(feet.x,Mathf.Lerp(feet.y,head.y,.63f),feet.z)+yaw*new Vector3(.12f,0,-.25f)*scale:new Vector3(feet.x,Mathf.Lerp(feet.y,head.y,.40f),feet.z)+yaw*new Vector3(left?-.23f:.23f,0,.025f)*scale;
            return new Pose(position,yaw*(back?Quaternion.Euler(0,0,-35)*Quaternion.Euler(-90,0,0):Quaternion.Euler(90,0,left?-8:8)));
        }
        // Weapon shafts point along local Z and lie across the palm.
        internal const float HandheldScale = .66f;
        internal static float ModelScale(EquipmentKind kind, float avatarScale) =>
            kind is EquipmentKind.PoweredArmor or EquipmentKind.WristLaser or EquipmentKind.BoxingGlove or EquipmentKind.LaserClaws
                ? avatarScale : avatarScale * HandheldScale * (kind == EquipmentKind.MurderSword ? 1.25f : 1f);

        internal static bool MeleeMount(EquipmentKind kind,bool left,out Vector3 palm,out Quaternion mount)
        {
            float side=left?1:-1;
            palm=ShaftPalm(ShaftRadius(kind), ModelScale(kind, 1));
            switch(kind)
            {
                case EquipmentKind.LaserAxe:
                    mount=Quaternion.Euler(0,side*90,0);
                    return true;
                case EquipmentKind.MurderSword:
                case EquipmentKind.SawStaff:
                case EquipmentKind.MacaronMaul:
                case EquipmentKind.GlazeChain:
                case EquipmentKind.GeodePop:
                case EquipmentKind.FudgeTwins:
                case EquipmentKind.HoneyHavoc:
                case EquipmentKind.BarbedBat:
                case EquipmentKind.Dagger:
                case EquipmentKind.FlamingMarshmallow:
                    // Roll the hand around the handle: palm faces inward and knuckles outward
                    // (a handshake grip) instead of the wrist bending outward.
                    mount=Quaternion.Euler(0,side*90,0)*Quaternion.Euler(0,0,-side*90);
                    return true;
                default:
                    mount=Quaternion.identity;
                    return false;
            }
        }

        internal const float ChainGunBarrelHeight = -.235f;
        internal const float ChainGunRotorStart = .39f;
        internal const float ChainGunMuzzleDepth = ChainGunRotorStart + .61f;

        internal static readonly Vector3 RocketMuzzle = new Vector3(0,.205f,1.065f);
        internal const float RocketSupportDepth = .69f;
        internal const float GrenadeDrumHeight = .12f, GrenadeChamberRadius = .115f, GrenadeDrumOffset = .16f;
        internal static readonly Vector3 GrenadeMuzzle = new Vector3(0,GrenadeDrumHeight+GrenadeChamberRadius,.80f);
        internal const float GrenadeSupportDepth = .515f;

        internal const float RifleSupportDepth = .354f;
        internal const float ChainGunRearGripDepth = .075f, ChainGunFrontGripDepth = .475f;
        static readonly Vector3 ChainGunRearHandle = new Vector3(0, -.031f, ChainGunRearGripDepth);
        const float BarGripRadius = .027f;
        internal const float SawBailHeight = .315f, SawBailDepth = .275f;
        internal const float AxeSupportDepth = .43f;
        internal const float DesktopAxeUpperGripDepth = AxeSupportDepth + .065f;
        const float DesktopAxeLowerGripDepth = -.075f;
        static readonly Vector3 StormbreakerEmitter = new Vector3(0, .397f, .827f);

        internal static Pose StormbreakerCarry(Pose aim, bool left, bool lightning, float scale,
            Vector3? support, out bool holdingSupport, bool sideways = false)
        {
            Vector3 forward = aim.rotation * Vector3.forward;
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, forward);
            if (up.sqrMagnitude < .01f) up = aim.rotation * Vector3.up;
            var stance = Quaternion.LookRotation(forward, up);
            float side = left ? 1 : -1;
            Vector3 shaft = stance * (lightning
                ? new Vector3(side * .18f, .84f, .50f)
                : new Vector3(side * .40f, .65f, .70f)).normalized;

            holdingSupport = false;
            if (support.HasValue)
            {
                var separation = support.Value - aim.position;
                float distance = separation.magnitude / scale;
                // Match the two leather grips. An unrelated squeeze must not flip the axe.
                if (distance >= .24f && distance <= .65f && Vector3.Dot(shaft, separation.normalized) > .45f)
                {
                    shaft = separation.normalized;
                    holdingSupport = true;
                }
            }

            var blade = Vector3.ProjectOnPlane(forward, shaft);
            if (blade.sqrMagnitude < .01f) blade = Vector3.ProjectOnPlane(stance * Vector3.up, shaft);
            var rotation = Quaternion.LookRotation(shaft, blade);
            if (sideways) rotation *= Quaternion.Euler(0, 0, 90f);
            MeleeMount(EquipmentKind.LaserAxe, left, out var palm, out var mount);
            var wrist = rotation * Quaternion.Inverse(mount);
            return new Pose(aim.position + wrist * palm * scale, rotation);
        }

        internal static Pose StormbreakerShot(Pose carry, Vector3 target, Vector3 aimForward, float scale)
        {
            var origin = carry.position + carry.rotation * StormbreakerEmitter * scale;
            var direction = target - origin;
            // If the aim point is already behind the blade, keep the shot facing forward.
            if (Vector3.Dot(direction, aimForward) <= .025f) direction = aimForward;
            return new Pose(origin, Quaternion.LookRotation(direction));
        }


        // These are model-space measurements of the wrapped surfaces and trigger faces.
        readonly struct PistolContact
        {
            public readonly Vector3 center, trigger;
            public readonly float width, depth, rake;
            public PistolContact(float y, float z, float width, float depth, float rake,
                float triggerY = 0, float triggerZ = 0)
            {
                center = new Vector3(0, y, z);
                trigger = new Vector3(0, triggerY, triggerZ);
                this.width = width; this.depth = depth; this.rake = rake;
            }
        }

        static PistolContact PrimaryContact(EquipmentKind kind) => kind switch
        {
            EquipmentKind.MidnightMintLMG => new(.012f, .043f, .025f, .033f, .29f, .058f, .107f),
            EquipmentKind.JawbreakerLMG => new(.026f, -.012f, .023f, .032f, .42f, .052f, .061f),
            EquipmentKind.WaferDouble => new(.064f, .165f, .031f, .032f, .58f, .077f, .205f),
            EquipmentKind.CherryColaReserve => new(.021f, .091f, .030f, .035f, .22f, .056f, .149f),
            EquipmentKind.PretzelPinwheel => new(-.058f, -.145f, .036f, .033f, .15f),
            EquipmentKind.MapleWaffleSix => new(-.064f, .163f, .037f, .050f, .46f, -.009f, .251f),
            EquipmentKind.DinerDashLong => new(-.038f, .070f, .036f, .042f, .34f, .055f, .168f),
            EquipmentKind.BananaSplit => new(-.075f, .145f, .033f, .041f, .39f, -.037f, .246f),
            EquipmentKind.CherryTwistBonbon => new(-.045f, .298f, .030f, .047f, .45f, .033f, .416f),
            EquipmentKind.BreakTimeAR => new(-.018f, -.004f, .053f, .048f, .35f, .055f, .146f),
            EquipmentKind.CherryMetalFlintlock => new(-.003f, .066f, .033f, .042f, .38f, .058f, .166f),
            EquipmentKind.MelonRush => new(-.052f, .004f, .04f, .044f, .35f, -.012f, .105f),
            EquipmentKind.Blaster => new(-.067f, .012f, .041f, .051f, .37f, -.006f, .108f),
            EquipmentKind.SheriffHammer => new(-.095f, -.033f, .050f, .051f, .34f, -.080f, .101f),
            EquipmentKind.DualRifle => new(-.074f, -.032f, .061f, .046f, .33f, -.023f, .103f),
            EquipmentKind.GrenadeLauncher => new(-.031f, -.057f, .043f, .042f, .32f, .055f, .060f),
            EquipmentKind.RocketLauncher =>
                new(-.082f, 0, .037f, .052f, 0, -.029f, .089f),
            EquipmentKind.DualUzi => new(-.033f, -.006f, .050f, .053f, 0, .014f, .086f),
            EquipmentKind.NeedleDrill => new(-.087f, -.052f, .058f, .049f, .37f, .003f, .083f),
            EquipmentKind.CompactSidearm => new(-.055f, -.022f, .059f, .061f, .30f, .008f, .121f),
            EquipmentKind.StockPistol => new(-.055f, -.022f, .055f, .048f, .30f, .023f, .124f),
            EquipmentKind.Chainsaw => new(-.101f, -.014f, .047f, .056f, 0, -.072f, .068f),
            _ => default
        };

        static Pose ContactWrist(PistolContact grip, bool left)
        {
            float side = left ? -1 : 1;
            // The mesh is scaled down, but finger lengths are in avatar space.
            float knuckleDepth = grip.center.z + grip.depth - .028f;
            if (grip.trigger.z > 0) knuckleDepth = Mathf.Max(knuckleDepth, grip.trigger.z - .072f);
            float height = grip.center.y;
            if (grip.trigger.z > 0)
                height = Mathf.Clamp(grip.trigger.y - .041f, height - .025f, height + .060f);
            return new Pose(new Vector3(side * (grip.width + .018f), height, knuckleDepth - .05f/HandheldScale),
                Quaternion.Euler(0, 0, -side * 86));
        }

        static CandyHandSkeleton PistolFingers(PistolContact grip, Pose wrist, bool left, bool pressed)
        {
            float side = left ? -1 : 1;
            var inverse = Quaternion.Inverse(wrist.rotation);
            var rest = CandyHandSkeleton.Rest(left, .30f);
            var origin = wrist.position * HandheldScale;
            var center = grip.center * HandheldScale;
            var hand = rest;
            for (int finger = 1; finger < 5; finger++)
            {
                int root = finger * 4;
                Vector3 p = origin + wrist.rotation * rest.Joint(root);
                float first = FingerLength(rest, root);
                float second = FingerLength(rest, root + 1);
                float third = FingerLength(rest, root + 2);
                if (finger == 1 && grip.trigger.z > 0)
                {
                    var tip = grip.trigger * HandheldScale + (pressed
                        ? new Vector3(side * .007f, 0, .007f)
                        : new Vector3(p.x, .014f, .009f));
                    var delta = tip - p;
                    var axis = delta.normalized;
                    var outward = Vector3.ProjectOnPlane(pressed ? Vector3.right * side : Vector3.down, axis);
                    if (outward.sqrMagnitude < .001f) outward = Vector3.ProjectOnPlane(Vector3.forward, axis);
                    float cosine = Mathf.Clamp((delta.magnitude - second) / (first + third), 0, 1);
                    Vector3 knuckle = p + (axis*cosine + outward.normalized*Mathf.Sqrt(1-cosine*cosine))*first;
                    var towardTip = tip - knuckle;
                    float reach = Mathf.Clamp(towardTip.magnitude, Mathf.Abs(second - third) + .001f, second + third - .001f);
                    var along = towardTip.sqrMagnitude > .000001f ? towardTip.normalized : Vector3.forward;
                    var bend = Vector3.ProjectOnPlane(outward, along);
                    if (bend.sqrMagnitude < .01f) bend = Vector3.ProjectOnPlane(Vector3.down, along);
                    float run = (second * second - third * third + reach * reach) / (2 * reach);
                    Vector3 middle = knuckle + along * run + bend.normalized * Mathf.Sqrt(Mathf.Max(0, second * second - run * run));
                    hand.SetJoint(root + 1, inverse * (knuckle - origin));
                    hand.SetJoint(root + 2, inverse * (middle - origin));
                    hand.SetJoint(root + 3, inverse * (knuckle + along * reach - origin));
                    continue;
                }

                // Stay on the outside of the grip until the finger reaches its front corner.
                float front = center.z + (p.y - center.y) * grip.rake + grip.depth * HandheldScale + .009f;
                for (int joint = 0; joint < 3; joint++)
                {
                    float length = joint == 0 ? first : joint == 1 ? second : third;
                    float forward = Mathf.Clamp(front - p.z, 0, length);
                    if (joint == 2 && side * p.x < grip.width * HandheldScale * .4f)
                        forward = -.28f * length;
                    float inward = Mathf.Sqrt(Mathf.Max(0, length * length - forward * forward));
                    p += Vector3.forward * forward + new Vector3(-side * .98f, -.199f, 0) * inward;
                    hand.SetJoint(root + joint + 1, inverse * (p - origin));
                }
            }
            // Bring the thumb around the back edge, opposing the curled fingers.
            Vector3 thumb = origin + wrist.rotation * rest.Joint(0);
            float rear = center.z + (thumb.y-center.y)*grip.rake - grip.depth*HandheldScale - .008f;
            for (int i = 0; i < 3; i++)
            {
                float length = FingerLength(rest, i);
                float back = Mathf.Clamp(rear - thumb.z, -length, length);
                thumb += new Vector3(-side*Mathf.Sqrt(Mathf.Max(0,length*length-back*back)), 0, back);
                hand.SetJoint(i+1, inverse * (thumb-origin));
            }
            return hand;
        }

        static float FingerLength(CandyHandSkeleton rest, int joint) =>
            Vector3.Distance(rest.Joint(joint), rest.Joint(joint + 1));

        static void PlaceContact(ref CandyHandPose hand, Pose weapon, Pose wrist, float scale)
        {
            hand.position = weapon.position + weapon.rotation * wrist.position * scale;
            hand.rotation = weapon.rotation * wrist.rotation;
            hand.skeletonTracked = true;
        }

        const float ShaftStartAngle = -43f * Mathf.Deg2Rad;
        static float ShaftClearance(float radius) => (radius + .007f) / .94f;
        static Vector3 ShaftRadial(float angle) => new(0, Mathf.Cos(angle), Mathf.Sin(angle));
        static Vector3 ShaftPalm(float radius, float ratio = HandheldScale) =>
            AvatarPalm(radius * ratio) / ratio;
        static Vector3 AvatarPalm(float radius) =>
            new Vector3(0, -.004f, .05f) - ShaftRadial(ShaftStartAngle) * ShaftClearance(radius);

        static CandyHandSkeleton ShaftFingers(bool left, float radius, bool pressed = false)
        {
            var rest = CandyHandSkeleton.Rest(left, .86f);
            var hand = rest;
            var center = AvatarPalm(radius);
            float clearance = ShaftClearance(radius);
            for (int finger = 1; finger < 5; finger++)
            {
                int root = finger * 4;
                float angle = ShaftStartAngle;
                Vector3 pivot = center + Vector3.right * rest.Joint(root).x;
                for (int joint = 0; joint < 3; joint++)
                {
                    float length = FingerLength(rest, root + joint);
                    angle += 2 * Mathf.Asin(length / (2 * clearance));
                    Vector3 point = pivot + ShaftRadial(angle) * clearance;
                    if (pressed && finger == 1 && joint == 2)
                    {
                        var middle = hand.Joint(root + joint);
                        point = middle + Quaternion.AngleAxis(-12, Vector3.right) * (point - middle).normalized * length;
                    }
                    hand.SetJoint(root + joint + 1, point);
                }
            }
            float side = left ? 1 : -1;
            Vector3 thumb = rest.Joint(0);
            thumb += new Vector3(side * .30f, .34f, .88f).normalized * FingerLength(rest, 0);
            hand.SetJoint(1, thumb);
            thumb += new Vector3(-side * .28f, .20f, .94f).normalized * FingerLength(rest, 1);
            hand.SetJoint(2, thumb);
            thumb += new Vector3(-side * .84f, -.18f, .51f).normalized * FingerLength(rest, 2);
            hand.SetJoint(3, thumb);
            return hand;
        }

        static void ShaftContact(ref CandyHandPose hand, Pose weapon, bool left, float scale,
            Vector3 center, Quaternion rotation, float radius, bool pressed = false)
        {
            PlaceContact(ref hand, weapon, new Pose(center - rotation * ShaftPalm(radius), rotation), scale);
            hand.skeleton = ShaftFingers(left, radius * HandheldScale, pressed);
        }

        internal static bool TryPrimaryContact(ref CandyHandPose hand, Pose weapon, EquipmentKind kind,
            bool left, bool pressed, float scale)
        {
            scale = ModelScale(kind, scale);
            var grip = PrimaryContact(kind);
            if (grip.width > 0)
            {
                var wrist = ContactWrist(grip, left);
                PlaceContact(ref hand, weapon, wrist, scale);
                hand.skeleton = PistolFingers(grip, wrist, left, pressed);
                return true;
            }
            if (kind == EquipmentKind.ChainGun)
            {
                ShaftContact(ref hand, weapon, left, scale, ChainGunRearHandle,
                    Quaternion.identity, BarGripRadius, pressed);
                return true;
            }
            return false;
        }

        internal static void TryAxeLowerContact(ref CandyHandPose hand, Pose weapon, bool left, float scale)
        {
            ShaftContact(ref hand, weapon, left, ModelScale(EquipmentKind.LaserAxe, scale),
                Vector3.forward * DesktopAxeLowerGripDepth,
                Quaternion.Euler(0, left ? -90 : 90, 0), AxeWrapRadius);
        }

        internal static Pose DesktopAxeFromHighGrip(CandyHandPose hand, bool left, float scale)
        {
            var pose = DrawnPose(EquipmentKind.LaserAxe, hand, left, scale);
            pose.position -= pose.rotation * Vector3.forward * (DesktopAxeUpperGripDepth * ModelScale(EquipmentKind.LaserAxe, scale));
            return pose;
        }

        internal static bool TrySupportContact(ref CandyHandPose hand, Pose weapon, EquipmentKind kind,
            bool left, float scale)
        {
            scale = ModelScale(kind, scale);
            if (kind == EquipmentKind.ChainGun || kind == EquipmentKind.Chainsaw || kind == EquipmentKind.LaserAxe)
            {
                Vector3 center = kind == EquipmentKind.ChainGun ? new(0, -.031f, ChainGunFrontGripDepth) :
                    kind == EquipmentKind.Chainsaw ? new(0, SawBailHeight, SawBailDepth) : new(0, 0, AxeSupportDepth);
                var rotation = kind == EquipmentKind.LaserAxe ?
                    Quaternion.Euler(0, left ? -90 : 90, 0) : Quaternion.identity;
                ShaftContact(ref hand, weapon, left, scale, center, rotation,
                    kind == EquipmentKind.LaserAxe ? AxeWrapRadius : BarGripRadius);
                return true;
            }

            // Cradle the horizontal fore-end from below. The wrist rolls in opposite directions on each side.
            var cradle = kind switch
            {
                EquipmentKind.MidnightMintLMG => new Vector3(.042f, .122f, .411f),
                EquipmentKind.JawbreakerLMG => new Vector3(.045f, .122f, .388f),
                EquipmentKind.WaferDouble => new Vector3(.044f, .114f, .432f),
                EquipmentKind.CherryColaReserve => new Vector3(.054f, .120f, .334f),
                _ => Vector3.zero
            };
            if (cradle.x > 0)
            {
                var roll = Quaternion.Euler(0, left ? 90 : -90, 180);
                ShaftContact(ref hand, weapon, left, scale, new Vector3(0, cradle.y, cradle.z), roll, cradle.x);
                return true;
            }
            var grip = kind switch
            {
                EquipmentKind.DinerDashLong => new PistolContact(.052f, .309f, .031f, .035f, .32f),
                EquipmentKind.BreakTimeAR => new PistolContact(.006f, .265f, .050f, .054f, -.40f),
                EquipmentKind.MelonRush => new PistolContact(.041f, .295f, .054f, .053f, 0),
                EquipmentKind.RocketLauncher => new PistolContact(-.060f, RocketSupportDepth, .037f, .052f, 0),
                EquipmentKind.GrenadeLauncher => new PistolContact(.047f, GrenadeSupportDepth-.035f, .043f, .040f, .19f),
                EquipmentKind.DualRifle => new PistolContact(-.094f, RifleSupportDepth, .031f, .033f, 0),
                _ => default
            };
            if (grip.width == 0) return false;
            var wrist = ContactWrist(grip, left);
            PlaceContact(ref hand, weapon, wrist, scale);
            hand.skeleton = PistolFingers(grip, wrist, left, false);
            return true;
        }

        internal static CandyHandSkeleton ShaftGrip(EquipmentKind kind, bool left) => ShaftFingers(left, ShaftRadius(kind) * ModelScale(kind, 1));

        static float ShaftRadius(EquipmentKind kind) => kind switch
        {
            EquipmentKind.LaserAxe => AxeWrapRadius,
            EquipmentKind.SawStaff => .037f,
            EquipmentKind.MacaronMaul => .039f,
            EquipmentKind.GlazeChain => .037f,
            EquipmentKind.GeodePop => .034f,
            EquipmentKind.FudgeTwins => .028f,
            EquipmentKind.HoneyHavoc => .035f,
            EquipmentKind.BarbedBat => .030f,
            EquipmentKind.MurderSword => .032f,
            EquipmentKind.Dagger => .034f,
            EquipmentKind.FlamingMarshmallow => .023f,
            _ => .030f
        };

        public bool TryOpticAnchor(EquipmentState state,out Pose anchor)
        {
            anchor=default;
            if(!root||state==null||kind!=state.kind)return false;
            string name=kind==EquipmentKind.DualRifle?(state.shotgun?"Shotgun optic":"Rifle optic"):
                kind==EquipmentKind.Blaster?"Blaster optic":kind==EquipmentKind.SheriffHammer?"Revolver optic":null;
            if(name==null)return false;
            var optic=kind==EquipmentKind.DualRifle&&barrel?barrel.Find(name):root.Find(name);
            if(!optic)return false;
            if(kind==EquipmentKind.DualRifle)
            {
                // The carriage rotates during a mode change; the held receiver must not counter-rotate with it.
                var settled=Quaternion.Euler(0,0,state.shotgun?0:180);
                anchor=new Pose(barrel.localPosition+settled*optic.localPosition,settled*optic.localRotation);
            }
            else anchor=new Pose(root.InverseTransformPoint(optic.position),Quaternion.Inverse(root.rotation)*optic.rotation);
            return true;
        }

        internal static Pose DrawnPose(EquipmentKind kind,CandyHandPose hand,bool left,float scale)
        {
            scale = ModelScale(kind, scale);
            var contact = PrimaryContact(kind);
            if (contact.width > 0)
            {
                var wrist = ContactWrist(contact, left);
                var rotation = hand.rotation * Quaternion.Inverse(wrist.rotation);
                return new Pose(hand.position - rotation * wrist.position * scale, rotation);
            }
            if(kind == EquipmentKind.ChainGun)
                return new Pose(hand.position - hand.rotation * (ChainGunRearHandle - ShaftPalm(BarGripRadius)) * scale, hand.rotation);
            if(!MeleeMount(kind,left,out var palm,out var mount))return new Pose(hand.position,hand.rotation);
            return new Pose(hand.position+hand.rotation*palm*scale,hand.rotation*mount);
        }

        CandyJuiceReloadView waterPistol;
        MaterialPropertyBlock cosmeticPaint;
        Renderer[] cosmeticParts;
        Color ownerColor = Color.white, lastCosmeticColor;
        bool cosmeticPainted;

        internal void SetCosmeticColor(Color color) => ownerColor = color;

        void ApplyCosmeticPalette()
        {
            if(cosmeticParts==null||cosmeticPainted&&lastCosmeticColor==ownerColor)return;
            cosmeticPainted=true;
            lastCosmeticColor=ownerColor;
            Color light=CandyCosmeticShade.PlayerShade(ownerColor,AvatarHairShade.Light);
            Color dark=CandyCosmeticShade.PlayerShade(ownerColor,AvatarHairShade.Dark);
            cosmeticPaint??=new MaterialPropertyBlock();
            foreach(var part in cosmeticParts)
            {
                if(!part||!part.sharedMaterial)continue;
                if (kind == EquipmentKind.Blaster)
                {
                    PaintBlasterBody(part);
                    continue;
                }
                if(part is MeshRenderer meshPart && PaintTintSurface(meshPart,light,dark))continue;
                Color tint;
                switch(part.sharedMaterial.name)
                {
                    case "Foundry "+nameof(Finish.SidearmGlossBase):
                    case "Foundry "+nameof(Finish.CosmeticBase): tint=ownerColor;break;
                    case "Foundry "+nameof(Finish.CosmeticDark): tint=dark;break;
                    case "Foundry "+nameof(Finish.SidearmGlossLight):
                    case "Foundry "+nameof(Finish.CosmeticLight):
                    case "Foundry "+nameof(Finish.CosmeticCandy):
                    case "Foundry "+nameof(Finish.CosmeticCandyEdge): tint=light;break;
                    default: continue;
                }
                part.GetPropertyBlock(cosmeticPaint);
                cosmeticPaint.SetColor("_BaseColor",tint);
                part.SetPropertyBlock(cosmeticPaint);
            }
        }

        void PaintBlasterBody(Renderer part)
        {
            bool reviewed = part.sharedMaterial == duplexCoating;
            if (!reviewed && part.name != "Detailed alien blaster surface 0") return;
            part.GetPropertyBlock(cosmeticPaint);
            var tint = ownerColor;
            tint.a = 1;
            cosmeticPaint.SetColor(reviewed ? "_BlasterBodyTint" : "_BaseColor", tint);
            part.SetPropertyBlock(cosmeticPaint);
        }

        internal bool IsPairedShot(Vector3 origin)
        {
            if (!root || !paired) return false;
            if (kind == EquipmentKind.PoweredArmor)
                return (paired.position - origin).sqrMagnitude < (root.position - origin).sqrMagnitude;
            if (kind != EquipmentKind.DualUzi) return false;
            var muzzle=new Vector3(0,.12f,.51f);
            return (paired.TransformPoint(muzzle)-origin).sqrMagnitude<(root.TransformPoint(muzzle)-origin).sqrMagnitude;
        }

        public void Present(EquipmentState state,CandyAvatarFrame frame,bool active) =>
            Present(state,frame,active,false);

        public void Present(EquipmentState state,CandyAvatarFrame frame,bool active,bool slungForEmote)
        {
            if(parent&&parent.GetComponentInParent<IEnemyActor>()?.ArchetypeId=="mushroom"){Hide();return;}
            if (!active || state == null) { Hide(); return; }
            if (state.kind == EquipmentKind.None && root && lastRoleIssued && drawAmount > 0)
                state = new EquipmentState { actor = state.actor, kind = kind, roleIssued = true, leftHanded = lastLeft };
            if (state.kind < EquipmentKind.Blaster ||
                state.roleIssued && !state.drawn && (!motionReady || kind != state.kind || drawAmount <= 0))
            {
                Hide();
                return;
            }

            if (!root || kind != state.kind)
            {
                if (paired) Object.Destroy(paired.gameObject);
                if (root) Object.Destroy(root.gameObject);
                paired = pairedFeed = rotor = null;
                chainBelt = null;
                spikerPaletteApplied = false;
                kind = state.kind;
                if (!prepared) PreparePickupModels(); // the dagger comparison switch changed
                root = Create(kind);
                waterPistol = kind == EquipmentKind.CompactSidearm ? root.GetComponentInChildren<CandyJuiceReloadView>(true) : null;
                if (kind == EquipmentKind.Chainsaw && rotor) wheelSeat = rotor.localPosition;
                indexedBit = kind == EquipmentKind.NeedleDrill && rotor ? rotor.Find("Indexed helical drill bit") : null;
                lastDrillRounds = -1;
                feed = root.Find(FeedAssembly);
                sugarRounds = -1;
                candySurfaces = null;
                brawlSwingAt = float.NegativeInfinity;
                links = null;
                if (kind == EquipmentKind.GlazeChain)
                {
                    var names = BrawlNames(kind);
                    links = new Transform[13];
                    for (int i = 0; i < links.Length; i++) links[i] = root.Find(names[i+1]);
                }
                cosmeticParts = kind is EquipmentKind.Dagger or EquipmentKind.CompactSidearm or EquipmentKind.Blaster
                    ? root.GetComponentsInChildren<Renderer>(true) : null;
                cosmeticPainted = false;
                ResetMotion();
            }

            ApplyCosmeticPalette();
            lastRoleIssued = state.roleIssued;
            lastLeft = state.leftHanded;
            if (!motionReady)
            {
                // Ordinary held weapons can already be drawn when their avatar enters view.
                drawAmount = state.drawn && !slungForEmote && (!state.roleIssued || string.IsNullOrEmpty(state.actor)) ? 1 : 0;
                motionReady = true;
            }

            var pickup = FindNewPickup(state);
            if (state.drawn && !slungForEmote && pickup != null)
                BeginPickup(pickup, frame);
            if (!state.drawn || slungForEmote || state.triggerHeld || state.reloadRemaining > 0)
                pickupStarted = float.NegativeInfinity;
            var feedState = slungForEmote ? slungFeedState : state;
            float target = state.drawn && !slungForEmote ? 1 : 0;
            float duration = CarryDuration(target > 0);
            drawAmount = Mathf.MoveTowards(drawAmount, target, Time.deltaTime / duration);
            if (state.roleIssued && !state.drawn && drawAmount <= 0) { Hide(); return; }

            if (target > 0)
            {
                lastCarriedFrame = frame;
                hasCarriedFrame = true;
            }
            var hand = state.leftHanded ? frame.left : frame.right;
            var pose = CarryPose(frame, hand, state.leftHanded, drawAmount, target > 0);
            if (target > 0 && !WearableUsesHandAnchor(kind))
                pose = PosePickup(frame, hand, state.leftHanded, pose);
            if (slungForEmote)
            {
                wasEmbedded = false;
                contactUntil = 0;
            }
            else
            {
                pose = EmbedPose(state, pose, frame.scale);
            }
            if (kind != EquipmentKind.LaserClaws) root.gameObject.SetActive(true);
            root.localScale = new Vector3((kind == EquipmentKind.BoxingGlove || kind == EquipmentKind.RocketLauncher) && state.leftHanded ? -1 : 1, 1, 1) * ModelScale(kind, frame.scale);
            root.SetPositionAndRotation(pose.position, pose.rotation);
            if (kind == EquipmentKind.WristLaser)
                root.localScale = new Vector3(1, 1, Mathf.Lerp(.78f, 1, drawAmount)) * ModelScale(kind, frame.scale);
            if (waterPistol) waterPistol.Present(state, ownerColor);
            PresentEnergyReload(feedState, root);
            if (kind == EquipmentKind.ChainGun) PresentChainBelt(feedState);
            if (kind == EquipmentKind.BoxingGlove) PresentBoxingGlove(root, drawAmount);
            if (kind == EquipmentKind.LaserClaws) PresentClaws(root, hand, state.leftHanded, drawAmount, false);
            if (kind == EquipmentKind.PoweredArmor) PresentRepulsor(root, drawAmount, false);
            if(rotor)
            {
                spin+=Time.deltaTime*(state.triggerHeld?700+state.charge*1800:state.kind==EquipmentKind.SawStaff||state.kind==EquipmentKind.Chainsaw?500:0);
                rotor.localRotation=Quaternion.Euler(state.kind==EquipmentKind.SawStaff||state.kind==EquipmentKind.Chainsaw?spin:0,0,
                    state.kind==EquipmentKind.SawStaff||state.kind==EquipmentKind.Chainsaw?0:spin);
                if(kind==EquipmentKind.Chainsaw)PresentWheelFeed(feedState);
                if (indexedBit)
                {
                    int rounds = state.magazineInitialized ? state.rounds : EquipmentSpecifications.Get(kind).magazine;
                    if (rounds < lastDrillRounds) drillIndexedAt = Time.time;
                    lastDrillRounds = rounds;
                    float age = Time.time - drillIndexedAt;
                    float index = Ease(.015f, .064f, age);
                    indexedBit.gameObject.SetActive(rounds > 0 && age >= .015f);
                    indexedBit.localPosition = Vector3.forward * (.377f - (1 - index) * .21f);
                }
            }
            if (IsBrawlPair(kind) || kind == EquipmentKind.DualUzi || kind == EquipmentKind.LaserClaws || kind == EquipmentKind.PoweredArmor)
            {
                if (!paired)
                {
                    paired = Object.Instantiate(root, parent);
                    paired.name = "Visual - paired " + kind;
                    pairedFeed = paired.Find(FeedAssembly);
                    var original = root.GetComponentsInChildren<MeshRenderer>(true);
                    var copied = paired.GetComponentsInChildren<MeshRenderer>(true);
                    var properties = new MaterialPropertyBlock();
                    for (int i = 0; i < original.Length && i < copied.Length; i++)
                    {
                        original[i].GetPropertyBlock(properties);
                        copied[i].SetPropertyBlock(properties);
                    }
                }

                if (kind == EquipmentKind.DualUzi) PresentSpikerPalettes(state.leftHanded);
                bool otherLeft = !state.leftHanded;
                var other = otherLeft ? frame.left : frame.right;
                var otherPose = CarryPose(frame, other, otherLeft, drawAmount, target > 0);
                if (target > 0 && !WearableUsesHandAnchor(kind))
                    otherPose = PosePickup(frame, other, otherLeft, otherPose, true);
                paired.SetPositionAndRotation(otherPose.position, otherPose.rotation);
                paired.localScale = Vector3.one * ModelScale(kind, frame.scale);
                if (kind != EquipmentKind.LaserClaws) paired.gameObject.SetActive(true);
                if (kind == EquipmentKind.LaserClaws) PresentClaws(paired, other, otherLeft, drawAmount, true);
                if (kind == EquipmentKind.PoweredArmor) PresentRepulsor(paired, drawAmount, true);
                PresentFeed(pairedFeed, feedState, otherLeft, true);
            }
            PresentFeed(feed, feedState, state.leftHanded, false);
            if (kind >= EquipmentKind.MacaronMaul && kind <= EquipmentKind.HoneyHavoc)
                PresentBrawl(state.leftHanded, target > 0);
            if(barrel)
            {
                if(!barrelInitialized){barrelMode=state.shotgun;barrelAngle=barrelTarget=state.shotgun?0:180;barrelInitialized=true;}
                if(barrelMode!=state.shotgun){barrelMode=state.shotgun;barrelTarget-=180;barrelSpeed=Mathf.Max(600,Mathf.Abs(barrelTarget-barrelAngle)/.3f);}
                barrelAngle=Mathf.MoveTowards(barrelAngle,barrelTarget,Time.deltaTime*barrelSpeed);
                barrel.localRotation=Quaternion.Euler(0,0,barrelAngle);
            }
        }
        static bool WearableUsesHandAnchor(EquipmentKind kind) =>
            kind == EquipmentKind.LaserClaws || kind == EquipmentKind.PoweredArmor;

        EquipmentActionFrame FindNewPickup(EquipmentState state)
        {
            if (string.IsNullOrEmpty(state.actor)) return null;
            var runtime = MatchRuntime.Current;
            var frame = runtime?.Frame;
            if (frame == null) return null;
            if (!ReferenceEquals(pickupRuntime, runtime) || pickupEpoch != frame.equipmentEpoch)
            {
                pickupRuntime = runtime;
                pickupEpoch = frame.equipmentEpoch;
                pickupSequence = -1;
            }
            if (pickupSequence >= frame.equipmentSequence) return null;
            int after = pickupSequence;
            pickupSequence = frame.equipmentSequence;
            var actions = frame.equipmentActions;
            if (actions == null) return null;
            for (int i = actions.Length - 1; i >= 0; i--)
            {
                var action = actions[i];
                if (action == null || action.id <= after || action.remaining < .40f ||
                    action.actor != state.actor || action.kind != state.kind) continue;
                if (action.action == EquipmentAction.Shot)
                {
                    brawlSwingAt = Time.time - Mathf.Clamp(.8f - action.remaining, 0, .4f);
                    pickupStarted = float.NegativeInfinity;
                    return null;
                }
                if (action.action == EquipmentAction.Pickup || action.action == EquipmentAction.Swap)
                    return action;
            }
            return null;
        }

        internal static bool IsBrawlPair(EquipmentKind value) =>
            value is EquipmentKind.BearKnuckles or EquipmentKind.FudgeTwins;

        static string[] BrawlNames(EquipmentKind value)
        {
            if (value == EquipmentKind.GlazeChain)
                return new[] { "Candy", FeedAssembly, "Link 2", "Link 3", "Link 4", "Link 5",
                    "Link 6", "Link 7", "Link 8", "Link 9", "Link 10", "Link 11", "Link 12", "Glaze" };
            return IsBrawlPair(value) || value == EquipmentKind.HoneyHavoc
                ? new[] { "Candy", FeedAssembly } : new[] { "Candy" };
        }

        float brawlSwingAt;
        Transform[] links;

        void PresentBrawl(bool left, bool drawn)
        {
            float age = Time.time - brawlSwingAt;
            float pulse = drawn && age < .36f ? Mathf.Sin(Mathf.PI * age / .36f) : 0;
            if (IsBrawlPair(kind) && paired && feed && pairedFeed)
            {
                if (feed.gameObject.activeSelf == left || pairedFeed.gameObject.activeSelf != left)
                {
                    root.Find("Candy opaque").gameObject.SetActive(left);
                    feed.gameObject.SetActive(!left);
                    paired.Find("Candy opaque").gameObject.SetActive(!left);
                    pairedFeed.gameObject.SetActive(left);
                }
                if (kind == EquipmentKind.BearKnuckles)
                {
                    var squash = new Vector3(1 + .055f*pulse, 1 + .055f*pulse, 1 - .08f*pulse);
                    paired.localScale = root.localScale = Vector3.Scale(root.localScale, squash);
                }
            }
            if (kind == EquipmentKind.HoneyHavoc && feed)
                feed.localPosition = drawn ? new Vector3(.017f*Mathf.Sin(Time.time*8), .012f*Mathf.Cos(Time.time*13), .06f*pulse) : Vector3.zero;
            if (links == null) return;
            // Pivots were baked into one coordinate space. Carry each joint forward from the preceding link.
            const float start = 2.18f * .172f, spacing = .382f * .172f;
            var cursor = Vector3.forward * start;
            float sway = drawn ? 5*Mathf.Sin(Time.time*3) : 0;
            float release = drawn && age < .62f ? Mathf.Sin(Mathf.PI * Mathf.Clamp01(age/.43f)) : 0;
            for (int i = 0; i < links.Length; i++)
            {
                float rest = i == 12 ? 7.59f * .172f : start + i * spacing;
                var turn = Quaternion.Euler((22 + 6*i + sway) * (1-release), -18*pulse, 0);
                if (links[i]) links[i].SetLocalPositionAndRotation(cursor - turn * Vector3.forward * rest, turn);
                cursor += turn * Vector3.forward * (i == 11 ? 7.59f*.172f - rest : spacing);
            }
        }

        Transform Create(EquipmentKind value)
        {
            barrel=null;barrelInitialized=false;
            var root=new GameObject("Visual - "+value).transform;root.SetParent(parent,false);
            var dark=new Color(.065f,.09f,.15f);var cyan=new Color(.1f,.95f,1);var gold=new Color(1,.65f,.12f);
            if (value >= EquipmentKind.MacaronMaul && value <= EquipmentKind.HoneyHavoc)
                TryBuildReviewedWeapon(root, value, value.ToString(), BrawlNames(value));
            else if (value >= EquipmentKind.MapleWaffleSix && value <= EquipmentKind.MelonRush)
                TryBuildReviewedWeapon(root, value, value.ToString(), SugarParts(value));
            else if (value == EquipmentKind.PretzelPinwheel)
                TryBuildReviewedWeapon(MakeFeedAssembly(root), value, value.ToString(), new[] { "Praline disc" });
            else if (value >= EquipmentKind.MidnightMintLMG && value <= EquipmentKind.CherryColaReserve)
                TryBuildReviewedWeapon(root, value, value.ToString(), new[] { "Body", "Animated ammunition assembly" });
            else if(value==EquipmentKind.Blaster)
            {
                BuildDetailedAlienBlaster(root);
            }
            else if (value == EquipmentKind.PoweredArmor)
            {
                Part(root, "Left repulsor shutter", PrimitiveType.Cube, Vector3.zero, new Vector3(.025f,.033f,.006f), dark);
                Part(root, "Right repulsor shutter", PrimitiveType.Cube, Vector3.zero, new Vector3(.025f,.033f,.006f), dark);
                var hinges=new CandyAccessoryMeshes.Builder();
                foreach(float side in new[]{-1f,1f})
                    hinges.Box(new Vector3(side*.030f,0,-.008f),new Vector3(.027f,.036f,.020f));
                MeshPart(root,"Repulsor shutter hinge rails",hinges.Mesh("Repulsor hinge rails"),dark);
            }
            else if(value==EquipmentKind.FlyingHand)
            {
                var hand=new CandyAccessoryMeshes.Builder();hand.Sphere(Vector3.zero,new Vector3(.12f,.035f,.13f));var skeleton=CandyHandSkeleton.Rest(false);
                for(int f=0;f<5;f++)for(int j=0;j<3;j++)hand.Cone(skeleton.Joint(f*4+j)*2,skeleton.Joint(f*4+j+1)*2,.018f,.014f,8);MeshPart(root,"Flying hand power",hand.Mesh("Flying hand preview"),cyan);
            }
            else if(value==EquipmentKind.DualUzi)BuildDetailedSpikeUzi(root);
            else if(value==EquipmentKind.StockPistol)BuildStockPistol(root);
            else if(value==EquipmentKind.CompactSidearm)
            {
                var prefab = Resources.Load<GameObject>("CandyJuiceReload/PvpWaterPistol");
                var view = Object.Instantiate(prefab, root, false).GetComponent<CandyJuiceReloadView>();
                view.transform.localScale = Vector3.one / HandheldScale;
                view.AlignHeld();
                view.ShowIdle(1);
            }
            else if(value==EquipmentKind.NeedleDrill)BuildNeedleDrill(root);
            else if(value==EquipmentKind.FlamingMarshmallow)
            {
                if (!TryBuildReviewedWeapon(root, value, "RoastedMarshmallow", MarshmallowArtParts))
                    BuildArsenalPieces(root,value);
            }
            else if(value==EquipmentKind.LaserClaws)BuildArsenalPieces(root,value);
            else if(value>EquipmentKind.PoweredArmor)BuildArsenal(root,value);
            else if(value==EquipmentKind.DualRifle) BuildDetailedDualRifle(root);
            else if(value==EquipmentKind.SheriffHammer) BuildDetailedRevolver(root);
            else if(value==EquipmentKind.BoxingGlove)BuildDetailedBoxingGlove(root);
            else if(value==EquipmentKind.MurderSword)BuildDetailedMurderSword(root);
            else
            {
                Color color=value==EquipmentKind.MurderSword?new Color(1,.04f,.12f):new Color(.05f,.4f,1);
                Part(root,"Grip",PrimitiveType.Cylinder,Vector3.zero,new Vector3(.065f,.11f,.065f),dark,Quaternion.Euler(90,0,0));
                Part(root,"Guard",PrimitiveType.Cube,new Vector3(0,0,.14f),new Vector3(.32f,.06f,.07f),gold);
                if(value==EquipmentKind.MurderSword){Part(root,"Blade silver fuller",PrimitiveType.Cube,new Vector3(0,.016f,.53f),new Vector3(.025f,.012f,.62f),new Color(.85f,.93f,1));Part(root,"Ruby pommel",PrimitiveType.Sphere,new Vector3(0,0,-.11f),new Vector3(.10f,.10f,.12f),color);Part(root,"Blade",PrimitiveType.Cube,new Vector3(0,0,.53f),new Vector3(.10f,.028f,.70f),color);Part(root,"Blade point",PrimitiveType.Sphere,new Vector3(0,0,.87f),new Vector3(.10f,.028f,.15f),color);}
            }
            if(value==EquipmentKind.FlamingMarshmallow)AddMarshmallowFire(root);
            return root;
        }
        void MeshPart(Transform root,string name,Mesh mesh,Color color)
        {
            var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(root,false);
            go.GetComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.GetComponent<MeshRenderer>();renderer.sharedMaterial=WeaponSurface(material);
            var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",color);block.SetFloat("_Smoothness",.9f);block.SetFloat("_Metallic",.35f);renderer.SetPropertyBlock(block);
        }
        void Part(Transform root,string name,PrimitiveType type,Vector3 position,Vector3 scale,Color color,Quaternion? rotation=null)
        {
            var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(root,false);go.transform.localPosition=position;go.transform.localRotation=rotation??Quaternion.identity;go.transform.localScale=scale;
            var mesh=Resources.GetBuiltinResource<Mesh>(type+".fbx");go.GetComponent<MeshFilter>().sharedMesh=mesh;
            // Built-in FBX bounds differ between primitive types; sizes here are full dimensions.
            var size=scale;if(type==PrimitiveType.Cylinder)size.y*=2;
            var bounds=mesh.bounds;go.transform.localScale=new Vector3(size.x/bounds.size.x,size.y/bounds.size.y,size.z/bounds.size.z);
            go.transform.localPosition=position-go.transform.localRotation*Vector3.Scale(bounds.center,go.transform.localScale);
            var renderer=go.GetComponent<MeshRenderer>();renderer.sharedMaterial=WeaponSurface(material);var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",color);block.SetFloat("_Smoothness",.9f);block.SetFloat("_Metallic",kind==EquipmentKind.BoxingGlove?.12f:.65f);renderer.SetPropertyBlock(block);
        }
    }
}
