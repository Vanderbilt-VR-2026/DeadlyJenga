using System;
using System.Collections;
using System.IO;
using DeadlyJenga.CandyArt.Marina;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Real Lobby.unity Play Mode pictures of the Blender canopy, from the same cameras as the
    // Blender renders (11 under, 12 arrival, 13 aerial), plus the old net canopy for comparison.
    [InitializeOnLoad]
    public static class MarinaBlenderArtCapture
    {
        const string Key="MarinaBlenderArtCapture";
        static string Output=>Path.GetFullPath("Logs/MarinaBlenderArt");
        static bool failed;

        static MarinaBlenderArtCapture(){EditorApplication.playModeStateChanged+=State;}

        [MenuItem("Tools/Deadly Jenga/Lobby/Capture Marina Blender art")]
        public static void Run()
        {
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output,"report.txt"),"Marina studio shop, local plants, canopy and wardrobe, real Lobby.unity Play Mode, desktop only. No headset or network claim.\n");
            SessionState.SetInt(Key+"Legacy",PlayerPrefs.GetInt(IslandLobby.LegacyLobbyPreference,-1));
            PlayerPrefs.DeleteKey(IslandLobby.LegacyLobbyPreference);
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Lobby.unity"));
            EditorApplication.EnterPlaymode();
        }

        static void State(PlayModeStateChange state)
        {
            if(!SessionState.GetBool(Key,false))return;
            if(state==PlayModeStateChange.EnteredPlayMode)
            {
                failed=false;Application.logMessageReceived+=OnLog;
                var go=new GameObject("Marina Blender art capture");Object.DontDestroyOnLoad(go);
                go.AddComponent<MayhemMarinaChecksDriver>().StartCoroutine(Guard());
            }
            if(state==PlayModeStateChange.EnteredEditMode)
            {
                Application.logMessageReceived-=OnLog;SessionState.SetBool(Key,false);
                int prior=SessionState.GetInt(Key+"Legacy",-1);
                if(prior<0)PlayerPrefs.DeleteKey(IslandLobby.LegacyLobbyPreference);else PlayerPrefs.SetInt(IslandLobby.LegacyLobbyPreference,prior);
                int exitCode=failed?2:0;
                Log("COMPLETE "+(failed?"FAIL":"PASS"));
                if(SessionState.GetString("DJWarm.id","")!=""){Directory.CreateDirectory("Logs/Warm");File.WriteAllText("Logs/Warm/exit.txt",exitCode.ToString());}
                else if(Application.isBatchMode)EditorApplication.Exit(exitCode);
            }
        }
        static void OnLog(string message,string stack,LogType kind)
        {
            if(message.StartsWith("[Marina]"))Log(message);
            if(kind is LogType.Error or LogType.Exception or LogType.Assert){failed=true;Log("ERROR "+message+"\n"+stack);}
        }
        static void Log(string message)=>File.AppendAllText(Path.Combine(Output,"report.txt"),message+"\n");
        static void Check(bool pass,string what){Log((pass?"PASS ":"FAIL ")+what);if(!pass)failed=true;}

        static IEnumerator Guard()
        {
            var run=Shots();
            while(true)
            {
                bool next;
                try{next=run.MoveNext();}
                catch(Exception e){failed=true;Log("FAIL "+e);break;}
                if(!next)break;
                yield return run.Current;
            }
            EditorApplication.ExitPlaymode();
        }
        static IEnumerator Wait(float seconds){float end=Time.realtimeSinceStartup+seconds;while(Time.realtimeSinceStartup<end)yield return null;}

        static IEnumerator Shots()
        {
            Application.runInBackground=true;AudioListener.volume=0;
            float deadline=Time.realtimeSinceStartup+60;IslandLobby lobby;
            while(!(lobby=Object.FindFirstObjectByType<IslandLobby>())&&Time.realtimeSinceStartup<deadline)yield return null;
            if(!lobby)throw new InvalidOperationException("Lobby did not load");
            yield return Wait(4);
            var marina=lobby.GetComponent<MayhemMarina>();
            Check(marina&&marina.Built,"Marina built");
            Check(marina&&marina.BlenderArt,"Blender art root present");
            if(!marina||!marina.BlenderArt)yield break;
            lobby.SetMenu(false);
            if(Services.Session?.SurvivorBots!=null){Services.Session.SurvivorBots.AutoFill=false;Services.Session.SurvivorBots.Running=false;Services.Session.SurvivorBots.Clear();}
            var motor=lobby.Survivor();
            if(motor){motor.InputSuspended=true;foreach(var r in motor.GetComponentsInChildren<Renderer>(true))r.enabled=false;}
            Transform net=null;
            foreach(Transform child in marina.transform.Find("Visual Â· Mayhem Marina"))if(child.name.EndsWith("NetCloth"))net=child;
            Check(net&&!net.gameObject.activeSelf,"Old net canopy hidden");
            yield return Wait(2);
            var m=marina.transform;
            // Blender cameras converted to Unity (x,y,z)=(-x,z,-y); field of view is vertical at 16:9.
            void All(string tag)
            {
                Capture(m.TransformPoint(new Vector3(-3,1.7f,-8)),m.TransformPoint(new Vector3(1,6.5f,6)),64.6f,tag+"-under-the-canopy.png");
                Capture(m.TransformPoint(new Vector3(-2,3.4f,-15)),m.TransformPoint(new Vector3(1,4.5f,4)),49.4f,tag+"-arrival.png");
                Capture(m.TransformPoint(new Vector3(-22,20,-22)),m.TransformPoint(new Vector3(0,6,4)),39.7f,tag+"-aerial.png");
            }
            All("unity");
            marina.BlenderArt.gameObject.SetActive(false);
            if(net) net.gameObject.SetActive(true);
            All("old");
            marina.BlenderArt.gameObject.SetActive(true);
            if(net) net.gameObject.SetActive(false);
            var visual = m.Find("Visual · Mayhem Marina");
            var shop = visual.Find("Seaside Souvenirs (studio)");
            Check(shop && shop.childCount > 0, "Furnished studio shop loaded in normal Lobby");
            if (!shop) yield break;
            var floorRenderer = shop.Find("SS Floor planks")?.GetComponent<Renderer>();
            Check(floorRenderer && floorRenderer.sharedMaterial.GetTexture("_BaseMap")
                && floorRenderer.sharedMaterial.GetTexture("_MetallicGlossMap"), "Baked oak and finish maps are bound");
            Check(shop.Find("SS Carrara marble") && shop.Find("SS Wallpaper stripes"), "Marble and damask meshes present");
            var leaves = System.Array.Find(visual.GetComponentsInChildren<Renderer>(),
                r => r.sharedMaterial && r.sharedMaterial.name == "LB Leaf");
            Check(leaves && leaves.sharedMaterial.GetTexture("_BaseMap"), "Local plants use baked Blender foliage");
            var track = visual.GetComponentInChildren<MarinaPodTrack>();
            Check(track && track.transform.childCount == 14, "All fourteen live suit pods present");
            if (track && track.transform.childCount > 0)
            {
                var pod = track.transform.GetChild(0);
                var previous = pod.localPosition;
                yield return Wait(.6f);
                Check(Vector3.Distance(previous,pod.localPosition) > .01f, "Suit vault advances during Play Mode");
            }
            var collision = lobby.transform.Find("Island floor (sand shape)").GetComponent<MeshCollider>();
            bool Hit(Vector3 at, Vector3 dir, float distance) => collision.Raycast(
                new Ray(m.TransformPoint(at),m.TransformDirection(dir)),out _,distance);
            Check(!Hit(new Vector3(6.8f,3f,4.1f),Vector3.right,2.8f), "Shop doorway open through the former glass line");
            Check(Hit(new Vector3(8.7f,2.5f,4.1f),Vector3.down,1), "Shop entrance has walkable floor");
            Check(Hit(new Vector3(14f,2.45f,4.1f),Vector3.right,2), "Checkout counter aligns with collision");
            Capture(m.TransformPoint(new Vector3(2.35f,3.51f,6.1f)),m.TransformPoint(new Vector3(7.95f,4.16f,3.8f)),54,"studio-storefront.png");
            Capture(m.TransformPoint(new Vector3(8.35f,3.46f,4.1f)),m.TransformPoint(new Vector3(15.35f,3.11f,4.1f)),65,"studio-interior.png");
            Capture(m.TransformPoint(new Vector3(-15,3.1f,14)),m.TransformPoint(new Vector3(-17.5f,5,20.5f)),60,"studio-palms.png");
            var view = lobby.View();
            lobby.Player.Place(view.WardrobePosition,m.rotation * MayhemMarina.StyleScreenFacing);
            view.SetWardrobeOpen(true);
            yield return null;
            Check(view.WardrobeOpen, "Wardrobe opens at its existing interaction point");
            view.SetWardrobeOpen(false);
            yield return null;
            Check(!view.WardrobeOpen, "Wardrobe closes and returns to lobby");

        }

        static void Capture(Vector3 eye,Vector3 target,float fov,string filename)
        {
            const int w=3840,h=2160;
            var go=new GameObject("Marina review camera");var camera=go.AddComponent<Camera>();
            camera.enabled=false;camera.clearFlags=CameraClearFlags.Skybox;camera.fieldOfView=fov;
            camera.nearClipPlane=.08f;camera.farClipPlane=900;camera.allowHDR=true;
            camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            var urp=camera.GetUniversalAdditionalCameraData();urp.renderPostProcessing=true;urp.requiresDepthTexture=true;urp.allowXRRendering=false;
            var rt=new RenderTexture(w,h,24);camera.targetTexture=rt;var old=RenderTexture.active;
            try
            {
                camera.Render();RenderTexture.active=rt;
                var image=new Texture2D(w,h,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,w,h),0,0);image.Apply();
                File.WriteAllBytes(Path.Combine(Output,filename),image.EncodeToPNG());Object.Destroy(image);
                Log($"CAPTURE {filename}; eye={eye}; target={target}; FOV={fov}");
            }
            finally{RenderTexture.active=old;rt.Release();Object.Destroy(rt);Object.Destroy(go);}
        }
    }
}
