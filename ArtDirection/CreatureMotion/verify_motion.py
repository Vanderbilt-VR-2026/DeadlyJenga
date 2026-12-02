"""Check the complete shipped motion payload and every gameplay attack binding."""
from pathlib import Path
import gzip
import json
import re
import struct
import numpy as np

project = Path(__file__).resolve().parents[2]
assets = project / "Assets/_DeadlyJenga"
library = assets / "Presentation/Resources/CreatureMotion"
creatures = {}
for path in sorted(library.glob("*.motion")):
    with gzip.open(path, "rb") as source:
        size, vertices, indices = struct.unpack("<iii", source.read(12))
        header = json.loads(source.read(size))
        assert header["name"] == path.stem and header["vertices"] == vertices
        assert len(source.read(vertices * 3)) == vertices * 3
        triangles = np.frombuffer(source.read(indices * 4), dtype="<i4")
        assert indices % 3 == 0 and 0 <= triangles.min() <= triangles.max() < vertices
        count = 0
        for clip in header["clips"]:
            assert clip["first"] == count and clip["count"] >= 2 and clip["duration"] > 0
            assert all(0 <= e["time"] <= 1 for e in clip["events"])
            frames = source.read(vertices * 6 * clip["count"])
            assert len(frames) == vertices * 6 * clip["count"]
            count += clip["count"]
        assert count == header["frames"] and source.read(1) == b""
    creatures[path.stem] = header["clips"]
assert len(creatures) == 20
for path in (assets / "World/Hazards/MapCreatureBoss").rglob("*.prefab"):
    text = path.read_text(encoding="utf-8")
    species = re.search(r"^  species: (.+)$", text, re.M)[1]
    for name, index, seconds, contact in re.findall(r"clip: (.+)\n    index: (\d+)\n    seconds: (.+)\n    contact: (.+)", text):
        clip = creatures[species][int(index)]
        assert clip["name"] == name and abs(clip["duration"] - float(seconds)) < .00001
        cues = [e["time"] for e in clip["events"] if e["name"] in ("Block contact", "Strike / skim")]
        assert abs(float(contact) - (cues[0] if cues else -1)) < .00001
    assert (assets / "Presentation/Visuals/Resources/DisasterWarnings" / (path.stem.lower().replace(" ", "") + ".jpg")).exists()
print(f"Validated {len(creatures)} creatures and {sum(map(len,creatures.values()))} clips including topology, payload lengths and boss contact markers.")
