using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyPlayers
{
    public sealed class CandyAvatarAttachments : MonoBehaviour
    {
        [SerializeField] AvatarAppearance appearance;
        CandyAvatarWardrobe wardrobe;
        CandyJaguarAppearance jaguar;
        CandyMushroomAppearance mushroom;
        MaterialPropertyBlock cosmeticTint;
        [SerializeField] MeshRenderer[] renderers;
        public AvatarAppearance Appearance=>appearance;
        internal Color Signature(Color player) => wardrobe ? wardrobe.Signature(player) : player;
        internal bool UsesApprovedSkin => wardrobe && wardrobe.UsesApprovedSkin;
        public void Apply(CandyPlayerRig rig,AvatarAppearance value)
        {
            bool equippedArmor=value.poweredArmor;
            value=CandyPlayerAvatar.SanitizeAppearance(value);
            value.poweredArmor=equippedArmor;
            value=CandyWardrobeCompatibility.Resolve(value).effective;
            if(rig.headRenderer)rig.headRenderer.enabled=(value.accessories&CandyHeadgearMeshes.SculptedHeads)==0;
            if(!wardrobe)wardrobe=GetComponent<CandyAvatarWardrobe>();if(!wardrobe)wardrobe=gameObject.AddComponent<CandyAvatarWardrobe>();
            // Release the previous coat before the next skin takes its material snapshot.
            if (!jaguar) TryGetComponent(out jaguar);
            if (jaguar && (value.accessories & AvatarAccessory.PantherHead) == 0)
                jaguar.Apply(rig, AvatarAccessory.None);
            wardrobe.Apply(rig,value);
            if (!mushroom) TryGetComponent(out mushroom);
            bool showMushroom=value.skin==AvatarSkin.MushroomSprite&&!value.poweredArmor&&!wardrobe.UsesApprovedSkin;
            if(!mushroom&&showMushroom)mushroom=gameObject.AddComponent<CandyMushroomAppearance>();
            if(mushroom)mushroom.Apply(rig,showMushroom,(value.accessories&CandyHeadgearMeshes.ReplacementHeads)!=0);
            const AvatarAccessory feline=AvatarAccessory.PantherHead|AvatarAccessory.PantherClaws|AvatarAccessory.PantherTail;
            if(!jaguar&&(value.accessories&feline)!=0)jaguar=gameObject.AddComponent<CandyJaguarAppearance>();
            if(jaguar)jaguar.Apply(rig,value.accessories);
            if(renderers!=null&&appearance.skin==value.skin&&appearance.accessories==value.accessories)
            {
                bool shadeChanged=appearance.hairShade!=value.hairShade;
                appearance=value;
                if(shadeChanged)Tint(rig);
                return;
            }
            if(renderers!=null)foreach(var r in renderers)if(r){r.gameObject.SetActive(false);Destroy(r.gameObject);}
            appearance=value;var list=new System.Collections.Generic.List<MeshRenderer>();
            for(int i=0;i<32;i++)
            {
                var option=(AvatarAccessory)(1u<<i);if((value.accessories&option)==0)continue;
                if((option&(AvatarAccessory.Glasses|feline|CandyHeadgearMeshes.RemodeledAttachments))!=0)continue;
                if(option==AvatarAccessory.PantherClaws){Add(option,rig.LeftPalm);Add(option,rig.RightPalm);}
                else Add(option,option==AvatarAccessory.Cape||option==AvatarAccessory.PantherTail||option==AvatarAccessory.AngelWings||option==AvatarAccessory.ButterflyWings||option==AvatarAccessory.DragonWings?rig.BodyAnchor:rig.HeadAnchor);
            }
            renderers=list.ToArray();Tint(rig);
            void Add(AvatarAccessory option, Transform bone) => list.Add(CandyAccessoryMeshes.Mount(option, bone));
        }
        public void RefreshPalette(CandyPlayerRig rig){if(wardrobe)wardrobe.RefreshPalette(rig);}
        internal void RefreshPalette(CandyPlayerRig rig, IModeActor actor, ModeActorRuleView? rules)
        {
            if(wardrobe)wardrobe.RefreshPalette(rig,actor,rules);
        }
        public void Tint(CandyPlayerRig rig)
        {
            if (!rig.bodyRenderer) return;
            if (wardrobe) wardrobe.RefreshPalette(rig);
            TintAttachments(rig, wardrobe ? wardrobe.Primary : rig.BaseAppearanceColor);
        }

        internal void TintAttachments(CandyPlayerRig rig, Color primary)
        {
            bool useShade = appearance.hairShade != AvatarHairShade.Original;
            Color shade = useShade ? CandyCosmeticShade.PlayerShade(primary,appearance.hairShade) : default;
            if (jaguar) jaguar.Tint(useShade ? shade : (Color?)null);
            if (renderers == null) return;
            var original = new MaterialPropertyBlock();
            if (!UsesApprovedSkin) rig.bodyRenderer.GetPropertyBlock(original);
            original.SetColor("_BaseColor", primary);
            foreach (var renderer in renderers)
            {
                if (!renderer) continue;
                if (renderer.name == "Attachment - Mohawk")
                {
                    renderer.sharedMaterial = CandyHairMeshes.Glaze(rig.style ? rig.style.material : rig.bodyRenderer.sharedMaterial);
                    CandyHairMeshes.ApplyShade(renderer, cosmeticTint ??= new MaterialPropertyBlock(),
                        CandyCosmeticShade.PlayerShade(primary,appearance.hairShade));
                    continue;
                }
                renderer.sharedMaterial = rig.DefaultSurface();
                renderer.SetPropertyBlock(original);
                if (useShade)
                {
                    cosmeticTint ??= new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(cosmeticTint);
                    cosmeticTint.SetColor("_BaseColor",shade);
                    renderer.SetPropertyBlock(cosmeticTint);
                }
            }
        }
        public void FirstPerson(CandyPlayerRig rig,bool active)
        {
            if(wardrobe)wardrobe.FirstPerson(rig,active);
            if(jaguar)jaguar.FirstPerson(active);
            if(mushroom)mushroom.FirstPerson(active);
            if(renderers==null)return;
            foreach(var r in renderers)if(r)r.shadowCastingMode=active&&(r.transform.parent==rig.HeadAnchor||r.transform.parent==rig.BodyAnchor)?ShadowCastingMode.ShadowsOnly:ShadowCastingMode.On;
        }
    }
}
