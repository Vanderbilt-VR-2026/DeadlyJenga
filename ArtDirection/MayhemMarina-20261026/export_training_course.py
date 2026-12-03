"""Export Marina Training Course.blend to the Unity Marina TrainingCourse resource directory."""
import bpy
import gzip
import json
import math
from pathlib import Path
import struct
import sys
from mathutils import Vector

out = Path(sys.argv[-1])
forward = Vector((.82, .57)).normalized()
right = Vector((forward.y, -forward.x))
def direction(v):
    return Vector((-forward.dot(v.xy), v.z, right.dot(v.xy)))
objects = sorted(bpy.context.scene.objects, key=lambda o:o.name)
assert len(objects) == 13 and all(o.type == 'MESH' for o in objects)
corners = [direction(o.matrix_world @ Vector(v)) for o in objects for v in o.bound_box]
jump = next(o for o in objects if 'Tutorial Red' in o.name)
# Place the back row on the west deck and align JUMP with the connector centreline.
offset = Vector((-19.28-min(p.x for p in corners),1.285,7.6-direction(jump.matrix_world.translation).z))
groups = {}
boxes = []
for o in objects:
    mat = o.data.materials[0]
    word = next((w for c,w in [('Red','Jump'),('Green','Vault'),('Purple','Climb')] if 'Tutorial '+c in o.name),'')
    color = next(c for c in ('Red','Green','Purple') if c in o.name)
    key = word or color
    if key not in groups:
        groups[key] = ({},[],[],list(mat.diffuse_color[:3]))
    lookup, vertices, indices, _ = groups[key]
    if word:
        img = next(n.image for n in mat.node_tree.nodes if n.type=='TEX_IMAGE')
        (out/(word+'.png')).write_bytes(img.packed_file.data)
    # Leave a run-up beyond the ramp; keep the three tutorial obstacles rigidly aligned.
    placement = offset + Vector((-2.35 if word else 0,0,0))
    m = o.matrix_world
    local = [Vector(v) for v in o.bound_box]
    center = direction(m @ (sum(local,Vector())/8))+placement
    ext = [max(v[i] for v in local)-min(v[i] for v in local) for i in range(3)]
    x,y,z = [a*b for a,b in zip(ext,o.scale)]
    axis = direction(m.to_3x3() @ Vector((1,0,0)))
    boxes.append(dict(name=o.name, center=list(center), size=[x,z,y], yaw=math.degrees(math.atan2(-axis.z,axis.x))))
    mesh=o.data
    mesh.calc_loop_triangles()
    normals = [n.vector.copy() for n in mesh.corner_normals]
    uv = mesh.uv_layers.get('Crate spray projection') if word else None
    normal_matrix=m.to_3x3().inverted_safe().transposed()
    for tri in mesh.loop_triangles:
        for li in reversed(tri.loops):
            p=direction(m @ mesh.vertices[mesh.loops[li].vertex_index].co)+placement
            n=direction(normal_matrix @ normals[li]).normalized()
            u,v=uv.data[li].uv if uv else (0,0)
            data=tuple(round(a,6) for a in (*p,*n,u,v*(4 if word=='Climb' else 1)))
            if data not in lookup:
                lookup[data]=len(vertices);vertices.append(data)
            indices.append(lookup[data])
with gzip.GzipFile(str(out/'CourseMesh.bytes'),'wb',mtime=0) as stream:
    for _,vs,ix,_ in groups.values():
        stream.write(struct.pack('<ii',len(vs),len(ix)))
        for v in vs:stream.write(struct.pack('<8f',*v))
        stream.write(struct.pack('<%di'%len(ix),*ix))
layout=dict(boxes=boxes,batches=[dict(name=k,color=data[3],paint=k if k in ('Jump','Vault','Climb') else '') for k,data in groups.items()])
(out/'CourseLayout.json').write_text(json.dumps(layout,indent=2)+'\n')
for axis in (0,2):
    positions=[vertex[axis] for _,vertices,_,_ in groups.values() for vertex in vertices]
    print('Deck extent',axis,min(positions),max(positions))
print('triangles',sum(len(v[2])//3 for v in groups.values()))
