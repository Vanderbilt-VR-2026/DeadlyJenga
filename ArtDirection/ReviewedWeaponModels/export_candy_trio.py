import math,struct
def cherry(data):
    # Unit sphere centered on the animated charge transform.
    verts=[]
    faces=[]
    for i in range(13):
        a=math.pi*i/12
        for j in range(24):
            b=math.pi*j/12
            n=(math.sin(a)*math.cos(b),math.cos(a),math.sin(a)*math.sin(b))
            verts.append(struct.pack('<14f',*(v*.021 for v in n),*n,.96,.008,.03,1,.08,.88,0,0))
            if i:
                v=24*(i-1)+j
                w=24*(i-1)+(j+1)%24
                if i>1: faces.extend((v,w,v+24))
                if i<12: faces.extend((w,w+24,v+24))
    assert data[:8]==struct.pack('<4sI',b'WART',4)
    return struct.pack('<4sI',b'WART',5)+data[8:]+struct.pack('<BBII',4,0,len(verts),len(faces))+b''.join(verts)+struct.pack('<%dI'%len(faces),*faces)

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
    ("Duo/Break Time/Break Time Rig","BreakTimeAR",2.708,.303,.177),
    ("Duo/Cherry Metal/Cherry Metal Rig","CherryMetalFlintlock",2.304,.30,.166),
    ("Juice rush/Melon Rush - synced","MelonRush",3.024,.466,.162),
]
destination.mkdir(parents=True, exist_ok=True)
for index, (name, resource, tip, height, scale) in enumerate(models):
    bpy.ops.wm.open_mainfile(filepath=str(source / (name + ".blend")))
    scene = bpy.context.scene
    scene.frame_set(scene.frame_start)
    root = bpy.data.objects[["Break Time | carry","Cherry Metal | carry","Melon Rush | Held assembly"][index]]
    tree = list(root.children_recursive)
    pieces = defaultdict(lambda: ({}, []))
    for obj in tree:
        if obj.type not in {"MESH", "CURVE"} or obj.hide_render: continue
        ancestors = [obj.name]
        parent = obj.parent
        while parent and parent != root:
            ancestors.append(parent.name)
            parent = parent.parent
        if "Bar | new" in ancestors or "Cherry charge" in ancestors or "Taffy light" in obj.name: continue
        part = 0
        if index == 0 and "Bar | spent" in ancestors: part = 1
        if index == 1:
            if "Candy curl" in ancestors: part = 1
            if "Candy petal" in ancestors: part = 2
        if index == 2:
            if "Lid | forward pivot" in ancestors: part = 1
            if obj.name.startswith("Ammo "): part = 1 + int(obj.name.split()[1])
        if "Finger press" in ancestors or obj.name == "Poured candy crescent": part = [2,3,21][index]
        glass=0
        pulp=obj.name.startswith("Attached watermelon")
        if obj.type=="CURVE":
            obj.data.resolution_u=min(4,obj.data.resolution_u)
            obj.data.bevel_resolution=min(1,obj.data.bevel_resolution)
        elif len(obj.data.polygons)>65 and not pulp:
            mod=obj.modifiers.new("Runtime budget","DECIMATE")
            mod.ratio=min(.45,max(.006,(113 if index==0 else 340)/len(obj.data.polygons)))
        model = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
        mesh = model.to_mesh()
        mesh.calc_loop_triangles()
        matrix = root.matrix_world.inverted() @ model.matrix_world
        normal_matrix = matrix.to_3x3().inverted_safe().transposed()
        flip = matrix.determinant()>0
        for tri in mesh.loop_triangles:
            if pulp:
                mid=sum((matrix @ mesh.vertices[v].co).x for v in tri.vertices)/3
                part=16+min(4,max(0,int((mid+1.45)/.532)))
            vertices,indices=pieces[part,glass]
            mat = mesh.materials[tri.material_index] if mesh.materials else None
            shader = mat.node_tree.nodes.get("Principled BSDF") if mat and mat.use_nodes else None
            color = shader.inputs["Base Color"].default_value[:] if shader else (.4,.4,.4,1)
            finish = (shader.inputs["Metallic"].default_value, 1-shader.inputs["Roughness"].default_value, 0, 0) if shader else (0,.5,0,0)
            if mat and (not shader or shader.inputs["Base Color"].is_linked):
                color=(*mat.diffuse_color[:3],1)
            tag=0
            if pulp: tag=12
            elif mat and mat.name.startswith("Strawberry sugar jelly"): tag=13
            elif index==0 and part==1 and obj.name.startswith(("Moulded chocolate","Raised centre","Coin emboss")): tag=18
            finish=(*finish[:3],tag)
            for loop in (reversed(tri.loops) if flip else tri.loops):
                p = matrix @ mesh.vertices[mesh.loops[loop].vertex_index].co
                n = (normal_matrix @ mesh.corner_normals[loop].vector).normalized()
                if mat and mat.name=="Rind":
                    import math
                    band=.83+.22*math.sin(21*p.x+math.sin(p.z*12))
                    color=(.008,.32*band,.067*band,1)
                if mat and mat.name=="Watermelon": color=(.98,.026,.076,1)
                if mat and mat.name=="Liquorice": color=(.011,.003,.012,1)
                if mat and mat.name=="Lime": color=(.41,.86,.02,1)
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
    if index == 1:
        path = destination / (resource+".bytes")
        path.write_bytes(cherry(path.read_bytes()))
    check_faces(destination / (resource+".bytes"), repair=True)
    print("EXPORTED",name,[(p,len(v),len(i)) for p,(v,i) in pieces.items()],flush=True)
