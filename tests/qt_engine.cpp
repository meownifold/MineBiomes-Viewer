#include "../src/biomeengine.h"
#include "cubiomes/util.h"
#include <array>
#include <cmath>
#include <cstdint>
#include <iostream>
#include <string>

static bool checkGrid()
{
    for (int s : {1, 4, 16, 64, 256})
        for (int origin : {0, 29999744, -29999744, -64, -256})
            for (int offset = -9; offset <= 9; ++offset) {
                int v = origin + offset;
                if (viewerCell(v, s) != std::floor(double(v)/s) ||
                    viewerCellY(v, s) != (s == 1 ? v : std::floor(double(v)/4))) return false;
            }
    return true;
}

int main(int argc, char **argv)
{
    if (argc != 3 || !checkGrid()) return 1;
    int mc = str2mc(argv[1]);
    if (mc != MC_26_2 && mc != MC_26_3) return 1;
    Generator g{};
    setupGenerator(&g, mc, std::string(argv[2]) == "large" ? LARGE_BIOMES : 0);
    int64_t seed;
    int x, y, z, count = 0;
    std::array<int, 6> climate;
    std::string name;
    while (std::cin >> seed >> x >> y >> z) {
        for (int &v : climate) std::cin >> v;
        if (!(std::cin >> name)) return 2;
        if (!count || g.seed != uint64_t(seed)) applySeed(&g, DIM_OVERWORLD, uint64_t(seed));
        int id = viewerBiomeAt(&g, 4, x, y, z);
        Range tile{4, x-1, z, 3, 1, y, 1};
        int row[3];
        const char *biome = biome2str(mc, id);
        if (!biome || "minecraft:" + std::string(biome) != name ||
            viewerGenerate(&g, row, tile) || row[1] != id) {
            std::cerr << "Biome mismatch " << seed << ' ' << x << ' ' << y << ' ' << z << '\n';
            return 3;
        }
        for (int channel = 0; channel < 6; ++channel) {
            if (viewerClimate(&g, row, tile, channel) || row[1] != climate[channel]) {
                std::cerr << "Climate mismatch " << channel << ' ' << seed << ' ' << x << ' ' << y << ' ' << z << '\n';
                return 4;
            }
        }
        if (y == 0) {
            float height;
            int alsoId;
            if (viewerApproxHeight(&height, &alsoId, &g, nullptr, x, z, 1, 1) ||
                height != float(climate[4]/76.0) || id != alsoId) return 5;
        }
        ++count;
    }
    std::cout << argv[1] << ' ' << argv[2] << " passed " << count << " points\n";
    return count == 13800 && std::cin.eof() ? 0 : 6;
}
