"""Create an editable material-only review from the linked r01 Shrine City file."""
import bpy as b
import hashlib
import json
from pathlib import Path
import sys
import shutil

root = Path(__file__).resolve().parents[2]
textures = root / 'Assets/_DeadlyJenga/Presentation/Resources/ShrineCity'
out = Path(sys.argv[-1])
out.mkdir(exist_ok=True)
source = Path(b.data.filepath)

def inventory():
    scene = b.context.scene
    rows = sorted((o.name, o.type, tuple(round(v,6) for row in o.matrix_world for v in row),
                   len(o.data.vertices) if o.type == 'MESH' else 0,
                   len(o.data.polygons) if o.type == 'MESH' else 0)
                  for o in scene.objects)
    return hashlib.sha256(repr(rows).encode()).hexdigest(), len(rows)

def load_images():
    images = {}
    for name in ('Ceramic','Timber','Mineral','Shoji','Fuji Night'):
        im = b.data.images.load(str(textures/(name+'.png')), check_existing=True)
        im.colorspace_settings.name = 'sRGB' if name == 'Fuji Night' else 'Non-Color'
        im.pack()
        images[name] = im
    return images

def finish(m, family):
    m.use_nodes = True
    nodes, links = m.node_tree.nodes, m.node_tree.links
    shader = next((node for node in nodes if node.type == 'BSDF_PRINCIPLED'), None)
    emission = next((node for node in nodes if node.type == 'EMISSION'), None)
    if shader is None and (family != 'Shoji' or emission is None):
        return False
    target = shader.inputs['Base Color'] if shader else emission.inputs['Color']
    color = tuple(target.default_value)
    coord=nodes.new('ShaderNodeTexCoord')
    mapping=nodes.new('ShaderNodeVectorMath')
    mapping.operation='MULTIPLY'
    mapping.inputs[1].default_value=(.355,.355,.29) if family=='Ceramic' else (.49,.49,.39) if family=='Timber' else (.60,.60,.60)
    links.new(coord.outputs['Object'],mapping.inputs[0])
    tex=nodes.new('ShaderNodeTexImage')
    tex.name=family+' authored packed surface'
    tex.image=images[family]
    tex.projection='BOX'
    tex.projection_blend=.15
    links.new(mapping.outputs[0],tex.inputs['Vector'])
    sep=nodes.new('ShaderNodeSeparateColor')
    links.new(tex.outputs['Color'],sep.inputs[0])
    ramp=nodes.new('ShaderNodeValToRGB')
    ramp.color_ramp.elements[0].color=(*(c*.40 for c in color[:3]),1)
    ramp.color_ramp.elements[1].color=(*(c*1.18 for c in color[:3]),1)
    links.new(sep.outputs[0],ramp.inputs[0])
    links.new(ramp.outputs[0],target)
    if family == 'Shoji':
        paper = nodes.new('ShaderNodeValToRGB')
        paper.color_ramp.elements[0].color = (.34,.109,.027,1)
        paper.color_ramp.elements[1].color = (1,.59,.24,1)
        links.new(sep.outputs[0],paper.inputs[0])
        links.new(paper.outputs[0],emission.inputs['Color'] if emission else shader.inputs['Emission Color'])
        return True
    bump=nodes.new('ShaderNodeBump')
    bump.inputs['Strength'].default_value=.43
    bump.inputs['Distance'].default_value=.039 if family=='Ceramic' else .010
    links.new(sep.outputs[1],bump.inputs['Height'])
    links.new(bump.outputs[0],shader.inputs['Normal'])
    links.new(sep.outputs[2],shader.inputs['Roughness'])
    return True

def dress_materials():
    for m in list(b.data.materials):
        if not m.node_tree or m.library:
            continue
        name=m.name.lower()
        family = ('Shoji' if 'shoji' in name else 'Ceramic' if any(x in name for x in ('ceramic','roof','slate','indigo')) else
                  'Timber' if any(x in name for x in ('cedar','hinoki','vermili','lacquer','wood','bamboo','deck')) else
                  'Mineral' if any(x in name for x in ('basalt','stone','plaster','mud','clay','moss','paper','lantern')) else None)
        if family and finish(m,family):
            covered.append((m.name,family))

# Work on copied libraries. Localizing the whole linked town is disproportionately
# expensive and would sever source links in the review.
root_snapshot = inventory()
shutil.copytree(source.parent/'Buildings',out/'Buildings',dirs_exist_ok=True)
main_copy = out/'Shrine City - Moonlit Finish.blend'
shutil.copy2(source,main_copy)
covered = []
b.context.preferences.filepaths.save_version=0
for path in sorted((out/'Buildings').rglob('*.blend')):
    b.ops.wm.open_mainfile(filepath=str(path))
    before=inventory()
    images=load_images()
    dress_materials()
    assert before==inventory(), path.name
    b.ops.wm.save_as_mainfile(filepath=str(path))
    print("Reviewed library",path.name,flush=True)
b.ops.wm.open_mainfile(filepath=str(main_copy))
scene=b.context.scene
before=inventory()
assert root_snapshot==before
images=load_images()
dress_materials()

# Keep authored water geometry and set only its shading.
for m in b.data.materials:
    if 'blue-green water' not in m.name.lower() or m.library: continue
    nt=m.node_tree
    p=next(n for n in nt.nodes if n.type=='BSDF_PRINCIPLED')
    p.inputs['Base Color'].default_value=(.023,.071,.086,1)
    p.inputs['Roughness'].default_value=.19
    p.inputs['Metallic'].default_value=.20
    for n in nt.nodes:
        if n.type=='BUMP': n.inputs['Strength'].default_value=.31; n.inputs['Distance'].default_value=.045

# Match the cool sky and lantern balance while keeping the existing scenic meshes.
world = scene.world
world.use_nodes = True
nodes, links = world.node_tree.nodes, world.node_tree.links
background = next(node for node in nodes if node.type == 'BACKGROUND')
output = next(node for node in nodes if node.type == 'OUTPUT_WORLD')
panorama = nodes.new('ShaderNodeTexEnvironment')
panorama.image = images['Fuji Night']
panorama.projection = 'EQUIRECTANGULAR'
links.new(panorama.outputs['Color'], background.inputs['Color'])
background.inputs['Strength'].default_value = .95

# Diffuse bounce needs more light than the camera-visible night palette.
fill = nodes.new('ShaderNodeBackground')
fill.inputs['Color'].default_value = (.27,.37,.57,1)
fill.inputs['Strength'].default_value = .54
path = nodes.new('ShaderNodeLightPath')
mix = nodes.new('ShaderNodeMixShader')
links.new(path.outputs['Is Diffuse Ray'], mix.inputs[0])
links.new(background.outputs[0], mix.inputs[1])
links.new(fill.outputs[0], mix.inputs[2])
links.new(mix.outputs[0], output.inputs['Surface'])
for light in b.data.lights:
    if light.type == 'SUN':
        light.color = (.63,.76,1)
        light.energy = 1.65
        light.angle = .17
    elif light.type == 'AREA':
        light.color = (1,.67,.40)
        light.energy *= 1.45

for material in b.data.materials:
    if material.library or not material.node_tree:
        continue
    name = material.name.lower()
    if name not in ('far fuji blue', 'moonlit snow'):
        continue
    shader = next((node for node in material.node_tree.nodes if node.type == 'BSDF_PRINCIPLED'), None)
    if shader:
        shader.inputs['Base Color'].default_value = (
            (.095,.142,.22,1) if name == 'moonlit snow' else (.035,.069,.133,1)
        )

assert inventory()==before
b.context.preferences.filepaths.save_version=0
scene['Shrine City review']='Identical scene inventory, material and lighting properties only. Verified hash '+before[0]
scene.render.resolution_x=3840
scene.render.resolution_y=2160
scene.render.resolution_percentage=100
scene.render.engine='CYCLES'
scene.cycles.samples=8
scene.cycles.use_denoising=True
scene.cycles.max_bounces=5
scene.cycles.diffuse_bounces=2
scene.cycles.glossy_bounces=2
scene.render.filepath = '//Overview.png'
b.ops.wm.save_as_mainfile(filepath=str(main_copy))
(out/'inventory.json').write_text(json.dumps({
    'inventory_sha256': before[0], 'objects': before[1], 'materials': covered
}, indent=2), encoding='utf-8')
