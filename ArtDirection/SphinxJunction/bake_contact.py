"""Bake member-local ambient occlusion for the Egyptian Cowboy visual meshes.

Run with Blender in background factory-startup mode from the repository root.
Only visible triangles from the structure export participate in the bake.
"""
import io
import math
import struct
import sys
import zlib
from pathlib import Path

from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

root = Path(__file__).resolve().parents[2] / "Assets/_DeadlyJenga"
source = root / "World/Maps/Resources/ModeMaps/SphinxJunctionStructure.bytes"
target = root / "Presentation/Visuals/Resources/SphinxJunctionContact.bytes"
reader = io.BytesIO(source.read_bytes())


def unpack(fmt):
    return struct.unpack(fmt, reader.read(struct.calcsize(fmt)))


def read_member():
    name = reader.read(unpack("<H")[0])
    vertices, faces, lamps = [], [], []
    for _ in range(unpack("<H")[0]):
        kind, n, t = unpack("<BHH")
        points = list(struct.iter_unpack("<fff", reader.read(n * 12)))
        triangles = reader.read(t * 9)
        if kind >= 2:
            continue
        start = len(vertices)
        vertices.extend(points)
        glass = set()
        for a, b, c, r, g, blue in struct.iter_unpack("<HHHBBB", triangles):
            faces.append((a + start, b + start, c + start))
            if (r, g, blue) in ((255, 205, 102), (255, 191, 89), (255, 194, 122)):
                glass.update((a, b, c))
        if glass:
            lamps.append(sum((Vector(points[j]) for j in glass), Vector()) / len(glass))
    return name, vertices, faces, lamps


def bake(vertices, faces, lamps):
    tree = BVHTree.FromPolygons(vertices, faces, all_triangles=True)
    points = [Vector(p) for p in vertices]
    lights = KDTree(len(lamps)) if lamps else None
    if lights:
        for i, lamp in enumerate(lamps):
            lights.insert(lamp, i)
        lights.balance()
    result = bytearray()
    cache = {}
    for face in faces:
        a, b, c = (points[index] for index in face)
        normal = (b - a).cross(c - a).normalized()
        center = (a + b + c) / 3
        tangent = normal.orthogonal().normalized()
        bitangent = normal.cross(tangent)
        rays = [tangent * x + bitangent * y + normal * z for x, y, z in hemisphere]
        for index in face:
            p = points[index].lerp(center, .025)
            key = (index, tuple(round(k, 2) for k in normal))
            if key not in cache:
                sides = []
                for sign in (1, -1):
                    origin = p + normal * (.024 * sign)
                    shade = 0
                    for ray in rays:
                        distance = tree.ray_cast(origin, ray * sign, 2.6)[3]
                        if distance is not None:
                            shade += (1 - distance / 2.6) ** 1.45
                    sides.append(shade / len(rays))
                spill = 0
                for lamp, _, distance in lights.find_range(p, 4.8) if lights else ():
                    ray = (lamp - p).normalized()
                    hit = tree.ray_cast(p + ray * .045, ray, max(.001, distance - .38))[3]
                    if hit is None:
                        spill += (.18 + .82 * abs(normal.dot(ray))) * (1 - distance / 4.8) ** 2 / (.65 + distance ** 2)
                cache[key] = (round(255 * min(sides)), round(255 * min(1, spill)))
            result.extend(cache[key])
    return result


hemisphere = []
for i in range(12):
    radius = math.sqrt((i + .5) / 12)
    angle = i * math.pi * (3 - math.sqrt(5))
    hemisphere.append((radius * math.cos(angle), radius * math.sin(angle), math.sqrt(1 - radius ** 2)))

magic, count = unpack("<IH")
assert magic == 0x4a53424c
only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
records = {}
if only:
    existing = io.BytesIO(zlib.decompress(target.read_bytes(), -15))
    for _ in range(struct.unpack("<I", existing.read(4))[0]):
        name = existing.read(struct.unpack("<H", existing.read(2))[0])
        vertices = struct.unpack("<I", existing.read(4))[0]
        records[name] = existing.read(2 * vertices)
    assert not existing.read(1)
for _ in range(count):
    name, vertices, faces, lamps = read_member()
    if only and name.decode() not in only:
        continue
    records.pop(name, None)
    if len(faces) < 12 or name.startswith(b"@"):
        continue
    values = bake(vertices, faces, lamps)
    if max(values) > 7:
        records[name] = values
assert not reader.read(1)
data = struct.pack("<I", len(records)) + b"".join(
    struct.pack("<H", len(name)) + name + struct.pack("<I", len(values) // 2) + values
    for name, values in sorted(records.items()))
# Store the raw DEFLATE stream read by System.IO.Compression.DeflateStream.
target.write_bytes(zlib.compress(data, 9)[2:-4])
print(f"Baked {len(records)} members, {len(data)} bytes before compression")
