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

        static void CaptureEye(Camera view, Canvas card, string name)
        {
            Canvas.ForceUpdateCanvases();
            if(card)
            {
                var panel=(RectTransform)card.transform.GetChild(0);
                Log($"Panel {name} viewport {view.WorldToViewportPoint(panel.position):F4} local {panel.localPosition:F3} scale {panel.lossyScale:F6} alpha {card.GetComponent<CanvasGroup>().alpha} active {card.gameObject.activeInHierarchy} mask {view.cullingMask}");
            }
            if(card)
            {
                // A second view magnifies the actual live widgets for reading in the review clip.
                // The player camera capture below retains the original XR size and transform.
                var go=new GameObject("Tour detail copy",typeof(RectTransform),typeof(Canvas));
                var detail=go.GetComponent<Canvas>();
                detail.overrideSorting=true;
                detail.sortingOrder=card.sortingOrder;
                var rect=(RectTransform)UnityEngine.Object.Instantiate(card.transform.GetChild(0),go.transform,false);
                rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);
                rect.anchoredPosition=Vector2.zero;
                rect.localScale=Vector3.one*1.75f;
                Capture(view.transform.position,view.transform.position+view.transform.forward,view.fieldOfView,
                    "xr-detail-"+name+".png",1920,1080,detail);
                go.SetActive(false);
                UnityEngine.Object.Destroy(go);
            }
            var rt=RenderTexture.GetTemporary(1920,1080,24);
            var oldTarget=view.targetTexture;
            var oldActive=RenderTexture.active;
            var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            try
            {
                view.targetTexture=rt;
                Canvas.ForceUpdateCanvases();
                view.Render();
                RenderTexture.active=rt;
                tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                tex.Apply();
                string file="xr-tour-"+name+".png";
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(Output,file),tex.EncodeToPNG());
                SessionState.SetInt(Key+"Shots",SessionState.GetInt(Key+"Shots",0)+1);
                Log("CAPTURE "+file);
            }
            finally
            {
                view.targetTexture=oldTarget;
                RenderTexture.active=oldActive;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(tex);
            }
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
                void Frame(string name) => CaptureEye(view, Card(), name);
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
                        if(phase==1) ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Output,$"xr-game-{page+1:D2}.png"));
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