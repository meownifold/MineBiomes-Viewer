"""Build a local Windows x64 distribution from the three sibling checkouts."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import sys
import zipfile

VIEWER = Path(__file__).resolve().parents[1]
CORE = VIEWER.parent/"MineBiomes"
CUDA = VIEWER.parent/"MineBiomes-CUDA"


def run(*args, cwd=VIEWER, env=None):
    if env and not Path(args[0]).is_absolute():
        tool = shutil.which(args[0], path=env["PATH"])
        if not tool:
            raise FileNotFoundError(args[0])
        args = (tool, *args[1:])
    print("+", subprocess.list2cmdline([str(arg) for arg in args]), flush=True)
    subprocess.run(args, cwd=cwd, env=env, check=True)


def build_qt(project, folder, jobs, env, *config):
    folder.mkdir(parents=True, exist_ok=True)
    # Avoid a second round of shell parsing of the Python path by qmake on Windows.
    run(sys.executable, CORE/"tools/compile_releases.py", folder/"mb_releases.inc",
        CORE/"version/legacy/releases.json", CORE/"version/modern/releases.json", cwd=folder, env=env)
    run("qmake", project, "CONFIG+=release", "CONFIG-=debug", *config, "MB_PREBUILT_REGISTRY=1",
        cwd=folder, env=env)
    run("mingw32-make", "-j", str(jobs), "release", cwd=folder, env=env)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--build", type=Path, default=VIEWER/"build"/"windows")
    parser.add_argument("--qt-bin", type=Path, help="Qt bin directory containing qmake and windeployqt")
    parser.add_argument("--mingw-bin", type=Path, help="Matching Qt MinGW kit")
    parser.add_argument("--cuda", action="store_true", help="Include the GPU backend and PTX")
    parser.add_argument("--sm", type=int, help="Also build a native CUBIN, e.g. 86")
    parser.add_argument("--test", action="store_true", help="Test WinUI and Qt, requiring hardware for --cuda")
    parser.add_argument("--zip", action="store_true", help="Archive the distribution")
    parser.add_argument("--no-restore", action="store_true", help="Use an already restored .NET workspace")
    parser.add_argument("-j", "--jobs", type=int, default=min(12, os.cpu_count() or 1))
    args = parser.parse_args()
    if os.name != "nt":
        parser.error("Run this x64 Windows build on Windows")
    if args.sm and not args.cuda:
        parser.error("--sm requires --cuda")
    work = args.build.resolve()
    name = "MineBiomes-Viewer-win-x64" + ("-CUDA" if args.cuda else "")
    destination = work/name
    qt = destination/"Qt"
    qt.mkdir(parents=True, exist_ok=True)
    env = os.environ.copy()
    bins = [str(p.resolve()) for p in (args.mingw_bin, args.qt_bin) if p]
    env["PATH"] = os.pathsep.join([*bins, env["PATH"]])
    for tool in ("qmake", "mingw32-make", "windeployqt"):
        if not shutil.which(tool, path=env["PATH"]):
            parser.error(f"Missing {tool}, check the Qt and MinGW bin directories")

    restore = ["--no-restore"] if args.no_restore else []
    run("dotnet", "publish", "winui/CubiomesViewer.csproj", "-c", "Release", "-r", "win-x64",
        "--self-contained", "true", "-o", destination, "-p:UseSharedCompilation=false",
        f"-p:EnableCuda={str(args.cuda).lower()}", f"-p:CudaSM={args.sm or ''}", *restore)
    # The Qt kit may use a different GCC from the native WinUI DLLs.
    # Use absolute executable paths so the subprocess sees the selected kit.
    build_qt(VIEWER/"cubiomes-viewer.pro", work/"qt", args.jobs, env)
    exe = qt/"minebiomes-viewer.exe"
    shutil.copy2(work/"qt/release"/exe.name, exe)
    run("windeployqt", "--release", "--compiler-runtime", "--no-translations", exe, cwd=qt, env=env)
    if args.cuda:
        modules = ["viewer-scan.ptx"]
        if args.sm:
            modules.append(f"viewer-scan-sm{args.sm}.cubin")
        for module in modules:
            shutil.copy2(destination/module, qt/module)
        offline = destination/"offline"
        offline.mkdir(exist_ok=True)
        for script in ("generate.py", "worldcheck.py", "README.md"):
            shutil.copy2(CUDA/"offline"/script, offline/script)
        # The Java sources form one helper. Pick up new dependencies together
        # with the selected version of the generator and its native modules.
        for source in sorted((CUDA/"offline").glob("*.java")):
            shutil.copy2(source, offline/source.name)
    notices = destination/"licenses"
    notices.mkdir(exist_ok=True)
    for src, filename in [(CORE/"LICENSE", "MineBiomes-GPL.txt"), (CUDA/"LICENSE", "MineBiomes-CUDA-GPL.txt"),
                          (CORE/"examples/tables/LICENSE", "example-tables.txt"), (CUDA/"NOTICE.md", "MineBiomes-CUDA.md")]:
        shutil.copy2(src, notices/filename)
    shutil.copy2(VIEWER/"winui/README.md", destination/"README.md")

    if args.test:
        run("dotnet", "run", "--project", "winui/tests/MapChecks.csproj", "-c", "Release",
            "-p:UseSharedCompilation=false", *restore, "--", destination, *(["--gpu"] if args.cuda else []))
        build_qt(VIEWER/"tests/qt_engine.pro", work/"qt-test", args.jobs, env)
        run(sys.executable, "tests/replay_qt.py", work/"qt-test/release/qt_engine.exe",
            *(["--cuda-viewer", exe] if args.cuda else []), env=env)
        if args.cuda:
            # Use the modules that will ship. The full viewer worker test is
            # a second executable with a different main and an offscreen menu.
            checks = [
                ("qt-scan", "tests/qt_scan.pro", "cuda_biome_precision.exe", []),
                ("qt-paths", "cubiomes-viewer.pro", "cuda_viewer_paths.exe", ["CONFIG+=viewer_paths"]),
            ]
            for folder, project, program, config in checks:
                build_qt(VIEWER/project, work/folder, args.jobs, env, *config)
                binary = work/folder/"release"/program
                for module in modules:
                    shutil.copy2(qt/module, binary.parent/module)
                run(binary, env=env)
                if program == "cuda_viewer_paths.exe":
                    run(binary, "--menu", env={**env, "QT_QPA_PLATFORM": "offscreen"})
        # Run the distributed CLI without relying on the Qt SDK's PATH.
        runtime = os.environ.copy()
        runtime["PATH"] = os.path.join(os.environ["SystemRoot"], "System32")
        run(exe, "--scan-spawn-biomes", "--side", "129", "--seed", "3",
            "--out", work/"smoke.csv", cwd=qt, env=runtime)
    if args.zip:
        with zipfile.ZipFile(work/(name+".zip"), "w", compression=zipfile.ZIP_DEFLATED) as archive:
            for path in sorted(destination.rglob("*")):
                if path.is_file() and path.suffix not in (".pdb", ".pyc", ".jar", ".class"):
                    archive.write(path, path.relative_to(work))
        if args.cuda:
            package = "MineBiomes-Offline-26.4-win-x64"
            with zipfile.ZipFile(work/(package+".zip"), "w", compression=zipfile.ZIP_DEFLATED) as archive:
                for filename in ("CubiomesProfile.dll", "MineBiomesCUDA.dll", *modules):
                    archive.write(destination/filename, f"{package}/{filename}")
                for folder in (offline, notices):
                    for path in sorted(folder.iterdir()):
                        if path.is_file() and path.suffix in (".py", ".java", ".md", ".txt"):
                            archive.write(path, f"{package}/{folder.name}/{path.name}")
    print("Ready:", destination/"MineBiomesViewer.exe")


if __name__ == "__main__":
    main()
