using System;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    public sealed class CreatureMotionAsset : ScriptableObject
    {
        [Serializable] public class Cue { public string name; public float time; }
        [Serializable] public class Clip
        {
            public string name;
            public int first, count;
            public float duration;
            public Cue[] events;
            public Texture2D poses;
            // The body's middle (average of all vertices) in model space for each frame. Poses live on the
            // GPU, so this is how scripts know where the body really is (sea splashes, Q99).
            public Vector3[] centres;
        }
        public Mesh mesh;
        public Vector3 low, span;
        public Clip[] clips;
    }
}
