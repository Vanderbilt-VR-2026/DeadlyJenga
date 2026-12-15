using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // Approved per-weapon sounds (24 Nov 2026): four recorded takes per cue, picked at random.
    // Clips live in Resources/CandyAudio/WeaponSuite as "<weapon>_<cue>_01..04".
    public static partial class CandyWeaponSuite
    {
        const int Takes = 4;
        static readonly Dictionary<string, CandyAudioCue> cues = new Dictionary<string, CandyAudioCue>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => cues.Clear();

        // A routed cue may be culled by the mixer. Return false only when there is no
        // approved cue for this action, so a cull never revives an old fallback sound.
        public static bool Play(EquipmentActionFrame action, bool tutorial = false)
        {
            var engine = CandyAudioEngine.Instance;
            if (!engine) return false;
            int owner = action.actor?.GetHashCode() ?? 0;

            if (action.action == EquipmentAction.Shot)
            {
                string melee = MeleeId(action);
                if (melee != null)
                {
                    bool played = RouteCue(engine, melee, "swing", action.position, owner);
                    // Arsenal melee publishes Impact on confirmed contact. Only the role sword
                    // carries its confirmed contact on Shot.
                    if (action.kind == EquipmentKind.MurderSword && action.endpoints != null && action.endpoints.Length > 0)
                    {
                        var point = action.endpoints[0];
                        played |= RouteCue(engine, melee, HitsPlayer(point) ? "hit-player" : "hit-block", point, owner);
                    }
                    return played;
                }

                string gun = RangedId(action);
                if (action.kind >= EquipmentKind.MidnightMintLMG && action.kind <= EquipmentKind.MelonRush)
                {
                    var mid = action.endpoints != null && action.endpoints.Length > 0
                        ? Vector3.Lerp(action.position, action.endpoints[0], .45f) : action.position;
                    RouteCue(engine, gun, "flight", mid, owner);
                }
                if (gun == null) return false;
                if (action.kind == EquipmentKind.DinerDashLong && action.rocketCandyVariant == 22)
                    RouteCue(engine,gun,"empty",action.position,owner);
                if (action.kind == EquipmentKind.BananaSplit && action.rocketCandyVariant < 2)
                    RouteCue(engine,gun,"seat",action.position,owner);
                // The wrist laser fires every 0.1 s: its ignition and hum come from Held instead.
                bool fired = action.kind == EquipmentKind.WristLaser || RouteCue(engine, gun, "fire", action.position, owner);
                // These older guns report contact only in Shot. Arsenal guns publish an authoritative
                // Impact as a separate action, so playing their endpoints would duplicate it.
                if (ImpactOnShot(action.kind) && action.endpoints != null)
                {
                    float range = EndpointRange(action.kind, action.shotgun);
                    int heard = 0;
                    foreach (var end in action.endpoints)
                    {
                        if (heard >= 2) break;
                        if ((end - action.position).magnitude >= range - .12f) continue;
                        RouteCue(engine, gun, "impact", end, owner);
                        heard++;
                    }
                }
                return fired;
            }

            if (action.action == EquipmentAction.Impact)
            {
                string melee = MeleeId(action);
                if (melee != null)
                    return RouteCue(engine, melee, !tutorial && HitsPlayer(action.position) ? "hit-player" : "hit-block", action.position, owner);
                string gun = RangedId(action);
                return gun != null && RouteCue(engine, gun, "impact", action.position, owner);
            }

            if (action.action == EquipmentAction.Reload && action.kind == EquipmentKind.ChainGun)
                return RouteCue(engine, "chaingun", "overheat", action.position, owner);
            if (action.action == EquipmentAction.Reload && action.kind >= EquipmentKind.MapleWaffleSix &&
                action.kind <= EquipmentKind.MelonRush)
                return RouteCue(engine,RangedId(action),"reload",action.position,owner);
            if (PlayHandling(action)) return true;
            if (action.action == EquipmentAction.Reload && action.kind == EquipmentKind.Blaster)
                return RouteCue(engine, "alien-blaster", "vent", action.position, owner);
            // Approved 25 Nov 2026: bubble pop + clack on pickup, pop-and-clatter when a player dies holding a weapon.
            if (action.action == EquipmentAction.Pickup)
                return RouteCue(engine, "weapon-pickup", "grab", action.position, owner);
            if (action.action == EquipmentAction.Drop && DiedHolding(action.actor))
                return RouteCue(engine, "weapon-drop", "death-drop", action.position, owner);
            return false;
        }

        // The weapon falls while the player is still "dying", so check the match frame's flags.
        static bool DiedHolding(string actor)
        {
            var frame = MatchRuntime.Current?.Frame;
            if (frame?.players == null || string.IsNullOrEmpty(actor)) return false;
            foreach (var player in frame.players)
                if (player != null && player.id == actor) return !player.alive || player.dying;
            return false;
        }

        static string RangedId(EquipmentActionFrame action) => action.kind switch
        {
            EquipmentKind.Blaster => "alien-blaster",
            EquipmentKind.SheriffHammer => "sheriff",
            EquipmentKind.DualRifle => action.shotgun ? "duplex-shotgun" : "duplex-rifle",
            EquipmentKind.PoweredArmor => "iron-suit",
            EquipmentKind.RocketLauncher => "rpg",
            EquipmentKind.DualUzi => "spikers",
            EquipmentKind.ChainGun => "chaingun",
            EquipmentKind.GrenadeLauncher => "sugar-corps",
            EquipmentKind.WristLaser => "wrist-laser",
            EquipmentKind.NeedleDrill => "needle-drill",
            EquipmentKind.StockPistol => "stock-pistol",
            EquipmentKind.MidnightMintLMG => "MidnightMintLMG",
            EquipmentKind.JawbreakerLMG => "JawbreakerLMG",
            EquipmentKind.WaferDouble => "WaferDouble",
            EquipmentKind.CherryColaReserve => "CherryColaReserve",
            EquipmentKind.PretzelPinwheel => "PretzelPinwheel",
            EquipmentKind.MapleWaffleSix => "MapleWaffleSix",
            EquipmentKind.DinerDashLong => "DinerDashLong",
            EquipmentKind.BananaSplit => "BananaSplit",
            EquipmentKind.CherryTwistBonbon => "CherryTwistBonbon",
            EquipmentKind.BreakTimeAR => "BreakTimeAR",
            EquipmentKind.CherryMetalFlintlock => "CherryMetalFlintlock",
            EquipmentKind.MelonRush => "MelonRush",

            EquipmentKind.CompactSidearm => "compact-sidearm",
            EquipmentKind.Chainsaw when action.shotgun => "saw-shooter",
            EquipmentKind.LaserAxe when action.shotgun => "storm-axe-bolt",
            _ => null
        };

        static string MeleeId(EquipmentActionFrame action) => action.kind switch
        {
            EquipmentKind.MurderSword => "murderer-sword",
            EquipmentKind.MacaronMaul => "MacaronMaul",
            EquipmentKind.GlazeChain => "GlazeChain",
            EquipmentKind.GeodePop => "GeodePop",
            EquipmentKind.FudgeTwins => "FudgeTwins",
            EquipmentKind.BearKnuckles => "BearKnuckles",
            EquipmentKind.HoneyHavoc => "HoneyHavoc",
            EquipmentKind.BarbedBat => "barbed-bat",
            EquipmentKind.SawStaff => "saw-staff",
            EquipmentKind.Dagger => "dagger",
            EquipmentKind.BoxingGlove => "boxing-glove",
            EquipmentKind.LaserClaws => "laser-claws",
            EquipmentKind.FlamingMarshmallow => "flaming-marshmallow",
            EquipmentKind.LaserAxe when !action.shotgun => "storm-axe",
            EquipmentKind.Chainsaw when !action.shotgun => "chainsaw",   // Q21: had no melee sounds
            _ => null
        };

        // These legacy cast modes publish their impact as a short endpoint on Shot.
        // Keep the same range for travel visuals and audio classification.
        internal static float EndpointRange(EquipmentKind kind, bool alternate)
        {
            if (kind == EquipmentKind.None) return 0;
            if (alternate && kind == EquipmentKind.DualRifle) return 14f;
            if (alternate && kind == EquipmentKind.SheriffHammer) return 18f;
            return EquipmentSpecifications.Get(kind).range;
        }

        static bool ImpactOnShot(EquipmentKind kind) => kind is EquipmentKind.DualRifle or EquipmentKind.SheriffHammer;

        static bool RouteCue(CandyAudioEngine engine, string weapon, string cue, Vector3 position, int owner)
        {
            var sound = Cue(weapon, cue);
            if (sound == null) return false;
            engine.PlayCue(sound, position, cue is "swing" or "hit-player" or "hit-block" ? 1.3f : 1f, owner);
            return true;
        }

        // Trigger-held sounds, called every frame per player: chaingun spin up/down and the
        // wrist laser's ignition, hum and cut-off. Returns true when it voiced this weapon.
        public static bool Held(Transform player, EquipmentKind kind, bool held, bool wasHeld, bool local)
        {
            var engine = CandyAudioEngine.Instance;
            if (!engine || !player) return false;
            int owner = player.GetInstanceID();
            if (kind == EquipmentKind.ChainGun)
            {
                if (held && !wasHeld) Emit(engine, "chaingun", "spinup", player.position, owner, local);
                else if (!held && wasHeld) Emit(engine, "chaingun", "spindown", player.position, owner, local);
                return true;
            }
            if (kind == EquipmentKind.WristLaser)
            {
                if (held && !wasHeld) Emit(engine, "wrist-laser", "fire", player.position, owner, local);
                if (held) engine.LoopCue(Cue("wrist-laser", "loop"), player, .8f, local);
                else if (wasHeld) Emit(engine, "wrist-laser", "stop", player.position, owner, local);
                return true;
            }
            return false;
        }

        // A one-off sound from this weapon's approved set (for example "spikers", "shatter").
        public static bool PlayExtra(string weapon, string cue, Vector3 position, int owner = 0)
        {
            var engine = CandyAudioEngine.Instance;
            return engine && Emit(engine, weapon, cue, position, owner);
        }

        // Keeps a looping sound from the approved set on a moving object (for example "rpg", "flight").
        public static void Loop(string weapon, string cue, Transform owner, float intensity, bool local = false, float pitch = 1)
        {
            var engine = CandyAudioEngine.Instance;
            if (engine) engine.LoopCue(Cue(weapon, cue), owner, intensity, local, pitch);
        }

        static bool HitsPlayer(Vector3 point) =>
            Physics.CheckSphere(point, .14f, 1 << Layers.Survivor, QueryTriggerInteraction.Collide);

        static bool Emit(CandyAudioEngine engine, string weapon, string cue, Vector3 position, int owner, bool local = false)
        {
            var sound = Cue(weapon, cue);
            return sound != null && engine.PlayCue(sound, position, 1, owner, 1, local);
        }

        internal static System.Collections.IEnumerator WarmMelee(EquipmentActionFrame action)
        {
            string weapon = MeleeId(action);
            if (weapon == null) yield break;
            // Start all takes asynchronously during the draw, before a random take is requested.
            var pending = new List<ResourceRequest>(3 * Takes);
            int count = action.kind >= EquipmentKind.MacaronMaul && action.kind <= EquipmentKind.HoneyHavoc ? 3 : Takes;
            foreach (string cue in new[] { "swing", "hit-block", "hit-player" })
            {
                string key = weapon + "_" + cue;
                if (cues.ContainsKey(key)) continue;
                for (int i = 1; i <= count; i++)
                    pending.Add(Resources.LoadAsync<AudioClip>(ClipPath(key, i)));
            }
            foreach (var request in pending)
            {
                if (!request.isDone) yield return request;
                if (request.asset is AudioClip clip && clip.loadState == AudioDataLoadState.Unloaded)
                    clip.LoadAudioData();
            }
            // Use the normal cache, including any synchronous fallback from an immediate swing.
            Cue(weapon, "swing");
            Cue(weapon, "hit-block");
            Cue(weapon, "hit-player");
        }

        internal static System.Collections.IEnumerator WarmHurt(string cue)
        {
            string key = "body_" + cue;
            if (cues.ContainsKey(key)) yield break;
            var takes = new List<AudioClip>(Takes);
            for (int i = 1; i <= Takes; i++)
            {
                var request = Resources.LoadAsync<AudioClip>(ClipPath(key, i));
                yield return request;
                if (request.asset is AudioClip clip)
                {
                    if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
                    while (clip.loadState == AudioDataLoadState.Loading) yield return null;
                    takes.Add(clip);
                }
            }
            CacheCue("body", cue, key, takes);
        }

        internal static void PlayHurt(bool heavy, Vector3 position, int owner)
        {
            var engine = CandyAudioEngine.Instance;
            if (!engine) return;
            string key = heavy ? "body_hurt-heavy" : "body_hurt-light";
            if (cues.TryGetValue(key, out var sound))
            {
                if (sound != null) engine.PlayCue(sound, position, 1, owner);
                return;
            }
            engine.StartCoroutine(PlayWhenLoaded(engine, key, position, owner));
        }

        static System.Collections.IEnumerator PlayWhenLoaded(CandyAudioEngine engine, string key, Vector3 position, int owner)
        {
            CandyAudioCue sound;
            while (!cues.TryGetValue(key, out sound)) yield return null;
            if (sound != null) engine.PlayCue(sound, position, 1, owner);
        }

        static string ClipPath(string key, int take) =>
            "CandyAudio/WeaponSuite/" + key + "_" + take.ToString("00");
        static readonly Unity.Profiling.ProfilerMarker LoadCueMarker = new("DJ.Feedback.LoadWeaponCue");
        static CandyAudioCue Cue(string weapon, string cue)
        {
            string key = weapon + "_" + cue;
            if (cues.TryGetValue(key, out var found)) return found;
            using var measurement = LoadCueMarker.Auto();
            var takes = new List<AudioClip>(Takes);
            for (int i = 1; i <= Takes; i++)
            {
                var clip = Resources.Load<AudioClip>(ClipPath(key, i));
                if (clip) takes.Add(clip);
            }
            return CacheCue(weapon, cue, key, takes);
        }

        static CandyAudioCue CacheCue(string weapon, string cue, string key, List<AudioClip> takes)
        {
            if (takes.Count == 0) { cues[key] = null; return null; }

            bool fire = cue == "fire";
            bool swing = cue == "swing";
            bool melee = swing || cue is "hit-player" or "hit-block";
            bool explosion = weapon is "rpg" or "sugar-corps" or "storm-axe-bolt" && cue == "impact";
            var made = new CandyAudioCue
            {
                sound = CandySignatureSounds.Id("suite/" + key),
                displayName = weapon + " " + cue,
                category = "Weapons",
                variants = takes.ToArray(),
                bus = CandyBus.Character,
                // Q21: gunfire, swings and hits were too quiet and faded out too close, so distant fights went unheard.
                volume = fire || melee ? 1f : explosion ? .95f : .9f,
                pitch = new Vector2(.98f, 1.02f),
                loop = cue.EndsWith("-loop", System.StringComparison.Ordinal) || cue == "player-crackle",
                cooldown = weapon == "chaingun" ? .045f : weapon == "wrist-laser" && cue == "impact" ? .3f : .03f,
                maxVoices = weapon == "chaingun" ? 3 : 6,
                priority = explosion ? 30 : fire ? 45 : melee ? 48 : 70,
                minDistance = explosion ? 6 : fire ? 6 : melee ? 4 : 3,
                maxDistance = explosion ? 160 : fire ? 150 : swing ? 35 : 90
            };
            if (weapon == "water-pistol" && fire) made.volume = 1f;
            if (weapon == "water-pistol" && cue is "slosh-low" or "slosh" or "slosh-high" or "open" or "pour-loop" or "seat")
            {
                made.minDistance = .8f;
                made.maxDistance = 10;
                made.maxVoices = 3;
                made.priority = 90;
            }
            if (weapon == "pickup")
            {
                made.volume = cue == "idle-loop" ? .28f : .6f;
                made.minDistance = 1.5f;
                made.maxDistance = cue == "idle-loop" ? 10 : 18;
                made.maxVoices = 3;
                made.priority = cue == "idle-loop" ? 100 : 76;
            }
            cues[key] = made;
            return made;
        }
    }
}
