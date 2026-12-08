using System;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    public sealed class CreaturePose : MonoBehaviour
    {
        static Material paint;
        CreatureMotionAsset asset;
        DeadlyJenga.CandyAudio.CreatureSoundRig audioRig;
        float contactTime,surfaceTime,voiceTime;
        void OnDisable()=>audioRig?.ResetPose();
        MeshRenderer surface;
        MaterialPropertyBlock properties;
        CreatureMotionAsset.Clip clip;
        public CreatureMotionAsset.Clip Current => clip;
        Vector3 localCentre;
        // Where the middle of the posed body is right now, in world space (the pose itself is drawn on the GPU).
        public Vector3 BodyCentre => transform.TransformPoint(localCentre);
        public static CreaturePose Create(string species, Transform parent, float length)
        {
            var model=Resources.Load<CreatureMotionAsset>("CreatureMotion/"+species);
            if(!model || !model.mesh || model.clips.Length==0) return null;
            if(!paint) paint=new Material(Resources.Load<Shader>("CreatureMotion/CreaturePose")){name="Authored creature poses"};
            var go=new GameObject(species,typeof(MeshFilter),typeof(MeshRenderer),typeof(CreaturePose));
            go.transform.SetParent(parent,false);
            go.transform.localScale=Vector3.one*length;
            go.GetComponent<MeshFilter>().sharedMesh=model.mesh;
            var view=go.GetComponent<CreaturePose>();
            view.asset=model;
            view.surface=go.GetComponent<MeshRenderer>();view.surface.sharedMaterial=paint;
            view.properties=new MaterialPropertyBlock();
            view.properties.SetVector("_PoseLow",model.low);view.properties.SetVector("_PoseSpan",model.span);
            view.Sample(model.clips[0].name,0);
            view.audioRig=DeadlyJenga.CandyAudio.CreatureSoundRig.Create(species,go.transform);
            return view;
        }
        // A silent creature still moves; it just never plays its own calls.
        public bool Voiced => audioRig != null;
        public void Silence() => audioRig = null;
        public void WaterSound(DeadlyJenga.CandyAudio.CreatureSoundRig.WaterSound action,Vector3 at)
            =>audioRig?.Water(action,at);
        public float CueTime(string cue,float fallback)
        {
            foreach(var e in clip.events)if(e.name==cue)return e.time;
            return fallback;
        }
        public float CueTime(string motion,string cue,float fallback)
        {
            var action=Array.Find(asset.clips,c=>c.name==motion);
            if(action!=null)foreach(var e in action.events)if(e.name==cue)return e.time;
            return fallback;
        }
        internal bool HasClip(string motion) => Array.Exists(asset.clips, action => action.name == motion);

        public void SampleIndex(int index,float phase)
        {
            if((uint)index < (uint)asset.clips.Length)Sample(asset.clips[index].name,phase);
        }
        public void Sample(string motion,float phase)
        {
            if(clip==null || clip.name!=motion)
            {
                clip=Array.Find(asset.clips,c=>c.name==motion);
                if(clip==null) throw new ArgumentException(asset.name+" lacks motion "+motion);
                contactTime=CueTime("Block contact",CueTime("Strike / skim",2));
                surfaceTime=CueTime("Surface crossing",2);
                voiceTime=CueTime("Voice cue",2);
                properties.SetTexture("_PoseTex",clip.poses);
            }
            float frame=Mathf.Clamp01(phase)*(clip.count-1);
            int lower=Mathf.FloorToInt(frame), rows=clip.poses.height/clip.count;
            var c=clip.centres;
            localCentre=c!=null && c.Length==clip.count
                ? Vector3.Lerp(c[lower],c[Mathf.Min(clip.count-1,lower+1)],frame-lower)
                : asset.low+asset.span*.5f;
            properties.SetVector("_Frames",new Vector4(lower*rows,Mathf.Min(clip.count-1,lower+1)*rows,frame-lower,1f/clip.poses.height));
            surface.SetPropertyBlock(properties);
            audioRig?.Sample(motion,phase,contactTime,surfaceTime,voiceTime,clip.duration);
        }
    }
}
