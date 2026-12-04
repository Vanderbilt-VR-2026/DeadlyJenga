using UnityEngine;

namespace DeadlyJenga.CandyArt
{
    // One switch for the cheap look grade inside the candy ocean, sand and plastic shaders
    // (Shaders/CandyLookGrade.hlsl). 1 = on, 0 = the old colour exactly, for A/B checks.
    public static class CandyLookGrade
    {
        public const float Default = 1f;
        static readonly int Id = Shader.PropertyToID("_DJLookGrade");
        static float strength = Default;

        public static float Strength
        {
            get => strength;
            set { strength = Mathf.Clamp01(value); Shader.SetGlobalFloat(Id, strength); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply() => Strength = Default;
    }
}
