using System;
using System.Collections;
using System.Linq;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using SimRig = DeadlyJenga.DevTools.Editor.TrailerStudio.StudioAcceptance.XrDevices;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class MarinaBlenderArtCapture
    {
        const string Seen = "DeadlyJenga.MovementTutorialSeen.VR";
        const string Mode = "DeadlyJenga.PreferredControlMode";
        public static void RunXrTour() => StartCapture(false,xrTour:true);

        static void TourPreferences(bool prepare)
        {
            foreach(var key in new[]{Seen,Mode})
            {
                if(prepare) SessionState.SetInt(Key+key,PlayerPrefs.GetInt(key,-1));
                int value=prepare ? (key==Seen ? -1 : 2) : SessionState.GetInt(Key+key,-1);
                if(value<0) PlayerPrefs.DeleteKey(key); else PlayerPrefs.SetInt(key,value);
            }
            if(!prepare) PlayerPrefs.Save();
        }

        static IEnumerator XrTour()
        {
            SimRig.Start();
            try
            {
                float deadline=Time.realtimeSinceStartup+90;
                while(Services.Session?.ActiveCamera==null && Time.realtimeSinceStartup<deadline) yield return null;
                var lobby=UnityEngine.Object.FindFirstObjectByType<IslandLobby>();
                if(!lobby || !lobby.IsVR) throw new InvalidOperationException("XR lobby unavailable");
                lobby.SetMenu(false);
                var view=lobby.ActiveCamera;
                void Frame(string name) => Capture(view.transform.position,view.transform.position+view.transform.forward,
                    view.fieldOfView,"xr-tour-"+name+".png",1920,1080);
                Canvas Card() => view.GetComponentsInChildren<Canvas>(true).FirstOrDefault(c=>c.name=="Movement tutorial" && c.enabled);
                Frame("00-arrival");
                string[] titles={"WELCOME TO DEADLY JENGA","SEATED OR STANDING?","WALK","TURN","SPRINT","JUMP","VAULT","CLIMB","OPEN YOUR TABLET","TRY THE CRATE COURSE"};
                for(int page=0;page<titles.Length;page++)
                {
                    deadline=Time.realtimeSinceStartup+25;
                    bool Showing() => Card() && Card().GetComponentsInChildren<Text>().Any(t=>t.text==titles[page]);
                    while(!Showing() && Time.realtimeSinceStartup<deadline) yield return null;
                    if(!Showing()) throw new InvalidOperationException("Missing XR page: "+titles[page]);
                    Check(Card().renderMode==RenderMode.WorldSpace,titles[page]+" at player eye");
                    for(int phase=0;phase<3;phase++)
                    {
                        yield return Wait(.35f);
                        Frame($"{page+1:D2}-{phase}");
                    }
                    yield return null;
                    SimRig.rightTrigger=true;
                    yield return null;
                    SimRig.rightTrigger=false;
                    yield return null;
                }
                yield return Wait(.4f);
                Check(!Card() && PlayerPrefs.GetInt(Seen)==1,"Last trigger dismisses tour and records completion");
                Frame("11-finished");
            }
            finally { SimRig.Stop(); }
        }
    }
}