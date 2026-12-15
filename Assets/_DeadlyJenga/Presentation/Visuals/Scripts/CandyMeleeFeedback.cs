using DeadlyJenga.CandyAudio;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.Presentation
{
    [DefaultExecutionOrder(351)]
    public sealed class CandyMeleeFeedback : MonoBehaviour
    {
        enum Shape { Thrust, Slash, Cleave, Punch, Teeth, Claws, Ember, DaggerPlayer, DaggerBlock, GloveRing, GloveWake }

        struct Strike
        {
            public LineRenderer line;
            public float start, duration, width, size;
            public int lane;
            public bool hit;
            public Shape shape;
            public Color color;
            public Vector3 point, axis, side, up;
        }

        const int Segments = 12;
        static readonly Color CyanClaws = new Color(.33f,.85f,1f);
        static readonly int ClawColor = Shader.PropertyToID("_BaseColor");
        static MaterialPropertyBlock clawTintProperties;

        internal static Color ClawTint(IMatchRuntime runtime,string actor)
        {
            if (runtime == null || string.IsNullOrEmpty(actor)) return CyanClaws;
            var participant = runtime.FindParticipantRoot(actor);
            var model = participant ? participant.Find("Visual - LaserClaws") : null;
            var blade = model ? model.GetComponentInChildren<MeshRenderer>() : null;
            if (!blade) return CyanClaws;
            clawTintProperties ??= new MaterialPropertyBlock();
            blade.GetPropertyBlock(clawTintProperties);
            return clawTintProperties.HasColor(ClawColor)
                ? clawTintProperties.GetColor(ClawColor) : CyanClaws;
        }
        readonly Strike[] strikes = new Strike[16];
        readonly CandyEquipmentActionCursor cursor = new CandyEquipmentActionCursor();
        IMatchRuntime runtime;
        bool lobby;
        Material ribbon, sparkMaterial, chipMaterial, gloveSparkMaterial;
        ParticleSystem swordSparks, candyChips;
        Mesh chipMesh;
        static readonly Color Garnet=new Color(.95f,.08f,.24f);
        static readonly Color PlayerPulse=new Color(.50f,.79f,1);
        static readonly Color BlockSpark=new Color(1,.58f,.19f);
        ParticleSystem gloveGlints;
        int next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Listen() => GameEvents.SessionStarted += host =>
        {
            if (!host.GetComponent<CandyMeleeFeedback>()) host.AddComponent<CandyMeleeFeedback>();
        };

        void Awake()
        {
            lobby = GetComponent<ILobbyControls>() != null;
            var shader = Resources.Load<Shader>("CandyOrdnance");
            if (!shader) shader = Resources.Load<Material>("CandyUtilityGlow")?.shader;
            if (!shader) { enabled = false; return; }
            ribbon = new Material(shader);
            if (ribbon.HasProperty("_Ribbon")) ribbon.SetFloat("_Ribbon", 1);
            sparkMaterial=new Material(shader);
            swordSparks=CreateSwordEmitter("Sword contact sparks",sparkMaterial,96,0);
            var sparkRenderer=swordSparks.GetComponent<ParticleSystemRenderer>();
            sparkRenderer.renderMode=ParticleSystemRenderMode.Stretch;
            sparkRenderer.lengthScale=2.2f;
            sparkRenderer.velocityScale=.085f;

            var chipShader=Shader.Find("Universal Render Pipeline/Particles/Lit");
            if(!chipShader)return;
            chipMaterial=new Material(chipShader);
            candyChips=CreateSwordEmitter("Sword candy chips",chipMaterial,80,.7f);
            var chipRenderer=candyChips.GetComponent<ParticleSystemRenderer>();
            chipRenderer.renderMode=ParticleSystemRenderMode.Mesh;
            chipRenderer.mesh=chipMesh=CreateChipMesh();
        }

        ParticleSystem CreateSwordEmitter(string name,Material material,int capacity,float gravity)
        {
            var root=new GameObject(name);
            root.transform.SetParent(transform,false);
            var emitter=root.AddComponent<ParticleSystem>();
            emitter.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=emitter.main;
            main.loop=false;
            main.playOnAwake=false;
            main.maxParticles=capacity;
            main.gravityModifier=gravity;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=emitter.emission;
            emission.enabled=false;
            var shape=emitter.shape;
            shape.enabled=false;
            var shrink=emitter.sizeOverLifetime;
            shrink.enabled=true;
            shrink.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,1,1,0));
            var renderer=root.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            return emitter;
        }

        static Mesh CreateChipMesh()
        {
            var points=new[]{new Vector3(-.48f,-.25f,-.30f),new Vector3(.52f,-.20f,-.22f),
                new Vector3(.13f,-.17f,.43f),new Vector3(-.10f,.62f,.04f)};
            var corners=new[]{0,1,2,0,3,1,1,3,2,2,3,0};
            var vertices=new Vector3[corners.Length];
            var triangles=new int[corners.Length];
            for(int i=0;i<corners.Length;i++){vertices[i]=points[corners[i]];triangles[i]=i;}
            var mesh=new Mesh{name="Pink candy chip facets",vertices=vertices,triangles=triangles};
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        void Update()
        {
            var match = lobby ? null : MatchRuntime.Current;
            if (!ReferenceEquals(runtime, match))
            {
                runtime = match;
                cursor.Baseline(runtime?.Frame);
                foreach (var strike in strikes)
                    if (strike.line) strike.line.enabled = false;
                if (gloveGlints) gloveGlints.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            cursor.Read(runtime?.Frame, Present);
            foreach (var strike in strikes)
            {
                if (!strike.line || !strike.line.enabled) continue;
                float t = (Time.time - strike.start) / strike.duration;
                if (t >= 1) { strike.line.enabled = false; continue; }
                Paint(strike, t);
            }
        }

        internal void Present(EquipmentActionFrame shot)
        {
            if(shot.kind==EquipmentKind.Dagger&&shot.action is (EquipmentAction.Shot or EquipmentAction.Impact))
            {
                PresentDagger(shot);
                return;
            }
            if (shot.kind == EquipmentKind.LaserAxe) return; // Authored lightning is owned by CandyArsenalEffects.
            var spec = EquipmentSpecifications.Get(shot.kind);
            bool bash = shot.action == EquipmentAction.Bash;
            bool sword = !bash && shot.kind == EquipmentKind.MurderSword;
            bool candy = shot.kind >= EquipmentKind.MacaronMaul && shot.kind <= EquipmentKind.HoneyHavoc;
            if (candy && shot.action == EquipmentAction.Impact)
            {
                if (!CandyWeaponImpacts.VisibleToAnyCamera(shot.position,45)) return;
                var facing = runtime?.FindActor(shot.actor)?.ViewPose.rotation ?? Quaternion.identity;
                bool player = Physics.CheckSphere(shot.position,.12f,1<<Layers.Survivor,QueryTriggerInteraction.Collide);
                Color tint = BrawlTint(shot.kind);
                EmitGloveGlints(shot.position, facing*Vector3.forward, facing*Vector3.right, facing*Vector3.up,
                    player ? Color.Lerp(tint,Color.white,.37f) : tint);
                return;
            }
            if (!bash && (shot.action != EquipmentAction.Shot || !spec.melee || shot.shotgun)) return;
            var camera = Services.Session?.ActiveCamera;
            if (!camera || (camera.transform.position - shot.position).sqrMagnitude > 45 * 45) return;

            bool hasEndpoint = shot.endpoints != null && shot.endpoints.Length > 0;
            var travel = hasEndpoint ? shot.endpoints[0] - shot.position : Vector3.zero;
            bool hit = hasEndpoint && (bash || travel.magnitude < spec.range - .015f);
            var owner=runtime?.FindActor(shot.actor);
            var forward=(owner?.ViewPose.rotation??camera.transform.rotation)*Vector3.forward;
            if(sword)hit=hasEndpoint && travel.sqrMagnitude>.0001f && travel.magnitude<1.385f;
            var axis = travel.sqrMagnitude > .0001f ? travel.normalized : forward;
            bool avatarContact=false;
            CandyWeaponImpacts.SurfaceContact surface=default;
            if(sword && hasEndpoint && travel.sqrMagnitude>.0001f)
            {
                var state=(runtime as IEquipmentRuntime)?.EquipmentFor(shot.actor);
                bool embedded=state?.embedRemaining>0 && !string.IsNullOrEmpty(state.embeddedVictim)
                    && (state.embeddedPoint-shot.endpoints[0]).sqrMagnitude<.12f*.12f;
                avatarContact=embedded || hit && Physics.CheckSphere(shot.endpoints[0],.12f,
                    1<<Layers.Survivor,QueryTriggerInteraction.Collide);
                if(!avatarContact && hit)
                    CandyWeaponImpacts.TryContact(shot.endpoints[0],axis,out surface,.16f);
                hit=avatarContact || surface.anchor;
            }
            var side = Vector3.Cross(Vector3.up, axis);
            if (side.sqrMagnitude < .01f) side = Vector3.Cross(Vector3.forward, axis);
            side.Normalize();
            var up = Vector3.Cross(axis, side).normalized;

            var profile = shot.kind switch
            {
                EquipmentKind.MurderSword => (Shape.Slash, Garnet, .22f, .083f, .66f),
                EquipmentKind.BoxingGlove => (Shape.Punch, new Color(1f, .76f, .24f), .24f, .11f, .51f),
                EquipmentKind.MacaronMaul => (Shape.Punch, BrawlTint(shot.kind), .31f, .14f, .68f),
                EquipmentKind.GlazeChain => (Shape.Slash, BrawlTint(shot.kind), .34f, .066f, .78f),
                EquipmentKind.GeodePop => (Shape.Teeth, BrawlTint(shot.kind), .26f, .054f, .53f),
                EquipmentKind.FudgeTwins => (Shape.Claws, BrawlTint(shot.kind), .17f, .042f, .4f),
                EquipmentKind.BearKnuckles => (Shape.GloveRing, BrawlTint(shot.kind), .19f, .045f, .36f),
                EquipmentKind.HoneyHavoc => (Shape.Slash, BrawlTint(shot.kind), .32f, .093f, .57f),
                EquipmentKind.BarbedBat => (Shape.Slash, new Color(1f, .48f, .13f), .26f, .11f, .64f),
                EquipmentKind.SawStaff => (Shape.Teeth, new Color(1f, .84f, .35f), .34f, .045f, .44f),
                EquipmentKind.Chainsaw => (Shape.Teeth, new Color(1f, .39f, .09f), .30f, .065f, .37f),
                EquipmentKind.LaserClaws => (Shape.Claws, ClawTint(runtime,shot.actor), .23f, .036f, .38f),
                _ => (Shape.Ember, new Color(1f, .29f, .055f), .36f, .075f, .36f)
            };
            bool glove = shot.kind == EquipmentKind.BoxingGlove && !bash;
            if (bash) profile = (Shape.Punch, new Color(1, .82f, .44f), .22f, .075f, .29f);
            var point = hit ? shot.endpoints[0] : shot.position + axis * (bash ? .65f : spec.range * .58f);
            if(sword && hit)SwordContact(point,axis,side,up,avatarContact,surface);
            int lanes = glove && !hit ? 4 : profile.Item1 == Shape.Claws ? 3 : hit && !sword ? 2 : 1;
            if (glove)
            {
                profile = (Shape.GloveRing, new Color(1f, .69f, .21f), hit ? .24f : .19f, hit ? .039f : .027f, .34f);
                if (hit) EmitGloveGlints(point, axis, side, up);
            }
            for(int lane=0;lane<lanes;lane++)
                SpawnStrike(glove && !hit && lane>0 ? Shape.GloveWake : profile.Item1,profile.Item2,point,axis,side,up,hit,lane,
                    profile.Item3,profile.Item4,profile.Item5,glove ? (!hit && lane>0 ? "Boxing Glove air streak" : "Boxing Glove gold ring") : "Visual - melee strike");
        }

        void PresentDagger(EquipmentActionFrame action)
        {
            if(action.remaining<.55f||!CandyWeaponImpacts.VisibleToAnyCamera(action.position,45))return;
            var actor=runtime.FindActor(action.actor);
            var tint=actor?.Color??Color.white;
            var forward=(actor?.ViewPose.rotation??Quaternion.identity)*Vector3.forward;
            bool impact=action.action==EquipmentAction.Impact;
            var offset=action.endpoints!=null&&action.endpoints.Length>0?
                action.endpoints[0]-action.position:Vector3.zero;
            var axis=offset.sqrMagnitude>.0001f?offset.normalized:forward;
            var point=action.position;
            var shape=Shape.Thrust;
            int lanes=1;
            string name="Visual - dagger trail";
            if(impact)
            {
                bool solid=CandyWeaponImpacts.TryContact(point,axis,out var surface,.23f);
                if(solid)
                {
                    var frame=surface.anchor.localToWorldMatrix*surface.localFrame;
                    point=surface.Position;
                    axis=((Vector3)frame.GetColumn(2)).normalized;
                }
                else axis=-axis;
                shape=solid?Shape.DaggerBlock:Shape.DaggerPlayer;
                name=solid?"Visual - dagger block sparks":"Visual - dagger player sparks";
                lanes=solid?6:4;
            }
            else
            {
                point+=axis*Mathf.Min(offset.magnitude,.70f);
                tint=Color.Lerp(tint,Color.white,.18f);
            }
            var side=Vector3.Cross(Vector3.up,axis);
            if(side.sqrMagnitude<.01f)side=Vector3.Cross(Vector3.forward,axis);
            side.Normalize();
            var up=Vector3.Cross(axis,side);
            for(int lane=0;lane<lanes;lane++)
                SpawnStrike(shape,tint,point,axis,side,up,impact,lane,
                    impact?.24f:.17f,impact?.022f:.030f,impact?.30f:.35f,name);
        }

        void SpawnStrike(Shape shape,Color color,Vector3 point,Vector3 axis,Vector3 side,Vector3 up,
            bool hit,int lane,float duration,float width,float size,string name)
        {
            var line=strikes[next].line;
            if(!line)
            {
                var go=new GameObject(name);
                go.transform.SetParent(transform,false);
                line=go.AddComponent<LineRenderer>();
                line.sharedMaterial=ribbon;
                line.positionCount=Segments;
                line.shadowCastingMode=ShadowCastingMode.Off;
                line.receiveShadows=false;
            }
            line.gameObject.name=name;
            line.enabled=true;
            strikes[next]=new Strike
            {
                line=line,start=Time.time,duration=duration,color=color,width=width,size=size,
                shape=shape,hit=hit,axis=axis,side=side,up=up,point=point,lane=lane
            };
            next=(next+1)%strikes.Length;
        }

        void SwordContact(Vector3 point,Vector3 axis,Vector3 side,Vector3 up,
            bool avatar,CandyWeaponImpacts.SurfaceContact surface)
        {
            if(!swordSparks)return;
            if(swordSparks.isStopped)swordSparks.Play();
            var color=avatar?PlayerPulse:BlockSpark;
            for(int i=0;i<9;i++)
            {
                float angle=i*2.39996f;
                var direction=side*Mathf.Cos(angle)+up*Mathf.Sin(angle)-axis*.42f;
                swordSparks.Emit(new ParticleSystem.EmitParams
                {
                    position=point-axis*.024f,velocity=direction*(1.7f+i*.29f),
                    startColor=i%3==0?Color.Lerp(color,Color.white,.6f):color,
                    startSize=i==0?.18f:.072f,startLifetime=.095f+i*.007f
                },1);
            }

            if(avatar || !candyChips || !surface.anchor || surface.layer!=Layers.Block)return;
            if(candyChips.isStopped)candyChips.Play();
            var frame=surface.anchor.localToWorldMatrix*surface.localFrame;
            var rotation=Quaternion.LookRotation((Vector3)frame.GetColumn(2));
            for(int i=0;i<8;i++)
            {
                float angle=i*2.39996f;
                var velocity=rotation*new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),.74f)*(1.45f+i*.22f);
                candyChips.Emit(new ParticleSystem.EmitParams
                {
                    position=surface.Position,velocity=velocity,rotation=i*53,
                    startColor=i%3==0?new Color(.96f,.57f,.69f):new Color(.80f,.24f,.40f),
                    startSize=.045f+i%3*.013f,startLifetime=.22f+i*.018f
                },1);
            }
        }

        static void Paint(Strike strike, float t)
        {
            float fade = (1 - t) * (strike.hit ? 1 : .62f);
            var color = strike.shape == Shape.Claws
                ? Color.Lerp(strike.color,Color.white,.19f) : strike.color;
            color.a = fade;
            strike.line.startColor = color;
            strike.line.endColor = new Color(color.r, color.g, color.b, fade * .22f);
            strike.line.widthMultiplier = strike.width * (.95f - .70f * t);

            if (strike.shape == Shape.GloveRing || strike.shape == Shape.GloveWake)
            {
                PaintGlove(strike, t);
                return;
            }

            for (int i = 0; i < Segments; i++)
            {
                float u = i / (Segments - 1f);
                float arc = Mathf.Lerp(-1.15f, 1.15f, u);
                float orbit = u * 2 * Mathf.PI;
                float radius = strike.size * Mathf.Lerp(.44f, 1, t);
                float sparkAngle=strike.lane*2.39996f;
                var spark=(strike.side*Mathf.Cos(sparkAngle)+strike.up*Mathf.Sin(sparkAngle));
                Vector3 offset = strike.shape switch
                {
                    Shape.DaggerBlock => (spark+strike.axis*.32f)*radius*(t*.77f+u*.38f)+Vector3.down*(.060f*t*t),
                    Shape.DaggerPlayer => (spark*.64f+strike.axis*.52f)*radius*(t*.59f+u*.41f),
                    Shape.Thrust => strike.axis * Mathf.Lerp(-radius * 1.5f, radius * .23f, u),
                    Shape.Punch => (strike.side * Mathf.Cos(orbit) + strike.up * Mathf.Sin(orbit)) * radius,
                    Shape.Cleave => strike.up * (Mathf.Sin(arc) * radius) + strike.axis * ((Mathf.Cos(arc) - 1) * radius),
                    Shape.Teeth => (strike.side * Mathf.Cos(orbit) + strike.up * Mathf.Sin(orbit)) * radius * (i % 2 == 0 ? .72f : 1),
                    Shape.Claws => strike.side * ((strike.lane - 1) * .13f + (u - .5f) * radius) +
                        strike.up * ((.5f - u) * radius) + strike.axis * ((Mathf.Sin(u * Mathf.PI) - 1) * radius),
                    Shape.Ember => (strike.side * Mathf.Cos(orbit) + strike.up * Mathf.Sin(orbit)) * radius + strike.up * (u * radius + t * .28f),
                    _ => strike.side * (Mathf.Sin(arc) * radius) + strike.axis * ((Mathf.Cos(arc) - 1) * radius)
                };
                if (strike.lane == 1 && strike.shape is not (Shape.Claws or Shape.DaggerBlock or Shape.DaggerPlayer))
                    offset = offset * .64f + strike.axis * (.12f * t) + strike.up * (.09f + .16f * t);
                strike.line.SetPosition(i, strike.point + offset);
            }
        }

        static void PaintGlove(Strike strike, float t)
        {
            bool wake = strike.shape == Shape.GloveWake;
            bool inner = strike.hit && strike.lane==1;
            float ring = strike.size * Mathf.Lerp(.45f, 1f, t) * (inner ? .65f : 1f);
            float alpha = (1-t) * (wake ? .31f : inner ? .59f : strike.hit ? 1f : .52f);
            var color = new Color(strike.color.r, strike.color.g, strike.color.b, alpha);
            strike.line.startColor = color;
            strike.line.endColor = new Color(color.r,color.g,color.b,alpha*.24f);
            strike.line.widthMultiplier = strike.width * Mathf.Lerp(wake ? .37f : .86f, .10f, t);
            float angle = strike.lane * Mathf.PI * 2 / 3;
            for (int i=0; i<Segments; i++)
            {
                float u = i / (Segments-1f);
                var offset = wake
                    ? (strike.side*Mathf.Cos(angle)+strike.up*Mathf.Sin(angle))*.18f + strike.axis*Mathf.Lerp(-.71f,-.40f,u)
                    : (strike.side*Mathf.Cos(u*2*Mathf.PI)+strike.up*Mathf.Sin(u*2*Mathf.PI))*ring;
                float drift = strike.hit ? -.023f : t*.13f;
                strike.line.SetPosition(i,strike.point+offset+strike.axis*(inner ? drift-.047f : drift));
            }
        }

        static Color BrawlTint(EquipmentKind kind) => kind switch
        {
            EquipmentKind.MacaronMaul => new Color(1f,.52f,.78f),
            EquipmentKind.GlazeChain => new Color(1f,.27f,.48f),
            EquipmentKind.GeodePop => new Color(.58f,.39f,1f),
            EquipmentKind.FudgeTwins => new Color(.97f,.57f,.31f),
            EquipmentKind.BearKnuckles => new Color(1f,.32f,.09f),
            _ => new Color(1f,.74f,.06f)
        };

        void EmitGloveGlints(Vector3 point, Vector3 direction, Vector3 side, Vector3 up, Color? accent = null)
        {
            if (!gloveGlints)
            {
                var emitter = new GameObject("Pooled Boxing Glove contact glints");
                emitter.transform.SetParent(transform,false);
                gloveGlints = emitter.AddComponent<ParticleSystem>();
                gloveGlints.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = gloveGlints.main;
                main.loop=false;
                main.playOnAwake=false;
                main.maxParticles=96;
                main.simulationSpace=ParticleSystemSimulationSpace.World;
                main.gravityModifier=.22f;
                var emission=gloveGlints.emission; emission.enabled=false;
                var shape=gloveGlints.shape; shape.enabled=false;
                gloveSparkMaterial=new Material(ribbon);
                if (gloveSparkMaterial.HasProperty("_Ribbon")) gloveSparkMaterial.SetFloat("_Ribbon",0);
                var renderer=emitter.GetComponent<ParticleSystemRenderer>();
                renderer.sharedMaterial=gloveSparkMaterial;
                renderer.renderMode=ParticleSystemRenderMode.Stretch;
                renderer.lengthScale=1.35f;
                renderer.velocityScale=.12f;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
            }
            if (gloveGlints.isStopped) gloveGlints.Play();
            for (int i=0; i<9; i++)
            {
                float angle=i*2.39996f;
                var radial=side*Mathf.Cos(angle)+up*Mathf.Sin(angle);
                gloveGlints.Emit(new ParticleSystem.EmitParams
                {
                    position=point-direction*.027f+radial*.03f,
                    velocity=radial*(1.4f+i*.23f)-direction*(.42f+i*.047f),
                    startColor=accent.HasValue ? Color.Lerp(accent.Value,Color.white,i%3==0 ? .6f : 0) : i%3==0 ? new Color(1,.86f,.53f) : new Color(1,.63f,.19f),
                    startSize=.032f+i*.002f,
                    startLifetime=.088f+i*.008f
                },1);
            }
        }

        void OnDisable()
        {
            foreach (var strike in strikes)
                if (strike.line) strike.line.enabled=false;
            if (gloveGlints) gloveGlints.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void OnDestroy()
        {
            if (ribbon) Destroy(ribbon);
            if (sparkMaterial) Destroy(sparkMaterial);
            if (chipMaterial) Destroy(chipMaterial);
            if (chipMesh) Destroy(chipMesh);
            if (gloveSparkMaterial) Destroy(gloveSparkMaterial);
        }
    }
}
