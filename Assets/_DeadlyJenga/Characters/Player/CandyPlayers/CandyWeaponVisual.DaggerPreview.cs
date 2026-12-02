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
        static readonly string[] JawbreakerParts = { "Jawbreaker pistol", "Jawbreaker magazine" };
        static bool daggerV2Preview = true, daggerV2Loaded;
        static (Mesh mesh, byte part, bool glass)[] daggerV2;
        static bool jawbreakerLoaded;
        static (Mesh mesh, byte part, bool glass)[] jawbreaker;
        static Material tintCandy, tintCrystal;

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
                daggerV2 = LoadCandyTintModel("PvpDaggerV2", DaggerV2Parts);
            }
            if (daggerV2 == null) return false;
            foreach (var piece in daggerV2) MountCandyTintPiece(root, piece.mesh, piece.glass);
            return true;
        }

        bool TryBuildJawbreaker(Transform root)
        {
            if (!jawbreakerLoaded)
            {
                jawbreakerLoaded = true;
                jawbreaker = LoadCandyTintModel("PvpPistolJawbreaker", JawbreakerParts, 3);
            }
            if (jawbreaker == null) return false;
            var magazine = MakeFeedAssembly(root);
            foreach (var piece in jawbreaker)
                MountCandyTintPiece(piece.part == 1 ? magazine : root, piece.mesh, piece.glass);
            return true;
        }

        static (Mesh mesh, byte part, bool glass)[] LoadCandyTintModel(string resource, string[] parts, int sections = 0)
        {
            var asset = Resources.Load<TextAsset>(resource);
            var shader = Resources.Load<Shader>("CandyTintSurface");
            if (!asset || !shader || !shader.isSupported) return null;
            try
            {
                var pieces = ReadWeaponMeshes(asset.bytes, 0x54524157, parts, sections, readable: true);
                if (!tintCandy)
                {
                    tintCandy = new Material(shader) { name = "Candy tint surface", enableInstancing = true };
                    tintCrystal = new Material(tintCandy) { name = "Candy tint crystal", renderQueue = (int)RenderQueue.Transparent };
                    tintCrystal.SetOverrideTag("RenderType", "Transparent");
                    tintCrystal.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    tintCrystal.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    tintCrystal.SetInt("_ZWrite", 0);
                    tintCrystal.EnableKeyword("_CANDY_CRYSTAL");
                }
                return pieces;
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException)
            {
                Debug.LogWarning("Could not read " + resource + ". " + error.Message);
                return null;
            }
        }

        static void MountCandyTintPiece(Transform root, Mesh mesh, bool glass)
        {
            var go = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(root, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = glass ? tintCrystal : tintCandy;
            renderer.shadowCastingMode = glass ? ShadowCastingMode.Off : ShadowCastingMode.On;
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
