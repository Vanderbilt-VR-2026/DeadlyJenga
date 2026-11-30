# Sphinx Junction: Blender-to-Unity visual match

## Player-height material and lighting review

- Run `DeadlyJenga.CastlePrototype.Editor.SphinxJunctionChecks.RunCloseupReference` through checked shared flow on desktop. The fixture uses the live `Game.unity` Demo map and retains six 3840 × 2160 views covering main street, saloon, sphinx chamber, pyramid stair, pyramid hall, and depot.
- With the editable `Sphinx Junction - Paintover Match.blend` open in background mode, run `render_closeup_reference.py` and pass the output directory after `--`. Optional shot names select a subset. The script uses the same horizontal framing and authored cameras, including a dedicated hall camera shared with Unity. It does not save the scene.
- `bake_surface_detail.py` produces the 4096 × 4096 repeating linear detail texture. Red carries sandstone, green carries timber, and blue carries painted trim. Unity applies it in object space so grain and relief travel with the destructible pieces. Android imports a 2048 × 2048 ASTC copy. Desktop capture resolution and actual Quest performance are separate.
- The shader keeps the authored material colors and samples bounded fill at the original Blender saloon, sphinx and hall lamp positions. The same approach lights the west storefronts. Unity still uses the converted map proportions and its destructible mesh export, so otherwise matched cameras can expose differences in silhouettes, trims, shadow coverage, and indirect lighting.

**Target:** the Paintover Match renders in the Workboard folder `Blender-Map-Art-Pass/sphinx-junction/paintover-match/`:
- `01-overview.png`
- `02-main-street.png`
- `03-pyramid-stair.png`

**Physics baseline:** must stay unchanged. That is fa9bed8a, which passes 21 checks with 0 failures.

**Extraction scripts and data** (Workboard `paintover-match/visual-match/`):
- scripts: `sj_inspect.py`, `sj_inspect2.py`, `sj_inspect3.py`, `sj_bake_sand.py`
- data: `blender-scene*.json`, `SandRipples.png`

## Render settings in Blender
- **Renderer:** Cycles, 16 samples, 1774x887.
- **View transform:** AgX, look "Medium High Contrast", exposure +0.33.
- **Cameras** (from `build_paintover_match.py`):

| View | Blender camera | Lens | Vertical FOV | Unity map-space eye -> target |
|---|---|---|---|---|
| Overview | (1,-116,56) looking at (1,3,11) | 30 mm | 33.40 | (0.91,49.18,-116) -> (0.91,9.77,3) |
| Main street | (-36,-16,4.3) looking at (-38.5,10,5.7) | 24 mm | 41.11 | (-32.64,3.91,-16) -> (-34.91,5.13,10) |
| Pyramid stair | (13,-23,4.9) toward the stair top | 22 mm | 44.48 | (11.79,4.43,-23) -> (25.54,15.84,-0.64) |

**FOV correction (1b4b2e38):** Blender's 36 mm sensor fits the 1774 px image width, so vertical FOV = 2 atan(18 / lens / 2).
- The baseline (3777ef73) used Blender's `angle_y` instead: 43.60, 53.13 and 57.22 degrees. That value is for a 24 mm sensor height, so those captures are wider.
- `compare.py <folder> <label> crop` takes their centre: 0.75, 0.75 and 0.7498 of the frame (the ratio of the tangents). That gives the same framing.
- Rounds from 1b4b2e38 on are shot at the correct FOV and are not cropped.

- **Frame conversion:** Unity map space = (Blender x / 1.103, (Blender z + 0.16) / 1.142, Blender y).
- **Captures:** `SphinxJunctionChecks.BlenderViews` shoots these views intact and after the Planet Killer.

## Light in Blender
- **Sky:** a 235 m emissive sphere ("Far skyline") at the map centre, showing `CanyonSunset.png` at emission 1.18.
  - Its UVs repeat the image 3.7 times around: u = 1.2864 - 0.010297 x azimuth in degrees.
  - Vertical mapping: v = 0.5 + atan(3.6 tan(elevation)) / pi.
  - This sphere is the world light. The world colour is hidden behind it.
  - Its diffuse sky light (irradiance / pi):
    - straight up: (0.357, 0.112, 0.432)
    - on a vertical face: (0.277, 0.072, 0.200)
- **Sun:** "Low amber sun", strength 3.65, colour (1, 0.74, 0.51), 6.3 degree angle (soft shadows).
  - Its rays travel along (0.642, 0.604, -0.472), so the sun is 28 degrees up in the south-west.
  - The painted sun in the panorama is ahead (north). The Blender scene has that same mismatch, so Unity keeps it.
- **Fill:** "Lavender sky fill" area light, 1600 W, (0.6, 0.7, 1), above the plaza.
- **Bounce:** Cycles bounces copper light up from the sand.
- **Local lights:** 151 point lights plus 55 more in the linked buildings: lamps, braziers, lanterns and interiors.
- **Unused:** a separate "Sphinx studio" rig is in the file but serves sculpture renders only.

## Visible scene inventory
Each row lists what Blender shows and how Unity draws it at fa9bed8a.

| Area | Blender | Unity at fa9bed8a | Plan |
|---|---|---|---|
| Sky and horizon | 235 m panorama sphere (mesas, distant pyramids, sun) | Skybox at infinity; its own projection (u offset 0.35, x5 vertical squeeze); no tone curve | Ray-sphere lookup with the Blender UVs, emission 1.18, AgX |
| Quicksand | 185 m disc at z -1. Ripple bands (wave 0.071, distortion 23), broad patches (noise 0.19), fade to flat colour 45-164 m, fine bump (noise 6.3, strength 0.21), roughness 1 | 480 m square, pale whorl/zig-zag procedural, no lighting model | Baked Blender colour (2048 px over 370 m) on the disc, grain bump, Blender lighting; the whorls stay as the hazard cue |
| Street, plaza, causeway, piers | Flat sandstone and dirt colours (roughness 0.7-1.0) | Baked meshes with procedural stone courses and grooves added | No procedural courses; Blender colours, light and AgX |
| Pyramid courses, portals, stair, capstone | Flat golden, amber and pale-gold sandstone; teal bands; gilded cap | Baked meshes; same shader as above | As above |
| Pyramid interiors (hall, treasury) | Dressed stone, lit by an oculus spot and lanterns | Baked meshes, no local light | Blender ambient only; local light is a Quest decision (below) |
| Sphinx (head, torso, paws, chamber) | Smooth-shaded sculpted courses with "imported finish" noise colour (x0.63-1.23 at 6.3/m) | Baked meshes, flat-shaded per triangle; overlapping shells z-fight at overview distance | Watch the captures; smooth normals and a duplicate-shell check if they show |
| Saloon, depot, west storefronts, annex | Painted clapboard, timber, tin, brick; interiors behind open doors | Baked meshes; old wood-grain overlay | Blender colours and light |
| Lanterns, braziers, signs | Emissive flames and glass with point lights; sign lettering geometry | Baked geometry; flame colour drawn brighter; the painted saloon lettering is a TextMesh | Emission kept; light pools are a Quest decision |
| Rail, trestles, train | Blender trestles and rolling stock | Built in code (gray-box geometry and colours), steam particles | Same shader; the shape stays code-built because it is the physics |
| Horse, camel, hay bale, crows | Blender props | Exported as decor on the nearest member | Blender colours and light |

## Decisions for Evan (trade-offs)
- **Frame squash:** the baked town is in the Unity map frame, so it is 10% narrower and 14% lower than the Blender art.
  - Matching the Blender proportions means rescaling the map.
  - That changes the accepted physics baseline: masses, routes, train path and checks.
- **Local lights:** about 200 point lights in Blender.
  - Quest cannot afford them as realtime lights.
  - Planned: lamps glow (emission) without lighting their surroundings. Only the sun casts shadows.
  - Option: bake light pools into vertex colours, or add a few realtime lights for key interiors.
- **Shadow softness and distance:** these come from the URP pipeline asset (Packages and ProjectSettings are out of bounds).
  - The shaders accept soft-shadow keywords when the asset enables them.

## Rounds
- **Baseline:** 3777ef73, capture only.
- **Round 1:** sky projection, baked sand, Blender lighting values, AgX view transform. No procedural masonry courses.
  - Job 1b4b2e38: 21 PASS, 0 FAIL.
  - Sky, horizon and sun match. Sand hue and ripple scale match. Masonry colours are close (lit stair 233,179,114 against Blender 231,171,126).
  - The sphinx is solid now that both sides of each face are drawn.
  - Quicksand whorls are still readable on the sand.
  - Left after round 1:
    - Shaded faces and ground in shadow are too blue: Unity blue 74-82 where Blender has 31-44 (display values).
    - Flames and lamp glass don't glow.
    - Distant shadows (the long pyramid shadow) are missing because of the shadow distance limit.
    - Lit windows, which come from the point lights.
    - The town squash.
- **Round 2:**
  - Warmer, less blue sky light on shaded faces, to stand in for Cycles' multiple bounces between sandstone surfaces.
  - Exact Blender emission for the 8 glowing materials (found by their exported colour).

## Quest notes
- **Shadows:** the Mobile URP asset has a 15 m shadow distance, hard shadows and a 1024 shadow map. The PC asset used in the editor has 50 m, soft shadows and 4 cascades.
  - Blender's long soft sunset shadows (pyramid across the sand, buildings across the street) appear only near the player on Quest.
  - Matching them needs a longer shadow distance or soft shadows for this map: a Quest performance decision for Evan.
