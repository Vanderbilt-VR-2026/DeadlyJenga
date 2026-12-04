using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    public sealed class MapBossView : MonoBehaviour
    {
        readonly Dictionary<string,CreaturePose> visible=new();
        static readonly string[] Species={"Surtr","Rimeback","Crumbquake","Khetri","Calico"};
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install(){GameEvents.SessionStarted-=Attach;GameEvents.SessionStarted+=Attach;}
        static void Attach(GameObject session){if(!session.GetComponent<MapBossView>())session.AddComponent<MapBossView>();}
        readonly DisasterFrame[] samples=new DisasterFrame[Species.Length];
        void LateUpdate()
        {
            System.Array.Clear(samples,0,samples.Length);
            foreach(var source in DisasterStates.Active)
            {
                var sample=source.Capture();
                if(sample==null)continue;
                int slot=System.Array.IndexOf(Species,sample.kind);
                if(slot>=0)samples[slot]=sample;
            }
            for(int i=0;i<Species.Length;i++)
            {
                var species=Species[i];
                var frame=samples[i];
                visible.TryGetValue(species,out var actor);
                if(frame?.points==null || frame.points.Length==0 || frame.values?.Length!=3 || frame.warning>0)
                {
                    if(actor)actor.gameObject.SetActive(false);
                    continue;
                }
                var point=frame.points[0];
                if(!actor)
                {
                    actor=CreaturePose.Create(species,transform,point.size);
                    if(!actor)continue;
                    visible[species]=actor;
                }
                bool entering=!actor.gameObject.activeSelf;
                actor.gameObject.SetActive(true);
                var rot=Quaternion.LookRotation(point.velocity);
                bool remote=frame.sampledAt>0;
                actor.transform.SetPositionAndRotation(remote && !entering?Vector3.Lerp(actor.transform.position,point.position,1-Mathf.Exp(-18*Time.deltaTime)):point.position,rot);
                float age=remote?Mathf.Clamp(Time.time-frame.sampledAt,0,.21f):0;
                actor.SampleIndex((int)frame.values[0],frame.values[1]+age/Mathf.Max(.01f,frame.values[2]));
            }
        }
    }
}
