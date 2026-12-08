using System;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Core.Testing;
using DeadlyJenga.Presentation;
using DeadlyJenga.World.Hazards;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    public static class CreatureEncounterChecks
    {
        const string Key="CreatureEncounterChecks";
        static readonly string[] Maps={"mode-sphinx-junction","mode-sphinx-junction","mode-needlefrost-keep","mode-twin-caldera","mode-gingerbread-kingdom"};
        static readonly string[] Bosses={"Khetri","Calico","Rimeback","Surtr","Crumbquake"};
        static readonly string[] Birds={"Crow","Crow","Snowy Owl","Copperwing Bat","Lemon Peep"};
        static int index;
        static MapCreatureBoss boss;
        static double deadline, waitingForWildlifeAt;
        static string error;
        static readonly System.Collections.Generic.HashSet<string> playedClips=new();
        static bool checkedBanks;
        static void RecordClip(DeadlyJenga.CandyAudio.CandySound sound,AudioClip clip)
        {
            if((int)sound>=38000 && (int)sound<=38074 && clip)playedClips.Add(clip.name);
        }
        static void CheckAudioBanks()
        {
            var banks=Resources.LoadAll<DeadlyJenga.CandyAudio.CandyAudioBank>("CreatureSounds");
            var cues=banks.SelectMany(bank=>bank.cues).Where(cue => (int)cue.sound is >= 38000 and <= 38074).ToArray();
            Check(banks.Length==20 && cues.Length==75 && cues.Select(c=>c.sound).Distinct().Count()==75,"Creature audio bank identity");
            var clips=cues.SelectMany(c=>c.variants).ToArray();
            Check(clips.Length==91 && clips.All(c=>c && c.length>.1f),"Approved creature recordings failed to import");
            Debug.Log("PASS 20 creature sound rigs, 75 trigger entries and 91 imported audio clips");
            var loud = cues.Where(cue => (int)cue.sound >= 38019 && (int)cue.sound <= 38033).ToArray();
            Check(loud.Length == 15 && loud.All(cue => cue.volume >= .95f && cue.maxDistance >= 110),
                "Polar bear and Rimeback cues retain their increased spatial gain and range");
            Debug.Log("PASS Louder polar bear and Rimeback cues import with their full range");
        }
        static bool observed;
        static TestDummy witness;
        static float start;
        public static void Run()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Start in edit mode");
            for(int i=0;i<UnityEngine.SceneManagement.SceneManager.sceneCount;i++)
                if(UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)throw new InvalidOperationException("Save edited scenes first");
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene(ProjectPath.Find("Game.unity"));
            EditorApplication.EnterPlaymode();
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Select(){if(SessionState.GetBool(Key,false)){MatchChoices.MapId=Maps[0];MatchChoices.ModeId="demo";MatchChoices.BotTarget=0;MatchChoices.HandCount=0;}}
        [InitializeOnLoadMethod]
        static void Install()
        {
            EditorApplication.playModeStateChanged+=s=>{
                if(s==PlayModeStateChange.EnteredEditMode && SessionState.GetInt(Key+".result",-1)>=0)
                {
                    Directory.CreateDirectory("Logs/Warm");File.WriteAllText("Logs/Warm/exit.txt",SessionState.GetInt(Key+".result",1).ToString());SessionState.EraseInt(Key+".result");
                }
                if(s!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key,false))return;
                index=0;boss=null;error=null;waitingForWildlifeAt=0;checkedBanks=false;playedClips.Clear();DeadlyJenga.CandyAudio.CandyAudioEngine.SoundPlayed+=RecordClip;deadline=EditorApplication.timeSinceStartup+360;
                Application.logMessageReceived+=OnLog;EditorApplication.update+=Tick;
            };
        }
        static void OnLog(string msg,string stack,LogType type)
        {
            if(type is LogType.Error or LogType.Exception or LogType.Assert)error??=msg;
        }
        static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
        static void Tick()
        {
            try
            {
                Check(error==null,error);Check(EditorApplication.timeSinceStartup<deadline,"Timed out at "+Bosses[index]);
                if(Services.Session is not CastlePlaySession session || Services.World==null || Services.World.Blocks.Count==0)return;
                var maps=(IDemoMapControls)session.Demo;
                if(maps.CurrentMapId!=Maps[index] || !session.GetComponentInChildren<CreaturePose>(true))return;
                if(!checkedBanks){CheckAudioBanks();checkedBanks=true;}
                string species=Bosses[index];
                if(!boss)
                {
                    var actors=session.GetComponentsInChildren<CreaturePose>(true);
                    if (!actors.Any(actor => actor.name == Birds[index]))
                    {
                        if (waitingForWildlifeAt == 0) waitingForWildlifeAt = EditorApplication.timeSinceStartup;
                        Check(EditorApplication.timeSinceStartup - waitingForWildlifeAt < 12, "Missing " + Birds[index]);
                        return;
                    }
                    waitingForWildlifeAt = 0;
                    if (index == 0)
                    {
                        foreach (var pair in new[] { ("Midnight Marshal", 12), ("Sunwing Dromedary", 10), ("Tumbleweed", 9) })
                            Check(actors.Count(actor => actor.name == pair.Item1) == pair.Item2, "Missing " + pair.Item1);
                        var land = actors.Where(actor => actor.name == "Midnight Marshal" || actor.name == "Sunwing Dromedary").ToArray();
                        Check(land.All(actor => actor.Current != null) && land.Select(actor => actor.Current.name).Distinct().Count() >= 3,
                            "Map land actors use authored staggered motion states");
                        Debug.Log("PASS Map land wildlife uses staggered walking, brisk and idle actions");
                    }
                    if (index == 2)
                    {
                        var bears = actors.Where(actor => actor.name == "Polar Bear").ToArray();
                        Check(bears.Length == 8, "Missing swimming bears");
                        var world = Services.World;
                        int land = 1 | (1 << Layers.Surface) | (1 << Layers.Block);
                        Check(bears.All(bear =>
                        {
                            var at = bear.transform.position;
                            float water = world.WaterHeight(at);
                            var above = new Vector3(at.x, Mathf.Max(water + 2, world.PlayableBounds.max.y + 3), at.z);
                            return at.y < water && bear.gameObject.activeInHierarchy &&
                                !Physics.Raycast(above, Vector3.down, above.y - water + .72f, land, QueryTriggerInteraction.Ignore);
                        }), "Every polar bear starts submerged in clear water");
                        var waves = session.GetComponentsInChildren<MeshRenderer>()
                            .Count(renderer => renderer.name.StartsWith("Polar Bear bow", StringComparison.Ordinal));
                        Check(waves == 8, "Every swimming bear has an active surface-displacement mesh");
                    }
                    var allowed=DemoDisasters.Prefabs;
                    Check(!allowed.Any(p=>p.name=="Kraken"),"Unexpected Kraken on "+Maps[index]);
                    Check(allowed.Count(p=>p.GetComponent<MapCreatureBoss>())==(index<2?2:1),"Wrong boss list "+Maps[index]);
                    var prefab=allowed.Single(p=>p.GetComponent<MapCreatureBoss>()?.species==species);
                    var hazard=prefab.GetComponent<MapCreatureBoss>();
                    var asset=Resources.Load<CreatureMotionAsset>("CreatureMotion/"+species);
                    foreach(var move in hazard.sequence.Append(hazard.entrance).Append(hazard.exit))
                        Check(asset.clips[move.index].name==move.clip && asset.clips[move.index].poses,"Bad pose binding "+move.clip);
                    Check(Resources.Load<Texture2D>("DisasterWarnings/"+prefab.name.ToLowerInvariant().Replace(" ","")),"Missing warning image");
                    Check(DemoDisasters.ExecuteForMode(session,prefab.name,new float[]{0,12,10,25}),"Encounter failed to start");
                    boss=DisasterStates.Active.OfType<MapCreatureBoss>().Single(b=>b.species==species);
                    start=Time.time;observed=false;witness=null;return;
                }
                var f=boss.Capture();
                if(f==null)throw new Exception("Encounter ended before its expected action: "+species);
                var visual=session.GetComponentsInChildren<CreaturePose>().FirstOrDefault(p=>p.name==species);
                if(!visual)return;
                if(species=="Calico")observed|=visual.Current.name.StartsWith("Walk") && (boss.transform.position-f.center).sqrMagnitude>1;
                else
                {
                    var move=boss.sequence.FirstOrDefault(m=>m.index==(int)f.values[0] && m.contact>=0);
                    if(move.clip!=null && f.values[1]<move.contact && !witness)
                    {
                        // Put a damage receiver at the selected block for this exact swing.
                        var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);go.name="Strike witness";go.layer=Layers.Survivor;
                        go.transform.position=boss.ContactPosition;go.GetComponent<Collider>().isTrigger=true;witness=go.AddComponent<TestDummy>();Physics.SyncTransforms();
                    }
                    observed|=witness && witness.Health<witness.MaxHealth;
                }
                if(!observed || Time.time-start<2)return;
                string expected=species switch {"Khetri"=>"Talon-Sand-Strike","Calico"=>"04-Cowboy-Cow-Sand-Walk-LOOP","Rimeback"=>"06-Yeti-Ice-Punch-Travelling-Cracks","Surtr"=>"Surtr_sword-slash","Crumbquake"=>"Crumbquake_fist-hit",_=>null};
                if(expected!=null && !playedClips.Contains(expected))return;
                Debug.Log("PASS "+Maps[index]+" "+species+" "+visual.Current.name);
                boss.End();boss=null;if(witness)Object.Destroy(witness.gameObject);
                if(++index==Maps.Length){Finish(0);return;}
                if(Maps[index]!=Maps[index-1])maps.SelectMap(Maps[index]);
            }catch(Exception e){Debug.LogException(e);Finish(1);}
        }
        static void Finish(int code)
        {
            DeadlyJenga.CandyAudio.CandyAudioEngine.SoundPlayed-=RecordClip;
            Application.logMessageReceived-=OnLog;EditorApplication.update-=Tick;SessionState.SetBool(Key,false);
            if(string.IsNullOrEmpty(SessionState.GetString("DJWarm.id","")))EditorApplication.Exit(code);
            else{SessionState.SetInt(Key+".result",code);EditorApplication.ExitPlaymode();}
        }
    }
}
