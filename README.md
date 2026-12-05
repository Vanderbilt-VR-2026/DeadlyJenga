# DeadlyJenga


| Team Member | Major(s) | Skills / Interests | Responsibilities |
|-------------|----------|--------------------|------------------|
| Evan | Neuroscience & CS | Brain-Visual Symmetry / Cohesion | User Controls<br>Movement<br>Appearance |
| Kaleb | CS | Architecture | Physics<br>Runtime Latency |
| Luke | CS | Online Social Cohesion | Networking<br>Map State |
| Arsema | Cognitive Studies | Graphic Design | Textures<br>Diegetic Elements |


A multiplayer VR project targeting Meta Quest.

## Sprint 5

Sprint 5 highlights

## Maps

Nine approved maps in Play: Extinction Event, Ragnarok, Waterpark, Castle, Gingerbread Kingdom, Egyptian Cowboy, Pileup, Obstacle Circuit, Cargo.
Renamed maps: Fossil Basin → Extinction Event, Twin Caldera → Ragnarok, Tycoon → Waterpark, Walled Castle → Castle, Sphinx Junction → Egyptian Cowboy, Block Spires → Pileup, Tidal Circuit → Obstacle Circuit, Candy Castle → Cargo.
Extinction Event: dig site, climbable fossils, tar pits, Jurassic sunset, circling Spinosaurus.
Ragnarok: basalt climbs, a three-span crossing, lava sea, erupting volcanoes, ash sky.
Waterpark: climbable park with flumes, a lazy river you can wade, a raft slide, a summit bucket.
Castle: about 3,300 blocks, stepped stairs, players spawn on the walls.
Gingerbread Kingdom: night candy town, Big Ben tower, glowing windows, climbable roofs, snow.
Egyptian Cowboy: pyramid, sphinx, saloon, breakable railway; desert sand swallows debris.
Pileup: tropical cube stacks on two islands, with columns that break away on their own.
Obstacle Circuit: layered beach routes with seven hinged obstacles.
Spawns: spread apart, on the structure, avoiding recently used decks.
In development: Ice Castle, Cloud City, Underneath the Tree, Prismatic Citadel, Deck Ship, candy cities.

## Modes and match flow

VIP: rotating team VIPs; kill the VIP to win; on timeout, the healthier VIP wins.
Play menu: Auto Play, family Auto Play, manual map and mode picks, VIP on Castle.
Extinction Survival: its own disaster schedule, with a meteor shower that lasts the whole round.
Lethal sand on Obstacle Circuit in every mode.
Match end: no red flash; GAME OVER shows right away with no box.

## Disasters and physics

Disaster overhaul: new visuals, sounds and phases, plus approved descriptions.
Disaster cards: 13 thumbnails, text per map, a warning cue and a popup siren.
Per-map disaster looks: e.g. winter versions on Gingerbread; rain looks like a real downpour.
Wildlife and bosses: 20 animated creatures and 5 regional boss encounters.
Disaster force tuned per map; earthquakes shake pinned blocks at a steady rate.
Blender-built towns use breakable joints and supports that give way.
Cheaper physics: settled blocks sleep, dry blocks skip water checks, Castle starts at rest.

## Weapons and combat

New or redone weapon art: Stock Pistol, Compact Sidearm, Duplex, Needle Drill, wrist laser, Iron Suit.
More weapon art: Laser Claws, Boxing Glove, Peppermint Slugger, Storm Axe, Spikers, lollipop RPG, Chaingun, Alien Blaster.
Team-coloured shots, sparks and impacts.
Handling: animated pickup and stow, physical reloads, a reload button, the RPG loaded by hand.
PvP pistols: Candy Jawbreaker, and a juice water pistol that refills.
Chaingun heat: glowing barrels, firing gated by heat, see-through plume.
Weapon effects: Alien Blaster charge display, Storm Axe lightning, Spiker crystals that regrow.
Sound for every weapon: fire, impact, melee, flight and break, louder and carrying further.
Pickups: a new weapon orb, speed and jump pickups, a single bubble for dropped weapons.
Hit feedback: hit markers, hurt sounds, candy bursts on eliminations.

## Movement and VR feel

Feel: VR haptics, falling feedback, a toggle for PC camera motion.
Stamina: reworked, with a comfort tunnel while sprinting in VR.
Climbing: choose jump or grip climbing in VR; new Climb & Vault and Vertical Look settings.
Arms: proper two-bone VR arms; elbows no longer clip into the chest.
Controls: play position and handedness no longer switch by themselves.
Survivor sounds: footsteps, climbing, hurt, breath, low health, grip strain.
Earthquakes: the VR HUD stays steady while the camera shakes.

## Bots

One new decision system for survival, chasing and combat in every mode.
Disasters: bots see tsunamis coming, climb to safety, escape fire, dodge debris.
Objectives: CTF escorts, VIP guarding, Hill, lanterns, reloads and upgrades.
No friendly fire: bots hold shots that would hit allies.
Traversal: ramps, bridges, terrain, wide rock tops, moving ship decks.
100-bot performance: simpler meshes far away, far less per-frame memory churn.

## Lobby and menus

Mayhem Marina is the lobby: gift shop, wardrobe, terminals, podium.
Movement tutorial: a skippable crate course with a VR hologram guide.
Live match cameras on the spectator terminal.
Marina life: wildlife cove, a rideable Benchy boat, cruise parties, a live band, sea life.
Water: you drown in deep water and respawn on the shore instead of teleporting.
Dock fixes: level dock, clean seams, a boarding stair up to the Benchy.

## HUD and UI

Active disasters listed beside the match HUD in every mode.
Compact weapon readout with contextual controls.
Redesigned VR tablet, with a Controls tab.

## Art and visuals

Lighting and materials on every approved map match its Blender renders.
Sea life: breaching humpback, dolphin pods, gulls.
Horizons: soft painted island chains and 3D islands, sky seams fixed, plain Gingerbread outskirts removed.
Effects that now show on Quest: powerups, auras, pickups, suit jets, deaths.

## Audio

Spatial ambience on six maps.
Full music score for each map.
New disaster sounds: Kraken, Vampire, Anti-Gravity, Power Outage, Freeze, tsunami.
Creature, boat and footstep sounds.

## Multiplayer

Remote players: poses sent 30 times a second, and only changed blocks redrawn, so less stutter.
Joining: stalled joins recover, joins wait out host migration, players stay connected.
Shared state: VIP choices and match results agree on every player's machine.

## Tools

Trailer Studio and Gameplay Theatre for cinematic captures.
Menu Studio pilot, a Developer Maps loader, avatar expression tools.
Blender to Unity pipeline for map physics.
- **Bot performance testing.** Optimized fps cost for bot counts, tsunami stress, navigation state, block activity and continuous memory logging.
- **Project architecture.** Reorganized code into Core, World, Characters, Presentation, GameSession and DevTools assemblies, with shared contracts replacing direct cross-system dependencies.
