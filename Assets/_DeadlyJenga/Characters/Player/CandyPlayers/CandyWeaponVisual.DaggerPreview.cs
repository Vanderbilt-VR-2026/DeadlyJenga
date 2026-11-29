using System;
using System.IO;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyPlayers
{
    // The PvP Dagger v2 (rock-candy blade), approved by Evan on 29 Nov. It is now the default dagger;
    // turning DaggerV2Preview off shows the previous dagger for comparisons.
    public sealed partial class CandyWeaponVisual
    {
        static readonly string[] DaggerV2Parts = { "PvP Dagger v2" };
        static bool daggerV2Preview = true, daggerV2Loaded;
        static (Mesh mesh, byte part, bool glass)[] daggerV2;
        static Material daggerV2Candy, daggerV2Crystal;

        public static bool DaggerV2Preview
        {
            get => daggerV2Preview;
            set
            {
                if (daggerV2Preview == value) return;
                daggerV2Preview = value;
                prepared = false; // pickups made after this use the chosen dagger
            }
        }

        // Play Mode can keep statics between runs; start every run on the approved dagger.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDaggerChoice() => DaggerV2Preview = true;

        bool TryBuildDaggerV2(Transform root)
        {
            if (!daggerV2Loaded)
            {
                daggerV2Loaded = true;
                var asset = Resources.Load<TextAsset>("PvpDaggerV2");
                var shader = Resources.Load<Shader>("CandyTintSurface");
                if (asset && shader && shader.isSupported)
                {
                    try
                    {
                        daggerV2 = ReadWeaponMeshes(asset.bytes, 0x54524157, DaggerV2Parts, readable: true);
                        daggerV2Candy = new Material(shader) { name = "Candy tint surface", enableInstancing = true };
                        daggerV2Crystal = new Material(daggerV2Candy) { name = "Candy tint crystal", renderQueue = (int)RenderQueue.Transparent };
                        daggerV2Crystal.SetOverrideTag("RenderType", "Transparent");
                        daggerV2Crystal.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                        daggerV2Crystal.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                        daggerV2Crystal.SetInt("_ZWrite", 0);
                        daggerV2Crystal.EnableKeyword("_CANDY_CRYSTAL");
                    }
                    catch (Exception error) when (error is IOException || error is InvalidDataException)
                    { Debug.LogWarning("Could not read the PvP Dagger v2 study. " + error.Message); }
                }
            }
            if (daggerV2 == null) return false;
            foreach (var piece in daggerV2)
            {
                var go = new GameObject(piece.mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root, false);
                go.GetComponent<MeshFilter>().sharedMesh = piece.mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = piece.glass ? daggerV2Crystal : daggerV2Candy;
                renderer.shadowCastingMode = piece.glass ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            return true;
        }

        // The tint shader takes all three player shades at once.
        bool PaintTintSurface(MeshRenderer part, Color light, Color dark)
        {
            if (!part.sharedMaterial.name.StartsWith("Candy tint")) return false;
            part.GetPropertyBlock(cosmeticPaint);
            cosmeticPaint.SetColor("_ShadeLight", light);
            cosmeticPaint.SetColor("_ShadeBase", ownerColor);
            cosmeticPaint.SetColor("_ShadeDark", dark);
            part.SetPropertyBlock(cosmeticPaint);
            return true;
        }
    }
}
