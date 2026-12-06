using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    static class CandySoundSuite
    {
        internal static bool Contains(CandySound sound)
            => sound >= CandySound.ScoreboardOpen && sound <= CandySound.HealthRegenerating || IsVipCue(sound) || IsMarinaCue(sound) || IsHomeCue(sound);

        internal static void TerminalFocus(ref string current, string next)
        {
            if (current == next) return;
            if (current != null) Local(CandySound.HomeUnhover);
            current = next;
            if (current != null) Local(CandySound.HomeHover);
        }

        internal static bool IsHomeCue(CandySound sound) => sound >= CandySound.HomeHover && sound <= CandySound.HomeClick;

        static bool IsVipCue(CandySound sound) => sound >= CandySound.VipDesignationChanged && sound <= CandySound.VipOwnEliminated;

        internal static bool IsMarinaCue(CandySound sound) =>
            sound >= CandySound.MarinaNavigate && sound <= CandySound.MatchCountdownStart;

        // The quieter UI and recovery recordings need more lift than impact transients.
        internal static float MixGain(CandySound sound) => sound switch
        {
            CandySound.ScoreboardOpen or CandySound.PointScored or CandySound.RoundResults or
            CandySound.StaminaLow or CandySound.StaminaUsable => 2f,
            // Q11: regeneration repeats while healing; at 2x it was far too loud in the headset.
            CandySound.HealthRegenerating => .8f,
            CandySound.HitConfirm or CandySound.KillConfirm => 1.3f,
            _ when IsVipCue(sound) || IsMarinaCue(sound) || IsHomeCue(sound) => 1f,
            // Q112: map scores are lifted to the Waterpark score's loudness (CandyScoreLevels).
            _ => Contains(sound) ? 1.65f : CandyScoreLevels.Gain(sound)
        };

        public static void AddDefaults(Dictionary<CandySound,CandyAudioCue> cues)
        {
            AddHomeDefaults(cues);
            for(int index=(int)CandySound.ScoreboardOpen;index<=(int)CandySound.HealthRegenerating;index++)
            {
                var sound=(CandySound)index;
                if(cues.ContainsKey(sound))continue;
                var clip=Resources.Load<AudioClip>("CandyAudio/SoundSuite/"+sound);
                if(!clip)continue;
                bool nearby=sound==CandySound.NearbyHit||sound==CandySound.NearbyShot||sound==CandySound.NearbyDeath;
                cues.Add(sound,new CandyAudioCue
                {
                    sound=sound,variants=new[]{clip},bus=nearby?CandyBus.Character:CandyBus.UI,
                    volume=nearby?.8f:1,pitch=Vector2.one,minDistance=nearby?3f:1.4f,maxDistance=42,
                    cooldown=0,maxVoices=8,priority=nearby?58:26
                });
            }
            for (var sound = CandySound.VipDesignationChanged; sound <= CandySound.VipOwnEliminated; sound++)
            {
                if (cues.ContainsKey(sound)) continue;
                var clip = Resources.Load<AudioClip>("CandyAudio/SoundSuite/" + sound);
                if (!clip) continue;
                cues.Add(sound, new CandyAudioCue
                {
                    sound = sound, variants = new[] { clip }, bus = CandyBus.UI, pitch = Vector2.one,
                    volume = sound == CandySound.VipDesignationChanged ? .67f : .86f,
                    cooldown = 0, maxVoices = 2, priority = 17
                });
            }
            for (var sound = CandySound.MarinaNavigate; sound <= CandySound.MatchCountdownStart; sound++)
            {
                if (cues.ContainsKey(sound)) continue;
                if (sound == CandySound.MarinaDisasterSelect)
                {
                    if (!cues.TryGetValue(CandySound.DisasterWarningTone, out var warning))
                        warning = CandyDisasterSounds.DefaultCue(CandySound.DisasterWarningTone);
                    if (warning?.variants?.Length > 0)
                        cues.Add(sound, new CandyAudioCue
                        {
                            sound = sound, bus = CandyBus.UI, variants = warning.variants, pitch = Vector2.one,
                            volume = warning.volume * .23f, priority = 27, cooldown = .15f, maxVoices = 1
                        });
                    continue;
                }
                var clip = Resources.Load<AudioClip>("CandyAudio/SoundSuite/" + sound);
                if (clip)
                    cues.Add(sound, new CandyAudioCue
                    {
                        sound = sound, bus = CandyBus.UI, variants = new[] { clip }, pitch = Vector2.one,
                        volume = sound == CandySound.MatchCountdownStart ? .8f : .65f,
                        priority = sound >= CandySound.MatchCountdownTick ? 16 : 24,
                        cooldown = .04f, maxVoices = 2
                    });
            }
        }

        static void AddHomeDefaults(Dictionary<CandySound,CandyAudioCue> cues)
        {
            for (var sound = CandySound.HomeHover; sound <= CandySound.HomeClick; sound++)
            {
                if (cues.ContainsKey(sound)) continue;
                var clip = Resources.Load<AudioClip>("CandyAudio/SoundSuite/" + sound);
                if (!clip) continue;
                cues.Add(sound, new CandyAudioCue
                {
                    sound = sound, variants = new[] { clip }, bus = CandyBus.UI,
                    volume = sound == CandySound.HomeClick ? .83f : .63f,
                    pitch = Vector2.one, cooldown = .075f, maxVoices = 1, priority = 30
                });
            }
        }

        public static void Local(CandySound sound)
            => CandyAudioEngine.Instance?.Play(sound,Vector3.zero,local:true);

        internal static void PlayMarinaChoice(string id, bool key = false, bool cancelStart = false)
        {
            CandySound cue = id switch
            {
                "play-stop" or "map-cancel" or "leave" or "abandon-host" or "leave-guest" => CandySound.MarinaCancel,
                "marina-play" when cancelStart => CandySound.MarinaCancel,
                "marina-play" or "marina-host" or "join" or "host" or "accept-invite" or "map-select" or
                "marina-match-action" or "request-accept" => CandySound.MarinaConfirm,
                "play-pvp" or "play-survival" or "play-custom" or "marina-join" or "marina-nearby" or
                "marina-settings" or "marina-modes" or "marina-maps" or "marina-style" => CandySound.MarinaNavigate,
                _ when key => CandySound.MarinaKey,
                _ when id.StartsWith("play-auto") || id.Contains("-map-") => CandySound.MarinaConfirm,
                _ when id.Contains("back") || id.EndsWith("-prev") || id.EndsWith("-previous") ||
                    id.EndsWith("-next") || id.Contains("scroll") => CandySound.MarinaBack,
                _ when id.Contains("cancel") || id.EndsWith("-deny") => CandySound.MarinaCancel,
                _ when id.Contains("confirm") => CandySound.MarinaConfirm,
                _ => CandySound.MarinaChoose
            };
            Local(cue);
            if (id == "play-pvp") Local(CandySound.MarinaSwordClash);
            else if (id == "play-survival") Local(CandySound.MarinaDisasterSelect);
        }

        public static CandySound FromMatch(MatchSoundCue cue) => cue switch
        {
            MatchSoundCue.HitConfirm=>CandySound.HitConfirm,
            MatchSoundCue.KillConfirm=>CandySound.KillConfirm,
            MatchSoundCue.PersonalHit=>CandySound.PersonalHit,
            MatchSoundCue.PersonalShot=>CandySound.PersonalShot,
            MatchSoundCue.NearbyHit=>CandySound.NearbyHit,
            MatchSoundCue.NearbyShot=>CandySound.NearbyShot,
            MatchSoundCue.PlayerDeath=>CandySound.PlayerKilled,
            MatchSoundCue.IslandDeath=>CandySound.IslandDeath,
            MatchSoundCue.DrowningDeath=>CandySound.DrowningDeath,
            _=>CandySound.NearbyDeath
        };
    }
}
