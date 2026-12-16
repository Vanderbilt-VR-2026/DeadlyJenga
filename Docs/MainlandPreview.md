# Candy Mainland preview

Open Home in desktop Play Mode, select Candy Mainland below Cloud City and press Escape to leave. This offline playground depends on the Cloud City preview branch at 27dabd3e71ab57751ee102407860dbcfb5ace6eb. It is separate from match maps. The Console prints a new layout seed per visit. Set the integer PlayerPrefs key MainlandSeed to repeat a layout or delete that key to resume randomization.

MainlandPlots.Fit accepts rectangular flat pads in world XZ, with elevation, blocked status and street direction. Each frontage faces north or south. Supply surveyed, clear pads with street access. The planner rejects overlaps and impossible matches instead of scaling the interiors or silently dropping a building. Streets creates enough pads for the flat demo. Other terrain still needs its own pad survey, paths and ground.

Tools/Mainland/extract.py runs under Blender with -- followed by the Inside Out Buildings directory. Start in a fresh script directory without a pieces cache when revising sources. Run pack.py and verify.py with Python, NumPy and the _DeadlyJenga directory argument. The preview uses 126 numbered buildings at frame one, simplified bevels and opaque vertex colors with open clear glazing. It includes architecture and furniture, stair ramps and selected broad colliders. Animation, interactions, character schedules and multiplayer are outside this geometry preview.

Run DeadlyJenga.DevTools.Editor.MainlandChecks.RunBatch to exercise Home, layouts, door clearance, scripted interior transitions and return. Editor timing includes the whole frame and is separate from headset performance. Candidate branch codex/mainland-plots targets review with codex/cloud-city-social before any sprint integration.

## Mainland finish revision

The close tier now carries bevels, angle-weighted normals, ambient occlusion, lamp light, transparent glazing and reflective gold. Source animation remains frozen. To rebuild, run pack.py with the project box directory and the extracted pieces directory, then floors.py with the same two arguments and verify.py with the box directory alone. Use Python with NumPy, SciPy and OpenCV. This version asserts the original parcel file stays identical. The lighting atlas tracks 178 floors at 128 pixels per floor. Rebuild geometry and lighting together. Compare the five street and five interior views from MainlandChecks with d872d535 baseline using the same camera offsets. Random neighboring lots may vary.

## Room lighting

Run irradiance.py with the same arguments as floors.py and surfaces.py with only the box directory. Lighting occupies a 640 by 640 by 54 two-channel volume subdivided into 178 storeys and decoded during arrival. Rebuild when changing the building catalog, floor order, props or lights. The desktop visit uses a temporary copy of the active render pipeline and restores it at exit. The review camera shares the visit camera setup. Mobile and XR skip the desktop override.

Run planting.py with the same arguments as floors.py to export four planter anchors per building. The close tier shares four flowering mint meshes across all 504 planters. Street markings and curb inlays use the road mesh and add no collision.

Clearance.bytes indexes close mesh vertex ranges by batch. Always regenerate with pack.py when geometry changes. These corrections gather low curtain ends and flatten the hidden underside of roof domes without editing structure, stairs or colliders.

Run pack.py with the two standard arguments and --district or --decor to rebuild only distant streets or surface tags from matching source meshes. Full packing also writes both. The desktop route samples ten buildings and a view down the hotel boulevard. Carpet stitching, inlaid tile, paneled ceilings and enamel skies use the actual tagged Blender surfaces. The shader limits each building to its own baked floors.

The loaded interiors add one mesh per venue with eight fixture families at the 178 original Main hoop centers. Far glazing uses simulated room depth, shelving and lights. The physical room geometry takes over with the rest of the close model.

The close interior batch combines the chandelier with decorative arches, canopies and plaques. It uses the 7.6 m single-storey rear wall or 9.6 m stair layout from the current catalog. Check those dimensions when changing the source buildings. Fittings are generated alongside decompression, with mesh creation on the main thread.
