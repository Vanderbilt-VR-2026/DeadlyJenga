using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
        readonly List<(Renderer renderer, WardrobeSkinAsset.Part part)> approvedParts = new();
        WardrobeSkinAsset approvedOriginal, appliedSkin;
        Color? appliedTeam;
        Color appliedAvatarColor;
        Mesh baseSkinHead;
        Material[] baseSkinBodyMaterials, baseSkinHeadMaterials;
        CandyAvatarDetail skinDetail;
        bool baseSkinBodyVisible;
        internal bool UsesApprovedSkin => approvedOriginal;

        internal Color Signature(Color player)
        {
            if (appearance.poweredArmor || appearance.skin == AvatarSkin.Default) return player;
            return NaturalColor(player);
        }

        Color skinPrimary;

        bool TryUseApprovedSkin(CandyPlayerRig rig)
        {
            if (appearance.skin == AvatarSkin.Default || appearance.poweredArmor) return false;
            approvedOriginal = Resources.Load<WardrobeSkinAsset>("WardrobeSkins/" + (Ember ? AvatarSkin.Dragon : appearance.skin));
            if (!approvedOriginal) return false;
            skinPrimary = Ember ? (Color)new Color32(255,161,22,255) : approvedOriginal.bodyMaterials[0].GetColor("_BaseColor");
            skinDetail = rig.GetComponent<CandyAvatarDetail>();
            baseSkinHead = skinDetail ? skinDetail.FullHeadMesh : rig.headRenderer.sharedMesh;
            baseSkinBodyMaterials = rig.bodyRenderer.sharedMaterials;
            baseSkinHeadMaterials = rig.headRenderer.sharedMaterials;
            baseSkinBodyVisible = rig.bodyRenderer.enabled;
            return true;
        }

        void ClearApprovedSkin(CandyPlayerRig rig)
        {
            if (!approvedOriginal) return;
            RemoveApprovedParts();
            ClearApprovedOverrides(rig.bodyRenderer, appliedSkin.bodyMaterials.Length);
            ClearApprovedOverrides(rig.headRenderer, appliedSkin.headMaterials.Length);
            rig.bodyRenderer.sharedMaterials = baseSkinBodyMaterials;
            rig.headRenderer.sharedMaterials = baseSkinHeadMaterials;
            rig.headRenderer.sharedMesh = baseSkinHead;
            rig.SetWardrobeHeadScale(Vector3.one);
            if (skinDetail) skinDetail.SetWardrobeMeshes(originalBody, baseSkinHead);
            rig.bodyRenderer.enabled = baseSkinBodyVisible;
            approvedOriginal = null;
            appliedSkin = null;
            appliedTeam = null;
        }

        void RemoveApprovedParts()
        {
            foreach (var (renderer, _) in approvedParts)
            {
                if (!renderer) continue;
                renderer.gameObject.SetActive(false);
                Destroy(renderer.gameObject);
            }
            approvedParts.Clear();
        }

        void RefreshApprovedSkin(CandyPlayerRig rig, Color? team)
        {
            bool teamChanged = !appliedSkin || appliedTeam != team;
            Color avatarColor = rig.BaseAppearanceColor;
            if (teamChanged)
            {
                var skin = team.HasValue
                    ? Resources.Load<WardrobeSkinAsset>("WardrobeSkins/" + appearance.skin + "-" + ColorUtility.ToHtmlStringRGB(team.Value))
                    : approvedOriginal;
                if (!skin) skin = approvedOriginal;
                if (skin != appliedSkin)
                {
                    RemoveApprovedParts();
                    if (appliedSkin)
                    {
                        ClearApprovedOverrides(rig.bodyRenderer, appliedSkin.bodyMaterials.Length);
                        ClearApprovedOverrides(rig.headRenderer, appliedSkin.headMaterials.Length);
                    }
                    // The catalog also contains snapshots of the unmodified master meshes.
                    // Keep remapped material sections and sculpted variants on their authored geometry.
                    bool stockBody = skin.bodyMesh && skin.bodyMesh.name == "Candy body (blended wrists) (spine) 0" &&
                        skin.bodyMesh.subMeshCount == originalBody.subMeshCount;
                    rig.bodyRenderer.sharedMesh = !skin.bodyMesh || stockBody ? originalBody : skin.bodyMesh;
                    rig.headRenderer.sharedMesh = !skin.headMesh || skin.headMesh.name == "Candy head" ? baseSkinHead : skin.headMesh;
                    if (!PreviewOriginalArt && appearance.skin == AvatarSkin.Axolotl)
                        rig.headRenderer.sharedMesh = DimpledHead(rig.headRenderer.sharedMesh);
                    rig.bodyRenderer.sharedMaterials = Surfaces(rig, skin.bodyMaterials);
                    var headMaterials = Surfaces(rig, skin.headMaterials);
                    if (!PreviewOriginalArt && appearance.skin == AvatarSkin.Axolotl &&
                        rig.headRenderer.sharedMesh != baseSkinHead)
                    {
                        headMaterials = (Material[])headMaterials.Clone();
                        headMaterials[0] = CavityFinish(headMaterials[0]);
                    }
                    rig.headRenderer.sharedMaterials = headMaterials;
                    var headSize = skin.headScale;
                    if (!PreviewOriginalArt && appearance.skin == AvatarSkin.Gingerbread)
                        headSize = Vector3.Scale(headSize, new Vector3(1.04f,1.06f,.91f));
                    rig.SetWardrobeHeadScale(headSize);
                    if (skinDetail) skinDetail.SetWardrobeMeshes(rig.bodyRenderer.sharedMesh, rig.headRenderer.sharedMesh);
                    foreach (var part in skin.parts)
                    {
                        if (!PreviewOriginalArt && ReplacedPart(part.label))
                            continue;
                        var piece = new GameObject(part.label);
                        var pose = piece.transform;
                        pose.SetParent(WardrobeSkinAsset.FindBone(rig, part.anchor), false);
                        pose.SetLocalPositionAndRotation(part.position, part.rotation);
                        pose.localScale = part.scale;
                        Renderer renderer;
                        if (part.bones != null && part.bones.Length > 0)
                        {
                            var skinned = piece.AddComponent<SkinnedMeshRenderer>();
                            skinned.sharedMesh = part.mesh;
                            var bones = new Transform[part.bones.Length];
                            for (int i = 0; i < bones.Length; i++)
                                bones[i] = WardrobeSkinAsset.FindBone(rig, part.bones[i]);
                            skinned.bones = bones;
                            skinned.rootBone = WardrobeSkinAsset.FindBone(rig, part.rootBone);
                            skinned.localBounds = part.bounds;
                            renderer = skinned;
                        }
                        else
                        {
                            piece.AddComponent<MeshFilter>().sharedMesh = part.mesh;
                            renderer = piece.AddComponent<MeshRenderer>();
                        }
                        renderer.sharedMaterials = Surfaces(rig, part.materials);
                        renderer.shadowCastingMode = part.shadows;
                        approvedParts.Add((renderer, part));
                    }
                    appliedSkin = skin;
                }
                appliedTeam = team;
                foreach (var (renderer, part) in approvedParts)
                {
                    if (!renderer) continue;
                    ApplyApprovedTeamTint(renderer, part.materials, team);
                    if (!PreviewOriginalArt && appearance.skin == AvatarSkin.Gingerbread &&
                        part.label is "Candy eye" or "Eye catchlight")
                        renderer.transform.localPosition = part.position + Vector3.forward * .012f;
                }
            }

            rig.bodyRenderer.enabled = appliedSkin.bodyVisible;
            rig.headRenderer.enabled = appliedSkin.headVisible;
            if (teamChanged || appliedAvatarColor != avatarColor)
            {
                ApplyApprovedTeamTint(rig.bodyRenderer, appliedSkin.bodyMaterials, team);
                ApplyApprovedTeamTint(rig.headRenderer, appliedSkin.headMaterials, team);
                appliedAvatarColor = avatarColor;
            }
        }

        static readonly Dictionary<Material, Material> glazes = new();
        static readonly Dictionary<Material, Material> cavityFinishes = new();

        static Material CavityFinish(Material source)
        {
            if (!cavityFinishes.TryGetValue(source,out var finish) || !finish)
            {
                finish = new Material(source) { hideFlags = HideFlags.HideAndDontSave };
                finish.EnableKeyword("_CANDY_CAVITY");
                cavityFinishes[source] = finish;
            }
            return finish;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetGlazes()
        {
            foreach (var entry in glazes)
                if (entry.Value && entry.Value != entry.Key) Destroy(entry.Value);
            glazes.Clear();
            foreach (var finish in cavityFinishes.Values)
                if (finish) Destroy(finish);
            cavityFinishes.Clear();
        }

        Material[] Surfaces(CandyPlayerRig rig, Material[] source)
        {
            if (appearance.skin is AvatarSkin.DeepSeaDiver or AvatarSkin.Astronaut or AvatarSkin.CrystalKnight
                or AvatarSkin.NeonRobot || !rig.style) return source;
            Material[] result = source;
            for (int i = 0; i < source.Length; ++i)
            {
                var m = source[i];
                if (!m) continue;
                if (!glazes.TryGetValue(m, out var finish) || !finish)
                {
                    finish = m;
                    if (m.shader.name is "Universal Render Pipeline/Complex Lit" or "Universal Render Pipeline/Lit"
                        && m.renderQueue <= 2000 && m.GetFloat("_Metallic") < .25f &&
                        (!m.GetTexture("_BaseMap") || m.GetTexture("_BaseMap") == Texture2D.whiteTexture) &&
                        !m.IsKeywordEnabled("_NORMALMAP") && !m.IsKeywordEnabled("_EMISSION")
                        && !m.IsKeywordEnabled("_ALPHATEST_ON") && m.GetFloat("_Cull") == 2)
                    {
                        finish = new Material(rig.DefaultSurface()) { name = m.name + " glaze",
                            hideFlags = HideFlags.HideAndDontSave, color = m.GetColor("_BaseColor") };
                        finish.SetFloat("_Smoothness", Mathf.Lerp(m.GetFloat("_Smoothness"), rig.style.smoothness, .72f));
                    }
                    glazes[m] = finish;
                }
                if (finish == m) continue;
                if (result == source) result = (Material[])source.Clone();
                result[i] = finish;
            }
            return result;
        }

        void ApplyApprovedTeamTint(Renderer renderer, Material[] materials, Color? team)
        {
            // Approved team assets already contain their authored finish. Otherwise
            // keep the skin's original finish and apply team color to the main body.
            ClearApprovedOverrides(renderer, materials.Length);
            if (Ember) team ??= skinPrimary;
            if (!team.HasValue || appliedSkin != approvedOriginal) return;
            var main = approvedOriginal.bodyMaterials[0];
            for (int slot = 0; slot < materials.Length; slot++)
            {
                bool belly = Ember && materials[slot] && materials[slot].name.StartsWith("Lime belly");
                if (materials[slot] != main && !belly) continue;
                properties.Clear();
                properties.SetColor("_BaseColor", belly ? (Color)new Color32(255,224,125,255) : team.Value);
                renderer.SetPropertyBlock(properties, slot);
            }
        }

        static void ClearApprovedOverrides(Renderer renderer, int materialCount)
        {
            renderer.SetPropertyBlock(null);
            for (int slot = 0; slot < materialCount; slot++) renderer.SetPropertyBlock(null, slot);
        }

        void SetApprovedSkinFirstPerson(bool active)
        {
            foreach (var (renderer, part) in approvedParts)
            {
                if (!renderer) continue;
                bool blocksView = part.anchor <= 1 || CandyPlayerRig.IsTorsoSkinBone(part.anchor);
                renderer.shadowCastingMode = active && blocksView ? ShadowCastingMode.ShadowsOnly : part.shadows;
            }
        }
    }
}
