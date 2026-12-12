"""Export three committed revisions to one self-contained source ZIP."""
import argparse
import io
from pathlib import Path
import subprocess
import zipfile

ROOT = Path(__file__).resolve().parents[2]
PROJECTS = ("MineBiomes", "MineBiomes-CUDA", "MineBiomes-Viewer")


def git(project, *args):
    return subprocess.check_output(
        ["git", "-c", "core.autocrlf=false", "-C", ROOT/project, *args])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    versions = {name: git(name, "rev-parse", "HEAD").decode().strip() for name in PROJECTS}
    prefix = "MineBiomes-source/"
    with zipfile.ZipFile(args.output, "w", compression=zipfile.ZIP_DEFLATED) as bundle:
        for name, revision in versions.items():
            snapshot = git(name, "archive", "--format=zip", revision)
            with zipfile.ZipFile(io.BytesIO(snapshot)) as files:
                for file in files.infolist():
                    if not file.is_dir():
                        data = files.read(file)
                        file.filename = prefix + name + "/" + file.filename
                        bundle.writestr(file, data, compress_type=zipfile.ZIP_DEFLATED)
        stamp = zipfile.ZipInfo(prefix + "REVISIONS.txt")
        text = "".join(f"{revision}  {name}\n" for name, revision in versions.items())
        bundle.writestr(stamp, text + "\nSee MineBiomes-Viewer/buildguide.md for build instructions.\n")
    print(text, args.output.resolve())


if __name__ == "__main__":
    main()
