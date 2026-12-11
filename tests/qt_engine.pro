TEMPLATE = app
TARGET = qt_engine
CONFIG -= qt
CONFIG += c++17 console
isEmpty(MINEBIOMES_ROOT): MINEBIOMES_ROOT = $$clean_path($$PWD/../../MineBiomes)
CUPATH = $$MINEBIOMES_ROOT/vendor/cubiomes
INCLUDEPATH += $$MINEBIOMES_ROOT $$MINEBIOMES_ROOT/vendor $$CUPATH
!win32-msvc*: QMAKE_CFLAGS += -fwrapv
include(../minebiomes.pri)
SOURCES += qt_engine.cpp
