"""Register the Paintover Match saloon shelving against the inside face of its exported wall."""
import hashlib
import struct
from pathlib import Path

source = Path(__file__).resolve().parents[2] / "Assets/_DeadlyJenga/World/Maps/Resources/ModeMaps/SphinxJunctionStructure.bytes"
data = bytearray(source.read_bytes())
if hashlib.sha256(data).hexdigest() != "ff7c45db09630949bce989cbb3a60e1c4351e832ff3f70640de969cb0386b39a":
    raise SystemExit("Requires the original Paintover Match structure export.")
offset = 0


def read(fmt):
    global offset
    fields = struct.unpack_from(fmt, data, offset)
    offset += struct.calcsize(fmt)
    return fields


magic, members = read("<IH")
changed = 0
for _ in range(members):
    length, = read("<H")
    member = data[offset:offset + length].decode()
    offset += length
    count, = read("<H")
    for part in range(count):
        kind, vertices, triangles = read("<BHH")
        # Two shelves, bottles, wall panelling and the two back-bar sconces.
        if member == "Saloon timber storey 0" and (155 <= part <= 197 or 200 <= part <= 213):
            assert kind == 0
            for i in range(vertices):
                ix = offset + 12 * i
                x, y, z = struct.unpack_from("<fff", data, ix)
                struct.pack_into("<fff", data, ix, x - .343 * .79, y, z - .939 * .79)
            changed += 1
        offset += 12 * vertices + 9 * triangles
assert magic == 0x4a53424c and offset == len(data) and changed == 57
source.write_bytes(data)
