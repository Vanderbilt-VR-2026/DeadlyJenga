"""Index archived map actor replays against one explicit runtime lobby inventory."""
import argparse
import csv
from pathlib import Path
import sys


def load_inventory(path):
    maps = {}
    for line in path.read_text(encoding="utf-8-sig").splitlines()[1:]:
        fields = line.split("\t")
        if len(fields) < 6 or not fields[-1].startswith("planned="):
            raise ValueError(f"{path}: unexpected inventory row {line!r}")
        map_id, title = fields[:2]
        if not map_id or map_id in maps:
            raise ValueError(f"{path}: missing or duplicate map ID {map_id!r}")
        maps[map_id] = title
    if not maps:
        raise ValueError(f"{path}: empty inventory")
    return maps


def write_index(inventory, root, output):
    maps = load_inventory(inventory)
    observations = {map_id: [] for map_id in maps}
    for path in sorted(root.rglob("NpcMapActorRoutes.csv")):
        with path.open(encoding="utf-8-sig", newline="") as source:
            for line, row in enumerate(csv.DictReader(source), 2):
                if row["map"] not in observations:
                    continue
                status = row["status"]
                if status not in {"pass", "fail", "unresolved"}:
                    raise ValueError(f"{path}:{line}: unexpected status {status!r}")
                # Dwell is measured while StandingAt succeeds. The closest sample can be on a different surface.
                dwell = row.get("maximumExactDwellSeconds")
                support = (row.get("destinationSupport") or "").strip()
                grounded = (status == "pass" and bool(dwell) and float(dwell) >= .2
                            and support.lower() not in {"", "none", "despawned"})
                observations[row["map"]].append((status, grounded, row, path.relative_to(root), line))
    writer = csv.writer(output, lineterminator="\n")
    writer.writerow(["map", "title", "recorded_cases", "passes", "failures", "unresolved",
                     "grounded_witnesses", "example_report", "example_csv_line", "example_stratum"])
    for map_id, title in maps.items():
        cases = observations[map_id]
        counts = [sum(status == k for status, *_ in cases) for k in ("pass", "fail", "unresolved")]
        witnesses = [case for case in cases if case[1]]
        example = witnesses[0] if witnesses else None
        writer.writerow([map_id, title, len(cases), *counts, len(witnesses),
                         example[3].as_posix() if example else "", example[4] if example else "",
                         example[2]["stratum"] if example else ""])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, epilog=(
        "Counts include repeated cases across archived revisions. A witness proves only its sampled route. "
        "Maps without a matching report stay in the index. Use a current NpcRouteInventory.txt."))
    parser.add_argument("inventory", type=Path)
    parser.add_argument("reports", type=Path)
    args = parser.parse_args()
    if not args.reports.is_dir():
        parser.error("reports must be an existing directory")
    if not sys.stdout.isatty():
        sys.stdout.reconfigure(encoding="utf-8", newline="")
    write_index(args.inventory, args.reports, sys.stdout)
