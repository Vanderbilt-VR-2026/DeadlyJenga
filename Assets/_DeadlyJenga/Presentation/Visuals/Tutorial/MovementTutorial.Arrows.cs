using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class MovementTutorial
    {
        Mesh arrowMesh;
        GameObject arrows;
        readonly List<Vector3> ribbon=new List<Vector3>(360);
        readonly List<Color> blush=new List<Color>(360);
        readonly List<int> triangles=new List<int>(1024);
        void HideArrows()
        {
            if(arrows) arrows.SetActive(false);
            nextTrailAt = 0;
        }
        static Vector3 Top(Transform crate) => crate.TransformPoint(Vector3.up*.5f);
        static Vector3 Edge(Transform crate,Vector3 toward)
        {
            var point=crate.InverseTransformPoint(toward); point.y=.5f;
            float radius=Mathf.Max(Mathf.Abs(point.x),Mathf.Abs(point.z),.0001f);
            point.x*=.5f/radius;point.z*=.5f/radius;
            return crate.TransformPoint(point);
        }
        void UpdateArrows(IMovementState motor)
        {
            if(confirmed!=0 || index<0 || index>(int)Motion.Burnout){HideArrows();return;}
            if(!arrows)
            {
                arrows=new GameObject("Local course ribbons",typeof(MeshFilter),typeof(MeshRenderer));
                arrows.transform.SetParent(transform,false);
                arrowMesh=new Mesh { name="Course direction arrows" }; arrowMesh.MarkDynamic();
                arrows.GetComponent<MeshFilter>().sharedMesh=arrowMesh;
                var renderer=arrows.GetComponent<MeshRenderer>();
                renderer.sharedMaterial=pinMaterial;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            }
            if (index == (int)Motion.Walk)
            {
                UpdateFirstTrail(motor);
                return;
            }
            arrows.SetActive(true); ribbon.Clear(); blush.Clear(); triangles.Clear();
            var red=crates[0];var green=crates[1];var purple=crates[2];var up=Vector3.up;
            if(index==(int)Motion.Jump)
            {
                var start=course.position+.06f*up;var end=Top(red)+.06f*up;
                Curve(start,Vector3.Lerp(start,end,.42f)+1.35f*up,end,.36f);
            }
            else if(index==(int)Motion.Vault)
            {
                var lip=Edge(green,red.position)+up*.08f;
                var back=Vector3.ProjectOnPlane(red.position-green.position,up).normalized;
                var start=Edge(red,green.position)+back*.48f+up*.06f;
                Curve(start,start+up*(lip.y-start.y+.25f),lip,.27f);
                Curve(lip,lip-back*.22f+up*.34f,lip-back*.48f,.27f);
            }
            else if(index==(int)Motion.Climb)
            {
                var lip=Edge(purple,green.position);var front=Vector3.ProjectOnPlane(green.position-purple.position,up).normalized;
                var end=lip+front*.085f;var start=end;start.y=Top(green).y+.10f;
                Curve(start,(start+end)*.5f,end,.30f);
            }
            else
            {
                var body=Session.Player.gameObject.GetComponent<CharacterController>();
                var feet=body?body.bounds.center-Vector3.up*body.bounds.extents.y:Session.Player.transform.position;
                var lip=Edge(purple,green.position);var outward=Vector3.ProjectOnPlane(lip-purple.position,up).normalized;
                if(motor.Grounded && purple.InverseTransformPoint(feet).y>=.47f)
                    Curve(lip-outward*.28f+up*.08f,lip+outward*1.35f+up*.9f,lip+outward*.12f-up*1.55f,.28f);
                else
                {
                    float y=gripping?Mathf.Clamp(feet.y+.65f,purple.position.y-purple.lossyScale.y*.47f,Top(purple).y-.4f):Top(purple).y-1.6f;
                    for(int segment=0;segment<5;segment++)
                    {
                        int first=ribbon.Count;
                        for(int n=0;n<=36;n++)
                        {
                            float t=n/36f, a=(segment+.94f*t)*Mathf.PI*2/5;
                            var point=Ring(purple,a);point.y=y;
                            AddRibbon(point,up,t,.16f,first);
                        }
                    }
                }
            }
            arrowMesh.Clear(); arrowMesh.SetVertices(ribbon); arrowMesh.SetColors(blush); arrowMesh.SetTriangles(triangles,0);
        }
        static Vector3 Ring(Transform crate,float angle)
        {
            float x=Mathf.Cos(angle),z=Mathf.Sin(angle);
            float k=.5f/Mathf.Max(Mathf.Abs(x),Mathf.Abs(z));
            return crate.TransformPoint(new Vector3(x*(k+.055f),0,z*(k+.055f)));
        }
        void Curve(Vector3 start,Vector3 bend,Vector3 end,float width)
        {
            int first=ribbon.Count;
            for(int n=0;n<=36;n++)
            {
                float t=n/36f;var a=Vector3.Lerp(start,bend,t);var b=Vector3.Lerp(bend,end,t);
                var pos=Vector3.Lerp(a,b,t);var toward=Session.ActiveCamera.transform.position-pos;
                var side=Vector3.Cross((b-a).normalized,toward.normalized).normalized;
                AddRibbon(pos,side,t,width,first);
            }
        }
        void AddRibbon(Vector3 point,Vector3 side,float t,float width,int first)
        {
            float half=width*(t<.805f?.40f:Mathf.Lerp(.94f,0,(t-.805f)/.195f));
            float pulse=.5f+.5f*Mathf.Cos((t-Time.time*.60f)*Mathf.PI*4);
            var color=new Color(1,.17f+.39f*pulse,.65f+.23f*pulse,.36f+.38f*pulse);
            int i=ribbon.Count;
            ribbon.Add(arrows.transform.InverseTransformPoint(point-side*half));ribbon.Add(arrows.transform.InverseTransformPoint(point+side*half));
            blush.Add(color);blush.Add(color);
            if(i==first)return;
            triangles.Add(i-2);triangles.Add(i);triangles.Add(i-1);
            triangles.Add(i-1);triangles.Add(i);triangles.Add(i+1);
        }
    }
}
