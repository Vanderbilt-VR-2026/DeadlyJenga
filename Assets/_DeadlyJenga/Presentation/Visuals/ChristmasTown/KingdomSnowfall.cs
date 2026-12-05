using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt
{
    // A local volume follows the viewer. Flakes are born only beneath open sky.
    public sealed class KingdomSnowfall : MonoBehaviour
    {
        public Material snow;
        ParticleSystem flakes;
        Mesh crystal;
        System.Random random;
        float budget;
        Vector3 lastEye;
        const int CoverMask = ~(1 << Layers.Survivor);

        void Start()
        {
            var cloud = new GameObject("Kingdom falling snow");
            cloud.transform.SetParent(transform, false);
            flakes = cloud.AddComponent<ParticleSystem>();
            flakes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = flakes.main;
            main.playOnAwake = false;
            // Quest: a lighter fall (about 290 flakes alive) and cached collision instead of a ray per flake per frame.
            main.maxParticles = 320;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = flakes.emission;
            emission.enabled = false;
            var collision = flakes.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = ParticleSystemCollisionQuality.Medium;
            collision.voxelSize = .5f;
            collision.collidesWith = CoverMask;
            collision.enableDynamicColliders = true;
            collision.lifetimeLoss = 1;
            collision.colliderForce = 0;
            crystal = new Mesh { name = "Snow crystal" };
            crystal.vertices = new[] { Vector3.up * .42f, Vector3.down * .42f,
                Vector3.left, Vector3.forward, Vector3.right, Vector3.back };
            crystal.triangles = new[] {0,2,3,0,3,4,0,4,5,0,5,2,1,3,2,1,4,3,1,5,4,1,2,5};
            crystal.RecalculateNormals();
            crystal.RecalculateBounds();
            var view = cloud.GetComponent<ParticleSystemRenderer>();
            view.renderMode = ParticleSystemRenderMode.Mesh;
            view.mesh = crystal;
            view.sharedMaterial = snow;
            view.shadowCastingMode = ShadowCastingMode.Off;
            view.receiveShadows = false;
            random = new System.Random(7641);
            flakes.Play();
        }

        public bool HasOpenSky(Vector3 point)
        {
            float top = Mathf.Max(transform.position.y + 100, point.y + 1);
            return !Physics.Raycast(new Vector3(point.x, top, point.z), Vector3.down,
                top - point.y, CoverMask, QueryTriggerInteraction.Ignore);
        }

        void LateUpdate()
        {
            var camera = Services.Session?.ActiveCamera;
            if (!camera || !flakes) return;
            Vector3 eye = camera.transform.position;
            if ((eye - lastEye).sqrMagnitude > 1600) flakes.Clear();
            lastEye = eye;
            budget = Mathf.Min(8, budget + Time.deltaTime * 36);
            while (budget >= 1)
            {
                budget--;
                float Rand() => (float)random.NextDouble();
                Vector3 point = eye + new Vector3((Rand()-.5f)*19, 2+Rand()*6, (Rand()-.5f)*19);
                if (!HasOpenSky(point)) continue;
                flakes.Emit(new ParticleSystem.EmitParams {
                    position = point, velocity = new Vector3(.14f+Rand()*.15f,-.8f-Rand()*.65f,.09f),
                    startLifetime = 8, startSize = .015f + Rand()*.024f, rotation3D = new Vector3(19, Rand()*360, 38)
                }, 1);
            }
        }

        void OnDestroy()
        {
            if (crystal) Destroy(crystal);
        }
    }
}
