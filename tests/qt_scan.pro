TEMPLATE = app
QT = core
CONFIG += c++17 console
isEmpty(MINEBIOMES_ROOT): MINEBIOMES_ROOT = $$clean_path($$PWD/../../MineBiomes)
isEmpty(MINEBIOMES_CUDA_ROOT): MINEBIOMES_CUDA_ROOT = $$clean_path($$PWD/../../MineBiomes-CUDA)
CUPATH = $$MINEBIOMES_ROOT/vendor/cubiomes
CUDA_BACKEND = $$MINEBIOMES_CUDA_ROOT/src
INCLUDEPATH += $$PWD/.. $$MINEBIOMES_ROOT $$MINEBIOMES_ROOT/vendor $$CUPATH $$CUDA_BACKEND
!win32-msvc*: QMAKE_CFLAGS += -fwrapv
linux:!android: LIBS += -ldl
include(../minebiomes.pri)
SOURCES += ../src/spawnbiomes.cpp \
    $$CUDA_BACKEND/cuda_biomes.cpp \
    $$CUDA_BACKEND/cuda_biometree.cpp \
    $$CUDA_BACKEND/viewercuda.cpp
benchmark: TARGET = bench_spawn_biomes
else: TARGET = cuda_biome_precision
SOURCES += $${TARGET}.cpp
