using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyPlayers
{
    internal readonly struct CandySkinFit
    {
        const AvatarAccessory Back = AvatarAccessory.ButterflyWings | AvatarAccessory.AngelWings |
            AvatarAccessory.DragonWings | AvatarAccessory.Cape;

        internal static bool PetiteHat(AvatarSkin skin) =>
            skin is AvatarSkin.Fox or AvatarSkin.Cat or AvatarSkin.Husky or AvatarSkin.Wolf or AvatarSkin.Werewolf
                or AvatarSkin.Horse or AvatarSkin.Zebra or AvatarSkin.Owl or AvatarSkin.Koala or AvatarSkin.Panda
                or AvatarSkin.HoneyBear or AvatarSkin.Leopard or AvatarSkin.GoldenRetriever or AvatarSkin.Elephant
                or AvatarSkin.Axolotl or AvatarSkin.Squirrel or AvatarSkin.Raccoon or AvatarSkin.Monkey;

        internal static void Filter(ref AvatarAppearance look)
        {
            var skin = look.skin;
            look.accessories &= ~(CandyHeadgearMeshes.SculptedHeads | AvatarAccessory.PantherHead);
            if (skin is AvatarSkin.Dragon or AvatarSkin.EmberDragon or AvatarSkin.Gargoyle or AvatarSkin.Turtle or AvatarSkin.Vampire
                or AvatarSkin.SpacePirate or AvatarSkin.Squirrel or AvatarSkin.Astronaut or AvatarSkin.StormWizard)
                look.accessories &= ~Back;

            // Keep the silhouette of tails and fins that extend past the cape.
            if (skin is AvatarSkin.Fox or AvatarSkin.Axolotl or AvatarSkin.Rabbit or AvatarSkin.Alligator
                or AvatarSkin.Horse or AvatarSkin.Fish or AvatarSkin.Clownfish or AvatarSkin.Raccoon
                or AvatarSkin.TRex or AvatarSkin.Cat or AvatarSkin.Otter or AvatarSkin.Leopard or AvatarSkin.Zebra
                or AvatarSkin.Monkey or AvatarSkin.HoneyBear or AvatarSkin.Lion or AvatarSkin.GoldenRetriever)
                look.accessories &= ~AvatarAccessory.Cape;
            if (skin == AvatarSkin.Ghost)
            {
                // The shroud and its face are one torso mesh. A head attachment would turn independently.
                look.accessories &= Back;
                look.hair = AvatarHair.None;
                look.eyewear = AvatarEyewear.None;
                return;
            }

            bool sealedHead = skin is AvatarSkin.Astronaut or AvatarSkin.DeepSeaDiver or AvatarSkin.CrystalKnight
                or AvatarSkin.CandyKnight or AvatarSkin.CyberSamurai or AvatarSkin.NeonRobot;
            bool hat = skin is AvatarSkin.Witch or AvatarSkin.Santa or AvatarSkin.Elf or AvatarSkin.Sailor
                or AvatarSkin.Scarecrow or AvatarSkin.StormWizard or AvatarSkin.MushroomSprite or AvatarSkin.RobinHood
                or AvatarSkin.SpacePirate or AvatarSkin.Inmate or AvatarSkin.CandyCorn;
            bool crest = skin is AvatarSkin.Reindeer or AvatarSkin.Pineapple or AvatarSkin.Lion or AvatarSkin.Rabbit
                or AvatarSkin.Dragon or AvatarSkin.EmberDragon or AvatarSkin.Parrot or AvatarSkin.Gargoyle or AvatarSkin.Banana
                or AvatarSkin.ScaryClown or AvatarSkin.FriendlyClown or AvatarSkin.RagDoll or AvatarSkin.MrsClaus
                or AvatarSkin.Frankenstein or AvatarSkin.DiscoAlien or AvatarSkin.JackOLantern or AvatarSkin.HeadlessHorseman;
            if (sealedHead || hat || crest)
            {
                look.hair = AvatarHair.None;
                look.accessories &= Back | AvatarAccessory.Glasses | AvatarAccessory.LongNose;
            }
            else if (PetiteHat(skin))
                look.accessories &= Back | AvatarAccessory.Glasses | AvatarAccessory.LongNose |
                    AvatarAccessory.Halo | AvatarAccessory.UnicornHorn | AvatarAccessory.Mohawk |
                    AvatarAccessory.PartyHat | AvatarAccessory.RobotAntenna | AvatarAccessory.Crown | AvatarAccessory.TopHat;

            if (sealedHead || skin is AvatarSkin.CyclopsMonster or AvatarSkin.CandyCorn or AvatarSkin.HeadlessHorseman
                or AvatarSkin.Snake or AvatarSkin.TRex or AvatarSkin.Zebra or AvatarSkin.Alligator)
            {
                look.eyewear = AvatarEyewear.None;
                look.accessories &= ~AvatarAccessory.Glasses;
            }
            if (skin is not (AvatarSkin.Gingerbread or AvatarSkin.Mummy or AvatarSkin.Frankenstein
                or AvatarSkin.Axolotl or AvatarSkin.RagDoll or AvatarSkin.DiscoAlien))
                look.accessories &= ~AvatarAccessory.LongNose;
        }

        readonly Vector3 scale, offset;

        CandySkinFit(float width, float height, float depth)
        {
            scale = new Vector3(width, 1, 1 + depth * 2.8f);
            offset = new Vector3(0, height, depth - .24f * (scale.z - 1));
        }

        // Measure once at equip time in the same head-local space as the frames.
        internal static CandySkinFit Face(WardrobeSkinAsset skin)
        {
            if (skin)
            {
                foreach (var part in skin.parts)
                {
                    if (part.anchor != 1 || !part.mesh || part.label.IndexOf("eye", System.StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    var bounds = part.mesh.bounds;
                    var center = part.position + part.rotation * Vector3.Scale(bounds.center, part.scale);
                    if (center.z < .08f || Mathf.Abs(center.x) < .025f) continue;
                    float front = center.z + bounds.extents.z * Mathf.Abs(part.scale.z);
                    return new CandySkinFit(Mathf.Clamp(Mathf.Abs(center.x) / .101f, .97f, 1.13f),
                        Mathf.Clamp(center.y - .025f, -.045f, .07f), Mathf.Clamp(front - .219f, .002f, .11f));
                }
            }
            return new CandySkinFit(1, 0, 0);
        }

        internal void Apply(Transform part)
        {
            part.localScale = scale;
            part.localPosition += offset;
        }
    }
}
