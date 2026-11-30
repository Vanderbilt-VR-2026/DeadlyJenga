"""Render the editable Paintover Match scene from the desktop close-up cameras.

Open the reference .blend in background mode and pass output directory and optional
shot names after --. The source scene is never saved.
"""

import sys
from pathlib import Path

import bpy
from mathutils import Vector


shots = {
    "C1-street": "00b | Main street at survivor eye",
    "C2-saloon": "03 | Interior, 1.28 m eye",
    "C3-sphinx-chamber": "Sphinx | inside the chest passage",
    "C4-pyramid-stair": "00c | Pyramid stair from plaza",
    "C5-pyramid-hall": None,
    "C6-depot": "04 | Rail arrival",
}

out, *selected = sys.argv[sys.argv.index("--") + 1:]
output = Path(out).resolve()
output.mkdir(parents=True, exist_ok=True)
scene = bpy.context.scene
scene.render.resolution_x = 3840
scene.render.resolution_y = 2160
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = "PNG"
scene.camera = None

for name in selected or shots:
    camera_name = shots[name]
    if camera_name:
        camera = scene.objects[camera_name]
    else:
        camera_data = bpy.data.cameras.new("Hall of the Sun Line reference")
        camera_data.lens = 22
        camera = bpy.data.objects.new(camera_data.name, camera_data)
        scene.collection.objects.link(camera)
        camera.location = (30.8, 17.7, 4.55)
        target = Vector((34.986, 11.868, 5.15))
        camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.sensor_fit = "HORIZONTAL"
    camera.data.sensor_width = 36
    scene.camera = camera
    scene.render.filepath = str(output / f"{name}.png")
    bpy.ops.render.render(write_still=True)
