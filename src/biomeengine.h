#pragma once
#include "cubiomes/generator.h"

#ifdef __cplusplus
extern "C" {
#endif

// A negative multiple of the scale is already aligned to a cell boundary.
static inline int viewerCell(int block, int scale)
{
    return block / scale - (block % scale < 0);
}

static inline int viewerCellY(int blockY, int scale)
{
    return scale == 1 ? blockY : viewerCell(blockY, 4);
}

int viewerGenerate(const Generator *g, int *ids, Range r);
int viewerBiomeAt(const Generator *g, int scale, int x, int y, int z);
int viewerClimate(const Generator *g, int *values, Range r, int channel);
int viewerApproxHeight(float *values, int *ids, const Generator *g,
    const SurfaceNoise *sn, int x, int z, int w, int h);

#ifdef __cplusplus
}
#endif
