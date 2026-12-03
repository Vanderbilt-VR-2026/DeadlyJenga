using System;
using System.Collections;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class MarinaBlenderArtCapture
    {
        static IEnumerator ReviewLessons(MayhemMarina marina)
        {
            foreach(var name in new[] {"Dismount","WeaponCarousel","BatSwing"})
                Check(Resources.Load<Texture2D>("MarinaControlArt/"+name),name+" imported for the tutorial");
            var animals=marina.GetComponentsInChildren<IWildlifeActor>().Select(a=>((Component)a).transform).ToArray();
            var starts=animals.Select(a=>a.position).ToArray();
            var reach=new float[animals.Length];
            Check(animals.Length==12 && animals.All(a=>Mathf.Abs(a.Find("Visual").localScale.x-.91f)<.001f),"Twelve original beach animals at 140% of their previous dimensions");
            Check(marina.transform.Find("Marina panda clearing/Dumpling"),"Panda clearing occupied");
            bool deckClear=true;
            float end=Time.time+30;
            while(Time.time<end)
            {
                for(int i=0;i<animals.Length;i++)
                {
                    var local=marina.transform.InverseTransformPoint(animals[i].position);
                    reach[i]=Mathf.Max(reach[i],Vector3.Distance(animals[i].position,starts[i]));
                    if(Mathf.Abs(local.x)<7.9f && local.z<11.9f) deckClear=false;
                }
                yield return new WaitForSeconds(.25f);
            }
            for(int i=0;i<animals.Length;i++) Log(animals[i].name+" roaming displacement "+reach[i].ToString("F2")+" m");
            Check(deckClear && reach.All(r=>r>.8f),"Each species moved on the beach and stayed outside the lobby");
            var m=marina.transform;
            Capture(m.TransformPoint(new Vector3(0,3.5f,3.6f)),m.TransformPoint(MayhemMarina.PlayScreen),64,"terminal-clearance.png",1280,800);
            Capture(m.TransformPoint(new Vector3(-7.8f,4.4f,5.6f)),m.TransformPoint(new Vector3(-15.8f,4.5f,8)),65,"course-clearance.png",1280,800);
        }
        static IEnumerator BakeWeaponLessons()
        {
            var kinds = new[] { EquipmentKind.BarbedBat, EquipmentKind.CompactSidearm, EquipmentKind.GrenadeLauncher,
                EquipmentKind.SawStaff, EquipmentKind.Blaster, EquipmentKind.RocketLauncher, EquipmentKind.MurderSword,
                EquipmentKind.NeedleDrill, EquipmentKind.ChainGun, EquipmentKind.BoxingGlove };
            var prefab = Services.Session.Player.gameObject.GetComponent<CandyPlayerAvatar>().visualPrefab;
            var root = new GameObject("Tutorial preview studio");
            var feet = new Vector3(2400,2400,2400);
            root.transform.position=feet;
            var rig=Object.Instantiate(prefab,root.transform);
            rig.SetColor(5);
            var host=new GameObject("Tutorial held model").transform;
            host.SetParent(root.transform,false);
            var view=new CandyWeaponVisual(host,rig.style.material);
            var cam=new GameObject("Tutorial portrait camera").AddComponent<Camera>();
            cam.transform.SetParent(root.transform,false);
            cam.enabled=false; cam.orthographic=true; cam.orthographicSize=1.22f;
            cam.nearClipPlane=.03f; cam.farClipPlane=10; cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=Color.clear; cam.stereoTargetEye=StereoTargetEyeMask.None;
            const int width=192, height=128, frames=12;
            var rt=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32);
            cam.targetTexture=rt; rt.Create();
            var previous=RenderTexture.active;
            try
            {
                for(int mode=0;mode<2;mode++)
                {
                    bool strike=mode==1;
                    int rows=strike?1:kinds.Length;
                    var atlas=new Texture2D(width*frames,height*rows,TextureFormat.RGBA32,false);
                    try
                    {
                        rig.gameObject.SetActive(!strike);
                        var focus=feet+new Vector3(.08f,strike?1.27f:1.02f,.2f);
                        cam.transform.position=focus+new Vector3(-2.6f,.7f,2.6f);
                        cam.transform.LookAt(focus);
                        cam.orthographicSize=strike?1.04f:1.22f;
                        for(int row=0;row<rows;row++)
                        for(int col=0;col<frames;col++)
                        {
                            float t=col/(float)frames;
                            float lift=.13f*Mathf.Pow(Mathf.Cos(Mathf.PI*t),8);
                            float swing=strike?Mathf.Sin((t-.2f)*2*Mathf.PI):0;
                            var state=new EquipmentState { kind=kinds[row], drawn=true };
                            var frame=new CandyAvatarFrame { feet=feet, head=feet+Vector3.up*1.6f,headRotation=Quaternion.identity,scale=1 };
                            frame.right=new CandyHandPose { position=feet+new Vector3(.28f-.24f*swing,1.1f+lift+.1f*swing,.39f),rotation=Quaternion.Euler(-13-9*lift,-21-65*swing,-12-38*swing),skeleton=CandyHandSkeleton.Rest(false,1),skeletonTracked=true };
                            frame.left=new CandyHandPose { position=feet+(EquipmentSpecifications.Get(state.kind).backHolster?new Vector3(-.04f,1.13f,.65f):new Vector3(-.32f,.87f,.16f)),rotation=Quaternion.identity,skeleton=CandyHandSkeleton.Rest(true,1),skeletonTracked=true };
                            if(!strike) rig.ApplyFrame(frame);
                            view.Present(state,frame,true);
                            yield return null;
                            cam.Render(); RenderTexture.active=rt;
                            atlas.ReadPixels(new Rect(0,0,width,height),col*width,(rows-row-1)*height,false);
                            RenderTexture.active=previous;
                        }
                        atlas.Apply();
                        File.WriteAllBytes(Path.Combine(Output,strike?"BatSwing.png":"WeaponCarousel.png"),atlas.EncodeToPNG());
                    }
                    finally { Object.Destroy(atlas); }
                }
            }
            finally { RenderTexture.active=previous;cam.targetTexture=null;rt.Release();Object.Destroy(rt);Object.Destroy(root); }
        }
    }
}
