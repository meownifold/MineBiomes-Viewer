using System.Globalization;

namespace CubiomesViewer.WinUI;

internal sealed record StructureType(int Id, string Name)
{
    // Stable across filters, so a symbol keeps its colour when toggling a neighbour.
    internal (string Label, int Rgb) Style => Name switch
    {
        "desert_pyramid" => ("沙漠神殿", 0xf8b363),
        "jungle_pyramid" => ("丛林神庙", 0x97df40),
        "swamp_hut" => ("沼泽小屋", 0xac70ef),
        "igloo" => ("雪屋", 0xe9ffff),
        "village" => ("村庄", 0xffdb28),
        "ocean_ruin" => ("海底废墟", 0x7bb5ff),
        "shipwreck" => ("沉船", 0xff905d),
        "monument" => ("海底神殿", 0x14ebde),
        "mansion" => ("林地府邸", 0xc08f69),
        "pillager_outpost" => ("掠夺者前哨站", 0xff574f),
        "buried_treasure" => ("埋藏的宝藏", 0xff8bd4),
        "mineshaft" => ("废弃矿井", 0xb5bcc6),
        "desert_well" => ("沙漠水井", 0xfcf29c),
        "ruined_portal" or "ruined_portal_nether" => ("废弃传送门", 0xd867ff),
        "amethyst_geode" => ("紫晶洞", 0xc4a6ff),
        "ancient_city" => ("远古城市", 0x60daff),
        "trail_ruins" => ("古迹废墟", 0xeaaf9e),
        "trial_chambers" => ("试炼密室", 0x53f4a7),
        "abandoned_camp" => ("废弃营地", 0xbcdf92),
        "stronghold" => ("要塞", 0x51ff56),
        "fortress" => ("下界要塞", 0xffc255),
        "bastion_remnant" => ("堡垒遗迹", 0x42e7ff),
        "nether_fossil" => ("下界化石", 0xfffce2),
        "end_city" => ("末地城", 0xf57ac6),
        "end_gateway" => ("末地折跃门", 0x48ede3),
        _ => (Name, 0xffdb28)
    };
}

internal sealed record MapStructure(StructureType Kind, int X, int Z)
{
    internal string Name => Kind.Style.Label;

    internal long DistanceSquared(int x, int z)
    {
        long dx = (long)X - x, dz = (long)Z - z;
        return dx * dx + dz * dz;
    }

    internal void Paint(byte[] pixels, NativeMapRequest r)
    {
        int cx = (X - r.X) / r.Scale, cz = (Z - r.Z) / r.Scale;
        int rgb = Kind.Style.Rgb;
        for (int dz = -3; dz <= 3; dz++)
        for (int dx = -3; dx <= 3; dx++)
        {
            int x = cx + dx, z = cz + dz, distance = dx * dx + dz * dz;
            if (distance > 9 || x < 0 || x >= r.Width || z < 0 || z >= r.Height) continue;
            int offset = 4 * (z * r.Width + x);
            int color = distance > 5 ? 0 : rgb;
            pixels[offset] = (byte)color;
            pixels[offset + 1] = (byte)(color >> 8);
            pixels[offset + 2] = (byte)(color >> 16);
        }
    }
}

internal sealed record StructureLayer(IReadOnlyList<MapStructure> Markers, IReadOnlyList<string> Warnings)
{
    internal static StructureLayer Find(NativeMapRequest frame, IEnumerable<StructureType> selected,
        CancellationToken token)
    {
        var markers = new List<MapStructure>();
        var warnings = new List<string>();
        foreach (var kind in selected.DistinctBy(t => t.Id))
        {
            token.ThrowIfCancellationRequested();
            try { markers.AddRange(NativeMap.FindStructures(frame, kind.Id)); }
            catch (InvalidOperationException ex) { warnings.Add($"{kind.Style.Label} · {ex.Message}"); }
        }
        return new(markers, warnings);
    }

    internal static MapStructure? HitTest(IEnumerable<MapStructure> markers, int x, int z, double radius)
    {
        var closest = markers.MinBy(m => m.DistanceSquared(x, z));
        return closest?.DistanceSquared(x, z) <= radius * radius ? closest : null;
    }

    internal static MapStructure[] ByDistance(NativeMapRequest frame, IEnumerable<MapStructure> markers) =>
        markers.OrderBy(m => m.DistanceSquared(frame.FocusX, frame.FocusZ))
            .ThenBy(m => m.Kind.Id).ThenBy(m => m.X).ThenBy(m => m.Z).ToArray();

    internal static void WriteCsv(TextWriter writer, NativeMapRequest frame, IEnumerable<MapStructure> rows)
    {
        writer.WriteLine("seed,dimension,structure,x,z,center_x,center_z,distance");
        foreach (var m in rows)
        {
            double distance = Math.Sqrt(m.DistanceSquared(frame.FocusX, frame.FocusZ));
            writer.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{frame.Seed},{frame.Dimension},{m.Kind.Name},{m.X},{m.Z},{frame.FocusX},{frame.FocusZ},{distance:F2}"));
        }
    }
}
