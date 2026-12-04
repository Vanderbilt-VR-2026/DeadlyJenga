using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace DeadlyJenga.DevTools.Editor
{
    // Home -> lobby, lobby -> match and match -> lobby must all use the beam flyout:
    // DepartureStarted, a background scene load, and no visible long frame.
    [InitializeOnLoad] public static class HomeFlyoutChecks
    {
        const string Key="HomeFlyoutChecks";
        const float LongFrame=.1f;
        static string Report=>ProjectPath.Report("HomeFlyout.txt");
        static int failures,errors;
        static HomeFlyoutChecks()
        {
            EditorApplication.playModeStateChanged+=state=>
            {
                if(!SessionState.GetBool(Key,false))return;
                if(state==PlayModeStateChange.EnteredPlayMode)
                {
                    SessionState.SetBool(Key+"Entered",true);
                    failures=errors=0;Application.logMessageReceived+=Log;
                    EditorApplication.delayCall+=()=>{var go=new GameObject("Home flyout checks");Object.DontDestroyOnLoad(go);go.AddComponent<HomeFlyoutFrameRecorder>().StartCoroutine(Guard());};
                }
                if(state==PlayModeStateChange.EnteredEditMode)
                {
                    bool warm=SessionState.GetBool(Key+"Warm",false);
                    if(warm&&!SessionState.GetBool(Key+"Entered",false))return;
                    Application.logMessageReceived-=Log;SessionState.SetBool(Key,false);
                    if(!warm){AssetDatabase.AllowAutoRefresh();EditorApplication.UnlockReloadAssemblies();}
                    var original=SessionState.GetString(Key+"Scene","");if(File.Exists(original))EditorSceneManager.OpenScene(original);
                    bool completed=SessionState.GetBool(Key+"Completed",false);
                    int exit=completed&&failures==0&&errors==0?0:2;
                    File.AppendAllText(Report,$"RESULT exit={exit}\n");
                    if(!string.IsNullOrEmpty(SessionState.GetString("DJWarm.id","")))
                    {Directory.CreateDirectory("Logs/Warm");File.WriteAllText("Logs/Warm/exit.txt",exit.ToString());}
                    else if(Application.isBatchMode)EditorApplication.Exit(exit);
                }
            };
        }
        [MenuItem("Tools/Deadly Jenga/Validation/Check Home Flyout Travel")]
        public static void Run()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play Mode before this check.");
            File.WriteAllText(Report,"Home, lobby and match beam flyout travel in actual Unity Play Mode\n");
            SessionState.SetString(Key+"Scene",SceneManager.GetActiveScene().path);SessionState.SetBool(Key,true);
            bool warm=!string.IsNullOrEmpty(SessionState.GetString("DJWarm.id",""));
            SessionState.SetBool(Key+"Warm",warm);SessionState.SetBool(Key+"Entered",false);SessionState.SetBool(Key+"Completed",false);
            if(!warm){EditorApplication.LockReloadAssemblies();AssetDatabase.DisallowAutoRefresh();}
            EditorSceneManager.OpenScene(ProjectPath.Find("Home.unity"));EditorApplication.EnterPlaymode();
        }
        static void Log(string message,string trace,LogType type)
        {
            if(type!=LogType.Error&&type!=LogType.Exception&&type!=LogType.Assert)return;
            if(message.StartsWith("[Package Manager Window]",StringComparison.Ordinal)){File.AppendAllText(Report,"EDITOR NOTE "+message+"\n");return;}
            errors++;File.AppendAllText(Report,"ERROR "+message+"\n"+trace+"\n");
        }
        static void Check(bool value,string label){File.AppendAllText(Report,(value?"PASS ":"FAIL ")+label+"\n");if(!value)throw new Exception(label);}
        static IEnumerator Guard()
        {
            // Nested steps run here so a failure ends the check instead of stalling it.
            var stack=new Stack<IEnumerator>();stack.Push(Scenario());
            while(stack.Count>0)
            {
                bool next=false;object value=null;Exception caught=null;
                try{next=stack.Peek().MoveNext();if(next)value=stack.Peek().Current;}catch(Exception e){caught=e;}
                if(caught!=null){failures++;File.AppendAllText(Report,"FAIL "+caught.Message+"\n");break;}
                if(!next){stack.Pop();continue;}
                if(value is IEnumerator nested){stack.Push(nested);continue;}
                yield return value;
            }
            HomeFlyoutFrameRecorder.Recording=false;
            File.AppendAllText(Report,$"COMPLETE failures={failures}; errors={errors}. Headset comfort and Quest frame times remain unverified.\n");
            SessionState.SetBool(Key+"Completed",true);
            EditorApplication.ExitPlaymode();
        }
        static IEnumerator Until(Func<bool> predicate,string label,float timeout=45)
        {float end=Time.realtimeSinceStartup+timeout;while(!predicate()&&Time.realtimeSinceStartup<end)yield return null;Check(predicate(),label);}

        static IEnumerator Scenario()
        {
            Application.runInBackground=true;AudioListener.volume=0;
            HomeSession home=null;
            yield return Until(()=>home=Object.FindFirstObjectByType<HomeSession>(),"Actual Home scene loaded");
            yield return new WaitForSecondsRealtime(1.5f);
            var room=IslandRoomConnection.Instance;Check(room,"Home created the room connection");

            yield return Travel("home-to-lobby",room,()=>home.Demo(),()=>IslandLobby.Current&&ReferenceEquals(Services.Session,IslandLobby.Current),
                ()=>Object.FindObjectsByType<CandySummoningColumn>(FindObjectsSortMode.None).Length>0);
            var lobby=IslandLobby.Current;
            if(Services.Session?.SurvivorBots!=null){Services.Session.SurvivorBots.AutoFill=false;Services.Session.SurvivorBots.Running=false;Services.Session.SurvivorBots.Clear();}
            yield return new WaitForSecondsRealtime(1.5f);

            lobby.SelectMap("castle");lobby.SelectMode("demo");MatchSetup.BotTarget=0;MatchSetup.HandCount=0;
            yield return Travel("lobby-to-match",room,room.Launch,()=>Object.FindFirstObjectByType<CastlePlaySession>()&&!room.Departing,null);
            yield return new WaitForSecondsRealtime(3);

            // The in-game menu's Home / return-to-lobby button.
            yield return Travel("match-to-lobby",room,()=>{if(MatchRuntime.Current!=null)MatchRuntime.Current.ReturnToLobby();else room.ReturnMatchToLobby();},
                ()=>IslandLobby.Current==lobby&&ReferenceEquals(Services.Session,lobby)&&!room.Departing,null);
            Check(NetworkActors.Alive(lobby.Player)&&lobby.Player.gameObject.activeInHierarchy&&lobby.Player.ViewCamera.enabled,"Returned lobby survivor and camera are live");
        }

        static IEnumerator Travel(string name,IslandRoomConnection room,Action go,Func<bool> arrived,Func<bool> beam)
        {
            int departures=0;var clock=new System.Diagnostics.Stopwatch();double raisedMs=-1;
            Action<float> count=_=>{departures++;raisedMs=clock.Elapsed.TotalMilliseconds;};
            GameEvents.DepartureStarted+=count;
            double firstMs=-1;Action<float> first=_=>{if(firstMs<0)firstMs=clock.Elapsed.TotalMilliseconds;};
            var field=typeof(GameEvents).GetField("DepartureStarted",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            field?.SetValue(null,Delegate.Combine(first,(Delegate)field.GetValue(null)));
            var before=room.SceneTravel;int loadStartFrame=0;
            HomeFlyoutFrameRecorder.Begin();
            try
            {
                int refreshes=HomeFlyoutFrameRecorder.Refreshes;clock.Start();
                go();
                double requestMs=clock.Elapsed.TotalMilliseconds;
                // Solo lobby launches may count down before departing.
                float until=Time.realtimeSinceStartup+10;
                while(departures==0&&Time.realtimeSinceStartup<until)yield return null;
                // "first" runs before every listener and "count" after them all.
                File.AppendAllText(Report,$"MEASURE {name} requestMs={requestMs:F0} eventRaisedAtMs={firstMs:F0} listenersMs={(firstMs>=0?raisedMs-firstMs:-1):F0} "+
                    $"editorAssetRefreshes={HomeFlyoutFrameRecorder.Refreshes-refreshes}\n");
                yield return null;
                Check(departures==1,name+": DepartureStarted fires once");
                Check(Object.FindFirstObjectByType<CandySessionTravel>(),name+": beam flyout visual starts");
                if(beam!=null)Check(beam(),name+": beam columns rise around the viewer");
                yield return Until(()=>room.SceneTravel!=before&&room.SceneTravel!=null,name+": travel requests a scene load",10);
                var load=room.SceneTravel;loadStartFrame=HomeFlyoutFrameRecorder.Count;
                Check(!load.isDone,name+": scene load is asynchronous");
                int loadFrames=0;float fadeAtLoad=Object.FindFirstObjectByType<CandySessionTravel>()?.FadeAmount??0;
                while(!load.isDone){loadFrames++;yield return null;}
                File.AppendAllText(Report,$"MEASURE {name} framesWhileLoading={loadFrames} fadeAtLoad={fadeAtLoad:F2}\n");
                Check(loadFrames>=2,name+": frames keep rendering while the scene loads");
                Check(fadeAtLoad>.95f,name+": white curtain covers the view before the scene changes");
                yield return Until(arrived,name+": destination is ready");
                yield return Until(()=>!Object.FindFirstObjectByType<CandySessionTravel>(),name+": arrival reveal removes the curtain",15);
                yield return new WaitForSecondsRealtime(.5f);
            }
            finally{GameEvents.DepartureStarted-=count;GameEvents.DepartureStarted-=first;}
            var frames=HomeFlyoutFrameRecorder.End();
            int whiteBeforeLoad=frames.Take(loadStartFrame).Count(f=>f.fade>=.99f);
            var reveal=frames.Skip(loadStartFrame).Where(f=>f.fade>.001f&&f.fade<.99f).ToList();
            File.AppendAllText(Report,$"MEASURE {name} firstFrameAfterRequestMs={(frames.Count>0?frames[0].seconds*1000:0):F0} whiteFramesBeforeLoad={whiteBeforeLoad} "+
                $"revealFrames={reveal.Count} maxRevealFrameMs={(reveal.Count>0?reveal.Max(f=>f.seconds)*1000:0):F0}\n");
            if(whiteBeforeLoad<1){failures++;File.AppendAllText(Report,"FAIL "+name+": the curtain is fully white for at least one frame before the load starts\n");}
            else File.AppendAllText(Report,"PASS "+name+": the curtain is fully white for at least one frame before the load starts\n");
            var visible=frames.Where(f=>f.fade<.99f).ToList();
            var worst=frames.OrderByDescending(f=>f.seconds).FirstOrDefault();
            var worstVisible=visible.OrderByDescending(f=>f.seconds).FirstOrDefault();
            File.AppendAllText(Report,$"MEASURE {name} frames={frames.Count} maxFrameMs={worst.seconds*1000:F0} (fade {worst.fade:F2}) "+
                $"maxVisibleFrameMs={worstVisible.seconds*1000:F0} longFrames={frames.Count(f=>f.seconds>LongFrame)} longVisibleFrames={visible.Count(f=>f.seconds>LongFrame)}\n");
            foreach(var f in frames.Where(f=>f.seconds>LongFrame))
                File.AppendAllText(Report,$"LONGFRAME {name} t={f.at:F2}s ms={f.seconds*1000:F0} fade={f.fade:F2} editorAssetRefresh={f.editorRefresh}\n");
            // Editor-only asset database refreshes never happen on Quest; they are listed above but not counted.
            bool smooth=visible.All(f=>f.seconds<=LongFrame||f.editorRefresh);
            File.AppendAllText(Report,(smooth?"PASS ":"FAIL ")+name+": no frame over 100 ms while the view is not fully white\n");
            if(!smooth)failures++;
        }
    }

    public sealed class HomeFlyoutFrameRecorder:MonoBehaviour
    {
        public struct Frame{public float at,seconds,fade;public bool editorRefresh;}
        internal static bool Recording;
        internal static int Refreshes;
        static int seenRefreshes;
        sealed class RefreshCounter:AssetPostprocessor
        {static void OnPostprocessAllAssets(string[] imported,string[] deleted,string[] moved,string[] movedFrom)=>Refreshes++;}
        static readonly List<Frame> frames=new List<Frame>();
        static float started,last,shownFade;
        internal static void Begin(){seenRefreshes=Refreshes;frames.Clear();started=last=Time.realtimeSinceStartup;shownFade=0;Recording=true;}
        internal static int Count=>frames.Count;
        internal static List<Frame> End(){Recording=false;return new List<Frame>(frames);}
        void Update()
        {
            if(!Recording)return;
            float now=Time.realtimeSinceStartup;
            // A long gap keeps showing the previous frame, so record the fade that was on screen.
            frames.Add(new Frame{at=now-started,seconds=now-last,fade=shownFade,editorRefresh=Refreshes!=seenRefreshes});
            seenRefreshes=Refreshes;
            var travel=FindFirstObjectByType<CandySessionTravel>();
            shownFade=travel?travel.FadeAmount:0;
            last=now;
        }
    }
}
