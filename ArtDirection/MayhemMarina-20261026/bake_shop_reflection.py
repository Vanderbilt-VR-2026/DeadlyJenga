"""Run in Blender on Canopy.blend with -- <Studio resources folder>."""
import sys
from pathlib import Path

import bpy
from mathutils import Vector


scene = bpy.context.scene
shop = bpy.data.objects["Seaside Souvenirs"].matrix_world
camera = bpy.data.objects.new("Shop reflection capture", bpy.data.cameras.new("Interior panorama"))
scene.collection.objects.link(camera)
scene.camera = camera
camera.location = shop @ Vector((0, -1.25, 1.65))
# Centre longitude is Unity +X, with Blender Z up and +Y to camera right.
camera.rotation_euler = Vector((-1, 0, 0)).to_track_quat("-Z", "Y").to_euler()
camera.data.type = "PANO"
camera.data.panorama_type = "EQUIRECTANGULAR"
scene.render.engine = "CYCLES"
scene.cycles.samples = 32
scene.cycles.use_denoising = True
scene.render.use_sequencer = False
scene.render.use_compositing = False
scene.render.use_border = False
scene.render.film_transparent = False
scene.render.resolution_x, scene.render.resolution_y = 1024, 512
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = "OPEN_EXR"
scene.render.image_settings.color_mode = "RGB"
scene.render.image_settings.color_depth = "16"
scene.render.filepath = str(Path(sys.argv[-1]) / "StudioReflection.exr")
bpy.ops.render.render(write_still=True)
