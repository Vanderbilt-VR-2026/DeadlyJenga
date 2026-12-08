using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadlyJenga.CastlePrototype
{
    // Original members retain their query bodies while this diagnostic owns native contact.
    public sealed class WalledDetachedCompound : IDisposable
    {
        const int ProxyLayer = 2; // Built-in Ignore Raycast.
        const int ContactLayers = (1 << ProxyLayer) | (1 << Layers.Block) | 1;
        const float MaxSpan = 4f;
        const float PositionTolerance = .002f;
        readonly List<Member> members = new();
        Collider[] diagnosticHits;
        Rigidbody aggregate;
        GameObject liveEarthquake;
        Func<WalledDetachedCompound, Bounds, bool> liveEarthquakeGuard;

        internal int AcceptedEarthquakeImpulses { get; private set; }
        internal int RejectedEarthquakeImpulses { get; private set; }

        sealed class Member
        {
            public CastleBlock block;
            public BoxCollider box, contact;
            public int queryPriority;
            public Vector3 localPosition, localCenterOfMass, inertia;
            public Quaternion localRotation, localInertiaRotation;
            public CastleDebris.WalledFarColliderOverride filter;
            public CollisionDetectionMode detection;
            public RigidbodyInterpolation interpolation;
        }

        public Rigidbody Body => aggregate;
        internal int MemberCount => members.Count;

        public static WalledDetachedCompound TryCreate(Scene scene, IReadOnlyList<CastleBlock> blocks,
            Bounds protectedArea) => scene.GetPhysicsScene() != Physics.defaultPhysicsScene
                ? TryCreateCompound(scene, blocks, protectedArea) : null;

        internal static WalledDetachedCompound TryCreateLive(Scene scene, IReadOnlyList<CastleBlock> blocks)
            => scene.GetPhysicsScene() == Physics.defaultPhysicsScene ? TryCreateCompound(scene, blocks, default) : null;

        static WalledDetachedCompound TryCreateCompound(Scene scene, IReadOnlyList<CastleBlock> blocks,
            Bounds protectedArea)
        {
            var physics = scene.GetPhysicsScene();
            if (blocks == null || blocks.Count < 2 || blocks.Count > 4 || InteractionRequiresNative()) return null;

            var shapes = new List<BoxCollider>(blocks.Count);
            var occupied = default(Bounds);
            float mass = 0, density = 0;
            Vector3 center = Vector3.zero, momentum = Vector3.zero;
            foreach (var block in blocks)
            {
                if (!block || block.gameObject.scene != scene || !block.isActiveAndEnabled ||
                    block.HasDetachedCompound || !block.TryGetComponent<BoxCollider>(out var box) ||
                    !box.enabled || box.isTrigger || box.gameObject.layer != Layers.Block || shapes.Contains(box)) return null;
                var body = block.Body;
                if (!body || body.isKinematic || body.IsSleeping() || !body.useGravity ||
                    body.constraints != RigidbodyConstraints.None || body.linearVelocity.y >= -.4f ||
                    body.angularVelocity.sqrMagnitude > .01f || block.TryGetComponent<Joint>(out _)) return null;
                var bounds = box.bounds;
                var size = Vector3.Scale(box.size, box.transform.lossyScale);
                float currentDensity = body.mass / Mathf.Abs(size.x * size.y * size.z);
                if (!float.IsFinite(currentDensity)) return null;
                if (shapes.Count == 0)
                {
                    density = currentDensity;
                    occupied = bounds;
                }
                else
                {
                    var first = blocks[0].Body;
                    if (!Mathf.Approximately(currentDensity, density) || box.sharedMaterial != shapes[0].sharedMaterial ||
                        Quaternion.Angle(body.rotation, first.rotation) > .01f ||
                        (body.linearVelocity - first.linearVelocity).sqrMagnitude > .016f ||
                        body.linearDamping != first.linearDamping || body.angularDamping != first.angularDamping) return null;
                    occupied.Encapsulate(bounds);
                }
                center += body.mass * body.worldCenterOfMass;
                momentum += body.mass * body.linearVelocity;
                mass += body.mass;
                shapes.Add(box);
            }
            if (occupied.size.x > MaxSpan || occupied.size.y > MaxSpan || occupied.size.z > MaxSpan ||
                (protectedArea.extents != Vector3.zero && occupied.Intersects(protectedArea)) ||
                !Connected(shapes) || HasOtherContact(physics, shapes))
                return null;

            var compound = new WalledDetachedCompound();
            compound.Create(scene, blocks, shapes, center / mass, momentum / mass, mass);
            return compound;
        }

        internal static bool InteractionRequiresNative()
        {
            if (Services.Session?.Multiplayer != null) return true;
            foreach (var hand in Tracked.Flyers)
                if (hand.Interactive) return true;
            return false;
        }

        static bool Connected(List<BoxCollider> shapes)
        {
            var reached = new HashSet<BoxCollider> { shapes[0] };
            for (int round = 0; round < shapes.Count; round++)
            foreach (var shape in shapes)
            {
                if (reached.Contains(shape)) continue;
                foreach (var other in shapes)
                {
                    if (!reached.Contains(other) || !ShareFace(shape.bounds, other.bounds)) continue;
                    reached.Add(shape);
                    break;
                }
            }
            return reached.Count == shapes.Count;
        }

        internal static bool ShareFace(Bounds a, Bounds b)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                if (Mathf.Min(Mathf.Abs(a.max[axis] - b.min[axis]), Mathf.Abs(b.max[axis] - a.min[axis])) >
                    PositionTolerance) continue;
                int u = (axis + 1) % 3, v = (axis + 2) % 3;
                float overlapU = Mathf.Min(a.max[u], b.max[u]) - Mathf.Max(a.min[u], b.min[u]);
                float overlapV = Mathf.Min(a.max[v], b.max[v]) - Mathf.Max(a.min[v], b.min[v]);
                float smallerFace = Mathf.Min(a.size[u] * a.size[v], b.size[u] * b.size[v]);
                if (overlapU > 0 && overlapV > 0 && overlapU * overlapV >= smallerFace * .5f) return true;
            }
            return false;
        }

        static bool HasOtherContact(PhysicsScene physics, List<BoxCollider> shapes)
        {
            var hits = new Collider[32];
            foreach (var shape in shapes)
            {
                var bounds = shape.bounds;
                int count = physics.OverlapBox(bounds.center, bounds.extents + Vector3.one * .02f, hits,
                    Quaternion.identity, ContactLayers, QueryTriggerInteraction.Ignore);
                if (count == hits.Length) return true;
                for (int i = 0; i < count; i++)
                    if (hits[i] && !(hits[i] is BoxCollider box && shapes.Contains(box))) return true;
            }
            return false;
        }

        void Create(Scene scene, IReadOnlyList<CastleBlock> blocks, List<BoxCollider> shapes,
            Vector3 center, Vector3 velocity, float mass)
        {
            var root = new GameObject("Walled detached compound witness") { layer = ProxyLayer };
            SceneManager.MoveGameObjectToScene(root, scene);
            var first = blocks[0].Body;
            root.transform.SetPositionAndRotation(center, first.rotation);
            aggregate = root.AddComponent<Rigidbody>();
            aggregate.mass = mass;
            aggregate.linearDamping = first.linearDamping;
            aggregate.angularDamping = first.angularDamping;
            aggregate.solverIterations = first.solverIterations;
            aggregate.solverVelocityIterations = first.solverVelocityIterations;
            aggregate.collisionDetectionMode = first.collisionDetectionMode;

            Vector3 angularMomentum = Vector3.zero;
            for (int i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                var body = block.Body;
                var box = shapes[i];
                Quaternion inertiaFrame = body.rotation * body.inertiaTensorRotation;
                angularMomentum += inertiaFrame * Vector3.Scale(body.inertiaTensor,
                    Quaternion.Inverse(inertiaFrame) * body.angularVelocity);
                angularMomentum += Vector3.Cross(body.worldCenterOfMass - center, body.mass * body.linearVelocity);
                var member = new Member
                {
                    block = block, box = box, localPosition = root.transform.InverseTransformPoint(body.position),
                    localRotation = Quaternion.Inverse(root.transform.rotation) * body.rotation,
                    localCenterOfMass = root.transform.InverseTransformPoint(body.worldCenterOfMass),
                    localInertiaRotation = Quaternion.Inverse(root.transform.rotation) * inertiaFrame,
                    inertia = body.inertiaTensor,
                    detection = body.collisionDetectionMode, interpolation = body.interpolation
                };
                var child = new GameObject("Exact contact box") { layer = ProxyLayer };
                SceneManager.MoveGameObjectToScene(child, scene);
                child.transform.SetParent(root.transform, false);
                child.transform.SetPositionAndRotation(box.transform.TransformPoint(box.center), body.rotation);
                var contact = child.AddComponent<BoxCollider>();
                var scale = box.transform.lossyScale;
                contact.size = Vector3.Scale(box.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                contact.sharedMaterial = box.sharedMaterial;
                contact.contactOffset = box.contactOffset;
                contact.excludeLayers = ~ContactLayers;
                contact.layerOverridePriority = int.MaxValue - 1;
                member.contact = contact;
                member.filter = new CastleDebris.WalledFarColliderOverride(box);
                // Unity clamps the requested priority. Keep the effective value for later validation.
                member.queryPriority = box.layerOverridePriority;
                members.Add(member);
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.interpolation = RigidbodyInterpolation.None;
                body.isKinematic = true;
                block.SetDetachedCompound(this);
            }
            aggregate.centerOfMass = Vector3.zero;
            aggregate.ResetInertiaTensor();
            aggregate.linearVelocity = velocity;
            Quaternion frame = aggregate.rotation * aggregate.inertiaTensorRotation;
            Vector3 localAngular = Quaternion.Inverse(frame) * angularMomentum;
            Vector3 tensor = aggregate.inertiaTensor;
            aggregate.angularVelocity = frame * new Vector3(localAngular.x / tensor.x, localAngular.y / tensor.y,
                localAngular.z / tensor.z);
        }

        public void ApplyDistantImpulse(CastleBlock block, Vector3 deltaVelocity)
        {
            if (!aggregate || InteractionRequiresNative())
            {
                Split();
                if (block) block.Push(deltaVelocity, null);
                return;
            }
            foreach (var member in members)
            {
                if (member.block != block) continue;
                aggregate.AddForceAtPosition(deltaVelocity * block.Body.mass, GetWorldPosition(member), ForceMode.Impulse);
                GameEvents.RaisePushed(block.gameObject, deltaVelocity);
                break;
            }
        }

        public bool TryApplyIsolatedDiagnosticDelta(Rigidbody original, Vector3 linearDelta, Vector3 angularDelta,
            Bounds protectedArea, float waterHeight, float leadSeconds, out (string Detail, Collider Support) rejection)
        {
            rejection = default;
            if (!aggregate || !original)
            {
                rejection = ("missing aggregate or receiver", null);
                return false;
            }
            var physics = aggregate.gameObject.scene.GetPhysicsScene();
            if (physics == Physics.defaultPhysicsScene)
            {
                rejection = ("default physics scene", null);
                return false;
            }

            Member receiver = null;
            foreach (var member in members)
                if (member.block && member.block.Body == original) { receiver = member; break; }
            if (receiver == null)
            {
                rejection = ($"original body {original.GetInstanceID()} is not a member", null);
                return false;
            }

            var proxy = aggregate;
            if (Services.Session is not IWorldAuthority { HasWorldAuthority: true })
                rejection = ($"local world authority unavailable ({Services.Session?.GetType().Name ?? "no session"})", null);
            else if (InteractionRequiresNative())
                rejection = ($"native interaction required (transport={Services.Session?.Multiplayer != null})", null);
            else if (!Finite(linearDelta) || !Finite(angularDelta) || !Finite(protectedArea.center) ||
                !Finite(protectedArea.extents) || protectedArea.extents.x <= 0 || protectedArea.extents.y <= 0 ||
                protectedArea.extents.z <= 0 || !float.IsFinite(waterHeight) || !float.IsFinite(leadSeconds) ||
                leadSeconds <= 0 || leadSeconds > .25f)
                rejection = ($"invalid impulse or guard inputs linear={linearDelta:F4} angular={angularDelta:F4} " +
                             $"protected={protectedArea} water={waterHeight:R} lead={leadSeconds:R}", null);
            else if (FirstInvalidOriginalQuery() is { } member)
            {
                var box = member.box;
                rejection = (box
                    ? $"original query rights invalid collider={box.GetInstanceID()} enabled={box.enabled} " +
                      $"trigger={box.isTrigger} layer={box.gameObject.layer} exclude={box.excludeLayers.value:X8} " +
                      $"priority={box.layerOverridePriority} installed={member.queryPriority} " +
                      $"contactPriority={(member.contact ? member.contact.layerOverridePriority : -1)}"
                    : "original query box missing", null);
            }

            if (rejection.Detail != null)
            {
                Split();
                return false;
            }

            ComputeImpulse(receiver, linearDelta, angularDelta, out var nextLinear, out var nextAngular);
            if (!Finite(nextLinear) || !Finite(nextAngular))
                rejection = ($"nonfinite proposed momentum linear={nextLinear:F4} spin={nextAngular:F4} inertia={proxy.inertiaTensor:F4}", null);
            else if (nextAngular.sqrMagnitude > proxy.maxAngularVelocity * proxy.maxAngularVelocity)
                rejection = ($"proposed spin exceeds limit spin={nextAngular:F4} limit={proxy.maxAngularVelocity:R}", null);
            else
                rejection = FirstLocalForecastObstruction(physics, protectedArea, waterHeight, leadSeconds, nextLinear, nextAngular);

            if (rejection.Detail != null)
            {
                Split();
                return false;
            }

            // The same fixed step may restore this compound before PhysX simulates. Update momentum now.
            proxy.linearVelocity = nextLinear;
            proxy.angularVelocity = nextAngular;
            proxy.WakeUp();
            return true;
        }

        internal void ArmLiveEarthquake(GameObject quake, Func<WalledDetachedCompound, Bounds, bool> guard)
        {
            liveEarthquake = quake;
            liveEarthquakeGuard = guard;
        }

        internal bool TryApplyLiveEarthquakeDelta(CastleBlock block, Vector3 linearDelta, Vector3 angularDelta, GameObject source)
        {
            if (!aggregate || liveEarthquakeGuard == null) return false;
            Member receiver = null;
            foreach (var member in members)
                if (member.block == block) { receiver = member; break; }

            if (receiver != null && liveEarthquake && source == liveEarthquake && !InteractionRequiresNative() &&
                MatchesOriginalQueries())
            {
                ComputeImpulse(receiver, linearDelta, angularDelta, out var velocity, out var spin);
                if (Finite(velocity) && Finite(spin) && spin.sqrMagnitude <= aggregate.maxAngularVelocity * aggregate.maxAngularVelocity &&
                    liveEarthquakeGuard(this, ProjectedEarthquakeBounds(velocity, spin)))
                {
                    aggregate.linearVelocity = velocity;
                    aggregate.angularVelocity = spin;
                    aggregate.WakeUp();
                    AcceptedEarthquakeImpulses++;
                    return true;
                }
            }

            RejectedEarthquakeImpulses++;
            Split();
            Physics.SyncTransforms();
            return false;
        }

        void ComputeImpulse(Member member, Vector3 linearDelta, Vector3 angularDelta, out Vector3 velocity, out Vector3 spin)
        {
            var proxy = aggregate;
            var center = proxy.worldCenterOfMass;
            var memberCenter = proxy.position + proxy.rotation * member.localCenterOfMass;
            var memberFrame = proxy.rotation * member.localInertiaRotation;
            var linearImpulse = member.block.Body.mass * linearDelta;
            var spinImpulse = memberFrame * Vector3.Scale(member.inertia, Quaternion.Inverse(memberFrame) * angularDelta);
            var angularImpulse = spinImpulse + Vector3.Cross(memberCenter - center, linearImpulse);
            var compoundFrame = proxy.rotation * proxy.inertiaTensorRotation;
            var principalTorque = Quaternion.Inverse(compoundFrame) * angularImpulse;
            var inertia = proxy.inertiaTensor;
            velocity = proxy.linearVelocity + linearImpulse / proxy.mass;
            spin = proxy.angularVelocity + compoundFrame *
                new Vector3(principalTorque.x / inertia.x, principalTorque.y / inertia.y, principalTorque.z / inertia.z);
        }

        Bounds ProjectedEarthquakeBounds(Vector3 velocity, Vector3 spin)
        {
            const float lead = .13f;
            var center = aggregate.worldCenterOfMass;
            var drift = velocity * lead;
            var fall = Physics.gravity * (.5f * lead * lead);
            var translationMin = Vector3.Min(Vector3.zero, drift) + Vector3.Min(Vector3.zero, fall);
            var translationMax = Vector3.Max(Vector3.zero, drift) + Vector3.Max(Vector3.zero, fall);
            float turn = spin.magnitude * lead;
            var swept = new Bounds(center, Vector3.zero);

            foreach (var member in members)
            {
                var shape = member.box.bounds;
                var position = GetWorldPosition(member);
                float radius = shape.extents.magnitude + (shape.center - member.block.Body.position).magnitude;
                float arc = (position - center).magnitude * Mathf.Min(2, turn);
                var sweepCenter = position + (translationMin + translationMax) * .5f;
                var sweepSize = Vector3.one * (2 * (radius + arc)) + translationMax - translationMin;
                swept.Encapsulate(new Bounds(sweepCenter, sweepSize));
            }
            return swept;
        }

        static bool Finite(Vector3 value) =>
            float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);

        (string Detail, Collider Support) FirstLocalForecastObstruction(PhysicsScene physics, Bounds protectedArea,
            float waterHeight, float leadSeconds, Vector3 nextLinear, Vector3 nextAngular)
        {
            diagnosticHits ??= new Collider[36];
            var center = aggregate.worldCenterOfMass;
            var predictedCenter = center + nextLinear * leadSeconds + Physics.gravity * (.5f * leadSeconds * leadSeconds);
            var turn = nextAngular.magnitude * leadSeconds;
            Quaternion rotation = turn > .0001f
                ? Quaternion.AngleAxis(turn * Mathf.Rad2Deg, nextAngular.normalized)
                : Quaternion.identity;
            foreach (var member in members)
            {
                if (!member.block || !member.box || !member.block.isActiveAndEnabled)
                    return ("forecast member or query box inactive", null);
                var body = member.block.Body;
                var position = GetWorldPosition(member);
                var shape = member.box.bounds;
                float radius = shape.extents.magnitude + (shape.center - body.position).magnitude;
                float angularArc = (position - center).magnitude * Mathf.Min(2, turn);
                var envelope = new Bounds(position, Vector3.one * (2 * (radius + angularArc)));
                envelope.Encapsulate(new Bounds(predictedCenter + rotation * (position - center),
                    Vector3.one * (2 * radius)));
                if (envelope.Intersects(protectedArea))
                    return ($"protected actor envelope member={body.GetInstanceID()} forecast={envelope}", null);
                if (envelope.min.y <= waterHeight)
                    return ($"water envelope member={body.GetInstanceID()} minY={envelope.min.y:R} water={waterHeight:R}", null);
                int count = physics.OverlapBox(envelope.center, envelope.extents, diagnosticHits, Quaternion.identity,
                    ContactLayers, QueryTriggerInteraction.Ignore);
                Collider blocker = null;
                for (int i = 0; i < count; i++)
                {
                    var hit = diagnosticHits[i];
                    diagnosticHits[i] = null;
                    if (!hit || hit.attachedRigidbody == aggregate || hit is BoxCollider own && Owns(own)) continue;
                    if (!blocker) blocker = hit;
                }
                if (count == diagnosticHits.Length)
                    return ($"support query full member={body.GetInstanceID()} hits={count} forecast={envelope}", null);
                if (blocker)
                    return ($"native support member={body.GetInstanceID()} collider={blocker.name} " +
                            $"id={blocker.GetInstanceID()} layer={blocker.gameObject.layer} forecast={envelope}", blocker);
            }
            return default;
        }

        public bool SyncOrSplit(Bounds protectedArea, float waterHeight, float leadSeconds)
        {
            if (!aggregate) return false;
            if (InteractionRequiresNative())
            {
                Split();
                return false;
            }
            foreach (var member in members)
            {
                if (!member.block || !member.box || !member.block.isActiveAndEnabled)
                {
                    Split();
                    return false;
                }
                var body = member.block.Body;
                var position = GetWorldPosition(member);
                var rotation = aggregate.rotation * member.localRotation;
                var bounds = member.box.bounds;
                float radius = bounds.extents.magnitude + (bounds.center - body.position).magnitude;
                var envelope = new Bounds(position, Vector3.one * (radius * 2));
                var forecast = envelope;
                forecast.center += aggregate.GetPointVelocity(position) * leadSeconds +
                    Physics.gravity * (.5f * leadSeconds * leadSeconds);
                envelope.Encapsulate(forecast);
                if (envelope.min.y <= waterHeight ||
                    protectedArea.extents != Vector3.zero && envelope.Intersects(protectedArea))
                {
                    Split();
                    return false;
                }
                body.transform.SetPositionAndRotation(position, rotation);
                body.position = position;
                body.rotation = rotation;
            }
            return true;
        }

        internal Bounds Forecast(float seconds)
        {
            var bounds = new Bounds(aggregate.position, Vector3.zero);
            foreach (var member in members)
            {
                if (!member.block || !member.box) continue;
                var position = GetWorldPosition(member);
                var body = member.block.Body;
                var shape = member.box.bounds;
                float reach = shape.extents.magnitude + (shape.center - body.position).magnitude;
                var around = new Bounds(position, Vector3.one * (reach * 2));
                bounds.Encapsulate(around);
                around.center += aggregate.GetPointVelocity(position) * seconds +
                    Physics.gravity * (.5f * seconds * seconds);
                bounds.Encapsulate(around);
            }
            return bounds;
        }

        internal bool Owns(BoxCollider box)
        {
            foreach (var member in members)
                if (member.box == box) return true;
            return false;
        }

        internal bool MatchesOriginalQueries() => FirstInvalidOriginalQuery() == null;

        Member FirstInvalidOriginalQuery()
        {
            foreach (var member in members)
                if (!member.box || !member.box.enabled || member.box.isTrigger ||
                    member.box.gameObject.layer != Layers.Block || member.box.excludeLayers.value != ~0 ||
                    member.box.layerOverridePriority != member.queryPriority ||
                    !member.contact || member.queryPriority < member.contact.layerOverridePriority) return member;
            return null;
        }

        Vector3 GetWorldPosition(Member member) => aggregate.position + aggregate.rotation * member.localPosition;

        internal Vector3 VelocityAt(CastleBlock block) => aggregate ? aggregate.GetPointVelocity(block.Body.position) :
            block.Body.linearVelocity;

        internal Vector3 AngularVelocity => aggregate ? aggregate.angularVelocity : Vector3.zero;

        public void Split() => Split(keepKinematic: false);

        internal void Split(bool keepKinematic)
        {
            if (!aggregate) return;
            var proxy = aggregate;
            var origin = proxy.position;
            var rotation = proxy.rotation;
            var center = proxy.worldCenterOfMass;
            var linear = proxy.linearVelocity;
            var spin = proxy.angularVelocity;
            proxy.gameObject.SetActive(false);
            foreach (var member in members)
            {
                if (!member.block || !member.box) continue;
                var body = member.block.Body;
                var position = origin + rotation * member.localPosition;
                var angle = rotation * member.localRotation;
                body.transform.SetPositionAndRotation(position, angle);
                body.position = position;
                body.rotation = angle;
                member.filter.Restore(member.box);
                body.isKinematic = keepKinematic;
                body.collisionDetectionMode = keepKinematic ? CollisionDetectionMode.Discrete : member.detection;
                body.interpolation = keepKinematic ? RigidbodyInterpolation.None : member.interpolation;
                if (!keepKinematic)
                {
                    body.linearVelocity = linear + Vector3.Cross(spin, body.worldCenterOfMass - center);
                    body.angularVelocity = spin;
                }
                member.block.SetDetachedCompound(null);
            }
            aggregate = null;
            members.Clear();
            UnityEngine.Object.Destroy(proxy.gameObject);
        }

        public void Dispose() => Split();
    }
}
