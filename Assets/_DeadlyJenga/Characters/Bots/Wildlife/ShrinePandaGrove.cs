using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Wildlife
{
    // Ambient wildlife belongs to this island instance. The walking loops stay on its flat crown.
    public sealed class ShrinePandaGrove : MonoBehaviour
    {
        [SerializeField] Material coat;
        static readonly string[] Builds = { "Original", "Willow", "Boulder", "Dumpling", "Cub" };
        static readonly Vector2[] Centers = { new(-5.9f,-2.6f), new(-2.8f,.05f), new(.15f,-3.8f), new(3.5f,-.45f), new(6.4f,-3.25f) };
        readonly Resident[] residents = new Resident[5];
        Transform population;
        float shoreHeight;

        void Start()
        {
            shoreHeight = (Services.World?.WaterHeight(transform.position) ?? transform.position.y + .08f)
                + transform.lossyScale.y * .53f;
            population = new GameObject("Bamboo island pandas").transform;
            population.SetParent(transform.parent.parent,false);
            population.position = new Vector3(transform.position.x, shoreHeight, transform.position.z);
            population.rotation = transform.rotation;
            for (int i = 0; i < Builds.Length; i++)
            {
                residents[i] = LoadResident(population,coat,i,Centers[i]);
            }
        }

        internal static Resident CreateBeachPanda(Transform clearing) => CreateBeachResident(clearing, 3, Vector2.zero);

        internal static Resident CreateBeachCub(Transform clearing)
            => CreateBeachResident(clearing, 4, new Vector2(.2f, 3f));

        static Resident CreateBeachResident(Transform clearing, int index, Vector2 center)
            => LoadResident(clearing, Resources.Load<Material>("ShrinePandas/Beach panda coat"), index, center, true);

        static Resident LoadResident(Transform parent,Material coat,int i,Vector2 center,bool followGround=false)
        {
            string path = "ShrinePandas/" + Builds[i];
            var prefab = Resources.Load<GameObject>(path);
            if (!prefab) { Debug.LogError("Missing grove panda: " + Builds[i],parent); return null; }
            var model = Instantiate(prefab,parent);
            model.name = Builds[i];
            var animation = model.GetComponentInChildren<Animation>();
            var clip = animation ? animation.clip : null;
            if (!clip)
                foreach (var take in Resources.LoadAll<AnimationClip>(path))
                    if (!take.name.StartsWith("__preview__")) { clip = take; break; }
            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            if (!clip || !skin || !coat)
            {
                Debug.LogError("Incomplete grove panda asset: " + Builds[i],model);
                Destroy(model);
                return null;
            }
            if (animation) { animation.Stop(); animation.enabled = false; }
            skin.sharedMaterial = coat;
            return new Resident(model,clip,skin,i,center,followGround);
        }

        void Update()
        {
            foreach (var resident in residents) resident?.Step(Time.deltaTime);
        }

        void OnEnable() { if (population) population.gameObject.SetActive(true); }
        void OnDisable() { if (population) population.gameObject.SetActive(false); }

        void OnDestroy()
        {
            if (population) Destroy(population.gameObject);
        }

        internal sealed class Resident
        {
            enum Activity { Walk, Sit, Eat, Stand }
            readonly GameObject model;
            readonly AnimationClip clip;
            readonly int index;
            readonly Vector2 center;
            readonly bool followGround;
            readonly float radius, speed;
            readonly Quaternion facingCorrection;
            Activity activity;
            float angle, elapsed, duration, stride;
            int stops;
            // A shove slides the panda off its loop; it then drifts back.
            Vector3 shove, shoveVelocity;
            Collider body;
            Transform headPivot;
            internal Collider Body => body;

            public Resident(GameObject model, AnimationClip clip, SkinnedMeshRenderer skin, int index,Vector2 center,bool followGround)
            {
                this.model = model;
                this.clip = clip;
                this.index = index;
                this.center=center;
                this.followGround=followGround;
                radius = index == 4 ? .82f : 1.20f;
                speed = index == 4 ? .42f : .55f + .055f * index;
                angle = index * 2.39996f;
                duration = 4.1f + index * 1.9f;
                Sample(0);
                // Use the imported walking pose to account for FBX forward-axis conversion.
                Transform head = null;
                foreach (var bone in skin.bones)
                {
                    if (bone && bone.name == "Head") head = bone;
                }
                headPivot = head;
                Vector3 forward = Vector3.forward;
                if (head)
                {
                    var local = model.transform.InverseTransformPoint(head.position);
                    local.x = 0;
                    local.y = 0;
                    if (local.sqrMagnitude > .001f) forward = local.normalized;
                }
                facingCorrection = Quaternion.Inverse(Quaternion.LookRotation(forward));
                Place();
                if (followGround) AddBody(skin);
            }

            // The Marina beach panda gets a kinematic capsule fitted to its walking pose,
            // so players bump into it instead of walking through it.
            void AddBody(SkinnedMeshRenderer skin)
            {
                // The sampled bones outline the skeleton (head to tail, feet to back).
                var root = model.transform;
                var bones = skin.bones;
                if (bones.Length == 0) return;
                var bounds = new Bounds(root.InverseTransformPoint(skin.rootBone ? skin.rootBone.position : root.position), Vector3.zero);
                foreach (var bone in bones) if (bone) bounds.Encapsulate(root.InverseTransformPoint(bone.position));

                // Sizes in metres, then back into the model's own units for the collider.
                float scale = Mathf.Max(root.lossyScale.x, .0001f);
                float length = Mathf.Clamp(bounds.size.z * scale, .5f, 2f);
                float radius = Mathf.Clamp(Mathf.Max(Mathf.Min(bounds.size.x, bounds.size.y) * scale * .5f, length * .22f), .15f, .5f);

                // Ignore Raycast: ground probes skip the panda, but players still collide with it.
                model.layer = 2;
                var capsule = model.AddComponent<CapsuleCollider>();
                capsule.direction = 2; // along the body, head to tail
                capsule.center = new Vector3(bounds.center.x, Mathf.Max(bounds.center.y, radius / scale), bounds.center.z);
                capsule.radius = radius / scale;
                capsule.height = Mathf.Max(length, radius * 2) / scale;
                // The rounded end of the long capsule leaves the upper rump open.
                var back = model.AddComponent<BoxCollider>();
                float backHeight = Mathf.Clamp(bounds.size.y * scale + .20f, .55f, 1.12f);
                back.center = new Vector3(bounds.center.x, Mathf.Max(capsule.center.y, backHeight * .52f / scale),
                    bounds.center.z - length * .19f / scale);
                back.size = new Vector3(radius * 1.65f, backHeight, length * .60f) / scale;
                var physicsBody = model.AddComponent<Rigidbody>();
                physicsBody.isKinematic = true;
                physicsBody.useGravity = false;
                model.AddComponent<PandaBody>().resident = this;
                body = capsule;
            }

            // force is a velocity change in m/s (IPushable).
            internal void Shove(Vector3 force)
            {
                var local = model.transform.parent.InverseTransformDirection(force);
                local.y = 0;
                shoveVelocity = Vector3.ClampMagnitude(shoveVelocity + local, 2.5f);
            }

            // Walking into the panda nudges it away from the player.
            internal void Bump(Vector3 player, float dt)
            {
                if (!body) return;
                var feet = player + Vector3.up * .5f;
                var gap = body.ClosestPoint(feet) - feet;
                gap.y = 0;
                if (gap.sqrMagnitude > .16f) return;
                var away = model.transform.position - player;
                away.y = 0;
                if (away.sqrMagnitude > .0001f) Shove(away.normalized * 3 * dt);
            }

            void StepShove(float dt)
            {
                if (shove == Vector3.zero && shoveVelocity == Vector3.zero) return;
                shove = Vector3.ClampMagnitude(shove + shoveVelocity * dt, 1.2f);
                shoveVelocity *= Mathf.Exp(-5 * dt);
                shove = Vector3.MoveTowards(shove, Vector3.zero, .25f * dt);
                if (shove.sqrMagnitude < .0001f && shoveVelocity.sqrMagnitude < .0001f) shove = shoveVelocity = Vector3.zero;
                if (activity != Activity.Walk) Place();
            }

            void Place()
            {

                var direction = index % 2 == 0 ? 1 : -1;
                model.transform.localPosition = new Vector3(center.x + radius*Mathf.Cos(angle),0,center.y + radius*Mathf.Sin(angle)) + shove;
                if (followGround && Physics.Raycast(model.transform.position+Vector3.up,Vector3.down,out var hit,2,
                    IslandWildlife.GroundMask,QueryTriggerInteraction.Ignore))
                    model.transform.position=hit.point;
                var tangent = direction * new Vector3(-Mathf.Sin(angle),0,Mathf.Cos(angle));
                model.transform.localRotation = Quaternion.LookRotation(tangent) * facingCorrection;
            }

            void Sample(float frame)
            {
                clip.SampleAnimation(model, clip.length * Mathf.Clamp01(frame / 96f));
                if (!headPivot) return;
                // Layer weight shifts and attention over the authored contact poses.
                float clock = elapsed + index * .47f;
                float glance = Mathf.Sin(clock * 1.7f + Mathf.Sin(clock * .81f));
                float roll = activity == Activity.Walk ? Mathf.Sin(stride * Mathf.PI * 2) * 1.8f : 0;
                float chew = activity == Activity.Eat ? Mathf.Sin(clock * 11.5f) * 1.7f : 0;
                headPivot.localRotation *= Quaternion.Euler(chew, glance * (activity == Activity.Walk ? 4.5f : 2.4f), roll);
            }

            public void Step(float dt)
            {
                StepShove(dt);
                elapsed += dt;
                if (activity == Activity.Walk)
                {
                    angle += (index % 2 == 0 ? 1 : -1) * speed * dt / radius;
                    float previous = stride;
                    stride = Mathf.Repeat(stride + dt * speed / (index == 4 ? .39f : .72f),1);
                    Sample(stride * 24);
                    Place();
                    // Begin lowering at the matching gait contact, avoiding a pose snap.
                    if (elapsed >= duration && stride < previous) Begin(Activity.Sit,1.1f);
                    return;
                }
                if (activity == Activity.Sit)
                {
                    Sample(24 + 24 * Mathf.SmoothStep(0, 1, elapsed / duration));
                    if (elapsed >= duration) Begin(Activity.Eat,4 + (index + stops) % 4);
                }
                else if (activity == Activity.Eat)
                {
                    Sample(48 + 24*Mathf.Repeat(elapsed,1));
                    if (elapsed >= duration) Begin(Activity.Stand,1.15f);
                }
                else
                {
                    Sample(72 + 24 * Mathf.SmoothStep(0, 1, elapsed / duration));
                    if (elapsed >= duration)
                    {
                        stops++;
                        stride = 0;
                        Begin(Activity.Walk,6 + (index*3 + stops*5) % 8);
                    }
                }
            }

            void Begin(Activity next,float seconds)
            {
                activity = next;
                duration = seconds;
                elapsed = 0;
            }
        }
    }

    // Lets knives and disasters shove the Marina beach panda (Core's IPushable).
    public sealed class PandaBody : MonoBehaviour, IPushable
    {
        internal ShrinePandaGrove.Resident resident;
        public void Push(Vector3 force, GameObject source) => resident?.Shove(force);
    }
}
