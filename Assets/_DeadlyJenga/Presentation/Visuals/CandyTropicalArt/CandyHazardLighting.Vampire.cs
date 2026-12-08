using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt
{
    // Vampire lighting that works without post-processing (Q20: Quest renders no post, so the old view grade never
    // showed there). The ambient light drops to Power Outage darkness, so shade is deep, while the sun burns brighter
    // than normal, so sunlit surfaces separate sharply. When the local survivor stands in the sun, everything is lit
    // brighter and washed out as well. The view grade (VampireGrade) still adds to this where post-processing runs.
    public sealed partial class CandyHazardLighting
    {
        // Power Outage's ambient light: the darkness reference for vampire shade.
        public static readonly Color OutageAmbientSky = new Color(.014f, .017f, .030f), OutageAmbientEquator = new Color(.009f, .012f, .024f), OutageAmbientGround = new Color(.007f, .006f, .014f);
        public const float VampireShadeOfOutage = .9f;
        AmbientMode vampireAmbientMode;
        float vampireAmbientIntensity;

        // The vampire look for one moment. sunBlend: 0 = the player is in shade, 1 = the player stands in the sun.
        public static void VampireLook(float sunBlend, Color baseSky, Color baseEquator, Color baseGround, float baseSun,
            out Color sky, out Color equator, out Color ground, out float sunIntensity)
        {
            float s = Mathf.Clamp01(sunBlend);
            sky = Color.Lerp(OutageAmbientSky * VampireShadeOfOutage, baseSky * 1.2f, s);
            equator = Color.Lerp(OutageAmbientEquator * VampireShadeOfOutage, baseEquator * 1.2f, s);
            ground = Color.Lerp(OutageAmbientGround * VampireShadeOfOutage, baseGround * 1.2f, s);
            sunIntensity = Mathf.Lerp(Mathf.Max(1.6f, baseSun * 1.5f), Mathf.Max(2.6f, baseSun * 2.4f), s);
        }
        bool vampireLighting;
        Color vampireAmbientSky,vampireAmbientEquator,vampireAmbientGround,vampireSunColor;
        float vampireSunIntensity;
        Quaternion vampireSunRotation;
        Light vampireLight;
        bool vampireApplied,vampireLightApplied;
        Color vampireWrittenSky,vampireWrittenEquator,vampireWrittenGround,vampireWrittenSunColor;
        float vampireWrittenSunIntensity;
        Quaternion vampireWrittenSunRotation;
        void BeginVampireLighting()
        {
            if(!vampireLighting)
            {
                vampireLighting=true;
                vampireAmbientMode=RenderSettings.ambientMode;
                vampireAmbientIntensity=RenderSettings.ambientIntensity;
                vampireAmbientSky=RenderSettings.ambientSkyColor;
                vampireAmbientEquator=RenderSettings.ambientEquatorColor;
                vampireAmbientGround=RenderSettings.ambientGroundColor;
            }
            else if(vampireApplied)
            {
                if(RenderSettings.ambientSkyColor!=vampireWrittenSky)vampireAmbientSky=RenderSettings.ambientSkyColor;
                if(RenderSettings.ambientEquatorColor!=vampireWrittenEquator)vampireAmbientEquator=RenderSettings.ambientEquatorColor;
                if(RenderSettings.ambientGroundColor!=vampireWrittenGround)vampireAmbientGround=RenderSettings.ambientGroundColor;
            }
            if(vampireLight!=sun)
            {
                RestoreVampireLight();
                vampireLight=sun;
                if(vampireLight)
                {
                    vampireSunIntensity=vampireLight.intensity;
                    vampireSunRotation=vampireLight.transform.rotation;
                    vampireSunColor=vampireLight.color;
                }
            }
            else if(vampireLight&&vampireLightApplied)
            {
                if(!Mathf.Approximately(vampireLight.intensity,vampireWrittenSunIntensity))vampireSunIntensity=vampireLight.intensity;
                if(vampireLight.color!=vampireWrittenSunColor)vampireSunColor=vampireLight.color;
                if(Quaternion.Angle(vampireLight.transform.rotation,vampireWrittenSunRotation)>.01f)vampireSunRotation=vampireLight.transform.rotation;
            }
        }
        void DrawVampireShade(Camera view)
        {
            if(!vampireLighting)BeginVampireLighting();
            VampireLook(Mathf.SmoothStep(0,1,vampireSunBlend),vampireAmbientSky,vampireAmbientEquator,vampireAmbientGround,vampireSunIntensity,
                out var sky,out var equator,out var ground,out float sunIntensity);
            // Flat colour ambient, as Power Outage uses: skybox ambient would ignore these colours.
            RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientIntensity=1;
            RenderSettings.ambientSkyColor=sky;
            RenderSettings.ambientEquatorColor=equator;
            RenderSettings.ambientGroundColor=ground;
            if(vampireLight)
            {
                vampireLight.intensity=sunIntensity;
                vampireLight.color=Color.Lerp(vampireSunColor,new Color(1,.92f,.78f),.35f);
                vampireWrittenSunIntensity=vampireLight.intensity;
                vampireWrittenSunColor=vampireLight.color;
                vampireWrittenSunRotation=vampireLight.transform.rotation;
                vampireLightApplied=true;
            }
            vampireWrittenSky=RenderSettings.ambientSkyColor;
            vampireWrittenEquator=RenderSettings.ambientEquatorColor;
            vampireWrittenGround=RenderSettings.ambientGroundColor;
            vampireApplied=true;
        }
        void EndVampireLighting(bool restoreSceneLighting = true)
        {
            exposure=0;
            EndVampireGrade();
            if(!vampireLighting)return;
            vampireLighting=false;
            if(vampireApplied && restoreSceneLighting)
            {
                if(RenderSettings.ambientSkyColor==vampireWrittenSky)RenderSettings.ambientSkyColor=vampireAmbientSky;
                if(RenderSettings.ambientEquatorColor==vampireWrittenEquator)RenderSettings.ambientEquatorColor=vampireAmbientEquator;
                if(RenderSettings.ambientGroundColor==vampireWrittenGround)RenderSettings.ambientGroundColor=vampireAmbientGround;
                if(RenderSettings.ambientMode==AmbientMode.Trilight)RenderSettings.ambientMode=vampireAmbientMode;
                if(Mathf.Approximately(RenderSettings.ambientIntensity,1))RenderSettings.ambientIntensity=vampireAmbientIntensity;
            }
            vampireApplied=false;
            RestoreVampireLight();
        }
        void RestoreVampireLight()
        {
            if(vampireLight&&vampireLightApplied)
            {
                if(Mathf.Approximately(vampireLight.intensity,vampireWrittenSunIntensity))vampireLight.intensity=vampireSunIntensity;
                if(Quaternion.Angle(vampireLight.transform.rotation,vampireWrittenSunRotation)<=.01f)vampireLight.transform.rotation=vampireSunRotation;
                if(vampireLight.color==vampireWrittenSunColor)vampireLight.color=vampireSunColor;
            }
            vampireLight=null;
            vampireLightApplied=false;
        }
        void DestroyVampireShade(){EndVampireLighting();}
    }
}
