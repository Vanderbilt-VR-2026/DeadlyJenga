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
        static readonly Vector3 Berth = new(-20.8f,-.12f,-27.72f);
        static readonly Vector3 KnifeRack = new(11.5f, 4.96f, 15.25f);
        // The life ring lies loose on the dock (dock top .716) and floats if it is knocked into the sea.
        public static readonly Vector3 LifeRingSpot = new(-23.0f, .716f + LifeRingHalfHeight + .01f, -24.3f);
        public const float LifeRingHalfHeight = .09f, LifeRingRadius = .45f;
        const float OceanLevel = -.12f;
        Rigidbody boat, lifeRing;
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
            var collider = hull.gameObject.AddComponent<BoxCollider>();
            collider.center = Vector3.up * .16f;
            collider.size = new Vector3(1.68f,.70f,4.55f);
            boat = hull.gameObject.AddComponent<Rigidbody>();
            boat.mass = 320;
            boat.useGravity = false;
            boat.interpolation = RigidbodyInterpolation.Interpolate;
            Body("Marina practice knife rack", KnifeRack, Quaternion.identity, "MarinaKnifeRack");
            lifeRing = SpawnLifeRing();
            for (int i = 0; i < 6; i++)
            {
                var target = Body("Marina knife target " + (i + 1), new Vector3(10.5f + i * 1.4f, 5.2f, 18.04f),
                    Quaternion.identity, null);
                var hit = target.gameObject.AddComponent<BoxCollider>();
                hit.size = new Vector3(.82f, .82f, .15f);
                hit.isTrigger = true;
            }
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
            ring.gameObject.AddComponent<MarinaLifeRing>();
            return body;
        }

        void FloatLifeRing()
        {
            if (!lifeRing) return;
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
            if (!boat || !lobby || lobby.MatchResident) return;
            float t=Time.fixedTime;
            var offset = new Vector3(.045f*Mathf.Sin(.53f*t),.09f*Mathf.Sin(1.14f*t)+.035f*Mathf.Sin(.76f*t),0);
            var center = transform.TransformPoint(Berth+offset);
            boat.AddForce((center-boat.position)*11f-boat.linearVelocity*5.4f,ForceMode.Acceleration);
            var target = transform.rotation * Quaternion.Euler(2.2f*Mathf.Sin(.87f*t),90+1.1f*Mathf.Sin(.42f*t),3.3f*Mathf.Sin(1.08f*t));
            var error = target * Quaternion.Inverse(boat.rotation);
            error.ToAngleAxis(out float angle,out var axis);
            if (angle>180) angle-=360;
            if (angle>.001f || angle<-.001f)
                boat.AddTorque(axis*(angle*Mathf.Deg2Rad*9),ForceMode.Acceleration);
            boat.AddTorque(-boat.angularVelocity*4.8f,ForceMode.Acceleration);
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
}
