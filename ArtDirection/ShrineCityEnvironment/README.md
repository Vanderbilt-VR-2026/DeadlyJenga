# Shrine City moonlit environment

Baseline: Unity map mode-shrine-city, published base 8cf1fd4846c24be1a022d8e33aecc064e9dd067e.
Desktop comparison reference: 4ec983db81fd97e09e7b668b9d3665b48991bef6. Camera/routing match is implemented by the existing ShrineCityChecks capture helpers. The walkable player-eye view starts from the actual surviving player's position.

The finish replaces shared materials only on the existing body-owned Shrine art renderers and Shrine City ground renderers. It reapplies after layout revisions and restores materials when the environment disables. Torii uprights and beam receive vermilion, the crown receives dark tile, and the existing banks, islet tops, pavers and bamboo get separate finishes. Triangles, transforms and body ownership are preserved.

The original tile, timber and mineral maps are authored at 2048 square. Their channels are surface tone, differential relief and finish variation. The original Fuji Night panorama is 4096 by 2048. The view and lake sample the same panorama and share a moon direction. The 0.205 m offset is applied to water vertices in the map's visual shader; the Unity water transform, world water query and existing collision do not move. It exposes the shallow margins without introducing a dry route. No global renderer, gameplay or shared asset settings change.

Desktop import caps are 2048 / 4096. Explicit Android caps are 1024 / 2048; Android dimensions must be measured on an Android import or build. The Play Mode fixture logs actual dimensions and format for its active build target separately from Android configuration.

Rebake native source images with author_textures.py (NumPy, Pillow). Run Blender 5.3 on the preserved Environment/r01-baseline/Shrine Town - Main.blend with review_blender.py and pass an unused output folder after --. This copies the editable libraries, puts the new material properties on the copies, and packs the native textures. The review keeps its relative building links and the original libraries are untouched. Use shrine-town/scripts/render_views.py to recreate the matched review cameras: U1 Overview, U2 Shoreline and U3 Street. These review images are Blender evidence. Game.unity capture and gameplay evidence come from the checked fixture.
