using System.Linq;
using System.Collections.Generic;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Characters
{
    // All positions are authored in Marina lobby space. Actors use kinematic
    // bodies so contact cannot displace their performance marks.
    public sealed class MarinaCast : MonoBehaviour
    {
        enum Role { Cashier, Guitar, Trumpet, Violin, Drifter, Worker, Janitor,
            DockJanitor, GreenTrumpet, BlueGuitar, PurpleViolin, CustodianVacuum, CustodianScrub }
        readonly struct Placement
        {
            public readonly Role Role;
            public readonly string Model;
            public readonly Vector3 Mark;
            public readonly float Facing, Height;
            public Placement(Role role, string model, Vector3 mark, float facing = -24, float height = 1.71f)
            { Role = role; Model = model; Mark = mark; Facing = facing; Height = height; }
        }
        static readonly Placement[] Cast = {
            new(Role.Cashier, "Cashier", new(16.06f,1.91f,4.12f), -90, 1.79f),
            new(Role.Guitar, "Guitar", new(2.95f,.71f,-5.95f)),
            new(Role.Trumpet, "Trumpet", new(4.55f,.71f,-5.95f)),
            new(Role.Violin, "Violin", new(6.05f,.71f,-5.80f)),
            new(Role.Drifter, "Drifter", new(-10.09f,1.07f,14.85f), 132),
            new(Role.Worker, "Worker", new(14.08f,1.91f,2.65f), 180, 1.30f),
            new(Role.Janitor, "Janitor", new(-3.6f,1.86f,.4f)),
            new(Role.DockJanitor, "Janitor", new(-19.03f,.72f,-24.62f), 90),
            new(Role.GreenTrumpet, "Trumpet", new(4.29f,.71f,-6.95f)),
            new(Role.BlueGuitar, "Guitar", new(2.69f,.71f,-6.95f)),
            new(Role.PurpleViolin, "Violin", new(5.78f,.71f,-6.95f)),
            new(Role.CustodianVacuum, "CustodianVacuum", new(-6.18f,1.86f,2.30f), 12, 1.76f),
            new(Role.CustodianScrub, "CustodianScrub", new(6.85f,1.86f,3.1f), -15, 1.76f)
        };
        static bool TakesStage(Role role) => role is Role.Guitar or Role.Trumpet or Role.Violin
            or Role.GreenTrumpet or Role.BlueGuitar or Role.PurpleViolin;
        static bool UsesCart(Role role) => role is Role.Janitor or Role.DockJanitor;
        static bool CleansPlaza(Role role) => role is Role.CustodianVacuum or Role.CustodianScrub;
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
                m.SetFloat("_Metallic",f.metal);
                m.SetFloat("_Smoothness",f.smooth);
                finishes.Add(f.name,m);
            }
        }
        static Color? UniformColor(Role role, string material)
        {
            if (material.Contains("candy glaze"))
                return role switch
                {
                    Role.GreenTrumpet => new Color(.22f,.72f,.36f),
                    Role.BlueGuitar => new Color(.24f,.54f,.91f),
                    Role.PurpleViolin => new Color(.70f,.38f,.86f),
                    _ => null
                };
            if (material == "Midnight charro wool")
                return role switch {
                    Role.GreenTrumpet => new Color(.065f,.36f,.205f),
                    Role.BlueGuitar => new Color(.085f,.27f,.54f),
                    Role.PurpleViolin => new Color(.35f,.12f,.45f),
                    _ => null
                };
            if (material == "Sage workwear duck canvas")
                return role switch {
                    Role.DockJanitor => new Color(.20f,.51f,.18f),
                    Role.CustodianScrub => new Color(.22f,.40f,.59f),
                    _ => null
                };
            if (material == "Spruce coverall binding")
                return role switch {
                    Role.DockJanitor => new Color(.09f,.29f,.12f),
                    Role.CustodianScrub => new Color(.08f,.22f,.34f),
                    _ => null
                };
            return null;
        }

        static bool IsBeard(string name) => name.Contains("beard") || name == "Indigo whisker roots";
        static bool IsCharroTorso(string name) => name == "Midnight charro wool" || name.StartsWith("Vanilla silk");

        Material CostumeFinish(Material original, Role role)
        {
            if (!original || !finishes.TryGetValue(original.name,out var shared)) return original;
            var color=UniformColor(role,original.name);
            // Jackets have open seams and the beard includes fine relief layers. Permit
            // the back of these surfaces to render during deep turns and close VR views.
            bool backed = TakesStage(role) && IsCharroTorso(original.name) ||
                UsesCart(role) && IsBeard(original.name);
            if (!color.HasValue && !backed) return shared;
            var key=role+":"+original.name;
            if (finishes.TryGetValue(key,out var costume)) return costume;
            costume=new Material(shared){name=key};
            if (color.HasValue) costume.SetColor("_BaseColor",color.Value);
            if (backed) costume.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            finishes.Add(key,costume);
            return costume;
        }

        void Dress(GameObject visual, Role role)
        {
            foreach(var renderer in visual.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var slots=renderer.sharedMaterials;
                TurnShellsOutward(renderer,slots,UsesCart(role));
                for(int i=0;i<slots.Length;i++)
                    slots[i]=CostumeFinish(slots[i],role);
                renderer.sharedMaterials=slots;
            }
        }

        static void MountVacuumCustodianNose(GameObject visual, Transform resident)
        {
            var costume = visual.GetComponentInChildren<SkinnedMeshRenderer>();
            var head = costume ? costume.bones.FirstOrDefault(bone => bone && bone.name == "Head") : null;
            var finish = costume ? costume.sharedMaterials.LastOrDefault(IsSkin) : null;
            if (!head || !finish)
            {
                Debug.LogError("The Marina vacuum custodian has no head mount or skin material.");
                return;
            }

            var nose = CandyAccessoryMeshes.Mount(AvatarAccessory.LongNose, head);
            // The FBX head bone may be rotated or use different import units.
            nose.transform.SetPositionAndRotation(head.position, resident.rotation);
            nose.transform.localScale = Vector3.one * (resident.lossyScale.x / head.lossyScale.x);
            nose.sharedMaterial = finish;
        }

        // The exported skin, main beard and whisker roots include inward-facing shells.
        // Correct inverted connected components and keep tangents coherent with the new winding.
        public static bool IsSkin(Material m) => m && (m.name.Contains("candy glaze") || m.name.Contains("shop attendant") || m.name.Contains("lemon rind"));
        readonly Dictionary<Mesh,Mesh> fixedMeshes=new();
        void TurnShellsOutward(SkinnedMeshRenderer renderer,Material[] slots,bool includeBeard)
        {
            var source=renderer.sharedMesh;
            if(!source || !source.isReadable) { Debug.LogWarning("Marina resident mesh is not readable: "+renderer.name); return; }
            if (fixedMeshes.TryGetValue(source,out var existing))
            {
                renderer.sharedMesh=existing;
                return;
            }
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
            var shells=new List<int>();
            for(int s=0;s<source.subMeshCount && s<slots.Length;s++)
            {
                var triangles=source.GetTriangles(s);
                if(IsSkin(slots[s]) || includeBeard && slots[s] && IsBeard(slots[s].name)) { shells.Add(s); for(int t=0;t<triangles.Length;t+=3){ parent[Root(triangles[t])]=Root(triangles[t+1]); parent[Root(triangles[t+1])]=Root(triangles[t+2]); } }
                else foreach(var v in triangles) outside[v]=true;
            }
            if(shells.Count==0) return;
            // Signed volume of each shell around its own centre: negative means it faces inward.
            var centre=new Dictionary<int,Vector4>();
            foreach(var s in shells) foreach(var v in source.GetTriangles(s)) { int r=Root(v); centre.TryGetValue(r,out var c); centre[r]=c+new Vector4(vertices[v].x,vertices[v].y,vertices[v].z,1); }
            var volume=new Dictionary<int,float>(); var size=new Dictionary<int,float>(); var count=new Dictionary<int,int>();
            foreach(var s in shells)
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
            Debug.Log($"[MarinaCast] {renderer.name}: {volume.Count} resident shells, turned {flip.Count} outward ({string.Join(", ",volume.Select(v=>$"{v.Value/Mathf.Max(1e-9f,size[v.Key]):F2}x{count[v.Key]}"))})");
            if(flip.Count==0) { fixedMeshes.Add(source,source); return; }
            var mesh=Instantiate(source); mesh.name=source.name+" (outward resident surfaces)";
            var normals=mesh.normals; var tangents=mesh.tangents;
            var turned=new bool[vertices.Length];
            foreach(var s in shells)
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
            renderer.sharedMesh=mesh; fixedMeshes.Add(source,mesh);
        }
        void OnDestroy()
        {
            foreach(var material in finishes.Values) Destroy(material);
            foreach(var mesh in fixedMeshes) if(mesh.Key!=mesh.Value) Destroy(mesh.Value);
        }
        sealed class Resident
        {
            public Rigidbody Body;
            public Animation Player;
            public Transform MotionPivot;
            public float MotionWeight, MotionTime;
            public Vector3 Home, Destination;
            public Quaternion Facing;
            public string Clip;
            public float Until;
            public Role Role;
        }
        readonly Resident[] actors = new Resident[Cast.Length];
        readonly System.Random random = new(49251);
        float clock;
        int lastBar = -1;
        bool performing;
        ISessionInfo session;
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
                var part=Cast[i];
                var role=part.Role;
                var prefab=Resources.Load<GameObject>("MarinaCast/"+part.Model);
                if (!prefab) { Debug.LogError("Missing Marina performer "+part.Model); continue; }
                var host=new GameObject("Marina resident "+role);
                host.transform.SetParent(transform,false);
                Vector3 home=transform.TransformPoint(part.Mark);
                if (role==Role.Drifter && Physics.Raycast(home+Vector3.up*3,Vector3.down,out var hit,5,1|(1<<Layers.Surface),QueryTriggerInteraction.Ignore)) home.y=hit.point.y;
                var facing=transform.rotation*Quaternion.Euler(0,part.Facing,0);
                host.transform.SetPositionAndRotation(home,facing);
                var body=host.AddComponent<Rigidbody>(); body.isKinematic=true; body.useGravity=false;
                body.interpolation=RigidbodyInterpolation.Interpolate;
                var capsule=host.AddComponent<CapsuleCollider>();
                // Q87: every resident stands as tall as the lobby player (the models are 1.7 m people,
                // the player about 0.85 m). Scaling the host scales body, collider and animation together.
                host.transform.localScale=Vector3.one*(playerHeight/(part.Height*Mathf.Max(.01f,transform.lossyScale.y)));
                capsule.radius=role==Role.Drifter?.28f:.23f;
                capsule.height=role switch {
                    Role.Drifter => .86f, Role.Worker => 1.02f, Role.CustodianScrub => .88f, _ => 1.52f
                };
                capsule.center=Vector3.up*(capsule.height*.5f);
                if(UsesCart(role))
                {
                    var cart = host.AddComponent<BoxCollider>();
                    cart.size=new Vector3(.48f,.50f,.79f); cart.center=new Vector3(.22f,.28f,.81f);
                }
                bool animateBody = TakesStage(role) || UsesCart(role) || CleansPlaza(role);
                Transform pivot = null;
                if (animateBody)
                {
                    pivot = new GameObject("Cast motion pivot").transform;
                    pivot.SetParent(host.transform, false);
                }
                var visual=Instantiate(prefab,pivot ? pivot : host.transform,false);
                Dress(visual,role);
                foreach(var marker in visual.GetComponentsInChildren<Transform>(true))
                    if(marker.name=="CastForward_"+part.Model)
                    {
                        var forward=host.transform.InverseTransformPoint(marker.position); forward.y=0;
                        if(forward.sqrMagnitude>.01f) visual.transform.localRotation=Quaternion.Inverse(Quaternion.LookRotation(forward))*visual.transform.localRotation;
                        break;
                    }
                if (role == Role.CustodianVacuum) MountVacuumCustodianNose(visual, host.transform);
                if(role==Role.Drifter) visual.transform.localPosition+=Vector3.down*.222f;
                var player=visual.GetComponentInChildren<Animation>();
                if(!player) player=visual.AddComponent<Animation>();
                player.playAutomatically=false;
                // Q26: with renderer-based culling the band could stop on one frame and look frozen.
                // Seven performers, so always animating them is cheap.
                player.cullingType=AnimationCullingType.AlwaysAnimate;
                foreach(var clip in Resources.LoadAll<AnimationClip>("MarinaCast/"+part.Model))
                    if(clip.legacy && !clip.name.StartsWith("__") && !player.GetClip(clip.name))
                        player.AddClip(clip,clip.name);
                if(player["Idle"]==null || player["Carry"]==null || player["Ready"]==null ||
                    player["Perform"]==null || player["Accent"]==null)
                {
                    Debug.LogError("Incomplete imported motion library for Marina "+role);Destroy(host);continue;
                }
                foreach(AnimationState motion in player)motion.wrapMode=WrapMode.Loop;
                player["Ready"].wrapMode=WrapMode.ClampForever;
                actors[i]=new Resident { Body=body,Player=player,MotionPivot=pivot,Home=home,Destination=home,Facing=facing,
                    Until=i*.5f,Role=role };
                Play(actors[i],"Idle");
            }
        }
        static void Play(Resident a,string name)
        {
            if(a.Clip==name)return;
            a.Player.CrossFade(name,.18f); a.Clip=name;
            if (name == "Perform") a.MotionTime = 0;
        }

        void LateUpdate()
        {
            foreach (var actor in actors)
            {
                if (actor == null || !actor.MotionPivot || !actor.Body.gameObject.activeInHierarchy) continue;
                bool working = actor.Clip == "Perform";
                actor.MotionWeight = Mathf.MoveTowards(actor.MotionWeight, working ? 1 : 0, Time.deltaTime * 5);
                if (actor.MotionWeight <= 0)
                {
                    actor.MotionPivot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    continue;
                }
                actor.MotionTime += Time.deltaTime;
                if (TakesStage(actor.Role)) Dance(actor);
                else Clean(actor);
            }
        }

        static void Dance(Resident actor)
        {
            // Transform the whole authored rig, including its valves, bow and every fingertip.
            // Independent procedural hand offsets would undo the instrument contact solves.
            float phaseOffset = actor.Role switch
            {
                Role.Guitar => .12f, Role.Trumpet => .38f, Role.Violin => .63f,
                Role.BlueGuitar => .79f, Role.GreenTrumpet => .51f, _ => .91f
            };
            bool brass = actor.Role is Role.Trumpet or Role.GreenTrumpet;
            bool fiddle = actor.Role is Role.Violin or Role.PurpleViolin;
            float beat = actor.MotionTime * (brass ? 2.22f : 2.08f) * Mathf.PI * 2;
            float sway = Mathf.Sin(beat * .5f + phaseOffset * Mathf.PI * 2);
            float phrase = Mathf.Sin(beat * .125f - .8f);
            float lift = Mathf.Pow(Mathf.Max(0, Mathf.Sin(beat + phaseOffset)), 2);
            float hit = Mathf.Pow(Mathf.Max(0, Mathf.Sin(beat * .25f + phaseOffset)), 3);
            float weight = actor.MotionWeight;
            var turn = Quaternion.Euler(weight * ((brass ? -12 : 8) * hit + 4 * phrase),
                weight * (sway * (fiddle ? 18 : 25) + 5 * phrase), weight * sway * (fiddle ? 14 : 10));
            // Raise tilted support corners off the stage, then add a small accented hop.
            float support = Mathf.Abs((turn * Vector3.right).y) * .23f +
                Mathf.Abs((turn * Vector3.forward).y) * .26f;
            var step = new Vector3(.19f * sway * weight, support + weight * (.075f * lift + .04f * hit),
                .055f * phrase * weight);
            actor.MotionPivot.SetLocalPositionAndRotation(step, turn);
            actor.Player["Perform"].speed = 1.25f + .22f * hit + (fiddle ? .14f : 0);
        }

        static void Clean(Resident actor)
        {
            // Move only along the floor plane. The mop, vacuum head and rag stay at
            // the height authored into each contact clip while the actor leans into a stroke.
            float phase = actor.MotionTime * Mathf.PI * 2;
            float weight = actor.MotionWeight;
            float side;
            float forward;
            float yaw;
            float tempo;
            if (actor.Role == Role.CustodianVacuum)
            {
                float push = Mathf.Sin(phase * .88f);
                side = .065f * Mathf.Sin(phase * .44f);
                forward = .205f * push + .037f * Mathf.Sin(phase * 1.76f);
                yaw = 11 * Mathf.Sin(phase * .44f);
                tempo = 1.32f + .29f * Mathf.Max(0, push);
            }
            else if (actor.Role == Role.CustodianScrub)
            {
                float stroke = Mathf.Sin(phase * 1.73f);
                side = .125f * stroke;
                forward = .115f * Mathf.Sin(phase * .865f);
                yaw = 13 * stroke;
                tempo = 1.48f + .31f * Mathf.Max(0, stroke);
            }
            else
            {
                float sweep = Mathf.Sin(phase * .93f);
                side = (actor.Role == Role.DockJanitor ? .105f : .17f) * sweep;
                forward = .08f * Mathf.Sin(phase * 1.86f);
                yaw = 16 * sweep;
                tempo = 1.24f + .25f * Mathf.Abs(sweep);
            }
            actor.MotionPivot.SetLocalPositionAndRotation(new Vector3(side, 0, forward) * weight,
                Quaternion.Euler(0, yaw * weight, 0));
            actor.Player["Perform"].speed = tempo;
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
                for(int i=0;i<actors.Length;i++)
                    if (TakesStage(Cast[i].Role))
                        performing &= actors[i]!=null && (actors[i].Body.position-actors[i].Home).sqrMagnitude<.002f;
            }
            // Leave room for the longer alternate recording and a short follow-through on the original.
            if(bar>=15.2f)performing=false;
            for(int i=0;i<actors.Length;i++)
            {
                var a=actors[i]; if(a==null)continue;
                if(TakesStage(a.Role))
                {
                    if(bar>=34 || performing)
                    {
                        if(Walk(a,a.Home,.88f*pace))continue;
                        a.Body.MoveRotation(Quaternion.RotateTowards(a.Body.rotation,a.Facing,230*Time.fixedDeltaTime));
                        Play(a,performing?"Perform":"Ready"); a.Until=clock+1; a.Destination=a.Home;continue;
                    }
                    if(Walk(a,a.Destination,.53f*pace))continue;
                    Play(a,"Idle");
                    if(clock>=a.Until){a.Destination=a.Home+Offset(Range(-.42f,.42f),Range(-.4f,1.1f)); a.Until=clock+Range(4,7);}
                }
                else if(a.Role==Role.Cashier) Play(a,Mathf.Repeat(clock,19)>12?"Perform":"Idle");
                else if(a.Role==Role.Drifter) Play(a,Mathf.Repeat(clock,13)>11?"Accent":"Idle");
                else Work(a);
            }
        }

        Vector3 WorkOffset(Role role)
        {
            return role switch {
                Role.DockJanitor => Offset(Range(-.42f,.38f),Range(-.10f,.10f)),
                Role.Janitor => Offset(Range(-2,1.5f),Range(.1f,2.8f)),
                Role.CustodianVacuum => Offset(Range(-1.4f,.1f),Range(-.55f,2.2f)),
                Role.CustodianScrub => Offset(Range(-.36f,.9f),Range(-.18f,2.1f)),
                _ => Offset(Range(-.09f,.09f),Range(-.15f,2.8f))
            };
        }

        void Work(Resident actor)
        {
            var role=actor.Role;
            bool cleans=UsesCart(role)||CleansPlaza(role);
            float speed=(role==Role.DockJanitor?.45f:cleans?.62f:.47f)*pace;
            if (Walk(actor,actor.Destination,speed)) return;
            Play(actor,cleans?"Perform":"Idle");
            if (clock<actor.Until) return;
            actor.Destination=actor.Home+WorkOffset(role);
            actor.Until=clock+(actor.Destination-actor.Body.position).magnitude/speed+Range(4,10);
        }
    }
}
