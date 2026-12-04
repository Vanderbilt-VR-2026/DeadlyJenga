using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt
{
    // Detached scenic groups beyond the map. One render mesh shares the desert haze across them.
    internal sealed class JunctionSkyline : MonoBehaviour
    {
        // Q73: the groups sit twice as far out as first authored (about 240-370 m), between the
        // sand disc and dune ridges and the painted horizon strips at 400 m and beyond.
        public const float Push = 2f, Grow = 1.45f;
        Mesh mesh;
        Material material;

        internal static void Place(Transform parent, Shader shader)
        {
            if (!shader) return;
            var scenery = new GameObject("Canyon outcrops and desert pyramids");
            scenery.transform.SetParent(parent, false);
            scenery.AddComponent<JunctionSkyline>().Build(shader);
        }

        void Build(Shader shader)
        {
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            var colors = new List<Color>();
            var sunlight = new Vector3(-.48f,.46f,.75f).normalized;
            void Face(Vector3 a, Vector3 b, Vector3 c, Color shadow, Color warm)
            {
                Vector3 normal = Vector3.Cross(b-a,c-a).normalized;
                Color tint = Color.Lerp(shadow,warm,Mathf.Clamp01(.25f+.78f*Vector3.Dot(normal,sunlight)));
                int n = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                colors.Add(tint); colors.Add(tint); colors.Add(tint);
                indices.Add(n); indices.Add(n+1); indices.Add(n+2);
            }
            void Mesa(float x, float z, float width, float depth, float height, float seed)
            {
                x*=Push; z*=Push; width*=Grow; depth*=Grow; height*=Grow;
                const int sides = 23;
                float[] levels = {0,.29f,.41f,.48f,.53f,.86f,.91f,.97f,1};
                float[] radii = {1.24f,.87f,.77f,.76f,.62f,.60f,.54f,.55f,.52f};
                var rings = new Vector3[levels.Length,sides];
                Color shade = new(.53f,.29f,.38f), copper = new(.90f,.57f,.38f);
                for (int j=0;j<levels.Length;j++)
                {
                    for (int i=0;i<sides;i++)
                    {
                        float a = i * (2*Mathf.PI/sides);
                        float ledge = .87f+.22f*Mathf.PerlinNoise(seed+Mathf.Cos(a)*2,Mathf.Sin(a)*2+3)
                            + .075f*Mathf.Sin(5*a+seed);
                        float px = Mathf.Sign(Mathf.Cos(a))*Mathf.Pow(Mathf.Abs(Mathf.Cos(a)),.73f);
                        float pz = Mathf.Sign(Mathf.Sin(a))*Mathf.Pow(Mathf.Abs(Mathf.Sin(a)),.73f);
                        float relief = .022f*Mathf.Sin(3*a+seed)+.013f*Mathf.Sin(8*a+.6f);
                        rings[j,i]=new Vector3(x+width*px*ledge*radii[j], -2+height*levels[j]*(1+relief), z+depth*pz*ledge*radii[j]);
                    }
                    if(j==0) continue;
                    float layer = j==4 || j==7 ? 1.09f : 1f;
                    for(int i=0;i<sides;i++)
                    {
                        int k=(i+1)%sides;
                        Face(rings[j-1,i],rings[j,i],rings[j-1,k],shade*layer,copper*layer);
                        Face(rings[j-1,k],rings[j,i],rings[j,k],shade*layer,copper*layer);
                    }
                }
                int last=levels.Length-1;
                for(int i=0;i<sides;i++)
                    Face(new Vector3(x,-2+height,z),rings[last,(i+1)%sides],rings[last,i],shade,copper);
            }
            void Pyramid(float x, float z, float halfBase, float height, float yaw)
            {
                x*=Push; z*=Push; halfBase*=Grow; height*=Grow;
                Color shade = new(.64f,.40f,.43f), limestone = new(.99f,.76f,.49f);
                const int courses = 15;
                Vector3 Corner(int i, float y, float radius)
                {
                    float a=(yaw + 45 + 90*i)*Mathf.Deg2Rad;
                    return new Vector3(x+radius*1.4142f*Mathf.Cos(a),y-2,z+radius*1.4142f*Mathf.Sin(a));
                }
                for(int j=0;j<courses;j++)
                {
                    float t=(float)j/courses, next=(float)(j+1)/courses;
                    float lower=halfBase*(1-t), upper=halfBase*(1-next);
                    for(int i=0;i<4;i++)
                    {
                        var a=Corner(i,height*t,lower); var b=Corner(i+1,height*t,lower);
                        var c=Corner(i,height*next,upper+.13f); var d=Corner(i+1,height*next,upper+.13f);
                        float weather=.97f+.03f*Mathf.Cos(j*2.3f);
                        Face(a,c,b,shade*weather,limestone*weather); Face(b,c,d,shade*weather,limestone*weather);
                        var e=Corner(i,height*next,upper); var f=Corner(i+1,height*next,upper);
                        Face(c,e,d,shade,limestone); Face(d,e,f,shade,limestone);
                    }
                }
            }

            // A western canyon mouth, an isolated spire, and a second broken mesa to the east.
            Mesa(-88,123,25,14,25,2); Mesa(-64,130,8,8,15,8); Mesa(-109,110,7,8,21,4);
            Mesa(-119,90,4,6,11,6); Mesa(139,20,22,13,19,9); Mesa(134,42,8,6,13,3);
            Mesa(-108,-96,18,11,19,7); Mesa(-121,-83,6,6,16,2);
            Pyramid(22,146,15,24,15); Pyramid(43,151,8,13,-13);
            Pyramid(-76,-123,13,21,32); Pyramid(-56,-130,6.5f,10,-18);

            mesh = new Mesh { name = "Egyptian Cowboy middle-distance silhouettes" };
            mesh.SetVertices(vertices); mesh.SetColors(colors); mesh.SetTriangles(indices,0);
            material = new Material(shader);
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
        }

        void OnDestroy()
        {
            if(mesh) Destroy(mesh);
            if(material) Destroy(material);
        }
    }
}
