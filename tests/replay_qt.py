"""Run the Qt map/point adapter against official quart samples and the spawn CLI on both backends."""
import argparse
import csv
import gzip
from pathlib import Path
import subprocess

def scan(exe, surface, mode):
    seeds = (3, 0, -3829811542736183482, 8675309, 2**63 - 1, -(2**63))
    args = [exe, "--scan-spawn-biomes", "--side", "513", "--jobs", "1"]
    for seed in seeds:
        args.extend(("--seed", str(seed)))
    if surface:
        args.append("--surface")
    if mode:
        args.append("--" + mode)
    rows = list(csv.DictReader(subprocess.check_output(args, text=True).splitlines()))
    if len(rows) != len(seeds):
        raise ValueError("Missing seeds")
    for row in rows:
        if row.pop("backend") != ("cuda" if mode else "cpu"):
            raise ValueError("Unexpected backend")
        row.pop("precision")
    return rows

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("engine", type=Path)
    parser.add_argument("--cuda-viewer", type=Path)
    parser.add_argument("--core", type=Path, default=Path(__file__).resolve().parents[2]/"MineBiomes")
    args = parser.parse_args()
    for release, preset in [("26.2", "normal"), ("26.3", "normal"), ("26.3", "large")]:
        fixture = args.core / "compat-evidence" / "edges" / f"{release}-{preset}.tsv.gz"
        subprocess.run([args.engine.resolve(), release, preset], input=gzip.decompress(fixture.read_bytes()), check=True)
    if args.cuda_viewer:
        for surface in (False, True):
            reference = scan(args.cuda_viewer.resolve(), surface, "")
            for mode in ("cuda", "cuda-checked", "cuda-queued"):
                if scan(args.cuda_viewer.resolve(), surface, mode) != reference:
                    raise ValueError(f"Spawn scan mismatch in {mode}, surface={surface}")
        print("CPU/CUDA spawn scans matched for all 36 comparisons")

if __name__ == "__main__":
    main()
