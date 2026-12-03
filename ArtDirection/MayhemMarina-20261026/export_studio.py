"""Blender 5.x: -b <Canopy.blend> -P export_studio.py -- <Unity resources directory>."""
import bpy
import gzip
import json
import math
import re
import struct
import sys
from collections import defaultdict
from pathlib import Path
from mathutils import Vector

out = Path(sys.argv[sys.argv.index("--") + 1])
out.mkdir(parents=True, exist_ok=True)
layout_only = "--reuse-mesh" in sys.argv and (out/"StudioMesh.bytes").exists()
reuse_bakes = "--reuse-bakes" in sys.argv
groups = ["Shell", "Storefront", "Roof and cupola", "Porch", "Fixtures", "Merchandise",
          "Lights", "Figures (game avatars)", "Beach storefront details"]
deps = bpy.context.evaluated_depsgraph_get()
batches = defaultdict(lambda: ({}, [], []))
blocks, lamps, displays = [], [], []
solids = ("Shop floor", "Front wall", "Back wall", "Left wall", "Right wall", "Window glass",
          "Left display window glass", "Right display window glass", "Door glass", "Timber post", "Surfboard", "Counter body", "Counter top",
          "Case base", "Case glass", "Case top", "Table top", "Hat shelf", "Centrepiece tier")

def unity(p):
    return (-p.x, p.z, -p.y)

for group in groups:
    for obj in bpy.data.collections[group].objects:
        if group == "Beach storefront details" and obj.name.startswith("Life ring"):
            continue
        if group == "Storefront" and obj.name.startswith(("Awning stripe", "Awning scallop", "Awning bar")):
            continue
        if group == "Beach storefront details" and obj.name.startswith(("Timber post", "Rope wrap")):
            center = obj.matrix_world @ (sum((Vector(v) for v in obj.bound_box), Vector()) / 8)
            if min(abs(-center.y-end) for end in (-1.65, 9.85)) < .05:
                continue
        if group == "Figures (game avatars)":
            # Only the support sticks belong in the baked mesh. Unity dresses the live figures.
            if not obj.name.startswith("Hanger stick"):
                if obj.name.startswith("Stand-in head") and not obj.hide_render:
                    x, y, z = unity(obj.matrix_world @ (sum((Vector(v) for v in obj.bound_box), Vector()) / 8))
                    if not (10.5 < x < 15.6 and z > 8.3):
                        pose = ("Hanging" if x < 12.5 else "Head") if z < -.5 else "Display"
                        displays.append(dict(p=[x,y,z], pose=pose))
                continue
        if obj.hide_render:
            continue
        if obj.type == "LIGHT":
            if obj.name.startswith(("Chandelier light", "Ship lantern light", "Shop fill", "Display spot")):
                lamps.append(dict(name=obj.name, p=unity(obj.matrix_world.translation),
                                  color=list(obj.data.color), watts=obj.data.energy,
                                  aim=unity(obj.matrix_world.to_quaternion() @ Vector((0,0,-1)))))
            continue
        if obj.type not in ("MESH", "FONT", "CURVE"):
            continue
        if layout_only and not obj.name.startswith(solids):
            continue
        ev = obj.evaluated_get(deps)
        me = ev.to_mesh()
        me.calc_loop_triangles()
        world = ev.matrix_world
        normal_matrix = world.to_3x3().inverted_safe().transposed()
        if obj.name.startswith(solids):
            corners = [unity(world @ Vector(c)) for c in ev.bound_box]
            lo, hi = zip(*[(min(col), max(col)) for col in zip(*corners)])
            blocks.append(dict(name=obj.name, p=[(a+b)/2 for a,b in zip(lo,hi)],
                               size=[b-a for a,b in zip(lo,hi)]))
        if layout_only:
            ev.to_mesh_clear()
            continue
        corner_normals = [n.vector.copy() for n in me.corner_normals]
        for tri in me.loop_triangles:
            mat = me.materials[tri.material_index] if me.materials else None
            if not mat:
                continue
            lookup, vertices, indices = batches[mat.name]
            axis = max(range(3), key=lambda j: abs(tri.normal[j]))
            coords = [(1,2),(0,2),(0,1)][axis]
            face = []
            for li in tri.loops:
                vert = me.vertices[me.loops[li].vertex_index]
                p = vert.co
                n = (normal_matrix @ corner_normals[li]).normalized()
                v = tuple(round(x,5) for x in (*unity(world @ p), *unity(n), p[coords[0]], p[coords[1]]))
                if v not in lookup:
                    lookup[v] = len(vertices)
                    vertices.append(v)
                face.append(lookup[v])
            indices.extend(face[::-1] if world.to_3x3().determinant() > 0 else face)
        ev.to_mesh_clear()

names = sorted(batches)
if layout_only:
    previous = json.loads((out/"StudioLayout.json").read_text())
    names = [f["name"] for f in previous["materials"][:previous["meshCount"]]]
else:
    with gzip.GzipFile(str(out/"StudioMesh.bytes"), "wb", mtime=0) as f:
        for name in names:
            _, vs, ids = batches[name]
            f.write(struct.pack("<ii",len(vs),len(ids)))
            for v in vs:
                f.write(struct.pack("<8f",*v))
            f.write(struct.pack("<%di"%len(ids),*ids))

# Render material swatches in an isolated scene. Original procedural coordinates cover one metre.
stage = bpy.data.scenes.new("Studio swatches")
stage.render.engine = "CYCLES"
stage.cycles.samples = 1
stage.cycles.use_denoising = False
stage.view_settings.view_transform = "Standard"
stage.render.resolution_x = stage.render.resolution_y = 512
stage.render.resolution_percentage = 100
cam = bpy.data.objects.new("Swatch camera",bpy.data.cameras.new("Swatch"))
stage.collection.objects.link(cam)
stage.camera = cam
cam.location = (0,0,1)
cam.data.type = "ORTHO"
cam.data.ortho_scale = 1
geo = bpy.data.meshes.new("One metre")
geo.from_pydata([(-.51,-.51,0),(.51,-.51,0),(.51,.51,0),(-.51,.51,0)],[],[(0,1,2,3)])
tile = bpy.data.objects.new("Swatch",geo)
stage.collection.objects.link(tile)
materials = []
for name in names + ["LB Leaf","LB LeafLight","LB Wood","LB DarkWood"]:
    mat = bpy.data.materials[name]
    nt = mat.node_tree
    bs = next((n for n in nt.nodes if n.type=="BSDF_PRINCIPLED"),None) if nt else None
    def prop(key, default):
        return bs.inputs[key].default_value if bs else default
    color = list(prop("Base Color",mat.diffuse_color))
    alpha = prop("Alpha",1)
    if "glass" in name.lower() or prop("Transmission Weight",0) > .5:
        alpha = min(alpha,.18)
    entry = dict(name=name, color=color, rough=prop("Roughness",.5), metal=prop("Metallic",0),
                 alpha=alpha, glow=list(prop("Emission Color",[0,0,0,1]))[:3],
                 strength=prop("Emission Strength",0), texture="")
    entry.update(normal="", mask="", coat=prop("Coat Weight",0), coatRough=prop("Coat Roughness",.1))
    if bs:
        copy = mat.copy()
        tree = copy.node_tree
        shader = tree.nodes[bs.name]
        emission = tree.nodes.new("ShaderNodeEmission")
        output = next(n for n in tree.nodes if n.type=="OUTPUT_MATERIAL" and n.is_active_output)
        tree.links.new(emission.outputs[0],output.inputs[0])
        geo.materials.clear()
        geo.materials.append(copy)
        stem = re.sub("[^a-zA-Z0-9]+","_",name)
        def render_channel(socket, key, prefix, transform):
            entry[key] = prefix + stem
            if reuse_bakes and (out/(entry[key]+".png")).exists():
                return False
            tree.links.new(socket,emission.inputs[0])
            stage.view_settings.view_transform = transform
            stage.render.filepath = str(out/(entry[key]+".png"))
            bpy.ops.render.render(scene=stage.name,write_still=True)
            return True
        if shader.inputs["Base Color"].is_linked:
            render_channel(shader.inputs["Base Color"].links[0].from_socket,"texture","Finish_","Standard")
        if shader.inputs["Normal"].is_linked:
            encode = tree.nodes.new("ShaderNodeVectorMath")
            encode.operation = "MULTIPLY_ADD"
            encode.inputs[1].default_value = (.5,.5,.5)
            encode.inputs[2].default_value = (.5,.5,.5)
            tree.links.new(shader.inputs["Normal"].links[0].from_socket,encode.inputs[0])
            render_channel(encode.outputs[0],"normal","Normal_","Raw")
        roughness, metallic = shader.inputs["Roughness"], shader.inputs["Metallic"]
        if roughness.is_linked or metallic.is_linked:
            # URP Lit reads metal from red and smoothness from alpha.
            channels = tree.nodes.new("ShaderNodeCombineColor")
            for source, dest in [(metallic, channels.inputs[0]), (roughness, channels.inputs[1])]:
                if source.is_linked:
                    tree.links.new(source.links[0].from_socket, dest)
                else:
                    dest.default_value = source.default_value
            if not render_channel(channels.outputs[0],"mask","Mask_","Raw"):
                materials.append(entry)
                continue
            import numpy as np
            path = str(out/(entry["mask"]+".png"))
            packed = bpy.data.images.load(path, check_existing=False)
            packed.colorspace_settings.name = "Non-Color"
            pixels = np.empty(len(packed.pixels), dtype=np.float32)
            packed.pixels.foreach_get(pixels)
            rgba = pixels.reshape((-1,4))
            rgba[:,3] = 1 - rgba[:,1]
            rgba[:,1:3] = 1
            packed.alpha_mode = "CHANNEL_PACKED"
            packed.pixels.foreach_set(pixels)
            packed.file_format = "PNG"
            packed.save()
            bpy.data.images.remove(packed)
    materials.append(entry)
(out/"StudioLayout.json").write_text(json.dumps(dict(materials=materials, meshCount=len(names),
    boxes=blocks, lights=lamps, displays=displays),indent=1))
print("STUDIO EXPORTED",len(names),"mesh batches;",len(materials),"finishes",flush=True)
