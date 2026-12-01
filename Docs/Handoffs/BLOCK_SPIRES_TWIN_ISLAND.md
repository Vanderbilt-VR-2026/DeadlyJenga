# Block Spires Twin Island handoff

The development map is available in the Lobby's In Development tab in Demo mode as **Block Spires - Twin Island** (`block-spires-twin-island`). The existing `block-spires` catalog entry and prefab keep the 710-cube approved map and lethal sand. The candidate uses walkable sand so survivors can traverse the authored neck. Ocean elimination is enabled.

## Source

- Base: `origin/Evan_FINAL_Sprint` at `29f2ea211e65d0fdf2f1ceb5c8ccf376cd9e9479`.
- Owner branch: `codex/block-spires-final-sprint`. MAIN publishes the shared target.
- Twin Island Blender layout SHA-256 `057c5a44f69cffd3829722f64ece32d3a9100226997749804d72324cf8edc57e`.
- Studio Realism Blender layout and cube art SHA-256 `8e7e4e864718cca75167ff697c3e5cdbf7a67da01720846122d00a0b1f0ee208`.
- The map stores all 1,582 authored placements, 86 named columns, both crowns, eight east needles and each original palette choice. Vertical breakaway supports reuse Block Spires' existing per-column model. The foundation collider contains the two Blender shoreline meshes, including the neck. The candidate uses a decimated 2,450-triangle Blender candy cube in the existing near-distance visual path, the project candy materials and the Unity coast renderer. Blender-specific lighting and shader graphs remain in the review source.
- Regeneration provenance: convert Blender world `(x,y,z)` to Unity `(x,z,y)`. Reverse polygon winding unless the Blender object's transform is already reflected. Store cube colors bottom to top by authored `Bearing course`. The sand collider uses 3,680 source triangles across both halves, natural-scale local transforms and map radius centered on X=8.

## Validation

Static export comparison verified all placements and palettes, all 86 bearing rays, the neck floor continuity, both sets of climb steps and binary vertex/index parity for the two imported meshes. The targeted desktop fixture is `DeadlyJenga.DevTools.Editor.BlockSpiresChecks.RunTwinIsland`. It selects the exact development map through Lobby, enters Game, and checks untouched stand, both climbs and the neck, a player equipment impact, a production Meteor Shower, ocean respawn, repeated rebuild and matched render views. The preexisting 710-cube desktop evidence belongs to job `block-spires-8533cf00`.

Desktop acceptance, Quest load/performance and independent peers are open for the expansion. Keep the approved single-island map until MAIN receives exact runtime evidence and a promotion recommendation.
