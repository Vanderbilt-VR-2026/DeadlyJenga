"""Export the reviewed Peppermint Slugger to the existing WART weapon format.

blender -b "<approved bat.blend>" --python export_peppermint_bat.py -- "<output.bytes>"
"""
import math
import struct
import sys
from pathlib import Path

import bpy

destination = Path(sys.argv[sys.argv.index("--") + 1])
scene = bpy.context.scene
scene.render.threads_mode = "FIXED"
scene.render.threads = 6
settings = ("Peppermint candy cane body", "Chocolate dip", "Starlight mint handle knob",
            "Six-flute red licorice", "Flared candy barb", "Overlapping flat sour belt ribbon",
            "Modeled sour sugar grains", "Jagged peppermint shards")
objects = sorted((obj for obj in scene.objects if obj.name.startswith(settings)), key=lambda obj: obj.name)
assert all(any(obj.name.startswith(prefix) for obj in objects) for prefix in settings)

for obj in objects:
    if obj.name.startswith("Six-flute red licorice"):
        modifier = obj.modifiers.new("Runtime strand budget", "DECIMATE")
        modifier.ratio = .105
    elif obj.name.startswith("Chocolate dip"):
        modifier = obj.modifiers.new("Runtime chocolate budget", "DECIMATE")
        modifier.ratio = .52
    elif obj.type == "CURVE":
        obj.data.resolution_u = 4
        obj.data.bevel_resolution = 1
bpy.context.view_layer.update()
graph = bpy.context.evaluated_depsgraph_get()

def position(v):
    # Match the old bat's -0.17 to 0.916 hold-axis extents.
    return (v.y * .188, v.z * .188, (v.x + 2.846) * .188 - .17)

vertices = {}
indices = []
for obj in objects:
    evaluated = obj.evaluated_get(graph)
    mesh = evaluated.to_mesh()
    mesh.calc_loop_triangles()
    body = obj.name.startswith(settings[0])
    mint = obj.name.startswith(settings[2])
    sugar = obj.name.startswith(settings[6])
    uv = mesh.uv_layers.active if body else None
    normal_transform = obj.matrix_world.to_3x3().inverted_safe().transposed()
    for tri in mesh.loop_triangles:
        if sugar and tri.polygon_index // 8 % 8 != 0:
            continue
        mat = mesh.materials[tri.material_index]
        shader = mat.node_tree.nodes.get("Principled BSDF")
        color = tuple(shader.inputs["Base Color"].default_value)
        if obj.name.startswith("Chocolate dip"):
            color = tuple(mat.diffuse_color)
        points = [obj.matrix_world @ mesh.vertices[mesh.loops[index].vertex_index].co for index in tri.loops]
        if body and min(point.x for point in points) > -.02:
            continue
        angles = [math.atan2(v.z,v.y) for v in points] if mint else None
        if mint:
            angles = [angles[0] + math.remainder(angle - angles[0], math.tau) for angle in angles]
        for i, (loop_index, point) in enumerate(zip(tri.loops, points)):
            normal = (normal_transform @ mesh.corner_normals[loop_index].vector).normalized()
            smooth = 1 - shader.inputs["Roughness"].default_value
            phase, pattern = 0, 0
            if body:
                u,v = uv.data[loop_index].uv
                phase, pattern = 2*u + 7.5*v, 2
                smooth = .81
            elif mint:
                radius=math.hypot(point.y,point.z)
                phase = 8*angles[i]/math.tau - 6.8*radius
                pattern = 3.25 if radius < .036 else 3
            vertex = tuple(round(x,6) for x in (*position(point), normal.y,normal.z,normal.x,
                                                  *color,0,smooth,phase,pattern))
            indices.append(vertices.setdefault(vertex, len(vertices)))
    evaluated.to_mesh_clear()
assert len(vertices) < 100000 and len(indices) < 600000
assert min(v[2] for v in vertices) < -.16 and .91 < max(v[2] for v in vertices) < .93
print(f"{len(vertices)} vertices, {len(indices)//3} triangles")
with destination.open("wb") as output:
    output.write(struct.pack("<4sIBBII", b"WART",1,0,0,len(vertices),len(indices)))
    for vertex in vertices:
        output.write(struct.pack("<14f",*vertex))
    output.write(struct.pack(f"<{len(indices)}I",*indices))
