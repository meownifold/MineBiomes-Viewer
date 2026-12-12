# MineBiomes Viewer

A Minecraft Java Edition biome map and seed search tool with two desktop
interfaces. Both use MineBiomes for generation, sampling and classification.
CUDA is optional.

| Interface | Features | Supported data |
| --- | --- | --- |
| [WinUI 3](winui/README.md) | Maps, grid, six climate channels, structure overlays and distance list, JSON presets, statistics, multi-point seed search, list import and CSV export | 85 exact Overworld releases through 26.4 plus engine aliases |
| Qt | Structures, relative conditions, saved searches, Lua, 48-bit generators and spawn scans | Qt version selector through 26.3, including Nether and End where supported |

Open `MineBiomesViewer.exe` for WinUI or `Qt/minebiomes-viewer.exe` for Qt.
WinUI can open the Qt condition editor or run a session using the bundled CLI.
Select CUDA explicitly. Unsupported requests use the CPU. The 26.4 profile
currently covers Overworld biomes and climate. Existing Qt preferences
retain their original settings key.

The CUDA distribution also contains the experimental 26.4 offline generator.
Run `python offline/generate.py --help` in the extracted package for usage.
It requires JDK 25 and a separately supplied official server bundle.

## Build and verify

Use sibling source directories named `MineBiomes`, `MineBiomes-CUDA` and
`MineBiomes-Viewer`. See the [build guide](buildguide.md) for prerequisites,
tests and CLI switches. With the Qt MinGW kit on PATH, run

```powershell
python tools/build_windows.py --cuda --sm 86 --test --zip
```

Omit both CUDA options for a CPU-only Windows x64 distribution.

## Qt features

The tool features a map viewer that outlines the biomes of the Overworld,
Nether and End dimensions, with a wide zoom range and with toggles for each
supported structure type. The active game version and seed can be changed
on the fly while a matching seeds list stores a working buffer of seeds for
examination.

The integrated seed finder is highly customizable, utilizing a hierarchical
condition system that allows the user to look for features that are relative to
one another. Conditions can be based on a variety of criteria, including
structure placement, world spawn point and requirements for the biomes of an
area. The search supports Quad-Hut and Quad-Monument seed generators, which can
quickly look for seeds that include extremely rare structure constellations.
For more complex searches, the tool provides logic gates in the form of helper
conditions and can integrate Lua scripts to create custom filters that can be
edited right inside the tool.

It is also possible to find Locations in a fixed seed. In this mode, the
conditions are checked against a list of trial positions instead of the
world origin. Each location that passes the conditions is then collected
with additional information on where each individual condition was triggered.

An analysis of the biomes and structures can be performed in their respective
tabs. This provides information on the amount of biomes and structures that
are available in an area, as well as their size and positions.


## Screenshots

Screenshots were taken of Cubiomes Viewer v4.0.

![seeds](etc/screenshot_seeds-fs8.png
"Searching for a quad-hut near a stronghold with a good biome variety")

![locations](etc/screenshot_locations-fs8.png
"Locations in a given seed while viewing the world's height map")

![structures](etc/screenshot_structures-fs8.png
"Examining structures in the nether")


## Languages

The active language can be selected under `Edit preferences`, which currently includes translations for:

- English
- German
- Chinese

Chinese translations are provided by [SunnySlopes](https://github.com/SunnySlopes)
and are maintained at [his fork](https://github.com/SunnySlopes/cubiomes-viewer).


## Known issues

Desert Pyramids, Jungle Temples and, to a lesser extent, Woodland Mansions can
fail to generate in 1.18+ due to unsuitable terrain. Cubiomes will make an
attempt to estimate the terrain based on the biomes and climate noise. However,
expect some inaccurate results.

The World Spawn point for pre-1.18 versions can sometimes be off because it
depends on the presence of a grass block, that cubiomes cannot test for.


## Legal information

Based on [Cubiomes Viewer](https://github.com/Cubitect/cubiomes-viewer) and the 26.x fork maintained by [linussztuka2011](https://github.com/linussztuka2011/cubiomes-viewer).
The main code is under the GPLv3, see [LICENSE](LICENSE), while other
components are released under their respective author licenses:

- Biome and structure generation from cubiomes, licensed under MIT.
- The exported CPU profile biome table retains the [cubiomes MIT notice](https://github.com/meownifold/MineBiomes/blob/main/examples/tables/LICENSE).
- Cross platform [Qt](https://www.qt.io/licensing) GUI toolkit, available under (L)GPLv3.
- Dark Qt theme derived from [QDarkStyleSheet](https://github.com/ColinDuquesnoy/QDarkStyleSheet), licensed under MIT.
- Biome colors and icons are inspired by [Amidst](https://github.com/toolbox4minecraft/amidst), licensed under GPLv3.
- [Lua](https://www.lua.org/license.html) is distributed under the terms of the MIT license.

NOT AN OFFICIAL MINECRAFT PRODUCT.
NOT APPROVED BY OR ASSOCIATED WITH MOJANG OR MICROSOFT.


