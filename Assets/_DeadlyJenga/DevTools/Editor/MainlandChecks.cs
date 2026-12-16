using System;
using System.IO;
using System.Linq;
using System.Collections;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using DeadlyJenga.CastlePrototype;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object=UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class MainlandChecks
    {
        const string Key="MainlandCheck";
        static string Report=>ProjectPath.Report("Mainland.txt");
        static MainlandChecks()
        {
            EditorApplication.playModeStateChanged+=state=>
            {
                if(!SessionState.GetBool(Key,false))return;
                if(state==PlayModeStateChange.EnteredPlayMode)
                {
                    var driver=new GameObject(Key).AddComponent<MayhemMarinaChecksDriver>();
                    Object.DontDestroyOnLoad(driver.gameObject);
                    driver.StartCoroutine(Check());
                }
                if(state!=PlayModeStateChange.EnteredEditMode)return;
                SessionState.SetBool(Key,false);
                int code=SessionState.GetInt(Key+"Exit",2);
                if(SessionState.GetString("DJWarm.id","")!="")File.WriteAllText("Logs/Warm/exit.txt",code.ToString());
                else EditorApplication.Exit(code);
            };
        }
        public static void RunBatch()
        {
            if(!Application.isBatchMode)throw new InvalidOperationException("Batch only");
            EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));
            File.WriteAllText(Report,"Home / Candy Mainland\n");
            SessionState.SetInt(Key+"Exit",2);
            SessionState.SetBool(Key,true);
            EditorApplication.EnterPlaymode();
        }
        static void Log(string text)
        {
            Debug.Log(text);
            File.AppendAllText(Report,text+"\n");
        }
        static IEnumerator Check()
        {
            using var steps=Visit();
            while(true)
            {
                try
                {
                    if(!steps.MoveNext())break;
                }
                catch(Exception e){Log(e.ToString());break;}
                yield return steps.Current;
            }
            EditorApplication.ExitPlaymode();
        }
        static void InspectBuilding(Transform building, int number, float front)
        {
            var cam=new GameObject("Mainland review").AddComponent<Camera>();
            cam.enabled=false;
            Object.FindFirstObjectByType<MainlandView>().ConfigureCamera(cam);
            cam.farClipPlane=800;
            var target=new RenderTexture(960,720,24){antiAliasing=4};
            cam.targetTexture=target;
            var pixel=new Texture2D(960,720,TextureFormat.RGB24,false);
            var old=RenderTexture.active;
            void Shot(string label,Vector3 at,Vector3 aim,float fov)
            {
                cam.fieldOfView=fov;
                cam.transform.SetPositionAndRotation(building.TransformPoint(at),Quaternion.LookRotation(building.TransformDirection(aim-at)));
                cam.Render();
                RenderTexture.active=target;
                pixel.ReadPixels(new Rect(0,0,960,720),0,0);
                File.WriteAllBytes(ProjectPath.Report($"Mainland-{number}-{label}.png"),pixel.EncodeToPNG());
            }
            try
            {
                if(number==3)
                {
                    float side=building.position.x*building.right.x>0?-1:1;
                    Shot("boulevard",new Vector3(0,2.6f,front-6),new Vector3(side*40,4,front+6),66);
                    Shot("outward",new Vector3(0,2.6f,front-6),new Vector3(-side*40,4,front+6),66);
                }
                Shot("street",new Vector3(5,2.4f,front-9),new Vector3(0,number==3?8:4,-7),number==3?86:71);
                Shot("inside",new Vector3(.6f,1.6f,front+6.7f),new Vector3(-2,1.55f,2),73);
            }
            finally
            {
                RenderTexture.active=old;
                cam.targetTexture=null;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(pixel);
                Object.Destroy(cam.gameObject);
            }
        }
        static Button Entry()=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
            .FirstOrDefault(b=>b.GetComponentInChildren<Text>()?.text=="CANDY MAINLAND");
        static System.Collections.Generic.IEnumerator<object> Visit()
        {
            for(int i=0;i<45;i++)yield return null;
            var button=Entry();
            if(!button)throw new Exception("Missing Home entry");
            Log("Button present. Interactable "+button.interactable);
            var pipeline=QualitySettings.renderPipeline;
            button.onClick.Invoke();
            float start=Time.realtimeSinceStartup;
            while(Services.Session?.Player==null&&Time.realtimeSinceStartup-start<125)yield return null;

            var city=Object.FindFirstObjectByType<MainlandVisit>();
            var view=Object.FindFirstObjectByType<MainlandView>();
            if(!city||city.Player==null||!view||!view.Ready||city.Count!=126||view.ProxyCount!=city.Count)
                throw new Exception("Incomplete district");
            Log($"Loaded {city.Count} plots in {Time.realtimeSinceStartup-start:F2}s, seed {city.Seed}");
            var sizes=Enumerable.Range(0,city.Count).Select(city.Footprint).ToArray();
            for(int seed=0;seed<32;seed++)
            {
                var lots=MainlandPlots.Streets(sizes,seed);
                if(!MainlandPlots.Fit(sizes,lots,seed,out var ids)||ids.Distinct().Count()!=city.Count||
                    !MainlandPlots.Fit(sizes,lots,seed,out var again)||!ids.SequenceEqual(again))throw new Exception("Seed "+seed);
                for(int i=0;i<ids.Length;i++)
                {
                    var pad=lots[ids[i]].pad;
                    if(pad.width<sizes[i].width || pad.height<sizes[i].height)throw new Exception("Lot too small");
                }
            }
            var test=new[]{new Rect(0,0,1,1),new Rect(0,0,4,4)};
            var pads=new[]{new MainlandPlots.Plot{pad=test[1]},new MainlandPlots.Plot{pad=new Rect(6,0,1,1)}};
            if(!MainlandPlots.Fit(test,pads,1,out var result)||result[1]!=0)throw new Exception("Size match");
            pads[0].blocked=true;
            if(MainlandPlots.Fit(test,pads,1,out _))throw new Exception("Blocked pad");
            pads[0].blocked=false;pads[1].pad=test[0];
            if(MainlandPlots.Fit(test,pads,1,out _))throw new Exception("Overlap");
            Log("32 repeatable layouts, constrained match and invalid pads passed");
            var motor=city.Player.gameObject.GetComponent<CastleSurvivor>();
            var layer=1<<Layers.Surface;
            for(int i=0;i<city.Count;i++)
            {
                var t=city.Building(i);
                if(Physics.CheckCapsule(t.TransformPoint(0,.42f,sizes[i].yMin-2),t.TransformPoint(0,.42f,-4),.29f,layer))
                    throw new Exception("Blocked entrance "+t.name);
            }
            Log("126 ground entrance sweeps clear");
            var times=new System.Collections.Generic.List<float>();
            foreach(int id in new[]{0,2,27,75,125,8,41,54,89,109})
            {
                var t=city.Building(id);
                float front=sizes[id].yMin;
                motor.Teleport(t.TransformPoint(0,.12f,front-6),t.rotation);
                float at=Time.realtimeSinceStartup;
                for(int j=0;j<600&&!view.Detailed(id);j++)yield return null;
                if(!view.Detailed(id))throw new Exception("Streaming "+id);
                Log($"Cold arrival {id+1} in {Time.realtimeSinceStartup-at:F3}s");
                InspectBuilding(t,id+1,front);
                for(int settle=0;settle<6;settle++)yield return null;
                for(int j=0;j<120;j++)
                {
                    motor.Teleport(t.TransformPoint(0,.04f,Mathf.Lerp(front-6,-4,j/119f)),t.rotation);
                    yield return null;
                    if(!view.Detailed(id))throw new Exception("Lost interior");
                    times.Add(Time.unscaledDeltaTime*1000);
                }
                for(int j=0;j<24;j++)yield return null;
                if(!motor.Grounded||motor.transform.position.y<-.1f)throw new Exception("Floor "+id);
            }
            times.Sort();
            Log($"Scripted approach frames {times.Count} p50 {times[times.Count/2]:F2} p95 {times[times.Count*95/100]:F2} max {times.Last():F2} ms, peak single mesh upload {view.PeakUploadMs:F2} ms");
            times.Clear();
            const int target=2;
            var building=city.Building(target);
            float approach=sizes[target].yMin-6;
            float sign=building.position.x*building.right.x>0?-1:1;
            motor.Teleport(building.TransformPoint(sign*72,.08f,approach),building.rotation);
            for(int frame=0;frame<100;frame++)yield return null;
            if(view.Detailed(target))throw new Exception("Expected distant shell");
            int gc=GC.CollectionCount(0);
            float readyAt=-1;
            for(int frame=0;frame<=540;frame++)
            {
                float meters=72-frame*(72f/540);
                motor.Teleport(building.TransformPoint(sign*meters,.08f,approach),building.rotation);
                yield return null;
                times.Add(Time.unscaledDeltaTime*1000);
                if(view.Detailed(target)&&readyAt<0)readyAt=meters;
            }
            if(readyAt<1)throw new Exception("Late interior");
            for(int frame=0;frame<360 && building.InverseTransformPoint(motor.transform.position).z< -6;frame++)
            {
                motor.Simulate(Vector2.up,false,1/60f);
                yield return null;
                times.Add(Time.unscaledDeltaTime*1000);
            }
            float inside=building.InverseTransformPoint(motor.transform.position).z;
            int worst=times.IndexOf(times.Max());
            Log($"Worst frame {worst}, street frames 0 to 540, collections {GC.CollectionCount(0)-gc}, peak post-start read {view.PeakReadMs:F2} ms, mesh {view.PeakUploadMs:F2} ms");
            times.Sort();
            Log($"Street and motor walk {times.Count} frames, detail active at {readyAt:F1} m along street, ended at local Z {inside:F1}, p50 {times[times.Count/2]:F2} p95 {times[times.Count*95/100]:F2} max {times.Last():F2} ms");
            if(inside< -8||!view.Detailed(target))throw new Exception("Motor entry");

            city.SetMenu(true);
            for(int i=0;i<60;i++)yield return null;
            if(!Entry()||Services.Session!=null||Services.World!=null)throw new Exception("Return");
            if(QualitySettings.renderPipeline!=pipeline)throw new Exception("Mainland rendering leaked to Home");
            var glaze=Resources.Load<Shader>("Mainland/Glaze");
            if(!glaze || !glaze.isSupported || ShaderUtil.ShaderHasError(glaze))
                throw new Exception("Mainland building shader unavailable or failed compilation.");
            Log("PASS Home / Candy Mainland / Home");
            SessionState.SetInt(Key+"Exit",0);
        }
    }
}
