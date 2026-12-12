# Building MineBiomes Viewer

Use the same three revisions throughout a build. Extract the source archive
or place the three checkouts under one parent directory.

```text
parent/
  MineBiomes/
    core/
    vendor/cubiomes/
    version/
  MineBiomes-CUDA/
    src/
  MineBiomes-Viewer/
    cubiomes-viewer.pro
    winui/
```

## Qt

Use Python 3.10+, Qt with Widgets, qmake and a C++17 GCC or Clang toolchain.
The tested Windows kit was Qt 6.11.2 with MinGW 13.1. The historic project
filename is retained for existing builds. From the viewer directory run

```sh
mkdir -p build/qt
cd build/qt
qmake ../../cubiomes-viewer.pro CONFIG+=release CONFIG-=debug
make -j8
```

Use `mingw32-make` on Windows. qmake accepts `MINEBIOMES_ROOT`,
`MINEBIOMES_CUDA_ROOT` and `MB_PYTHON` as path overrides. CUDA host sources
are compiled with the viewer, so keep the CUDA checkout even for CPU-only
Qt builds. Device modules are optional.

## Windows distribution and verification

Install .NET SDK with .NET 8 support, Windows SDK, MinGW-w64 GCC, Ninja,
CMake 3.18+ and a Qt MinGW kit. The first publish restores Windows App SDK
from NuGet. Use the Qt and compiler directories matching your installation.
Run these commands from the viewer source folder.

```powershell
python tools/build_windows.py --qt-bin C:/Qt/6.11.2/mingw_64/bin --mingw-bin C:/Qt/Tools/mingw1310_64/bin --cuda --sm 86 --test --zip
```

The distribution appears under `build/windows`. The CLI and Qt runtime live
in its Qt subdirectory. The `--test` switch runs the WinUI map and search
adapter on every release, replays 41,400 quart samples on the Qt adapter,
and checks that the deployed CLI runs with only the system DLL directory
on PATH. With CUDA it also requires an NVIDIA GPU, checks the 33 modern
WinUI releases and compares fixed-height and surface scans in three modes.
It also checks the map workers, structure batches and translated menu offscreen.
The precision test includes negative seeds, both presets, distant coordinates,
the world floor and known biome transitions. Exact, checked and queued must
agree everywhere. Mixed is an optional approximation and its differences are
reported separately.

After a version-specific change run the affected engine's edge tests. For
release acceptance, run the full core and CUDA suites (including the
multi-seed replay with `--all`) and this packaging test. The Qt adapter
supports versions through 26.3. WinUI exercises every exact release.

## Sources and automated builds

Run `python tools/source_bundle.py MineBiomes-source.zip` from a Git
checkout to export the three committed trees plus their revisions. Local
edits are excluded. When updating the core or CUDA pin in
`.github/workflows/build.yml`, publish the corresponding commits before
triggering a hosted build. Forks can set `MINEBIOMES_REPOSITORY` and
`MINEBIOMES_CUDA_REPOSITORY` to their owner/repository names.
The Windows hosted job produces a CPU build. Validate the GPU package
on a CUDA machine with the command above.

## Standalone WinUI

For WinUI alone use

```powershell
dotnet publish winui/CubiomesViewer.csproj -c Release -r win-x64 --self-contained true -o build/WinUI -p:EnableCuda=true -p:CudaSM=86
dotnet run --project winui/tests/MapChecks.csproj -c Release -- build/WinUI --gpu
```

Remove the two CUDA properties and `--gpu` for CPU-only testing. For complete
release acceptance run the core and CUDA suites too. See `VERIFICATION.md`
and `BENCHMARKS.md` in the corresponding repositories.

### Optional CUDA acceleration on Windows or Linux

The viewer can load a CUDA kernel module named `viewer-scan.ptx` from the
directory containing its executable. To build that module together with the
viewer, put the CUDA Toolkit's `nvcc` on your build PATH and run the following
in a fresh build directory inside the repository.

```sh
qmake ../cubiomes-viewer.pro CONFIG+=release CONFIG+=with_cuda
make
```

Use `mingw32-make` for a MinGW Qt kit. The Qt compiler builds the viewer,
and `nvcc` compiles the CUDA kernels. On Windows, use a shell with a
host compiler supported by your CUDA Toolkit on PATH for the `nvcc` step.
The build runs on the CPU. To distribute the CUDA build, keep
`viewer-scan.ptx` beside the executable and include the usual Qt runtime files.

The default PTX target is `compute_75`. Select a different target supported by
your toolkit by adding `CUDA_ARCH=compute_86`, for example, to the qmake command.
Add `CUDA_SM=86` to also build `viewer-scan-sm86.cubin` for an RTX 3090.
Ship this file beside the PTX to avoid driver JIT compilation on matching GPUs.
At run time the NVIDIA driver must support the module's PTX version and the GPU
must support its target architecture. A driver or module failure falls back to
the ordinary CPU path.

To add the module to a viewer built from this source tree, you can also run
the following from the repository root and copy the result next to the viewer.
Keep multiply and add separate to reproduce cubiomes' noise and spline calculations.

```sh
nvcc --ptx --std=c++14 --fmad=false --gpu-architecture=compute_75 ../MineBiomes-CUDA/src/viewer_scan.cu -o viewer-scan.ptx
```

Launch the viewer with `--cuda` to opt in, or check **Edit → Use CUDA for scans**
in the GUI. An ordinary launch uses the CPU.

Large structure scans can batch candidate placements across 4,096 or more
placement regions. The CPU checks biome and terrain viability. Full-area biome
scans can use CUDA for ordinary Overworld biomes at 1:1 and 1:4 from Minecraft 1.18, or in the End
at 1:4 and 1:16 from 1.9. Locate Biome and random biome sampling use the CPU.
For ordinary Overworld biomes the GPU samples the two coordinate shifts and
five climate fields once per horizontal quart cell. It evaluates the depth
spline, searches the selected Minecraft version's biome tree, and resolves
the resulting biome at each block. The tree stays on the GPU across tiles.
For a 64-bit seed list with at least 1,024 entries remaining, a selective,
positive structure condition relative to the world origin can reject seeds
before the CPU evaluates the complete condition tree. The condition must cover
at most 64 placement regions and use a supported structure.

#### Overworld precision

26.3 uses the release FP32 operation order for all four switches. Older FP64 versions support refinement when their sampler allows it.

Select a mode under **Edit → Overworld biome precision**, or start the viewer
with one of the following switches. The spawn-biome scanner accepts them too.

| Switch | How a column is evaluated |
| --- | --- |
| `--cuda` | Uses the version-specific MineBiomes sampler and classifier. |
| `--cuda-fp32` | Uses FP32 for lattice-local noise interpolation, including the two coordinate-shift noises. Biome boundaries can move. |
| `--cuda-checked` | Uses exact coordinate shifts and integer lattice indices, then FP32 interpolation within each cell. It propagates noise error bounds through the spline and biome classification, and recomputes columns in the original precision when the height or winning biome could change. |
| `--cuda-queued` | Applies the same boundary checks. Each fixed-height tile uses one GPU refinement batch. Surface tiles first refine uncertain heights, then use the resolved neighboring heights to collect and refine uncertain biome assignments. |

Saved seed-search conditions for modern Overworld biomes can also use
`--cuda-checked` or `--cuda-queued`. With approximate map precision selected, these conditions
continue to use the original precision for seed inclusion and exclusion.

#### Scan the square around spawn

For one seed use `--seed 3`. For a list, supply one signed or unsigned 64-bit
seed per line. The command below searches sea level (Y=63) on the default
Minecraft version and writes one result per seed in input order.

```sh
minebiomes-viewer --scan-spawn-biomes --seeds seeds.txt --side 3072 --cuda-checked --out sea.csv
minebiomes-viewer --scan-spawn-biomes --seeds seeds.txt --side 3072 --surface --cuda-checked --matches-only --out matches.csv
```

`--surface` uses the viewer's hover estimate `Y~` for each 4×4 column. Both
modes look for the same non-cave Overworld biomes, including oceans and
excluding sulfur caves. For width 3072 the spawn-relative offsets on each
axis run from −1536 through +1535. When every target is present, `radius`
is the largest of the per-biome nearest Chebyshev distances, and `min_side`
is the smallest centered width under the same convention, including odd
widths. On a miss these two fields are empty and `missing` lists the biomes.

By default, a single worker feeds a short CUDA list while the GPU scans many
columns in parallel. A continuing list reuses up to six workers to prepare
seeds on the CPU while the GPU is busy. CPU-only scanning uses up to six
workers from the start. An explicit `--jobs N` sets the number of simultaneous
seeds on either backend.

`--matches-only` writes just the hits. CUDA can rule out a seed when its exact
temperature and continentalness cannot produce a required biome anywhere in
the square. Remaining seeds are checked with the selected exact or boundary-checked
path. When using FP32 alone, positive hits are verified in full precision.
With `--matches-only --cuda-fp32` all decisions use full precision.

The standalone `bench_spawn_biomes` uses the fixed seeds 0 through 5. Use
`--compare-precision --parallel` to rotate the order of the three CUDA modes,
and add `--surface` for estimated height. Use `--verify --checked` to compare
every biome ID with the CPU. Adding `--surface` also compares every estimated Y.

