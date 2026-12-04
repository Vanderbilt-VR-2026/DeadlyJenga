"""Bake evaluated Blender rigs, lattices and shape keys into a shared runtime mesh cache.
Blender -b -t 3 -P export_motion.py -- <animation library/Animals> <output> [names ...]
"""
import bpy, numpy as np, json, gzip, struct, sys, math
from pathlib import Path

def positions(mesh):
    result = np.empty(len(mesh.vertices)*3, np.float32)
    mesh.vertices.foreach_get("co",result)
    return result.reshape(-1,3)

def transformed(points, obj):
    m=np.asarray(obj.matrix_world)
    return points @ m[:3,:3].T + m[:3,3]

def bake(src, out):
    name=src.stem
    bpy.ops.wm.open_mainfile(filepath=str(src))
    sc=bpy.context.scene
    root=bpy.data.objects["Body travel · animation"]
    objects=[o for o in root.children_recursive if not o.hide_render and o.type in ("MESH","CURVE")]
    for o in objects:
        for mod in o.modifiers:
            if mod.type=="SUBSURF": mod.levels=min(1,mod.levels)
    clips=json.loads(src.with_suffix(".clips.json").read_text())
    sc.frame_set(0)
    dg=bpy.context.evaluated_depsgraph_get()
    records=[]; allpos=[]; ids=[]; colors=[]; triangles=[]; offset=0
    for o in objects:
        ev=o.evaluated_get(dg); m=ev.to_mesh()
        if not m or not m.polygons:
            if m: ev.to_mesh_clear()
            continue
        pos=positions(m); world=transformed(pos,ev)
        if not np.isfinite(world).all(): raise ValueError(o.name)
        allpos.append(world)
        m.calc_loop_triangles()
        tri=np.empty(len(m.loop_triangles)*3,np.int32);m.loop_triangles.foreach_get("vertices",tri)
        mats=np.empty(len(m.loop_triangles),np.int32);m.loop_triangles.foreach_get("material_index",mats)
        palette=[]
        for mat in m.materials:
            c=mat.diffuse_color[:3] if mat else (.5,.5,.5)
            if mat and mat.node_tree:
                bs=next((n for n in mat.node_tree.nodes if n.type=="BSDF_PRINCIPLED"),None)
                if bs and not bs.inputs["Base Color"].is_linked:c=bs.inputs["Base Color"].default_value[:3]
            palette.append(c)
        records.append((o,pos,tri.reshape(-1,3),mats,palette or [(.5,.5,.5)]))
        ev.to_mesh_clear()
    raw=np.concatenate(allpos)
    low=raw.min(0); high=raw.max(0); extent=max(high-low)
    anchor=np.array(root.matrix_world.translation)
    # Group within each original mesh and material. Thin articulated parts stay independent.
    bindings=[]
    for (o,pos,faces,matidx,palette),wp in zip(records,allpos):
        cells=np.rint((wp-low)/(extent/65)).astype(np.int32)
        for slot in np.unique(matidx):
            face=faces[matidx==slot]; v,inv=np.unique(face,return_inverse=True)
            _,rep,remap=np.unique(cells[v],axis=0,return_index=True,return_inverse=True)
            t=remap[inv].reshape(-1,3)
            t=t[(t[:,0]!=t[:,1])&(t[:,1]!=t[:,2])&(t[:,2]!=t[:,0])]
            if not len(t):continue
            used,inv=np.unique(t,return_inverse=True)
            idx=v[rep[used]]
            bindings.append((o,idx,pos[idx],len(pos)))
            triangles.append(inv.reshape(-1,3)[:,::-1]+offset);offset+=len(idx)
            colors.extend([palette[min(slot,len(palette)-1)]]*len(idx))
    # Preserve shape deformation only for objects with deformer inputs. Rigid ornaments need a matrix only.
    stable={}
    for o,_,_,_ in bindings:
        stable[o]=o.type=="MESH" and not o.data.shape_keys and not any(m.type in
            ("ARMATURE","LATTICE","CAST","SIMPLE_DEFORM","HOOK","MESH_DEFORM","SURFACE_DEFORM","NODES","DISPLACE") for m in o.modifiers)
    forward_x=name in ("Midnight Marshal","Sunwing Dromedary","Polar Bear","Silkfin","Skipper","Sunveil","Pebble","Tumbleweed")
    axes=[1,2,0] if forward_x else [0,2,1]
    sign=np.array([-1,1,1 if forward_x else -1])
    output=[]; metadata=[]; frames=0
    for clip in clips:
        a,b=clip["start"],clip["end"]
        sample=np.unique(np.rint(np.linspace(a,b,min(24,max(6,math.ceil((b-a)/4)+1)))).astype(int))
        events=[dict(name=k.name,time=(k.frame-a)/max(1,b-a)) for k in sc.timeline_markers if a<=k.frame<=b and k.name in clip["events"]]
        metadata.append(dict(name=clip["clip"],first=frames,count=len(sample),duration=(b-a)/sc.render.fps,events=events))
        for frame in sample:
            sc.frame_set(int(frame));dg=bpy.context.evaluated_depsgraph_get(); cache={}; parts=[]
            at=np.array(root.evaluated_get(dg).matrix_world.translation)
            for o,idx,rest,n in bindings:
                ev=o.evaluated_get(dg)
                if stable[o]: p=rest
                else:
                    if o not in cache:
                        me=ev.to_mesh()
                        if len(me.vertices)!=n:raise RuntimeError("Changing topology: "+o.name)
                        cache[o]=positions(me);ev.to_mesh_clear()
                    p=cache[o][idx]
                parts.append(transformed(p,ev))
            xyz=(np.concatenate(parts)-at+(anchor-low)*[0,0,1])/extent
            output.append((xyz[:,axes]*sign).astype(np.float32))
            frames+=1
    poses=np.stack(output); lo=poses.min(axis=(0,1));span=np.maximum(poses.max(axis=(0,1))-lo,.0001)
    col=np.clip(np.asarray(colors),0,1)
    srgb=np.where(col<.0031308,col*12.92,1.055*col**(1/2.4)-.055)
    header=json.dumps(dict(name=name,vertices=offset,frames=frames,clips=metadata,lo=lo.tolist(),span=span.tolist()),ensure_ascii=False).encode()
    tri=np.concatenate(triangles).astype("<i4")
    target=out/(name+".motion")
    with gzip.GzipFile(str(target)+".tmp","wb",compresslevel=4,mtime=0) as f:
        f.write(struct.pack("<iii",len(header),offset,tri.size));f.write(header)
        f.write(np.rint(srgb*255).astype("u1").tobytes());f.write(tri.tobytes())
        for frame in poses:f.write(np.rint((frame-lo)/span*65535).astype("<u2").tobytes())
    Path(str(target)+".tmp").replace(target)
    print("BAKED",name,offset,tri.size//3,frames,flush=True)
args=sys.argv[sys.argv.index("--")+1:]
folder,out=map(Path,args[:2]);out.mkdir(parents=True,exist_ok=True)
for name in args[2:] or [p.stem for p in sorted(folder.glob("*.blend"))]:
    bake(folder/(name+".blend"),out)
