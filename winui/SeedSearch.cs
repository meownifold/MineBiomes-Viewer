using Cubiomes.Profile;
using System.Diagnostics;
using System.Globalization;

namespace CubiomesViewer.WinUI;

internal sealed record BiomeCondition(int X, int Y, int Z, int BiomeId, bool Exclude)
{
    internal void Validate()
    {
        if (X is < -30_000_000 or > 30_000_000 || Z is < -30_000_000 or > 30_000_000 ||
            Y is < -2048 or > 2047 || BiomeId < 0)
            throw new ArgumentException("请选择群系。X 和 Z 应在 ±30,000,000 以内，Y 应在 −2048 至 2047 之间。");
    }
}

internal sealed record SeedMatches(long[] Seeds, int Tested, bool Stopped, bool UsedGpu)
{
    internal void WriteCsv(TextWriter writer)
    {
        writer.WriteLine("seed");
        foreach (long seed in Seeds)
            writer.WriteLine(seed.ToString(CultureInfo.InvariantCulture));
    }
}

internal static class SeedSearch
{
    internal const int Limit = 1_000_000;
    internal static long[] Range(long first, int count)
    {
        if (count is < 1 or > Limit || first > long.MaxValue - (count - 1L))
            throw new ArgumentException("请输入 1 至 1,000,000 个种子，且最后一个种子不能超过有符号 64 位整数范围。");
        var seeds = new long[count];
        for (int i = 0; i < seeds.Length; i++) seeds[i] = first + i;
        return seeds;
    }

    // Preserve order, duplicates and all 64 bits of signed or unsigned inputs.
    // Also accept the first column of the Qt spawn scanner's CSV.
    internal static long[] Parse(IEnumerable<string> lines)
    {
        var seeds = new List<long>();
        int lineNo = 0;
        foreach (string raw in lines)
        {
            ++lineNo;
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            int comma = line.IndexOf(',');
            string value = (comma < 0 ? line : line[..comma]).Trim();
            if (seeds.Count == 0 && value.Equals("seed", StringComparison.OrdinalIgnoreCase)) continue;
            if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long signed))
                seeds.Add(signed);
            else if (ulong.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong bits))
                seeds.Add(unchecked((long)bits));
            else throw new FormatException($"第 {lineNo} 行的首列不是有效的 64 位十进制种子。");
            if (seeds.Count > Limit) throw new FormatException("文件超过 1,000,000 个种子，请分批导入。");
        }
        if (seeds.Count == 0) throw new FormatException("文件中没有种子。");
        return seeds.ToArray();
    }

    internal static SeedMatches Run(NativeMapRequest map, long[] seeds, BiomeCondition[] conditions,
        IReadOnlyDictionary<int, int> canonicalIds, CancellationToken token, IProgress<int>? progress = null,
        bool preferGpu = false)
    {
        if (conditions.Length == 0) throw new ArgumentException("请选择至少一个群系条件。");
        foreach (var c in conditions) c.Validate();
        var rules = conditions.Distinct().ToArray();
        var matches = new List<long>();
        int tested = 0;
        int batch = map.Configured ? 16 : 128;
        int workers = Math.Clamp(Environment.ProcessorCount - 1, 1, 16);
        var timer = Stopwatch.StartNew();
        // Batches of a few hundred seeds are faster on the CPU. In a
        // multi-condition search a selective rule can shrink the next batch.
        const int gpuMinimum = 1024;
        bool gpuEnabled = preferGpu && !map.Configured && map.Dimension == 0;
        bool usedGpu = false;
        while (tested < seeds.Length && !token.IsCancellationRequested)
        {
            int size = Math.Min(gpuEnabled ? 65536 : workers * batch, seeds.Length - tested);
            long[] candidates = seeds[tested..(tested + size)];
            foreach (var rule in rules)
            {
                if (candidates.Length == 0 || token.IsCancellationRequested) break;
                int[]? ids = null;
                if (gpuEnabled && candidates.Length >= gpuMinimum)
                {
                    ids = NativeMap.TryGpuSeeds(map, candidates, rule.X, rule.Y, rule.Z);
                    if (ids == null) gpuEnabled = false;
                    else usedGpu = true;
                }
                // A driver failure, unsupported recipe or short final batch
                // re-evaluates all current candidates with the same CPU rule.
                ids ??= CpuIds(map, candidates, rule, batch, workers, token);
                if (token.IsCancellationRequested) break;
                int n = 0;
                for (int i = 0; i < candidates.Length; i++)
                {
                    int id = canonicalIds.GetValueOrDefault(ids[i], ids[i]);
                    if ((id == rule.BiomeId) != rule.Exclude) candidates[n++] = candidates[i];
                }
                if (n != candidates.Length) Array.Resize(ref candidates, n);
            }
            if (token.IsCancellationRequested) break;
            matches.AddRange(candidates);
            tested += size;
            if (timer.ElapsedMilliseconds >= 150)
            {
                progress?.Report(tested);
                timer.Restart();
            }
        }
        return new(matches.ToArray(), tested, tested != seeds.Length, usedGpu);
    }

    private static int[] CpuIds(NativeMapRequest map, long[] seeds, BiomeCondition rule,
        int batch, int workers, CancellationToken token)
    {
        var region = map.Region with { Y = rule.Y };
        if (seeds.Length <= batch) return ProfileGenerator.SeedBiomes(region, seeds, rule.X, rule.Z);
        int[] ids = new int[seeds.Length];
        var options = new ParallelOptions { MaxDegreeOfParallelism = workers };
        Parallel.For(0, (seeds.Length + batch - 1) / batch, options, (group, loop) =>
        {
            if (token.IsCancellationRequested) { loop.Stop(); return; }
            int from = group * batch;
            var slice = seeds[from..Math.Min(from + batch, seeds.Length)];
            ProfileGenerator.SeedBiomes(region, slice, rule.X, rule.Z).CopyTo(ids, from);
        });
        return ids;
    }
}
