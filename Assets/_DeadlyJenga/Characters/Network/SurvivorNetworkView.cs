using System.IO;
using UnityEngine;
using DeadlyJenga.Core;
using DeadlyJenga.CandyPlayers;

namespace DeadlyJenga.CharacterNetwork
{
    // Someone else's survivor (a player or bot) on this machine. No camera, no input.
    // On the host it can also be hit by hazards: pushes and damage go to its owner through the network.
    public sealed class SurvivorNetworkView : MonoBehaviour, INetworkActorView, INetworkActorSnap, IPushable, IDamageable, IHazardMotion, IModeActor, IEnemyActor, IEnemyPose
    {
        NetworkContext context;
        CandyPlayerRig rig;
        CandyAvatarFrame target, frame;
        readonly CandyAvatarFrame[] poseHistory = new CandyAvatarFrame[12];
        readonly double[] poseTimes = new double[12];
        int poseStart, poseCount;
        double poseSpacing = .067, playbackAt;
        CandyEatingPose eatingCandy;
        int color;
        AvatarAppearance appearance;
        EnemySpawnSettings enemy;
        byte blaster;Transform blasterModel;CandyWeaponVisual weaponVisual;
        public bool IsEnemy=>enemy!=null;
        public bool PreparingMelee=>enemy?.preparingMelee==true;
        public string ArchetypeId=>enemy?.archetypeId;
        public float HitDamage=>enemy?.hitDamage??0;
        public void Despawn() { }
        bool active, hasTarget, initialized, suspended;
        string emote; float emoteStart, emoteLength; int lastEmoteBits;
        Quaternion emoteFacing;
        CapsuleCollider collisionBody;
        Vector3 previousFeet, velocity;
        float previousPoseTime;
        string assignedId, displayName;
        int team = -1;
        Color assignedColor = UnityEngine.Color.white;
        bool identityAssigned;
        RaycastHit standingHit;
        float groundProbeAt=-1;
        public string ActorId => string.IsNullOrEmpty(assignedId) ? context.actorId : assignedId;
        public string DisplayName => string.IsNullOrEmpty(displayName) ? gameObject.name : displayName;
        public int Team => team;
        public Color Color => identityAssigned ? assignedColor : rig&&rig.style?rig.style.ColorAt(color & 0xFF):UnityEngine.Color.white;
        public bool Alive => active && !suspended;
        public bool IsBot => IsEnemy||context.actorId!=null&&context.actorId.StartsWith("bot",System.StringComparison.OrdinalIgnoreCase);
        public bool IsLocal => false;
        public Transform Visual => rig ? rig.transform : null;
        public Pose ViewPose => initialized ? new Pose(frame.head,frame.headRotation) : new Pose(target.head,target.headRotation);
        public Pose HandPose(bool left)
        {
            var f=initialized?frame:target;
            eatingCandy?.Apply(ref f);
            var hand=left?f.left:f.right;
            var weapon=(MatchRuntime.Current as IEquipmentRuntime)?.EquipmentFor(ActorId);
            if(weapon?.kind==EquipmentKind.DualUzi&&weapon.drawn)
                return CandyWeaponVisual.DrawnPose(weapon.kind,hand,left,f.scale);
            return new Pose(hand.position,hand.rotation);
        }
        public Rigidbody StandingBody { get { ProbeStanding();return standingHit.collider&&Climbables.TryGet(standingHit.collider,out var owner)?owner.Body:standingHit.rigidbody; } }
        public Vector3 StandingNormal { get { ProbeStanding();return standingHit.collider?standingHit.normal:Vector3.zero; } }
        public bool Grounded { get { ProbeStanding();return standingHit.collider&&standingHit.normal.y>.25f; } }
        void ProbeStanding()
        {
            if(Time.time<groundProbeAt)return;groundProbeAt=Time.time+.1f;
            Physics.Raycast(target.feet+Vector3.up*.08f,Vector3.down,out standingHit,.2f,(1<<Layers.Surface)|1,QueryTriggerInteraction.Ignore);
        }
        public void SetIdentity(string id,string label,int assignedTeam,Color tint)
        { assignedId=id;displayName=label;team=assignedTeam;assignedColor=tint;identityAssigned=true; }
        public void ApplyModeRules(ModeRules rules) { }

        public Vector3 HazardVelocity => velocity;
        public float Health => (enemy?.healthRatio??1)*100;
        public float MaxHealth => 100;
        bool CanBeHit => context.host && !suspended && active && context.sendImpact != null && context.actorId != null;
        public void Push(Vector3 force, GameObject source) { if (CanBeHit) context.sendImpact(context.actorId, force, 0); }
        public void Damage(float amount, GameObject source) { if (CanBeHit) context.sendImpact(context.actorId, Vector3.zero, amount); }
        public void Eliminate(GameObject source) => Damage(10000, source);

        public SurvivorNetworkView Init(NetworkContext networkContext) { context = networkContext; return this; }

        public string NetworkKind => NetworkKinds.Survivor;
        public bool NetworkActive => active;
        public Vector3 NetworkPosition => target.feet;
        public void WriteState(BinaryWriter w) => CharacterWire.WriteSurvivor(w, target, color,appearance,this,null,blaster);

        public void ReadState(BinaryReader r, bool isActive)
        {
            bool restart = !initialized || !active || suspended || !isActive;
            ushort previousTeleport = target.teleportSerial;
            CharacterWire.ReadSurvivor(r, out target, out color,out appearance,out enemy,out blaster);
            restart |= target.teleportSerial != previousTeleport;
            // A connected human cannot grant themselves NPC rules through their visual payload.
            if(context.host)enemy=null;
            if (active && !isActive && rig) Burst();
            active = isActive; suspended = false; hasTarget = true;if(!active)weaponVisual?.Hide();
            if(!active&&blasterModel)blasterModel.gameObject.SetActive(false);
            BufferPose(restart);
            int bits = (color >> 16) & 0xFF;
            if (!active || suspended || bits == 0 || bits > Emotes.Survivor.Length) emote = null;
            else if (bits != lastEmoteBits)
            {
                emote = Emotes.Survivor[bits - 1];
                emoteStart = Time.time;
                emoteLength = CandyEmotePoses.Loops(emote) ? float.PositiveInfinity : CandyEmotePoses.Duration(emote);
                emoteFacing = Quaternion.Euler(0, target.headRotation.eulerAngles.y, 0);
                GameEvents.RaiseEmoted(rig ? rig.gameObject : gameObject, emote);
            }
            lastEmoteBits = active && !suspended ? bits : 0;
            if (context.host || restart) PlaceRoot(context.host ? target : frame);
            initialized = true;
            UpdateCollisionBody();
            if (!rig)
            {
                var avatar = context.localSurvivor ? context.localSurvivor.GetComponent<CandyPlayerAvatar>() : null;
                if (!avatar || !avatar.visualPrefab) return;
                rig = Instantiate(avatar.visualPrefab, transform); rig.ownerCamera = null;
            }
            rig.gameObject.SetActive(active); rig.SetColor(color & 0xFF);rig.SetAppearance(appearance);
            if(IsEnemy&&(ArchetypeId=="longhand"||ArchetypeId=="gum-brute")&&!GetComponent<DeadlyJenga.CastleBots.CandyMayhemEnemyVisual>())gameObject.AddComponent<DeadlyJenga.CastleBots.CandyMayhemEnemyVisual>();
            UpdateCollisionPose();
        }

        // A remote body blocks the local character on both host and guest.
        // Keep its hit target on the same capsule to avoid duplicate contacts.
        void UpdateCollisionBody()
        {
            if (!collisionBody && active)
            {
                var hit = new GameObject("Remote survivor solid capsule");
                hit.layer = Layers.Survivor;
                hit.transform.SetParent(transform, false);
                collisionBody = hit.AddComponent<CapsuleCollider>();
                collisionBody.excludeLayers = ~(1 << Layers.Survivor);
            }
            float dt = Time.time - previousPoseTime;
            velocity = previousPoseTime > 0 && dt > .001f ? Vector3.ClampMagnitude((target.feet - previousFeet) / dt, 60) : Vector3.zero;
            previousFeet = target.feet; previousPoseTime = Time.time;
            if(collisionBody)collisionBody.enabled=active&&!suspended;
            UpdateCollisionPose();
        }

        void UpdateCollisionPose()
        {
            if(!collisionBody||!collisionBody.enabled)return;
            var pose = context.host ? target : frame;
            float height=Mathf.Max(.2f,1.7f*pose.scale);
            float radius=Mathf.Max(.05f,.24f*pose.scale);
            collisionBody.transform.position=pose.feet;
            if(!Mathf.Approximately(collisionBody.height,height))collisionBody.height=height;
            if(!Mathf.Approximately(collisionBody.radius,radius))collisionBody.radius=radius;
            Vector3 center=Vector3.up*height*.5f;
            if(collisionBody.center!=center)collisionBody.center=center;
        }

        // Replay tools: the avatar's walk-cycle memory (see CandyPlayerRig.Gait).
        public CandyPlayerRig.GaitState Gait { get => rig ? rig.Gait : default; set { if (rig) rig.Gait = value; } }

        // Replay tools: skip the easing and stand exactly where the last state says.
        public void SnapToState()
        {
            if (!hasTarget) return;
            BufferPose(true);
            PlaceRoot(frame);
            UpdateCollisionPose();
        }

        void PlaceRoot(CandyAvatarFrame pose) => transform.SetPositionAndRotation(
            pose.feet, Quaternion.Euler(0, pose.headRotation.eulerAngles.y, 0));

        void BufferPose(bool restart)
        {
            double now = Time.unscaledTimeAsDouble;
            if (poseCount != 0 && !restart)
            {
                int last = (poseStart + poseCount - 1) % poseTimes.Length;
                double gap = now - poseTimes[last];
                if (gap <= .001)
                {
                    poseHistory[last] = target;
                    return;
                }
                float snapDistance = Mathf.Max(3, (float)gap * 35);
                restart = gap > .4 || (poseHistory[last].feet - target.feet).sqrMagnitude > snapDistance * snapDistance;
                if (!restart) poseSpacing += (System.Math.Min(gap, .15) - poseSpacing) * .15;
            }
            if (restart || poseCount == 0)
            {
                poseStart = poseCount = 0;
                poseSpacing = .067;
                playbackAt = now - poseSpacing;
                frame = target;
            }
            if (poseCount == poseTimes.Length)
            {
                poseStart = (poseStart + 1) % poseTimes.Length;
                poseCount--;
            }
            int next = (poseStart + poseCount++) % poseTimes.Length;
            poseTimes[next] = now;
            poseHistory[next] = target;
        }

        void SamplePose()
        {
            if (poseCount < 2) { frame = target; return; }
            double delay = System.Math.Clamp(poseSpacing * 1.35, .05, .14);
            playbackAt = System.Math.Max(playbackAt, Time.unscaledTimeAsDouble - delay);
            while (poseCount > 2 && poseTimes[(poseStart + 1) % poseTimes.Length] <= playbackAt)
            {
                poseStart = (poseStart + 1) % poseTimes.Length;
                poseCount--;
            }
            int end = (poseStart + 1) % poseTimes.Length;
            var from = poseHistory[poseStart];
            var to = poseHistory[end];
            float t = Mathf.Clamp01((float)((playbackAt - poseTimes[poseStart]) / (poseTimes[end] - poseTimes[poseStart])));
            frame = t < .5f ? from : to;
            frame.feet = Vector3.Lerp(from.feet, to.feet, t);
            frame.head = Vector3.Lerp(from.head, to.head, t);
            frame.headRotation = Quaternion.Slerp(from.headRotation, to.headRotation, t);
            frame.left = Blend(from.left, to.left, t);
            frame.right = Blend(from.right, to.right, t);
        }

        public void Render(float dt)
        {
            eatingCandy = CandyEatingPose.Track(gameObject, eatingCandy);
            if (!hasTarget || !active || !rig) return;
            SamplePose();
            if (!context.host) PlaceRoot(frame);
            UpdateCollisionPose();
            bool generatedActor = IsBot || context.actorId?.StartsWith("lobby-bot:", System.StringComparison.Ordinal) == true;
            var rendered = generatedActor ? frame : CandyPlayerRig.UprightTrackingPose(frame);
            bool eating = eatingCandy?.Apply(ref rendered) == true;
            bool grounded = !target.airborne;
            rig.ApplyFrame(rendered, grounded, dt);
            var equipment=(MatchRuntime.Current as IEquipmentRuntime)?.EquipmentFor(ActorId)??new EquipmentState();
            bool held = equipment.drawn && equipment.kind >= EquipmentKind.Blaster && equipment.kind != EquipmentKind.PoweredArmor;
            bool twoHanded = held && EquipmentSpecifications.Get(equipment.kind).twoHanded;
            if (!eating && emote != null)
            {
                float age = Time.time - emoteStart;
                if (age >= emoteLength) emote = null;
                else
                {
                    rendered.headRotation = emoteFacing;
                    rendered = CandyEmotePoses.Pose(rendered, emote, age, emoteLength);
                    if (held && !twoHanded)
                    {
                        bool paired = equipment.kind is EquipmentKind.DualUzi or EquipmentKind.LaserClaws;
                        if (equipment.leftHanded || paired) SurvivorMoments.KeepGrip(ref rendered.left, frame.left);
                        if (!equipment.leftHanded || paired) SurvivorMoments.KeepGrip(ref rendered.right, frame.right);
                    }
                    rig.ApplyFrame(rendered, grounded, 0);
                }
            }
            if(IsEnemy)rig.SetTint(new Color(.035f,.045f,.065f));
            weaponVisual??=new CandyWeaponVisual(transform,rig.style?rig.style.material:null,rig);
            weaponVisual.SetCosmeticColor(rig.BaseAppearanceColor);
            weaponVisual.Present(equipment,rendered,active&&!suspended,emote!=null&&twoHanded);
        }

        public void Suspend() { emote = null; lastEmoteBits = 0; weaponVisual?.Hide();suspended = true; if (collisionBody) collisionBody.enabled = false; }

        // Someone else's survivor just disappeared (eliminated): let the effects burst it.
        void Burst()
        {
            var colors = rig.style ? rig.style.colors : null;
            var c = colors != null && colors.Length > 0 ? colors[(color & 0xFF) % colors.Length] : Color.white;
            GameEvents.RaiseBodyBurst(rig.gameObject, frame.feet, c, "A player", false);
            emote = null;
        }

        static CandyHandPose Blend(CandyHandPose from, CandyHandPose to, float t)
        {
            var hand = t < .5f ? from : to;
            hand.position = Vector3.Lerp(from.position, to.position, t);
            hand.rotation = Quaternion.Slerp(from.rotation, to.rotation, t);
            return hand;
        }

        void OnDestroy() { eatingCandy?.Stop(); if (rig) Destroy(rig.gameObject); }
    }
}
