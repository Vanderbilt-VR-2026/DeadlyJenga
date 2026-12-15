"""Export evaluated Blender masters to the game's reviewed-weapon mesh format."""
import bpy
import struct
import sys
from collections import defaultdict
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from weapon_faces import check_faces

source, destination = map(Path, sys.argv[sys.argv.index("--") + 1:])
models = [
    ("Midnight Mint LMG", "MidnightMintLMG", 3.61, .33),
    ("Jawbreaker LMG", "JawbreakerLMG", 3.77, .38),
    ("Wafer Double", "WaferDouble", 2.51, .42),
    ("Cherry Cola Reserve", "CherryColaReserve", 2.95, .27),
    ("Pretzel Pinwheel Praline", "PretzelPinwheel", 0, .18),
]
destination.mkdir(parents=True, exist_ok=True)
for index, (name, resource, tip, height) in enumerate(models):
    bpy.ops.wm.open_mainfile(filepath=str(source / (name + ".blend")))
    scene = bpy.context.scene
    scene.frame_set(scene.frame_start)
    collection = bpy.data.collections[name + " | Model"]
    pieces = defaultdict(lambda: ({}, []))
    for obj in collection.all_objects:
        if obj.hide_render or obj.type not in {"MESH", "CURVE", "FONT"}:
            continue
        if obj.type == "CURVE":
            obj.data.resolution_u = min(5, obj.data.resolution_u)
            obj.data.bevel_resolution = min(1, obj.data.bevel_resolution)
        if index == 2 and obj.type == "CURVE":
            obj.data.resolution_u = 1
        if obj.type == "MESH" and len(obj.data.polygons) > 60:
            mod = obj.modifiers.new("Gameplay mesh budget", "DECIMATE")
            mod.ratio = .32 if index == 2 else .29
        if index == 2 and obj.type in {"CURVE","MESH"}:
            budget = obj.modifiers.new("Wafer relief reduction", "DECIMATE")
            budget.ratio = .24
        model = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
        mesh = model.to_mesh()
        mesh.calc_loop_triangles()
        matrix = model.matrix_world
        normal_matrix = matrix.to_3x3().inverted_safe().transposed()
        lineage = obj.name.lower()
        parent = obj.parent
        while parent:
            lineage += " " + parent.name.lower()
            parent = parent.parent
        feed = index < 4 and any(s in lineage for s in ("magazine", "ammo drum", "ammunition", "belt round", "shell pair"))
        n = obj.name.lower()
        if index == 0:
            feed = any(k in n for k in ("pan ", "peppermint", "mint crown"))
        elif index == 1:
            feed = any(k in n for k in ("belt", "jawbreaker bead", "drum", "cross section", "bead seam"))
        elif index == 2:
            feed = any(k in n for k in ("wafer", "muzzle", "fore-end", "pulled candy rib", "sight bead", "meniscus", "gold wafer edge"))
        vertices, indices = pieces[int(feed)]
        for tri in mesh.loop_triangles:
            mat = mesh.materials[tri.material_index] if mesh.materials else None
            shader = mat.node_tree.nodes.get("Principled BSDF") if mat and mat.use_nodes else None
            color = shader.inputs["Base Color"].default_value[:] if shader else (.4,.4,.4,1)
            finish = (shader.inputs["Metallic"].default_value, 1-shader.inputs["Roughness"].default_value, 0, 0) if shader else (0,.5,0,0)
            # finish.w is a material detail code in DuplexSurface.
            n = obj.name.lower()
            tag = 0
            if mat and mat.name.startswith("Speckled jawbreaker"): tag = 10
            if mat and mat.name.startswith(("Golden rolled wafer", "Wafer toasted")): tag = 11
            if index == 0 and "spun peppermint" in n: tag = 14
            if index == 1 and n.startswith(("jawbreaker bead", "pulled sugar bead seam")):
                tag = 30 + int(n.rsplit(".",1)[1] if "." in n else 0) % 14
            if index == 3 and "fizz trapped" in n: tag = 15
            if index == 2 and "meniscus" in n: tag = 16 + int("." in n)
            finish = (*finish[:3],tag)
            for loop in tri.loops:
                p = matrix @ mesh.vertices[mesh.loops[loop].vertex_index].co
                n = (normal_matrix @ mesh.corner_normals[loop].vector).normalized()
                if index >= 3:
                    p.y,p.z = -p.z,p.y
                    n.y,n.z = -n.z,n.y
                scale = .13 if index != 4 else .11
                key = struct.pack("<14f",p.y*scale,p.z*scale + (.145-height*scale if index!=4 else 0),
                    (p.x-tip)*scale+(.653 if index!=4 else 0),n.y,n.z,n.x,*color,*finish)
                indices.append(vertices.setdefault(key,len(vertices)))
        model.to_mesh_clear()
    with (destination / (resource+".bytes")).open("wb") as out:
        out.write(struct.pack("<4sI", b"WART", len(pieces)))
        for part,(vertices,indices) in sorted(pieces.items()):
            assert 0 < len(vertices) <= 100000 and 0 < len(indices) <= 600000,(name,part,len(vertices),len(indices))
            out.write(struct.pack("<BBII",part,0,len(vertices),len(indices)))
            out.writelines(vertices)
            out.write(struct.pack(f"<{len(indices)}I", *indices))
    check_faces(destination / (resource+".bytes"), repair=True)
    print("EXPORTED",name,[(p,len(v),len(i)) for p,(v,i) in pieces.items()],flush=True)
