using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;

namespace DeadlyJenga.CandyAudio.Editor
{
    public sealed class CandySoundEntry
    {
        public CandySound id;
        public string title, category, trigger, symbol;
        public bool direct;
        public Func<CandyAudioCue> fallback;
        public readonly List<CandySoundUse> uses = new();
    }
    public sealed class CandySoundUse
    {
        public string path, text;
        public int line;
    }

    public static class CandySoundCatalog
    {
        static Dictionary<string,List<CandySoundUse>> sourceCache;
        public static void RefreshSourceIndex() => sourceCache = null;
        public static string Label(string value) => Regex.Replace(value ?? "", "(?<=[a-z0-9])([A-Z])", " $1");
        public static CandyAudioCue Authored(CandyAudioBank bank, CandySound id)
            => bank && bank.cues != null ? Array.Find(bank.cues, c => c != null && c.sound == id) : null;

        public static List<CandySoundEntry> Build(CandyAudioBank bank)
        {
            var entries = new List<CandySoundEntry>();
            foreach (CandySound id in Enum.GetValues(typeof(CandySound)))
            {
                var captured = id;
                entries.Add(new CandySoundEntry { id = id, title = Label(id.ToString()), category = Category(id),
                    trigger = Describe(id), symbol = "CandySound." + id, fallback = () => CandyAudioDefaults.Find(captured) });
            }
            foreach(var species in Resources.LoadAll<CandyAudioBank>("CreatureSounds"))
                foreach(var cue in species.cues)
                    entries.Add(new CandySoundEntry { id=cue.sound, title=cue.displayName, category=cue.category,
                        trigger=cue.triggerNotes, symbol=cue.sound==CandyDirectAudio.Gulls?"MarinaGullAmbience":"CreatureSoundRig.Sample",
                        direct=cue.sound==CandyDirectAudio.Gulls, fallback=()=>cue });
            foreach (var cue in EgyptianCowboySoundscape.CreateCues().Append(EgyptianCowboySoundscape.CreateScore()))
                entries.Add(new CandySoundEntry { id = cue.sound, title = cue.displayName, category = cue.category,
                    trigger = cue.triggerNotes, symbol = "EgyptianCowboySoundscape", fallback = () => cue });
            AddDirect(entries, CandyDirectAudio.Home, "Home menu / Shorebreak", "Music / Menus", "CandyHomeMusic",
                "Loops while the home screen is active; stops when the home screen closes.", "CandyMenuMusic/Shorebreak-Home");
            AddDirect(entries, CandyDirectAudio.Lobby, "Lobby / Ready Set Splash", "Music / Menus", "CandyLobbyMusic",
                "Loops while the local player is present in the lobby. Pauses when the player leaves for the match.", "CandyMenuMusic/ReadySetSplash-Lobby");
            AddDirect(entries, CandyDirectAudio.Mariachi, "Marina mariachi set", "Map ambience / Marina", "MarinaResidentAudio",
                "3D from the trumpet player each time the three musicians perform their set (about every 40 seconds in the Marina lobby). Full volume at the stand, leads the plaza, faint at the map's far edge; the lobby music steps back nearby while it plays.", "MarinaFoley/MariachiSet", CandyBus.Music, false);
            entries.Add(new CandySoundEntry {
                id = CandyDirectAudio.BlackwaterCall, direct = true, title = "Spinosaurus territorial call",
                category = "Map ambience / Extinction Event", symbol = "FossilBasinSwimmer.SamplePose",
                trigger = "From the muzzle as the swimming animal rears and opens its jaw, once per patrol.",
                fallback = () => new CandyAudioCue { sound = CandyDirectAudio.BlackwaterCall, bus = CandyBus.Ambience,
                    volume = 1, pitch = Vector2.one, variants = new[] { AssetDatabase.LoadAssetAtPath<AudioClip>(
                        AssetDatabase.GUIDToAssetPath("97ea9652c205411b93fc8ed3cb13280a")) } }
            });

            AddDirect(entries, CandyDirectAudio.EstuarineAir, "Dusk canopy and birdsong", "Map ambience / Extinction Event",
                "ExtinctionSoundscape.Update", "Palm rustle, soft coos and short canopy whistles above the shore.", "CandyAudio/Extinction/Dusk air", CandyBus.Ambience, true);
            AddDirect(entries, CandyDirectAudio.TarShore, "Tar at the footings", "Map ambience / Extinction Event",
                "ExtinctionSoundscape.Update", "Gentle overlapping laps and droplets at the three low shore stations.", "CandyAudio/Extinction/Tar shore", CandyBus.Ambience, true);
            AddDirect(entries, CandyDirectAudio.IslandCalls, "Offshore answering calls", "Map ambience / Extinction Event",
                "ExtinctionSoundscape.Update", "Hollow low calls and a high answering whistle rotate between the three Jurassic islands.", "CandyAudio/Extinction/Island antiphony", CandyBus.Ambience, false);
            AddDirect(entries, CandyDirectAudio.BlackwaterEntry, "Spinosaurus water entry", "Map ambience / Extinction Event",
                "ExtinctionSoundscape.PatrolAudio.WaterEntry", "The snout or chest enters the water at speed.", "CandyAudio/Extinction/Blackwater entry", CandyBus.Ambience, false);

            AddDirect(entries, CandyDirectAudio.SpinoSnort, "Spino surfacing snort", "Map ambience / Extinction Event",
                "FossilBasinSwimmer.SamplePose", "Muzzle clears the surface.", "CandyAudio/Extinction/Spino surfacing snort", CandyBus.Ambience, false);
            AddDirect(entries, CandyDirectAudio.SpinoRake, "Spino claw rake", "Map ambience / Extinction Event",
                "FossilBasinSwimmer.SamplePose", "A claw strokes through the surface.", "CandyAudio/Extinction/Spino claw rake", CandyBus.Ambience, false);
            AddDirect(entries, CandyDirectAudio.SpinoWake, "Spino sail wake", "Map ambience / Extinction Event",
                "FossilBasinSwimmer.SamplePose", "Quiet wake during fin-only swimming.", "CandyAudio/Extinction/Spino sail wake", CandyBus.Ambience, true);
            AddDirect(entries, CandyDirectAudio.SpinoLaunch, "Spino breach launch", "Map ambience / Extinction Event",
                "FossilBasinSwimmer.SamplePose", "Underwater thrust before the breach.", "CandyAudio/Extinction/Spino breach launch", CandyBus.Ambience, false);

            entries.Add(new CandySoundEntry { id = CandySignatureSounds.Id("ice-castle/FrostRace"),
                title = "Frost Race (full score)", category = "Maps / Ice Castle", symbol = "CandyAudioWorld.Update",
                trigger = "Starts at the opening in an Ice Castle match and repeats on the Music bus.",
                fallback = () => IceCastleAmbience.Score });
            string[] polarTitles = { "Floe coast", "Blue grotto", "Palace glass" };
            string[] polarTriggers = { "Wind and surf recede under cover and carry further near the two water channels.",
                "Retired grotto audition. Manual preview only.", "Retired palace audition. Manual preview only." };
            for (int i = 0; i < IceCastleAmbience.Layers.Length; i++)
            {
                int layer = i;
                entries.Add(new CandySoundEntry { id = CandySignatureSounds.Id("ice-castle/" + IceCastleAmbience.Layers[i]),
                    title = polarTitles[i], category = "Maps / Ice Castle", symbol = "IceCastleAmbience.Mix",
                    trigger = polarTriggers[i], fallback = () => IceCastleAmbience.Describe(layer) });
            }
            string[] actionTitles = { "Brig canvas fills", "Brig rigging takes load", "Frosted stair step", "Coastal slab enters water" };
            string[] actionTriggers = { "Periodic local gust at the imported sail.", "Rigging strains shortly after a sail gust.",
                "Grounded stride on an imported stair step or frosted tread.", "A falling glacier slab crosses the waterline." };
            foreach (IceCastleAmbience.Action action in Enum.GetValues(typeof(IceCastleAmbience.Action)))
            {
                var cue = IceCastleAmbience.DescribeAction(action);
                entries.Add(new CandySoundEntry { id = cue.sound, title = actionTitles[(int)action], category = "Maps / Ice Castle",
                    symbol = action == IceCastleAmbience.Action.Stair ? "CandyPlayerAudio.LateUpdate" :
                        action == IceCastleAmbience.Action.Slab ? "CandyAudioWorld.Splash" : "CandyAudioWorld.ShipSounds",
                    trigger = actionTriggers[(int)action], fallback = () => cue });
            }
            foreach (MarinaHarborSounds.Sound harbor in Enum.GetValues(typeof(MarinaHarborSounds.Sound)))
            {
                var cue = MarinaHarborSounds.Describe(harbor);
                bool step = harbor is MarinaHarborSounds.Sound.SandStep or MarinaHarborSounds.Sound.WoodStep;
                entries.Add(new CandySoundEntry { id = cue.sound, title = cue.displayName, category = cue.category,
                    symbol = step ? "CandyPlayerAudio.LateUpdate" : "CandyBoatAudio.Update", trigger = cue.triggerNotes, fallback = () => cue });
            }
            foreach (EquipmentKind kind in Enum.GetValues(typeof(EquipmentKind)))
            {
                if (kind <= EquipmentKind.PoweredArmor || kind == EquipmentKind.FlyingHand) continue;
                foreach (EquipmentAction action in Enum.GetValues(typeof(EquipmentAction)))
                {
                    if (action == EquipmentAction.Bash) continue;
                    AddWeapon(entries, kind, action, false);
                    if (action == EquipmentAction.Shot) AddWeapon(entries, kind, action, true);
                }
            }
            // Older weapons also use signatures for reload and global murder-mystery reports.
            foreach (var kind in new[] { EquipmentKind.MurderSword, EquipmentKind.SheriffHammer, EquipmentKind.DualRifle, EquipmentKind.Blaster })
                AddWeapon(entries, kind, EquipmentAction.Reload, false);
            AddWeapon(entries, EquipmentKind.MurderSword, EquipmentAction.Shot, false);
            AddWeapon(entries, EquipmentKind.SheriffHammer, EquipmentAction.Shot, false);
            foreach (var emote in Emotes.Survivor.Concat(Emotes.Hand))
            {
                if (Enum.TryParse<CandySound>(emote, out _)) continue;
                string captured = emote;
                entries.Add(new CandySoundEntry { id = CandySignatureSounds.Id("emote/" + emote), title = Label(emote), category = "Player / Emotes",
                    symbol = "CandySignatureSounds.PlayEmote", trigger = "Emote '" + emote + "' reported by the player audio observer. Hand-only emotes need that observer to invoke the cue; see source references.",
                    fallback = () => CandySignatureSounds.DescribeEmote(captured) });
            }
            for (int i = 0; i < CandyWildlifeAudio.Species.Length; i++)
            {
                string species = CandyWildlifeAudio.Species[i];
                entries.Add(new CandySoundEntry { id = (CandySound)(900 + i), title = Label(species), category = "Wildlife / Calls",
                    symbol = "CandyWildlifeAudio", trigger = "Nearest eligible " + species + " within 18 m. Each animal waits 7–15 seconds between calls; wildlife calls share a 1.2-second global gap.",
                    fallback = () => CandyWildlifeAudio.Cue(species) });
            }
            foreach(CandyWildlifeAudio.BeachCall call in Enum.GetValues(typeof(CandyWildlifeAudio.BeachCall)))
                entries.Add(new CandySoundEntry { id=(CandySound)(920+(int)call), title=call.ToString(),
                    category="Wildlife / Marina",symbol="CandyWildlifeAudio.PlayBeach",
                    trigger=call==CandyWildlifeAudio.BeachCall.Panda?"Near the resident beach panda":"Spatial call or water crossing on the active ocean",
                    fallback=()=>CandyWildlifeAudio.BeachCue(call) });
            var ninja = new[] {
                ("Rain", "rain", "Steady rain in Ninja Temple", true),
                ("Wind", "bamboo wind", "Wind through temple bamboo", true),
                ("Water", "lake", "Temple lake ambience", true),
                ("Gong", "gong", "Lantern gong event, heard globally", false),
                ("Poof", "smoke bomb", "Lantern knock/drop or a player entering dying state", false),
                ("Chime", "lantern chime", "Lantern grab, steal and flee accents", false),
                ("Steal", "koto steal", "Lantern stolen from its carrier", false),
                ("Whoosh", "spirit whoosh", "Lantern spirit flees", false),
                ("Hum", "lantern hum", "Spatial loop attached to the lantern", true),
                ("Taiko", "taiko", "Temple taiko bed follows match tension", true),
                ("Clack", "hyoshigi", "Occasional positional temple clack", false)
            };
            foreach (var item in ninja)
            {
                var captured = item;
                entries.Add(new CandySoundEntry { id = DeadlyJenga.NinjaArt.NinjaSounds.SoundId("Ninja " + item.Item2),
                    title = item.Item1, category = "Maps / Ninja Temple", symbol = "NinjaSounds." + item.Item1,
                    trigger = item.Item3 + ".", direct = item.Item4, fallback = () => new CandyAudioCue {
                        sound = DeadlyJenga.NinjaArt.NinjaSounds.SoundId("Ninja " + captured.Item2),
                        variants = new[] { (AudioClip)typeof(DeadlyJenga.NinjaArt.NinjaSounds).GetProperty(captured.Item1).GetValue(null) },
                        bus = captured.Item4 ? CandyBus.Ambience : CandyBus.World, volume = 1, loop = captured.Item4,
                        minDistance = 4, maxDistance = 70, priority = 40, cooldown = .05f, maxVoices = 3, pitch = new Vector2(.97f,1.03f) } });
            }
            if (bank && bank.cues != null) foreach (var cue in bank.cues)
            {
                if (cue == null) continue;
                var entry = entries.Find(e => e.id == cue.sound);
                if (entry == null) { entry = new CandySoundEntry { id = cue.sound, title = "Custom " + (int)cue.sound, category = "Custom / Unsorted", trigger = "Manual emitter or authored event binding.", symbol = "" }; entries.Add(entry); }
                if (!string.IsNullOrWhiteSpace(cue.displayName)) entry.title = cue.displayName;
                if (!string.IsNullOrWhiteSpace(cue.category)) entry.category = cue.category;
                if (!string.IsNullOrWhiteSpace(cue.triggerNotes)) entry.trigger = cue.triggerNotes;
            }
            AddHandling(entries);
            IndexSources(entries);
            return entries.OrderBy(e => e.category).ThenBy(e => e.title).ToList();
        }

        static void AddHandling(List<CandySoundEntry> entries)
        {
            void Add(string weapon, string cue, string trigger, string symbol = "CandyWeaponSuite.PlayHandling")
            {
                var sound = CandySignatureSounds.Id("suite/" + weapon + "_" + cue);
                var existing = entries.Find(entry => entry.id == sound);
                if (existing == null)
                {
                    existing = new CandySoundEntry { id = sound };
                    entries.Add(existing);
                }
                existing.title ??= Label((weapon + " " + cue).Replace('-', ' '));
                existing.category ??= "Combat / Approved handling";
                existing.trigger = trigger;
                existing.symbol = symbol;
                existing.fallback = () => CandyWeaponSuite.DescribeHandling(weapon, cue);
            }

            foreach (var weapon in new[] { "chaingun", "compact-sidearm", "needle-drill", "rpg", "saw-shooter",
                "sheriff", "spikers", "stock-pistol", "storm-axe", "sugar-corps", "wrist-laser" })
                Add(weapon, "reload", "Accepted magazine reload begins.");
            Add("water-pistol", "fire", "Accepted shot from the mounted water pistol.", "CandyWaterPistolShots.PresentShot");
            Add("water-pistol", "slosh-low", "The drawn reservoir jolts with less than 30% juice.", "CandyWaterPistolShots.LateUpdate");
            Add("water-pistol", "slosh-high", "The nearly full reservoir jolts with little air space.", "CandyWaterPistolShots.LateUpdate");
            Add("water-pistol", "slosh", "The reservoir jolts with 30% to 74% juice.", "CandyWaterPistolShots.LateUpdate");
            Add("water-pistol", "open", "The blue stopper lifts from the reservoir.", "CandyWaterPistolShots.SampleReservoir");
            Add("water-pistol", "pour-loop", "Juice flows during the animated refill window.", "CandyWaterPistolShots.SampleReservoir");
            Add("water-pistol", "seat", "The stopper snaps back into its seat.", "CandyWaterPistolShots.SampleReservoir");
            Add("water-pistol", "pass", "A water pistol bullet passes within 1.5 metres of the listener.", "CandyBulletTrails.TryPassSound");
            Add("sheriff", "impact", "Confirmed Sheriff or mounted Water Pistol impact, including Marina practice.", "CandyWeaponFeedback");
            Add("alien-blaster", "reload", "The Blaster starts its heat vent.", "CandyPlayerAudio");
            Add("duplex", "reload", "Audition only. Duplex has no magazine reload action.");
            foreach (var weapon in new[] { "duplex", "saw-shooter", "stock-pistol", "storm-axe" })
                Add(weapon, "mode", "An accepted weapon mode switch changes the model.");
            Add("chainsaw", "swing", "Chainsaw (saw mode) melee swing is accepted.", "CandyWeaponSuite.Play");
            Add("chainsaw", "hit-block", "Chainsaw melee Impact lands on a block or surface.", "CandyWeaponSuite.Play");
            Add("chainsaw", "hit-player", "Chainsaw melee Impact lands on a player.", "CandyWeaponSuite.Play");
            foreach (CandyTutorialSounds.Cue cue in Enum.GetValues(typeof(CandyTutorialSounds.Cue)))
            {
                var made = CandyTutorialSounds.Describe(cue);
                var entry = entries.Find(e => e.id == made.sound);
                if (entry == null) entries.Add(entry = new CandySoundEntry { id = made.sound });
                entry.title = made.displayName; entry.category = made.category; entry.trigger = made.triggerNotes;
                entry.symbol = "CandyTutorialSounds.Play"; entry.fallback = () => made;
            }
            Add("weapon", "draw", "A weapon is drawn in a match or in Marina combat practice.", "CandyWeaponFeedback");
            Add("weapon", "holster", "A weapon is holstered in a match or in Marina combat practice.", "CandyWeaponFeedback");
            Add("weapon", "swap", "A weapon is swapped in a match or in Marina combat practice.", "CandyWeaponFeedback");
            Add("weapon-pickup", "grab", "A player takes a weapon without swapping the held one.", "CandyWeaponFeedback");
            Add("barbed-bat", "swing", "An accepted bat swing passes through air or hits a target, including Marina practice.", "CandyWeaponFeedback");
            Add("barbed-bat", "hit-block", "The bat hits a block or the purple Marina practice target.", "CandyWeaponFeedback");
            Add("compact-sidearm", "fire", "The Compact Sidearm fires in a match or in Marina combat practice.", "CandyWeaponFeedback");
            Add("compact-sidearm", "impact", "A Compact Sidearm shot reaches a confirmed contact in a match or in Marina combat practice.", "CandyWeaponFeedback");
            Add("weapon", "drop", "A living player drops a weapon.");
            Add("weapon", "dry-fire", "Audition only. Empty trigger attempts have no presentation event.");
            Add("weapon", "bash-hit", "An accepted bash contacts a target.");
            Add("weapon", "bash-whiff", "An accepted bash misses.");
            Add("iron-suit", "ignition", "Equipping the Iron Suit starts its powered state.");
            Add("iron-suit", "shutdown", "Holstering the Iron Suit ends its powered state.");
            Add("iron-suit", "thrust-loop", "Loops while the drawn Iron Suit is thrusting.", "CandyPoweredSuitFeedback");
            Add("needle-drill", "spin-loop", "Loops while the drawn drill trigger is held.", "CandyPlayerAudio");
            Add("spikers", "stick", "A Spiker crystal embeds in a surface.", "CandyArsenalEffects.Spike");
            Add("storm-axe", "charge", "The drawn axe enters its powered bolt mode.", "CandyPlayerAudio.ObserveAxeAudio");
            Add("storm-axe", "charged-loop", "Spatial electricity while the drawn axe is in bolt mode.", "CandyPlayerAudio.ObserveAxeAudio");
            Add("storm-axe", "player-crackle", "Quiet owner-only crackle while the drawn axe is in bolt mode.", "CandyPlayerAudio.ObserveAxeAudio");
            Add("chaingun", "overheat", "The accepted final shot exhausts the Chaingun heat capacity.", "CandyWeaponSuite.Play");
            Add("chaingun", "cool-vent", "The drawn Chaingun vents after the authoritative overheat lock begins.", "CandyPlayerAudio");
            Add("sugar-corps", "bounce", "Audition only. The launcher detonates on contact and emits no bounce event.");
            Add("pickup", "spawn", "A nearby weapon pickup becomes ready.", "CandyEquipmentView.ShowPickup");
            Add("pickup", "idle-loop", "Loops near an available weapon pickup until collection or despawn.", "CandyEquipmentView.ShowPickup");
            Add("body", "death", "The survivor enters their death reaction.", "CandyPlayerReactions.Cue");
            Add("climb", "creak-loop", "Local grip strain rises below 35% stamina during a climb and fades when the player releases or vaults.", "CandyPlayerAudio.ObserveStamina");
            Add("stamina", "drain-loop", "Loops while the local survivor loses stamina outside the strained-grip loop.", "CandyPlayerAudio.ObserveStamina");
            Add("stamina", "empty", "The local survivor reaches stamina exhaustion.", "CandyPlayerAudio.ObserveStamina");
        }

        static void AddDirect(List<CandySoundEntry> entries, CandySound id, string title, string category, string symbol, string trigger, string resource, CandyBus bus = CandyBus.Music, bool loop = true)
        {
            entries.Add(new CandySoundEntry { id = id, title = title, category = category, symbol = symbol, direct = true, trigger = trigger,
                fallback = () => new CandyAudioCue { sound = id, variants = new[] { Resources.Load<AudioClip>(resource) }, volume = 1,
                    pitch = Vector2.one, bus = bus, loop = loop } });
        }
        static void AddWeapon(List<CandySoundEntry> entries, EquipmentKind kind, EquipmentAction action, bool wide)
        {
            string key = kind + "/" + action + (action == EquipmentAction.Shot ? wide ? "/wide" : "/precision" : "");
            entries.Add(new CandySoundEntry { id = CandySignatureSounds.Id(key), category = "Combat / " + Label(kind.ToString()),
                title = Label(action.ToString()) + (action == EquipmentAction.Shot ? wide ? " · alternate" : " · primary" : ""),
                trigger = "Equipment action " + action + " for " + kind + (action == EquipmentAction.Shot ? (wide ? ", shotgun/alternate flag true." : ", shotgun/alternate flag false.") : ".") +
                    " Consumed once from the match equipment-action sequence; only plays when that weapon actually emits this action. Editing a sound does not add weapon abilities.",
                symbol = "CandySignatureSounds", fallback = () => CandySignatureSounds.DescribeWeapon(new EquipmentActionFrame { kind = kind, action = action, shotgun = wide }) });
        }

        static string Category(CandySound sound)
        {
            if (sound is CandySound.MarinaCandyLift or CandySound.MarinaCandySnap or CandySound.MarinaCandyChew) return "Lobby / Marina gift shop";
            if (sound >= CandySound.HomeHover && sound <= CandySound.HomeClick) return "UI / Menus and results";
            if (sound == CandySound.LastLightOverTheBasin) return "Music / Extinction Event";
            string s = sound.ToString();
            if (s.StartsWith("Kraken")) return "Disasters / Kraken";
            if (s.StartsWith("Wave") || s == "PuddleDrain") return "Disasters / Tsunami";
            if (s.StartsWith("Acid")) return "Disasters / Acid rain";
            if (s.StartsWith("Tornado") || s.StartsWith("Cyclone")) return "Disasters / Tornado";
            if (s.StartsWith("Earth")) return "Disasters / Earthquake";
            if (s.StartsWith("Meteor") || s.StartsWith("Planet")) return "Disasters / Meteors and planet";
            if (s.StartsWith("Fire")) return "Disasters / Fire";
            if (s.StartsWith("Frost")) return "Disasters / Ice";
            if (s.StartsWith("Power") || s.StartsWith("Outage")) return "Disasters / Power outage";
            if (s.StartsWith("Vampire")) return "Disasters / Vampire";
            if (s.StartsWith("Rewind")) return "Disasters / Rewind";
            if (s.StartsWith("LowGravity")) return "Disasters / Low gravity";
            if (s == "PlayerHeal") return "Player / Health and death";
            if (s.StartsWith("Disaster")) return "Disasters / Warnings";
            if (s.StartsWith("Weapon") || s.Contains("Shot") || s.Contains("Hit") && !s.StartsWith("Block") || s.Contains("Kill")) return "Combat / Shared feedback";
            if (s.StartsWith("Suit")) return "Combat / Iron suit";
            if (s.StartsWith("Jaguar")) return "Wildlife / Jaguar";
            if (s.StartsWith("Block") || s == "StructureLean") return "World / Blocks";
            if (s.StartsWith("Island")) return "World / Sinking island";
            if (s.StartsWith("Hand") || s.StartsWith("Finger") || s.StartsWith("Rubber") || s == "PushImpact") return "Flying hand / Movement and contact";
            if (s.StartsWith("Climb") || s.StartsWith("Vault") || s.StartsWith("Breath") || s.StartsWith("Grip") || s.StartsWith("Stamina")) return "Player / Climbing and stamina";
            if (s.StartsWith("Footstep") || s.StartsWith("Land") || s == "Jump" || s == "FallWind" || s == "PlayerSplash") return "Player / Movement";
            if (s.StartsWith("Player") || s.StartsWith("Health") || s.Contains("Death")) return "Player / Health and death";
            if (s.StartsWith("Beam") || s.StartsWith("Spawn") || s.StartsWith("Respawn") || s == "LobbyLaunch") return "Player / Travel and spawning";
            if (s.StartsWith("Ginger") && sound != CandySound.GingerbreadMusic) return "Map ambience / Gingerbread Kingdom";
            if (sound is CandySound.WaterparkMusic or CandySound.WalledCastleMusic or CandySound.CargoMusic or CandySound.ObstacleCircuitMusic or CandySound.PileupMusic) return "Music / Match";
            if (s.StartsWith("Waterpark")) return "Map ambience / Waterpark";
            if (s == "BeachWind" || s == "Surf") return "Map ambience / Ocean";
            if (s == "Music" || sound == CandySound.GingerbreadMusic) return "Music / Match";
            if (s.StartsWith("Marina") || s.StartsWith("MatchCountdown")) return "UI / Marina terminal and countdowns";
            if (s.StartsWith("Vip")) return "UI / VIP";
            if (s == "UiClick" || s.StartsWith("Score") || s.StartsWith("Point") || s == "RoundResults" || s == "ClaimWin") return "UI / Menus and results";
            return "Player / Emotes";
        }
        static string Describe(CandySound sound)
        {
            string s = sound.ToString();
            if (s.StartsWith("Kraken")) return "Kraken " + Label(s.Substring(6)).ToLowerInvariant() + " phase, observed from the active tentacle/creature presentation. Only the active phase requests the cue; spatial falloff and voice limits apply.";
            if (s.StartsWith("Weapon")) return "Shared equipment feedback for " + Label(s.Substring(6)).ToLowerInvariant() + ". Newer weapons use their own Combat subcategory; source references show which actions use this shared cue.";
            if (s.StartsWith("Jaguar")) return "Jaguar " + Label(s.Substring(6)).ToLowerInvariant() + " state or enemy action. Local damage/death events and movement observation are deduplicated by the wildlife observer.";
            if (Emotes.Survivor.Contains(s) || Emotes.Hand.Contains(s)) return "GameEvents.Emoted reports '" + s + "' for this character. The player audio observer plays it once when the character is within 70 m of the listener. " + CandyAudioStudio.Description(sound);
            return sound switch {
                CandySound.FootstepCandy => "Grounded travel passes the step-distance threshold while not climbing or vaulting. A downward surface check selects this cue for non-sand surfaces; minimum step gap is 0.19 s. Gain follows movement speed.",
                CandySound.FootstepSand => "Same grounded step-distance trigger as candy footsteps, but the surface is tagged Sand or the ground check finds no surface. Minimum step gap is 0.19 s. The Marina lobby's sand and wood use the lobby footsteps instead.",
                CandySound.Jump => "Character leaves the ground with upward speed above 2 m/s, outside a vault.",
                CandySound.LandSoft => "Character becomes grounded after more than 0.1 s airborne, with recorded falling speed at or below 5 m/s.",
                CandySound.LandHard => "Character becomes grounded after more than 0.1 s airborne, with recorded falling speed above 5 m/s. Gain grows with falling speed.",
                CandySound.VaultGrunt => "Movement state reports a new vault count; emitted once for that vault.",
                CandySound.ClimbPlant => "Climbing begins, a new vault is reported, or a moving climbing grip settles into contact. Repeated grip plants are limited to one per hand per 0.25 s.",
                CandySound.ClimbGrunt => "Character moves vertically during climbing, at a spaced interval of roughly 1.5–2.1 s.",
                CandySound.ClimbRelease => "Character leaves climbing state without entering a vault.",
                CandySound.FallWind => "Continuous loop while downward speed exceeds 3 m/s, outside climbing and vaulting. Gain and pitch rise with falling speed.",
                CandySound.Spawn => "The survivor's movement-audio observer initializes. Jaguar actors use their own audio instead.",
                CandySound.Respawn => "The movement observer detects a position jump greater than 4 m in one frame and resets its step/fall history. Includes teleports, not only respawns.",
                CandySound.BreathExertion => "Local player is climbing with nonempty stamina, input is active, and tsunami immersion is below 30%. Uses the reserved breathing loop voice.",
                CandySound.BreathRecovery => "Local player has partially depleted stamina but is no longer climbing. Stops once stamina is full, input is paused, or the player is submerged.",
                CandySound.BreathExhausted => "Local stamina reaches zero. Paused input or substantial tsunami immersion suppresses this breathing loop.",
                CandySound.GripWarning => "Legacy grip-warning cue, also used by hand-look audio styling. Current player stamina warnings use Stamina Low/Empty/Usable; see linked callers.",
                CandySound.HandFlight => "Giant hand movement speed exceeds 0.5 m/s; loop gain and pitch increase with speed.",
                CandySound.BeachWind => "Ambient loop follows the listener. Height and exposure increase wind; shelter reduces and muffles it.",
                CandySound.WaterparkFlumeRun => "Supplied open slide panels carry a bright running stream. Dry panels fall silent.",
                CandySound.WaterparkDeckStep => "Grounded Waterpark footsteps slap against the wet deck.",
                CandySound.WaterparkStairStep => "A grounded step on a sloping Waterpark route sounds hollow underfoot.",
                CandySound.WaterparkCoast => "Low shore surf with distant gulls and a whistle recedes with elevation.",
                CandySound.WaterparkCut => "The first new water breach cracks open at its spilling edge.",
                CandySound.WalledCastleMusic => "Minstrel on the Wall plays from its opening and loops during Castle matches.",
                CandySound.PileupMusic => "Pressure Lock plays from its opening and loops during Pileup matches.",
                CandySound.ObstacleCircuitMusic => "Breakwater plays from its opening and loops during Obstacle Circuit matches.",
                CandySound.CargoMusic => "Dockside Machinery plays from its opening and loops during Cargo matches.",
                CandySound.WaterparkMusic => "Typhoon Ride plays from the opening and loops during Waterpark matches.",
                CandySound.WaterparkTipBell => "Three bell strokes and a wooden groan sound as the summit bucket begins to tip.",
                CandySound.WaterparkLatch => "A hollow latch catches when the bucket swings back upright.",
                CandySound.WaterparkWheelStop => "The wheel inlet loses supply and its ratchet chatters to a stop.",
                CandySound.WaterparkBreach => "Falling water hisses at the nearest active spill landing after a slide or river cut.",
                CandySound.WaterparkRiver => "Follows the nearest visibly wet lazy-river panel and recedes as the river drains.",
                CandySound.WaterparkWheel => "The lower wheel inlet and tipping pails modulate the paddle wash while supplied.",
                CandySound.WaterparkBucket => "A broad sheet of water roars during the summit bucket dump and fades as the flow stops.",
                CandySound.Surf => "Ambient ocean loop follows the listener, becoming quieter with height and muffled under shelter. Also the bed of the lobby live-map audio (LobbyLiveMapAudio) at the Showtime Plaza miniature while a visited match is live.",
                CandySound.GingerPineWind => "Outdoor wind softens and muffles below cover.",
                CandySound.GingerTavernHearth => "Spatial hearth and pub interior behind the tavern door.",
                CandySound.GingerClockToll => "An occasional distant toll at the physical clock bell.",
                CandySound.GingerEaveSlip => "Occasional powder slips from a nearby roof.",
                CandySound.GingerbreadMusic => "CandyAudioWorld plays Snowfall Over the Gables from its opening and loops during Gingerbread Kingdom matches.",
                CandySound.LastLightOverTheBasin => "Fire in the Sky plays from its opening and loops alongside the island soundscape while match music is enabled.",
                CandySound.Music => "Default match music when world music is enabled and no dedicated map, home or lobby score is active. Mix follows tension. During a lobby visit the map's score (this or its dedicated cue) also plays quietly as the live-map bed at the Showtime Plaza miniature (LobbyLiveMapAudio), and match sounds heard from the player-POV character play there through CandyAudioEngine.RemoteEar.",
                CandySound.BlockTap => "Block collision strength is at most 0.24; a small contact accent is selected.",
                CandySound.BlockHit => "Block collision strength is above 0.24 and at most 0.72; the medium impact is selected.",
                CandySound.BlockSmash => "Block collision strength exceeds 0.72, or presentation reports a block-break accent. Voice limits prevent every debris impact from overlapping.",
                CandySound.BlockScrape => "A block maintains contact with sliding speed above 0.25 m/s and collision impulse above 1. Loop gain follows sliding speed.",
                CandySound.DisasterHorn => "HazardStarted announcement horn, gated by the disaster feedback observer.",
                CandySound.DisasterTension => "Rising tension bed requested by active disaster feedback.",
                CandySound.WaveImpact => "Tsunami impact/contact report; gain follows reported strength.",
                CandySound.WaveSpray => "Spray and water contact accent from tsunami feedback.",
                CandySound.PuddleDrain => "Tsunami residual water drains away.",
                CandySound.MeteorWhistle => "Incoming meteor scream: a shower meteor will pass within reach of the listener in about two seconds.",
                CandySound.FingerFlex => "Giant hand finger bend or grip motion crosses its audio threshold.",
                CandySound.HandSwirl => "Giant hand motion accent reported by the hand observer.",
                CandySound.PushImpact => "Push/contact feedback from the giant hand.",
                CandySound.ClaimWin => "Giant hand victory claim is announced.",
                CandySound.IslandSink => "Legacy island sinking warning from hazard presentation.",
                CandySound.IslandSinking => "Host-selected island sinking warning for this listener.",
                CandySound.LobbyLaunch => "Lobby launch / round departure feedback.",
                CandySound.SpawnSlam => "Arrival contact after the player's fly-in.",
                CandySound.PlayerHeal => "Survivor health increases; deduplicated by the player audio observer.",
                CandySound.AcidRoofRain => "Rain patter when the listener has overhead shelter during acid rain. Fades with the shelter estimate.",
                CandySound.AcidSizzle => "Outdoor acid-rain bed, reduced and muffled under cover.",
                CandySound.AcidBurn => "Local player takes acid-rain damage while exposed.",
                CandySound.CycloneWind => "Loop while a tornado hazard is active; intensity follows proximity and strength.",
                CandySound.CycloneDebris => "Nearby tornado debris layer, scaled by proximity and ferocity.",
                CandySound.TornadoPass => "One-shot when a tornado makes a nearby pass.",
                CandySound.TornadoPressure => "Local pressure layer while the listener is inside the tornado.",
                CandySound.EarthRumble => "Continuous bed for an active earthquake.",
                CandySound.EarthJolt => "Initial earthquake jolt when the disaster starts.",
                CandySound.FireCrackle => "Fire disaster crackle loop while fire is active.",
                CandySound.FrostOnset => "Plays once when Icey first becomes active on this client.",
                CandySound.FrostCreak => "Recorded wind and ice loop while Icey is active. Level follows proximity and slipperiness.",
                CandySound.FrostFracture => "Medium block collision above 0.24 normalized impact strength during Icey. Plays at the contact.",
                CandySound.FrostBlockImpact => "Heavy block collision above 0.72 normalized impact strength during Icey. Plays at the contact.",
                CandySound.FrostSkid => "Local grounded survivor slows while still moving during Icey. Suppressed while climbing, vaulting, or input is paused.",
                CandySound.FrostThaw => "Plays once when active Icey disappears in the same session.",
                CandySound.LowGravityWarning => "Plays once when the Anti-Gravity warning countdown is announced.",
                CandySound.LowGravityOnset => "The field switches on when the hazard starts reducing gravity.",
                CandySound.LowGravityHum => "Pulsing field loop while Anti-Gravity reduces gravity. Level follows gravity reduction and listener proximity.",
                CandySound.LowGravityBlockLift => "A nearby loose block begins rising faster than 0.8 m/s during the field.",
                CandySound.LowGravityJump => "A survivor jumps within the low-gravity area.",
                CandySound.LowGravityBlockPass => "An unsupported drifting block is approaching and predicted to pass within 5 m of the listener.",
                CandySound.LowGravityBlockBump => "Two blocks collide while at least one was observed drifting in the field.",
                CandySound.LowGravityRestore => "The last active low-gravity field in the current session ends.",
                CandySound.LowGravityLanding => "A survivor or block that was airborne during the field makes a hard landing within three seconds of normal gravity returning.",
                CandySound.OutageWarning => "Electrical stutter when the Power Outage countdown is announced.",
                CandySound.PowerDown => "Breaker snap and discharge when the blackout begins.",
                CandySound.OutageHum => "Pulsing electrical bed during Power Outage.",
                CandySound.OutageFailedRestart => "A failed electrical restart after four seconds of blackout and then at ten-second intervals if the outage continues.",
                CandySound.OutageNeon => "Plays at the nearest selected neon block when the listener approaches within four metres.",
                CandySound.PowerUp => "Relay and motor restart when the blackout ends and normal lighting returns.",
                CandySound.MeteorFlyby => "Approaching meteor, with gain and pitch driven by distance.",
                CandySound.MeteorImpact => "MeteorLandContact is reported.", CandySound.MeteorWaterImpact => "MeteorWaterContact is reported.",
                CandySound.PlanetApproach => "Approaching planet-killer hazard, scaled by distance.",
                CandySound.PlanetImpact => "PlanetLandContact or PlanetWaterContact is reported.",
                CandySound.VampireSizzle => "Loop while the living local survivor is in direct sunlight during Vampire.",
                CandySound.VampireShade => "One-shot when the exposed local survivor moves into the shade cast by blocks during Vampire.",
                CandySound.RewindStart => "Rewind state changes from inactive to active.", CandySound.RewindBed => "Loop while rewind is active.",
                CandySound.RewindRelease => "Rewind finishes in the same session.",
                CandySound.HomeHover => "A clickable Home button or lobby terminal control gains pointer focus.",
                CandySound.HomeUnhover => "Pointer focus leaves a clickable Home button or lobby terminal control.",
                CandySound.MarinaCandyLift => "Marina accepts a candy claim and the visible item leaves its display. CandyGiftShopSound.Lift.",
                CandySound.MarinaCandySnap => "Hard candy reaches the mouth during an accepted claim. CandyGiftShopSound.Bite.",
                CandySound.MarinaCandyChew => "Soft candy reaches the mouth during an accepted claim. CandyGiftShopSound.Bite.",
                CandySound.HomeClick => "A mouse, gamepad or XR selection activates a Home button.",
                CandySound.MarinaNavigate => "Accepted Marina terminal button opens a new menu. Hover and denied input are silent.",
                CandySound.MarinaBack => "Accepted Back, tab paging, or scrolling at a main Marina terminal.",
                CandySound.MarinaChoose => "Accepted option, filter, or toggle at a main Marina terminal.",
                CandySound.MarinaConfirm => "Accepted launch, map start, or room action at a main Marina terminal.",
                CandySound.MarinaCancel => "Accepted cancel, leave, or stop action at a main Marina terminal.",
                CandySound.MarinaKey => "Accepted physical code entry key at the Marina Join terminal.",
                CandySound.MarinaSwordClash => "The Play cinema opens the PvP family, alongside the navigation click.",
                CandySound.MarinaDisasterSelect => "The Play cinema opens the Disaster Survival family. Reuses the incoming-disaster alert at 23% of the authored warning gain.",
                CandySound.MatchCountdownTick => "The live lobby launch, results, or round countdown reaches a new visible second from 5 through 2.",
                CandySound.MatchCountdownStart => "The live countdown reaches its final displayed second. Replaces the ordinary tick on 1.",
                CandySound.VipDesignationChanged => "CandyVipHudFeedback observes a new live VIP designation. Repeat snapshots do not play it again.",
                CandySound.VipRivalEliminated => "A rival VIP is eliminated without credit for the local player's team.",
                CandySound.VipTeamEliminatedRival => "The local player's team is credited with eliminating an opposing VIP.",
                CandySound.VipOwnEliminated => "The local player's designated VIP is eliminated.",
                CandySound.DisasterWarningTone => "Plays once when the local incoming disaster card opens or switches to a new warning. Countdown refreshes are silent.",
                CandySound.WaveRoar => "Nearby tsunami body roar, scaled by wave proximity.",
                CandySound.WaveDrawback => "Once per tsunami when its warning starts: the sea draining off the island.",
                CandySound.WaveCrest => "Loop at the crest while the wave is close to the listener.",
                CandySound.WaveLipCrash => "The curling lip slamming down, every 1.2-2.6 s while the crest is close.",
                CandySound.WaveSprayRain => "Loop near the listener for a few seconds after a splash column at a block.",
                CandySound.WaveSweptBlocks => "A block near the listener is being carried along by the wave.",
                CandySound.WaveBarrel => "Loop while the listener is under the curl (inside the barrel) but not underwater.",
                CandySound.AcidSplat => "Acid (lava, dry-ice) rain drop landing within 14 m of the listener; follows the rain landing sprites.",
                CandySound.AcidThunder => "Toxic storm thunder every 8-20 s while acid rain falls.",
                CandySound.EarthCrack => "Ground cracking open near the listener every 3-6 s during an earthquake.",
                CandySound.EarthGroan => "The tower straining, every 4-8 s during an earthquake.",
                CandySound.EarthRattle => "Loop at the tower while an earthquake shakes it.",
                CandySound.EarthAftershock => "Distant aftershocks 2.5 s and 7 s after an earthquake ends.",
                CandySound.FireRoar => "Loop at the nearest big burning cluster (fire mass) within 40 m.",
                CandySound.FireIgnite => "A block within 30 m catches fire.",
                CandySound.FireSugarPop => "Candy blistering on a burning block within 15 m, every 1.5-3 s.",
                CandySound.FireCollapse => "A burning block falls (moving down faster than 4 m/s).",
                CandySound.FireSmoulder => "Loop on the nearest charred block within 20 m after the flames are gone.",
                CandySound.TornadoBlockRip => "A block within 25 m is pulled up by a tornado (rising faster than 6 m/s).",
                CandySound.TornadoThunder => "With each lightning flash in the tornado storm cloud.",
                CandySound.WaveSubmerged => "Listener is immersed inside the tsunami; underwater muffling is mixed separately.",
                CandySound.WaveSurfaceBreath => "Listener emerges from tsunami immersion.",
                CandySound.BeamFlyout => "DepartureStarted announces the player's travel out.",
                CandySound.BeamArrival => "Arrival emote is reported after travel.",
                CandySound.StaminaLow => "Local stamina crosses the low threshold.", CandySound.StaminaEmpty => "Local stamina becomes empty.",
                CandySound.StaminaUsable => "Local stamina becomes usable again after being empty.",
                CandySound.HitConfirm or CandySound.KillConfirm => "Host-selected MatchSound feedback for this listener; dedicated low-latency confirmation speaker.",
                CandySound.PersonalHit or CandySound.PersonalShot or CandySound.NearbyHit or CandySound.NearbyShot or CandySound.PlayerKilled or CandySound.NearbyDeath or CandySound.IslandDeath or CandySound.DrowningDeath => "Host-selected MatchSound event for this listener: " + Label(s) + ".",
                CandySound.ScoreboardOpen => "Scoreboard UI opens.", CandySound.PointScored => "Scoring feedback is requested by presentation.",
                CandySound.RoundResults => "Round results are presented.", CandySound.HealthRegenerating => "Health regeneration presentation requests feedback.",
                _ => CandyAudioStudio.Description(sound)
            };
        }

        static void IndexSources(List<CandySoundEntry> entries)
        {
            if (sourceCache != null)
            {
                foreach (var entry in entries) if (!string.IsNullOrEmpty(entry.symbol) && sourceCache.TryGetValue(entry.symbol, out var uses)) entry.uses.AddRange(uses);
                return;
            }
            string root = ProjectPath.FolderOf("CandyAudioBank.cs");
            root = root.Substring(0, root.IndexOf("/Audio/", StringComparison.Ordinal));
            var symbols = entries.Where(e => !string.IsNullOrEmpty(e.symbol)).GroupBy(e => e.symbol).ToDictionary(g => g.Key, g => g.ToArray());
            var pattern = new Regex(string.Join("|", symbols.Keys.OrderByDescending(k => k.Length).Select(k => Regex.Escape(k) + @"(?!\w)")));
            foreach (string path in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                string normalized = path.Replace('\\', '/'), name = Path.GetFileName(path);
                if (normalized.Contains("/Editor/") || name == "CandyAudioBank.cs" || name == "CandyAudioStudio.cs" || name == "CandyAudioDefaults.cs") continue;
                var lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++) foreach (Match match in pattern.Matches(lines[i]))
                    foreach (var entry in symbols[match.Value])
                        if (entry.uses.Count < 40) entry.uses.Add(new CandySoundUse { path = normalized, line = i + 1, text = lines[i].Trim() });
            }
            sourceCache = entries.Where(e => !string.IsNullOrEmpty(e.symbol)).GroupBy(e => e.symbol)
                .ToDictionary(g => g.Key, g => new List<CandySoundUse>(g.First().uses));
        }
    }
}
