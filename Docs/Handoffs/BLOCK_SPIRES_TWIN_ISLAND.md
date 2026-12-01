# Block Spires Twin Island handoff

The normal **Block Spires** row in the Lobby's Play Approved tab uses the authored 1,582-cube Twin Island prefab under the existing `block-spires` catalog ID. The sand is walkable across the neck and the ocean remains lethal. The former 710-cube prefab and lethal sand are available in Demo under **Block Spires - Classic (710 blocks)** in In Development.

## Source

- Base: `origin/Evan_FINAL_Sprint` at `29f2ea211e65d0fdf2f1ceb5c8ccf376cd9e9479`.
- Owner branch: `codex/block-spires-final-sprint`. MAIN publishes the shared target.
- Twin Island Blender layout SHA-256 `057c5a44f69cffd3829722f64ece32d3a9100226997749804d72324cf8edc57e`.
- Studio Realism Blender layout and cube art SHA-256 `8e7e4e864718cca75167ff697c3e5cdbf7a67da01720846122d00a0b1f0ee208`.
- The map stores all 1,582 authored placements, 86 named columns, both crowns, eight east needles and each original palette choice. Vertical breakaway supports reuse Block Spires' existing per-column model. The foundation collider contains the two Blender shoreline meshes, including the neck. The candidate uses a decimated 3,750-triangle Blender candy cube with distinct body, cap and collar surfaces in the existing near-distance visual path, the project candy materials and the Unity coast renderer. Blender-specific lighting and shader graphs remain in the review source.
- Regeneration provenance: convert Blender world `(x,y,z)` to Unity `(x,z,y)`. Reverse polygon winding unless the Blender object's transform is already reflected. Store cube colors bottom to top by authored `Bearing course`. The sand collider uses 3,680 source triangles across both halves, natural-scale local transforms and map radius centered on X=8.

## Validation

Static export comparison verified all placements and palettes, all 86 bearing rays, the neck floor continuity, both sets of climb steps and binary vertex/index parity for the two imported meshes. The targeted desktop fixture is `DeadlyJenga.DevTools.Editor.BlockSpiresChecks.RunTwinIsland`. It selects the normal Block Spires row through the real Play Approved Lobby browser, enters Game, and checks untouched stand, both climbs and the neck, a player equipment impact, a production Meteor Shower, ocean respawn, repeated rebuild and matched render views. The preexisting 710-cube desktop evidence belongs to job `block-spires-8533cf00`.

The earlier development selection passed all 30 checks at `542167221892bc29e653279171232c924f0b4c50`. The production selection gets its own checked receipt. Independent peers and Quest remain unverified.

## First runtime pass

HP job `block-spires-twin-b39e6614` tested `b39e661438aefac665ff3c0a67c33589b3db1f82` and exited 2 with 29 passes and one failed assertion. It verified exact Lobby selection, 0.000 m stand drift, the west 26 m and east 26 m climbs, the walkable neck, player-applied 3.00 m local collapse, 26 bodies moved by the production Meteor Shower with 1,077 supports intact, ocean respawn and both full rebuilds. Three actual PNGs were saved. Initial arrival was sampled in the air at 37.01 m before the drop-in landed. The crown frame was obstructed and the molded studs were too hard to read.

The successor keeps this same layout and physics source. Its fixture observes the untouched drop-in through a grounded landing, refreshes close-range visual detail from each actual shot camera and moves the crown angle clear of the first framing obstruction. The three close-range Blender surfaces now use separate shared materials.

## Promotion compatibility

The standard map ID, catalog position, title, recommended mode, and existing mode eligibility are retained. Saved references to the standard ID select the expanded map. The Lobby no longer exposes the private preview ID. Both internal layout preset tokens, prefabs, and deterministic block order remain stable. The classic fixture loads the legacy Lobby entry. The catalog version uses the normal map-list fingerprint, which changes to keep builds with different map contents and indices apart. A 710-body snapshot cannot be applied to the expanded layout. Existing classic layout content remains available through the Classic entry. No network schema or Core contract changed.
