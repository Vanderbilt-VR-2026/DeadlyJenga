using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt
{
    // Distant #3DBenchy toy boats (3DBenchy.com, CC0 public domain) sailing around the Castle/Tycoon coast.
    // Glossy candy white body with red trim. Visual only: no colliders.
    // The moored Marina boat uses its own Blender-authored finish and hardware on the shared hull.
    // Meshes come from the official two-colour Dualprint STLs, simplified in Blender and stored as
    // Resources/CandyScenery/BenchyWhite.bytes and BenchyRed.bytes (vertex count, triangle count, positions, indices).
    internal sealed class CandyBenchyFleet
    {
        sealed class Boat
        {
            public Transform root;
            public float radius, angle, speed, bob, length, wakeDistance;
            public bool clockwise;
            public SeaLifeDisplacement crests;
        }

        readonly GameObject root;
        readonly List<Boat> boats = new();
        readonly Material white, red, dark, mooredWhite, mooredRed;
        readonly Mesh whiteMesh, redMesh, mooredTrimMesh;
        readonly List<(Mesh mesh, Material finish)> marinaFittings = new();
        readonly ParticleSystem wake;
        readonly Material wakePaint;
        readonly Transform mooredHull;
        SeaLifeDisplacement mooredCrests;
        const float MooredModelLength = 4.8f;
        const float WakeSpacing = .76f;

        public CandyBenchyFleet(Transform parent, bool moored=false)
        {
            root = new GameObject("Toy boat fleet · visual only");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            white = Candy(lit, new Color(.97f, .96f, .95f));
            red = Candy(lit, new Color(.86f, .06f, .09f));
            dark = Candy(lit, new Color(.08f, .1f, .14f));
            whiteMesh = LoadMesh("BenchyWhite");
            redMesh = LoadMesh("BenchyRed");
            if (moored)
            {
                mooredWhite = MarinaFinish("MarinaBenchyHullFinish", "BenchyWhiteAO", white);
                mooredTrimMesh = LoadMesh("MarinaBenchyTrimBody");
                mooredRed = MarinaFinish("MarinaBenchyTrimFinish", "BenchyRedAO", red);
                const float length = MooredModelLength;
                bool fittedHull = whiteMesh && redMesh;
                var display = fittedHull ? BuildBenchy("Harbor launch", length, true) : Build("Harbor launch", 1.65f);
                display.SetParent(root.transform, false);
                if (fittedHull) AddMarinaFittings(display, length);
                CandyAudio.CandyBoatAudio.Attach(display, CandyAudio.CandyBoatAudio.Kind.Moored);
                mooredHull = display;
                return;
            }
            (wake, wakePaint) = BuildWake(root.transform);
            // Far rings only, so boats never come near the island or its reefs.
            (float radius, float scale, float speed, float start, bool clockwise)[] fleet =
            {
                (175, 4.2f, 2.6f, 20, false), (210, 5.0f, 2.2f, 140, true), (245, 5.6f, 1.9f, 250, false), (195, 3.6f, 2.9f, 310, true)
            };
            int i = 0;
            foreach (var f in fleet)
            {
                string name = "Toy boat " + (++i);
                float length = f.scale * 2.8f;
                var boat = whiteMesh && redMesh ? BuildBenchy(name, length) : Build(name, f.scale);
                boat.SetParent(root.transform, false);
                CandyAudio.CandyBoatAudio.Attach(boat, CandyAudio.CandyBoatAudio.Kind.Boat);
                boats.Add(new Boat { root = boat, radius = f.radius, angle = f.start * Mathf.Deg2Rad,
                    speed = f.speed, bob = i * 1.7f, length = length, clockwise = f.clockwise,
                    crests = new SeaLifeDisplacement(root.transform, name, length, length * .5f,
                        new Color(.79f, .95f, 1f)) });
            }
        }

        static (ParticleSystem, Material) BuildWake(Transform parent)
        {
            var shader = Resources.Load<Shader>("SeaLife/SeaLifeSplash");
            if (!shader || !shader.isSupported) return (null, null);

            var paint = new Material(shader) { name = "Benchy waterline foam" };
            paint.SetFloat("_Mode", 1);
            paint.SetFloat("_Waterline", parent.position.y);
            paint.SetFloat("_ClipAtSurface", 1);
            var go = new GameObject("Shared Benchy wakes");
            go.transform.SetParent(parent, false);
            var foam = go.AddComponent<ParticleSystem>();
            foam.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = foam.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = 144;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = foam.emission;
            emission.enabled = false;
            var shape = foam.shape;
            shape.enabled = false;
            var color = foam.colorOverLifetime;
            color.enabled = true;
            color.color = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                alphaKeys = new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.92f, .12f),
                    new GradientAlphaKey(.48f, .57f), new GradientAlphaKey(0, 1) }
            };
            var size = foam.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .6f, 1, 1.2f));
            var renderer = foam.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = paint;
            renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            foam.Play();
            return (foam, paint);
        }

        static Material Candy(Shader shader, Color color)
        {
            var m = new Material(shader) { name = "Candy toy boat", enableInstancing = true };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", .94f);
            m.SetFloat("_Metallic", .02f);
            return m;
        }

        // The Marina studio clear-coat template keeps its shader variant in player builds.
        static Material MarinaFinish(string finish, string fallbackOcclusion, Material plain)
        {
            var template = Resources.Load<Material>("MayhemMarina/Studio/Studio clear coat");
            if (!template) return plain;
            var m = new Material(template) { name = finish };
            var atlas = Resources.Load<Texture2D>("CandyScenery/" + finish);
            m.SetColor("_BaseColor", atlas ? Color.white : plain.GetColor("_BaseColor"));
            var texture = atlas ? atlas : Resources.Load<Texture2D>("CandyScenery/" + fallbackOcclusion);
            if (texture) m.SetTexture("_BaseMap", texture);
            m.SetFloat("_Smoothness", atlas ? .65f : .8f);
            m.SetFloat("_Metallic", 0);
            m.SetFloat("_ClearCoatMask", atlas ? .45f : 1f);
            m.SetFloat("_ClearCoatSmoothness", atlas ? .75f : .95f);
            return m;
        }

        static Mesh LoadMesh(string name)
        {
            var asset = Resources.Load<TextAsset>("CandyScenery/" + name);
            if (!asset) return null;
            var data = asset.bytes;
            int vertexCount = System.BitConverter.ToInt32(data, 0), triangleCount = System.BitConverter.ToInt32(data, 4), at = 8;
            var vertices = new Vector3[vertexCount];
            for (int i = 0; i < vertexCount; i++, at += 12)
                vertices[i] = new Vector3(System.BitConverter.ToSingle(data, at), System.BitConverter.ToSingle(data, at + 4), System.BitConverter.ToSingle(data, at + 8));
            var triangles = new int[triangleCount * 3];
            for (int i = 0; i < triangles.Length; i++, at += 4) triangles[i] = System.BitConverter.ToInt32(data, at);
            var mesh = new Mesh { name = name, vertices = vertices, triangles = triangles };
            // Newer files also carry Blender's weighted normals and UVs (for the baked occlusion).
            if (data.Length >= at + vertexCount * 20)
            {
                var normals = new Vector3[vertexCount];
                for (int i = 0; i < vertexCount; i++, at += 12)
                    normals[i] = new Vector3(System.BitConverter.ToSingle(data, at), System.BitConverter.ToSingle(data, at + 4), System.BitConverter.ToSingle(data, at + 8));
                var uvs = new Vector2[vertexCount];
                for (int i = 0; i < vertexCount; i++, at += 8)
                    uvs[i] = new Vector2(System.BitConverter.ToSingle(data, at), System.BitConverter.ToSingle(data, at + 4));
                mesh.normals = normals;
                mesh.uv = uvs;
            }
            else mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // length = boat length in metres (the stored mesh is one unit long, bow along +Z, keel at y = 0).
        Transform BuildBenchy(string name, float length, bool closeUp = false)
        {
            var boat = new GameObject(name).transform;
            AddMeshPart(boat, whiteMesh, closeUp ? mooredWhite : white, length, closeUp);
            var trim = closeUp && mooredTrimMesh ? mooredTrimMesh : redMesh;
            AddMeshPart(boat, trim, closeUp ? mooredRed : red, length, closeUp);
            return boat;
        }

        void AddMarinaFittings(Transform display, float length)
        {
            Add("MarinaBenchyBronze", new Color(.63f, .38f, .13f), .7f, .62f);
            Add("MarinaBenchyRubber", new Color(.035f, .055f, .069f), 0, .35f);
            Add("MarinaBenchyLettering", new Color(.87f, .75f, .50f), .18f, .58f);

            void Add(string resource, Color color, float metallic, float smoothness)
            {
                var mesh = LoadMesh(resource);
                if (!mesh) return;
                var finish = new Material(white) { name = resource };
                finish.SetColor("_BaseColor", color);
                finish.SetFloat("_Metallic", metallic);
                finish.SetFloat("_Smoothness", smoothness);
                marinaFittings.Add((mesh, finish));
                AddMeshPart(display, mesh, finish, length, true);
            }
        }

        static void AddMeshPart(Transform boat, Mesh mesh, Material material, float length, bool closeUp)
        {
            var part = new GameObject(boat.name + " " + mesh.name);
            part.transform.SetParent(boat, false);
            part.transform.localPosition = Vector3.down * length * .12f; // sit the hull a little into the water
            part.transform.localScale = Vector3.one * length;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = closeUp ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = closeUp;
        }

        Transform Build(string name, float s)
        {
            var boat = new GameObject(name).transform;
            void Part(PrimitiveType type, Vector3 position, Vector3 size, Material material, Vector3 euler = default)
            {
                var part = GameObject.CreatePrimitive(type);
                Object.Destroy(part.GetComponent<Collider>());
                part.name = name + " part";
                part.transform.SetParent(boat, false);
                part.transform.localPosition = position * s;
                part.transform.localRotation = Quaternion.Euler(euler);
                part.transform.localScale = size * s;
                var r = part.GetComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            // Rounded hull with a raised bow, red waterline stripe and deck rail.
            Part(PrimitiveType.Capsule, new(0, .35f, 0), new(1.5f, 1.5f, 1.25f), white, new(90, 0, 0));
            Part(PrimitiveType.Sphere, new(0, .65f, 1.05f), new(1.35f, .8f, 1.1f), white);
            Part(PrimitiveType.Cube, new(0, .05f, 0), new(1.52f, .12f, 2.7f), red);
            Part(PrimitiveType.Cube, new(0, 1.0f, 0), new(1.55f, .1f, 2.8f), red);
            // Cabin with round windows, a doorway and the slanted roof.
            Part(PrimitiveType.Cube, new(0, 1.55f, -.25f), new(1.1f, 1.0f, 1.25f), white);
            Part(PrimitiveType.Cube, new(0, 2.12f, -.15f), new(1.3f, .14f, 1.6f), red, new(-8, 0, 0));
            for (int side = -1; side <= 1; side += 2)
            {
                Part(PrimitiveType.Cylinder, new(side * .56f, 1.62f, -.05f), new(.32f, .02f, .32f), dark, new(0, 0, 90));
                Part(PrimitiveType.Cylinder, new(side * .56f, 1.62f, -.55f), new(.32f, .02f, .32f), dark, new(0, 0, 90));
            }
            Part(PrimitiveType.Cube, new(0, 1.5f, .37f), new(.5f, .7f, .02f), dark);
            Part(PrimitiveType.Cube, new(0, 1.5f, -.88f), new(.5f, .7f, .02f), dark);
            // Smokestack with a red band, plus a little bow box.
            Part(PrimitiveType.Cylinder, new(0, 2.45f, -.75f), new(.32f, .35f, .32f), white);
            Part(PrimitiveType.Cylinder, new(0, 2.8f, -.75f), new(.34f, .06f, .34f), red);
            Part(PrimitiveType.Cube, new(0, 1.15f, .95f), new(.4f, .22f, .4f), red);
            return boat;
        }

        public void Animate(IWorldQuery water = null)
        {
            if (!root) return;
            float dt = Time.deltaTime, time = Time.time;
            if (mooredHull)
            {
                if (water != null)
                {
                    // The dock announces the visual before it scales the hull for boarding.
                    // First animation runs after the actual world size is available.
                    if (mooredCrests == null)
                    {
                        float length = MooredModelLength * Mathf.Abs(mooredHull.lossyScale.z);
                        mooredCrests = new SeaLifeDisplacement(root.transform, "Moored Benchy", length, length * .48f,
                            new Color(.83f, .97f, 1f));
                    }
                    Vector3 position = mooredHull.position;
                    // At the berth the wetted hull nudges short crests as it bobs in the swell.
                    mooredCrests.Show(position, mooredHull.forward, water.WaterHeight(position),
                        .27f + .1f * Mathf.Sin(time * .82f));
                }
                return;
            }
            foreach (var b in boats)
            {
                float sign = b.clockwise ? -1 : 1;
                b.angle += sign * b.speed / b.radius * dt;
                var position = new Vector3(Mathf.Cos(b.angle) * b.radius, 0, Mathf.Sin(b.angle) * b.radius);
                var forward = new Vector3(-Mathf.Sin(b.angle), 0, Mathf.Cos(b.angle)) * sign;
                position.y = Mathf.Sin(time * .9f + b.bob) * .08f;
                b.root.localPosition = position;
                b.root.localRotation = Quaternion.LookRotation(forward) *
                    Quaternion.Euler(Mathf.Sin(time * .7f + b.bob) * 1.5f, 0, Mathf.Sin(time * .9f + b.bob) * 2.5f);
                float sea = root.transform.position.y;
                b.crests.Show(b.root.position, root.transform.TransformDirection(forward), sea,
                    .75f + .16f * Mathf.Sin(time * 1.2f + b.bob));
                EmitWake(b, position, forward, dt, time);
            }
        }

        void EmitWake(Boat boat, Vector3 at, Vector3 forward, float dt, float time)
        {
            if (!wake || boat.speed <= 0 || dt <= 0) return;
            boat.wakeDistance += boat.speed * dt;
            if (boat.wakeDistance < WakeSpacing) return;
            boat.wakeDistance %= WakeSpacing;

            var heading = root.transform.TransformDirection(forward);
            var right = Vector3.Cross(Vector3.up, heading);
            var water = root.transform.TransformPoint(new Vector3(at.x, .09f, at.z));
            float ripple = Mathf.Sin(time * 3.8f + boat.bob);
            var shoulder = water + heading * (boat.length * .27f);
            // Bow shoulders widen and fade in world space, so the foam stays behind the hull.
            for (int side = -1; side <= 1; side += 2)
            {
                var lateral = right * side;
                WakePatch(shoulder + lateral * (boat.length * (.16f + .01f * ripple)),
                    lateral * .83f - heading * .16f, boat.length * .24f, 2.7f, .86f, time);
                // Short foam joins the bow shoulders to the stern trail along the wet hull.
                var waterline = water + lateral * (boat.length * .19f) - heading * (boat.length * .18f);
                WakePatch(waterline + Vector3.up * .035f, lateral * .52f - heading * .28f,
                    boat.length * .23f, 1.05f, .95f, time);
            }
            WakePatch(water - heading * (boat.length * .52f) + right * (ripple * .26f),
                -heading * .35f, boat.length * .31f, 4.25f, .88f, time);
        }

        void WakePatch(Vector3 at, Vector3 drift, float size, float life, float alpha, float time)
        {
            wake.Emit(new ParticleSystem.EmitParams
            {
                position = at, velocity = drift, startSize = size, startLifetime = life,
                startColor = new Color(.87f, .99f, .98f, alpha), rotation = time * 89
            }, 1);
        }

        public void Dispose()
        {
            mooredCrests?.Dispose();
            foreach (var boat in boats) boat.crests.Dispose();
            if (root) Object.Destroy(root);
            Object.Destroy(white); Object.Destroy(red); Object.Destroy(dark);
            if (mooredWhite && mooredWhite != white) Object.Destroy(mooredWhite);
            if (mooredRed && mooredRed != red) Object.Destroy(mooredRed);
            if (whiteMesh) Object.Destroy(whiteMesh);
            if (redMesh) Object.Destroy(redMesh);
            if (mooredTrimMesh) Object.Destroy(mooredTrimMesh);
            if (wakePaint) Object.Destroy(wakePaint);
            foreach (var (mesh, finish) in marinaFittings)
            {
                if (mesh) Object.Destroy(mesh);
                if (finish) Object.Destroy(finish);
            }
            marinaFittings.Clear();
        }
    }
}
