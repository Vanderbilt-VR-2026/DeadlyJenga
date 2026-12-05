# DeadlyJenga


| Team Member | Major(s) | Skills / Interests | Responsibilities |
|-------------|----------|--------------------|------------------|
| Evan | Neuroscience & CS | Brain-Visual Symmetry / Cohesion | User Controls<br>Movement<br>Appearance |
| Kaleb | CS | Architecture | Physics<br>Runtime Latency |
| Luke | CS | Online Social Cohesion | Networking<br>Map State |
| Arsema | Cognitive Studies | Graphic Design | Textures<br>Diegetic Elements |


A multiplayer VR project targeting Meta Quest.

## Sprint 5

APK and videos: [here](https://drive.google.com/drive/folders/1cqi0ph-t_aVC4ehe-CT0XVG0TOxXmNsT?usp=sharing).

# What's New

## Contents
- [Maps](#maps)
- [Modes and Match Flow](#modes-and-match-flow)
- [Disasters and Physics](#disasters-and-physics)
- [Weapons and Combat](#weapons-and-combat)
- [Movement and VR Feel](#movement-and-vr-feel)
- [Bots](#bots)
- [Lobby and Menus](#lobby-and-menus)
- [HUD and UI](#hud-and-ui)
- [Art and Visuals](#art-and-visuals)
- [Audio](#audio)
- [Multiplayer](#multiplayer)
- [Tools](#tools)

---

## Maps

**Nine approved maps in Play**

| Map | Formerly | Highlights |
|---|---|---|
| Extinction Event | Fossil Basin | Dig site, climbable fossils, tar pits, Jurassic sunset, circling Spinosaurus |
| Ragnarok | Twin Caldera | Basalt climbs, three-span crossing, lava sea, erupting volcanoes, ash sky |
| Waterpark | Tycoon | Climbable park with flumes, wadeable lazy river, raft slide, summit bucket |
| Castle | Walled Castle | About 3,300 blocks, stepped stairs, players spawn on the walls |
| Gingerbread Kingdom | — | Night candy town, Big Ben tower, glowing windows, climbable roofs, snow |
| Egyptian Cowboy | Sphinx Junction | Pyramid, sphinx, saloon, breakable railway; desert sand swallows debris |
| Pileup | Block Spires | Tropical cube stacks on two islands; columns break away on their own |
| Obstacle Circuit | Tidal Circuit | Layered beach routes with seven hinged obstacles |
| Cargo | Candy Castle | — |

- **Spawns:** spread apart, on the structure, avoiding recently used decks.
- **In development:** Ice Castle, Cloud City, Underneath the Tree, Prismatic Citadel, Deck Ship, candy cities.

[↑ Back to contents](#contents)

---

## Modes and Match Flow

- **VIP:** rotating team VIPs; kill the VIP to win; on timeout, the healthier VIP wins.
- **Play menu:** Auto Play, family Auto Play, manual map and mode picks, VIP on Castle.
- **Extinction Survival:** its own disaster schedule, with a meteor shower that lasts the whole round.
- **Lethal sand:** on Obstacle Circuit in every mode.
- **Match end:** no red flash; GAME OVER shows right away with no box.

[↑ Back to contents](#contents)

---

## Disasters and Physics

- **Disaster overhaul:** new visuals, sounds and phases, plus approved descriptions.
- **Disaster cards:** 13 thumbnails, text per map, a warning cue and a popup siren.
- **Per-map disaster looks:** e.g. winter versions on Gingerbread; rain looks like a real downpour.
- **Wildlife and bosses:** 20 animated creatures and 5 regional boss encounters.
- **Force tuning:** disaster force tuned per map; earthquakes shake pinned blocks at a steady rate.
- **Blender-built towns:** breakable joints and supports that give way.
- **Cheaper physics:** settled blocks sleep, dry blocks skip water checks, Castle starts at rest.

[↑ Back to contents](#contents)

---

## Weapons and Combat

**New or redone weapon art**
- Stock Pistol, Compact Sidearm, Duplex, Needle Drill, wrist laser, Iron Suit
- Laser Claws, Boxing Glove, Peppermint Slugger, Storm Axe, Spikers, lollipop RPG, Chaingun, Alien Blaster

**Gameplay and feel**
- **Team colours:** team-coloured shots, sparks and impacts.
- **Handling:** animated pickup and stow, physical reloads, a reload button, the RPG loaded by hand.
- **PvP pistols:** Candy Jawbreaker, and a juice water pistol that refills.
- **Chaingun heat:** glowing barrels, firing gated by heat, see-through plume.
- **Weapon effects:** Alien Blaster charge display, Storm Axe lightning, Spiker crystals that regrow.
- **Sound:** every weapon has fire, impact, melee, flight and break sounds, louder and carrying further.
- **Pickups:** a new weapon orb, speed and jump pickups, a single bubble for dropped weapons.
- **Hit feedback:** hit markers, hurt sounds, candy bursts on eliminations.

[↑ Back to contents](#contents)

---

## Movement and VR Feel

- **Feel:** VR haptics, falling feedback, a toggle for PC camera motion.
- **Stamina:** reworked, with a comfort tunnel while sprinting in VR.
- **Climbing:** choose jump or grip climbing in VR; new Climb & Vault and Vertical Look settings.
- **Arms:** proper two-bone VR arms; elbows no longer clip into the chest.
- **Controls:** play position and handedness no longer switch by themselves.
- **Survivor sounds:** footsteps, climbing, hurt, breath, low health, grip strain.
- **Earthquakes:** the VR HUD stays steady while the camera shakes.

[↑ Back to contents](#contents)

---

## Bots

- **Decision system:** one new system for survival, chasing and combat in every mode.
- **Disasters:** bots see tsunamis coming, climb to safety, escape fire, dodge debris.
- **Objectives:** CTF escorts, VIP guarding, Hill, lanterns, reloads and upgrades.
- **No friendly fire:** bots hold shots that would hit allies.
- **Traversal:** ramps, bridges, terrain, wide rock tops, moving ship decks.
- **100-bot performance:** simpler meshes far away, far less per-frame memory churn.

[↑ Back to contents](#contents)

---

## Lobby and Menus

- **Mayhem Marina is the lobby:** gift shop, wardrobe, terminals, podium.
- **Movement tutorial:** a skippable crate course with a VR hologram guide.
- **Spectator terminal:** live match cameras.
- **Marina life:** wildlife cove, a rideable Benchy boat, cruise parties, a live band, sea life.
- **Water:** you drown in deep water and respawn on the shore instead of teleporting.
- **Dock fixes:** level dock, clean seams, a boarding stair up to the Benchy.

[↑ Back to contents](#contents)

---

## HUD and UI

- **Disaster list:** active disasters shown beside the match HUD in every mode.
- **Weapon readout:** compact, with contextual controls.
- **VR tablet:** redesigned, with a Controls tab.

[↑ Back to contents](#contents)

---

## Art and Visuals

- **Lighting and materials:** every approved map matches its Blender renders.
- **Sea life:** breaching humpback, dolphin pods, gulls.
- **Horizons:** soft painted island chains and 3D islands, sky seams fixed, plain Gingerbread outskirts removed.
- **Effects that now show on Quest:** powerups, auras, pickups, suit jets, deaths.

[↑ Back to contents](#contents)

---

## Audio

- **Ambience:** spatial ambience on six maps.
- **Music:** a full score for each map.
- **New disaster sounds:** Kraken, Vampire, Anti-Gravity, Power Outage, Freeze, tsunami.
- **World sounds:** creatures, boats and footsteps.

[↑ Back to contents](#contents)

---

## Multiplayer

- **Remote players:** poses sent 30 times a second, and only changed blocks redrawn, so less stutter.
- **Joining:** stalled joins recover, joins wait out host migration, players stay connected.
- **Shared state:** VIP choices and match results agree on every player's machine.

[↑ Back to contents](#contents)

---

## Tools

- **Cinematic capture:** Trailer Studio and Gameplay Theatre.
- **Editor tools:** Menu Studio pilot, a Developer Maps loader, avatar expression tools.
- **Pipeline:** Blender to Unity for map physics.

[↑ Back to contents](#contents)t counts, tsunami stress, navigation state, block activity and continuous memory logging.
- **Project architecture.** Reorganized code into Core, World, Characters, Presentation, GameSession and DevTools assemblies, with shared contracts replacing direct cross-system dependencies.
