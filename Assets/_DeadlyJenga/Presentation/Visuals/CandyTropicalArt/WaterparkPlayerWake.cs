using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt
{
    // Wake follows the actual wet render mesh under a supported survivor, including a draining river.
    internal sealed class WaterparkPlayerWake : MonoBehaviour
    {
        internal const int ParticleCap = 96;
        const int NearbyBudget = 5;
        const float Interval = .10f;
        static readonly int Mode = Shader.PropertyToID("_Mode");
        readonly Dictionary<IModeActor, (Vector3 position, float time)> past = new();
        readonly Dictionary<Rigidbody, WetSurface[]> surfaces = new();
        readonly List<MeshRenderer> renderers = new();
        readonly List<Material> materials = new();
        IWorldQuery world;
        Material wetMaterial, foamMaterial;
        ParticleSystem foam;
        float sampleAt;
        int cursor;

        sealed class WetSurface
        {
            public MeshRenderer renderer;
            public int submesh;
            public Vector3[] vertices;
            public int[] triangles;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() => GameEvents.SessionStarted += Attach;

        static void Attach(GameObject owner)
        {
            if (owner && !owner.GetComponent<WaterparkPlayerWake>()) owner.AddComponent<WaterparkPlayerWake>();
        }

        void LateUpdate()
        {
            float now = Time.time;
            if (now < sampleAt) return;
            sampleAt = now + Interval;
            var current = MatchChoices.MapId == "mode-tycoon" ? Services.World : null;
            if (!ReferenceEquals(current, world))
            {
                Clear();
                world = current;
            }
            if (current == null || Services.Session?.Player is not IModeActor local || !NetworkActors.Alive(local)) return;
            if (!wetMaterial) wetMaterial = Resources.Load<Material>("Tycoon Pool Water");
            if (!wetMaterial) return;
            if (past.Count > 120) past.Clear();

            UpdateActor(local, now);
            var runtime = MatchRuntime.Current;
            var players = runtime?.Frame?.players;
            if (players == null || players.Length == 0) return;
            cursor %= players.Length;
            int considered = 0;
            for (int i = 0; i < players.Length && considered < NearbyBudget; i++)
            {
                var player = players[cursor];
                cursor = (cursor + 1) % players.Length;
                if (!player.alive || player.role != "survivor" || player.id == runtime.LocalActorId ||
                    (player.position - local.transform.position).sqrMagnitude > 36 * 36) continue;
                var actor = runtime.FindActor(player.id);
                if (!NetworkActors.Alive(actor) || ReferenceEquals(actor, local)) continue;
                considered++;
                UpdateActor(actor, now);
            }
        }

        void UpdateActor(IModeActor actor, float now)
        {
            if (!actor.Alive || !actor.gameObject.activeInHierarchy || !actor.Grounded)
            {
                past.Remove(actor);
                return;
            }
            var position = actor.transform.position;
            bool sampled = past.TryGetValue(actor, out var previous);
            past[actor] = (position, now);
            if (!sampled || now - previous.time > .60f) return;

            Vector3 movement = position - previous.position;
            movement.y = 0;
            float distanceSquared = movement.sqrMagnitude;
            // Suppress idle tracking noise and discontinuities from placing or respawning a survivor.
            if (distanceSquared < .045f * .045f || distanceSquared > 1.8f * 1.8f) return;
            if (!TryWetHeight(actor.StandingBody, position, out var height)) return;
            if (!foam && !CreateFoam()) return;

            var heading = movement.normalized;
            float speed = Mathf.Sqrt(distanceSquared) / Mathf.Max(Interval, now - previous.time);
            float width = Mathf.Clamp(.30f + speed * .085f, .36f, .70f);
            var right = Vector3.Cross(Vector3.up, heading);
            var contact = new Vector3(position.x, height + .023f, position.z) - heading * .14f;
            for (int side = -1; side <= 1; side += 2)
            {
                var part = new ParticleSystem.EmitParams
                {
                    position = contact + right * (side * .12f),
                    velocity = right * (side * .25f) - heading * .12f,
                    startSize = width,
                    startLifetime = .82f,
                    rotation = now * 103 + side * 31,
                    startColor = new Color(.85f, 1f, .99f, .83f)
                };
                foam.Emit(part, 1);
            }
        }

        bool TryWetHeight(Rigidbody body, Vector3 feet, out float height)
        {
            height = 0;
            if (!body) return false;
            if (!surfaces.TryGetValue(body, out var candidates))
            {
                if (surfaces.Count >= 64) surfaces.Clear();
                candidates = CacheSurfaces(body);
                surfaces.Add(body, candidates);
            }

            float closest = float.PositiveInfinity;
            foreach (var surface in candidates)
            {
                var renderer = surface.renderer;
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                var bounds = renderer.bounds;
                if (feet.x < bounds.min.x || feet.x > bounds.max.x || feet.z < bounds.min.z || feet.z > bounds.max.z ||
                    feet.y + .82f < bounds.min.y || feet.y - .075f > bounds.max.y) continue;
                renderer.GetSharedMaterials(materials);
                if (surface.submesh >= materials.Count || materials[surface.submesh] != wetMaterial) continue;

                var matrix = renderer.localToWorldMatrix;
                for (int i = 0; i < surface.triangles.Length; i += 3)
                {
                    var a = matrix.MultiplyPoint3x4(surface.vertices[surface.triangles[i]]);
                    var b = matrix.MultiplyPoint3x4(surface.vertices[surface.triangles[i + 1]]);
                    var c = matrix.MultiplyPoint3x4(surface.vertices[surface.triangles[i + 2]]);
                    if (!SampleTriangle(feet, a, b, c, out float waterY)) continue;
                    float rise = waterY - feet.y;
                    if (rise < -.075f || rise > .82f || Mathf.Abs(rise) >= closest) continue;
                    closest = Mathf.Abs(rise);
                    height = waterY;
                }
            }
            return float.IsFinite(closest);
        }

        WetSurface[] CacheSurfaces(Rigidbody body)
        {
            body.GetComponentsInChildren(true, renderers);
            var wet = new List<WetSurface>();
            bool hasRiverSurface = renderers.Exists(renderer => renderer.name == "River water");
            foreach (var renderer in renderers)
            {
                // The river deck also uses the wet palette for decorative bands.
                // Only its dedicated water mesh lowers and disappears when the pump stops.
                if (hasRiverSurface && renderer.name != "River water") continue;
                var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (!mesh || !mesh.isReadable) continue;
                renderer.GetSharedMaterials(materials);
                for (int slot = 0; slot < materials.Count && slot < mesh.subMeshCount; slot++)
                {
                    // The authored deck can regain water without rebuilding its mesh.
                    bool dormant = slot == 1 && mesh.name is "Tycoon molded deck" or "Waterpark open flume";
                    if ((!dormant && materials[slot] != wetMaterial) || mesh.GetIndexCount(slot) == 0) continue;
                    wet.Add(new WetSurface { renderer = renderer, submesh = slot, vertices = mesh.vertices,
                        triangles = mesh.GetTriangles(slot) });
                }
            }
            return wet.ToArray();
        }

        static bool SampleTriangle(Vector3 query, Vector3 a, Vector3 b, Vector3 c, out float height)
        {
            var ba = b - a;
            var ca = c - a;
            var pa = query - a;
            float area = ba.x * ca.z - ba.z * ca.x;
            height = 0;
            if (Mathf.Abs(area) < .0001f) return false;
            float u = (pa.x * ca.z - pa.z * ca.x) / area;
            float v = (ba.x * pa.z - ba.z * pa.x) / area;
            if (u < 0 || v < 0 || u + v > 1) return false;
            height = a.y + ba.y * u + ca.y * v;
            return true;
        }

        bool CreateFoam()
        {
            var shader = Resources.Load<Shader>("SeaLife/SeaLifeSplash");
            if (!shader || !shader.isSupported) return false;
            foamMaterial = new Material(shader) { name = "Waterpark movement foam" };
            foamMaterial.SetFloat(Mode, 1);
            var go = new GameObject("Waterpark player wakes");
            go.transform.SetParent(transform, false);
            foam = go.AddComponent<ParticleSystem>();
            foam.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = foam.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = ParticleCap;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = foam.emission;
            emission.enabled = false;
            var shape = foam.shape;
            shape.enabled = false;
            var color = foam.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.92f, .13f),
                    new GradientAlphaKey(.42f, .52f), new GradientAlphaKey(0, 1) });
            color.color = fade;
            var renderer = foam.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = foamMaterial;
            renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            foam.Play();
            return true;
        }

        void Clear()
        {
            past.Clear();
            surfaces.Clear();
            cursor = 0;
            if (foam) foam.Clear();
        }

        void OnDisable()
        {
            Clear();
            world = null;
        }

        void OnDestroy()
        {
            if (foamMaterial) Destroy(foamMaterial);
        }
    }
}
