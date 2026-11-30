"""Restore the imported paving art from its full authored top faces.

The low-poly visual export left tilted and back-facing tiles. Use the top triangles
already present in the original collider stream and retain the nearest visual
triangle's material. The collider and every other mesh record are copied verbatim.
"""
import argparse
from collections import defaultdict
import gzip
import json
import math
from pathlib import Path
import struct


def decode(payload):
    position = 0

    def read(fmt):
        nonlocal position
        result = struct.unpack_from(fmt, payload, position)
        position += struct.calcsize(fmt)
        return result

    count, = read("<i")
    meshes = []
    for _ in range(count):
        start = position
        amount, = read("<i")
        vertices = payload[position:position + amount * 12]
        position += amount * 12
        normals, = read("<B")
        if normals:
            position += amount * 12
        groups, = read("<i")
        faces = []
        for _ in range(groups):
            finish, size = read("<ii")
            faces.append((finish, payload[position:position + size * 4]))
            position += size * 4
        meshes.append((payload[start:position], vertices, faces))
    if position != len(payload):
        raise ValueError("Unexpected bytes after mesh records")
    return meshes


def project(vertices, indices):
    a, b, c = (vertices[i] for i in indices)
    area = (b[2] - a[2]) * (c[0] - a[0]) - (b[0] - a[0]) * (c[2] - a[2])
    x = (a[0] + b[0] + c[0]) / 3
    z = (a[2] + b[2] + c[2]) / 3
    return area, x, z


def cell(x, z):
    return math.floor(4 * x), math.floor(4 * z)


def repair(visual, collider):
    _, art, materials = visual
    art = list(struct.iter_unpack("<fff", art))
    _, shape, topology = collider
    positions = list(struct.iter_unpack("<fff", shape))
    colors = defaultdict(list)
    for finish, indices in materials:
        for triangle in struct.iter_unpack("<iii", indices):
            area, x, z = project(art, triangle)
            if abs(area) > 1e-6:
                colors[cell(x, z)].append((x, z, finish))

    fallback = materials[0][0]
    new = []
    vertex_ids = {}
    submeshes = defaultdict(list)

    for _, indices in topology:
        for triangle in struct.iter_unpack("<iii", indices):
            area, x, z = project(positions, triangle)
            if area <= 1e-6:
                continue
            tx, tz = cell(x, z)
            neighbors = (v for i in range(-1, 2) for j in range(-1, 2)
                         for v in colors.get((tx + i, tz + j), ()))
            match = min(neighbors, key=lambda v: (v[0] - x) ** 2 + (v[1] - z) ** 2,
                        default=(x, z, fallback))
            for index in triangle:
                if index not in vertex_ids:
                    vertex_ids[index] = len(new)
                    new.append(positions[index])
                submeshes[match[2]].append(vertex_ids[index])

    if not new:
        raise ValueError("Paving collider has no upward triangles")

    vertices = b"".join(struct.pack("<fff", *vertex) for vertex in new)
    normals = struct.pack("<fff", 0, 1, 0) * len(new)
    groups = b"".join(struct.pack("<ii", finish, len(indices))
                      + struct.pack(f"<{len(indices)}i", *indices)
                      for finish, indices in sorted(submeshes.items()))
    return (struct.pack("<i", len(new)) + vertices + b"\x01" + normals
            + struct.pack("<i", len(submeshes)) + groups)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("layout", type=Path)
    parser.add_argument("mesh", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    spec = json.loads(args.layout.read_text(encoding="utf-8"))
    meshes = decode(gzip.decompress(args.mesh.read_bytes()))
    records = [mesh[0] for mesh in meshes]
    names = ("Single mesh field | connected staggered cobbles", "Holly Court rebuilt walks to Clock Court paving")
    target = {part["name"]: part for part in spec["statics"] if part["name"] in names}
    if set(target) != set(names):
        raise ValueError("Missing paving meshes")
    for name in names:
        part = target[name]
        visual, collider = part["visual"], part["collider"]
        records[visual] = repair(meshes[visual], meshes[collider])
        print(f"{name}: restored only visual record {visual}, collider {collider} unchanged")

    args.output.write_bytes(gzip.compress(struct.pack("<i", len(records)) + b"".join(records), mtime=0))


if __name__ == "__main__":
    main()
