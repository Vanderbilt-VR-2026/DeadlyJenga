"""Export the active face action as normalized expression samples for Unity.
Blender -b draft.blend -P export_expression.py -- output.json
"""
import json
import math
import sys
from pathlib import Path

import bpy

CHANNELS = ("BlinkLeft", "BlinkRight", "BrowLift", "Smile")


def export(path):
    scene = bpy.context.scene
    face = scene.objects["Expression surface"]
    keys = face.data.shape_keys
    animation = keys.animation_data
    if not animation or not animation.action:
        raise ValueError("Select an active action on the face shape keys.")
    if animation.drivers or any(not track.mute for track in animation.nla_tracks):
        raise ValueError("Bake face drivers or NLA to one face action before export.")
    curves = []
    for layer in animation.action.layers:
        for strip in layer.strips:
            bag = strip.channelbag(animation.action_slot)
            if bag:
                curves.extend(bag.fcurves)
    allowed = {keys.key_blocks[name].path_from_id("value") for name in CHANNELS}
    if not curves or any(c.data_path not in allowed or c.array_index != 0 for c in curves):
        raise ValueError("The action must key only the four supported expression weights.")
    start, end = (int(v) for v in animation.action.frame_range)
    if start != animation.action.frame_range[0] or end != animation.action.frame_range[1]:
        raise ValueError("Use whole frames at the ends of the action.")
    fps = scene.render.fps / scene.render.fps_base
    if end <= start or end-start > 3600 or not 0 < fps <= 240:
        raise ValueError("Use 2 to 3601 sampled frames and a supported frame rate.")
    frame, subframe = scene.frame_current, scene.frame_subframe
    samples = []
    try:
        for index in range(start, end + 1):
            scene.frame_set(index)
            row = [keys.key_blocks[n].value for n in CHANNELS]
            if any(not math.isfinite(v) or not 0 <= v <= 1 for v in row):
                raise ValueError("Expression weights must fall between zero and one.")
            samples.append({"weights": row})
    finally:
        scene.frame_set(frame, subframe=subframe)
    data = {"version": 1, "fps": fps, "samples": samples}
    path.write_text(json.dumps(data, indent=2, allow_nan=False))
    return data


if __name__ == "__main__":
    export(Path(sys.argv[sys.argv.index("--")+1]))
