#if UNITY_EDITOR
using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
        public static readonly string[] ClothingStudies =
        {
            "Cherry Varsity", "Velvet Tux", "Berry Dress", "Honey Rugby", "Moon Suit",
            "Bakery Apron", "Snow Parka", "Bolt Racer", "Blossom Wrap", "Frog Poncho"
        };

        public void PreviewClothingStudy(CandyPlayerRig rig, string name)
        {
            var study = new CandyStudy();
            study.Tailor(rig,name);
            rig.SetTint(study.tint);
            int start = pieces.Count;
            FittedPatch(rig,name+" bodice",Tone.Cream,.022f,"study",
                (p,n,b)=>b==0 && p.y>.71f);
            if (pieces.Count==start) throw new InvalidOperationException("Missing fitted torso");
            FinishCloth(rig,study.fabric);
            if (study.sleeve.a>0)
            {
                FittedPatch(rig,name+" sleeves",Tone.Cream,.016f,"study",
                    (p,n,b)=>b==2||b==5||(!study.shortSleeves&&(b==3||b==6)));
                FinishCloth(rig,study.sleeve);
            }
            if (study.skirt.a>0)
            {
                FittedSkirt(rig,name+" skirt",Tone.Cream);
                FinishCloth(rig,study.skirt);
            }
            if (study.trousers.a>0)
            {
                Pants(rig,name+" trousers",Tone.Cream);
                FinishCloth(rig,study.trousers);
            }
            MountTrim(rig,name,study);
        }

        void FinishCloth(CandyPlayerRig rig,Color color)
        {
            var piece = pieces[pieces.Count-1];
            piece.renderer.sharedMaterial = rig.DefaultSurface();
            piece.headgear = true;
            piece.finish = color;
        }

        void MountTrim(CandyPlayerRig rig,string name,CandyStudy study)
        {
            // Trim follows the same vertical weight distribution as the underlying torso.
            foreach (var entry in study.parts)
            {
                var builder = new CandyAccessoryMeshes.Builder { Soft=true };
                entry.Value(builder);
                var mesh = builder.Mesh(name);
                mesh.hideFlags = HideFlags.DontSave;
                var points = mesh.vertices;
                var weights = new BoneWeight[points.Length];
                for(int i=0;i<points.Length;i++) weights[i]=study.Weight(points[i].y);
                mesh.boneWeights=weights;
                mesh.bindposes=rig.bodyRenderer.sharedMesh.bindposes;
                var go=new GameObject("Visual - "+name+" trim");
                go.transform.SetParent(rig.transform,false);
                var skin=go.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh=mesh;
                skin.bones=rig.bodyRenderer.bones;
                skin.rootBone=rig.bodyRenderer.rootBone;
                skin.localBounds=rig.bodyRenderer.localBounds;
                skin.updateWhenOffscreen=true;
                pieces.Add(new Piece{renderer=skin,tone=Tone.Cream});
                FinishCloth(rig,entry.Key.Item2);
            }
            Primary=new Color(-1,-1,-1);
            RefreshPalette(rig);
        }

        sealed partial class CandyStudy
        {
            public Color fabric,sleeve,skirt,trousers;
            public bool shortSleeves;
            readonly BoneWeight[] seam = new BoneWeight[81];
            readonly Vector2[] radii = new Vector2[81];
            static int Row(float y)=>Clamp(RoundToInt((y-600)/10),0,80);
            public BoneWeight Weight(float y)=>seam[Row(y*1000)];

            void Measure(Mesh mesh)
            {
                var v=mesh.vertices;
                var w=mesh.boneWeights;
                for(int j=0;j<seam.Length;j++)
                {
                    float best=float.PositiveInfinity;
                    for(int i=0;i<v.Length;i++)
                    {
                        if(!CandyPlayerRig.IsTorsoSkinBone(w[i].boneIndex0)) continue;
                        var p=v[i]*1000;
                        float delta=Abs(p.y-600-j*10);
                        if(delta<best) { best=delta; seam[j]=w[i]; }
                        if(delta<19) radii[j]=Vector2.Max(radii[j],new Vector2(Abs(p.x),Abs(p.z)));
                    }
                }
            }
            Vector2 SizeAt(float y)
            {
                float row=Clamp((y-600)/10,14,65);
                int j=FloorToInt(row);
                Vector2 Smooth(int k)=>(radii[k-1]+2*radii[k]+radii[k+1])*.25f;
                return Vector2.Lerp(Smooth(j),Smooth(j+1),row-j)+Vector2.one*22;
            }
            Vector3 Chest(float x,float y,float lift=5)
            {
                var r=SizeAt(y);
                return V(x,y,r.y*Sqrt(Max(.05f,1-x*x/(r.x*r.x)))+lift);
            }
            void Ribbon(Color c,float y,float height,float puff=10,float wave=0)
            {
                Paint(c,b=>b.Surface((a,t)=>{
                    float phase=2*PI*t;
                    float level=y-height*Cos(phase)+wave*Cos(8*a);
                    var r=SizeAt(level)+Vector2.one*(2+puff*Sin(phase));
                    return .001f*V(r.x*Sin(a),level,r.y*Cos(a));
                },20,80),Torso);
            }
            // Flatten a panel against the chest, tapering each edge independently.
            void Panel(Color c,float bottom,float top,float left,float right,float leftTop,float rightTop,float lift)
            {
                Paint(c,b=>b.Surface((a,t)=>{
                    float x=Lerp(Lerp(left,leftTop,t),Lerp(right,rightTop,t),.5f+.5f*Sin(a));
                    return .001f*Chest(x,Lerp(bottom,top,t),lift+8*Cos(a)+Min(0,Cos(a))*lift);
                },28,36),Torso);
            }
            void Seam(Color c,float x,float y,float u,float v,float width,float lift=6)
                => Line(c,t=>Chest(Lerp(x,u,t),Lerp(y,v,t),lift),width,Torso);
            void BowAt(float y,Color c,Color center)
            {
                foreach(int s in Sides) Oval(c,Chest(s*57,y,26),60,44,26,s*16,Torso);
                Oval(center,Chest(0,y,43),27,28,20,0,Torso);
            }
            void Flower(float x,float y,Color c)
            {
                for(int i=0;i<5;i++)
                {
                    float a=i*2*PI/5;
                    Oval(c,Chest(x+31*Sin(a),y+31*Cos(a),44),20,27,14,-a*Rad2Deg,Torso);
                }
                Dot(Gold,Chest(x,y,58),19,Torso);
            }
            public void Tailor(CandyPlayerRig rig,string name)
            {
                tint=C(0x399fea);
                Measure(rig.bodyRenderer.sharedMesh);
                switch(name)
                {
                    case "Cherry Varsity":
                        fabric=Jam; sleeve=Milk;
                        Ribbon(Navy,768,42); Ribbon(Milk,768,10,17);
                        Ribbon(Navy,1260,30); Ribbon(Milk,1260,8,17);
                        Seam(Milk,0,804,0,1230,10);
                        for(int i=0;i<5;i++) Dot(Gold,Chest(0,845+i*88,19),12,Torso);
                        foreach(int s in Sides) Seam(Navy,s*84,836,s*142,925,14);
                        Seam(Mint,56,1093,89,1172,7);
                        Seam(Mint,120,1101,89,1172,7);
                        foreach(int x in new[]{56,118}) Dot(Milk,Chest(x,1085,14),33,Torso);
                        break;
                    case "Velvet Tux":
                        fabric=sleeve=trousers=C(0x261e45);
                        Panel(Milk,986,1280,-3,3,-135,135,6);
                        foreach(int s in Sides)
                        {
                            Panel(Plum,970,1210,-6,6,131*s-41,131*s+41,17);
                            Panel(C(0x854480),1140,1280,83*s-3,83*s+3,127*s-53,127*s+53,27);
                        }
                        BowAt(1217,Berry,Jam);
                        foreach(int y in new[]{841,936,1084,1130}) Dot(Gold,Chest(0,y,20),13,Torso);
                        break;
                    case "Berry Dress":
                        fabric=Rose; skirt=Jam;
                        Ribbon(Milk,813,48,16); BowAt(811,Berry,Gold);
                        Ribbon(Mint,1251,35,20,23);
                        foreach(int s in Sides)
                            for(int i=0;i<3;i++) Oval(Milk,Chest(s*(i==1?103:52),924+i*96),10,19,9,s*12,Torso);
                        break;
                    case "Honey Rugby":
                        fabric=sleeve=Gold; shortSleeves=true;
                        for(int i=0;i<3;i++) Ribbon(Ink,783+i*165,46);
                        Ribbon(Milk,1261,32,20);
                        foreach(int s in Sides) Panel(Milk,1165,1256,45*s-2,45*s+2,86*s-63,86*s+63,26);
                        Dot(Milk,Chest(0,1171,11),13,Torso);
                        foreach(int s in Sides) Oval(White,V(s*83,1082,-181),69,116,35,-s*29,Torso);
                        break;
                    case "Moon Suit":
                        fabric=sleeve=trousers=White;
                        Ribbon(Navy,1247,48,27); Ribbon(Sky,1249,14,33);
                        Ribbon(Navy,796,47); Ribbon(Sky,796,12,18);
                        Oval(Navy,Chest(0,1030),145,109,35,0,Torso);
                        Oval(Sky,V(0,1052,Chest(0,1030).z+32),106,55,20,0,Torso);
                        foreach(int s in Sides) Dot(s<0?Berry:Gold,V(s*46,972,Chest(0,1030).z+31),18,Torso);
                        foreach(int s in Sides) Oval(Navy,V(s*86,1022,-179),73,181,61,0,Torso);
                        break;
                    case "Bakery Apron":
                        fabric=sleeve=Mint; shortSleeves=true; trousers=Cocoa;
                        Ribbon(Milk,861,44);
                        foreach(int s in Sides) Panel(Milk,1060,1280,76*s-22,76*s+22,122*s-22,122*s+22,10);
                        Panel(Milk,740,1147,-160,160,-102,102,13);
                        Oval(C(0xd37334),Chest(0,1038,30),90,76,21,0,Torso);
                        for(int i=0;i<6;i++) Dot(Cocoa,V(52*Sin(i*2.4f),1038+43*Cos(i*2.4f),Chest(0,1038).z+47),11,Torso);
                        Oval(Rose,Chest(0,833,23),110,49,19,0,Torso);
                        break;
                    case "Snow Parka":
                        fabric=sleeve=C(0x5095ec);
                        Ribbon(Milk,758,40,23); Ribbon(Milk,1238,71,43);
                        Paint(fabric,CandyHoodieVisuals.FoldedHood,Torso);
                        Seam(Navy,0,804,0,1165,13);
                        foreach(int s in Sides)
                        {
                            Seam(Milk,s*62,1196,s*86,1021,9,26);
                            Dot(Milk,Chest(s*86,1015,25),37,Torso);
                            Seam(Navy,s*83,854,s*149,919,14);
                        }
                        break;
                    case "Bolt Racer":
                        fabric=trousers=Navy; sleeve=Berry;
                        Ribbon(Berry,776,46); Ribbon(Milk,776,12,19);
                        Ribbon(Berry,1260,28);
                        Panel(White,820,1240,-146,-84,90,152,9);
                        Panel(Berry,820,1240,-113,-84,123,152,19);
                        Panel(Lemon,1040,1220,-86,-4,38,40,34);
                        Panel(Lemon,1040,1100,-86,51,-45,84,34);
                        Panel(Lemon,882,1100,-49,-47,2,84,34);
                        break;
                    case "Blossom Wrap":
                        fabric=sleeve=Grape; skirt=C(0x552095);
                        Panel(Rose,920,1280,45,108,-154,-86,10);
                        Panel(Rose,920,1280,-108,-45,86,154,25);
                        Seam(Milk,-47,945,149,1279,7,32);
                        Ribbon(Plum,886,76,31); Ribbon(Gold,882,11,38);
                        Flower(63,886,Milk);
                        foreach(int s in Sides) Oval(Rose,V(s*94,892,-179),110,76,47,s*25,Torso);
                        Oval(Gold,V(0,892,-198),48,57,38,0,Torso);
                        break;
                    case "Frog Poncho":
                        fabric=C(0x3bbb76);
                        Paint(fabric,CandyHoodieVisuals.FoldedHood,Torso);
                        Ribbon(Lime,790,54,29,28);
                        Ribbon(fabric,1200,71,58);
                        Ribbon(Mint,1214,53,61);
                        foreach(int s in Sides)
                        {
                            Oval(Lime,Chest(s*88,1223,55),61,66,53,0,Torso);
                            Dot(Ink,Chest(s*88,1232,101),25,Torso);
                            Dot(White,Chest(s*88-6,1242,122),8,Torso);
                            Oval(Rose,Chest(s*126,1101,4),34,19,13,0,Torso);
                        }
                        Line(Ink,t=>Chest(122*t-61,1128-34*Sin(PI*t),10),10,Torso);
                        Oval(Lime,Chest(0,934,3),119,82,23,0,Torso);
                        break;
                    default: throw new ArgumentException(name);
                }
            }
        }
    }
}
#endif
