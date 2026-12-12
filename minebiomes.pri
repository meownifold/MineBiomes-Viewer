# Link the seeded CPU implementation into Qt. Keep Cubiomes' single generator
# instance so that panning and point reads reuse the same octaves as CUDA.
MB_CORE = $$MINEBIOMES_ROOT/core
MB_VERSIONS = $$MINEBIOMES_ROOT/version
INCLUDEPATH += $$MB_CORE $$MB_VERSIONS $$OUT_PWD
QMAKE_CFLAGS += -DCV_STATIC
SOURCES += $$PWD/src/biomeengine.c \
    $$MB_CORE/generation.c $$MB_CORE/sampling.c $$MB_CORE/judgment.c \
    $$MB_CORE/modern.c $$MB_CORE/biome_table.c $$MB_CORE/biome_index.c \
    $$MB_VERSIONS/registry.c $$MB_VERSIONS/releases.c
HEADERS += $$PWD/src/biomeengine.h

isEmpty(MB_PYTHON) {
    win32: MB_PYTHON = python
    else: MB_PYTHON = python3
}
MB_SCRIPT = $$MINEBIOMES_ROOT/tools/compile_releases.py
MB_LEGACY = $$MB_VERSIONS/legacy/releases.json
MB_MODERN = $$MB_VERSIONS/modern/releases.json
MB_INCLUDE = $$OUT_PWD/mb_releases.inc
equals(MB_PREBUILT_REGISTRY, 1) {
    !exists($$MB_INCLUDE): error("Windows packaging did not generate mb_releases.inc")
} else {
    QMAKE_INTERNAL_INCLUDED_FILES += $$MB_SCRIPT $$MB_LEGACY $$MB_MODERN
    !system($$shell_quote($$MB_PYTHON) $$shell_quote($$MB_SCRIPT) $$shell_quote($$MB_INCLUDE) $$shell_quote($$MB_LEGACY) $$shell_quote($$MB_MODERN)): error("Failed to build release registry. Set MB_PYTHON to a Python 3 interpreter.")
}

!win32-msvc*: QMAKE_CFLAGS += -fno-fast-math -ffp-contract=off
SOURCES             += \
    $$CUPATH/noise.c \
    $$CUPATH/biomes.c \
    $$CUPATH/layers.c \
    $$CUPATH/biomenoise.c \
    $$CUPATH/generator.c \
    $$CUPATH/finders.c \
    $$CUPATH/quadbase.c \
    $$CUPATH/terrainnoise.c \
    $$CUPATH/carver.c \
    $$CUPATH/xradv.c \
    $$CUPATH/features/abandoned_camp.c \
    $$CUPATH/features/end_city.c \
    $$CUPATH/features/fortress.c \
    $$CUPATH/features/stronghold.c \
    $$PWD/src/cubiomes_util.c

!win32-msvc*: LIBS += -lm
