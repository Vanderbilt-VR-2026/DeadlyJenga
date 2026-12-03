using System;
using UnityEditor;
using UnityEngine;
using DeadlyJenga.Core;
using DeadlyJenga.Core.Testing;

namespace DeadlyJenga.World.Hazards.Editor
{
    public sealed class TsunamiProbe : MonoBehaviour, IPushable, IHazardMotion, IWaterResistance
    {
        public Vector3 velocity;
        public int calls;
        public float resistance = 1;
        public Vector3 HazardVelocity => velocity;
        public float WaterResistance => resistance;
        public void Push(Vector3 force, GameObject source) { velocity += force; calls++; }
    }

    public static class TsunamiPhysicsChecks
    {
        [MenuItem("Tools/Deadly Jenga/Test Tsunami Forces")]
        public static void Run()
        {
            var sliced=new WaveFrame{center=Vector3.zero,direction=Vector3.forward,width=1,depth=1,height=1};
            for(int side=0;side<29;side++)
            {
                float lateral=(side+.3f)/29-.5f;
                const float insideFront=.49999997f;
                if(TsunamiProfile.Available)
                    Require(Mathf.Abs(TsunamiHazard.SurfaceHeight(sliced,new Vector3(lateral,0,insideFront))-
                        TsunamiProfile.Envelope(insideFront,lateral))<.0001f,"Water surface lost the last interior mesh column");
                for(int span=0;span<9;span++)
                {
                    float from=-.6f+span*.07f,to=from+.4f;
                    float peak=TsunamiProfile.PeakAlong(from,to,lateral);
                    float height=TsunamiHazard.SurfaceHeight(sliced,new Vector3(lateral,0,peak));
                    for(int tick=0;tick<=64;tick++)
                    {
                        float along=Mathf.Lerp(from,to,tick/64f);
                        float sample=TsunamiHazard.SurfaceHeight(sliced,new Vector3(lateral,0,along));
                        Require(sample<=height+.0001f,"Forecast missed a higher part of the physical wave");
                    }
                }
            }
            var oldWorld = Services.World; var oldSession = Services.Session;
            Services.Session = null;
            var root = new GameObject("Temporary tsunami force check");
            GameObject instance = null;
            try
            {
                root.transform.position = new Vector3(10000, 0, -10000);
                var world = root.AddComponent<FakeWorldQuery>();
                Services.World = world;
                world.playableBounds = new Bounds(new Vector3(0, 3, 0), new Vector3(20, 6, 20));
                var normal = CreateProbe(root.transform, 1);
                var resistant = CreateProbe(root.transform, 2);
                var longBlock = CreateBlock(root.transform, "Long block", new Vector3(0, 1, 0), new Vector3(1, 1, 14));
                var compound = CreateBlock(root.transform, "Compound block", new Vector3(4, 1, 0), Vector3.one);
                var tower = new GameObject("Upper dry piece");
                tower.layer = Layers.Block;
                tower.transform.SetParent(compound.transform, false);
                tower.transform.localPosition = Vector3.up * 3;
                tower.AddComponent<BoxCollider>().size = new Vector3(1, 5, 1);
                // Same spot as the compound block: the authored wave is bowed across its width, so mirrored
                // positions get slightly different water heights. The probes have no bodies, so they never collide.
                var lowerOnly = CreateBlock(root.transform, "Identical lower piece", new Vector3(4, 1, 0), Vector3.one);
                var catalog = Resources.Load<HazardCatalog>("DisasterCatalog");
                var prefab = Array.Find(catalog.prefabs, item => item.GetComponent<TsunamiHazard>());
                instance = UnityEngine.Object.Instantiate(prefab);
                var hazard = instance.GetComponent<TsunamiHazard>();
                hazard.randomDirection = false;
                hazard.approachHeading = 0;
                hazard.Begin();
                float leadingEdge = hazard.Wave.center.z - hazard.Wave.depth * .5f;
                Require(hazard.offshoreDistance >= 150 &&
                    Mathf.Abs(leadingEdge - world.PlayableBounds.max.z - hazard.offshoreDistance) < .01f,
                    "The authored front must start at least 150m past the map's near edge.");
                hazard.End();
                hazard.height = 5; hazard.depth = 6;
                hazard.offshoreDistance = 4; hazard.warningTime = .1f; hazard.riseTime = .5f;
                hazard.approachSpeed = 8; hazard.recessionDistance = 2; hazard.fallTime = .5f;
                Physics.SyncTransforms();
                var step = typeof(TsunamiHazard).GetMethod("FixedUpdate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                hazard.Begin();
                bool checkedResistance = false, edgeHit = false;
                for (int tick = 0; tick < 1000 && hazard.Active; tick++)
                {
                    int before = normal.calls, beforeCompound = compound.calls, beforeLong = longBlock.calls;
                    step.Invoke(hazard, null);
                    Require(normal.calls - before <= 1, "Multiple colliders applied duplicate forces.");
                    Require(compound.calls - beforeCompound <= 1, "Compound block received duplicate forces.");
                    Require((compound.velocity - lowerOnly.velocity).sqrMagnitude < .00001f,
                        "A mostly dry upper collider reduced the force on a submerged base.");
                    if (longBlock.calls > beforeLong && float.IsNegativeInfinity(TsunamiHazard.SurfaceHeight(hazard.Wave, longBlock.transform.position)))
                        edgeHit = true;
                    Require(normal.velocity.magnitude <= hazard.maximumCarriedSpeed + .001f, "Carried-speed cap exceeded.");
                    if (!checkedResistance && normal.calls > 0 && resistant.calls > 0)
                    {
                        Require(normal.velocity.magnitude > resistant.velocity.magnitude, "Resistance did not reduce push.");
                        checkedResistance = true;
                    }
                }
                Require(!hazard.Active && !Tracked.Waves.Contains(hazard), "Timed wave did not end and unregister.");
                Require(normal.calls > 0 && checkedResistance, "The wave never affected the probes.");
                Require(edgeHit && longBlock.calls > 0 && lowerOnly.calls > 0, "The wave missed an overlapping end of a long block.");
                normal.calls = 0; hazard.affectPlayers = false;
                hazard.Begin();
                for (int tick = 0; tick < 1000 && hazard.Active; tick++) step.Invoke(hazard, null);
                Require(normal.calls == 0, "Affected-target filter ignored Players = off.");
                hazard.Begin(); hazard.End();
                Require(!hazard.Active && !Tracked.Waves.Contains(hazard), "Stop/retrigger leaked an active wave.");
                hazard.Configure(hazard.approachSpeed, 0);
                hazard.Begin();
                int calls = longBlock.calls;
                for (int tick = 0; tick < 1000 && hazard.Active; tick++) step.Invoke(hazard, null);
                Require(longBlock.calls == calls && hazard.LastTargetCount == 0, "Zero-force waves must skip target processing.");
                Debug.Log("Tsunami force checks passed: offshore start, long block edge, compound submersion, duplicate colliders, resistance, speed cap, target filter and stop/retrigger.");
                // Batch runs (-executeMethod) must quit on success; a thrown check already exits with code 1.
                if (Application.isBatchMode) EditorApplication.delayCall += () => EditorApplication.Exit(0);
            }
            finally
            {
                if (instance) UnityEngine.Object.DestroyImmediate(instance);
                UnityEngine.Object.DestroyImmediate(root);
                Services.World = oldWorld; Services.Session = oldSession;
            }
        }
        static TsunamiProbe CreateBlock(Transform root, string name, Vector3 position, Vector3 size)
        {
            var block = new GameObject(name);
            block.layer = Layers.Block;
            block.transform.SetParent(root, false);
            block.transform.localPosition = position;
            block.AddComponent<BoxCollider>().size = size;
            return block.AddComponent<TsunamiProbe>();
        }
        static TsunamiProbe CreateProbe(Transform root, float resistance)
        {
            var obj = new GameObject("Water target"); obj.transform.SetParent(root, false); obj.transform.localPosition = Vector3.up;
            obj.layer = Layers.Survivor; obj.AddComponent<BoxCollider>();
            var child = new GameObject("Second collider"); child.layer = Layers.Survivor;
            child.transform.SetParent(obj.transform, false); child.AddComponent<BoxCollider>();
            var probe = obj.AddComponent<TsunamiProbe>(); probe.resistance = resistance; return probe;
        }
        static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    }
}
