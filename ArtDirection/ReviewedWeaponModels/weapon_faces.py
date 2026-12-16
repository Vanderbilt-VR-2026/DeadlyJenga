"""Check exported WART triangle winding against the authored corner normals."""
import struct
from pathlib import Path
import numpy as np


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
        changed += int(reverse.sum())
        if repair:
            faces[reverse] = faces[reverse, ::-1]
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
