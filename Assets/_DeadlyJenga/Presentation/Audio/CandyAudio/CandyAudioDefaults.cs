using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // The editor and the game resolve the same defaults. Clips are only made when requested.
    public static class CandyAudioDefaults
    {
        public static CandyAudioCue Find(CandySound sound)
        {
            if (Array.IndexOf(CandyGiftShopSound.Sounds, sound) >= 0) return CandyGiftShopSound.DefaultCue(sound);
            if (sound == CandySound.LastLightOverTheBasin)
            {
                // Keep the original resource key and cue ID for existing banks.
                var clip = Resources.Load<AudioClip>("CandyAudio/Extinction/Last Light Over the Basin");
                return clip ? new CandyAudioCue { sound = sound, variants = new[] { clip }, bus = CandyBus.Music,
                    displayName = "Fire in the Sky", loop = true, volume = .68f, pitch = Vector2.one, priority = 85 } : null;
            }
            if (CandyTsunamiSounds.Contains(sound))
            {
                var tsunami = new Dictionary<CandySound, CandyAudioCue>();
                CandyTsunamiSounds.AddDefaults(tsunami);
                if (tsunami.TryGetValue(sound, out var recordedWave)) return recordedWave;
            }
            if (CandyDisasterSuite.Contains(sound))
            {
                var suite = new Dictionary<CandySound, CandyAudioCue>();
                CandyDisasterSuite.AddDefaults(suite);
                if (suite.TryGetValue(sound, out var recordedDisaster)) return recordedDisaster;
            }
            if (CandyMeteorSounds.Contains(sound))
            {
                var meteor = new Dictionary<CandySound, CandyAudioCue>();
                CandyMeteorSounds.AddDefaults(meteor);
                if (meteor.TryGetValue(sound, out var recorded)) return recorded;
            }
            if (Array.IndexOf(CandyBreathing.Sounds, sound) >= 0) return CandyBreathing.DefaultCue(sound);
            if (Array.IndexOf(CandyDisasterSounds.Sounds, sound) >= 0) return CandyDisasterSounds.DefaultCue(sound);
            if (Array.IndexOf(CandyWeaponSounds.Sounds, sound) >= 0) return CandyWeaponSounds.DefaultCue(sound);
            if (Array.IndexOf(CandyJaguarSounds.Sounds, sound) >= 0) return CandyJaguarSounds.DefaultCue(sound);
            if (Array.IndexOf(CandyPlayerSounds.Sounds, sound) >= 0) return CandyPlayerSounds.DefaultCue(sound);
            if (Array.IndexOf(CandyUnderwaterAudio.Sounds, sound) >= 0) return CandyUnderwaterAudio.DefaultCue(sound);
            var cues = new Dictionary<CandySound, CandyAudioCue>();
            if (sound >= CandySound.KrakenRise && sound <= CandySound.KrakenRetreat) CandyKrakenSounds.AddDefaults(cues);
            if (CandySoundSuite.Contains(sound)) CandySoundSuite.AddDefaults(cues);
            return cues.TryGetValue(sound, out var result) ? result : null;
        }

        public static void AddMissing(Dictionary<CandySound, CandyAudioCue> cues)
        {
            Add(new[] { CandySound.LastLightOverTheBasin }, Find);
            Add(CandyGiftShopSound.Sounds, CandyGiftShopSound.DefaultCue);
            Add(CandyBreathing.Sounds, CandyBreathing.DefaultCue);
            CandyMeteorSounds.AddDefaults(cues);
            CandyTsunamiSounds.AddDefaults(cues);
            CandyDisasterSuite.AddDefaults(cues);
            Add(CandyDisasterSounds.Sounds, CandyDisasterSounds.DefaultCue);
            Add(CandyWeaponSounds.Sounds, CandyWeaponSounds.DefaultCue);
            Add(CandyJaguarSounds.Sounds, CandyJaguarSounds.DefaultCue);
            Add(CandyPlayerSounds.Sounds, CandyPlayerSounds.DefaultCue);
            CandyKrakenSounds.AddDefaults(cues);
            CandySoundSuite.AddDefaults(cues);
            Add(CandyUnderwaterAudio.Sounds, CandyUnderwaterAudio.DefaultCue);
            void Add(CandySound[] sounds, Func<CandySound,CandyAudioCue> factory)
            {
                foreach (var sound in sounds) if (!cues.ContainsKey(sound))
                {
                    var cue = factory(sound);
                    if (cue != null) cues.Add(sound, cue);
                }
            }
        }

        public static CandyAudioCue Copy(CandyAudioCue cue)
        {
            if (cue == null) return null;
            return new CandyAudioCue {
                sound = cue.sound, enabled = cue.enabled,
                displayName = cue.displayName, category = cue.category, triggerNotes = cue.triggerNotes,
                variants = cue.variants == null ? Array.Empty<AudioClip>() : (AudioClip[])cue.variants.Clone(),
                bus = cue.bus, volume = cue.volume, pitch = cue.pitch, cooldown = cue.cooldown,
                maxVoices = cue.maxVoices, priority = cue.priority, minDistance = cue.minDistance,
                maxDistance = cue.maxDistance, loop = cue.loop, output = cue.output
            };
        }
    }
}
