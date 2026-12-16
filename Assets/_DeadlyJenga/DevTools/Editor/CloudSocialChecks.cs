using System;
using System.IO;
using System.Linq;
using System.Collections;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.InputSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object=UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    [InitializeOnLoad]
    public static class CloudSocialChecks
    {
        const string Key="CloudSocialCheck";
        static string Report=>ProjectPath.Report("CloudSocial.txt");
        static CloudSocialChecks()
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
            File.WriteAllText(Report,"Home / Cloud City\n");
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
        sealed class Driver:DeadlyJenga.CastleBots.ICastleSurvivorDriver
        {
            public bool climb,jump;
            public DeadlyJenga.CastleBots.CastleBotCommand ReadCommand(CastleSurvivor motor,float dt)
            {
                var command=new DeadlyJenga.CastleBots.CastleBotCommand{move=Vector3.forward,look=Vector3.forward,jump=jump,climbHeld=climb};
                jump=false;
                return command;
            }
        }
        // A common yaw preserves all horizontal separations throughout the circuit.
        static bool CheckOrbit(Transform[] islands,Vector3[] starts,float[] rises,float elapsed)
        {
            var radii=new float[islands.Length];
            bool valid=elapsed>0;
            for(int i=0;i<islands.Length;i++)
            {
                var island=islands[i];
                var center=island.position;
                var flat=Vector3.ProjectOnPlane(center,Vector3.up);
                var initial=Vector3.ProjectOnPlane(starts[i],Vector3.up);
                float turn=Vector3.SignedAngle(initial,flat,Vector3.up);
                float rise=rises[i];
                float radius=0;
                foreach(var filter in island.GetComponentsInChildren<MeshFilter>())
                {
                    // Bound the entire vehicle tracks, including the hull and tail.
                    float local=filter.name switch
                    {
                        "Prism express"=>67f,
                        "Sherbet balloon"=>60f,
                        "Berry tram"=>28f,
                        _=>0f
                    };
                    if(local==0)
                    {
                        var vertices=filter.sharedMesh.vertices;
                        foreach(var v in vertices)
                            local=Mathf.Max(local,new Vector2(v.x,v.z).magnitude);
                        if(filter.name.ToLowerInvariant().Contains("mist"))local+=4;
                    }
                    radius=Mathf.Max(radius,local*island.lossyScale.x);
                }
                radii[i]=radius;
                float drift=Mathf.Abs(initial.magnitude-flat.magnitude);
                Log($"{island.name} orbit {turn:F3} deg in {elapsed:F2}s, rise/fall {rise:F3} m, radial error {drift:F4} m, envelope {radius:F1} m");
                valid&=turn>.01f&&Mathf.Abs(turn-.5f*elapsed)<.02f&&rise>.0001f&&rise<6
                    &&drift<.001f&&Vector3.Dot(island.forward,flat.normalized)>.9999f&&flat.magnitude-radius>110;
            }
            for(int i=0;i<islands.Length;i++)
            for(int j=i+1;j<islands.Length;j++)
            {
                float gap=Vector3.ProjectOnPlane(islands[i].position-islands[j].position,Vector3.up).magnitude-radii[i]-radii[j];
                Log($"Orbit clearance {islands[i].name} to {islands[j].name} at least {gap:F1} m");
                valid&=gap>0;
            }
            return valid;
        }

        static Button Entry()=>Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
            .FirstOrDefault(b=>b.GetComponentInChildren<Text>()?.text=="CLOUD CITY");
        static System.Collections.Generic.IEnumerator<object> Visit()
        {
            for(int i=0;i<45;i++)yield return null;
            var button=Entry();
            if(!button)throw new Exception("Missing Home entry");
            Log("Button present. Interactable "+button.interactable);
            button.onClick.Invoke();
            float start=Time.realtimeSinceStartup;
            while(Services.Session?.Player==null&&Time.realtimeSinceStartup-start<125)yield return null;
            var city=Object.FindFirstObjectByType<CloudVisit>();
            if(!city||city.Player==null)throw new Exception("City load failed");
            Log("Loaded in "+(Time.realtimeSinceStartup-start));
            for(int i=0;i<20;i++)yield return null;
            var p=city.Player.gameObject.GetComponent<CastleSurvivor>();
            int npcs=city.GetComponentsInChildren<CapsuleCollider>().Length;
            var renderers=city.GetComponentsInChildren<MeshRenderer>();
            var shader=Resources.Load<Shader>("CloudSocial/Confection");
            int audio=city.GetComponentsInChildren<AudioSource>().Count(a=>a.clip);
            Log($"Residents {npcs}, renderers {renderers.Length}, audio {audio}, player {p.transform.position}, grounded {p.Grounded}");
            var sky=RenderSettings.skybox;
            var panorama=sky&&sky.HasProperty("_SkyTex") ? sky.GetTexture("_SkyTex") as Texture2D : null;
            bool skyReady=panorama&&panorama.width==8192&&panorama.height==4096&&!ShaderUtil.ShaderHasError(sky.shader);
            Log($"8K sky {skyReady} {panorama?.width}x{panorama?.height} {panorama?.format}");
            bool ok=skyReady&&npcs==227&&renderers.Length>1550&&audio>=20&&shader&&!ShaderUtil.ShaderHasError(shader)&&p.Grounded;
            int sectors=renderers.Count(r=>r.name.StartsWith("Chantilly shore ")&&r.sharedMaterial.shader.name=="CloudSocial/Billow");
            int finishes=city.GetComponentsInChildren<MeshFilter>().Count(f=>f.sharedMesh&&f.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1)
                &&f.GetComponent<MeshRenderer>()?.sharedMaterial?.shader==shader);
            Log($"Chantilly sectors {sectors}, meshes with finish channels {finishes}");
            ok&=sectors==12&&finishes>=1578;
            var lights=renderers.FirstOrDefault(r=>r.name=="Lantern glow");
            var glaze=renderers.First(r=>r.sharedMaterial&&r.sharedMaterial.shader==shader).sharedMaterial;
            bool lighting=lights&&lights.GetComponent<MeshFilter>().sharedMesh.vertexCount==1884*4
                &&!ShaderUtil.ShaderHasError(lights.sharedMaterial.shader)
                &&glaze.GetTexture("_Relief")?.width==4096
                &&glaze.GetTexture("_Panels")?.width==2048&&glaze.GetTexture("_Terrace")?.width==2048;
            Log($"Street lighting and reflections {lighting}");
            ok&=lighting;
            var cam=new GameObject("Review").AddComponent<Camera>();
            cam.enabled=false;
            cam.farClipPlane=600;
            var live=p.viewCamera.GetUniversalAdditionalCameraData();
            var review=cam.GetUniversalAdditionalCameraData();
            review.renderPostProcessing=live.renderPostProcessing;
            review.antialiasing=live.antialiasing;
            review.antialiasingQuality=live.antialiasingQuality;
            Log($"Desktop camera post {live.renderPostProcessing}, edges {live.antialiasing}");
            ok&=live.renderPostProcessing&&live.antialiasing==AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var target=new RenderTexture(1600,900,24){antiAliasing=4};
            cam.targetTexture=target;
            var pixel=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            void View(string name,Vector3 at,Vector3 aim)
            {
                cam.transform.SetPositionAndRotation(at,Quaternion.LookRotation(aim-at));
                var old=RenderTexture.active;
                cam.Render();RenderTexture.active=target;
                pixel.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                RenderTexture.active=old;
                File.WriteAllBytes(ProjectPath.Report("City-"+name+".png"),pixel.EncodeToPNG());
            }
            var heights=GameObject.Find("Bonbon Heights");
            if(!heights){Log("Missing kingdom");yield break;}
            var layers=heights.GetComponentsInChildren<MeshRenderer>();
            var carView=heights.transform.Find("Berry tram");
            var mist=heights.transform.Find("Passing mist");
            var carStart=carView.localPosition;
            var mistStart=mist.localPosition;
            var skylineAim=heights.transform.position+Vector3.up*20;
            View("kingdom-arrival",p.viewCamera.transform.position,skylineAim);
            void LookAcross(string label,float x,float z)
            {
                var at=new Vector3(x,2.8f,z);
                if(Physics.Raycast(new Vector3(x,35,z),Vector3.down,out var hit,40,~0,QueryTriggerInteraction.Ignore))
                    at=hit.point+Vector3.up*1.6f;
                Log($"Kingdom {label} at {at} over {hit.collider?.name}");
                View("kingdom-"+label,at,skylineAim);
            }
            LookAcross("west",-75,46);
            LookAcross("north",-21,83);
            LookAcross("east",52,60);
            LookAcross("gardens",31,85);
            LookAcross("promenade",-43,70);
            cam.fieldOfView=28;
            View("kingdom-detail",new Vector3(-26,15,32),skylineAim);
            cam.fieldOfView=60;
            var pier=GameObject.Find("Sorbet Pier").transform;
            var prism=GameObject.Find("Prism City").transform;
            var aerostat=pier.Find("Sherbet balloon");
            var express=prism.Find("Prism express");
            var startBalloon=aerostat.localPosition;
            var startExpress=express.localPosition;
            bool CheckIsland(Transform island)
            {
                var parts=island.GetComponentsInChildren<MeshRenderer>();
                var textures=parts.Select(r=>r.sharedMaterial.mainTexture).OfType<Texture2D>().ToArray();
                float reach=parts.Max(r=>r.GetComponent<MeshFilter>().sharedMesh.vertices.Max(v=>r.transform.TransformPoint(v).magnitude));
                bool valid=parts.Length==5&&parts.All(r=>!ShaderUtil.ShaderHasError(r.sharedMaterial.shader))
                    &&reach+110<p.viewCamera.farClipPlane
                    &&textures.Count(t=>t.name=="Cumulus")==2
                    &&textures.Count(t=>t.name.StartsWith("Sorbet")||t.name.StartsWith("Prism"))==2
                    &&island.GetComponentsInChildren<Collider>().Length==0;
                Log($"{island.name} layers {parts.Length}, range {island.position.magnitude}, farthest {reach}, ready {valid}");
                return valid;
            }
            ok&=CheckIsland(pier);
            ok&=CheckIsland(prism);
            ok&=pier.position.magnitude<heights.transform.position.magnitude&&heights.transform.position.magnitude<prism.position.magnitude;
            var pierAim=pier.position+Vector3.up*13;
            var prismAim=prism.position+Vector3.up*35;
            View("pier-walk",new Vector3(-24,4.4f,-84),pierAim);
            View("prism-walk",new Vector3(78,4.4f,34),prismAim);
            View("pier-side",new Vector3(-67,12,-38),pierAim);
            void PierPath(float x,float z,string label)
            {
                if(!Physics.Raycast(new Vector3(x,7,z),Vector3.down,out var ground,7,~0,QueryTriggerInteraction.Ignore))return;
                Log($"Pier {label} over {ground.collider.name} at {ground.point}");
                View("pier-"+label,ground.point+Vector3.up*1.6f,pierAim);
            }
            PierPath(-59,-60,"terrace");
            PierPath(-43,-66,"turn");
            PierPath(-76,-37,"outlook");
            PierPath(-67,-49,"bend");
            View("prism-side",new Vector3(55,16,-42),prismAim);
            cam.fieldOfView=32;
            View("pier-detail",new Vector3(-40,19,-35),pierAim);
            View("prism-detail",new Vector3(55,15,32),prismAim);
            cam.fieldOfView=60;
            var islands=new[]{pier,heights.transform,prism};
            var starts=islands.Select(island=>island.position).ToArray();
            var rises=new float[islands.Length];
            double orbitAt=Time.timeAsDouble;
            float tramTravel=0,mistTravel=0;
            for(int sample=0;sample<8;sample++)
            {
                yield return new WaitForSeconds(.1f);
                for(int j=0;j<islands.Length;j++)
                    rises[j]=Mathf.Max(rises[j],Mathf.Abs(islands[j].position.y-starts[j].y));
                tramTravel=Mathf.Max(tramTravel,Vector3.Distance(carStart,carView.localPosition));
                mistTravel=Mathf.Max(mistTravel,Vector3.Distance(mistStart,mist.localPosition));
            }
            ok&=CheckOrbit(islands,starts,rises,(float)(Time.timeAsDouble-orbitAt));
            float balloonMove=Vector3.Distance(startBalloon,aerostat.localPosition);
            float expressMove=Vector3.Distance(startExpress,express.localPosition);
            Log($"Balloon movement {balloonMove}, airship {expressMove}");
            ok&=balloonMove>.01f&&expressMove>.1f;
            bool animated=tramTravel>.05f&&mistTravel>.01f;
            var banks=layers.Where(r=>r.sharedMaterial.mainTexture?.name=="Cumulus").ToArray();
            bool clouds=banks.Length==2&&banks.All(r=>r.GetComponent<MeshFilter>().sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0));
            Log($"Tram displacement {tramTravel}, mist {mistTravel}, cloud UVs {clouds}");
            int art=layers.Count(r=>r.sharedMaterial.shader.name=="CloudSocial/Kingdom"&&r.sharedMaterial.mainTexture is Texture2D t&&t.width>=2048);
            bool intact=clouds&&layers.Length==7&&art==4&&animated&&layers.All(r=>!ShaderUtil.ShaderHasError(r.sharedMaterial.shader)
                &&Vector3.Distance(p.viewCamera.transform.position,r.bounds.center)+r.bounds.extents.magnitude<p.viewCamera.farClipPlane)
                &&heights.GetComponentsInChildren<Collider>().Length==0;
            Log($"Kingdom ready {intact}, layers {layers.Length}, strips {art}, animated {animated}");
            ok&=intact;
            View("arrival",p.viewCamera.transform.position,p.viewCamera.transform.position+Vector3.forward);
            View("square",new Vector3(-18,13,-21),new Vector3(-16,6,12));
            View("sky",new Vector3(-18,15,-24),new Vector3(-15,23,15));
            View("sun",new Vector3(29,24,23),new Vector3(-10,41,-5));
            View("midway",new Vector3(-15,14,-88),new Vector3(-24,8,-55));
            View("boulevard",new Vector3(-18,4.4f,-16),new Vector3(-22,6,5));
            View("shore",new Vector3(-20,6,-81),new Vector3(-26,5,-125));
            View("glasshouse",new Vector3(38,11,30),new Vector3(61,8,56));
            View("shopfront",new Vector3(-6,4.6f,2),new Vector3(3,6.1f,5));
            View("canal",new Vector3(33,5,-22),new Vector3(26,1,-4));
            View("homes",new Vector3(-54,13,-8),new Vector3(-84,6,8));
            View("factory",new Vector3(42,10,-7),new Vector3(68,8,-32));
            View("peppermint",new Vector3(-17,7.1f,-25),new Vector3(-16,11,5));
            View("sea",new Vector3(-52,9,-17),new Vector3(-57,0,8));
            var mint=renderers.Where(r=>r.name.StartsWith("Resident 3 ")&&r.enabled)
                .OrderBy(r=>Vector3.Distance(r.transform.position,p.transform.position)).FirstOrDefault();
            if(mint)
            {
                var center=mint.bounds.center;
                View("peppermint-resident",center-mint.transform.forward*1.82f+Vector3.up*.12f,center);
                int count=mint.GetComponent<MeshFilter>().sharedMesh.vertexCount;
                Log($"Peppermint resident vertices {count}");
                ok&=count==2708||count==5265;
            }
            else ok=false;
            View("overview",new Vector3(-79,112,-134),Vector3.zero);
            var orchards=renderers.Where(r=>r.name=="Sugar orchard").ToArray();
            var closeTrees=orchards.Where(r=>r.enabled).ToArray();
            Log($"Orchard detail {closeTrees.Length}/{orchards.Length}");
            ok&=closeTrees.Length>0&&closeTrees.Length<orchards.Length;
            var treeEye=new Vector3(-15,4.32f,-32);
            var treeAim=new Vector3(-10,7.65f,-30);
            foreach(var patch in closeTrees)patch.enabled=false;
            View("orchard-before",treeEye,treeAim);
            foreach(var patch in closeTrees)patch.enabled=true;
            View("orchard",treeEye,treeAim);

            var cast=renderers.Where(r=>r.name.Contains(" / Plaza / ")&&r.HasPropertyBlock()).ToArray();
            Log($"Plaza customers and staff with lighting {cast.Length}");
            var feet=glaze.GetVectorArray("_Shopper");
            ok&=cast.Length==29&&feet!=null&&feet.Length==10&&feet.All(f=>f.z*f.z+f.w*f.w>.001f);
            var paving=renderers.Where(r=>r.name.StartsWith("Island ")&&r.HasPropertyBlock()).ToArray();
            Log($"Finished street meshes {paving.Length}");
            ok&=paving.Length>=10;
            void Pavers(bool plain)
            {
                string suffix=plain?"-plain":"";
                View("walkway"+suffix,new Vector3(-68,4.39f,-31),new Vector3(-81,3.2f,-20));
                View("drive"+suffix,new Vector3(-18.65f,4.4f,-31),new Vector3(-18.65f,3.3f,-26));
                View("esplanade"+suffix,new Vector3(33,4.42f,-22),new Vector3(27,2.92f,-14));
            }
            var originalPaving=new MaterialPropertyBlock[paving.Length];
            for(int k=0;k<paving.Length;k++)
            {
                originalPaving[k]=new MaterialPropertyBlock();
                paving[k].GetPropertyBlock(originalPaving[k]);
                paving[k].SetPropertyBlock(null);
            }
            Pavers(true);
            for(int k=0;k<paving.Length;k++)paving[k].SetPropertyBlock(originalPaving[k]);
            Pavers(false);

            var walkers=renderers.Where(r=>r.name.EndsWith(" Roamer")&&r.HasPropertyBlock()).ToArray();
            var pedestrianStarts=walkers.ToDictionary(r=>r,r=>r.transform.position);
            yield return new WaitForSeconds(.28f);
            var streetGuest=walkers.OrderByDescending(r=>(r.transform.position-pedestrianStarts[r]).sqrMagnitude>.015f)
                .ThenBy(r=>(r.transform.position-new Vector3(29,2.7f,-14)).sqrMagnitude).First();
            p.Teleport(streetGuest.transform.position+new Vector3(1,.25f,-2),Quaternion.identity);
            Physics.SyncTransforms();
            yield return new WaitForSeconds(.35f);
            bool Follows()
            {
                var data=glaze.GetVectorArray("_Walkers");
                if(data==null||data.Length!=6)return false;
                var where=streetGuest.transform.position;
                for(int j=0;j<6;j+=3)
                    for(int k=0;k<4;k++)
                        if(data[j+2][k]>.9f&&Mathf.Abs(data[j][k]-where.x)<.3f&&
                           Mathf.Abs(data[j+1][k]-where.z)<.3f)return true;
                return false;
            }
            var footStart=streetGuest.transform.position;
            bool follows=Follows();
            yield return new WaitForSeconds(.65f);
            follows&=Follows();
            var footEnd=streetGuest.transform.position;
            Log($"Roamers {walkers.Length}, floor tracking {follows}, sampled motion {Vector3.Distance(footStart,footEnd)}");
            ok&=walkers.Length==90&&follows;
            var savedWalkers=glaze.GetVectorArray("_Walkers");
            var walkingEye=footEnd+new Vector3(1.35f,1.54f,-2.58f);
            var walkingAim=footEnd+Vector3.up*.57f;
            glaze.SetVectorArray("_Walkers",new Vector4[6]);
            View("footsteps-plain",walkingEye,walkingAim);
            glaze.SetVectorArray("_Walkers",savedWalkers);
            View("footsteps",walkingEye,walkingAim);
            var piping=renderers.Where(r=>r.name=="Patisserie trim").ToArray();
            var rolls=renderers.Where(r=>r.name.StartsWith("Cinnamon scrolls ")&&r.HasPropertyBlock()).ToArray();
            Log($"Street trim {piping.Length}, glazed roofs {rolls.Length}");
            ok&=piping.Length==21&&rolls.Length>=11&&piping.All(r=>!r.GetComponent<Collider>());
            void Facade(string shot,Vector3 origin,Vector3 aim)
            {
                var active=piping.Where(r=>r.enabled).ToArray();
                var paints=new MaterialPropertyBlock[rolls.Length];
                for(int j=0;j<rolls.Length;j++)
                {
                    paints[j]=new MaterialPropertyBlock();
                    rolls[j].GetPropertyBlock(paints[j]);
                    rolls[j].SetPropertyBlock(null);
                }
                foreach(var trim in active)trim.enabled=false;
                View(shot+"-plain",origin,aim);
                for(int j=0;j<rolls.Length;j++)rolls[j].SetPropertyBlock(paints[j]);
                foreach(var trim in active)trim.enabled=true;
                View(shot,origin,aim);
            }
            p.Teleport(new Vector3(-72,2.9f,-21),Quaternion.identity);
            Physics.SyncTransforms();
            yield return new WaitForSeconds(.5f);
            Facade("cottages",new Vector3(-60,12,-40),new Vector3(-82,8,-17));
            Facade("gable",new Vector3(-70,4.37f,-20),new Vector3(-82,8.65f,-21));
            foreach(string shopName in new[]{"GELATO","SUGAR POST","JELLY","MACARON","TRUFFLE","MINT","COCOA","CARAMEL","TAFFY","BONBON"})
            {
                var displays=renderers.Where(r=>r.name.Contains(shopName+" | 0")&&r.HasPropertyBlock()).ToArray();
                if(displays.Length==0){Log("Missing shop "+shopName);ok=false;continue;}
                var block=new MaterialPropertyBlock();
                displays[0].GetPropertyBlock(block);
                var boundsShop=block.GetVector("_Shop");
                var axisShop=block.GetVector("_ShopAxis");
                var face=new Vector3(-axisShop.y,0,axisShop.x);
                var counter=new Vector3(boundsShop.x,4.22f,boundsShop.y);
                var entry=counter-face*(boundsShop.w-.72f);
                p.Teleport(entry-Vector3.up*1.38f,Quaternion.LookRotation(face));
                Physics.SyncTransforms();
                yield return new WaitForSeconds(.35f);
                if(shopName=="GELATO")
                {
                    Facade("boutique",new Vector3(-6,4.6f,2),new Vector3(3,6.1f,5));
                    Facade("cornice",counter-face*10, counter+Vector3.up*5.5f);
                }
                bool furnished=displays.Any(r=>r.enabled&&r.name.Contains("Interior"));
                Log($"Shop {shopName} groups {displays.Length}, interior {furnished}");
                ok&=furnished;
                string shot=shopName.ToLowerInvariant().Replace(" ","-");
                if(shopName=="GELATO"||shopName=="SUGAR POST"||shopName=="JELLY"||shopName=="MINT")
                {
                    var occupants=cast.Where(r=>r.name.EndsWith(" / "+shopName,StringComparison.OrdinalIgnoreCase)).ToArray();
                    var actorBlock=new MaterialPropertyBlock();
                    occupants[0].GetPropertyBlock(actorBlock);
                    foreach(var actor in occupants)actor.SetPropertyBlock(null);
                    foreach(var display in displays)display.SetPropertyBlock(null);
                    View(shot+"-before",entry,counter+face);
                    foreach(var display in displays)display.SetPropertyBlock(block);
                    foreach(var actor in occupants)actor.SetPropertyBlock(actorBlock);
                }
                View(shot,entry,counter+face);
            }
            var settings=InputSystem.settings;
            var oldBackground=settings.backgroundBehavior;
            var oldRouting=settings.editorInputBehaviorInPlayMode;
            Keyboard keyboard=null;
            try
            {
                settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
                settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                keyboard=InputSystem.AddDevice<Keyboard>();
                void SendUse(bool down)
                {
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,down?
                        new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.E):
                        new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    UnityEngine.InputSystem.InputSystem.Update();
                    if(down)
                    {
                        var marker=city.GetComponentsInChildren<Transform>().First(t=>t.name.StartsWith("Activity"));
                        Log($"Use event {keyboard.eKey.isPressed}, {marker.name}, at {p.transform.position}");
                    }
                }
                UnityEngine.InputSystem.InputSystem.EnableDevice(keyboard);
                keyboard.MakeCurrent();
                var guest=city.transform.Find("Guest");
                var fountain=city.GetComponentsInChildren<Transform>().First(s=>s.name.EndsWith("|tap"));
                p.Teleport(fountain.position-fountain.forward*.48f+Vector3.up*.09f,fountain.rotation);
                Physics.SyncTransforms();
                yield return null;yield return null;
                SendUse(true);yield return null;yield return null;SendUse(false);yield return null;
                bool action=guest&&guest.gameObject.activeSelf&&p.InputSuspended;
                Log("Activity via E "+action+" "+(guest?guest.position.ToString():"no guest"));
                if(action)
                {
                    View("activity",p.viewCamera.transform.position,p.viewCamera.transform.position+p.viewCamera.transform.forward);
                    ok&=guest.Find("Body").gameObject.activeSelf&&guest.Find("Head").gameObject.activeSelf;
                }
                if(p.InputSuspended){SendUse(true);yield return null;yield return null;SendUse(false);yield return null;}
                ok&=action&&!p.InputSuspended;
                p.Teleport(city.SafeSpawnPoint(),Quaternion.identity);
                Physics.SyncTransforms();
                for(int i=0;i<8;i++)yield return null;
                SendUse(true);yield return null;yield return null;SendUse(false);yield return null;
                bool car=p.InputSuspended;
                if(car){SendUse(true);yield return null;yield return null;SendUse(false);yield return null;}
                Log("Drive entry and exit "+car+" / "+!p.InputSuspended);
                ok&=car&&!p.InputSuspended;
            }
            finally
            {
                if(keyboard!=null)InputSystem.RemoveDevice(keyboard);
                settings.backgroundBehavior=oldBackground;
                settings.editorInputBehaviorInPlayMode=oldRouting;
            }
            p.Teleport(city.SafeSpawnPoint(),Quaternion.identity);
            for(int i=0;i<8;i++)yield return null;
            cam.targetTexture=null;target.Release();Object.Destroy(target);Object.Destroy(pixel);Object.Destroy(cam.gameObject);
            p.externallyDriven=true;
            var before=p.transform.position;
            for(int i=0;i<30;i++)p.Simulate(Vector2.up,false,1/60f);
            bool walk=p.transform.position.z-before.z>.8f;
            Log("Walk "+walk+" "+p.transform.position);
            p.Teleport(new Vector3(-12,2.91f,-27.64f),Quaternion.identity);
            for(int i=0;i<25;i++)p.Simulate(Vector2.zero,false,1/60f);
            var input=new Driver{jump=true};p.InputDriver=input;
            bool vault=false,climb=false;
            for(int i=0;i<100;i++)
            {
                yield return null;
                input.jump=i%2==0&&!vault;
                vault|=p.Vaulting;
                if(vault&&!p.Vaulting)break;
            }
            Log("Vault "+vault+" "+p.transform.position);
            vault&=p.transform.position.y>4.9f;
            p.Teleport(new Vector3(-12,5.2f,-25.44f),Quaternion.identity);
            for(int i=0;i<25;i++)p.Simulate(Vector2.zero,false,1/60f);
            input.climb=true;input.jump=true;
            for(int i=0;i<60;i++)
            {
                yield return null;

                climb|=p.Climbing;
            }
            p.InputDriver=null;
            Log("Climb "+climb+" "+p.transform.position);
            city.SetMenu(true);
            for(int i=0;i<60;i++)yield return null;
            bool back=Entry()&&Services.Session==null&&Services.World==null;
            Log("Home return "+back);
            if(ok&&walk&&vault&&climb&&back)
            {
                Log("PASS Home, Cloud City, population, tap, car, movement, vault, climb and exit");
                SessionState.SetInt(Key+"Exit",0);
            }
            else Log("FAIL Cloud City. Review the individual results above.");
        }
    }
}
