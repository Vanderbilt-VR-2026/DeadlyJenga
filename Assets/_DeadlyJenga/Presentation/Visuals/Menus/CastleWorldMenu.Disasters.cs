using UnityEngine;
using UnityEngine.UI;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;

namespace DeadlyJenga.CastlePrototype
{
    // The VR menu's disasters page: pick one, tune it with sliders, launch it. Through IDemoControls (Core).
    public sealed partial class CastleWorldMenu
    {
        int disasterSelection=-1;
        bool developerDisasterTuning;
        Slider[] disasterSliders;
        Text[] disasterCaptions;
        BoxCollider[] disasterHits;
        bool syncingDisasterSliders;
        void EnsureDisasterSliders()
        {
            if(disasterSliders!=null)return;
            disasterSliders=new Slider[8];disasterCaptions=new Text[8];disasterHits=new BoxCollider[8];
            for(int i=0;i<8;i++)
            {
                int slot=i;
                var slider=CreateDisasterSlider("Disaster setting",out disasterCaptions[i],out disasterHits[i]);
                slider.onValueChanged.RemoveAllListeners();
                slider.onValueChanged.AddListener(value=>
                {
                    if(syncingDisasterSliders)return;
                    if(Demo==null||disasterSelection<0||disasterSelection>=Demo.DisasterCount)return;
                    Demo.SetDisasterValue(disasterSelection,slot,value);UpdateCaption(slot,disasterSelection);
                });disasterSliders[i]=slider;
            }
            // Sliders are made after the menu is shown, so give them the same foreground look as the buttons.
            DeadlyJenga.Presentation.MenuAim.PresentInForeground(transform);
        }
        void HideDisasterSliders(){if(disasterSliders!=null)foreach(var slider in disasterSliders)slider.gameObject.SetActive(false);}
        void UpdateCaption(int index,int disaster)
        {var p=Demo.DisasterParameters(disaster)[index];disasterCaptions[index].text=p.label+" · "+Demo.DisasterValues(disaster)[index].ToString(p.whole?"F0":"F1")+" "+p.unit;}
        void PointDisasterPage(Camera camera,bool pressed,bool held)
        {
            if(disasterSelection>=0&&(Demo==null||disasterSelection>=Demo.DisasterCount))disasterSelection=-1;
            if(disasterSelection<0){PointDisasterWheel(pressed);return;}
            if(disasterWheelUI)disasterWheelUI.SetActive(false);
            EnsureDisasterSliders();HideDisasterSliders();
            help.rectTransform.anchoredPosition=new Vector2(0,-330);help.rectTransform.sizeDelta=new Vector2(950,30);help.fontSize=17;
            bool allowed=CanCommand;int switchParameter=-1;
            foreach(var button in buttons)button.gameObject.SetActive(false);
            void ButtonAt(int i,string text,float y,bool enabled=true)
            {buttons[i].gameObject.SetActive(true);labels[i].text=text;targets[i].enabled=enabled;var r=(RectTransform)buttons[i].transform;r.anchoredPosition=new Vector2(0,y);r.sizeDelta=new Vector2(480,44);targets[i].size=new Vector3(480,44,4);labels[i].rectTransform.anchoredPosition=Vector2.zero;labels[i].rectTransform.sizeDelta=new Vector2(460,44);labels[i].fontSize=22;labels[i].alignment=TextAnchor.MiddleCenter;}
            {
                var definitions=Demo.DisasterParameters(disasterSelection);var values=Demo.DisasterValues(disasterSelection);
                string label = Demo.DisasterLabel(disasterSelection);
                string name = CandyDisasterWarningCard.DisplayName(label);
                string copy = CandyDisasterWarningCard.Description(label, Demo.DisasterDescription(disasterSelection));
                heading.text=name.ToUpperInvariant()+"\n<size=16><color=#f2e8f8>"+copy+"</color></size>";
                heading.rectTransform.anchoredPosition=new Vector2(0,236);
                heading.fontSize=26;
                heading.rectTransform.sizeDelta=new Vector2(920,82);
                heading.color=TabletCream;
                ButtonAt(1,Demo.DisasterIsToggle(disasterSelection)?"Toggle on / off":"Launch disaster",175,allowed);
                ButtonAt(9,(developerDisasterTuning?"Hide":"Show")+" tuning",123);
                for(int i=0;developerDisasterTuning&&i<definitions.Count&&i<8;i++)
                {
                    if(definitions[i].whole&&definitions[i].min==0&&definitions[i].max==1)
                    {switchParameter=i;ButtonAt(11,definitions[i].label+" · "+(values[i]>.5f?"ON":"OFF"),60-(i/2)*74,allowed);((RectTransform)buttons[11].transform).anchoredPosition=new Vector2(i%2==0?-245:245,60-(i/2)*74);continue;}
                    var slider=disasterSliders[i];var p=definitions[i];syncingDisasterSliders=true;slider.minValue=p.min;slider.maxValue=p.max;slider.wholeNumbers=p.whole;slider.SetValueWithoutNotify(values[i]);syncingDisasterSliders=false;
                    slider.interactable=allowed;slider.gameObject.SetActive(true);((RectTransform)slider.transform).anchoredPosition=new Vector2(i%2==0?-245:245,60-(i/2)*74);UpdateCaption(i,disasterSelection);
                }
                ButtonAt(10,"Stop all disasters",-235,allowed);ButtonAt(12,"◄ Back to disasters",-287);
            }
            
            var ray=pointerRay;
            for(int i=0;i<disasterSliders.Length;i++)if(PointWaveSlider(ray,disasterSliders[i],disasterHits[i],pressed||held)){help.text="Aim along slider · hold RIGHT trigger / pinch";return;}
            help.text=Demo!=null&&Demo.Status.Length>0?Demo.Status:!string.IsNullOrEmpty(disasterStatus)?disasterStatus:allowed?"RIGHT trigger / pinch selects · Stop all clears temporary effects":"The host controls disasters unless shared controls are enabled.";
            for(int i=0;i<buttons.Length;i++)
            {
                if(!buttons[i].gameObject.activeSelf)continue;
                bool hover=Hit(targets[i],ray);buttons[i].image.color=hover?CandyHudVisuals.Lavender:i==1?CandyHudVisuals.Mint:CandyHudVisuals.Card;labels[i].color=hover||i==1?CandyHudVisuals.Ink:TabletCream;
                if(!hover||!pressed||!targets[i].enabled)continue;
                if(i==0)session.SetMenu(false);
                else if(i==9)developerDisasterTuning=!developerDisasterTuning;
                else if(i==10)Demo?.Run(DemoCommand.StopDisasters);
                else if(i==12)disasterSelection=-1;
                else if(i==11&&switchParameter>=0)Demo.SetDisasterValue(disasterSelection,switchParameter,Demo.DisasterValues(disasterSelection)[switchParameter]>.5f?0:1);
                else if(disasterSelection>=0&&i==1)disasterStatus=Demo.LaunchDisaster(disasterSelection);
                break;
            }
        }
    }
}
