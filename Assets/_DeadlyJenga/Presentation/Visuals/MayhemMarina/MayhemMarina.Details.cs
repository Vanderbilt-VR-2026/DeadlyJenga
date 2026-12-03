using System.Collections.Generic;
using UnityEngine;
using F=DeadlyJenga.CandyArt.Marina.MarinaFinish;

namespace DeadlyJenga.CandyArt.Marina
{
    public sealed partial class MayhemMarina
    {
        void Planting()
        {
            // Rock shelves and sea grape break up the two ends of the north cove.
            foreach (float head in new[] { 1.5f, 5.4f, 9.8f, 14.4f, 18.7f })
                for (int i=0; i<4; i++)
                {
                    var p = BeachPoint(head+i*.22f,.72f+.06f*(i%3));
                    Rock(p-Vector3.up*.22f,new Vector3(.72f+i*.15f,.52f+i*.13f,.95f),i+(int)(head*11),true);
                }
            Palm(new Vector3(-18.8f,1.285f,11.6f),6.8f,.65f,0);
            Palm(new Vector3(-22,1.3f,-1.5f),4.6f,-.4f,7);
            float[] groves = { 2, 4.8f, 5.5f, 6.1f, 8.8f, 9.5f, 10.3f, 12.3f, 15.1f, 18.9f };
            for (int i=0; i<groves.Length; i++)
            {
                float station=groves[i];
                var p=BeachPoint(station,.41f+.09f*(i%3));
                Palm(p,4.3f+(i*7%5)*.52f,i%2==0?.85f:-.65f,i+10);
                for (int j=0;j<4;j++)
                    Shrub(BeachPoint(station+(j-1.5f)*.18f,.31f+.09f*(j%3)),.72f+j*.14f,i*7+j);
            }
            BeachCarving(BeachPoint(4.25f,.59f),-57,1.04f);
            BeachCarving(BeachPoint(6.55f,.60f),-96,.79f);
            BeachCarving(BeachPoint(9.8f,.56f),-117,1.22f);
            Vector3[] pots={new(-16.5f,1.285f,2.72f),new(-16.9f,1.285f,12.1f),new(6.9f,CinemaFloor,11.05f)};
            for(int i=0;i<pots.Length;i++)Pot(pots[i],.45f+(i%3)*.07f,.72f+(i%2)*.12f,i+20);
            for(int i=0;i<18;i++)
            {
                float degrees=Mathf.Lerp(-125,110,i/17f);
                if(degrees>EastCut)continue;
                float a=degrees*Mathf.Deg2Rad;
                var p=new Vector3(Mathf.Sin(a)*21.2f,1.25f,4+Mathf.Cos(a)*18.7f);
                // Leave clear approaches to the beach ramps.
                if(Mathf.Abs(p.z-9.0f)<2.0f && Mathf.Abs(p.x)>19) continue;
                Shrub(p,.6f+(i%3)*.15f,i);
            }
            mesh.Beam(new Vector3(-16.5f,1.24f,-20.1f),new Vector3(-16.5f,2.48f,-20.1f),.10f,F.DarkWood);
            LifeRing(new Vector3(-16.5f,1.98f,-20.28f),Quaternion.Euler(0,25,0));
        }
        void BeachCarving(Vector3 sand,float yaw,float size)
        {
            var facing=Quaternion.Euler(0,yaw,0);
            Vector3 At(float x,float y,float z) => sand + facing*new Vector3(x,y,z)*size;
            void Oval(float x,float y,float z,float w,float h,float d,F finish) =>
                mesh.Ellipsoid(At(x,y,z),new Vector3(w,h,d)*size,finish,facing,9,16);
            mesh.Box(At(0,1.10f,0),new Vector3(1.42f,2.85f,1.02f)*size,F.Wood,.23f*size,true,facing);
            Oval(0,2.30f,0,.79f,.32f,.58f,F.DarkWood);
            for(int i=-2;i<=2;i++)
                mesh.Beam(At(i*.25f,2.31f,.46f),At(i*.26f+.11f,2.50f,.41f),.035f*size,F.Brass);
            for(int side=-1;side<=1;side+=2)
            {
                Oval(side*.67f,1.36f,0,.18f,.44f,.28f,F.DarkWood);
                Oval(side*.32f,1.67f,.50f,.25f,.13f,.065f,F.DarkWood);
                Oval(side*.32f,1.66f,.558f,.10f,.069f,.028f,F.Teal);
                mesh.Beam(At(side*.09f,1.79f,.52f),At(side*.61f,1.99f,.46f),.105f*size,F.Wood);
                mesh.Beam(At(side*.52f,1.32f,.49f),At(side*.32f,1.16f,.53f),.045f*size,F.Brass);
            }
            Oval(0,1.45f,.52f,.16f,.35f,.23f,F.Wood);
            Oval(0,.86f,.49f,.45f,.22f,.071f,F.DarkWood);
            mesh.Tube(new[]{At(-.42f,.90f,.55f),At(0,1.00f,.56f),At(.42f,.90f,.55f)},.057f*size,F.Wood,8);
            mesh.Beam(At(-.31f,.75f,.54f),At(.31f,.75f,.54f),.05f*size,F.Wood);
        }

        void Palm(Vector3 p,float height,float lean,int seed)
        {
            Vector3 offset=new(Mathf.Sin(seed*1.7f)*lean,0,Mathf.Cos(seed*2.2f)*lean);var path=new List<Vector3>();
            for(int i=0;i<=16;i++){float t=i/16f;path.Add(p+Vector3.up*(height*t)+offset*t*t);}
            mesh.Tube(path,.21f,F.Wood,12,false,.13f);Vector3 crown=path[path.Count-1];
            for(int i=0;i<14;i++)
            {
                float t=(i+.5f)/15f;var center=p+Vector3.up*(height*t)+offset*t*t;
                mesh.Ellipsoid(center,new Vector3(Mathf.Lerp(.215f,.14f,t),.027f,Mathf.Lerp(.215f,.14f,t)),F.DarkWood,rings:4,sides:12);
            }
            for(int leaf=0;leaf<8;leaf++)
            {
                float angle=(leaf/8f*Mathf.PI*2)+seed*.37f;Vector3 dir=new(Mathf.Cos(angle),0,Mathf.Sin(angle)),side=Vector3.Cross(Vector3.up,dir);
                float length=height*.52f;var stem=new List<Vector3>();
                for(int i=0;i<=16;i++){float t=i/16f;stem.Add(crown+dir*(length*t)+Vector3.up*(Mathf.Sin(t*Mathf.PI)*.8f-.95f*t*t));}
                mesh.Tube(stem,.032f,F.LeafLight,5,false,.009f);
                for(int i=1;i<15;i++)
                {
                    float t=i/16f;var start=crown+dir*(length*t)+Vector3.up*(Mathf.Sin(t*Mathf.PI)*.8f-.95f*t*t);
                    float blade=Mathf.Sin(t*Mathf.PI)*1.05f;
                    mesh.Leaf(start,(side*.94f+dir*.35f).normalized,blade,.12f,.10f,leaf%2==0?F.Leaf:F.LeafLight);
                    mesh.Leaf(start,(-side*.94f+dir*.35f).normalized,blade,.12f,.10f,leaf%2==0?F.LeafLight:F.Leaf);
                }
            }
            for(int i=0;i<3;i++){float a=i*Mathf.PI*2/3;mesh.Ellipsoid(crown+new Vector3(Mathf.Cos(a)*.2f,-.14f,Mathf.Sin(a)*.2f),new Vector3(.16f,.2f,.16f),F.DarkWood,rings:7,sides:10);}
            Shrub(p,.8f,seed);
        }
        void Pot(Vector3 p,float radius,float height,int seed)
        {
            mesh.Disk(p,radius*.82f,height*.12f,F.Ivory,false,24);
            mesh.Ellipsoid(p+Vector3.up*height*.49f,new Vector3(radius,height*.51f,radius),seed%2==0 ? F.CandyMint : F.Ivory,rings:7,sides:14,solid:true);
            mesh.Disk(p+Vector3.up*(height-.04f),radius*.89f,.06f,F.DarkWood,false,24);
            var rim=new List<Vector3>();for(int i=0;i<=32;i++){float a=i*Mathf.PI/16;rim.Add(p+new Vector3(Mathf.Cos(a)*radius*.89f,height,Mathf.Sin(a)*radius*.89f));}mesh.Tube(rim,.045f,F.Ivory,8);
            Shrub(p+Vector3.up*height,radius*1.5f,seed);
        }
        void Shrub(Vector3 p,float scale,int seed)
        {
            for(int i=0;i<8;i++)
            {
                float a=i*Mathf.PI*.764f+seed;Vector3 d=new(Mathf.Cos(a),0,Mathf.Sin(a));
                mesh.Leaf(p,d,scale*(.8f+(i%3)*.16f),scale*.18f,scale*.58f,i%2==0?F.LeafLight:F.Leaf);
            }
            if(seed%3!=0)return;
            for(int i=0;i<3;i++)
            {
                float a=i*Mathf.PI*2/3;var center=p+new Vector3(Mathf.Cos(a)*scale*.22f,.48f*scale,Mathf.Sin(a)*scale*.22f);
                mesh.Beam(p,center,.018f,F.Leaf, false);
                for(int petal=0;petal<5;petal++){float b=petal*Mathf.PI*2/5;mesh.Ellipsoid(center+new Vector3(Mathf.Cos(b)*.09f,.01f,Mathf.Sin(b)*.09f),new Vector3(.085f,.04f,.085f),seed%2==0?F.Coral:F.Purple,rings:5,sides:8);}
                mesh.Ellipsoid(center+Vector3.up*.03f,Vector3.one*.045f,F.Brass,rings:4,sides:8);
            }
        }
        void Lantern(Vector3 p,float radius)
        {
            mesh.Ellipsoid(p,new Vector3(radius,radius*1.2f,radius),F.Glow,rings:10,sides:16);
            mesh.Disk(p-Vector3.up*radius*1.17f,radius*.6f,.05f,F.Brass,false,16);
            mesh.Disk(p+Vector3.up*radius*1.1f,radius*.6f,.05f,F.Brass,false,16);
            mesh.Beam(p+Vector3.up*radius,p+Vector3.up*(radius+.3f),.025f,F.Brass);
        }
        void Rock(Vector3 p,Vector3 radius,int seed,bool solid=false)
        {
            mesh.Ellipsoid(p,radius,F.Rock,Quaternion.Euler(seed*17,seed*63,seed*11),rings:6,sides:10,solid:solid);
            mesh.Ellipsoid(p+new Vector3(radius.x*.43f,radius.y*.21f,0),radius*.64f,F.Ivory,Quaternion.Euler(14,seed*41,7),rings:5,sides:8);
        }
        void Buoy(Vector3 p,F color)
        {
            mesh.Disk(p,.23f,.16f,F.Ivory,false,20);mesh.Disk(p+Vector3.up*.15f,.16f,.19f,color,false,20);
            mesh.Disk(p+Vector3.up*.34f,.13f,.12f,F.Ivory,false,20);mesh.Ellipsoid(p+Vector3.up*.48f,new Vector3(.13f,.18f,.13f),color,rings:7,sides:12);
        }
        void LifeRing(Vector3 p,Quaternion q)
        {
            for(int section=0;section<8;section++)
            {
                var path=new List<Vector3>();for(int i=0;i<=8;i++){float a=(section+i/8f)*Mathf.PI/4;path.Add(p+q*new Vector3(Mathf.Cos(a)*.48f,Mathf.Sin(a)*.48f,0));}
                mesh.Tube(path,.105f,section%2==0?F.Coral:F.Ivory,10);
            }
        }
        void DistantIslands()
        {
            for(int i=0;i<7;i++)
            {
                float a=Mathf.Lerp(-76,86,i/6f)*Mathf.Deg2Rad;float distance=145+(i%3)*37;var p=new Vector3(Mathf.Sin(a)*distance,-1.4f,Mathf.Cos(a)*distance+22);
                mesh.Ellipsoid(p,new Vector3(11,5.3f,8),F.Rock,rings:8,sides:16);
                for(int cluster=0;cluster<5;cluster++)
                {
                    float r=cluster*1.7f;var center=p+new Vector3(Mathf.Cos(r)*6,cluster%2*1.3f,Mathf.Sin(r)*4);
                    Rock(center,new Vector3(4.5f+cluster%2,4+cluster%3*1.4f,3.8f),i*11+cluster);
                }
                if(i%2==0)Palm(p+Vector3.up*4.9f,4.5f,.4f,i+30);
                if(i==5)
                {
                    mesh.Disk(p+Vector3.up*4.9f,.85f,6,F.Ivory,false,16);mesh.Disk(p+Vector3.up*10.6f,1.08f,.22f,F.Wood,false,16);mesh.Disk(p+Vector3.up*10.8f,.75f,.9f,F.Teal,false,16);mesh.Disk(p+Vector3.up*11.7f,1.05f,.18f,F.Coral,false,16);
                }
            }
        }
    }
}
