using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    public sealed partial class MainlandView
    {
        enum Pendant { Globe, Petals, Prism, Flutes, Lantern, Wings, Drops, Star }

        static Pendant Fixture(int number)
        {
            return number switch
            {
                7 or 8 or 9 or 86 or 122 or 126 => Pendant.Wings,
                3 or 4 or 10 or 11 or 13 or 43 or 46 or 48 or 49 or 66 or 96 or 115 or 118 => Pendant.Flutes,
                16 or 36 or 47 or 55 or 58 or 61 or 69 or 76 or 89 or 112 or 116 or 120 or 124 => Pendant.Petals,
                35 or 51 or 67 or 85 or 87 or 103 or 108 or 109 or 110 or 114 => Pendant.Drops,
                14 or 25 or 38 or 75 or 80 or 82 or 90 or 93 or 123 => Pendant.Prism,
                18 or 19 or 20 or 21 or 22 or 23 or 28 or 56 or 94 or 101 or 125 => Pendant.Lantern,
                1 or 42 or 50 or 102 or 105 or 106 => Pendant.Globe,
                29 or 45 or 54 or 79 or 83 or 97 or 99 => Pendant.Star,
                _ => (Pendant)((number*5+1)%8)
            };
        }

        // One additional mesh per loaded venue, following the Blender hoop on each floor.
        void HangPendants(Transform parent,int index)
        {
            var v=new List<Vector3>();
            var c=new List<Color32>();
            var f=new List<int>();
            Color32 gold=new Color32(249,181,64,255),lit=new Color32(255,246,175,255);
            Color32 rose=new Color32(232,52,98,255),shell=new Color32(255,158,151,255);
            Color32 mint=new Color32(34,185,170,255),ice=new Color32(128,237,254,255);
            Color32 blue=new Color32(40,97,176,255),pearl=new Color32(255,230,192,255);
            void Taper(Vector3 a,Vector3 b,float ra,float rb,Color32 color,int sides=8)
            {
                int j=v.Count;
                var axis=(b-a).normalized;
                var u=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Vector3.up).normalized;
                var w=Vector3.Cross(axis,u);
                for(int s=0;s<sides;s++)
                {
                    float t=s*Mathf.PI*2/sides;
                    var r=u*Mathf.Cos(t)+w*Mathf.Sin(t);
                    v.Add(a+r*ra);v.Add(b+r*rb);c.Add(color);c.Add(color);
                    int p=j+2*s,q=j+2*((s+1)%sides);
                    if(ra>0){f.Add(p);f.Add(q);f.Add(p+1);}
                    if(rb>0){f.Add(q);f.Add(q+1);f.Add(p+1);}
                }
            }
            void Rod(Vector3 a,Vector3 b,float radius,Color32 color)=>Taper(a,b,radius,radius,color,6);
            void Jewel(Vector3 center,Vector3 axis,float radius,Color32 color)
            {
                Taper(center-axis,center-axis*.16f,0,radius,color);
                Taper(center-axis*.16f,center+axis*.25f,radius,radius*.96f,color);
                Taper(center+axis*.25f,center+axis,radius*.96f,0,color);
            }

            Vector3 up=Vector3.up;
            int floors=(index+1<floorIndex.Length?floorIndex[index+1]:178)-floorIndex[index];
            for(int floor=0;floor<floors;floor++)
            {
                var kind=floor==0?Fixture(index+1):(Pendant)((index+floor)%8);
                var origin=new Vector3(0,3.79f+4.8f*floor,-.2f);
                int count=kind switch {Pendant.Flutes=>36,Pendant.Prism=>22,Pendant.Petals=>18,
                    Pendant.Wings=>6,Pendant.Star=>8,Pendant.Drops=>17,_=>10};
                for(int k=0;k<count;k++)
                {
                    float a=2*Mathf.PI*k/count;
                    var r=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                    var t=Vector3.Cross(up,r);
                    var p=origin+1.17f*r;
                    bool even=k%2==0;
                    if(kind==Pendant.Petals)
                    {
                        var axis=.39f*r+(even?.22f:.09f)*up;
                        Jewel(p+axis-.28f*r,axis,.20f,even?rose:shell);
                        Jewel(p-.13f*r+.065f*up,.26f*r-.115f*up,.12f,even?pearl:mint);
                        continue;
                    }
                    var anchor=p+.215f*r;
                    Rod(p,anchor,.018f,gold);
                    float length=.38f+.18f*Mathf.Cos(a*3+index);
                    var b=anchor-up*length;
                    if(kind==Pendant.Flutes)
                    {
                        Taper(b,anchor,.052f,.052f,even?gold:pearl);
                        Jewel(b,up*.069f,.055f,lit);
                        continue;
                    }
                    Rod(anchor,b,.009f,gold);
                    switch(kind)
                    {
                        case Pendant.Wings:
                            Jewel(b,t*.39f,.081f,pearl);
                            Jewel(b+t*.06f,r*.42f,.065f,mint);
                            Jewel(b-t*.24f,r*.19f,.044f,rose);
                            Jewel(b-t*.28f+up*.07f,up*.135f,.045f,rose);
                            break;
                        case Pendant.Lantern:
                            Taper(b,b-up*.08f,.05f,.16f,gold);
                            Taper(b-up*.08f,b-up*.3f,.16f,.13f,even?rose:shell);
                            Taper(b-up*.3f,b-up*.36f,.13f,.045f,gold);
                            Jewel(b-up*.37f,up*.069f,.05f,lit);
                            break;
                        case Pendant.Star:
                            for(int j=0;j<5;j++)
                            {
                                float angle=2*Mathf.PI*j/5;
                                Taper(b,b+.22f*(up*Mathf.Cos(angle)+t*Mathf.Sin(angle)),.085f,0,even?gold:lit,5);
                            }
                            break;
                        case Pendant.Globe:
                            Jewel(b,up*.165f,.158f,even?mint:rose);
                            Taper(b-up*.02f,b+up*.02f,.164f,.164f,gold);
                            break;
                        default:
                            bool crystal=kind==Pendant.Prism;
                            Jewel(b-up*.12f,up*(crystal?.29f:.16f),crystal?.092f:.11f,even?ice:crystal?blue:mint);
                            Jewel(b+up*.13f,up*.045f,.04f,lit);
                            break;
                    }
                }
            }
            Upload(parent,new Piece{points=v.ToArray(),colors=c.ToArray(),vertices=v.Count,
                indices=f.ToArray(),elements=f.Count},index);
        }
    }
}
