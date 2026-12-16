using UnityEngine;

namespace DeadlyJenga.Presentation
{
    sealed partial class CloudView
    {
        // Front elevations in the same local coordinates as the furnished Blender files.
        static readonly Vector3[] cottages={
            new(-76,-49.5f,66),new(-80,-40.8f,73),new(-82,-31,83),new(-82,-21,90),
            new(-81,-11.5f,94),new(-82,4,100),new(-84,14,96),new(-84,24,84),
            new(-82,34,77),new(-78,44,68),new(-73,54,62)
        };
        static readonly float[] eaves={9.6f,9.15f,10.5f,9.5f,9.58f,8.5f,9.2f,8.85f,9.47f,8.83f};
        static readonly Color32[] icing={
            new(198,77,55,183),new(40,151,154,183),new(214,85,123,183),
            new(104,75,145,183),new(192,108,46,183),new(50,134,95,183),
            new(162,54,78,183),new(45,104,144,183),new(168,87,53,183),
            new(168,85,142,183),new(33,143,139,183)
        };

        readonly System.Collections.Generic.List<Transform> walkers=new();
        readonly Vector3[] nearby=new Vector3[8];
        readonly Vector4[] walkerData=new Vector4[6];

        void TrackPedestrians()
        {
            if(!eye||!glaze)return;
            var origin=eye.transform.position;
            for(int k=0;k<nearby.Length;k++)nearby[k]=new Vector3(0,400,0);
            foreach(var walker in walkers)
            {
                var pos=walker.position;
                float distance=(pos-origin).sqrMagnitude;
                if(distance>=nearby[7].y||Mathf.Abs(pos.y-2.75f)>.36f)continue;
                int j=7;
                while(j>0&&nearby[j-1].y>distance)
                {
                    nearby[j]=nearby[j-1];
                    j--;
                }
                nearby[j]=new Vector3(pos.x,distance,pos.z);
            }
            // Two groups of four centers. Fade at the edge of the local budget.
            for(int k=0;k<8;k++)
            {
                int group=k/4*3,lane=k%4;
                walkerData[group][lane]=nearby[k].x;
                walkerData[group+1][lane]=nearby[k].z;
                walkerData[group+2][lane]=Mathf.Clamp01((400-nearby[k].y)/210);
            }
            glaze.SetVectorArray("_Walkers",walkerData);
        }

        void StreetFinish(MeshRenderer renderer)
        {
            if(renderer.name.EndsWith(" Roamer",System.StringComparison.Ordinal))
            {
                walkers.Add(renderer.transform);
                var coat=new MaterialPropertyBlock();
                coat.SetFloat("_Roamer",1);
                renderer.SetPropertyBlock(coat);
                return;
            }
            if(renderer.name.StartsWith("Island ",System.StringComparison.Ordinal))
            {
                int style=renderer.name.Contains(" | Pavers|")?1:renderer.name.Contains(" | Promenade|")?2:0;
                if(style!=0)
                {
                    var paving=new MaterialPropertyBlock();
                    paving.SetFloat("_Street",style);
                    renderer.SetPropertyBlock(paving);
                }
                return;
            }
            const string prefix="Cinnamon scrolls ";
            string label=renderer.name;
            if(!label.StartsWith(prefix,System.StringComparison.Ordinal)||!label.Contains("spun sugar"))return;
            if(!int.TryParse(label.Substring(prefix.Length,2),out int index)||index>=icing.Length||index<0)return;
            var paint=new MaterialPropertyBlock();
            Color shade=icing[index];
            paint.SetVector("_Icing",shade.linear);
            renderer.SetPropertyBlock(paint);
        }

        void DressStreets()
        {
            var shape=new GardenMesh();
            void Place(float x,float z,float yaw)
            {
                var mesh=shape.Finish();
                mesh.name="Piped sugar";
                var trim=Scenery(transform,"Patisserie trim",mesh,glaze);
                trim.transform.SetLocalPositionAndRotation(new Vector3(x,2.62f,z),Quaternion.Euler(0,-yaw,0));
                var detail=new MaterialPropertyBlock();
                detail.SetFloat("_Piped",1);
                trim.SetPropertyBlock(detail);
                rooms.Add(trim);
            }
            for(int j=0;j<shops.Length;j++)
            {
                var s=shops[j];
                shape.Store(s.width,s.depth*.5f,eaves[j],j);
                Place(s.x,s.z,s.yaw);
            }
            for(int j=0;j<cottages.Length;j++)
            {
                var c=cottages[j];
                shape.Cottage(6.9f+.37f*(j%3),j);
                Place(c.x,c.y,c.z);
            }
        }

        sealed partial class GardenMesh
        {
            static readonly Color32 gold=new(255,183,62,218),cream=new(255,241,198,158);

            // Sweep a round icing tip along a planar path.
            void Pipe(Vector3[] path,float radius,Color32 tint)
            {
                const int sides=6;
                for(int j=0;j<path.Length;j++)
                {
                    var tangent=path[Mathf.Min(j+1,path.Length-1)]-path[Mathf.Max(j-1,0)];
                    var lateral=new Vector3(-tangent.y,tangent.x,0).normalized;
                    int start=vertices.Count;
                    for(int k=0;k<sides;k++)
                    {
                        float a=k*Turn/sides;
                        var n=lateral*Mathf.Cos(a)+Vector3.back*Mathf.Sin(a);
                        Vertex(path[j]+n*radius,n,Tint(tint,.88f+.12f*n.y));
                    }
                    if(j==0)continue;
                    for(int k=0;k<sides;k++)
                    {
                        int a=start+k,b=start+(k+1)%sides;
                        Triangle(a-sides,a,b);Triangle(a-sides,b,b-sides);
                    }
                }
            }

            void Rosette(Vector3 center,float size,int petals,Color32 tint)
            {
                for(int j=0;j<petals;j++)
                {
                    float a=Turn*j/petals;
                    var p=center+new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*size*.59f;
                    Bonbon(p,Vector3.one*(size*.405f),tint,8);
                }
                Bonbon(center+Vector3.back*size*.23f,Vector3.one*size*.45f,gold,10);
            }

            public void Cottage(float height,int id)
            {
                var tone=icing[id];
                var hub=new Vector3(0,height+1.14f,-3.598f);
                var lace=new Vector3[65];
                for(int k=0;k<lace.Length;k++)
                {
                    float a=Turn*k/64;
                    lace[k]=hub+new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*(.94f+.073f*Mathf.Cos(8*a));
                }
                Pipe(lace,.058f,tone);
                Rosette(hub+Vector3.back*.104f,.25f,5+id%3,tone);
                for(int side=-1;side<=1;side+=2)
                {
                    var border=new Vector3[41];
                    for(int k=0;k<=40;k++)
                    {
                        float x=k*.093f;
                        border[k]=new Vector3(x*side,height+3.69f-1.024f*x-.164f*Mathf.Sin(k*Turn/10),-4.19f);
                    }
                    Pipe(border,.092f,cream);
                    for(int k=0;k<4;k++)Rosette(border[2+k*10]+Vector3.back*.025f,.185f,5,tone);
                    var scroll=new Vector3[27];
                    for(int j=0;j<27;j++)
                    {
                        float a=j*.304f,r=.57f-j*.019f;
                        scroll[j]=new Vector3(side*(1.59f-r*Mathf.Cos(a)),height+.84f+r*Mathf.Sin(a),-3.55f);
                    }
                    Pipe(scroll,.059f,cream);
                    Bonbon(scroll[26],Vector3.one*.105f,gold,8);
                }
                for(int k=-2;k<=2;k++)
                    Rosette(new Vector3(-1.63f+k*.44f,4.06f,-4.608f),.115f,5,k==0?tone:cream);
            }

            public void Store(float width,float depth,float h,int id)
            {
                float r=width*.095f;
                var tint=icing[(id+2)%icing.Length];
                for(int j=-1;j<=1;j++)
                {
                    float x=j*width*.305f,y=h-width*.105f-.84f;
                    var arch=new Vector3[25];
                    for(int k=0;k<=24;k++)
                    {
                        float a=k*Turn/48;
                        arch[k]=new Vector3(x+(r+.143f)*Mathf.Cos(a),y+(r+.143f)*Mathf.Sin(a),-depth-.114f);
                    }
                    Pipe(arch,.05f,gold);
                    Rosette(arch[12]+Vector3.back*.041f,.186f,6,tint);
                    for(int k=-2;k<=2;k++)
                        Rosette(new Vector3(x+k*r*.39f,6.24f+.055f*Mathf.Cos(k*2),-depth-.699f),
                            .146f,5,k%2==0?tint:cream);
                }
                for(int s=-1;s<=1;s+=2)
                {
                    var finial=new Vector3(s*width*.389f,5,-depth-.464f);
                    Rosette(finial,.211f,6,cream);
                    for(int j=-1;j<=1;j+=2)
                    {
                        var stroke=new Vector3[17];
                        for(int k=0;k<=16;k++)
                        {
                            float t=k/16f;
                            stroke[k]=finial+new Vector3(-s*width*t*.117f,j*(.215f+.077f*Mathf.Sin(t*Turn)),0);
                        }
                        Pipe(stroke,.022f,gold);
                        Bonbon(stroke[16],Vector3.one*.045f,cream,8);
                    }
                    float mid=s*(width*.25f+.44f),span=width*.5f-1.88f;
                    var crest=new Vector3(mid,.514f,-depth-.061f);
                    for(int j=-1;j<=1;j+=2)
                    {
                        var edge=new Vector3[21];
                        for(int k=0;k<=20;k++)
                        {
                            float t=k/20f;
                            edge[k]=crest+new Vector3((t-.5f)*(span-.24f),j*(.237f+.057f*Mathf.Cos(t*Turn*2)),0);
                        }
                        Pipe(edge,.036f,gold);
                    }
                    Rosette(crest,.19f,6,cream);
                    for(int j=-1;j<=1;j+=2)
                        Bonbon(crest+Vector3.right*j*span*.33f,Vector3.one*.071f,gold,8);
                }
            }
        }
    }
}
