"""Build the Marina gable signs, plaza paving, lounge and training court from the physical lobby export."""
import bpy, bmesh, math, gzip, struct, json, sys, random
from mathutils import Vector
from pathlib import Path
from math import sin, cos, pi, tau, sqrt

resource, destination = map(Path, sys.argv[sys.argv.index('--')+1:])
import runpy
runpy.run_path(str(Path(__file__).with_name('refresh_resort_planting.py')))
scene=bpy.context.scene
col=bpy.data.collections.new('Resort finishes - shop, showtime, lounge and freight court')
scene.collection.children.link(col)
finishes={}
def material(name, color, rough=.48, metal=0, texture='', normal='', glow=0):
    rgb=tuple(((int(color[i:i+2],16)/255+.055)/1.055)**2.4 for i in (0,2,4))
    m=bpy.data.materials.new(name); m.use_nodes=True
    bs=m.node_tree.nodes.get('Principled BSDF')
    bs.inputs['Base Color'].default_value=(*rgb,1)
    bs.inputs['Metallic'].default_value=metal; bs.inputs['Roughness'].default_value=rough
    if glow:
        bs.inputs['Emission Color'].default_value=(*rgb,1);bs.inputs['Emission Strength'].default_value=glow
    for source in [texture,normal]:
        if not source:continue
        node=m.node_tree.nodes.new('ShaderNodeTexImage')
        node.image=bpy.data.images.load(str(resource/'Studio'/(source+'.png')),check_existing=True);node.image.pack()
        if source==texture:m.node_tree.links.new(node.outputs['Color'],bs.inputs['Base Color'])
        else:
            node.image.colorspace_settings.name='Non-Color'
            bump=m.node_tree.nodes.new('ShaderNodeNormalMap');bump.inputs['Strength'].default_value=.45
            m.node_tree.links.new(node.outputs['Color'],bump.inputs['Color']);m.node_tree.links.new(bump.outputs['Normal'],bs.inputs['Normal'])
    finishes[name]=dict(name=name,color=rgb,rough=rough,metal=metal,texture=texture,normal=normal,alpha=1,glow=rgb,strength=glow)
    return m
trav=material('Shell limestone','f4ddbc',texture='Resort_shellstone')
basalt=material('Honed blue stone','49636a',texture='Resort_bluestone')
teak=material('Quarter-sawn teak','b9784e',texture='Resort_teak')
cloth=material('Lagoon woven canvas','439087',.84,texture='Resort_canvas')
brass=material('Brushed brass inlay','b58a4b',.35,.74)
ivory=material('Canvas welt','eacb99',.74)
dark=material('Deep petrol vitreous enamel','123c42',.28,.43)
cyan=material('Bent cyan neon glass','34efff',.23,.14,glow=2.4)
def obj(name,data,m):
    o=bpy.data.objects.new(name,data);col.objects.link(o);data.materials.append(m);return o
def block(name,loc,dim,m,r=.015,angle=0):
    bm=bmesh.new();bmesh.ops.create_cube(bm,size=1)
    for v in bm.verts:
        for i in range(3):v.co[i]*=dim[i]
    bmesh.ops.bevel(bm,geom=list(bm.edges),offset=min(r,min(dim)*.45),segments=3,affect='EDGES')
    me=bpy.data.meshes.new(name);bm.to_mesh(me);bm.free()
    o=obj(name,me,m);o.location=loc;o.rotation_euler.z=angle;return o
def tube(name,points,r,m,closed=False):
    cu=bpy.data.curves.new(name,'CURVE');cu.dimensions='3D';cu.bevel_depth=r;cu.bevel_resolution=1
    sp=cu.splines.new('POLY');sp.points.add(len(points)-1);sp.use_cyclic_u=closed
    for v,p in zip(sp.points,points):v.co=(*p,1)
    return obj(name,cu,m)
def neon_word(word,y,width):
    cu=bpy.data.curves.new(word,'FONT');cu.body=word;cu.align_x='CENTER';cu.align_y='CENTER';cu.space_character=1.15
    cu.resolution_u=6
    o=obj(word,cu,cyan);bpy.context.view_layer.objects.active=o;o.select_set(True)
    bpy.ops.object.convert(target='CURVE');o.select_set(False)
    cu=o.data;cu.dimensions='3D';cu.resolution_u=6;cu.bevel_depth=.016;cu.bevel_resolution=2
    o.rotation_euler=(pi/2,0,-pi/2);o.location=(7.545,y,6.57)
    bpy.context.view_layer.update()
    span=max(v[0] for v in o.bound_box)-min(v[0] for v in o.bound_box)
    o.scale=(width/span,.75,.75)
    for off in [-.32,.32]:
        block(word+' mounting channel',(7.635,y+width*off,6.56),(.095,.028,.43),dark)
neon_word('CANDY',6.95,2.40);neon_word('CLOTHES',1.20,2.62)
# Reveal the original seven-ray gable fan and edge its curved crest with brass and pearl bulbs.
for old in list(scene.objects):
    if old.name.startswith(('SB Life ring red','SB Life ring white')):old.hide_render=True;old.hide_viewport=True
def crest(t):
    radius=(1.6**2+.9**2)/1.8
    a=t*math.asin(1.6/radius)
    return (7.627,4.1+radius*sin(a),6.22+.9-radius+radius*cos(a))
tube('Sunrise gilt rim',[crest(i/32) for i in range(-32,33)],.022,brass)
for k in range(-7,8):
    x,y,z=crest(k/7)
    block('Pearl marquee stud',(x-.047,y,z),(.050,.058,.058),ivory,.023)
# Flush cut-stone courses have genuine narrow joints and per-piece grain origins.
rng=random.Random(64); groups={}
def tile(name,points,z,m,scale=.5):
    vs,faces,uvs=groups.setdefault((name,m.name),([],[],[]));base=len(vs)
    dx,dy=rng.random()*8,rng.random()*8
    for x,y in points:vs.append((x,y,z));uvs.append((x*scale+dx,y*scale+dy))
    faces.append(tuple(range(base,len(vs))))
def sector(name,cx,cy,r0,r1,a,b,z,m):
    steps=max(8,math.ceil(abs(b-a)*32))
    pts=[(cx+r1*cos(t),cy+r1*sin(t)) for t in [a+(b-a)*i/steps for i in range(steps+1)]]
    pts+=[(cx+r0*cos(t),cy+r0*sin(t)) for t in [b-(b-a)*i/steps for i in range(steps+1)]]
    tile(name,pts,z,m)
for k in range(12):
    r0=max(.015,k*.60+.009);r1=(k+1)*.60-.009;n=max(6,round(tau*r1/1.7))
    for j in range(n):
        a=tau*(j+(k%2)*.5)/n
        sector('Showtime radial paving',0,-3.6,r0,r1,a+.009/r1,a+tau/n-.009/r1,.715,basalt if k in [8,11] else trav)
for radius in [4.80,5.40,6.60]:
    sector('Showtime brass fillet',0,-3.6,radius-.009,radius+.009,0,tau/2,.717,brass)
    sector('Showtime brass fillet',0,-3.6,radius-.009,radius+.009,tau/2,tau,.717,brass)
for x,h in [(0,.6),(-1.15,.4),(1.15,.26)]:
    block('Winner rostrum fascia',(x,-3.307,.71+h*.5),(.94,.026,h*.67),dark)
    for s in [-1,1]:
        block('Rostrum brass edge',(x,-3.326,.71+h*(.5+s*.28)),(.91,.013,.014),brass)
        for j in range(3):
            xx=x+s*(.29+j*.049);tube('Fluted brass',[(xx,-3.325,.71+h*.35),(xx,-3.325,.71+h*.65)],.006,brass)
# Parallel teak strips clipped to a true circular lounge deck.
for k in range(38):
    y0=-5.05+k*.267+.006;y1=min(5.05,y0+.253)
    if y1<=y0:continue
    ends=[sqrt(max(0,5.06**2-y*y)) for y in [y0,y1]]
    for j in range(-4,4):
        a=j*2.05+(k%3)*.63;b=a+2.035
        def clip(v,e):return max(-e,min(e,v))
        pts=[(clip(a,ends[0]),y0),(clip(b,ends[0]),y0),(clip(b,ends[1]),y1),(clip(a,ends[1]),y1)]
        if max(p[0] for p in pts)-min(p[0] for p in pts)>.024:tile('Lounge bridge deck',[(x-10,y-8) for x,y in pts],1.337,teak,.36)
for j in range(36):
    sector('Lounge curb',-10,-8,5.07,5.31,j*tau/36+.001,(j+1)*tau/36-.001,1.343,trav)
for deg in [130,167.5,205]:
    a=math.radians(deg);angle=a-pi/2
    def seat(x,y,z):return (-10+(4+y)*cos(a)+x*sin(a),-8+(4+y)*sin(a)-x*cos(a),1.33+z)
    block('Upholstered seat',seat(0,-.04,.722),(1.11,.98,.089),cloth,.039,angle)
    block('Sewn backrest',seat(0,.343,1.08),(1.20,.085,.69),cloth,.037,angle)
    for x in [-.50,-.254,0,.254,.50]:
        tube('Backrest tuck',[seat(x,.299,z) for z in [.795,.83,1.26,1.36]],.008,ivory)
    tube('Seat front welt',[seat(x,-.534,.723) for x in [-.49,-.25,0,.25,.49]],.012,ivory)
    for side in [-1,1]:
        block('Teak arm cap',seat(side*.575,-.01,.824),(.187,1.19,.06),teak,.025,angle)
# Offset bond around the crate stacks, with a darker perimeter and brass threshold stripes.
for k in range(18):
    y=2.065+k*.658
    for j in range(-1,10):
        a=max(-19.43,-19.43+j*1.29+(k%2)*.645);b=min(-8.57,-19.43+(j+1)*1.29+(k%2)*.645)
        if b-a<.04:continue
        tile('Freight court setts',[(a+.009,y),(b-.009,y),(b-.009,y+.641),(a+.009,y+.641)],1.291,basalt if k in [0,17] or a<-19 or b>-9.15 else trav,.72)
# Fan the apron paving along the island edge, flush with the lower crescent.
for ring in range(13):
    for j in range(23):
        b0,b1=(ring+.008)/13,(ring+.992)/13
        a0,a1=[math.radians(-110+55*(j+v)/23) for v in [.008,.992]]
        def edge(a,b):return ((9+14.8*b)*sin(a),4+(11+9.8*b)*cos(a))
        tile('Slip-resistant quay apron',[edge(a0,b0),edge(a1,b0),edge(a1,b1),edge(a0,b1)],1.254,basalt if ring in [0,9,12] else trav,.66)
for y in [2.15,2.27,13.72]:
    block('Flush brass threshold',(-14,y,1.295),(10.58,.024,.004),brass,.001)
for (name,mat),(vs,fs,uvs) in groups.items():
    mesh=bpy.data.meshes.new(name);mesh.from_pydata(vs,[],fs);mesh.update()
    uv=mesh.uv_layers.new(name='Cut grain')
    for loop in mesh.loops:uv.data[loop.index].uv=uvs[loop.vertex_index]
    obj(name,mesh,bpy.data.materials[mat])
# Bake the same evaluated world geometry to the existing Unity Studio mesh format.
bpy.context.view_layer.update();dg=bpy.context.evaluated_depsgraph_get();batches={}
# Include the authored dock hardware and shoreline scatter. Tiny cockles use the
# outline of the source model and two ridged cross-sections in the game mesh.
exports=[(o,o.data.materials[0]) for o in col.objects]
shore=bpy.data.collections['07  Dock joinery and beach scatter']
bindings={'Pontoon decking':teak,'Cleat':brass,'Horn cleat':brass,'Flemished dock line':ivory,
          'Flush dock pin':brass,'Tide-worn cockle':ivory,'Receding tide':basalt}
for original in shore.objects:
    m=next((finish for prefix,finish in bindings.items() if original.name.startswith(prefix)),None)
    if m:exports.append((original,m))
for o,m in exports:
    ev=o.evaluated_get(dg);me=ev.to_mesh();me.calc_loop_triangles()
    ids,verts,ix=batches.setdefault(m.name,({},[],[]))
    normal_matrix=ev.matrix_world.to_3x3().inverted().transposed()
    uv=me.uv_layers.active
    if o.name.startswith('Tide-worn cockle'):
        # Reuse vertices from the shell master, including its actual curved profile.
        previous=None
        for row in (3,7):
            indices=[]
            for k in range(0,29,2):
                p=ev.matrix_world@me.vertices[1+(row-1)*29+k].co
                indices.append(len(verts))
                verts.append((p.x,p.z,p.y,0,1,0,0,0))
            if previous is None:
                p=ev.matrix_world@me.vertices[0].co;center=len(verts)
                verts.append((p.x,p.z,p.y,0,1,0,0,0))
                for a,b in zip(indices,indices[1:]):ix.extend((center,a,b))
            else:
                for i in range(len(indices)-1):
                    a,b=previous[i:i+2];c,d=indices[i:i+2];ix.extend((a,c,d,a,d,b))
            previous=indices
        ev.to_mesh_clear();continue
    for tri in me.loop_triangles:
        for li in reversed(tri.loops):
            p=ev.matrix_world@me.vertices[me.loops[li].vertex_index].co
            n=(normal_matrix@me.corner_normals[li].vector).normalized()
            tex=uv.data[li].uv if uv else ((p.x if abs(n.x)<.6 else p.y)*1.3,(p.y if abs(n.z)>.6 else p.z)*1.3)
            v=tuple(round(t,6) for t in (p.x,p.z,p.y,n.x,n.z,n.y,*tex))
            if v not in ids:ids[v]=len(verts);verts.append(v)
            ix.append(ids[v])
    ev.to_mesh_clear()
with gzip.GzipFile(str(resource/'ResortSurfaces.bytes'),'wb',mtime=0) as f:
    for _,vs,ix in batches.values():
        f.write(struct.pack('<ii',len(vs),len(ix)))
        for v in vs:f.write(struct.pack('<8f',*v))
        f.write(struct.pack('<%di'%len(ix),*ix))
(resource/'ResortFinishes.json').write_text(json.dumps(dict(materials=[finishes[k] for k in batches]),indent=2)+'\n')
for name,eye,target,lens in [('17 Gable',(1.7,4.1,5.92),(7.65,4.1,6.46),24),('18 Lounge',(-6.7,-11.5,3.7),(-12.0,-8.2,1.62),30),('19 Showtime',(4,-11.6,4.8),(0,-3.5,.84),32),('20 Freight court',(-6,0,6.2),(-15,8,1.6),27)]:
    data=bpy.data.cameras.new(name);cam=bpy.data.objects.new(name,data);scene.collection.objects.link(cam);cam.location=eye;cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler();data.lens=lens
scene.camera=bpy.data.objects['17 Gable']
bpy.context.preferences.filepaths.save_version=0;bpy.ops.wm.save_as_mainfile(filepath=str(destination),compress=True)
print('Resort batches',len(batches),'triangles',sum(len(x[2])//3 for x in batches.values()))
