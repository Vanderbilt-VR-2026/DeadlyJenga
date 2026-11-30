using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CandyArt
{
    // The meteor rocks baked from the approved Blender v2 scene (Meteors-v2.blend): four shower rocks and the
    // Planet Killer rock, with the v2 crust colour and magma-crack glow baked into two textures.
    // Made by Workboard/Blender-Disaster-Art-Pass/MeteorsFire/scripts/bake_v2_rocks.py.
    public sealed partial class CandyDisasterVisuals
    {
        [System.Serializable] class RockMesh { public string name; public float[] vertices, normals, uvs; public int[] triangles; }
        [System.Serializable] class RockKit { public float glowScale; public RockMesh[] meshes; }

        Mesh[] rockKit;
        List<Matrix4x4>[] rockDraws;
        Material rockKitMaterial;
        bool rockKitLoaded;

        void LoadRockKit()
        {
            if (rockKitLoaded) return;
            rockKitLoaded = true;
            var json = Resources.Load<TextAsset>("CandyScenery/MeteorRockKit");
            var shader = Resources.Load<Shader>("CandyScenery/CandyMeteorRock");
            var colour = Resources.Load<Texture2D>("CandyScenery/MeteorRockColor");
            var glow = Resources.Load<Texture2D>("CandyScenery/MeteorRockGlow");
            if (!json || !shader || !shader.isSupported || !colour || !glow) return;
            var kit = JsonUtility.FromJson<RockKit>(json.text);
            if (kit.meshes == null || kit.meshes.Length == 0) return;
            rockKit = new Mesh[kit.meshes.Length]; rockDraws = new List<Matrix4x4>[kit.meshes.Length];
            for (int k = 0; k < kit.meshes.Length; k++)
            {
                var m = kit.meshes[k]; int count = m.vertices.Length / 3;
                var v = new Vector3[count]; var n = new Vector3[count]; var uv = new Vector2[count];
                float reach = 0;
                for (int i = 0; i < count; i++)
                {
                    v[i] = new Vector3(m.vertices[i * 3], m.vertices[i * 3 + 1], m.vertices[i * 3 + 2]);
                    n[i] = new Vector3(m.normals[i * 3], m.normals[i * 3 + 1], m.normals[i * 3 + 2]);
                    uv[i] = new Vector2(m.uvs[i * 2], m.uvs[i * 2 + 1]);
                    reach = Mathf.Max(reach, v[i].magnitude);
                }
                // Same size as the old sphere rock (radius .5 at scale 1), so meteor sizes and hits stay as they were.
                float fit = reach > 0 ? .52f / reach : 1;
                for (int i = 0; i < count; i++) v[i] *= fit;
                rockKit[k] = new Mesh { name = m.name, vertices = v, normals = n, uv = uv, triangles = m.triangles };
                rockKit[k].RecalculateBounds();
                rockDraws[k] = new List<Matrix4x4>(64);
            }
            rockKitMaterial = new Material(shader) { name = "Meteor rock (Blender v2)", enableInstancing = true };
            rockKitMaterial.SetTexture("_ColorTex", colour);
            rockKitMaterial.SetTexture("_GlowTex", glow);
            rockKitMaterial.SetFloat("_GlowScale", kit.glowScale);
        }

        // Shower meteors use rocks A-D (picked by id); the Planet Killer uses the last rock in the kit.
        void AddKitRock(Matrix4x4 matrix, int id, bool planet)
        {
            LoadRockKit();
            if (rockKit == null) return;
            int count = rockKit.Length;
            int index = planet || count == 1 ? count - 1 : (id & 0x7fffffff) % (count - 1);
            rockDraws[index].Add(matrix);
        }

        void ClearKitRocks()
        {
            if (rockDraws == null) return;
            foreach (var list in rockDraws) list.Clear();
        }

        // True when the Blender rocks were drawn; false means the caller draws the old procedural rock.
        bool DrawKitRocks()
        {
            if (rockKit == null || IcyMeteors()) return false;
            for (int k = 0; k < rockKit.Length; k++) DrawObjects(rockDraws[k], rockKit[k], rockKitMaterial);
            return true;
        }

        void DestroyRockKit()
        {
            if (rockKit != null) foreach (var m in rockKit) if (m) Destroy(m);
            if (rockKitMaterial) Destroy(rockKitMaterial);
        }
    }
}
