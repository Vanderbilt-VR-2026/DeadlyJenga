using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    public sealed partial class MainlandView
    {
        // Decorative skyline beyond the four edges of the flat test map.
        void CandyHills()
        {
            var points=new List<Vector3>();
            var colors=new List<Color32>();
            var triangles=new List<int>();
            var random=new System.Random(7125);
            float Roll()=>(float)random.NextDouble();
            var cream=new Color32(255,232,203,255);
            var gold=new Color32(249,181,64,255);
            var teal=new Color32(36,136,149,255);
            var pink=new Color32(223,98,132,255);
            var violet=new Color32(117,91,159,255);
            var jade=new Color32(68,161,121,255);
            var accents=new[]{teal,pink,violet,jade,new Color32(241,146,83,255)};

            void Band(Vector3 center,float bottom,float top,float r1,float r2,Color32 color,int sides=12)
            {
                int start=points.Count;
                for(int i=0;i<sides;i++)
                {
                    float angle=i*2*Mathf.PI/sides;
                    var ray=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
                    points.Add(center+ray*r1+Vector3.up*bottom);
                    points.Add(center+ray*r2+Vector3.up*top);
                    colors.Add(color);colors.Add(color);
                    int a=start+i*2,b=start+((i+1)%sides)*2;
                    triangles.Add(a);triangles.Add(b);triangles.Add(a+1);
                    if(r2>0){triangles.Add(b);triangles.Add(b+1);triangles.Add(a+1);}
                }
            }
            void Drop(Vector3 p,float h,float radius,Color32 color)
            {
                Band(p,-6,h*.58f,radius,radius*.92f,color);
                Band(p,h*.58f,h*.84f,radius*.92f,radius*.69f,color);
                Band(p,h*.84f,h*.96f,radius*.69f,radius*.36f,cream);
                Band(p,h*.96f,h,radius*.36f,0,cream);
            }
            for(int side=0;side<4;side++)
            {
                var normal=Quaternion.Euler(0,side*90,0)*Vector3.forward;
                var along=Vector3.Cross(normal,Vector3.up);
                float border=side%2==0?310:290;
                for(int i=-400;i<=400;i+=22)
                {
                    var p=normal*(border+88+Roll()*37)+i*along;
                    Drop(p,24+Roll()*83,28+Roll()*29,accents[random.Next(5)]);
                }
                for(int i=-344;i<=344;i+=18)
                {
                    var p=normal*(border+34+Roll()*30)+i*along;
                    float height=13+Roll()*45;
                    float r=5+Roll()*5;
                    var tint=accents[random.Next(5)];
                    int sides=Roll()>.5f?8:12;
                    Band(p,-5,height,r,r,tint,sides);
                    for(float y=5;y<height;y+=5)
                        Band(p,y-1.6f,y,r+.1f,r+.1f,teal,sides);
                    Band(p,height-.7f,height+.4f,r+.45f,r+.45f,cream,sides);
                    Band(p,height+.4f,height+1,r+.45f,r*.86f,gold,sides);
                    if(i%3==0)Drop(p+Vector3.up*(height+1),r*1.6f,r*.87f,pink);
                    else Band(p,height+1,height+r*1.7f,r*.86f,0,cream,sides);
                }
                for(int i=-321;i<=321;i+=7)
                {
                    var p=normal*(border+11+Roll()*6)+i*along;
                    Drop(p,4+Roll()*10,6+Roll()*3,Roll()>.5f?jade:teal);
                }
            }
            Upload(transform,new Piece{points=points.ToArray(),colors=colors.ToArray(),
                vertices=points.Count,indices=triangles.ToArray(),elements=triangles.Count});
        }
    }
}
