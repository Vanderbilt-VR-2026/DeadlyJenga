using System.Linq;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Characters
{
    // All positions are authored in Marina lobby space. Actors use kinematic
    // bodies so contact cannot displace their performance marks.
    public sealed class MarinaCast : MonoBehaviour
    {
        static readonly string[] Roles = { "Cashier", "Guitar", "Trumpet", "Violin", "Drifter", "Worker", "Janitor" };
        static readonly Vector3[] Marks = {
            new(16.06f,1.91f,4.12f), new(2.95f,.71f,-5.95f), new(4.55f,.71f,-5.95f),
            new(6.05f,.71f,-5.80f), new(-10.09f,1.07f,14.85f), new(14.08f,1.91f,2.65f), new(-3.6f,1.86f,.4f)
        };
        [System.Serializable] sealed class Finish { public string name; public float r,g,b,metal,smooth; }
        [System.Serializable] sealed class Palette { public Finish[] entries; }
        readonly Dictionary<string,Material> finishes=new();
        void PrepareFinishes()
        {
            var palette=JsonUtility.FromJson<Palette>(Resources.Load<TextAsset>("MarinaCast/Finishes").text);
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            foreach(var f in palette.entries)
            {
                var m=new Material(shader){name=f.name};
                m.SetColor("_BaseColor",new Color(f.r,f.g,f.b).gamma);
                if (f.name.Contains("candy glaze") || f.name.Contains("charro wool"))
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor",new Color(f.r,f.g,f.b).gamma * .07f);
                }
                m.SetFloat("_Metallic",f.metal);
                m.SetFloat("_Smoothness",f.smooth);
                finishes.Add(f.name,m);
            }
        }
        void Dress(GameObject visual)
        {
            foreach(var renderer in visual.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var slots=renderer.sharedMaterials;
                TurnSkinOutward(renderer,slots);
                for(int i=0;i<slots.Length;i++)
                    if(slots[i] && finishes.TryGetValue(slots[i].name,out var finish))slots[i]=finish;
                renderer.sharedMaterials=slots;
            }
        }

        // Q87: the exported heads and hands are closed shells wound inside out, so from the front
        // you looked through the face into the back of the head ("hollow head"). Each closed skin
        // shell that encloses a negative volume gets its triangles and normals turned around.
        public static bool IsSkin(Material m) => m && (m.name.Contains("candy glaze") || m.name.Contains("shop attendant") || m.name.Contains("lemon rind"));
        readonly List<Mesh> fixedMeshes=new();
        void TurnSkinOutward(SkinnedMeshRenderer renderer,Material[] slots)
        {
            var source=renderer.sharedMesh;
            if(!source || !source.isReadable) { Debug.LogWarning("Marina resident mesh is not readable: "+renderer.name); return; }
            var vertices=source.vertices;
            // Vertices split at seams share a position; join them so a whole head counts as one shell.
            var parent=new int[vertices.Length];
            for(int i=0;i<parent.Length;i++) parent[i]=i;
            int Root(int i){ while(parent[i]!=i) i=parent[i]=parent[parent[i]]; return i; }
            var byPosition=new Dictionary<Vector3Int,int>();
            for(int i=0;i<vertices.Length;i++)
            {
                var key=Vector3Int.RoundToInt(vertices[i]*10000);
                if(byPosition.TryGetValue(key,out var other)) parent[Root(i)]=Root(other); else byPosition.Add(key,i);
            }
            var outside=new bool[vertices.Length];
            var skin=new List<int>();
            for(int s=0;s<source.subMeshCount && s<slots.Length;s++)
            {
                var triangles=source.GetTriangles(s);
                if(IsSkin(slots[s])) { skin.Add(s); for(int t=0;t<triangles.Length;t+=3){ parent[Root(triangles[t])]=Root(triangles[t+1]); parent[Root(triangles[t+1])]=Root(triangles[t+2]); } }
                else foreach(var v in triangles) outside[v]=true;
            }
            if(skin.Count==0) return;
            // Signed volume of each shell around its own centre: negative means it faces inward.
            var centre=new Dictionary<int,Vector4>();
            foreach(var s in skin) foreach(var v in source.GetTriangles(s)) { int r=Root(v); centre.TryGetValue(r,out var c); centre[r]=c+new Vector4(vertices[v].x,vertices[v].y,vertices[v].z,1); }
            var volume=new Dictionary<int,float>(); var size=new Dictionary<int,float>(); var count=new Dictionary<int,int>();
            foreach(var s in skin)
            {
                var triangles=source.GetTriangles(s);
                for(int t=0;t<triangles.Length;t+=3)
                {
                    int r=Root(triangles[t]); var c4=centre[r]; var c=(Vector3)c4/c4.w;
                    volume.TryGetValue(r,out var sum); size.TryGetValue(r,out var abs); count.TryGetValue(r,out var n);
                    float part=Vector3.Dot(vertices[triangles[t]]-c,Vector3.Cross(vertices[triangles[t+1]]-c,vertices[triangles[t+2]]-c))/6;
                    volume[r]=sum+part; size[r]=abs+Mathf.Abs(part);
                    count[r]=n+1;
                }
            }
            var flip=new HashSet<int>();
            // Scale-free: most of the shell's volume must point inward (works in any import unit).
            foreach(var shell in volume) if(shell.Value < -.3f*size[shell.Key] && count[shell.Key]>=40) flip.Add(shell.Key);
            Debug.Log($"[MarinaCast] {renderer.name}: {volume.Count} skin shells, turned {flip.Count} outward ({string.Join(", ",volume.Select(v=>$"{v.Value/Mathf.Max(1e-9f,size[v.Key]):F2}x{count[v.Key]}"))})");
            if(flip.Count==0) return;
            var mesh=Instantiate(source); mesh.name=source.name+" (outward skin)";
            var normals=mesh.normals; var tangents=mesh.tangents;
            var turned=new bool[vertices.Length];
            foreach(var s in skin)
            {
                var triangles=mesh.GetTriangles(s);
                for(int t=0;t<triangles.Length;t+=3)
                {
                    if(!flip.Contains(Root(triangles[t]))) continue;
                    (triangles[t+1],triangles[t+2])=(triangles[t+2],triangles[t+1]);
                    for(int k=0;k<3;k++) turned[triangles[t+k]]=true;
                }
                mesh.SetTriangles(triangles,s,false);
            }
            for(int i=0;i<vertices.Length;i++)
            {
                if(!turned[i] || outside[i]) continue;
                if(i<normals.Length) normals[i]=-normals[i];
                if(i<tangents.Length) tangents[i].w=-tangents[i].w;
            }
            mesh.normals=normals; if(tangents.Length==vertices.Length) mesh.tangents=tangents;
            renderer.sharedMesh=mesh; fixedMeshes.Add(mesh);
        }
        void OnDestroy() { foreach(var m in finishes.Values) Destroy(m); foreach(var m in fixedMeshes) Destroy(m); }
        sealed class Resident
        {
            public Rigidbody Body;
            public Animation Player;
            public Vector3 Home, Destination;
            public Quaternion Facing;
            public string Clip;
            public float Until;
        }
        readonly Resident[] actors = new Resident[7];
        readonly System.Random random = new(49251);
        float clock;
        int lastBar = -1;
        bool performing;
        ISessionInfo session;
        // Head-top height of each source model in metres. The Worker is the small player-style
        // figure, measured to the top of its hair.
        static readonly float[] SourceHeights = { 1.79f, 1.71f, 1.71f, 1.71f, 1.71f, 1.30f, 1.71f };
        float playerHeight = .85f, pace = .5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register() => GameEvents.LobbyStarted += Attach;
        static void Attach(GameObject root)
        {
            if (root && !root.GetComponent<MarinaCast>()) root.AddComponent<MarinaCast>();
        }

        void Start()
        {
            session = GetComponent<ISessionInfo>();
            if (Services.World == null || Services.World.Radius < 30 || !(session is ILobbyControls)) { enabled = false; return; }
            PrepareFinishes();
            playerHeight = session.Player is IMovementState motor && motor.Height > .2f ? motor.Height : .85f;
            pace = playerHeight / 1.7f;
            for (int i = 0; i < actors.Length; i++)
            {
                var prefab = Resources.Load<GameObject>("MarinaCast/"+Roles[i]);
                if (!prefab) { Debug.LogError("Missing Marina performer "+Roles[i]); continue; }
                var host = new GameObject("Marina resident "+Roles[i]);
                host.transform.SetParent(transform,false);
                Vector3 home = transform.TransformPoint(Marks[i]);
                if (i == 4 && Physics.Raycast(home+Vector3.up*3,Vector3.down,out var hit,5,1|(1<<Layers.Surface),QueryTriggerInteraction.Ignore)) home.y = hit.point.y;
                var facing = transform.rotation * Quaternion.Euler(0,i == 0 ? -90 : i == 4 ? 132 : i == 5 ? 180 : -24,0);
                host.transform.SetPositionAndRotation(home,facing);
                var body=host.AddComponent<Rigidbody>(); body.isKinematic=true; body.useGravity=false;
                body.interpolation=RigidbodyInterpolation.Interpolate;
                var capsule=host.AddComponent<CapsuleCollider>();
                // Q87: every resident stands as tall as the lobby player (the models are 1.7 m people,
                // the player about 0.85 m). Scaling the host scales body, collider and animation together.
                host.transform.localScale=Vector3.one*(playerHeight/(SourceHeights[i]*Mathf.Max(.01f,transform.lossyScale.y)));
                capsule.radius=i==4?.28f:.23f; capsule.height=i==4?.86f:i==5?1.02f:1.52f;
                capsule.center=Vector3.up*(capsule.height*.5f);
                if(i==6)
                {
                    var cart = host.AddComponent<BoxCollider>();
                    cart.size=new Vector3(.48f,.50f,.79f); cart.center=new Vector3(.22f,.28f,.81f);
                }
                var visual=Instantiate(prefab,host.transform,false);
                Dress(visual);
                foreach(var marker in visual.GetComponentsInChildren<Transform>(true))
                    if(marker.name=="CastForward_"+Roles[i])
                    {
                        var forward=host.transform.InverseTransformPoint(marker.position); forward.y=0;
                        if(forward.sqrMagnitude>.01f) visual.transform.localRotation=Quaternion.Inverse(Quaternion.LookRotation(forward))*visual.transform.localRotation;
                        break;
                    }
                if(i==4) visual.transform.localPosition+=Vector3.down*.222f;
                var player=visual.GetComponentInChildren<Animation>();
                if(!player) player=visual.AddComponent<Animation>();
                player.playAutomatically=false;
                // Q26: with renderer-based culling the band could stop on one frame and look frozen.
                // Seven performers, so always animating them is cheap.
                player.cullingType=AnimationCullingType.AlwaysAnimate;
                foreach(var clip in Resources.LoadAll<AnimationClip>("MarinaCast/"+Roles[i]))
                    if(clip.legacy && !clip.name.StartsWith("__") && !player.GetClip(clip.name))
                        player.AddClip(clip,clip.name);
                if(player["Idle"]==null || player["Carry"]==null || player["Ready"]==null ||
                    player["Perform"]==null || player["Accent"]==null)
                {
                    Debug.LogError("Incomplete imported motion library for Marina "+Roles[i]);Destroy(host);continue;
                }
                foreach(AnimationState motion in player)motion.wrapMode=WrapMode.Loop;
                player["Ready"].wrapMode=WrapMode.ClampForever;
                actors[i]=new Resident { Body=body,Player=player,Home=home,Destination=home,Facing=facing,Until=i*.5f };
                Play(actors[i],"Idle");
            }
        }
        static void Play(Resident a,string name)
        {
            if(a.Clip==name)return;
            a.Player.CrossFade(name,.18f); a.Clip=name;
        }
        Vector3 Offset(float x,float z) => transform.TransformVector(new Vector3(x,0,z));
        float Range(float lo,float hi) => Mathf.Lerp(lo,hi,(float)random.NextDouble());
        static bool Walk(Resident a,Vector3 target,float speed)
        {
            var delta=target-a.Body.position;
            if(delta.sqrMagnitude < .0009f)return false;
            a.Body.MoveRotation(Quaternion.RotateTowards(a.Body.rotation,Quaternion.LookRotation(delta),230*Time.fixedDeltaTime));
            a.Body.MovePosition(Vector3.MoveTowards(a.Body.position,target,speed*Time.fixedDeltaTime));
            Play(a,"Carry"); return true;
        }
        void FixedUpdate()
        {
            bool present=session?.Player!=null && session.Player.gameObject && session.Player.gameObject.activeInHierarchy;
            foreach(var a in actors) if(a!=null && a.Body.gameObject.activeSelf!=present) a.Body.gameObject.SetActive(present);
            if(!present)return;
            clock+=Time.fixedDeltaTime;
            // A set every 40 seconds (Q26: it used to be every 80, so the band mostly stood around);
            // the first starts ten seconds after entering the lobby.
            float bar=Mathf.Repeat(clock+30,40);
            if(bar<1 && lastBar!=Mathf.FloorToInt((clock+30)/40))
            {
                lastBar=Mathf.FloorToInt((clock+30)/40);
                performing=true;
                for(int i=1;i<=3;i++) performing &= actors[i]!=null && (actors[i].Body.position-actors[i].Home).sqrMagnitude<.002f;
            }
            if(bar>=14.624f)performing=false;
            for(int i=0;i<actors.Length;i++)
            {
                var a=actors[i]; if(a==null)continue;
                if(i>=1 && i<=3)
                {
                    if(bar>=36 || performing)
                    {
                        if(Walk(a,a.Home,.88f*pace))continue;
                        a.Body.MoveRotation(Quaternion.RotateTowards(a.Body.rotation,a.Facing,230*Time.fixedDeltaTime));
                        Play(a,performing?"Perform":"Ready"); a.Until=clock+1; a.Destination=a.Home;continue;
                    }
                    if(Walk(a,a.Destination,.53f*pace))continue;
                    Play(a,"Idle");
                    if(clock>=a.Until){a.Destination=a.Home+Offset(Range(-.42f,.42f),Range(-.4f,1.1f)); a.Until=clock+Range(4,7);}
                }
                else if(i==0)Play(a,Mathf.Repeat(clock,19)>12?"Perform":"Idle");
                else if(i==4)Play(a,Mathf.Repeat(clock,13)>11?"Accent":"Idle");
                else
                {
                    if(Walk(a,a.Destination,(i==6?.62f:.47f)*pace))continue;
                    Play(a,i==6?"Perform":"Idle");
                    if(clock<a.Until)continue;
                    a.Destination=a.Home+(i==6?Offset(Range(-2,1.5f),Range(.1f,2.8f)):Offset(Range(-.09f,.09f),Range(-.15f,2.8f)));
                    a.Until=clock+(a.Destination-a.Body.position).magnitude/((i==6?.62f:.47f)*pace)+Range(4,10);
                }
            }
        }
    }
}
