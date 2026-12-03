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
            new(16.06f,1.91f,4.12f), new(3.45f,.71f,-6.45f), new(5.05f,.71f,-6.45f),
            new(6.6f,.71f,-6.35f), new(-16.4f,.5f,15.2f), new(13.1f,1.91f,2.55f), new(-3.6f,1.86f,.4f)
        };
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
                capsule.radius=i==4?.28f:.23f; capsule.height=i==4?.86f:i==5?1.02f:1.52f;
                capsule.center=Vector3.up*(capsule.height*.5f);
                if(i==6)
                {
                    var cart = host.AddComponent<BoxCollider>();
                    cart.size=new Vector3(.48f,.50f,.79f); cart.center=new Vector3(.22f,.28f,.81f);
                }
                var visual=Instantiate(prefab,host.transform,false);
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
                var take=player.clip;
                if(!take) foreach(var clip in Resources.LoadAll<AnimationClip>("MarinaCast/"+Roles[i]))
                    if(clip.legacy && !clip.name.StartsWith("__")) { take=clip; break; }
                if(!take) { Debug.LogError("Missing Marina animation "+Roles[i]); Destroy(host); continue; }
                player.playAutomatically=false;
                Add(player,take,"Idle",0,48); Add(player,take,"Carry",49,73); Add(player,take,"Ready",74,98);
                Add(player,take,"Perform",99,147); Add(player,take,"Accent",148,167);
                player["Ready"].wrapMode=WrapMode.ClampForever;
                actors[i]=new Resident { Body=body,Player=player,Home=home,Destination=home,Facing=facing,Until=i*.5f };
                Play(actors[i],"Idle");
            }
        }
        static void Add(Animation player,AnimationClip take,string name,int first,int last)
        {
            player.AddClip(take,name,first,last); player[name].wrapMode=WrapMode.Loop;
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
            // First set starts twenty seconds after entering the lobby.
            float bar=Mathf.Repeat(clock+60,80);
            if(bar<1 && lastBar!=Mathf.FloorToInt((clock+60)/80))
            {
                lastBar=Mathf.FloorToInt((clock+60)/80);
                performing=true;
                for(int i=1;i<=3;i++) performing &= actors[i]!=null && (actors[i].Body.position-actors[i].Home).sqrMagnitude<.002f;
            }
            if(bar>=14.624f)performing=false;
            for(int i=0;i<actors.Length;i++)
            {
                var a=actors[i]; if(a==null)continue;
                if(i>=1 && i<=3)
                {
                    if(bar>=72 || performing)
                    {
                        if(Walk(a,a.Home,.88f))continue;
                        a.Body.MoveRotation(Quaternion.RotateTowards(a.Body.rotation,a.Facing,230*Time.fixedDeltaTime));
                        Play(a,performing?"Perform":"Ready"); a.Until=clock+1; a.Destination=a.Home;continue;
                    }
                    if(Walk(a,a.Destination,.53f))continue;
                    Play(a,"Idle");
                    if(clock>=a.Until){a.Destination=a.Home+Offset(Range(-.42f,.42f),Range(-.4f,1.1f)); a.Until=clock+Range(4,7);}
                }
                else if(i==0)Play(a,Mathf.Repeat(clock,19)>12?"Perform":"Idle");
                else if(i==4)Play(a,Mathf.Repeat(clock,13)>11?"Accent":"Idle");
                else
                {
                    if(Walk(a,a.Destination,i==6?.62f:.47f))continue;
                    Play(a,i==6?"Perform":"Idle");
                    if(clock<a.Until)continue;
                    a.Destination=a.Home+(i==6?Offset(Range(-2,1.5f),Range(.1f,2.8f)):Offset(Range(-.32f,.25f),Range(-.3f,2.9f)));
                    a.Until=clock+(a.Destination-a.Body.position).magnitude/(i==6?.62f:.47f)+Range(4,10);
                }
            }
        }
    }
}
