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
    ("A","MapleWaffleSix",2.22,.53,.147),
    ("B","DinerDashLong",2.866,.09,.166),
    ("C","BananaSplit",2.08,.50,.155),
    ("D","CherryTwistBonbon",1.306,.36,.166),
]
destination.mkdir(parents=True, exist_ok=True)
for index, (name, resource, tip, height, scale) in enumerate(models):
    bpy.ops.wm.open_mainfile(filepath=str(source / (name + ".blend")))
    scene = bpy.context.scene
    scene.frame_set(scene.frame_start)
    collection = next(iter(bpy.data.collections))
    balls = sorted((o for o in collection.all_objects if o.name.startswith("Assorted")),key=lambda o:-o.matrix_world.translation.z)
    pieces = defaultdict(lambda: ({}, []))
    for obj in collection.all_objects:
        if obj.name.startswith(("Refill","Sweep")) or obj.hide_render or obj.type not in {"MESH", "CURVE", "FONT"}:
            continue
        if obj.type == "CURVE":
            obj.data.resolution_u = min(5, obj.data.resolution_u)
            obj.data.bevel_resolution = min(1, obj.data.bevel_resolution)
        if obj.type == "MESH" and len(obj.data.polygons)>60:
            mod = obj.modifiers.new("Game detail", "DECIMATE")
            mod.ratio = min(.36, max(.025, 315/len(obj.data.polygons)))
        if obj.type == "CURVE":
            obj.data.resolution_u = min(3,obj.data.resolution_u)
        if index in (1,2) and obj.type in {"CURVE","MESH"} and not obj.name.startswith(("Assorted","Glass globe","Gelato scoop")):
            reduced = obj.modifiers.new("Reduce molded detail", "DECIMATE")
            reduced.ratio = .38 if index == 2 else .64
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
        part=0
        glass=int(obj.name.startswith("Glass globe"))
        if index==0 and "waffle drum" in lineage:
            part=1
        if index==1:
            if "coin turn" in lineage: part=1
            if obj in balls: part=2+balls.index(obj)
        if index==2:
            for i,label in enumerate(["spoon swing","mint","vanilla cherry","strawberry"]):
                if obj.parent and obj.parent.name.lower()==label: part=i+1
        if index==3 and "twisting foil" in lineage: part=1
        vertices, indices = pieces[part,glass]
        for tri in mesh.loop_triangles:
            mat = mesh.materials[tri.material_index] if mesh.materials else None
            shader = mat.node_tree.nodes.get("Principled BSDF") if mat and mat.use_nodes else None
            color = shader.inputs["Base Color"].default_value[:] if shader else (.4,.4,.4,1)
            finish = (shader.inputs["Metallic"].default_value, 1-shader.inputs["Roughness"].default_value, 0, 0) if shader else (0,.5,0,0)
            tag = 0
            if mat and mat.name.startswith(("Golden waffle crust","Toasted cone")):
                color=(*mat.diffuse_color[:3],1)
                tag=11
            if index == 0 and obj.name.startswith("Toffee end stamp"):
                tag=50 + int(obj.name.split(".")[-1] if "." in obj.name else 0) % 6
            if index == 3 and obj.name.startswith("Glossy muzzle lip"):
                tag=16 + int("." in obj.name)
            finish=(*finish[:3],tag)
            for loop in tri.loops:
                p = matrix @ mesh.vertices[mesh.loops[loop].vertex_index].co
                n = (normal_matrix @ mesh.corner_normals[loop].vector).normalized()
                if glass: color=(.64,.86,1,.15)
                key = struct.pack("<14f",p.y*scale,.145+(p.z-height)*scale,
                    (p.x-tip)*scale+.653,n.y,n.z,n.x,*color,*finish)
                indices.append(vertices.setdefault(key,len(vertices)))
        model.to_mesh_clear()
    with (destination / (resource+".bytes")).open("wb") as out:
        out.write(struct.pack("<4sI", b"WART", len(pieces)))
        for (part,glass),(vertices,indices) in sorted(pieces.items()):
            assert 0 < len(vertices) <= 100000 and 0 < len(indices) <= 600000,(name,part,len(vertices),len(indices))
            out.write(struct.pack("<BBII",part,glass,len(vertices),len(indices)))
            out.writelines(vertices)
            out.write(struct.pack(f"<{len(indices)}I", *indices))
    check_faces(destination / (resource+".bytes"), repair=True)
    print("EXPORTED",name,[(p,len(v),len(i)) for p,(v,i) in pieces.items()],flush=True)
