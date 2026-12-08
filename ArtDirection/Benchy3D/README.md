# #3DBenchy toy boats

Source: official #3DBenchy by Creative Tools (https://www.3dbenchy.com), CC0 1.0 public domain.
Files: CreativeTools/3DBenchy on GitHub, Multi-part/Dualprint STLs (white: hull, box, bridge walls, rod holder, chimney; red: gunwale, deck, plate, wheel, frames, roof, chimney top).

benchy_export.py (Blender 5.3, background): voxel remesh 0.45 mm, decimate, convert to Unity axes, write Presentation/Resources/CandyScenery/BenchyWhite.bytes and BenchyRed.bytes.
Run: blender -b --factory-startup --python benchy_export.py -- <folder with white.stl and red.stl> <output folder>

## Marina close-range harbor launch

MarinaLaunch.blend is the editable close-range finish. It retains the inherited hull, cabin and rail, adds two packed 2K finish atlases and seats new bronze porthole rings against the exact hull surface. The moored trim keeps its existing texture coordinates and drops only the two detached original rings. The new atlases, revised trim and three detail meshes are used only by the docked Marina boat. The touring boats keep the inexpensive shared materials. Detail meshes have no physics components.

Rebuild with Blender 5.3:

    blender -b -t 4 benchy_pass.blend --python marina_launch_finish.py -- OUTPUT

Use the original revised master with its companion BenchyWhiteAO.png and BenchyRedAO.png alongside it. The authoring script preserves that master and writes the rebuilt editable file, Unity asset outputs and optional studio views in OUTPUT. Unity attaches the detail meshes using the same 4.8 m art scale and vertical offset as the fitted body.
