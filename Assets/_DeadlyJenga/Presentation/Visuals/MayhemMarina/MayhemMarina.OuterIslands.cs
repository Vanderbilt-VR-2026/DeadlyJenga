using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CandyArt.Marina
{
    public sealed partial class MayhemMarina
    {
        void BuildOuterIslands()
        {
            Material Surface(string name, Color color, string artwork)
            {
                var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", .12f);
                if (artwork != null) mat.SetTexture("_BaseMap", Resources.Load<Texture2D>("CandyScenery/" + artwork));
                extraMaterials.Add(mat);
                return mat;
            }

            var finishes = new[] {
                Surface("Salt-washed sand", new Color(.89f,.78f,.59f), null),
                Surface("Painted granite", Color.white, "WaterparkPaintedStone"),
                Surface("Coastal thicket", Color.white, "WaterparkPaintedGrove")
            };
            Island("Longback Ridge", 166, 554, 92, 18, 23, .62f);
            Island("Needle Stack", 274, 554, 22, 19, 56, .28f);
            Island("Split Saddle", 335, 605, 54, 31, 28, .75f);
            Island("Shell Cay", 35, 526, 32, 13, 6, .85f);
            Island("Pelican Keys", 109, 540, 36, 11, 9, .83f);

            void Island(string label, float bearing, float distance, float width, float depth, float height, float taper)
            {
                var vertices = new List<Vector3>();
                var uv = new List<Vector2>();
                var faces = new[] { new List<int>(), new List<int>(), new List<int>() };
                var rng = new System.Random((int)bearing);
                float Random(float a, float b) => Mathf.Lerp(a,b,(float)rng.NextDouble());

                void Mound(Vector3 origin, float w, float d, float h, float crown, bool tree)
                {
                    int sides = tree ? 9 : 27;
                    float phase = Random(0,6);
                    float[] radii = {1, .95f, .84f, crown, crown*.58f, 0};
                    float[] levels = {0, .07f, .13f, .66f, .89f, 1};
                    int start = vertices.Count;
                    for (int row=0; row<levels.Length; row++)
                    {
                        for (int i=0; i<=sides; i++)
                        {
                            float a = (i%sides)*Mathf.PI*2/sides;
                            float r = radii[row]*(1+.12f*Mathf.Sin(3*a+phase)+.09f*Mathf.Cos(5*a-phase));
                            float y = levels[row]*h*(1+.12f*Mathf.Cos(2*a+phase)*r);
                            var v = origin + new Vector3(w*(Mathf.Cos(a)*r+.15f*levels[row]),y,d*Mathf.Sin(a)*r);
                            vertices.Add(v);
                            uv.Add(new Vector2(i/(float)sides*3, levels[row]));
                            if (i==sides || row==levels.Length-1) continue;
                            int k=start+row*(sides+1)+i, up=k+sides+1;
                            var tri=faces[tree || row>=3 ? 2 : row==0 ? 0 : 1];
                            tri.Add(k);tri.Add(up);tri.Add(k+1);
                            if(row<levels.Length-2){tri.Add(k+1);tri.Add(up);tri.Add(up+1);}
                        }
                    }
                }

                Mound(Vector3.down*1.1f,width,depth,height,taper,false);
                for (int i=0; i<7; i++)
                {
                    float a=i*.9f;
                    var ledge=new Vector3(Mathf.Cos(a)*width*.71f,-.75f,Mathf.Sin(a)*depth*.71f);
                    float h=height*Random(.18f,.51f);
                    float w=width*Random(.17f,.32f), d=depth*Random(.24f,.46f);
                    Mound(ledge,w,d,h,.6f,false);
                    Mound(ledge+new Vector3(w*.1f,h*.79f,0),w*.55f,d*.65f,Random(1.5f,3.8f),.65f,true);
                }
                for (int i=0; i<23; i++)
                {
                    float a=Random(0,6.28f),r=Random(.1f,.72f)*taper;
                    var pos=new Vector3((.13f+Mathf.Cos(a)*r)*width,height*(.96f-.32f*r/taper)-1.15f,Mathf.Sin(a)*r*depth);
                    Mound(pos,Random(2,5),Random(2,4),Random(2,5),.7f,true);
                }
                var island=new Mesh { name=label };
                island.SetVertices(vertices); island.SetUVs(0,uv); island.subMeshCount=3;
                for(int j=0;j<3;j++) island.SetTriangles(faces[j],j);
                island.RecalculateNormals(); island.RecalculateBounds(); extraMeshes.Add(island);
                var direction=Quaternion.Euler(0,bearing,0);
                var view=WaterSurface(label,direction*Vector3.forward*distance+Vector3.up*OceanLevel,island,finishes[0]);
                view.transform.localRotation=direction*Quaternion.Euler(0,13,0);
                view.sharedMaterials=finishes; view.receiveShadows=false;
            }
        }
    }
}
