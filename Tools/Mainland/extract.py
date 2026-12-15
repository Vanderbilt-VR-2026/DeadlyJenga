from pathlib import Path
import sys,pickle,bpy,numpy as np
root=Path(sys.argv[sys.argv.index('--')+1]);dest=Path(__file__).parent/'pieces';dest.mkdir(exist_ok=True)
for path in sorted(root.glob('*.blend')):
 i=int(path.name[:3]);out=dest/str(i)
 if out.exists():continue
 bpy.ops.wm.open_mainfile(filepath=str(path),load_ui=False)
 s=bpy.context.scene;s.frame_set(1)
 for c in bpy.data.curves:
  c.resolution_u=3;c.bevel_resolution=0
  if hasattr(c,'body'):c.bevel_depth=0
 dg=bpy.context.evaluated_depsgraph_get()
 objects=[];meshes={}
 for col in bpy.data.collections:
  for o in col.objects:
   if o.hide_render or o.type not in ('MESH','CURVE','FONT') or o.name.startswith('CC • guest'):continue
   ob=o.evaluated_get(dg);mat=ob.active_material
   color=tuple(mat.diffuse_color) if mat else (.8,.7,.5,1)
   key=ob.data.as_pointer()
   if key not in meshes:
    m=ob.data if o.type=='MESH' else ob.to_mesh()
    if not m or not len(m.polygons):continue
    v=np.empty(len(m.vertices)*3,'f');m.vertices.foreach_get('co',v)
    idx=np.empty(len(m.loop_triangles)*3,'i');m.loop_triangles.foreach_get('vertices',idx)
    meshes[key]=(v.reshape(-1,3),idx.reshape(-1,3))
    if o.type!='MESH':ob.to_mesh_clear()
   objects.append((col.name,o.name,o.type,color,key,np.array(ob.matrix_world,dtype='f')[:3]))
 tmp=out.with_suffix('.tmp');tmp.write_bytes(pickle.dumps((path.stem,s['Floors'],objects,meshes),protocol=5));tmp.replace(out)
 print('BAKED',i,len(objects),out.stat().st_size,flush=True)
