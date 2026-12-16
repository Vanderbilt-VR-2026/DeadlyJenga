"""Check exported WART triangle winding against the authored corner normals."""
import struct
from pathlib import Path
import numpy as np


def inside_out(verts, faces):
    # Weld identical positions just for connectivity across UV and shading seams.
    points, ids = np.unique(verts[:, :3], axis=0, return_inverse=True)
    tri = ids.reshape(-1)[faces]
    roots = np.arange(len(points))
    a, b, c = tri.T
    while True:
        lo = np.minimum(np.minimum(roots[a], roots[b]), roots[c])
        hi = np.maximum(np.maximum(roots[a], roots[b]), roots[c])
        if np.array_equal(lo, hi):
            break
        np.minimum.at(roots, hi, lo)
        roots = roots[roots]
    group = roots[a]
    pos = points[tri].astype(np.float64) - points[group,None,:]
    normals = np.cross(pos[:,1]-pos[:,0], pos[:,2]-pos[:,0])
    volume = np.bincount(group, (pos[:,0]*normals).sum(axis=1)) / 6
    # Only orient closed shells. Every edge must have exactly one opposite partner.
    edges = np.concatenate((tri[:,[0,1]],tri[:,[1,2]],tri[:,[2,0]]))
    start, end = edges.T
    key = np.minimum(start,end) * np.int64(len(points)) + np.maximum(start,end)
    unique, inv, counts = np.unique(key, return_inverse=True, return_counts=True)
    bad = (counts != 2) | (np.bincount(inv, np.sign(start-end)) != 0)
    volume[roots[unique[bad] // len(points)]] = 0
    return volume[group] < -1e-10


def check_faces(path, repair=False):
    data = bytearray(path.read_bytes())
    magic, count = struct.unpack_from("<4sI", data)
    if magic != b"WART" or count == 0:
        raise ValueError(f"Invalid weapon header in {path}")
    offset = 8
    changed = 0
    corrected_normals = False
    palette = set()
    for _ in range(count):
        part, layer, n, m = struct.unpack_from("<BBII", data, offset)
        offset += 10
        verts = np.frombuffer(data, "<f4", n * 14, offset).reshape(n, 14)
        offset += 56 * n
        faces = np.frombuffer(data, "<u4", m, offset).reshape(-1, 3)
        offset += 4 * m
        if not n or not m or faces.max() >= n or not np.isfinite(verts).all():
            raise ValueError(f"Invalid mesh {path} section {part}")
        palette.update(map(tuple, np.round(verts[:, 6:9], 3)))
        # The two pulp faces can wind consistently while both point into the slice.
        if path.stem == "MelonRush" and 16 <= part <= 20:
            inward = (verts[:, 13] == 12) & (verts[:, 0] * verts[:, 3] < 0)
            if inward.any():
                if not repair:
                    raise ValueError(f"Inward watermelon flesh in {path} section {part}")
                verts[inward, 3:6] *= -1
                corrected_normals = True
        corners = verts[faces]
        pos = corners[:, :, :3]
        normal = np.cross(pos[:, 1]-pos[:, 0], pos[:, 2]-pos[:, 0])
        # A reflected Blender object can reverse just one piece within a section.
        dot = np.sum(normal * corners[:, :, 3:6].sum(axis=1), axis=1)
        reverse = dot < 0
        faces[reverse] = faces[reverse, ::-1]
        # Signed volume catches a whole shell with both normals and winding inverted.
        inverted = inside_out(verts, faces)
        if inverted.any():
            verts[np.unique(faces[inverted]), 3:6] *= -1
            faces[inverted] = faces[inverted, ::-1]
            corrected_normals = True
        changed += int((reverse ^ inverted).sum())
    if offset != len(data) or len(palette) < 2:
        raise ValueError(f"Unexpected length or missing palette in {path}")
    if changed or corrected_normals:
        if not repair:
            raise ValueError(f"{path} has {changed} inward triangles")
        path.write_bytes(data)
        check_faces(path)
    return changed


if __name__ == "__main__":
    import sys
    paths = list(map(Path, sys.argv[1:]))
    if not paths:
        resources = Path(__file__).resolve().parents[2] / "Assets/_DeadlyJenga/Characters/Player/CandyPlayers/Resources"
        for file in resources.glob("*.bytes"):
            with file.open("rb") as stream:
                if stream.read(4) == b"WART":
                    paths.append(file)
    if not paths:
        raise SystemExit("No reviewed weapon meshes found")
    for path in paths:
        check_faces(path)
    print(f"Validated {len(paths)} weapon meshes")
