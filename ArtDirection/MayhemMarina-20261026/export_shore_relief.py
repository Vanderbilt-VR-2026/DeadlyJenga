"""Export evaluated shoreline relief from the physical Marina master into Unity's studio mesh format.

Run Blender in background on the Sunrise Promenade master, passing the destination
MayhemMarina Resources directory after --. The physical export uses Unity X/Z/Y.
"""
import gzip
import json
import struct
import sys
from pathlib import Path

import bpy


def export_surface(obj, output):
    reduce = obj.modifiers.new("Runtime relief budget", "DECIMATE")
    reduce.ratio = .26
    vertices, indices, lookup = [], [], {}
    append_mesh(obj,vertices,indices,lookup)
    with gzip.GzipFile(str(output), "wb", mtime=0) as target:
        write_mesh(target,vertices,indices)
    print(output.name, len(vertices), len(indices)//3)


def append_mesh(obj, vertices, indices, lookup):
    evaluated = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    mesh = evaluated.to_mesh()
    try:
        mesh.calc_loop_triangles()
        world = evaluated.matrix_world
        normal_matrix = world.to_3x3().inverted().transposed()
        uv = mesh.uv_layers.active.data if mesh.uv_layers.active else None
        for tri in mesh.loop_triangles:
            for loop in reversed(tri.loops):
                point = world @ mesh.vertices[mesh.loops[loop].vertex_index].co
                normal = (normal_matrix @ mesh.corner_normals[loop].vector).normalized()
                vertex = struct.pack('<8f', point.x, point.z, point.y, normal.x, normal.z,
                                     normal.y, *(uv[loop].uv if uv else (point.x, point.z)))
                if vertex not in lookup:
                    lookup[vertex] = len(vertices)
                    vertices.append(vertex)
                indices.append(lookup[vertex])
    finally:
        evaluated.to_mesh_clear()


def write_mesh(target,vertices,indices):
    target.write(struct.pack('<ii',len(vertices),len(indices)))
    target.write(b''.join(vertices))
    target.write(struct.pack(f'<{len(indices)}I', *indices))


destination = Path(sys.argv[sys.argv.index('--')+1])
architecture = bpy.data.collections['01  Island architecture']
for label, modifier in [('Rock', 'Fractured outcrops'), ('Sand', 'Scuffed and settled swash')]:
    obj, = [o for o in architecture.objects if modifier in o.modifiers]
    export_surface(obj, destination / f'ShoreRelief{label}.bytes')


# These marks belong on the carved log underneath the later painted mask.
# Earlier eye overlays occupy the same sockets as the final painted eyes.
finishes = []
curves = bpy.data.collections['07  Dock joinery and beach scatter'].objects
with gzip.GzipFile(str(destination/'CarvingJoinery.bytes'),'wb',mtime=0) as target:
    for name,prefixes,color in [
            ('Cut timber incisions',('Fine seasoning split','Weathered chisel line'),(.065,.035,.022)),
            ('Shell inlaid chevron',('Crown and foot',),(.44,.36,.23))]:
        vs,ix,lut=[],[],{}
        for obj in curves:
            if obj.name.startswith(prefixes) and not obj.hide_render:
                obj.data.bevel_resolution=0
                reduce=obj.modifiers.new('Streamline thin inlays','DECIMATE')
                reduce.ratio=.32
                append_mesh(obj,vs,ix,lut)
        assert ix,name
        write_mesh(target,vs,ix)
        finishes.append(dict(name=name,color=color,alpha=1,metal=0,rough=.67,strength=0,glow=[0,0,0]))
        print(name,len(ix)//3)
(destination/'CarvingJoineryFinishes.json').write_text(json.dumps(dict(materials=finishes),indent=2)+'\n')
