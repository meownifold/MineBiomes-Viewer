#include "biomeengine.h"
#include "modern.h"
#include "spec.h"

static int resolve(const Generator *g, MbModernPlan *plan)
{
    MbVersionSpec spec;
    if (g->dim != DIM_OVERWORLD || g->mc < MC_1_18 ||
        !mb_version_resolve(g->mc, &spec) || !spec.sample)
        return 0;
    plan->sample = spec.sample;
    plan->judge = mb_judge(spec.backend, spec.overworld, NULL, NULL, 0);
    return 1;
}

int viewerGenerate(const Generator *g, int *ids, Range r)
{
    MbModernPlan plan;
    if (r.sy == 1 && resolve(g, &plan) && g->bn.nptype < 0)
        return mb_modern_map(&plan, g, r, 0, ids);
    return genBiomes(g, ids, r);
}

int viewerBiomeAt(const Generator *g, int scale, int x, int y, int z)
{
    MbModernPlan plan;
    if (!resolve(g, &plan) || g->bn.nptype >= 0)
        return getBiomeAt(g, scale, x, y, z);
    if (scale == 1)
        return mb_modern_at(&plan, g, x, y, z);
    Range r = {scale, x, z, 1, 1, y, 1};
    int id;
    return mb_modern_map(&plan, g, r, 0, &id) == 0 ? id : none;
}

// Only call with the full, seeded set of octaves. Partial noise previews
// intentionally overwrite the generator's shift octaves and use genBiomes.
int viewerClimate(const Generator *g, int *values, Range r, int channel)
{
    MbModernPlan plan;
    if (r.sy != 1 || channel < 0 || channel >= NP_MAX || !resolve(g, &plan))
        return 1;
    return mb_modern_map(&plan, g, r, channel + 1, values);
}

int viewerApproxHeight(float *values, int *ids, const Generator *g,
    const SurfaceNoise *sn, int x, int z, int w, int h)
{
    MbModernPlan plan;
    if (!resolve(g, &plan) || g->bn.nptype >= 0)
        return mapApproxHeight(values, ids, g, sn, x, z, w, h);
    for (int j = 0; j < h; ++j) {
        for (int i = 0; i < w; ++i) {
            int64_t climate[6];
            plan.sample(&g->bn, x+i, 0, z+j, 1, ids ? 0 : NP_DEPTH+1, climate);
            if (ids)
                ids[j*w+i] = plan.judge.evaluate(&plan.judge, climate, NULL);
            values[j*w+i] = (float)(climate[NP_DEPTH] / 76.0);
        }
    }
    return 0;
}
