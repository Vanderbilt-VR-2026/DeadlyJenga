"""Export the rock-candy dagger or the Jawbreaker pistol.

blender -b "PvP Dagger body overhaul.blend" --python export_dagger_v2.py -- <destination.bytes>

For the pistol, open "PvP Pistol v3 A Jawbreaker.blend" and append --jawbreaker after the destination.

Same WART layout as export_weapon_art.py, but colours carry player-tint data for the
DeadlyJenga/CandyTintSurface shader instead of final colours:
  colour   = (cavity, zone blend, sparkle, opacity), or the fixed colour for Fixed zones
  finish   = (metallic, smoothness, zone A, zone B) with zones Light 0, Base 1, Dark 2, Fixed 3
Layer 0 is opaque candy; layer 1 is the translucent crystal blade.
"""
import struct
import sys
from pathlib import Path

import bpy

arguments = sys.argv[sys.argv.index("--") + 1:]
destination = arguments[0]
jawbreaker = "--jawbreaker" in arguments[1:]
ZONES = {"Light": 0, "Base": 1, "Dark": 2, "Fixed": 3}
root = bpy.data.objects["PvP Pistol v3 A - Jawbreaker hand-cannon" if jawbreaker else "PvP Dagger - body overhaul"]
magazine = bpy.data.objects["Animated ammunition assembly (magazine)"] if jawbreaker else None
if jawbreaker and magazine.parent != root:
    raise ValueError("The approved magazine must be attached to the pistol root.")
matrix = root.matrix_world.inverted()


def layers(material):
    """(blend attribute, other multiply attributes) from the study's candy node tree."""
    blend, multiply = None, []
    for node in material.node_tree.nodes:
        if node.type != "VERTEX_COLOR":
            continue
        linked_to_factor = any(link.to_socket.name == "Factor" for link in node.outputs[0].links)
        if linked_to_factor:
            blend = node.layer_name
        else:
            multiply.append(node.layer_name)
    return blend, multiply


def surface(material):
    bsdf = next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    metal = bsdf.inputs["Metallic"].default_value
    smooth = 1 - bsdf.inputs["Roughness"].default_value
    crystal = bsdf.inputs["Transmission Weight"].default_value > .3
    zone_a = ZONES[material.get("tint_zone", "Fixed")]
    zone_b = ZONES[material.get("tint_zone2", material.get("tint_zone", "Fixed"))]
    fixed = None
    if zone_a == ZONES["Fixed"]:
        tint = material.node_tree.nodes.get("Tint")
        fixed = (tint.outputs[0] if tint else bsdf.inputs["Base Color"]).default_value[:3]
    return crystal, fixed, (metal, smooth, zone_a, zone_b)


def xyz(v):
    return (v.x, v.z, v.y)


parts = {}
if jawbreaker:
    for name in ("Pulled taffy grip", "Rounded taffy heel"):
        grip = bpy.data.objects[name]
        modifier = grip.modifiers.new("Runtime taffy folds", "DECIMATE")
        modifier.ratio = .16
    bpy.context.view_layer.update()
graph = bpy.context.evaluated_depsgraph_get()
objects = root.children_recursive if jawbreaker else root.children
for obj in sorted(objects, key=lambda o: o.name):
    if obj.type not in {"MESH", "CURVE"} or obj.hide_render:
        continue
    assembly = int(magazine is not None and obj.parent == magazine)
    model = obj.evaluated_get(graph)
    mesh = model.to_mesh()
    mesh.calc_loop_triangles()
    transform = matrix @ obj.matrix_world
    normal_transform = transform.to_3x3().inverted_safe().transposed()
    for triangle in mesh.loop_triangles:
        material = mesh.materials[triangle.material_index]
        crystal, fixed, finish = surface(material)
        blend, multiply = layers(material)
        vertices, indices = parts.setdefault((assembly, int(crystal)), ({}, []))
        for loop in reversed(triangle.loops):
            def attr(name, default=1.0):
                data = mesh.color_attributes.get(name) if name else None
                return data.data[loop].color[0] if data else default
            cavity = attr("Cavity") if "Cavity" in multiply else 1.0
            sparkle = 1.0
            for name in multiply:
                if name != "Cavity":
                    sparkle *= attr(name)
            if fixed is not None:
                color = (fixed[0] * cavity, fixed[1] * cavity, fixed[2] * cavity, 1)
            else:
                color = (cavity, attr(blend, 0.0), sparkle, 1)
            point = transform @ mesh.vertices[mesh.loops[loop].vertex_index].co
            normal = (normal_transform @ mesh.corner_normals[loop].vector).normalized()
            key = tuple(round(x, 6) for x in (*xyz(point), *xyz(normal), *color, *finish))
            indices.append(vertices.setdefault(key, len(vertices)))
    model.to_mesh_clear()
    print("PART", obj.name, flush=True)

# Report where the kept original parts sit, to check the axes against the game's dagger.
for obj in bpy.data.objects:
    if obj.type == "MESH" and obj.name.startswith(("Foundry Dagger", "Rock candy")):
        owner = obj.parent
        while owner and owner.parent:
            owner = owner.parent
        space = owner.matrix_world.inverted() if owner else matrix
        points = [xyz(space @ obj.matrix_world @ v.co) for v in obj.data.vertices]
        low = [round(min(p[i] for p in points), 4) for i in range(3)]
        high = [round(max(p[i] for p in points), 4) for i in range(3)]
        print("BOUNDS", obj.name, owner.name if owner else "-", low, high, flush=True)

with Path(destination).open("wb") as output:
    sections = [(section, data) for section, data in sorted(parts.items()) if data[1]]
    output.write(struct.pack("<4sI", b"WART", len(sections)))
    for (assembly, layer), (vertices, indices) in sections:
        print("SECTION", assembly, layer, len(vertices), len(indices) // 3, flush=True)
        output.write(struct.pack("<BBII", assembly, layer, len(vertices), len(indices)))
        for vertex in vertices:
            output.write(struct.pack("<14f", *vertex))
        output.write(struct.pack(f"<{len(indices)}I", *indices))
print("DONE", destination)
