using UnityEngine;

namespace DeadlyJenga.CandyArt
{
    // Tornado v2 storm sky: while a tornado is on, the sky fades to the v2 render's look (near-black cloud deck,
    // dark slate zenith, a warm amber band at the horizon) and the sun and ambient light dim. Everything fades back
    // when it ends. The power outage and vampire looks own the lighting when they are on, so the storm steps aside.
    public sealed partial class CandyHazardLighting
    {
        const float StormFadeSeconds = 3f;
        static readonly Color StormZenith = new Color(.035f, .035f, .042f), StormHorizon = new Color(.42f, .32f, .22f);
        static readonly Color StormCloud = new Color(.07f, .06f, .055f), StormSun = new Color(.35f, .24f, .14f);
        Material stormSky, stormBaseSky;
        Light stormLight;
        float stormBlend, stormBaseSun, stormWrittenSun;
        Color stormBaseAmbientSky, stormBaseEquator, stormBaseGround, stormBaseSunColor;
        Color stormWrittenAmbientSky, stormWrittenEquator, stormWrittenGround, stormWrittenSunColor;
        Color stormBaseZenith, stormBaseHorizon, stormBaseCloud, stormBaseSkySun;
        float stormBaseCover;
        bool stormApplied;

        // Called every frame. wanted = a tornado is active; blocked = another lighting look owns the scene.
        void UpdateStormSky(bool wanted, bool blocked)
        {
            if (blocked) { stormBlend = 0; EndStormSky(); return; }
            stormBlend = Mathf.MoveTowards(stormBlend, wanted ? 1 : 0, Time.deltaTime / StormFadeSeconds);
            if (stormBlend <= 0) { EndStormSky(); return; }
            ApplyStormSky(Mathf.SmoothStep(0, 1, stormBlend));
        }

        void ApplyStormSky(float t)
        {
            if (!stormApplied)
            {
                stormApplied = true;
                stormBaseSky = RenderSettings.skybox;
                stormBaseAmbientSky = RenderSettings.ambientSkyColor;
                stormBaseEquator = RenderSettings.ambientEquatorColor;
                stormBaseGround = RenderSettings.ambientGroundColor;
                stormLight = sun;
                if (stormLight) { stormBaseSun = stormLight.intensity; stormBaseSunColor = stormLight.color; }
                // Copy the current sky so its island panorama and sun direction stay; only its colours change.
                var skyShader = Resources.Load<Shader>("CandyScenery/CandyScenicSky");
                if (stormBaseSky && stormBaseSky.shader == skyShader) stormSky = new Material(stormBaseSky);
                else if (skyShader) stormSky = new Material(skyShader);
                if (stormSky)
                {
                    stormSky.name = "Tornado storm sky (runtime)";
                    stormBaseZenith = stormSky.GetColor("_Zenith"); stormBaseHorizon = stormSky.GetColor("_Horizon");
                    stormBaseCloud = stormSky.GetColor("_Cloud"); stormBaseSkySun = stormSky.GetColor("_SunColor");
                    stormBaseCover = stormSky.GetFloat("_CloudCover");
                }
            }
            else
            {
                // Someone else changed a value since our last write: take it as the new baseline.
                if (RenderSettings.ambientSkyColor != stormWrittenAmbientSky) stormBaseAmbientSky = RenderSettings.ambientSkyColor;
                if (RenderSettings.ambientEquatorColor != stormWrittenEquator) stormBaseEquator = RenderSettings.ambientEquatorColor;
                if (RenderSettings.ambientGroundColor != stormWrittenGround) stormBaseGround = RenderSettings.ambientGroundColor;
                if (stormLight && !Mathf.Approximately(stormLight.intensity, stormWrittenSun)) stormBaseSun = stormLight.intensity;
                if (stormLight && stormLight.color != stormWrittenSunColor) stormBaseSunColor = stormLight.color;
            }
            if (stormSky)
            {
                stormSky.SetColor("_Zenith", Color.Lerp(stormBaseZenith, StormZenith, t));
                stormSky.SetColor("_Horizon", Color.Lerp(stormBaseHorizon, StormHorizon, t));
                stormSky.SetColor("_Cloud", Color.Lerp(stormBaseCloud, StormCloud, t));
                stormSky.SetColor("_SunColor", Color.Lerp(stormBaseSkySun, StormSun, t));
                stormSky.SetFloat("_CloudCover", Mathf.Lerp(stormBaseCover, .92f, t));
                RenderSettings.skybox = stormSky;
            }
            float dim = Mathf.Lerp(1, .38f, t);
            var warm = Color.Lerp(Color.white, new Color(1, .82f, .62f), t);
            RenderSettings.ambientSkyColor = stormWrittenAmbientSky = stormBaseAmbientSky * dim * warm;
            RenderSettings.ambientEquatorColor = stormWrittenEquator = stormBaseEquator * dim * warm;
            RenderSettings.ambientGroundColor = stormWrittenGround = stormBaseGround * dim * warm;
            if (stormLight)
            {
                stormLight.intensity = stormWrittenSun = stormBaseSun * Mathf.Lerp(1, .3f, t);
                stormLight.color = stormWrittenSunColor = Color.Lerp(stormBaseSunColor, new Color(1, .7f, .45f), t);
            }
        }

        void EndStormSky()
        {
            if (!stormApplied) return;
            stormApplied = false;
            if (RenderSettings.skybox == stormSky) RenderSettings.skybox = stormBaseSky;
            if (RenderSettings.ambientSkyColor == stormWrittenAmbientSky) RenderSettings.ambientSkyColor = stormBaseAmbientSky;
            if (RenderSettings.ambientEquatorColor == stormWrittenEquator) RenderSettings.ambientEquatorColor = stormBaseEquator;
            if (RenderSettings.ambientGroundColor == stormWrittenGround) RenderSettings.ambientGroundColor = stormBaseGround;
            if (stormLight)
            {
                if (Mathf.Approximately(stormLight.intensity, stormWrittenSun)) stormLight.intensity = stormBaseSun;
                if (stormLight.color == stormWrittenSunColor) stormLight.color = stormBaseSunColor;
            }
            stormLight = null;
            if (stormSky) Destroy(stormSky);
            stormSky = null;
        }
    }
}
