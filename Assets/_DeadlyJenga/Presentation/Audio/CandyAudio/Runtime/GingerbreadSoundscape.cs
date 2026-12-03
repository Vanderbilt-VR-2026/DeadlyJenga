using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    public sealed class GingerbreadSoundscape : MonoBehaviour
    {
        static GingerbreadSoundscape instance;
        public static bool Active => instance && instance.isActiveAndEnabled;
        readonly List<Rigidbody> roofs = new();
        Rigidbody hearth, bell;
        float nextBind, nextClock, nextSlide, nextExposure, wind;
        void OnEnable()
        {
            instance = this;
            nextClock = Time.time + 12;
            nextSlide = Time.time + 7;
        }

        void OnDisable() { if (instance == this) instance = null; }

        void Bind(IWorldQuery world)
        {
            roofs.Clear();
            foreach (var body in world.Blocks)
            {
                if (!body) continue;
                string name = body.name;
                if (name.StartsWith("Holly & Hearth") && name.Contains("joined shell")) hearth = body;
                if (name.Contains("belfry") && name.EndsWith("body 00052")) bell = body;
                if (name.IndexOf("roof", StringComparison.OrdinalIgnoreCase) >= 0) roofs.Add(body);
            }
        }

        void Update()
        {
            var engine = CandyAudioEngine.Instance;
            var world = Services.World;
            if (!engine || !engine.Listener || world == null) return;
            if ((!hearth || !bell || !hearth.gameObject.activeInHierarchy) && Time.time >= nextBind)
            {
                nextBind = Time.time + 1;
                Bind(world);
            }

            var ear = engine.Listener.position;
            if (Time.time >= nextExposure)
            {
                nextExposure = Time.time + .4f;
                wind = Physics.Raycast(ear, Vector3.up, 18, ~(1 << Layers.Survivor), QueryTriggerInteraction.Ignore) ? .22f : 1;
            }
            engine.Loop(CandySound.GingerPineWind, engine.Listener, wind, true, 1, 1-wind);
            if (hearth) engine.Loop(CandySound.GingerTavernHearth, hearth.transform, 1);
            if (bell && Time.time >= nextClock)
            {
                engine.Play(CandySound.GingerClockToll, bell.worldCenterOfMass, 1, bell.GetInstanceID());
                nextClock = Time.time + UnityEngine.Random.Range(72f, 108f);
            }
            if (Time.time < nextSlide) return;
            nextSlide = Time.time + UnityEngine.Random.Range(17f, 32f);
            Rigidbody choice = null;
            int nearby = 0;
            foreach (var roof in roofs)
            {
                if (!roof || !roof.gameObject.activeInHierarchy || (roof.worldCenterOfMass - ear).sqrMagnitude > 18*18) continue;
                if (UnityEngine.Random.Range(0, ++nearby) == 0) choice = roof;
            }
            if (choice) engine.Play(CandySound.GingerEaveSlip, choice.worldCenterOfMass, 1, choice.GetInstanceID());
        }
    }
}
