"""Update the batched foliage in the imported physical lobby to match Marina's revised grove positions."""
import math
import bpy,bmesh
from mathutils import Vector
def refresh_planting():
    coast=[(-20,-2,-20.8,-2.6),(-18.8,1,-25.4,-1),(-19,5,-25.9,4.4),(-19,9,-29.3,8.9),(-18,13,-27.7,13.8),(-15,13,-26.2,21.3),(-12,13,-21.6,24.5),(-9.5,12,-16.8,20.9),(-6,10.5,-12,19.8),(-3,10.5,-8.5,24.8),(0,10.5,-4.4,26),(4,10.5,1,21.4),(7.8,10,7.2,18.9)]
    def smooth(t):
        t=min(1,max(0,t));return t*t*(3-2*t)
    def beach(s,u):
        k=int(s);t=s-k
        a,b,c,d=[Vector(coast[j]) for j in [k-1,k,k+1,k+2]]
        row=(2*b+(-a+c)*t+(2*a-5*b+4*c-d)*t*t+(-a+3*b-3*c+d)*t**3)*.5
        x=row.x*(1-u)+row.z*u;y=row.y*(1-u)+row.w*u
        h=.38+math.sin(u*math.pi)*smooth((s-3.6)/1.6)*min(1,abs(x+12)/3)*(.8+.32*math.sin(s*1.9))
        return Vector((x,y,h))
    names=['StudioBark','StudioBarkRings','StudioLeaf','StudioLeafLight']
    meshes={k:next(o for o in bpy.context.scene.objects if o.name.endswith(' '+k)) for k in names}
    cursors=dict.fromkeys(names,0);blooms=[]
    def shift(key,n,delta):
        start=cursors[key];cursors[key]+=n
        if delta.length<.001:return
        ob=meshes[key];local=ob.matrix_world.inverted().to_3x3()@delta
        for i in range(start,start+n):ob.data.vertices[i].co+=local
    def shrub(seed,p,q,scale):
        diff=q-p
        if diff.length>.001:
            ob=meshes['StudioLeafLight'];at=ob.matrix_world@ob.data.vertices[cursors['StudioLeafLight']].co
            assert (at-p).length<.02,(seed,at,p)
        shift('StudioLeafLight',168,diff);shift('StudioLeaf',168+(306 if seed%3==0 else 0),diff)
        if diff.length>.001 and seed%3==0:blooms.append((p+Vector((0,0,.48*scale)),diff))
    def palm(seed,p,q):
        diff=q-p
        shift('StudioBark',317,diff);shift('StudioBarkRings',1174,diff)
        shift('StudioLeaf',4704,diff);shift('StudioLeafLight',4704+8*142,diff)
        shrub(seed,p,q,.8)
    zero=Vector((0,0,0))
    for seed in [0,7]:palm(seed,zero,zero)
    for i,s in enumerate([2,4.8,5.5,6.1,8.8,9.5]):
        p=beach(s,.41+.09*(i%3));q=beach(s,.09) if i in [3,5] else p
        palm(i+10,p,q)
        for j in range(4):
            st=s+(j-1.5)*.18;u=.31+.09*(j%3);p=beach(st,u)
            q=beach(st,.075+.03*j) if i in [3,5] or (i==2 and j>=2) else p
            shrub(i*7+j,p,q,.72+j*.14)
    for o in bpy.context.scene.objects:
        if o.type!='MESH':continue
        if not any(k in o.name for k in ['Brass','Coral','Purple']):continue
        inv=o.matrix_world.inverted().to_3x3()
        for v in o.data.vertices:
            p=o.matrix_world@v.co
            for anchor,delta in blooms:
                if abs(p.z-anchor.z)<.09 and (p.xy-anchor.xy).length<.45:
                    v.co+=inv@delta;break
    # Remove the former two dot-matrix boards from the exported Blender snapshot.
    for o in bpy.context.scene.objects:
        if not (o.name.endswith('BlueLed') or o.name.endswith('Metal.052')):continue
        bm=bmesh.new();bm.from_mesh(o.data);remove=[]
        for face in bm.faces:
            p=o.matrix_world@face.calc_center_median()
            if 7.20<p.x<7.76 and abs(p.z-5.50)<.29 and min(abs(p.y-.55),abs(p.y-7.65))<1.28:remove.append(face)
        bmesh.ops.delete(bm,geom=remove,context='FACES');bm.to_mesh(o.data);bm.free()
refresh_planting()
