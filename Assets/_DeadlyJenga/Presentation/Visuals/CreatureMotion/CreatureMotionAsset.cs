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
        }
        public Mesh mesh;
        public Vector3 low, span;
        public Clip[] clips;
    }
}
