"""Run inside the physical Marina Blender scene. Arguments after -- are the resource and .blend output paths."""
import bpy, bmesh, math, gzip, struct, json, sys
from pathlib import Path
from mathutils import Vector

resource, destination = map(Path, sys.argv[sys.argv.index('--')+1:])
scene=bpy.context.scene
collection=bpy.data.collections.new('Marina terminal cabinet finishes')
scene.collection.children.link(collection)
finishes={}
def finish(name,hexcolor,metal,rough,texture=''):
    rgb=tuple(((int(hexcolor[i:i+2],16)/255+.055)/1.055)**2.4 for i in (0,2,4))
    mat=bpy.data.materials.new(name);mat.use_nodes=True
    bs=mat.node_tree.nodes.get('Principled BSDF')
    bs.inputs['Base Color'].default_value=(*rgb,1);bs.inputs['Metallic'].default_value=metal
    bs.inputs['Roughness'].default_value=rough
    if texture:
        tex=mat.node_tree.nodes.new('ShaderNodeTexImage')
        tex.image=bpy.data.images.load(str(resource/'Studio'/(texture+'.png')))
        tex.image.pack();mat.node_tree.links.new(tex.outputs['Color'],bs.inputs['Base Color'])
    finishes[name]=dict(name=name,color=rgb,metal=metal,rough=rough,alpha=1,texture=texture)
    return mat
brass=finish('Champagne brass','c99756',.76,.32)
steel=finish('Satin nickel','adbbc2',.79,.29)
dark=finish('Marine graphite','252f37',.39,.43)
cream=finish('Warm porcelain','f9e6be',.12,.28)
mint=finish('Lagoon enamel','257971',.27,.25)
plum=finish('Mulberry enamel','674266',.27,.25)
wood=finish('Varnished timber','895430',.06,.34,'Finish_SS_Honey_wood')
def link(name,data,mat):
    o=bpy.data.objects.new(name,data);collection.objects.link(o);data.materials.append(mat);return o
def slab(name,x,y,z,width,depth,height,mat,r=.012):
    bm=bmesh.new();bmesh.ops.create_cube(bm,size=1)
    for v in bm.verts:v.co.x*=width;v.co.y*=depth;v.co.z*=height
    bmesh.ops.bevel(bm,geom=list(bm.edges),offset=min(r,width*.30,depth*.30,height*.30),segments=2,affect='EDGES')
    me=bpy.data.meshes.new(name);bm.to_mesh(me);bm.free()
    o=link(name,me,mat);o.location=(x,y,z);return o
def rail(name,points,r,mat):
    cu=bpy.data.curves.new(name,'CURVE');cu.dimensions='3D';cu.bevel_depth=r;cu.bevel_resolution=1
    sp=cu.splines.new('POLY');sp.points.add(len(points)-1)
    for p,xyz in zip(sp.points,points):p.co=(*xyz,1)
    return link(name,cu,mat)
def medallion(x,y,z,size):
    ring=[(x+size*math.cos(i*math.tau/32),y,z+size*math.sin(i*math.tau/32)) for i in range(33)]
    rail('Compass bezel',ring,.009,brass)
    for i in range(4):
        a=i*math.pi/2;cs=math.cos(a);sn=math.sin(a)
        rail('Compass rose',[(x-sn*.021,y,z+cs*.021),(x+cs*size*.86,y,z+sn*size*.86),(x+sn*.021,y,z-cs*.021)],.008,cream)
def letters(word,x,y,z,size,mat):
    cu=bpy.data.curves.new(word,'FONT');cu.body=word;cu.align_x='CENTER';cu.align_y='CENTER';cu.size=size;cu.space_character=1.18;cu.extrude=.0012;cu.resolution_u=3
    o=link(word,cu,mat);o.location=(x,y,z);o.rotation_euler.x=math.pi/2
for x,palette,word in [(-4.87,plum,'JOIN'),(4.87,mint,'HOST')]:
    slab('Marquee metal surround',x,10.49,4.32,1.72,.069,.245,brass,.04)
    slab('Enamel station cartouche',x,10.449,4.32,1.68,.035,.208,palette,.025)
    letters(word,x,10.425,4.317,.188,cream)
    for side in [-1,1]:
        for k in range(3):
            half=.27-.048*k
            rail('Marquee wing',[(x+side*(.72-half),10.424,4.32+.038*(k-1)),(x+side*.72,10.424,4.32+.038*(k-1))],.006,brass)
        # Narrow side pilasters frame the live glass.
        slab('Pilaster timber',x+side*.958,10.551,3.32,.136,.057,1.70,wood)
        for k in [-1,1]:
            slab('Pilaster bright edge',x+side*.958+k*.059,10.518,3.32,.013,.016,1.65,brass)
        for k in range(3):
            slab('Stepped capital',x+side*.958,10.523,4.095+k*.026,.15+.02*k,.052,.019,steel)
        slab('Quarter panel timber',x+side*1.099,11.03,3.27,.045,.64,1.84,wood,.02)
        for k in range(5):
            yy=10.78+.115*k
            rail('Side fluting',[(x+side*1.127,yy,2.54),(x+side*1.127,yy,3.85),(x+side*1.127,yy+.057,4.03)],.011,brass)
    slab('Apron escutcheon',x,10.414,2.265,1.81,.046,.145,brass)
    slab('Apron graphite',x,10.386,2.265,1.77,.025,.116,dark)
    for side in [-1,1]:
        for i in range(8):
            xx=x+side*(.23+i*.074)
            slab('Grille louvre',xx,10.366,2.264,.039,.022,.078,steel,.009).rotation_euler.y=side*.30
    medallion(x,10.365,2.265,.048)
    for z in [1.965,2.044]:
        slab('Plinth stainless band',x,10.606,z,2.02,.045,.018,steel)
# Surround outside the projection canvas, retaining the functional screen rectangle.
for side in [-1,1]:
    x=side*3.645
    slab('Screen frame stile',x,10.925,3.85,.165,.111,3.37,wood,.025)
    for k in [-1,1]:slab('Screen stile bead',x+k*.065,10.86,3.85,.019,.024,3.29,brass)
    for z in [2.27,5.43]:
        slab('Cast corner shoe',x,10.855,z,.201,.070,.226,brass,.025)
        for k in [-1,1]:slab('Corner fastener',x+k*.057,10.814,z,.022,.016,.022,steel,.006)
    for z in [2.19,5.53]:
        slab('Screen perimeter brightwork',side*1.86,10.91,z,3.53,.055,.034,brass)
    slab('Builder plate',side*1.84,10.875,5.55,1.80,.081,.164,dark,.02)
    letters('MAYHEM' if side<0 else 'MARINA',side*1.84,10.829,5.55,.126,cream)
# Export evaluated geometry in the existing Studio batch format. Convert source
# winding with the same basis as the physical lobby importer (swap Y and Z).
bpy.context.view_layer.update();dg=bpy.context.evaluated_depsgraph_get()
groups={}
for o in collection.objects:
    ev=o.evaluated_get(dg);me=ev.to_mesh();me.calc_loop_triangles()
    group=groups.setdefault(o.data.materials[0].name,({},[],[]));lookup,vs,ix=group
    for tri in me.loop_triangles:
        for li in reversed(tri.loops):
            p=ev.matrix_world@me.vertices[me.loops[li].vertex_index].co
            n=(ev.matrix_world.to_3x3()@me.corner_normals[li].vector).normalized()
            # Project joinery UVs vertically on both front and side faces.
            uv=((p.x if abs(n.y)>abs(n.x) else p.y)*1.25,p.z*.62)
            v=tuple(round(t,6) for t in (p.x,p.z,p.y,n.x,n.z,n.y,*uv))
            if v not in lookup:lookup[v]=len(vs);vs.append(v)
            ix.append(lookup[v])
    ev.to_mesh_clear()
    if o.data.materials[0]==wood:
        tex=next(n for n in wood.node_tree.nodes if n.type=='TEX_IMAGE')
        uv=o.data.uv_layers.new(name='Joinery')
        for poly in o.data.polygons:
            for li in poly.loop_indices:
                p=o.matrix_world@o.data.vertices[o.data.loops[li].vertex_index].co
                uv.data[li].uv=((p.x if abs(poly.normal.y)>abs(poly.normal.x) else p.y)*1.25,p.z*.62)
with gzip.GzipFile(str(resource/'TerminalCabinets.bytes'),'wb',mtime=0) as f:
    for _,vs,indices in groups.values():
        f.write(struct.pack('<ii',len(vs),len(indices)))
        for v in vs:f.write(struct.pack('<8f',*v))
        f.write(struct.pack('<%di'%len(indices),*indices))
(resource/'TerminalFinishes.json').write_text(json.dumps(dict(materials=[finishes[k] for k in groups]),indent=2)+'\n')
for name,eye,target,lens in [('15 Cinema terminals',(1.45,.9,3.45),(0,11,3.47),28),('16 Join cabinet',(-7.32,6.22,3.49),(-4.87,10.90,3.26),32)]:
    ca=bpy.data.cameras.new(name);o=bpy.data.objects.new(name,ca);scene.collection.objects.link(o);o.location=eye;o.rotation_euler=(Vector(target)-o.location).to_track_quat('-Z','Y').to_euler();ca.lens=lens
scene.camera=bpy.data.objects['15 Cinema terminals']
bpy.context.preferences.filepaths.save_version=0;bpy.ops.wm.save_as_mainfile(filepath=str(destination),compress=True)
print('CABINET',len(groups),'batches',sum(len(g[2])//3 for g in groups.values()),'triangles')
