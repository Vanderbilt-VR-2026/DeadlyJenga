using Unity.Profiling;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.UI;
using DeadlyJenga.CandyArt;

namespace DeadlyJenga.Presentation
{
    [DefaultExecutionOrder(650)]
    public sealed class CandyMatchVisuals : MonoBehaviour
    {
        sealed class Look
        {
            public Renderer renderer;
            public Material[] originals, health;
            public readonly MaterialPropertyBlock originalProps = new();
            public MaterialPropertyBlock[] originalSlots;
        }
        readonly Dictionary<string,List<Look>> looks=new Dictionary<string,List<Look>>();
        readonly Dictionary<string,float> displayedHealth=new Dictionary<string,float>();
        MaterialPropertyBlock props;
        static readonly int HealthId=Shader.PropertyToID("_Health"), RecoveringId=Shader.PropertyToID("_Recovering"), SinkId=Shader.PropertyToID("_Sink"), BottomId=Shader.PropertyToID("_Bottom"), TopId=Shader.PropertyToID("_Top"), MeltId=Shader.PropertyToID("_MeltStart");
        static readonly Unity.Profiling.ProfilerMarker HealthMarker=new("DJ.Visual.Health");
        Shader healthShader;Material healthMaterial;float scanAt,transitionAt=-100,sinkCurtain;bool curtainStereo;Color transitionColor=Color.white;Image curtain;Canvas canvas;Camera view;Material liquid;bool viewVR;
        bool wasOutage;string skin="";int winner=-2;readonly Dictionary<Renderer,MaterialPropertyBlock> winnerOriginal=new Dictionary<Renderer,MaterialPropertyBlock>();
        readonly Dictionary<Renderer,Material> blockOriginals=new Dictionary<Renderer,Material>();readonly Dictionary<(Material,string),Material> teamMaterials=new Dictionary<(Material,string),Material>();int claimRevision=-1;
        readonly List<string> staleLooks=new List<string>();CandyEnvironment[] environments;float environmentAt;
        readonly Dictionary<Renderer,MaterialPropertyBlock> handOriginals=new Dictionary<Renderer,MaterialPropertyBlock>();readonly HashSet<Renderer> activeHands=new HashSet<Renderer>();readonly List<Renderer> oldHands=new List<Renderer>();
        readonly HashSet<string> melting=new HashSet<string>();readonly HashSet<Renderer> hidden=new HashSet<Renderer>();
        readonly HashSet<string> hiddenPlayers=new HashSet<string>();static readonly List<Renderer> rendererBuffer=new List<Renderer>();
        IMatchRuntime splatRuntime;bool splatNotified;int splatDeaths;
        void OnEnable(){props=new MaterialPropertyBlock();healthShader=Resources.Load<Shader>("CandyScenery/CandyAvatarHealth");if(healthShader&&!healthMaterial){healthMaterial=new Material(healthShader);healthMaterial.enableInstancing=true;healthMaterial.SetFloat("_Smoothness",.8f);}GameEvents.Eliminated+=Eliminated;}
        // Q83: no full-screen wash at round end. The curtain shader tinted it pink-red; GAME OVER marks the end.
        void OnDisable(){GameEvents.Eliminated-=Eliminated;RestoreHandTints();RestoreLooks();RestoreWinner();RestoreBlocks();foreach(var r in hidden)if(r)r.forceRenderingOff=false;hidden.Clear();hiddenPlayers.Clear();melting.Clear();if(canvas)canvas.enabled=false;}
        void Update()
        {
            var runtime=MatchRuntime.Current;if(runtime?.Frame==null){if(canvas)canvas.enabled=false;return;}var f=runtime.Frame;
            ObserveLocalLife(runtime,f);
            if(skin!=f.rules.environmentSkin){skin=f.rules.environmentSkin;CandySceneSkins.Select(SkinIndex(skin));}
            bool outage=false;foreach(var hazard in DisasterStates.Active){var state=hazard.Capture();if(state!=null&&state.warning<=0&&state.kind=="PowerOutage"&&f.phase!=RoundPhase.Victory&&f.phase!=RoundPhase.Results){outage=true;break;}}
            bool restoringOutage=wasOutage&&!outage;
            if(outage&&!wasOutage)RestoreLooks();
            wasOutage=outage;
            if(!outage&&!restoringOutage)Health(runtime,f);
            if(Time.unscaledTime>=scanAt&&!restoringOutage){scanAt=Time.unscaledTime+.2f;Deaths(runtime,f);TeamHands(runtime,f);if(!outage){Winner(f);if(f.phase!=RoundPhase.Victory)Claims(f);}else claimRevision=-1;}
            Transition(f);
            if(Time.unscaledTime>=environmentAt){environmentAt=Time.unscaledTime+1;environments=FindObjectsByType<CandyEnvironment>(FindObjectsSortMode.None);}
            if(f.phase==RoundPhase.Victory&&f.winnerTeam>=0)foreach(var team in f.teams)if(team.id==f.winnerTeam)foreach(var env in environments??System.Array.Empty<CandyEnvironment>())if(env&&env.waterRenderer)Tint(env.waterRenderer,team.color);
        }
        public static int SkinIndex(string value)
        {string s=(value??"").ToLowerInvariant();return s.Contains("night")?1:s.Contains("sunset")?2:s.Contains("volcan")||s.Contains("lava")?3:s.Contains("cloud")||s=="sky"?4:s.Contains("desert")?5:s.Contains("ice")?6:0;}
        void TeamHands(IMatchRuntime runtime,MatchFrame frame)
        {
            activeHands.Clear();
            foreach(var player in frame.players)
            {
                if(player.role!="hand")continue;var root=runtime.FindParticipantRoot(player.id);if(!root)continue;
                bool spirit=false;foreach(var component in root.GetComponentsInChildren<MonoBehaviour>(true))if(component is ISeaSpiritView waterView&&waterView.Active){spirit=true;break;}if(spirit)continue;
                Color color=player.color;foreach(var team in frame.teams)if(team.id==player.team){color=team.color;break;}
                TintHandTree(root,color);
                foreach(var component in root.GetComponentsInChildren<MonoBehaviour>(true))if(component is IFlyingState flyer&&flyer.ContactBodies!=null&&flyer.ContactBodies.Count>0&&flyer.ContactBodies[0])
                {var palm=flyer.ContactBodies[0].transform;TintHandTree(palm.parent?palm.parent:palm,color);}
            }
            oldHands.Clear();foreach(var pair in handOriginals)if(!pair.Key||!activeHands.Contains(pair.Key))oldHands.Add(pair.Key);
            foreach(var renderer in oldHands){if(renderer)renderer.SetPropertyBlock(handOriginals[renderer]);handOriginals.Remove(renderer);}
        }
        void TintHandTree(Transform root,Color color)
        {
            foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if(!(renderer is MeshRenderer)&&!(renderer is SkinnedMeshRenderer))continue;activeHands.Add(renderer);
                if(!handOriginals.ContainsKey(renderer)){var saved=new MaterialPropertyBlock();renderer.GetPropertyBlock(saved);handOriginals[renderer]=saved;}
                renderer.GetPropertyBlock(props);props.SetColor("_BaseColor",color);props.SetColor("_Color",color);renderer.SetPropertyBlock(props);
            }
        }
        void RestoreHandTints(){foreach(var pair in handOriginals)if(pair.Key)pair.Key.SetPropertyBlock(pair.Value);handOriginals.Clear();}
        static void ReadSink(IMatchRuntime runtime, GameObject actor, out bool sinking, out float progress)
        {
            if (runtime is IActorSinkState state)
            {
                state.GetSinkState(actor, out sinking, out progress);
                return;
            }
            var rules = runtime.RulesFor(actor);
            sinking = rules.sinking;
            progress = rules.sinkProgress;
        }

        void Health(IMatchRuntime runtime,MatchFrame f)
        {
            using var measurement=HealthMarker.Auto();
            staleLooks.Clear();foreach(var pair in looks)if(runtime.FindActor(pair.Key)?.Visual==null)staleLooks.Add(pair.Key);foreach(var id in staleLooks){ReleaseLooks(looks[id]);looks.Remove(id);displayedHealth.Remove(id);}
            if (!f.rules.healthEnabled)
            {
                bool sinking = false;
                foreach (var player in f.players)
                {
                    var actor = runtime.FindActor(player.id);
                    if (actor == null) continue;
                    ReadSink(runtime, actor.gameObject, out sinking, out _);
                    if (sinking) break;
                }
                if (!sinking) { RestoreLooks(); return; }
            }
            if(!healthShader)return;
            foreach(var p in f.players)
            {
                var actor=runtime.FindActor(p.id);if(actor?.Visual==null)continue;
                if(looks.TryGetValue(p.id,out var cached)&&cached.Exists(l=>!l.renderer)){ReleaseLooks(cached);looks.Remove(p.id);}
                if(!looks.TryGetValue(p.id,out var list))
                {
                    list=new List<Look>();foreach(var r in actor.Visual.GetComponentsInChildren<Renderer>())
                    {
                        if(!(r is MeshRenderer)&&!(r is SkinnedMeshRenderer))continue;
                        var look = new Look { renderer = r };
                        ApplyHealthSurface(look);
                        list.Add(look);
                    }
                    looks[p.id]=list;
                }
                foreach (var look in list)
                    if (look.renderer && look.health.Length > 0 && look.renderer.sharedMaterial != healthMaterial)
                        ApplyHealthSurface(look);
                float target=f.rules.healthEnabled?Mathf.Clamp01(p.health):1;
                float shown=displayedHealth.TryGetValue(p.id,out var previous)?Mathf.Lerp(previous,target,1-Mathf.Exp(-24*Time.unscaledDeltaTime)):target;
                if(Mathf.Abs(shown-target)<.001f)shown=target;displayedHealth[p.id]=shown;
                float bottom=actor.transform.position.y,top=Mathf.Max(bottom+.1f,actor.ViewPose.position.y);
                float recovering=target>previous+.0001f?1:0;
                ReadSink(runtime, actor.gameObject, out _, out float sink);
                foreach(var look in list)if(look.renderer)
                {
                    UpdateHealthProperties(look.renderer, -1, shown, recovering, sink, bottom, top);
                    if (look.originalSlots == null) continue;
                    for (int slot = 0; slot < look.originalSlots.Length; slot++)
                        UpdateHealthProperties(look.renderer, slot, shown, recovering, sink, bottom, top);
                }
            }
        }
        void UpdateHealthProperties(Renderer renderer, int slot, float health, float recovering, float sink, float bottom, float top)
        {
            if (slot < 0) renderer.GetPropertyBlock(props);
            else renderer.GetPropertyBlock(props, slot);
            // Full, dry health does not need changing world-space bounds every frame.
            bool heightVisible = health < .9999f || sink > 0 || props.HasFloat(MeltId) && props.GetFloat(MeltId) >= 0;
            if (props.HasFloat(HealthId) && props.GetFloat(HealthId) == health && props.GetFloat(RecoveringId) == recovering &&
                props.GetFloat(SinkId) == sink && (!heightVisible || props.GetFloat(BottomId) == bottom && props.GetFloat(TopId) == top)) return;
            props.SetFloat(HealthId, health);
            props.SetFloat(RecoveringId, recovering);
            props.SetFloat(SinkId, sink);
            props.SetFloat(BottomId, bottom);
            props.SetFloat(TopId, top);
            if (slot < 0) renderer.SetPropertyBlock(props);
            else renderer.SetPropertyBlock(props, slot);
        }
        void RestoreLooks()
        {
            foreach(var list in looks.Values)ReleaseLooks(list);looks.Clear();displayedHealth.Clear();
        }
        void ApplyHealthSurface(Look look)
        {
            var renderer = look.renderer;
            look.originals = renderer.sharedMaterials;
            renderer.GetPropertyBlock(look.originalProps);
            int count = look.originals.Length;
            var firstSlot = new MaterialPropertyBlock();
            if (count > 0) renderer.GetPropertyBlock(firstSlot, 0);
            if (count > 1 || !firstSlot.isEmpty)
            {
                look.originalSlots = new MaterialPropertyBlock[count];
                for (int i = 0; i < count; i++)
                {
                    var saved = i == 0 ? firstSlot : new MaterialPropertyBlock();
                    if (i > 0) renderer.GetPropertyBlock(saved, i);
                    look.originalSlots[i] = saved;
                    bool indexed = !saved.isEmpty;
                    if (indexed) renderer.GetPropertyBlock(props, i);
                    else renderer.GetPropertyBlock(props);
                    PreserveSurface(look.originals[i], indexed ? saved : look.originalProps);
                    renderer.SetPropertyBlock(props, i);
                }
            }
            else
            {
                look.originalSlots = null;
                if (count > 0)
                {
                    renderer.GetPropertyBlock(props);
                    PreserveSurface(look.originals[0], look.originalProps);
                    renderer.SetPropertyBlock(props);
                }
            }
            if (look.health == null || look.health.Length != count)
            {
                look.health = new Material[count];
                for (int i = 0; i < count; i++) look.health[i] = healthMaterial;
            }
            renderer.sharedMaterials = look.health;
        }
        void PreserveSurface(Material source, MaterialPropertyBlock saved)
        {
            if (!source) return;
            props.SetFloat("_FruitGlaze", source.HasProperty("_FruitGlaze") ? source.GetFloat("_FruitGlaze") : 0);
            if (!saved.HasColor("_BaseColor") && source.HasProperty("_BaseColor"))
                props.SetColor("_BaseColor", source.GetColor("_BaseColor"));
            var map=saved.GetTexture("_BaseMap");if(!map&&source.HasProperty("_BaseMap"))map=source.GetTexture("_BaseMap");
            props.SetTexture("_BaseMap",map?map:Texture2D.whiteTexture);
            var scale=source.HasProperty("_BaseMap")?source.GetTextureScale("_BaseMap"):Vector2.one;var offset=source.HasProperty("_BaseMap")?source.GetTextureOffset("_BaseMap"):Vector2.zero;
            props.SetVector("_BaseMap_ST",saved.HasVector("_BaseMap_ST")?saved.GetVector("_BaseMap_ST"):new Vector4(scale.x,scale.y,offset.x,offset.y));
            var normal=saved.GetTexture("_BumpMap");if(!normal&&source.HasProperty("_BumpMap")&&source.IsKeywordEnabled("_NORMALMAP"))normal=source.GetTexture("_BumpMap");
            if(normal)props.SetTexture("_BumpMap",normal);
            props.SetFloat("_BumpScale",normal?(saved.HasFloat("_BumpScale")?saved.GetFloat("_BumpScale"):source.HasProperty("_BumpScale")?source.GetFloat("_BumpScale"):1):0);
            foreach(var property in new[]{"_Smoothness","_Metallic","_CandyGlaze"})if(!saved.HasFloat(property)&&source.HasProperty(property))props.SetFloat(property,source.GetFloat(property));
            if(!saved.HasColor("_EmissionColor")&&source.HasProperty("_EmissionColor"))props.SetColor("_EmissionColor",source.GetColor("_EmissionColor"));
        }
        void ReleaseLooks(List<Look> list)
        {
            foreach(var l in list)if(l.renderer && l.renderer.sharedMaterial == healthMaterial)
            {
                l.renderer.GetPropertyBlock(props);
                // Wardrobe and team colors may change while the health overlay is active.
                foreach(var property in new[]{"_BaseColor","_Color","_EmissionColor"})if(props.HasColor(property))l.originalProps.SetColor(property,props.GetColor(property));
                foreach(var property in new[]{"_Smoothness","_Metallic"})if(props.HasFloat(property))l.originalProps.SetFloat(property,props.GetFloat(property));
                l.renderer.sharedMaterials=l.originals;l.renderer.SetPropertyBlock(l.originalProps);
                if (l.originalSlots == null) continue;
                for (int slot = 0; slot < l.originalSlots.Length; slot++)
                    l.renderer.SetPropertyBlock(l.originalSlots[slot], slot);
            }
        }
        void Winner(MatchFrame f)
        {
            int team=f.phase==RoundPhase.Victory?f.winnerTeam:-2;if(team==winner)return;
            if(team>=0)foreach(var effect in FindObjectsByType<CandyDisasterVisuals>(FindObjectsSortMode.None))effect.ReleaseFireSurfaces();
            RestoreWinner();winner=team;if(team<0){RestoreBlocks();claimRevision=-1;return;}
            Color c=Color.white;foreach(var t in f.teams)if(t.id==team)c=t.color;
            var world=Services.World;if(world!=null)foreach(var b in world.Blocks)
            {var visual=b?b.GetComponent<IClimbable>()?.Visual:null;if(visual)foreach(var r in visual.GetComponentsInChildren<Renderer>())BlockTint(r,c);}
            foreach(var env in FindObjectsByType<CandyEnvironment>(FindObjectsSortMode.None))if(env.waterRenderer)Tint(env.waterRenderer,c);
        }
        void Tint(Renderer renderer,Color color)
        {if(!winnerOriginal.ContainsKey(renderer)){var saved=new MaterialPropertyBlock();renderer.GetPropertyBlock(saved);winnerOriginal[renderer]=saved;}renderer.GetPropertyBlock(props);props.SetColor("_BaseColor",color);props.SetColor("_Color",color);props.SetColor("_Accent",color);props.SetColor("_Shallow",color);props.SetColor("_Deep",color*.65f);renderer.SetPropertyBlock(props);}
        void RestoreWinner(){foreach(var pair in winnerOriginal)if(pair.Key)pair.Key.SetPropertyBlock(pair.Value);winnerOriginal.Clear();winner=-2;}
        void Claims(MatchFrame f)
        {
            if(f.phase==RoundPhase.Victory)return;
            if(f.rules.mode!=GameModeKind.BlockControl){RestoreBlocks();return;}
            if(claimRevision==f.revision)return;claimRevision=f.revision;var world=Services.World;if(world==null)return;
            var owners=new int[world.Blocks.Count];for(int i=0;i<owners.Length;i++)owners[i]=-1;foreach(var claim in f.claims)if(claim.block>=0&&claim.block<owners.Length)owners[claim.block]=claim.owner;
            for(int i=0;i<owners.Length;i++)
            {
                Color c=Color.white;foreach(var t in f.teams)if(t.id==owners[i]){c=t.color;break;}
                var visual=world.Blocks[i]?world.Blocks[i].GetComponent<IClimbable>()?.Visual:null;if(visual)foreach(var r in visual.GetComponentsInChildren<Renderer>())BlockTint(r,c);
            }
        }
        void BlockTint(Renderer renderer,Color c)
        {
            if(!blockOriginals.TryGetValue(renderer,out var original)){original=renderer.sharedMaterial;blockOriginals[renderer]=original;}if(!original)return;
            var key=(original,ColorUtility.ToHtmlStringRGB(c));if(!teamMaterials.TryGetValue(key,out var material)){material=new Material(original);material.SetColor("_BaseColor",c);if(material.HasProperty("_Color"))material.SetColor("_Color",c);material.enableInstancing=true;teamMaterials[key]=material;}renderer.sharedMaterial=material;
        }
        void RestoreBlocks(){foreach(var pair in blockOriginals)if(pair.Key)pair.Key.sharedMaterial=pair.Value;blockOriginals.Clear();claimRevision=-1;}
        void ObserveLocalLife(IMatchRuntime runtime,MatchFrame frame)
        {
            if(!ReferenceEquals(Services.Session,GetComponent<ISessionInfo>()))return;
            if(!ReferenceEquals(splatRuntime,runtime)){splatRuntime=runtime;splatNotified=false;splatDeaths=0;}
            foreach(var player in frame.players)
                if(player.id==runtime.LocalActorId&&!player.dying&&player.alive){splatNotified=false;break;}
        }
        void Eliminated(GameObject who,GameObject source)
        {
            if(!ReferenceEquals(Services.Session,GetComponent<ISessionInfo>()))return;
            var actor=who?who.GetComponent<IModeActor>():null;if(actor==null)return;
            // Enemy NPCs are intentionally absent from the player frame and may already be inactive.
            if(who.GetComponent<IEnemyActor>() is IEnemyActor enemy&&enemy.IsEnemy){if(enemy.ArchetypeId=="longhand"||enemy.ArchetypeId=="gum-brute")CandyMayhemEnemyFinish.Splat(actor.Visual);else if(enemy.ArchetypeId=="mushroom")CandyMelt.Spawn(actor.Visual,actor.Color);else CandyEnemyHairball.Spawn(actor.Visual);return;}
            var local=Services.Session?.Player;
            if(actor.IsLocal&&NetworkActors.Alive(local)&&who==local.gameObject&&local.gameObject.GetComponent<IDamageable>()?.Health<=0&&MatchRuntime.Current?.Frame?.phase==RoundPhase.Playing)CandyDeathOverlay.ShowLocalDeath(actor.Color);
        }
        static readonly ProfilerMarker deathVisualsMarker=new ProfilerMarker("DJ.Death.Visuals");
        void Deaths(IMatchRuntime runtime,MatchFrame frame)
        {
            using var measurement=deathVisualsMarker.Auto();
            if(!ReferenceEquals(Services.Session,GetComponent<ISessionInfo>())||!ReferenceEquals(runtime,MatchRuntime.Current))return;
            foreach(var p in frame.players)
            {
                var actor=runtime.FindActor(p.id);if(actor?.Visual==null)continue;
                // A melting ghost is costly. When many die at once only a few get one; the rest just vanish.
                if(p.dying&&melting.Add(p.id)&&(p.id==runtime.LocalActorId||CandyMelt.HasRoom))CandyMelt.Spawn(actor.Visual,p.color,actor.transform.position.y);
                if(p.dying&&p.id==runtime.LocalActorId&&frame.phase==RoundPhase.Playing&&(!splatNotified||p.deaths>splatDeaths))
                {splatNotified=true;splatDeaths=p.deaths;CandyDeathOverlay.Show(p.color);}
                if(!p.dying&&p.alive)melting.Remove(p.id);
                bool gone=p.dying||!p.alive;
                // Living players with nothing hidden need no renderer search.
                if(gone)hiddenPlayers.Add(p.id);else if(!hiddenPlayers.Remove(p.id))continue;
                actor.Visual.GetComponentsInChildren(!gone,rendererBuffer);
                foreach(var r in rendererBuffer)
                {if(gone){r.forceRenderingOff=true;hidden.Add(r);}else if(hidden.Remove(r))r.forceRenderingOff=false;}
                rendererBuffer.Clear();
            }
        }
        void Transition(MatchFrame frame)
        {
            var session=Services.Session;if(session?.ActiveCamera==null){if(canvas)canvas.enabled=false;return;}
            if(!canvas)
            {
                var go=new GameObject("Visual - liquid respawn curtain",typeof(RectTransform),typeof(Canvas));go.transform.SetParent(transform,false);canvas=go.GetComponent<Canvas>();canvas.sortingOrder=100;
                var image=new GameObject("Candy liquid",typeof(RectTransform),typeof(Image));image.transform.SetParent(go.transform,false);curtain=image.GetComponent<Image>();curtain.raycastTarget=false;curtain.rectTransform.anchorMin=Vector2.zero;curtain.rectTransform.anchorMax=Vector2.one;curtain.rectTransform.offsetMin=curtain.rectTransform.offsetMax=Vector2.zero;
                var shader=Resources.Load<Shader>("CandyScenery/CandyLiquidCurtain");if(shader){liquid=new Material(shader);curtain.material=liquid;}
            }
            if(view!=session.ActiveCamera||viewVR!=session.IsVR)
            {view=session.ActiveCamera;viewVR=session.IsVR;var r=canvas.GetComponent<RectTransform>();if(session.IsVR){canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=view;r.SetParent(view.transform,false);r.localRotation=Quaternion.identity;r.localScale=Vector3.one;FitCurtain(r,view);}else{canvas.renderMode=RenderMode.ScreenSpaceOverlay;r.SetParent(transform,false);}}
            float age=Time.unscaledTime-transitionAt;float alpha=age<.3f?Mathf.SmoothStep(0,1,age/.3f):1-Mathf.SmoothStep(0,1,(age-.3f)/.9f);
            if (viewVR && curtainStereo != view.stereoEnabled)
                FitCurtain((RectTransform)canvas.transform, view);
            Color tint = transitionColor;
            bool tabletop = CandyTabletop.Current && CandyTabletop.Current.Enabled;
            var world = Services.World;
            if (world != null && view.transform.position.y < world.WaterHeight(view.transform.position) + .08f && !tabletop)
            {
                alpha = 1;
                tint = new Color(.025f,.48f,.65f);
            }
            float sandTarget = 0;
            var player = session.Player;
            if (frame.phase == RoundPhase.Playing && player != null && !player.InputSuspended && !tabletop &&
                !session.MenuOpen && !session.PlayingHand)
            {
                var movement = player.gameObject.GetComponent<IMovementState>();
                var sink = MatchRuntime.Current.RulesFor(player.gameObject);
                if (sink.sinking && movement?.Climbing != true && movement?.Vaulting != true)
                    sandTarget = Mathf.Lerp(.15f, .37f, Mathf.Clamp01(sink.sinkProgress));
            }
            sinkCurtain = Mathf.MoveTowards(sinkCurtain, sandTarget, Time.unscaledDeltaTime * (sandTarget > 0 ? .85f : 1.4f));
            bool sand = alpha < .001f && sinkCurtain > .001f && !session.MenuOpen && !tabletop && !session.PlayingHand &&
                frame.phase == RoundPhase.Playing;
            if (sand)
            {
                alpha = sinkCurtain;
                tint = new Color(.69f,.41f,.17f,.68f);
            }
            if (liquid)
            {
                liquid.SetFloat("_Progress", Mathf.Lerp(-.1f,1.1f,Mathf.Clamp01(alpha)));
                liquid.SetFloat("_Sand", sand ? 1 : 0);
                curtain.color = new Color(tint.r,tint.g,tint.b,sand ? tint.a : 1);
            }
            else curtain.color = new Color(tint.r,tint.g,tint.b,Mathf.Clamp01(alpha) * (sand ? .55f : 1));
            canvas.enabled = alpha > .001f || Shader.GetGlobalFloat("_CandyHeat") > .01f;
        }
        void FitCurtain(RectTransform plane, Camera camera)
        {
            curtainStereo = camera.stereoEnabled;
            float depth = camera.nearClipPlane + Mathf.Min(.12f, (camera.farClipPlane - camera.nearClipPlane) * .5f);
            Vector2 extent = Vector2.zero;
            for (int eye = 0; eye < (curtainStereo ? 2 : 1); eye++)
            {
                var projection = !curtainStereo ? Camera.MonoOrStereoscopicEye.Mono :
                    eye == 0 ? Camera.MonoOrStereoscopicEye.Left : Camera.MonoOrStereoscopicEye.Right;
                for (int corner = 0; corner < 4; corner++)
                {
                    var world = camera.ViewportToWorldPoint(new Vector3(corner & 1, corner >> 1, depth), projection);
                    var local = camera.transform.InverseTransformPoint(world);
                    extent = Vector2.Max(extent, new Vector2(Mathf.Abs(local.x), Mathf.Abs(local.y)));
                }
            }
            plane.localPosition = new Vector3(0, 0, depth);
            plane.sizeDelta = extent * 2.12f + Vector2.one * .01f;
        }

        void OnDestroy(){RestoreHandTints();RestoreLooks();RestoreWinner();RestoreBlocks();foreach(var r in hidden)if(r)r.forceRenderingOff=false;foreach(var m in teamMaterials.Values)if(m)Destroy(m);if(healthMaterial)Destroy(healthMaterial);if(liquid)Destroy(liquid);if(canvas)Destroy(canvas.gameObject);}
    }

    public sealed class CandyMelt : MonoBehaviour
    {
        public const float RagdollSeconds=1.4f, LiquefySeconds=4.5f, PuddleSeconds=1.25f, DrySeconds=2.75f;
        public const float Lifetime=RagdollSeconds+LiquefySeconds+PuddleSeconds+DrySeconds;
        float born,height,meltAt=-1,simulationTime;Vector3 meltCenter;VisualDeathRagdoll ragdoll;Transform puddle;readonly List<Material> owned=new List<Material>();readonly List<Mesh> meshes=new List<Mesh>();
        Collider puddleSurface;
        Vector3 puddleAnchor;
        Quaternion puddleRotation;
        Material puddleMaterial;
        Color puddleColor;
        Shader meltShader;
        readonly Dictionary<(Color,float,Texture,Vector4),Material> materials=new Dictionary<(Color,float,Texture,Vector4),Material>();
        public float Age=>Time.unscaledTime-born;
        public float MeltProgress=>meltAt<0?0:Mathf.SmoothStep(0,1,(Age-meltAt)/LiquefySeconds);
        public bool RagdollSettled=>ragdoll!=null&&ragdoll.Settled;
        public int RagdollConstraintCount=>ragdoll?.ConstraintCount??0;
        public Bounds SnapshotBounds {get;private set;}
        public Bounds SkinnedSnapshotBounds {get;private set;}
        public int SkinnedSnapshotVertices {get;private set;}
        public ulong SkinnedSnapshotIndices {get;private set;}
        public Bounds CurrentBodyBounds=>ragdoll!=null?ragdoll.Bounds:SnapshotBounds;
        // Each ghost copies meshes, skins them on the CPU and probes scenery for every joint.
        // A crowd dying together (a tornado through 100 bots) must not start one each.
        static int alive,ragdolling,lastSpawnFrame=-1;
        bool counted,countedRagdoll;
        public static int RagdollBudget=>Application.isMobilePlatform?4:10;
        public static bool HasRoom=>ragdolling<RagdollBudget&&alive<RagdollBudget*3&&lastSpawnFrame!=Time.frameCount;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCounts(){alive=ragdolling=0;lastSpawnFrame=-1;}
        void Awake(){counted=countedRagdoll=true;alive++;ragdolling++;lastSpawnFrame=Time.frameCount;}
        void EndRagdollCount(){if(countedRagdoll){countedRagdoll=false;ragdolling--;}}
        public static void Spawn(Transform visual,Color color)=>Spawn(visual,color,float.NaN);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static bool SuppressForProfiling {get;set;}
        public static int ProfileSpawnCount {get;private set;}
#endif
#if UNITY_EDITOR
        public static bool VerifyParallelDeformation { get; set; }
        public bool VerifiedParallelDeformation => ragdoll?.CheckedParallelDeformation == true;
#endif
        public bool UsedParallelDeformation => ragdoll?.UsedParallelDeformation == true;
        static readonly ProfilerMarker meltSpawnMarker=new ProfilerMarker("DJ.Death.MeltSpawn");
        public static void Spawn(Transform visual,Color color,float floor)
        {
            using var measurement=meltSpawnMarker.Auto();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if(SuppressForProfiling)return;
#endif
            if(!visual)return;
            var shader=Resources.Load<Shader>("CandyScenery/CandyDeathMelt");if(!shader)return;
            #if UNITY_EDITOR || DEVELOPMENT_BUILD
            ProfileSpawnCount++;
#endif
            var root=new GameObject("Visual - melting candy ghost");var driver=root.AddComponent<CandyMelt>();driver.born=Time.unscaledTime;
            var snapshots=new List<(Renderer renderer,Mesh mesh)>();Bounds bounds=default;bool found=false;
            foreach(var renderer in visual.GetComponentsInChildren<Renderer>(true))
            {
                if(!SnapshotRendererVisible(renderer,visual))continue;
                Mesh mesh=null;if(renderer is SkinnedMeshRenderer skinned){mesh=BakeSnapshot(skinned);if(mesh)driver.meshes.Add(mesh);}else if(renderer.TryGetComponent<MeshFilter>(out var filter))mesh=filter.sharedMesh;
                if(!mesh)continue;snapshots.Add((renderer,mesh));
                // Rig renderer bounds include a large animation safety margin, not the actual body.
                var actual=WorldBounds(mesh.bounds,renderer.transform);
                if(renderer is SkinnedMeshRenderer)
                {
                    if(driver.SkinnedSnapshotVertices==0)driver.SkinnedSnapshotBounds=actual;
                    else{var skinBounds=driver.SkinnedSnapshotBounds;skinBounds.Encapsulate(actual);driver.SkinnedSnapshotBounds=skinBounds;}
                    driver.SkinnedSnapshotVertices+=mesh.vertexCount;
                    for(int part=0;part<mesh.subMeshCount;part++)driver.SkinnedSnapshotIndices+=mesh.GetIndexCount(part);
                }
                if(!found){bounds=actual;found=true;}else bounds.Encapsulate(actual);
            }
            if(!found){Destroy(root);return;}
            if(float.IsNaN(floor)||float.IsInfinity(floor))floor=bounds.min.y;
            driver.SnapshotBounds=bounds;driver.height=Mathf.Max(.2f,bounds.size.y);
            // Actor roots may already be sinking or teleporting. Keep the exact visible pose at birth.
            var center=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);root.transform.position=center;
            driver.ragdoll=new VisualDeathRagdoll(visual,bounds);
            Color puddleColor=color;bool bodyPigmentFound=false;
            foreach(var snapshot in snapshots)
            {
                var renderer=snapshot.renderer;var mesh=snapshot.mesh;
                if(!(renderer is SkinnedMeshRenderer)){mesh=Instantiate(mesh);driver.meshes.Add(mesh);}
                var go=new GameObject("Visual - candy melt / "+renderer.name);go.transform.SetParent(root.transform,false);go.transform.SetPositionAndRotation(renderer.transform.position,renderer.transform.rotation);go.transform.localScale=renderer.transform.lossyScale;go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var sourceMaterials=renderer.sharedMaterials;var source=new MaterialPropertyBlock();renderer.GetPropertyBlock(source);
                var array=new Material[mesh.subMeshCount];
                for(int i=0;i<array.Length;i++)
                {
                    Color tint=color;var original=i<sourceMaterials.Length?sourceMaterials[i]:null;
                    if(original&&original.HasProperty("_BaseColor"))tint=original.GetColor("_BaseColor");
                    if(source.HasColor("_BaseColor"))tint=source.GetColor("_BaseColor");
                    var perMaterial=new MaterialPropertyBlock();if(i<sourceMaterials.Length)renderer.GetPropertyBlock(perMaterial,i);
                    if(perMaterial.HasColor("_BaseColor"))tint=perMaterial.GetColor("_BaseColor");
                    Texture texture=null;var uv=new Vector4(1,1,0,0);
                    if(original)
                    {
                        string map=original.HasProperty("_BaseMap")?"_BaseMap":original.HasProperty("_MainTex")?"_MainTex":null;
                        if(map!=null){texture=original.GetTexture(map);var scale=original.GetTextureScale(map);var offset=original.GetTextureOffset(map);uv=new Vector4(scale.x,scale.y,offset.x,offset.y);}
                    }
                    if(source.GetTexture("_BaseMap"))texture=source.GetTexture("_BaseMap");
                    if(source.HasVector("_BaseMap_ST"))uv=source.GetVector("_BaseMap_ST");
                    if(perMaterial.GetTexture("_BaseMap"))texture=perMaterial.GetTexture("_BaseMap");
                    if(perMaterial.HasVector("_BaseMap_ST"))uv=perMaterial.GetVector("_BaseMap_ST");
                    var material=driver.MakeMaterial(shader,tint,center,0,texture,uv);array[i]=material;
                    if(!bodyPigmentFound&&renderer is SkinnedMeshRenderer&&i==0){puddleColor=Pigment(tint,texture);bodyPigmentFound=true;}
                }
                var r=go.AddComponent<MeshRenderer>();r.sharedMaterials=array;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                // Deformation spreads beyond the original renderer bounds.
                r.localBounds=new Bounds(mesh.bounds.center,mesh.bounds.size+Vector3.one*driver.height*3);
                driver.ragdoll.Attach(renderer,go.transform,mesh);
            }
            driver.puddleColor=puddleColor;
            driver.meltShader=shader;
            driver.Present();
        }
        static readonly ProfilerMarker BakeSnapshotMarker = new("DJ.Death.BakeSnapshot");
        static Mesh BakeSnapshot(SkinnedMeshRenderer renderer)
        {
            using var sample = BakeSnapshotMarker.Auto();
            var source=renderer.sharedMesh;if(!source)return null;
            if(!source.isReadable||source.blendShapeCount>0)
            {var fallback=new Mesh();renderer.BakeMesh(fallback);fallback.RecalculateBounds();return fallback;}
            var weights=source.boneWeights;var vertices=source.vertices;var normals=source.normals;
            var bones=renderer.bones;var bindposes=source.bindposes;
            if(weights.Length!=vertices.Length||bones.Length==0||bindposes.Length!=bones.Length)
            {var fallback=new Mesh();renderer.BakeMesh(fallback);fallback.RecalculateBounds();return fallback;}
            var pose=new Matrix4x4[bones.Length];var normalPose=new Matrix4x4[bones.Length];
            var worldToLocal = renderer.transform.worldToLocalMatrix;
            for(int i=0;i<bones.Length;i++)
            {
                pose[i]=bones[i]?worldToLocal*bones[i].localToWorldMatrix*bindposes[i]:Matrix4x4.identity;
                normalPose[i]=pose[i].inverse.transpose;
            }
            // CPU skin in an explicit coordinate space. Native BakeMesh can fold a scaled
            // runtime rig into its root when its source renderer was just deactivated.
            for(int i=0;i<vertices.Length;i++)
            {
                var w=weights[i];var original=vertices[i];var normal=i<normals.Length?normals[i]:Vector3.up;
                if (w.weight0 == 1 && w.weight1 == 0 && w.weight2 == 0 && w.weight3 == 0 &&
                    (uint)w.boneIndex0 < (uint)pose.Length)
                {
                    vertices[i] = pose[w.boneIndex0].MultiplyPoint3x4(original);
                    if (i < normals.Length) normals[i] = normalPose[w.boneIndex0].MultiplyVector(normal).normalized;
                    continue;
                }
                float total=w.weight0+w.weight1+w.weight2+w.weight3;if(total<.0001f)continue;
                Vector3 p=Vector3.zero,n=Vector3.zero;
                void Add(int index,float strength)
                {if(strength<=0||index<0||index>=pose.Length)return;p+=pose[index].MultiplyPoint3x4(original)*strength;n+=normalPose[index].MultiplyVector(normal)*strength;}
                Add(w.boneIndex0,w.weight0);Add(w.boneIndex1,w.weight1);Add(w.boneIndex2,w.weight2);Add(w.boneIndex3,w.weight3);
                vertices[i]=p/total;if(i<normals.Length)normals[i]=n.normalized;
            }
            var mesh=Instantiate(source);mesh.name="Death snapshot / "+source.name;
            mesh.vertices=vertices;if(normals.Length==vertices.Length)mesh.normals=normals;else mesh.RecalculateNormals();
            mesh.RecalculateBounds();return mesh;
        }
        internal static bool SnapshotRendererVisible(Renderer renderer,Transform visual)
        {
            if(!renderer||!renderer.enabled)return false;
            // Despawn deactivates the avatar root. Only previously inactive child branches are excluded.
            for(var node=renderer.transform;node&&node!=visual;node=node.parent)if(!node.gameObject.activeSelf)return false;
            return true;
        }
        static Color Pigment(Color tint,Texture texture)
        {
            if(!(texture is Texture2D pixels)||!pixels.isReadable)return tint;
            Color average=Color.clear;
            for(int y=0;y<4;y++)for(int x=0;x<4;x++)average+=pixels.GetPixelBilinear((x+.5f)/4,(y+.5f)/4);
            average/=16;return new Color(tint.r*average.r,tint.g*average.g,tint.b*average.b,tint.a);
        }
        static Bounds WorldBounds(Bounds local,Transform source)
        {
            var matrix=source.localToWorldMatrix;var e=local.extents;
            Vector3 x=matrix.MultiplyVector(Vector3.right*e.x),y=matrix.MultiplyVector(Vector3.up*e.y),z=matrix.MultiplyVector(Vector3.forward*e.z);
            var extents=new Vector3(Mathf.Abs(x.x)+Mathf.Abs(y.x)+Mathf.Abs(z.x),Mathf.Abs(x.y)+Mathf.Abs(y.y)+Mathf.Abs(z.y),Mathf.Abs(x.z)+Mathf.Abs(y.z)+Mathf.Abs(z.z));
            return new Bounds(matrix.MultiplyPoint3x4(local.center),extents*2);
        }
        Material MakeMaterial(Shader shader,Color color,Vector3 center,float disk,Texture texture=null,Vector4? textureUV=null)
        {
            var uv=textureUV??new Vector4(1,1,0,0);var key=(color,disk,texture,uv);
            if(materials.TryGetValue(key,out var cached))return cached;
            var material=new Material(shader);material.SetColor("_BaseColor",color);material.SetColor("_PigmentColor",Pigment(color,texture));material.SetVector("_MeltCenter",center);
            if(texture)material.SetTexture("_BaseMap",texture);material.SetVector("_BaseMap_ST",uv);
            material.SetFloat("_BodyHeight",height);material.SetFloat("_PuddleMesh",disk);owned.Add(material);materials[key]=material;return material;
        }
        void CreatePuddle(ref Vector3 center)
        {
            var surface = ragdoll.SupportCollider;
            if (!surface || !surface.enabled) return;
            float probeHeight = Mathf.Max(.15f, height * .35f);
            if (!SampleSurface(surface, center, probeHeight, out var anchor) &&
                !SampleSurface(surface, ragdoll.SupportPoint, probeHeight, out anchor)) return;

            center = anchor.point;
            var mesh = MakePuddle(surface, anchor, height, probeHeight);
            if (!mesh) return;
            meshes.Add(mesh);
            var disk = new GameObject("Visual - spreading candy puddle");
            puddle = disk.transform;
            puddle.SetParent(transform, false);
            puddle.position = center;
            puddleSurface = surface;
            puddleAnchor = surface.transform.InverseTransformPoint(center);
            puddleRotation = Quaternion.Inverse(surface.transform.rotation);
            disk.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = disk.AddComponent<MeshRenderer>();
            puddleMaterial = MakeMaterial(meltShader, puddleColor, center, 1);
            renderer.sharedMaterial = puddleMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static bool SampleSurface(Collider surface, Vector3 point, float height, out RaycastHit hit) =>
            surface.Raycast(new Ray(point + Vector3.up * height, Vector3.down), out hit, height * 2) &&
            hit.normal.y >= .45f;

        static bool JoinSurface(Vector3 a, Vector3 b)
        {
            var delta = b - a;
            float horizontal = new Vector2(delta.x, delta.z).magnitude;
            return Mathf.Abs(delta.y) <= .025f + horizontal * 1.75f;
        }

        static Mesh MakePuddle(Collider surface, RaycastHit anchor, float height, float probeHeight)
        {
            const int spokes = 20, rings = 4, edgeSteps = 3;
            var points = new List<Vector3>(1 + spokes * rings) { anchor.point };
            var normals = new List<Vector3>(points.Capacity) { anchor.normal };
            var triangles = new List<int>(spokes * (2 * rings - 1) * 3);
            var index = new int[spokes, rings + 1];
            var radius = new Vector2(height * .72f, height * .59f);
            bool checkTerrain = !(surface is BoxCollider);

            for (int spoke = 0; spoke < spokes; spoke++)
            {
                float angle = spoke * (2 * Mathf.PI / spokes);
                // Sample beyond the final irregular rim so the shader can grow it in place.
                var extent = new Vector3(Mathf.Cos(angle) * radius.x, 0, Mathf.Sin(angle) * radius.y) * 1.10f;
                bool clipped = false;
                int last = 0;
                for (int ring = 1; ring <= rings; ring++)
                {
                    if (!clipped)
                    {
                        float outer = ring / (float)rings;
                        var previous = points[last];
                        var previousNormal = normals[last];
                        bool Sample(float t, out RaycastHit hit)
                        {
                            var point = anchor.point + extent * t;
                            point.y = previous.y;
                            if (!SampleSurface(surface, point, probeHeight, out hit) || !JoinSurface(previous, hit.point)) return false;
                            if (!checkTerrain) return Vector3.Dot(previousNormal, hit.normal) > .7f;
                            // Do not step across a gap or a cliff on the same terrain collider.
                            var middle = (previous + hit.point) * .5f;
                            return SampleSurface(surface, middle, probeHeight, out var halfway) &&
                                Mathf.Abs(middle.y - halfway.point.y) <= Mathf.Max(.035f, height * .04f);
                        }

                        if (Sample(outer, out var hit))
                        {
                            last = points.Count;
                            points.Add(hit.point);
                            normals.Add(hit.normal);
                        }
                        else
                        {
                            // Stop at the first gap. Refine the last supported point, not the lower floor.
                            clipped = true;
                            float inner = (ring - 1) / (float)rings;
                            for (int step = 0; step < edgeSteps; step++)
                            {
                                float t = (inner + outer) * .5f;
                                if (Sample(t, out var edge))
                                {
                                    inner = t;
                                    hit = edge;
                                }
                                else outer = t;
                            }
                            if (inner > (ring - 1) / (float)rings)
                            {
                                last = points.Count;
                                points.Add(hit.point);
                                normals.Add(hit.normal);
                            }
                        }
                    }
                    index[spoke, ring] = last;
                }
            }

            void Triangle(int a, int b, int c)
            {
                if (a == b || b == c || a == c ||
                    !JoinSurface(points[a], points[b]) || !JoinSurface(points[b], points[c]) ||
                    !JoinSurface(points[c], points[a])) return;
                // Mesh terrain can have notches between spokes. Reject unsupported triangle centers.
                if (checkTerrain)
                {
                    var middle = (points[a] + points[b] + points[c]) / 3;
                    if (!SampleSurface(surface, middle, probeHeight, out var hit) ||
                        Mathf.Abs(middle.y - hit.point.y) > Mathf.Max(.05f, height * .08f)) return;
                }
                else if (Vector3.Dot(normals[a], normals[b]) <= .7f ||
                    Vector3.Dot(normals[b], normals[c]) <= .7f || Vector3.Dot(normals[c], normals[a]) <= .7f) return;
                triangles.Add(a);
                triangles.Add(b);
                triangles.Add(c);
            }

            for (int spoke = 0; spoke < spokes; spoke++)
            {
                int next = (spoke + 1) % spokes;
                for (int ring = 1; ring <= rings; ring++)
                {
                    Triangle(index[spoke, ring - 1], index[next, ring], index[spoke, ring]);
                    Triangle(index[spoke, ring - 1], index[next, ring - 1], index[next, ring]);
                }
            }
            if (triangles.Count == 0) return null;

            var uv = new List<Vector2>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                var point = points[i] - anchor.point;
                uv.Add(new Vector2(point.x / radius.x, point.z / radius.y));
                points[i] = point + normals[i] * .012f;
            }
            var mesh = new Mesh { name = "Surface-conforming candy puddle" };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        void FollowPuddle()
        {
            if (!puddle) return;
            bool supported = puddleSurface && puddleSurface.enabled && puddleSurface.gameObject.activeInHierarchy;
            if (puddle.gameObject.activeSelf != supported) puddle.gameObject.SetActive(supported);
            if (!supported) return;
            var surface = puddleSurface.transform;
            puddle.SetPositionAndRotation(surface.TransformPoint(puddleAnchor), surface.rotation * puddleRotation);
        }

        void Present()
        {
            float progress=MeltProgress;
            float meltingAge=meltAt<0?0:Mathf.Max(0,Age-meltAt);
            float dry=Mathf.Clamp01((meltingAge-LiquefySeconds-PuddleSeconds)/DrySeconds);
            foreach(var material in owned){material.SetFloat("_MeltProgress",progress);material.SetFloat("_DryProgress",dry);}
            if (puddleMaterial)
            {
                float spread = Mathf.SmoothStep(0, 1, Mathf.Clamp01((meltingAge - .15f) / (LiquefySeconds - .15f)));
                puddleMaterial.SetFloat("_PuddleSpread", spread);
            }
        }
        void Update()
        {
            if(meltAt<0)
            {
                // Thirty visual steps per second, independent of gameplay physics and time scale.
                simulationTime+=Mathf.Min(Time.unscaledDeltaTime,.1f);
                bool stepped=false;
                while(simulationTime>=1f/30){ragdoll.Step(1f/30);simulationTime-=1f/30;stepped=true;}
                if(stepped)ragdoll.Present();
                if(Age>=RagdollSeconds&&(ragdoll.Settled||Age>=5))
                {
                    meltAt=Age;EndRagdollCount();ragdoll.ReleaseDeformation();var body=ragdoll.Bounds;
                    var center=new Vector3(body.center.x,ragdoll.GroundHeight,body.center.z);
                    CreatePuddle(ref center);
                    meltCenter=center;
                    foreach(var material in owned)material.SetVector("_MeltCenter",center);
                }
            }
            else
            {
                var delta=ragdoll.FollowSurface();
                if(delta.sqrMagnitude>0){meltCenter+=delta;foreach(var material in owned)material.SetVector("_MeltCenter",meltCenter);}
                FollowPuddle();
                if(Age-meltAt>=LiquefySeconds+PuddleSeconds+DrySeconds){Destroy(gameObject);return;}
            }
            Present();
        }
        void OnDestroy(){ragdoll?.ReleaseDeformation();EndRagdollCount();if(counted){counted=false;alive--;}foreach(var m in owned)if(m)Destroy(m);foreach(var mesh in meshes)if(mesh)Destroy(mesh);}
    }
}
