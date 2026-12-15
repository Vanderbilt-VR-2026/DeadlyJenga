using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
        void BuildInlays(CandyPlayerRig rig)
        {
            void Trim(AvatarAccessory id, int bone, Color color, System.Action<CandyAccessoryMeshes.Builder> sculpt)
            {
                if ((appearance.accessories & id) == 0) return;
                Add(rig, "inlay " + id, bone, Tone.Cream, sculpt);
                var p = pieces[pieces.Count - 1];
                p.headgear = true;
                p.finish = color;
                p.renderer.sharedMaterial = CandyHairMeshes.Glaze(rig.bodyRenderer.sharedMaterial);
            }

            var ivory = new Color(1,.89f,.68f);
            var gold = new Color(1,.66f,.16f);
            var pink = new Color(1,.32f,.53f);
            Trim(AvatarAccessory.RabbitEars, 1, pink, b =>
            {
                for (int s = -1; s <= 1; s += 2)
                    b.Sphere(new Vector3(s*.115f,.37f,.033f),new Vector3(.044f,.197f,.02f),Quaternion.Euler(0,0,s*-12));
            });
            Trim(AvatarAccessory.Headphones, 1, gold, b =>
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    b.Ring(new Vector3(s*.272f,0,0),.061f,.008f,Quaternion.Euler(0,90,0),new Vector2(1,1.26f));
                    b.Sphere(new Vector3(s*.288f,0,0),new Vector3(.009f,.043f,.041f));
                }
            });
            Trim(AvatarAccessory.Beanie, 1, ivory, b =>
            {
                b.Ring(new Vector3(0,.129f,-.01f),.258f,.006f,Quaternion.Euler(90,0,0),new Vector2(1,.97f));
                b.Box(new Vector3(.059f,.123f,.238f),new Vector3(.052f,.053f,.023f));
            });
            Trim(AvatarAccessory.Halo, 1, gold, b =>
                b.Ring(new Vector3(0,.37f,0),.25f,.008f,Quaternion.Euler(90,0,0)));
            Trim(AvatarAccessory.RobotAntenna, 1, gold, b =>
                b.Ring(new Vector3(0,.46f,0),.06f,.009f,Quaternion.Euler(90,0,18)));
            Trim(AvatarAccessory.UnicornHorn, 1, ivory, b =>
            {
                var axis = new Vector3(0,.36f,.14f);
                for (int i = 1; i < 4; i++)
                    b.Ring(new Vector3(0,.13f,.14f) + axis * (.22f*i),.072f*(1-.22f*i),.011f,
                        Quaternion.FromToRotation(Vector3.forward,axis.normalized));
            });
            Trim(AvatarAccessory.AntAntennae, 1, pink, b =>
            {
                for (int s = -1; s <= 1; s += 2)
                    b.Sphere(new Vector3(s*.22f,.43f,.19f), Vector3.one*.047f);
            });
            Trim(AvatarAccessory.ButterflyWings, 0, ivory, b =>
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    var rot = Quaternion.Euler(0,-15*s,-20*s);
                    var center = new Vector3(s*.34f,1.29f,-.22f);
                    b.Ring(center,.222f,.011f,rot,new Vector2(1.38f,1));
                    b.Ring(new Vector3(s*.27f,.996f,-.20f),.184f,.011f,Quaternion.Euler(0,-12*s,28*s),new Vector2(1.21f,1));
                    b.Sphere(center+rot*new Vector3(s*.087f,.032f,-.034f),new Vector3(.061f,.061f,.014f),rot);
                    for (int j = 0; j < 4; j++)
                        b.Sphere(center+rot*new Vector3(s*(.15f-.055f*j),.12f,-.023f),Vector3.one*(.022f-.003f*j));
                }
            });
            Trim(AvatarAccessory.DragonWings, 0, gold, b =>
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    var wrist = new Vector3(s*.30f,1.52f,-.22f);
                    b.Sphere(wrist,Vector3.one*.045f);
                    b.Beam(wrist,new Vector3(s*.88f,1.58f,-.40f),.022f);
                    b.Cone(wrist,new Vector3(s*.37f,1.65f,-.25f),.032f,0,12);
                }
            });
            Trim(AvatarAccessory.AngelWings, 0, ivory, b =>
            {
                for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i < 5; ++i)
                    b.Sphere(new Vector3(s*(.16f+i*.067f),1.158f-i*.014f,-.239f),
                        new Vector3(.047f,.094f,.026f), Quaternion.Euler(0,0,s*(-18-i*9)));
            });
            Trim(AvatarAccessory.Cape, 0, gold, b =>
            {
                b.Beam(new Vector3(-.155f,1.255f,-.165f),new Vector3(.155f,1.255f,-.165f),.014f);
                b.Sphere(new Vector3(0,1.25f,-.194f),new Vector3(.045f,.045f,.019f));
            });
        }
    }
}
