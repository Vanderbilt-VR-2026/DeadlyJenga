using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeadlyJenga.CastlePrototype
{
    [DisallowMultipleComponent]
    public sealed class MarinaDockActivities : MonoBehaviour
    {
        const int SolidMask = 1 | (1 << Layers.Surface);
        // The hull is the 4.8 m Benchy scaled up so players can walk around in it (Q52).
        public const float HullScale = 2.5f;
        // Berth beside the dock with a short step across onto the gunwale, and riding high enough
        // that the ocean (waves included) never rises above its lowest floor while it bobs (Q30).
        public static readonly Vector3 Berth = new(-20.8f,.84f,-29.55f);
        static readonly Vector3 KnifeRack = new(11.5f, 4.96f, 15.25f);
        // The life ring lies loose on the dock (dock top .716) and floats if it is knocked into the sea.
        public static readonly Vector3 LifeRingSpot = new(-23.0f, .716f + LifeRingHalfHeight + .01f, -24.3f);
        public const float LifeRingHalfHeight = .09f, LifeRingRadius = .45f;
        const float OceanLevel = -.12f;
        Rigidbody boat, lifeRing;
        MarinaBoat motion;
        // True while the local player stands on the moored boat (its deck can dip below the waterline).
        public bool CarriesPlayer { get; private set; }
        readonly List<Knife> knives = new(3);

        sealed class Knife
        {
            public Transform body;
            public Vector3 velocity;
            public float expires;
        }

        IslandLobby lobby;
        InputAction throwKnife;
        float nextThrow;
        bool knifeArmed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() => GameEvents.LobbyStarted += Attach;
        static void Attach(GameObject owner)
        {
            if (owner && owner.TryGetComponent<IslandLobby>(out var lobby) && lobby.Radius > 30 &&
                !owner.GetComponent<MarinaDockActivities>())
                owner.AddComponent<MarinaDockActivities>();
        }

        void Start()
        {
            lobby = GetComponent<IslandLobby>();
            throwKnife = new InputAction("Marina practice throw", InputActionType.Button, "<XRController>{RightHand}/triggerPressed");
            throwKnife.Enable();
            var hull = Body("Moored Benchy", Berth, Quaternion.Euler(0,90,0), "MarinaBenchy");
            hull.localScale = Vector3.one * HullScale;
            MarinaBoat.AddCollision(hull);
            boat = hull.gameObject.AddComponent<Rigidbody>();
            boat.mass = 320;
            boat.useGravity = false;
            // Kinematic, so a player standing on the deck never shoves the hull away.
            // MarinaBoat keeps the bobbing spring and takes shoves (IPushable) instead.
            boat.isKinematic = true;
            boat.interpolation = RigidbodyInterpolation.Interpolate;
            motion = hull.gameObject.AddComponent<MarinaBoat>();
            Body("Marina practice knife rack", KnifeRack, Quaternion.identity, "MarinaKnifeRack");
            // The lobby floor (Surface layer) only collides with survivors, so loose props need their own deck.
            var deck = Body("Marina dock deck for props", new Vector3(-20.8f, .716f - .12f, -25.0f), Quaternion.identity, null);
            deck.gameObject.AddComponent<BoxCollider>().size = new Vector3(6.8f, .24f, 2.8f);
            lifeRing = SpawnLifeRing();
            AddBoardingStep();
            for (int i = 0; i < 6; i++)
            {
                var target = Body("Marina knife target " + (i + 1), new Vector3(10.5f + i * 1.4f, 5.2f, 18.04f),
                    Quaternion.identity, null);
                var hit = target.gameObject.AddComponent<BoxCollider>();
                hit.size = new Vector3(.82f, .82f, .15f);
                hit.isTrigger = true;
            }
        }

        // Two steps on the dock's water edge up to the Benchy's rim (about .89 m above the dock),
        // so boarding is three short rises instead of one tall one. Berth and rim stay as they are.
        // Presentation dresses it from the "MarinaBoardingStep" cue (dock planks, "Visual" child).
        public static readonly Vector3 BoardingStep = new(-22.6f, .716f, -26.0f);
        public const float StepRise = .297f;
        void AddBoardingStep()
        {
            var step = Body("Marina boarding step", BoardingStep, Quaternion.identity, "MarinaBoardingStep");
            // Lower step: 0.6 m deep. Upper step: 0.4 m deep, flush with the dock's water edge (z -26.4).
            StepBox(step, "Lower", new Vector3(0, StepRise * .5f, -.1f), new Vector3(.9f, StepRise, .6f));
            StepBox(step, "Upper", new Vector3(0, StepRise, -.2f), new Vector3(.9f, StepRise * 2, .4f));
        }

        static void StepBox(Transform step, string name, Vector3 center, Vector3 size)
        {
            var part = new GameObject("Collision " + name + " step").transform;
            part.SetParent(step, false);
            part.localPosition = center;
            part.gameObject.AddComponent<BoxCollider>().size = size;
        }

        // One cheap box collider and a light body: players, hands and knives can shove it around.
        Rigidbody SpawnLifeRing()
        {
            var ring = Body("Marina life ring", LifeRingSpot, Quaternion.Euler(0, 20, 0), "MarinaLifeRing");
            var shape = ring.gameObject.AddComponent<BoxCollider>();
            shape.size = new Vector3(LifeRingRadius * 2, LifeRingHalfHeight * 2, LifeRingRadius * 2);
            var body = ring.gameObject.AddComponent<Rigidbody>();
            body.mass = 2.5f;
            body.linearDamping = .4f;
            body.angularDamping = 1.5f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            // Held still until the dock's floor collider exists (the lobby hands it over a little after Start).
            body.isKinematic = true;
            ring.gameObject.AddComponent<MarinaLifeRing>();
            return body;
        }

        void FloatLifeRing()
        {
            if (!lifeRing) return;
            if (lifeRing.isKinematic)
            {
                var spot = transform.TransformPoint(LifeRingSpot);
                if (Physics.Raycast(spot, -transform.up, out _, LifeRingHalfHeight + .3f, SolidMask, QueryTriggerInteraction.Ignore))
                    lifeRing.isKinematic = false;
                return;
            }
            var local = transform.InverseTransformPoint(lifeRing.position);
            if (local.y < -4 || new Vector2(local.x, local.z).magnitude > 60)
            {
                lifeRing.position = transform.TransformPoint(LifeRingSpot);
                lifeRing.rotation = transform.rotation * Quaternion.Euler(0, 20, 0);
                lifeRing.linearVelocity = lifeRing.angularVelocity = Vector3.zero;
                return;
            }
            float depth = OceanLevel - (local.y - LifeRingHalfHeight * .3f);
            if (depth <= 0) return;
            // Buoyancy: lift harder the deeper it sits, with water drag so it settles on the surface.
            lifeRing.AddForce(-Physics.gravity * (1 + depth * 9) - lifeRing.linearVelocity * 1.8f, ForceMode.Acceleration);
        }

        Transform Body(string label, Vector3 localPosition, Quaternion localRotation, string cue)
        {
            var body = new GameObject(label).transform;
            body.SetParent(transform, false);
            body.SetLocalPositionAndRotation(localPosition, localRotation);
            if (cue != null) GameEvents.RaiseEmoted(body.gameObject, cue);
            return body;
        }

        void LateUpdate()
        {
            if (!lobby || !NetworkActors.Alive(lobby.Player)) return;
            bool active = ReferenceEquals(Services.Session, lobby) && !lobby.MatchResident &&
                lobby.Player.gameObject.activeInHierarchy && !lobby.StartPending && lobby.Room && !lobby.Room.Connected && !lobby.Room.Busy;
            if (!active || lobby.MenuOpen)
            {

                knifeArmed = false;
                if (!active) ClearKnives();
                else StepKnives();
                return;
            }

            CheckKnifeInput(Keyboard.current?.eKey.wasPressedThisFrame == true);
            StepKnives();
        }

        void FixedUpdate()
        {
            FloatLifeRing();
            CarriesPlayer = false;
            if (!boat || !motion || !lobby || lobby.MatchResident) return;
            float time = Time.fixedTime;
            float swell = time * .89f;
            float chop = time * 1.64f;
            float heave = .04f + .104f * Mathf.Sin(swell) + .052f * Mathf.Sin(chop + .7f);
            var center = transform.TransformPoint(Berth + new Vector3(.04f * Mathf.Sin(swell - .8f), heave, 0));
            // The bow lifts ahead of the swell peak. Bias heave up so the deeper deck stays dry.
            float pitch = 1.05f * Mathf.Cos(swell) + .24f * Mathf.Cos(chop + .7f);
            float roll = 1.43f * Mathf.Sin(swell - 1.1f) + .54f * Mathf.Sin(chop - .4f);
            var target = transform.rotation * Quaternion.Euler(pitch, 90 + .6f * Mathf.Sin(swell * .5f), roll);
            // A player standing on the deck weighs the boat down a little.
            var player = lobby.Player;
            if (NetworkActors.Alive(player) && player.gameObject.activeInHierarchy)
            {
                var feet = player.transform.position;
                if ((feet - boat.position).sqrMagnitude < 10 * HullScale * HullScale &&
                    Physics.Raycast(feet + Vector3.up * .3f, Vector3.down, out var hit, .6f, ~(1 << Layers.Survivor), QueryTriggerInteraction.Ignore) &&
                    hit.rigidbody == boat)
                {
                    CarriesPlayer = true;
                    motion.Carry(hit.point, Time.fixedDeltaTime);
                }
            }
            motion.Follow(center, target, Time.fixedDeltaTime);
        }

        void CheckKnifeInput(bool interact)
        {
            var player = lobby.Player;
            if (player.InputSuspended) return;
            var local = transform.InverseTransformPoint(player.transform.position);
            if (local.x < 9.1f || local.x > 19 || local.z < 12.8f || local.z > 18.1f || local.y < 3.7f)
            {
                knifeArmed = false;
                return;
            }

            bool shot = player.IsVR ? throwKnife.WasPressedThisFrame() : Mouse.current?.leftButton.wasPressedThisFrame == true;
            if ((player.IsVR ? shot && !knifeArmed : interact) && Vector3.Distance(local, KnifeRack) < 1.8f)
            {
                knifeArmed = !knifeArmed;
                return;
            }
            if (!knifeArmed || !shot || Time.time < nextThrow || knives.Count >= 3 || !player.ViewCamera) return;
            var aim = new Pose(player.ViewCamera.transform.position, player.ViewCamera.transform.rotation);
            if (player.IsVR && player is IModeActor actor)
            {
                var hand = actor.HandPose(false);
                if ((hand.position - aim.position).sqrMagnitude < 2.25f && hand.rotation != default && Vector3.Dot(hand.rotation * Vector3.forward, aim.rotation * Vector3.forward) > .3f) aim = hand;
            }
            LaunchKnife(aim);
        }

        void LaunchKnife(Pose aim)
        {
            nextThrow = Time.time + .32f;
            var forward = aim.rotation * Vector3.forward;
            var velocity = forward * 13 + Vector3.up * 1.1f;
            var origin = aim.position + forward * .22f;
            var body = Body("Thrown practice knife", transform.InverseTransformPoint(origin),
                Quaternion.Inverse(transform.rotation) * Quaternion.LookRotation(velocity), "MarinaThrownKnife");
            knives.Add(new Knife { body = body, velocity = velocity, expires = Time.time + 2.2f });
        }

        void StepKnives()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f);
            for (int i = knives.Count - 1; i >= 0; i--)
            {
                var knife = knives[i];
                if (!knife.body || Time.time >= knife.expires)
                {
                    if (knife.body) Destroy(knife.body.gameObject);
                    knives.RemoveAt(i);
                    continue;
                }
                if (knife.velocity == Vector3.zero) continue;
                var position = knife.body.position;
                var delta = knife.velocity * dt;
                if (Physics.Raycast(position, delta.normalized, out var hit, delta.magnitude + .20f, SolidMask, QueryTriggerInteraction.Collide))
                {
                    knife.body.position = hit.point - delta.normalized * .17f;
                    knife.velocity = Vector3.zero;
                    knife.expires = Time.time + (hit.collider.transform.parent == transform && hit.collider.isTrigger ? 1.6f : .35f);
                    continue;
                }
                knife.velocity += Physics.gravity * dt;
                knife.body.SetPositionAndRotation(position + delta, Quaternion.LookRotation(knife.velocity));
            }
        }

        void ClearKnives()
        {
            foreach (var knife in knives) if (knife.body) Destroy(knife.body.gameObject);
            knives.Clear();
        }

        void OnDisable()
        {
            ClearKnives();
        }

        void OnDestroy()
        {
            throwKnife?.Dispose();
        }
    }

    // The dock's life ring: anything that pushes (hands, knives, disasters) can send it skidding.
    public sealed class MarinaLifeRing : MonoBehaviour, IPushable
    {
        public void Push(Vector3 force, GameObject source)
        {
            if (TryGetComponent<Rigidbody>(out var body)) body.AddForce(force, ForceMode.VelocityChange);
        }
    }

    // The moored toy boat's body: a buoyant spring that also takes shoves and a rider's weight.
    // Sizes below are the 4.8 m Benchy art measured in the hull's own space (bow +Z, waterline near y 0).
    // The hull transform is scaled up, so the boxes grow with it.
    public sealed class MarinaBoat : MonoBehaviour, IPushable
    {
        const float Heft = .25f; // a heavy boat only takes a quarter of a shove
        Rigidbody body;
        Vector3 position, velocity, spin;
        Quaternion rotation;

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            position = transform.position;
            rotation = transform.rotation;
        }

        public void Push(Vector3 force, GameObject source)
        {
            var change = Vector3.ClampMagnitude(force * Heft, 2);
            velocity += change;
            spin += Vector3.ClampMagnitude(Vector3.Cross(Vector3.up, change) * .5f, 1);
        }

        // Weight at a point on the deck: sinks the hull a little and tips it toward that side.
        public void Carry(Vector3 point, float dt)
        {
            velocity += Vector3.down * .9f * dt;
            // The lever arm grows with the hull, so divide by scale squared: a bigger boat tips less.
            spin += Vector3.Cross(point - position, Vector3.down) * (.3f * dt / Mathf.Max(1, transform.lossyScale.x * transform.lossyScale.x));
        }

        // The same spring the dynamic version used, integrated here because the hull is kinematic.
        public void Follow(Vector3 center, Quaternion target, float dt)
        {
            velocity += ((center - position) * 11f - velocity * 5.4f) * dt;
            var error = target * Quaternion.Inverse(rotation);
            error.ToAngleAxis(out float angle, out var axis);
            if (angle > 180) angle -= 360;
            if (Mathf.Abs(angle) > .001f) spin += axis * (angle * Mathf.Deg2Rad * 9 * dt);
            spin -= spin * Mathf.Min(1, 4.8f * dt);
            position += velocity * dt;
            if (spin.sqrMagnitude > 1e-8f)
                rotation = Quaternion.AngleAxis(spin.magnitude * Mathf.Rad2Deg * dt, spin.normalized) * rotation;
            body.MovePosition(position);
            body.MoveRotation(rotation);
        }

        public static void AddCollision(Transform hull)
        {
            // Hull and decks
            Box(hull, "Aft deck", new Vector3(0, -.25f, -.86f), new Vector3(1.9f, .66f, 2.72f));
            Box(hull, "Bow deck", new Vector3(0, .235f, 1.075f), new Vector3(1.9f, .8f, 1.05f), new Vector3(-16.7f, 0, 0));
            Box(hull, "Bow deck tip", new Vector3(0, .495f, 1.94f), new Vector3(1.1f, .8f, .8f), new Vector3(-16.7f, 0, 0));
            Box(hull, "Stern lip", new Vector3(0, .15f, -2.2f), new Vector3(1.9f, .2f, .14f));
            Box(hull, "Stern box", new Vector3(0, .37f, -1.42f), new Vector3(.94f, .58f, .2f));
            for (int side = -1; side <= 1; side += 2)
            {
                // Low gunwale aft, rising bulwarks toward the bow
                // The gunwale follows the hull's flare out to the art's outer edge, so nobody stands on art without collision.
                Box(hull, "Gunwale", new Vector3(side * .95f, .17f, -.95f), new Vector3(.24f, .3f, 2.52f), new Vector3(0, side * 6.2f, 0));
                Box(hull, "Midship rail", new Vector3(side * 1.1f, .3f, .05f), new Vector3(.2f, .56f, .9f));
                Box(hull, "Bow bulwark", new Vector3(side * .965f, .75f, .95f), new Vector3(.16f, .9f, .93f), new Vector3(0, side * -14.3f, 0));
                Box(hull, "Bow bulwark front", new Vector3(side * .575f, .985f, 1.825f), new Vector3(.16f, .97f, 1.01f), new Vector3(0, side * -32.9f, 0));
                // Cabin corner pillars; the side doorways between them stay open
                Box(hull, "Cabin aft pillar", new Vector3(side * .53f, 1.15f, -.47f), new Vector3(.18f, 2.14f, .44f));
                Box(hull, "Cabin front pillar", new Vector3(side * .56f, 1.15f, .68f), new Vector3(.26f, 2.14f, .54f));
            }
            Box(hull, "Bow tip", new Vector3(0, 1.05f, 2.27f), new Vector3(.6f, 1.1f, .16f));
            // Cabin: walls below the windows, sloped roof and smokestack
            Box(hull, "Cabin aft wall", new Vector3(0, .665f, -.58f), new Vector3(.9f, 1.17f, .2f));
            Box(hull, "Cabin front wall", new Vector3(0, .69f, .71f), new Vector3(.9f, 1.22f, .48f));
            Box(hull, "Cabin roof", new Vector3(0, 2.41f, .14f), new Vector3(1.58f, .3f, 1.84f), new Vector3(-5, 0, 0));
            Box(hull, "Smokestack", new Vector3(0, 2.95f, -.39f), new Vector3(.5f, .95f, .55f));
        }

        static void Box(Transform hull, string name, Vector3 center, Vector3 size, Vector3 euler = default)
        {
            var part = new GameObject("Collision " + name).transform;
            part.SetParent(hull, false);
            part.SetLocalPositionAndRotation(center, Quaternion.Euler(euler));
            part.gameObject.AddComponent<BoxCollider>().size = size;
        }
    }
}
