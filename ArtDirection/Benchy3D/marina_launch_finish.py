"""Build and export a close-range Marina boat finish from the matching Benchy master.

blender -b -t 4 benchy_pass.blend --python marina_launch_finish.py -- OUTPUT
The master is opened read-only. OUTPUT receives the editable Blender file, two
body atlases, the hardware meshes, and matched studio renders.
"""
import math
from pathlib import Path
import struct
import sys
import zlib

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

output = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
output.mkdir(parents=True, exist_ok=True)
scene = bpy.context.scene
master = Path(bpy.data.filepath)
body = [bpy.data.objects[name] for name in ("BenchyWhite", "BenchyRed")]
SIZE = 2048


def png_rgb(path, pixels):
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))
    rows = b"".join(b"\x00" + row.tobytes() for row in pixels[::-1])
    path.write_bytes(
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", struct.pack(">IIBBBBB", SIZE, SIZE, 8, 2, 0, 0, 0))
        + chunk(b"sRGB", b"\x00")
        + chunk(b"IDAT", zlib.compress(rows, 6))
        + chunk(b"IEND", b"")
    )


def mix(a, b, ratio):
    return np.asarray(a) + (np.asarray(b) - np.asarray(a)) * np.asarray(ratio)[..., None]


def smooth(edge, span, x):
    u = np.clip((x - edge) / span, 0, 1)
    return u * u * (3 - 2 * u)


def painted_surface(position, upward, warm_hull):
    x, y, z = position.T
    age = np.sin(113 * x + 39 * y + 26 * z) * np.sin(67 * y - 37 * z)
    salt = np.sin(206 * y + 2.3 * np.sin(72 * x)) * np.sin(93 * z + 17 * x)
    if warm_hull:
        cream = mix([232, 223, 198], [212, 202, 181], smooth(.20, -.19, z))
        navy = mix([32, 50, 63], [49, 76, 81], smooth(.005, .083, z))
        result = mix(navy, cream, smooth(.071, .013, z))
        upper_edge = smooth(.078, .0015, z) * (1 - smooth(.087, .0015, z))
        result = mix(result, [70, 133, 125], upper_edge * .78)
    else:
        result = mix([127, 33, 38], [182, 52, 49], smooth(.09, .58, z))
        roof = smooth(.58, .04, z) * upward
        result = mix(result, [168, 55, 50], roof * .44)

    # Linear board runs on walkable top faces. Small color, end-grain and caulk details
    # describe the full-size deck without adding visible or physical steps.
    if upward > .62:
        lane = np.floor((x + .4) / .019)
        along = y + .041 * np.mod(lane, 3)
        strip = np.mod((x + .4) / .019, 1)
        ends = np.mod(along / .103, 1)
        alternating = np.sin(lane * 2.38 + np.floor(along / .103))
        grain = np.sin(x * 2871 + .72 * np.sin(y * 71)) * 2.7 + np.sin(990 * x + 24 * y) * 1.7
        teak = mix([143, 97, 62], [186, 136, 85], .5 + .23 * alternating)
        teak += grain[:, None]
        gaps = np.minimum(np.minimum(strip, 1 - strip), np.minimum(ends, 1 - ends))
        teak = mix([72, 56, 44], teak, smooth(.009, .051, gaps))
        interior = smooth(.202, -.019, np.abs(x))
        forecast = smooth(.104, .012, z) * smooth(.357, -.035, z)
        deck = interior * forecast * (1 - smooth(.438, .014, np.abs(y)))
        result = mix(result, teak, deck)
    result += (age * 2.9 + salt * 1.6)[:, None]
    return result


def paint_atlas(obj, filename):
    mesh = obj.data
    mesh.calc_loop_triangles()
    verts = np.array([tuple(v.co) for v in mesh.vertices], dtype=np.float32)
    tex = np.array([tuple(uv.uv) for uv in mesh.uv_layers.active.data], dtype=np.float32)
    image = np.zeros((SIZE, SIZE, 3), np.float32)
    coverage = np.zeros((SIZE, SIZE), dtype=bool)
    for tri in mesh.loop_triangles:
        p = verts[list(tri.vertices)]
        t = tex[list(tri.loops)] * (SIZE - 1)
        dx, dy = t[1] - t[0], t[2] - t[0]
        det = dx[0] * dy[1] - dx[1] * dy[0]
        if abs(det) < 1e-7:
            continue
        left, bottom = np.maximum(np.floor(t.min(axis=0)).astype(int), 0)
        right, top = np.minimum(np.ceil(t.max(axis=0)).astype(int) + 1, SIZE)
        y, x = np.mgrid[bottom:top, left:right]
        u = ((x - t[0, 0]) * dy[1] - (y - t[0, 1]) * dy[0]) / det
        v = (dx[0] * (y - t[0, 1]) - dx[1] * (x - t[0, 0])) / det
        keep = (u > -.002) & (v > -.002) & (u + v < 1.002)
        if not np.any(keep):
            continue
        points = p[0] + u[keep, None] * (p[1] - p[0]) + v[keep, None] * (p[2] - p[0])
        image[y[keep], x[keep]] = painted_surface(points, tri.normal.z, "White" in obj.name)
        coverage[y[keep], x[keep]] = True

    old_image = bpy.data.images.get(obj.name + "AO")
    if old_image and len(old_image.pixels) > 0:
        values = np.empty(old_image.size[0] * old_image.size[1] * 4, dtype=np.float32)
        old_image.pixels.foreach_get(values)
        ao = values.reshape(old_image.size[1], old_image.size[0], 4)[:, :, 0]
        ia = np.linspace(0, old_image.size[1] - 1, SIZE).astype(int)
        ja = np.linspace(0, old_image.size[0] - 1, SIZE).astype(int)
        image *= (.73 + .27 * ao[np.ix_(ia, ja)])[:, :, None]

    # Extend each island's edge to preserve color when Unity samples its mip chain.
    for _ in range(8):
        filled = coverage.copy()
        for target, source in [
            (np.s_[1:, :], np.s_[:-1, :]), (np.s_[:-1, :], np.s_[1:, :]),
            (np.s_[:, 1:], np.s_[:, :-1]), (np.s_[:, :-1], np.s_[:, 1:]),
        ]:
            add = ~filled[target] & coverage[source]
            image[target][add] = image[source][add]
            filled[target] |= add
        coverage = filled
    image[~coverage] = [176, 145, 109] if "White" in obj.name else [154, 63, 56]
    print("ATLAS", filename, "covered", round(float(coverage.mean()), 3), flush=True)
    png_rgb(output / filename, np.uint8(np.clip(image, 0, 255)))
    atlas = bpy.data.images.load(str(output / filename), check_existing=True)
    atlas.pack()
    return atlas


def material(name, color, roughness, metal=0, coat=0):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1)
    mat.use_nodes = True
    node = mat.node_tree.nodes.get("Principled BSDF")
    node.inputs["Base Color"].default_value = (*color, 1)
    node.inputs["Roughness"].default_value = roughness
    node.inputs["Metallic"].default_value = metal
    node.inputs["Coat Weight"].default_value = coat
    node.inputs["Coat Roughness"].default_value = .24
    return mat


def apply_material(obj, mat):
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    return obj


def aim(obj, point):
    obj.rotation_euler = (Vector(point) - obj.location).to_track_quat("-Z", "Y").to_euler()


def area(name, origin, watts, size, tint):
    lamp = bpy.data.lights.new(name, "AREA")
    lamp.energy, lamp.shape, lamp.size, lamp.color = watts, "DISK", size, tint
    obj = bpy.data.objects.new(name, lamp)
    scene.collection.objects.link(obj)
    obj.location = origin
    aim(obj, (0, 0, .25))


def render(name):
    scene.render.filepath = str(output / name)
    bpy.ops.render.render(write_still=True)


for obj in tuple(scene.objects):
    if obj not in body:
        bpy.data.objects.remove(obj, do_unlink=True)

scene.world = bpy.data.worlds.new("Marine studio")
scene.world.use_nodes = True
world = scene.world.node_tree.nodes.get("Background")
world.inputs[0].default_value = (.28, .42, .52, 1)
world.inputs[1].default_value = .52
area("Warm key", (-1.6, .6, 2.5), 180, 2.4, (1.0, .82, .65))
area("Water bounce", (1.2, 1.5, .6), 64, 1.5, (.59, .82, 1.0))
area("Clear sky rim", (.5, -1.6, 2.0), 130, 2.2, (.84, .94, 1.0))
bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0, -.003))
floor = apply_material(bpy.context.object, material("Matte display slate", (.046, .089, .111), .72))
floor.name = "Studio platform / excluded from export"
camdata = bpy.data.cameras.new("Matched dock-height camera")
camdata.lens = 54
cam = bpy.data.objects.new("Matched dock-height camera", camdata)
scene.collection.objects.link(cam)
scene.camera = cam
cam.location = (1.13, 1.62, .95)
aim(cam, (0, .006, .37))
scene.render.engine = "CYCLES"
scene.cycles.samples = 16
scene.cycles.use_denoising = True
scene.render.resolution_x = 1120
scene.render.resolution_y = 860
scene.render.resolution_percentage = 100
scene.view_settings.view_transform = "AgX"

baseline_materials = []
for obj, color in zip(body, [(.90, .89, .87), (.67, .017, .023)]):
    old = obj.data.materials[0]
    old = old.copy()
    node = old.node_tree.nodes.get("Principled BSDF")
    if node:
        node.inputs["Base Color"].default_value = (*color, 1)
        node.inputs["Roughness"].default_value = .20
        node.inputs["Coat Weight"].default_value = .65
    tex = old.node_tree.nodes.get("Image Texture")
    if tex and node:
        tint = old.node_tree.nodes.new("ShaderNodeMixRGB")
        tint.blend_type = "MULTIPLY"
        tint.inputs[0].default_value = 1
        tint.inputs[1].default_value = (*color, 1)
        old.node_tree.links.new(tex.outputs["Color"], tint.inputs[2])
        old.node_tree.links.new(tint.outputs["Color"], node.inputs["Base Color"])
    baseline_materials.append(old)

# Legacy rings sit roughly 24 cm in front of this hull at the walkable lobby scale.
# Replace only these disconnected parts, retaining every surrounding fitted surface.
original_trim = body[1].data.copy()
trim_mesh = body[1].data
bm = bmesh.new()
bm.from_mesh(trim_mesh)
bow_rings = []
visited = set()
for first in bm.faces:
    if first in visited:
        continue
    pending, component = [first], []
    visited.add(first)
    while pending:
        face = pending.pop()
        component.append(face)
        for edge in face.edges:
            for linked in edge.link_faces:
                if linked not in visited:
                    pending.append(linked)
                    visited.add(linked)
    center = sum((face.calc_center_median() for face in component), Vector()) / len(component)
    if len(component) == 384 and center.y > .40:
        bow_rings.extend(component)
if len(bow_rings) != 768:
    raise ValueError(f"Expected both exact inherited bow rings, found {len(bow_rings)} faces")
bmesh.ops.delete(bm, geom=bow_rings, context="FACES")
loose = [vert for vert in bm.verts if not vert.link_faces]
bmesh.ops.delete(bm, geom=loose, context="VERTS")
bm.to_mesh(trim_mesh)
bm.free()
trim_mesh.update()

for obj, filename in zip(body, ("MarinaBenchyHullFinish.png", "MarinaBenchyTrimFinish.png")):
    atlas = paint_atlas(obj, filename)
    mat = material(filename.removesuffix(".png"), (.72, .53, .35), .36, 0, .38)
    texnode = mat.node_tree.nodes.new("ShaderNodeTexImage")
    texnode.image = atlas
    mat.node_tree.links.new(texnode.outputs["Color"], mat.node_tree.nodes.get("Principled BSDF").inputs["Base Color"])
    apply_material(obj, mat)

brass = material("Brushed champagne bronze", (.47, .28, .082), .35, .76, .12)
rubber = material("Dark ink molded rope guards", (.025, .043, .054), .63, .08)
letter = material("Warm cream navigation lettering", (.86, .73, .47), .42, .17)
parts = {mat.name: [] for mat in (brass, rubber, letter)}


def collect(obj, mat):
    apply_material(obj, mat)
    parts[mat.name].append(obj)
    return obj


def block(name, position, size, mat, radius=.002):
    bpy.ops.mesh.primitive_cube_add(size=1, location=position)
    obj = bpy.context.object
    obj.name = name
    obj.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    bevel = obj.modifiers.new("Machined edges", "BEVEL")
    bevel.width, bevel.segments = radius, 2
    normal = obj.modifiers.new("Broad planar faces", "WEIGHTED_NORMAL")
    normal.keep_sharp = True
    return collect(obj, mat)


def cylinder(name, position, radius, depth, mat, direction=(0, 0, 1), count=18):
    orientation = Vector(direction).to_track_quat("Z", "Y").to_euler()
    bpy.ops.mesh.primitive_cylinder_add(vertices=count, radius=radius, depth=depth, location=position, rotation=orientation)
    obj = bpy.context.object
    obj.name = name
    for polygon in obj.data.polygons:
        polygon.use_smooth = len(polygon.vertices) == 4
    bevel = obj.modifiers.new("Rounded casing", "BEVEL")
    bevel.width, bevel.segments = min(radius * .18, .0017), 1
    obj.modifiers.new("Planar face normals", "WEIGHTED_NORMAL")
    return collect(obj, mat)


# Shallow transom badge, riveted at both ends. It lives against the original transom wall.
block("Transom maker badge", (0, -.490, .123), (.135, .008, .034), brass, .0025)
block("Recessed dark badge enamel", (0, -.495, .123), (.116, .004, .023), rubber, .002)
for x in (-.061, .061):
    cylinder("Transom badge fastener", (x, -.495, .123), .003, .002, letter, (0, -1, 0), 12)
mark = bpy.data.curves.new("Marina launch transom badge type", "FONT")
mark.body, mark.align_x, mark.align_y, mark.size, mark.extrude = "M A R I N A   0 1", "CENTER", "CENTER", .0102, .00018
mark.space_character = 1.03
mark.resolution_u = 4
mark_obj = bpy.data.objects.new("Marina launch lettering", mark)
scene.collection.objects.link(mark_obj)
mark_obj.location = (0, -.498, .123)
mark_obj.rotation_euler = (math.pi / 2, 0, 0)
collect(mark_obj, letter)

# Recessed navigation hardware stays against the cabin pillars and gunwale.
for side in (-1, 1):
    for y, z in ((-.365, .161), (-.237, .173)):
        x = side * (.174 + (y + .365) * .19)
        block("Bedded stern cleat", (x, y, z), (.025, .037, .004), rubber, .0015)
        for dy in (-.009, .009):
            cylinder("Cleat foot", (x, y + dy, z + .006), .0045, .010, brass, count=12)
        cylinder("Rounded cleat horn", (x, y, z + .011), .005, .035, brass, (0, 1, 0), 16)
    x = side * .147
    cylinder("Navigation cowl mount", (x, .115, .532), .017, .007, rubber, (side, 0, 0))
    cylinder("Navigation cowl rim", (x + side * .004, .115, .532), .016, .005, brass, (side, 0, 0))
    cylinder("Navigation pearl inlay", (x + side * .007, .115, .532), .010, .002, letter, (side, 0, 0))
    for delta in (-.016, .016):
        cylinder("Cabin cover fastener", (x + side * .003, .115, .532 + delta), .0024, .0024, letter, (side, 0, 0), 12)

# Shallow machined stern locker hardware. Entirely decorative on the existing locker box.
block("Locker lower hinge", (0, -.301, .188), (.056, .006, .010), brass)
for x in (-.018, .018):
    cylinder("Locker screw", (x, -.306, .187), .0023, .0018, rubber, (0, -1, 0), 12)

# Brass and dark exhaust rings follow the actual upright chimney axis just below its red cap.
for z, mat, radius in ((.761, brass, .067), (.773, rubber, .066), (.779, brass, .067)):
    cylinder("Stack finish collar", (0, -.069, z), radius, .007, mat, count=28)


# Project each annular seat onto the actual original white hull. The inner lip
# overhangs the existing hole slightly; the rear profile passes into the hull.
hull_mesh = body[0].data
hull = BVHTree.FromPolygons([v.co for v in hull_mesh.vertices], [p.vertices[:] for p in hull_mesh.polygons])
for center_values, axis in [
    ((-.105, .434, .342), (-.68, .72, -.13)),
    ((.102, .435, .343), (.66, .74, -.13)),
]:
    center = Vector(center_values)
    normal = Vector(axis).normalized()
    axis_u = normal.cross(Vector((0, 0, 1))).normalized()
    axis_v = normal.cross(axis_u).normalized()
    profile = ((.0465, -.002), (.0465, .0015), (.049, .004), (.0555, .0036), (.0588, .0008), (.0588, -.003))
    positions, faces = [], []
    divisions = 32
    for index in range(divisions):
        angle = math.tau * index / divisions
        radial = math.cos(angle) * axis_u + math.sin(angle) * axis_v
        probe = center + radial * .058 + normal * .059
        point, _, _, distance = hull.ray_cast(probe, -normal, .12)
        if point is None or not .055 < distance < .10:
            raise ValueError(f"Porthole seat missing from exact hull at sector {index}")
        axial_offset = (point - center).dot(normal)
        positions.extend(center + radial * r + normal * (axial_offset + lift) for r, lift in profile)
    count = len(profile)
    for index in range(divisions):
        for k in range(count):
            current = index * count
            next_row = ((index + 1) % divisions) * count
            next_k = (k + 1) % count
            faces.append((current + k, next_row + k, next_row + next_k, current + next_k))
    mesh = bpy.data.meshes.new("Hull-fitted porthole trim")
    mesh.from_pydata(positions, [], faces)
    mesh.update()
    ring_mesh = bmesh.new()
    ring_mesh.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(ring_mesh, faces=list(ring_mesh.faces))
    ring_mesh.to_mesh(mesh)
    ring_mesh.free()
    for polygon in mesh.polygons:
        polygon.use_smooth = True
    ring = bpy.data.objects.new("Projected bronze bow porthole", mesh)
    scene.collection.objects.link(ring)
    collect(ring, brass)

def export_group(objects, filename, use_atlas_uv=False):
    deps = bpy.context.evaluated_depsgraph_get()
    verts, faces, normals, uv = [], [], [], []
    for obj in objects:
        solved = obj.evaluated_get(deps)
        mesh = solved.to_mesh()
        try:
            mesh.calc_loop_triangles()
            matrix = obj.matrix_world
            normal_matrix = matrix.to_3x3().inverted().transposed()
            table = {}
            atlas_uv = mesh.uv_layers.active.data if use_atlas_uv else None
            for tri in mesh.loop_triangles:
                row = []
                for li in tri.loops:
                    vi = mesh.loops[li].vertex_index
                    normal = (normal_matrix @ mesh.corner_normals[li].vector).normalized()
                    uv_coord = atlas_uv[li].uv if atlas_uv is not None else None
                    uv_key = tuple(round(value, 5) for value in uv_coord) if uv_coord is not None else ()
                    key = (vi, *[round(d, 4) for d in normal], *uv_key)
                    if key not in table:
                        point = matrix @ mesh.vertices[vi].co
                        table[key] = len(verts)
                        verts.append((point.x, point.z, point.y))
                        normals.append((normal.x, normal.z, normal.y))
                        uv.append(tuple(uv_coord) if uv_coord is not None else (point.x + .5, point.y + .5))
                    row.append(table[key])
                faces.append((row[0], row[2], row[1]))
        finally:
            solved.to_mesh_clear()
    sums = [struct.pack("<ii", len(verts), len(faces))]
    for seq, fmt in ((verts, "<fff"), (faces, "<iii"), (normals, "<fff"), (uv, "<ff")):
        sums.extend(struct.pack(fmt, *item) for item in seq)
    (output / filename).write_bytes(b"".join(sums))
    print("FITTINGS", filename, len(verts), len(faces), flush=True)


for material_key, filename in [
    (brass.name, "MarinaBenchyBronze.bytes"),
    (rubber.name, "MarinaBenchyRubber.bytes"),
    (letter.name, "MarinaBenchyLettering.bytes"),
]:
    export_group(parts[material_key], filename)
export_group([body[1]], "MarinaBenchyTrimBody.bytes", use_atlas_uv=True)
bpy.ops.wm.save_as_mainfile(filepath=str(output / "Marina Benchy - Harbor Launch.blend"))
print("EXPORT_COMPLETE", flush=True)
render("ben-chy-after-blender.png")
cam.location = (1.26, -.99, .68)
aim(cam, (0, -.19, .23))
render("ben-chy-transom-blender.png")
body[1].data = original_trim
for obj, mat in zip(body, baseline_materials):
    apply_material(obj, mat)
for objects in parts.values():
    for obj in objects:
        obj.hide_render = True
cam.location = (1.13, 1.62, .95)
aim(cam, (0, .006, .37))
render("ben-chy-before-blender.png")
print("MODEL", master, output, flush=True)
