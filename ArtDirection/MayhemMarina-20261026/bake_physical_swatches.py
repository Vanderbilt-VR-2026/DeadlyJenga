"""Bake Marina's Blender finish nodes on a small orthographic swatch for URP.

Pass a temporary swatch folder after --. Does not save or modify the source blend.
"""
from pathlib import Path
import sys
import bpy

out=Path(sys.argv[sys.argv.index('--')+1])
out.mkdir(exist_ok=True)
scene=bpy.data.scenes.new('Material swatches')
bpy.context.window.scene=scene
bpy.ops.mesh.primitive_plane_add(size=1)
plane=bpy.context.object
plane.data.materials.append(None)
bpy.ops.object.camera_add(location=(0,0,2),rotation=(0,0,0))
camera=bpy.context.object
camera.data.type='ORTHO'
camera.data.ortho_scale=.97
scene.camera=camera
scene.render.engine='CYCLES'
scene.cycles.samples=2
scene.cycles.use_denoising=False
scene.render.resolution_x=scene.render.resolution_y=256
scene.render.resolution_percentage=100
scene.render.image_settings.color_mode='RGB'
scene.render.image_settings.file_format='PNG'
surfaces=[(name, name+' • dry carved pigment','Base Color') for name in
          ('Shell','Lagoon','Jade','Ochre','Vermilion','Charcoal')]
surfaces += [(key,'Marina '+name+' • coastal finish','Roughness') for key,name in
             [('MetalWear','Metal'),('EnamelWear','Coral')]]
for key,name,channel in surfaces:
    src=bpy.data.materials[name]
    mat=src.copy()
    tree=mat.node_tree
    socket=tree.nodes.get('Principled BSDF').inputs[channel]
    emission=tree.nodes.new('ShaderNodeEmission')
    tree.links.new(socket.links[0].from_socket, emission.inputs['Color'])
    tree.links.new(emission.outputs[0],next(n for n in tree.nodes if n.type=='OUTPUT_MATERIAL').inputs['Surface'])
    plane.data.materials[0]=mat
    scene.view_settings.view_transform='Standard' if channel=='Base Color' else 'Raw'
    scene.render.filepath=str(out/(key+'.png'))
    bpy.ops.render.render(write_still=True)

