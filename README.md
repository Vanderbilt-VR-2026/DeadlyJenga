# DeadlyJenga


| Team Member | Major(s) | Skills / Interests | Responsibilities |
|-------------|----------|--------------------|------------------|
| Evan | Neuroscience & CS | Brain-Visual Symmetry / Cohesion | User Controls<br>Movement<br>Appearance |
| Kaleb | CS | Architecture | Physics<br>Runtime Latency |
| Luke | CS | Online Social Cohesion | Networking<br>Map State |
| Arsema | Cognitive Studies | Graphic Design | Textures<br>Diegetic Elements |


A multiplayer VR project targeting Meta Quest.

## Sprint 5

Sprint 5 turns the prototype into a finished game: a clean player-facing build, a complete round from start to finish, and in-game UI that matches the lobby.

### A real release build
- **Release vs developer builds.** A release APK (Development Build off) shows players only the game: one PLAY button on Home, approved maps only, no developer menus, tabs or test controls. Development builds and the editor keep every tool. `DeadlyJenga > Preview Release Build` shows the player view in the editor.
- **Approved maps drive Play.** One list in Core (`PlayApprovedMaps`) feeds both the Play playlist and the Play Approved tab. Every Play map now has a lobby preview picture.

### Game feel
- **Round start:** a big 3 · 2 · 1 · GO! with sound and controller haptics.
- **Round end:** a VICTORY! / DEFEAT / NAME WINS! / DRAW! card instead of a small text pill.
- **Menus:** hover ticks and press pulses on the Home screen, lobby terminals and player tablet; the tablet's Haptics toggle now works.
- **Comfort:** the Home slideshow no longer flashes white, and name tags hide when someone is right next to you.

### In-game UI
- Every HUD card uses the lobby's candy style: plum panels, coral trim and Fredoka text.
- The elimination feed is a compact top-right stack that fades quickly, with your kills and your death highlighted.
- Active disasters show as a clean pill under the disaster warning.

### Performance
- Release builds skip info-level logging.
- Symmetric Projection is enabled for Quest multiview rendering.

## Sprint 4

You can find the Sprint 4 folder [here](https://drive.google.com/drive/folders/1-7OtFqQ_BPubbSu60l3zs0-Rdr1eNa3C?usp=drive_link).
It contains working APK and demo videos

Sprint 4 highlights

Sprint 4 adds a waterfront lobby, new maps and modes, a much bigger wardrobe, and a clearer path from opening the game to playing with friends. It also gives the game a stronger visual identity, from candy-glazed towers and tropical reefs to disaster effects, weapon handling, and animated match results.

However, biggest polish accomplishment BY FAR is we can run 100 bots on the Quest 3 with an active tsunami knocking over all the towers and still have a high frame rate!

**Jump to** | [Marina](#mayhem-marina-and-multiplayer-lobbies) | [Maps and modes](#maps-and-game-modes) | [Disasters](#worlds-and-disasters) | [Combat and bots](#movement-combat-and-bots) | [HUD and wardrobe](#hud-wardrobe-and-results) | [Performance](#performance-and-engineering)

### Mayhem Marina and multiplayer lobbies

- **Two ways to start.** Play Mode gives players a simple GO button and a rotating playlist. Developer Mode opens the full map, mode, bot, equipment, and disaster controls.
- **Less downtime between rounds.** Play Mode brings the group back to Marina between matches, reveals the upcoming round, and gives everyone a countdown before heading back in. Eliminated players can return to the lobby and follow the live match.
- **Mayhem Marina became a beach resort.** The rebuilt lobby has an open Showtime Plaza, a covered Beachside Cinema, a connected Beacon Walk, waterfront decks, a practice tower, jet skis, target activities, wildlife, and passing cruise ships.
- **The main gathering area has more to do.** The Beachside Cinema now brings together the live 3D tower on a table, the wardrobe, the physical results podium, and the Last Match board. The deck was expanded to give each attraction room and keep the walking routes clear.
- **Watch the match from the lobby.** Spectator TVs let you follow individual players and open a view full-screen. The lobby also has a rotating broadcast, live standings, a kill feed, and active or incoming disaster information.
- **Hosting and joining got clearer.** The physical Join and Host cabinets have distinct screens, readable room codes, a floating keyboard, and clearer hover and press feedback. Nearby discovery supports desktop Wi‑Fi and adds Android Bluetooth room requests with host approval.
- **Better continuity for groups.** Sprint 4 improves how guests follow the host into matches, how rooms recover when the host changes, and how the game handles stale invites or a failed connection. Arrival and departure beacons are back around the player, with a white transition while the destination loads.

### Maps and game modes

- **Tycoon turns Castle Catwalks into a destructible candy waterpark.** A tall central tower, winding slides, ramps, bridges, and splash decks give players different ways to climb, cross the map, and escape a collapse.
- Ninja Temple and Shadow Lantern add a Japanese-inspired arena and a lantern-scoring mode with gong mechanics.
- Skyline Exchange expands rooftop parkour across six connected districts, with pier-supported structures and towers that can collapse under disasters.
- **More map variety.** Sprint 4 also brings in Crown Courtyards and Harbor Exchange and adds an In Development tab for workshop maps. Underneath the Tree, Vanderbilt, and Can’t Catch Me are available as work-in-progress layouts.
- **Disaster Survival and three-team PvP got their own pacing.** Survival keeps health enabled and weapons out. Three-team matches add periodic disasters and retain the sinking floor. Spawns have more separation, and Catwalks routes got fixes for players and bots trying to move between towers.

### Worlds and disasters

- **The Candy Castles got a new coastline.** Rounded sandbars ramp into clear turquoise shallows with underwater light, coral, fish, and foam. Offshore swells, nearby 3D islands, and a layered distant island chain give the ocean depth from ground level and the tops of towers.
- **Blocks look more like glossy candy.** The castle blocks use a clearer glaze and stronger colors, with highlights and reflections tuned for gameplay distance. Burning blocks get curled flames, darker smoke, and visible blistered scars.
- **Water and sand react to the match.** Blocks splash and sink, sand caves in around impacts, and the view changes as players go underwater or sink into quicksand. Survivors can still climb or vault out when they find a grip.
- **Disasters have more distinct looks and behavior.** Tornadoes form offshore, weave across the island, kick up spray, and dissipate. Tsunamis have moving currents, bubbles, a view from inside the wave, and physical contact with blocks. The Kraken grabs and drags blocks under, with its own spatial sounds.
- **Darkness, rain, and warnings are easier to read.** Lights Out keeps surface detail as the scene falls into darkness and leaves the lobby lit. Acid rain is thicker, earthquake effects travel across the map, and illustrated warnings announce what’s coming. Planet Killer, Vampire, and Icey returned to the rotation.
- **Water disasters.** Expanded tsunami and water-kaiju visuals, splashes and wet/shiny surface effects.
- **Storm presentation.** Added revised tornado, storm, mist and tsunami effects and audio.

### Movement, combat, and bots

- **Movement feels more deliberate.** Default stamina doubled, sprinting no longer drains it, and sprinting, landings, jumps, and climbing received new poses and feedback. Climb and vault fixes help when towers move or disasters shake them.
- **VR tracking and comfort got a pass.** Seated and standing transitions keep the avatar more upright. Seated stick pitch is off by default and can be enabled in Comfort. Controller ownership holds through brief tracking dropouts, and desktop hands sit higher in view with a more relaxed pose.
- **Flying hands and Iron Suits are easier to control.** In hybrid flying-hand mode, clicking the movement stick lets it turn the hand and camera. Grip is stickier and less forceful. Iron Suits can stay airborne while a menu is open.
- **Weapons feel more physical.** Aiming raises the actual gun and optic. Grip alignment, reloads, recoil, muzzle flashes, casings, and sprint carry got attention across the arsenal. The minigun has an underhand carry, Stormbreaker has a two-handed stance, and melee swings and confirmed hits have more weapon-specific motion.
- **Loot is easier to spot and pick up.** Dropped weapons sit in readable pickup orbs, prompts follow the gear you’re looking at, and powerups have distinct colors and effects when picked up or activated.
- **Bots fight, navigate, and dress with more variety.** They make more situational weapon choices, aim with some fallibility, and use improved routes through Catwalks. They pull cosmetics from the player wardrobe and choose applicable Dark, Match, or Light shades. Bot voice and social simulation are off by default.

### HUD, wardrobe, and results

- **A clearer tablet for PC and VR.** The tablet is held in the off hand and pointed at with the dominant hand. Comfort, Controls, Room, and Developer pages are easier to find. Larger labels, illustrated cards, search, selection wheels, and stronger reticles make it easier to aim at and select the right thing.
- **Less clutter during gameplay.** First-run hints clear as you look, move, and jump. Health and stamina feedback stays near the edges of the view, damage shows its direction, and portraits and names are larger in the activity feed and standings.
- **A much bigger wardrobe.** The game now includes 57 approved skins and 48 team-color variants, plus reworked hair, headgear, outfits, and accessories. The mirror frames the actual avatar. Full skins can cover accessories while keeping the player’s saved outfit ready to restore.
- **Avatars hold up better in motion.** Sprint 4 improves spine and chest movement, planted feet, hands and fingers, and how clothing fits the torso. Team-color skins keep their head and chest geometry, and health effects preserve individual material finishes.
- **Round endings have more personality.** A GAME OVER animation leads into the scoreboard. Podium avatars retain their outfits, winners celebrate, and losing players get disappointed reactions. The last match is also visible back at the Marina.

### Performance and engineering

- **Multiplayer and busy rounds do less repeated work.** Guest motion updates can supersede old poses, network traffic is batched, and the game reuses more bot navigation, avatar, and tsunami calculations. This targets the recurring stalls seen in heavily populated matches.
- **Shared collision optimization.** Reduced overhead from survivor collision copies through shared bodies, fewer transform updates and batched synchronization.
- **Debris cleanup.** Added qualifying impact shattering, displaced-block sinking/burial and faster submerged cleanup.
- **Fast debris.** Added a guarded cheaper visual-motion path for suitable fast-moving debris.
- **Bot performance testing.** Optimized fps cost for bot counts, tsunami stress, navigation state, block activity and continuous memory logging.
- **Project architecture.** Reorganized code into Core, World, Characters, Presentation, GameSession and DevTools assemblies, with shared contracts replacing direct cross-system dependencies.
