using System.Globalization;
using System.Runtime.InteropServices;
using Cubiomes.Profile;

namespace CubiomesViewer.WinUI;

internal sealed record NativeMapRequest(string Generator, long Seed, int Dimension, int Layer,
    int X, int Z, int Y, int Scale, int Width, int Height, bool Large = false,
    IReadOnlyList<BiomeOverride>? BiomeOverrides = null, bool StructuresEnabled = true,
    IReadOnlyList<NoiseParameter>? NoiseParameters = null, ClimateBiomeTable? BiomeTable = null)
{
    internal const int WorldLimit = 30_000_000;
    internal int FocusX { get; init; } = X + Width / 2 * Scale;
    internal int FocusZ { get; init; } = Z + Height / 2 * Scale;

    internal static int ViewOrigin(int center, int size, int scale)
    {
        // Pick the central cell before subtracting half the width. Odd-sized
        // windows otherwise drift one cell to the west or north at x/z = 0.
        int cell = (int)Math.Floor((double)center / scale) - size / 2;
        return Math.Clamp(cell, -(WorldLimit / scale), (WorldLimit + 1) / scale - size) * scale;
    }

    internal ClimateSampling Sampling { get; init; }
    internal string? BiomeTableVersion { get; init; }
    internal string? ExactRelease { get; init; }
    internal static NativeMapRequest FromProfile(VersionProfile p, long seed, int dimension, int layer,
        int x, int z, int y, int scale, int width, int height)
    {
        var region = ProfileRegion.FromProfile(p, seed, dimension, x, z, width, height, y, scale);
        return new(region.Generator, seed, dimension, layer, x, z, y, scale, width, height, region.Large,
            region.BiomeOverrides, p.EnableStructures, region.NoiseParameters, region.BiomeTable)
        {
            Sampling = region.Sampling, BiomeTableVersion = region.BiomeTableVersion, ExactRelease = region.ExactRelease
        };
    }
    internal ProfileRegion Region => new(Generator, Seed, Dimension, X, Z, Y, Scale, Width, Height,
        Large, BiomeOverrides, NoiseParameters, BiomeTable)
        { Sampling = Sampling, BiomeTableVersion = BiomeTableVersion, ExactRelease = ExactRelease };
    internal int Engine => Region.Engine;
    internal int LargeFlag => Large ? 1 : 0;
    internal bool HasRules => Dimension == 0 && BiomeOverrides is { Count: > 0 };
    internal bool HasNoise => Dimension == 0 && NoiseParameters is { Count: > 0 };
    internal bool HasTable => Dimension == 0 && BiomeTable != null;
    internal bool HasSampling => Dimension == 0 && Sampling != ClimateSampling.Auto;
    internal bool Configured => HasRules || HasNoise || HasTable || HasSampling ||
        (Dimension == 0 && BiomeTableVersion != null);
}

internal static class NativeMap
{
    private const string Dll = "CubiomesProfile";
    private const CallingConvention Abi = CallingConvention.Cdecl;
    internal static bool CudaInstalled { get; } =
        System.IO.File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory, "MineBiomesCUDA.dll"));

    [DllImport("MineBiomesCUDA", CallingConvention = Abi)]
    private static extern int mb_cuda_biomes(int version, long seed, int large, int scale,
        int x, int z, int y, int width, int height, [Out] int[] ids, int capacity);

    [DllImport("MineBiomesCUDA", CallingConvention = Abi)]
    private static extern int mb_cuda_climate(int version, long seed, int large, int layer, int scale,
        int x, int z, int y, int width, int height, [Out] int[] values, int capacity);

    [StructLayout(LayoutKind.Sequential)]
    private struct CudaPoint { public int X, Y, Z; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CudaSample
    {
        public int Temperature, Humidity, Continentalness, Erosion, Depth, Weirdness, Biome;
    }

    [DllImport("MineBiomesCUDA", CallingConvention = Abi)]
    private static extern int mb_cuda_seed_samples(int version, int large, int scale, CudaPoint point,
        [In] long[] seeds, int count, [Out] CudaSample[] samples, int capacity);

    internal static int[]? TryGpuSeeds(NativeMapRequest r, long[] seeds, int x, int y, int z)
    {
        if (r.Dimension != 0 || r.Configured || seeds.Length == 0) return null;
        var point = new CudaPoint { X = x, Y = y, Z = z };
        var output = new CudaSample[seeds.Length];
        try
        {
            int status = mb_cuda_seed_samples(r.Engine, r.LargeFlag, 1, point,
                seeds, seeds.Length, output, output.Length);
            return status == 0 ? Array.ConvertAll(output, sample => sample.Biome) : null;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Position { public int X, Z; }

    [DllImport(Dll, CallingConvention = Abi)] private static extern int cv_render(int version, long seed, int dim, int large, int layer, int scale, int cellX, int cellZ, int y, int width, int height, [Out] byte[] pixels, int bytes);
    [DllImport(Dll, CallingConvention = Abi)] private static extern int cv_biome_color(int id);
    [DllImport(Dll, CallingConvention = Abi)] private static extern int cv_climate_extreme(int version, int layer, int max);
    [DllImport(Dll, CallingConvention = Abi)] private static extern int cv_structure_type_count();
    [DllImport(Dll, CallingConvention = Abi)] private static extern IntPtr cv_structure_name(int version, int dim, int type);
    [DllImport(Dll, CallingConvention = Abi)] private static extern int cv_structures(int version, long seed, int dim, int large, int type, int minX, int minZ, int maxX, int maxZ, [Out] Position[] positions, int capacity);

    internal static IReadOnlyList<string> Versions => ProfileGenerator.Versions;
    private static readonly int[] Palette = Enumerable.Range(0, 256).Select(cv_biome_color).ToArray();

    private static int Cell(int block, int scale) => (int)Math.Floor((double)block / scale);

    private static int PixelCount(NativeMapRequest r)
    {
        if (r.Width is < 1 or > 2048 || r.Height is < 1 or > 2048 || r.Scale is not (1 or 4 or 16 or 64 or 256))
            throw new ArgumentOutOfRangeException(nameof(r), "地图尺寸或比例超出支持范围。");
        return checked(r.Width * r.Height);
    }

    private static int[]? TryGpu(NativeMapRequest r)
    {
        if (r.Layer is < 0 or > 6 || r.Dimension != 0 || r.Configured ||
            r.Scale is not (1 or 4) || PixelCount(r) < 4096) return null;
        var values = new int[PixelCount(r)];
        try
        {
            int x = Cell(r.X, r.Scale), z = Cell(r.Z, r.Scale);
            int status = r.Layer == 0
                ? mb_cuda_biomes(r.Engine, r.Seed, r.LargeFlag, r.Scale, x, z, r.Y,
                    r.Width, r.Height, values, values.Length)
                : mb_cuda_climate(r.Engine, r.Seed, r.LargeFlag, r.Layer, r.Scale, x, z, r.Y,
                    r.Width, r.Height, values, values.Length);
            return status == 0 ? values : null;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return null;
        }
    }

    internal static byte[] Render(NativeMapRequest r) => Render(r, false, out _);

    internal static byte[] Render(NativeMapRequest r, bool preferGpu, out bool usedGpu)
    {
        var pixels = new byte[4 * PixelCount(r)];
        var gpuValues = preferGpu ? TryGpu(r) : null;
        usedGpu = gpuValues != null;
        if ((r.HasNoise || r.HasSampling || usedGpu) && r.Layer != 0)
        {
            int[] values = gpuValues ?? ProfileGenerator.ClimateValues(r.Region, r.Layer);
            int min = cv_climate_extreme(r.Engine, r.Layer, 0), max = cv_climate_extreme(r.Engine, r.Layer, 1);
            for (int i = 0; i < values.Length; i++)
            {
                byte gray = (byte)(255 * Math.Clamp((values[i] - (double)min) / (max - min), 0, 1));
                pixels[4 * i] = pixels[4 * i + 1] = pixels[4 * i + 2] = gray;
                pixels[4 * i + 3] = 255;
            }
        }
        else if (r.Layer == 0 && (r.Configured || usedGpu))
        {
            int[] colors = Palette.Concat((r.BiomeOverrides ?? Array.Empty<BiomeOverride>()).Select(rule => rule.Rgb)).ToArray();
            if (r.HasTable)
                foreach (var entry in r.BiomeTable!.Biomes) colors[entry.Key] = entry.Value.Rgb;
            var ids = gpuValues ?? Biomes(r);
            for (int i = 0; i < ids.Length; i++)
            {
                int color = colors[ids[i]];
                pixels[4 * i] = (byte)color;
                pixels[4 * i + 1] = (byte)(color >> 8);
                pixels[4 * i + 2] = (byte)(color >> 16);
                pixels[4 * i + 3] = 255;
            }
        }
        else
        {
            Check(cv_render(r.Engine, r.Seed, r.Dimension, r.LargeFlag, r.Layer, r.Scale,
                Cell(r.X, r.Scale), Cell(r.Z, r.Scale), r.Y, r.Width, r.Height, pixels, pixels.Length));
        }
        return pixels;
    }

    internal static int[] Biomes(NativeMapRequest r) => ProfileGenerator.Biomes(r.Region);
    internal static int BiomeAt(NativeMapRequest r, int x, int z) => ProfileGenerator.BiomeAt(r.Region, x, z);
    internal static string BiomeName(NativeMapRequest r, int id) => ProfileGenerator.BiomeName(r.Region, id);
    internal static bool HasBiome(NativeMapRequest r, int id) => ProfileGenerator.HasBiome(r.Region, id);

    internal static string Sample(NativeMapRequest r, int x, int z)
    {
        string name = BiomeName(r, BiomeAt(r, x, z));
        if (r.Layer == 0) return name;
        int value = ProfileGenerator.ClimateValues(r.Region with { X = x, Z = z, Scale = 1,
            Width = 1, Height = 1 }, r.Layer)[0];
        return $"{name}  ·  {(value / 10000.0).ToString("0.0000", CultureInfo.InvariantCulture)}";
    }

    internal static IReadOnlyList<StructureType> StructureTypes(string generator, int dimension)
    {
        int version = ProfileGenerator.EngineId(generator);
        var items = new List<StructureType>();
        for (int i = 0; i < cv_structure_type_count(); i++)
        {
            var name = Marshal.PtrToStringUTF8(cv_structure_name(version, dimension, i));
            if (name != null) items.Add(new(i, name));
        }
        return items;
    }

    internal static IReadOnlyList<MapStructure> FindStructures(NativeMapRequest r, int type)
    {
        if (!r.StructuresEnabled) throw new InvalidOperationException("此版本配置未启用结构定位。");
        var name = Marshal.PtrToStringUTF8(cv_structure_name(r.Engine, r.Dimension, type))
            ?? throw new ArgumentException("此维度没有该结构。");
        int right = checked(r.X + r.Width * r.Scale - 1);
        int bottom = checked(r.Z + r.Height * r.Scale - 1);
        var positions = new Position[4096];
        int count = cv_structures(r.Engine, r.Seed, r.Dimension, r.LargeFlag, type,
            r.X, r.Z, right, bottom, positions, positions.Length);
        Check(count);
        if (count > positions.Length) throw new InvalidOperationException("视野内的结构超过 4096 个，请放大地图后重试。");
        var kind = new StructureType(type, name);
        return positions.Take(count).Select(p => new MapStructure(kind, p.X, p.Z)).ToArray();
    }

    private static void Check(int code)
    {
        if (code == -4) throw new InvalidOperationException("查询区域过大，请放大地图后重试。");
        if (code < 0) throw new InvalidOperationException($"生成器未能完成查询（{code}）。请检查所选图层、维度和坐标。");
    }
}
