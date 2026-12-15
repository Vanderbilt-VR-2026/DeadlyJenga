"""Run Blender in background with -- <directory with both Blender masters> <staging directory>."""
import bpy,sys,struct,math
from pathlib import Path
from mathutils import Vector,Matrix
from collections import defaultdict
sys.path.insert(0, str(Path(__file__).resolve().parent))
from weapon_faces import check_faces

source,destination=map(Path,sys.argv[sys.argv.index('--')+1:])
source=source.resolve();destination=destination.resolve()
destination.mkdir(parents=True,exist_ok=True)
for batch,file in enumerate(['StudioFour','BearAndHoney']):
 bpy.ops.wm.open_mainfile(filepath=str(source/(file+'.blend')))
 scene=bpy.context.scene
 for ob in scene.objects:
    if ob.type=='CURVE':
        ob.data.bevel_resolution=0
        ob.data.resolution_u=3
    if ob.type=='MESH':
        for m in ob.modifiers:
            if m.type=='BEVEL':m.segments=1
            if m.type=='SUBSURF':m.levels=0
            if m.type=='REMESH':m.voxel_size=.042
        if len(ob.data.polygons)>30 or ob.modifiers:
            mod=ob.modifiers.new('Game mesh','DECIMATE')
            mod.ratio=.055 if len(ob.data.polygons)>180 or any(m.type=='REMESH' for m in ob.modifiers) else .21
 bpy.context.view_layer.update()
 dg=bpy.context.evaluated_depsgraph_get()
 for i,(name,key,scale,grip) in enumerate([('Macaron Maul','MacaronMaul',.284,-1.63),('Glaze Chain','GlazeChain',.172,-1.21),('Geode Pop','GeodePop',.276,-1.86),('Fudge Twins','FudgeTwins',.196,-1.28),('Bear Knuckles','BearKnuckles',.161,-.44),('Honey Havoc','HoneyHavoc',.274,-1.84)]):
    if batch!=int(i>=4):continue
    root=next(o for o in scene.objects if o.type=='EMPTY' and name.lower() in o.name.lower() and ('Studio' in o.name or 'REFINED' in o.name))
    tree=list(root.children_recursive)
    pieces=defaultdict(lambda:({},[]))
    for obj in tree:
        if obj.type not in ('MESH','CURVE'):continue
        model=obj.evaluated_get(dg)
        matrix=root.matrix_world.inverted()@model.matrix_world
        center=matrix @ (sum((Vector(p) for p in model.bound_box),Vector())/8)
        x,y,z=center
        part=0;dx=0;dy=grip
        if i==1:
            dx=-1.36
            if y>.905 or (x>1 and abs(y-.737)<.01):
                j=round((math.pi-math.atan2((y-.97)/1.02,(x+.026)/1.34))/.31)
                if y<.9:j=11
                j=min(11,max(j,0))
                part=j+1
                matrix=Matrix.Translation((0,2.18+j*.382,0))@Matrix.Rotation(j*.31,4,'Z')@Matrix.Translation(-center)@matrix
                dx=dy=0
            elif x>-.31:
                part=13;dx=1.25;dy=-8.16
        if i==3:
            part=int(x>0);dx=.84 if part else -.84;dy+=-.42 if part else .42
        if i==4:
            part=int(x>0);dx=1.04 if part else -1.04;dy+=-.49 if part else .49
        if i==5 and obj.parent!=root:part=1
        mesh=model.to_mesh();mesh.calc_loop_triangles()
        norm=matrix.to_3x3().inverted_safe().transposed()
        vertices,indices=pieces[part,0]
        mats=[]
        for a in mesh.materials:
            sh=a.node_tree.nodes.get('Principled BSDF') if a else None
            mats.append((*a.diffuse_color[:3],1,sh.inputs['Metallic'].default_value,1-sh.inputs['Roughness'].default_value,0,0) if sh else (.4,.4,.4,1,0,.5,0,0))
        normals=mesh.corner_normals
        for tri in mesh.loop_triangles:
            for loop in tri.loops:
                p=matrix@mesh.vertices[mesh.loops[loop].vertex_index].co
                n=(norm@normals[loop].vector).normalized()
                data=struct.pack('<14f',(p.x-dx)*scale,p.z*scale,(p.y-dy)*scale,n.x,n.z,n.y,*mats[tri.material_index])
                indices.append(vertices.setdefault(data,len(vertices)))
        model.to_mesh_clear()
    resource=key
    with (destination / (resource+".bytes")).open("wb") as out:
        out.write(struct.pack("<4sI", b"WART", len(pieces)))
        for (part,glass),(vertices,indices) in sorted(pieces.items()):
            assert 0 < len(vertices) <= 100000 and 0 < len(indices) <= 600000,(name,part,len(vertices),len(indices))
            out.write(struct.pack("<BBII",part,glass,len(vertices),len(indices)))
            out.writelines(vertices)
            out.write(struct.pack(f"<{len(indices)}I", *indices))
    check_faces(destination / (resource+".bytes"), repair=True)
    print("EXPORTED",name,[(p,len(v),len(i)) for p,(v,i) in pieces.items()],flush=True)
    for o in scene.objects:
        if o.type in ('MESH','CURVE','FONT'):o.hide_render=o not in tree
    scene.camera.location.x=root.location.x;scene.camera.location.y=root.location.y-.13
    scene.camera.data.ortho_scale=8.4
    scene.render.engine='BLENDER_WORKBENCH'
    scene.display.shading.color_type='MATERIAL';scene.display.shading.light='STUDIO'
    scene.render.film_transparent=True
    scene.render.resolution_x=512;scene.render.resolution_y=320
    scene.render.image_settings.color_mode='RGBA'
    scene.render.filepath=str(destination/(resource+'.png'))
    bpy.ops.render.render(write_still=True)
