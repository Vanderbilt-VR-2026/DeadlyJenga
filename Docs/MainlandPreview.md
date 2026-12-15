# Candy Mainland preview

Open Home in desktop Play Mode, select Candy Mainland below Cloud City and press Escape to leave. This offline playground depends on the Cloud City preview branch at 27dabd3e71ab57751ee102407860dbcfb5ace6eb. It is separate from match maps. The Console prints a new layout seed per visit. Set the integer PlayerPrefs key MainlandSeed to repeat a layout or delete that key to resume randomization.

MainlandPlots.Fit accepts rectangular flat pads in world XZ, with elevation, blocked status and street direction. Each frontage faces north or south. Supply surveyed, clear pads with street access. The planner rejects overlaps and impossible matches instead of scaling the interiors or silently dropping a building. Streets creates enough pads for the flat demo. Other terrain still needs its own pad survey, paths and ground.

Tools/Mainland/extract.py runs under Blender with -- followed by the Inside Out Buildings directory. Start in a fresh script directory without a pieces cache when revising sources. Run pack.py and verify.py with Python, NumPy and the _DeadlyJenga directory argument. The preview uses 126 numbered buildings at frame one, simplified bevels and opaque vertex colors with open clear glazing. It includes architecture and furniture, stair ramps and selected broad colliders. Animation, interactions, character schedules and multiplayer are outside this geometry preview.

Run DeadlyJenga.DevTools.Editor.MainlandChecks.RunBatch to exercise Home, layouts, door clearance, scripted interior transitions and return. Editor timing includes the whole frame and is separate from headset performance. Candidate branch codex/mainland-plots targets review with codex/cloud-city-social before any sprint integration.
