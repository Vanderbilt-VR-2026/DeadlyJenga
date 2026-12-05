using System.Collections.Generic;
using System.IO;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.Presentation
{
    public sealed partial class CandyArsenalEffects
    {
        sealed class StormStroke
        {
            public MeshFilter filter;
            public MeshRenderer renderer;
            public Vector3 start, end;
            public float born, travel;
            public bool hit;
        }

        static readonly string[] StormStages =
        {
            "Storm Axe blade current", "Storm Axe release", "Storm Axe airborne tearing slash", "Storm Axe electrical contact"
        };

        readonly List<StormStroke> stormStrokes = new();
        readonly Stack<StormStroke> spentStormStrokes = new();
        MaterialPropertyBlock stormTint;
        Mesh[] stormMeshes;

        bool LoadStormMeshes()
        {
            if (stormMeshes != null) return true;
            var asset = Resources.Load<TextAsset>("StormAxeEffects");
            if (!asset) return false;
            using var reader = new BinaryReader(new MemoryStream(asset.bytes, false));
            if (reader.ReadUInt32() != 0x58464153) return false;
            var ready = new Mesh[StormStages.Length];
            for (int stage = 0; stage < ready.Length; stage++)
            {
                int count = reader.ReadInt32();
                int indexCount = reader.ReadInt32();
                if (count <= 0 || count > ushort.MaxValue || indexCount <= 0 || indexCount > 400000 || indexCount % 3 != 0)
                {
                    foreach (var mesh in ready) if (mesh) Destroy(mesh);
                    return false;
                }
                var positions = new Vector3[count];
                var colors = new Color[count];
                var uv = new Vector2[count];
                for (int i = 0; i < count; i++)
                {
                    positions[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    colors[i] = new Color(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    uv[i] = Vector2.one * .5f;
                }
                var indices = new int[indexCount];
                for (int i = 0; i < indices.Length; i++) indices[i] = reader.ReadUInt16();
                var model = new Mesh { name = StormStages[stage], vertices = positions, colors = colors, uv = uv };
                model.SetTriangles(indices, 0);
                model.UploadMeshData(true);
                ready[stage] = model;
            }
            stormMeshes = ready;
            return true;
        }

        StormStroke NewStormStroke(Transform parent)
        {
            var node = new GameObject("Storm Axe energy", typeof(MeshFilter), typeof(MeshRenderer));
            node.transform.SetParent(parent, false);
            var renderer = node.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = ordnanceRibbon;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return new StormStroke { filter = node.GetComponent<MeshFilter>(), renderer = renderer };
        }

        void UpdateStormCharge(WeaponEffect effect, EquipmentState state)
        {
            bool visible = effect.model && effect.model.gameObject.activeInHierarchy && state.drawn &&
                CandyWeaponImpacts.VisibleToAnyCamera(effect.model.position, 42);
            if (!visible)
            {
                if (effect.stormCharge != null) effect.stormCharge.renderer.enabled = false;
                HideStormLines(effect.bladeArcs);
                return;
            }
            bool meshes = LoadStormMeshes();
            UpdateBladeArcs(effect, state);
            if (!meshes) return;
            if (effect.stormCharge == null || !effect.stormCharge.filter)
            {
                effect.stormCharge = NewStormStroke(effect.model);
                effect.stormCharge.filter.sharedMesh = stormMeshes[0];
                effect.stormCharge.filter.name = StormStages[0];
            }
            var charge = effect.stormCharge.renderer;
            charge.enabled = true;
            // Quest renders without HDR or bloom, so the soft current needs most of its opacity to read.
            float amount = Mathf.Lerp(.8f, 1, state.charge) * (.86f + .14f * Mathf.Sin(Time.time * 28));
            SetStormOpacity(charge, amount);
        }

        // Q92: bright line arcs that crackle over the blade and haft while the axe is held.
        // They use the same Resources energy shader as the other weapon effects, so they ship on Quest,
        // and their colours stay inside 0-1 so they read without HDR or bloom.
        const int BladeArcCount = 4, BladeArcPoints = 7;
        readonly Vector3[] bladeArcPoints = new Vector3[BladeArcPoints];

        void UpdateBladeArcs(WeaponEffect effect, EquipmentState state)
        {
            var arcs = effect.bladeArcs ??= StormLines("Storm blade arc", BladeArcCount, BladeArcPoints);
            var model = effect.model;
            // The exported blade current outlines the head and haft; arcs jump between points inside it.
            var area = stormMeshes != null && stormMeshes[0]
                ? stormMeshes[0].bounds
                : new Bounds(new Vector3(0, .12f, .62f), new Vector3(.05f, .36f, .76f));
            var size = area.size;
            int axis = size.z >= size.x && size.z >= size.y ? 2 : size.y >= size.x ? 1 : 0;
            float scale = Mathf.Abs(model.lossyScale.z);
            int tick = Mathf.FloorToInt(Time.time * 20);
            int id = model.GetInstanceID();
            for (int i = 0; i < arcs.Length; i++)
            {
                var line = arcs[i];
                // A few gaps per second make the current crackle instead of glowing steadily.
                if (ArcNoise(id, tick, i, 0) < .15f)
                {
                    line.enabled = false;
                    continue;
                }
                float start = ArcNoise(id, tick, i, 1);
                float length = Mathf.Lerp(.18f, .45f, ArcNoise(id, tick, i, 2));
                float end = Mathf.Clamp01(start + (ArcNoise(id, tick, i, 3) < .5f ? -length : length));
                for (int j = 0; j < BladeArcPoints; j++)
                {
                    float t = j / (float)(BladeArcPoints - 1);
                    var local = area.center;
                    for (int k = 0; k < 3; k++)
                    {
                        if (k == axis)
                            local[k] = area.min[k] + size[k] * Mathf.Lerp(start, end, t);
                        else
                            // Endpoints touch the metal; the middle jumps away from it.
                            local[k] += (ArcNoise(id, tick, i, 4 + j * 3 + k) - .5f) * size[k] *
                                (1.1f + 1.4f * Mathf.Sin(t * Mathf.PI));
                    }
                    bladeArcPoints[j] = model.TransformPoint(local);
                }
                line.enabled = true;
                line.SetPositions(bladeArcPoints);
                float width = (state.shotgun ? .022f : .016f) * scale;
                line.startWidth = width;
                line.endWidth = width * .45f;
                line.startColor = new Color(.88f, .98f, 1f, 1f);
                line.endColor = new Color(.32f, .70f, 1f, .95f);
            }
        }

        static float ArcNoise(int id, int tick, int arc, int step)
        {
            unchecked
            {
                uint h = (uint)(id * 374761393 + tick * 668265263 + arc * 2246822519u + step * 3266489917u);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }

        void PresentStormShot(EquipmentActionFrame action)
        {
            if (action.remaining < .55f || action.endpoints == null || action.endpoints.Length == 0 ||
                !CandyWeaponImpacts.VisibleToAnyCamera(action.position, 55) || !LoadStormMeshes()) return;
            var travel = action.endpoints[0] - action.position;
            if (travel.sqrMagnitude < .0001f) return;
            if (stormStrokes.Count >= 36) RetireStormStroke(0);
            var stroke = spentStormStrokes.Count > 0 ? spentStormStrokes.Pop() : NewStormStroke(transform);
            stroke.start = action.position;
            stroke.end = action.endpoints[0];
            stroke.born = Time.time;
            stroke.travel = action.shotgun ? Mathf.Clamp(travel.magnitude / 76, .11f, .32f) : .13f;
            stroke.hit = travel.magnitude < (action.shotgun ? 35 : EquipmentSpecifications.Get(EquipmentKind.LaserAxe).range) - .04f;
            stroke.filter.transform.SetPositionAndRotation(stroke.start, Quaternion.LookRotation(travel));
            stroke.filter.gameObject.SetActive(true);
            stormStrokes.Add(stroke);
            SetStormStage(stroke, 1, 1);
        }

        void UpdateStormStrokes()
        {
            for (int i = stormStrokes.Count - 1; i >= 0; i--)
            {
                var stroke = stormStrokes[i];
                float age = Time.time - stroke.born;
                float progress = age / stroke.travel;
                if (progress < 1)
                {
                    int stage = progress < .27f ? 1 : 2;
                    stroke.filter.transform.position = Vector3.LerpUnclamped(stroke.start, stroke.end, progress);
                    SetStormStage(stroke, stage, 1 - .24f * progress);
                    continue;
                }
                float contactAge = (age - stroke.travel) / .26f;
                if (!stroke.hit || contactAge >= 1)
                {
                    RetireStormStroke(i);
                    continue;
                }
                stroke.filter.transform.position = stroke.end;
                stroke.filter.transform.localScale = Vector3.one * Mathf.Lerp(1, 2.1f, contactAge);
                SetStormStage(stroke, 3, 1 - contactAge);
            }
        }

        void SetStormStage(StormStroke stroke, int stage, float alpha)
        {
            if (stroke.filter.sharedMesh != stormMeshes[stage])
            {
                stroke.filter.sharedMesh = stormMeshes[stage];
                stroke.filter.name = StormStages[stage];
            }
            SetStormOpacity(stroke.renderer, alpha);
        }

        void SetStormOpacity(MeshRenderer renderer, float alpha)
        {
            stormTint ??= new MaterialPropertyBlock();
            stormTint.SetColor("_BaseColor", new Color(1, 1, 1, alpha));
            renderer.SetPropertyBlock(stormTint);
        }

        void RetireStormStroke(int i)
        {
            var stroke = stormStrokes[i];
            stroke.filter.transform.localScale = Vector3.one;
            stroke.filter.gameObject.SetActive(false);
            spentStormStrokes.Push(stroke);
            stormStrokes.RemoveAt(i);
        }
    }
}
