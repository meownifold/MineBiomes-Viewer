using System.Reflection;
using System.Runtime.InteropServices;
using CubiomesViewer.WinUI;
using Cubiomes.Profile;

if (args.Length is < 1 or > 2 || args.Length == 2 && args[1] != "--gpu")
    throw new ArgumentException("Pass the published Windows x64 directory and optionally --gpu.");
var root = Path.GetFullPath(args[0]);
var dll = Path.Combine(root, "CubiomesProfile.dll");
var requireGpu = args.Length == 2;
var gpuDll = Path.Combine(root, "MineBiomesCUDA.dll");
foreach (var assembly in new[] { Assembly.GetExecutingAssembly(), typeof(ProfileGenerator).Assembly })
    NativeLibrary.SetDllImportResolver(assembly, (name, _, _) => name switch
    {
        "CubiomesProfile" => NativeLibrary.Load(dll),
        "MineBiomesCUDA" when requireGpu => NativeLibrary.Load(gpuDll),
        _ => IntPtr.Zero
    });
var catalog = ProfileCatalog.Load(NativeMap.Versions, Path.Combine(root, "Profiles", "examples"));
Check(catalog.Diagnostics.Count == 0, string.Join(Environment.NewLine, catalog.Diagnostics));

NativeMapRequest Map(string id)
{
    var p = catalog.Profiles.Single(v => v.Id == id);
    return NativeMapRequest.FromProfile(p, -3829811542736183482, 0, 0, 68148, 80990, 77, 1, 76, 83);
}

static void Check(bool ok, string what)
{
    if (!ok) throw new InvalidDataException(what);
}

var original = Map("26.2");
CheckStructureLayers(original with { X = -2048, Z = -2048, Y = -64, Scale = 4,
    Width = 1024, Height = 1024, FocusX = 0, FocusZ = 0, Seed = 3 });

static void CheckStructureLayers(NativeMapRequest frame)
{
    var types = NativeMap.StructureTypes(frame.Generator, 0);
    var village = types.Single(t => t.Name == "village");
    var portal = types.Single(t => t.Name == "ruined_portal");
    Check(village.Style.Rgb != portal.Style.Rgb, "Structure colours");
    var layer = StructureLayer.Find(frame, new[] { village, portal, village }, CancellationToken.None);
    var reference = NativeMap.FindStructures(frame, village.Id).Concat(NativeMap.FindStructures(frame, portal.Id));
    Check(layer.Warnings.Count == 0 && layer.Markers.SequenceEqual(reference) &&
        layer.Markers.Select(m => m.Kind).Distinct().Count() == 2, "Multi-structure query");
    var far = new MapStructure(portal, 29_999_997, -29_999_999);
    var close = new MapStructure(village, 29_999_999, -29_999_999);
    var opposite = new MapStructure(portal, -29_999_999, 29_999_999);
    var markers = new[] { opposite, far, close };
    var edge = frame with { FocusX = close.X, FocusZ = close.Z, Width = 2, Height = 2,
        Scale = 1, X = close.X - 1, Z = close.Z, Seed = long.MinValue };
    Check(StructureLayer.ByDistance(edge, markers).SequenceEqual(new[] { close, far, opposite }) &&
        StructureLayer.HitTest(markers, close.X, close.Z, 6) == close &&
        StructureLayer.HitTest(markers, 0, 0, 6) == null, "Structure distances at world limits");
    byte[] pixels = Enumerable.Repeat((byte)255, 16).ToArray();
    close.Paint(pixels, edge);
    Check(BitConverter.ToInt32(pixels, 4) == (village.Style.Rgb | unchecked((int)0xff000000)), "Marker in corner");
    using var csv = new StringWriter();
    StructureLayer.WriteCsv(csv, edge, markers);
    Check(csv.ToString().Contains("-9223372036854775808,0,village,29999999,-29999999,29999999,-29999999,0.00") &&
        csv.ToString().Count(c => c == '\n') == 4, "Structure CSV precision");
    var partial = StructureLayer.Find(frame with { Scale = 16 },
        new[] { types.Single(t => t.Name == "mineshaft"), village }, CancellationToken.None);
    Check(partial.Warnings.Count == 1 && partial.Markers.Count > 0 && partial.Markers.All(m => m.Kind == village),
        "One oversized query should not hide other markers");
    Console.WriteLine($"Multi-structure map, CSV and hit tests passed ({layer.Markers.Count} locations).");
}
var alias = Map("compatible-release-example");
Check(NativeMap.Render(alias).SequenceEqual(NativeMap.Render(original)), "Alias differs from its base.");
var noise = Map("temperature-octaves-example") with { Layer = 1, Scale = 4 };
var oldNoise = NativeMap.Render(original with { Layer = 1, Scale = 4 });
var newNoise = NativeMap.Render(noise);
Check(!oldNoise.SequenceEqual(newNoise), "Configured temperature field did not change.");
var builtInOctave = noise.NoiseParameters![0] with { FirstOctave = -10 };
Check(oldNoise.SequenceEqual(NativeMap.Render(noise with { NoiseParameters = new[] { builtInOctave } })),
    "Vanilla parameters in JSON did not reproduce the native temperature field.");

var fromTable = catalog.Profiles.Single(p => p.BiomeTable != null);
var adapted = Map(fromTable.Id);
Check(adapted.Generator == "26.2", "The table example must start with the older noise generator.");
var newer = Map("26.3");
var releaseProfile = Map("26.3-release-example");
Check(releaseProfile.Sampling == ClimateSampling.Vanilla26_3 && releaseProfile.BiomeTableVersion == "26.3",
    "Viewer must preserve both the configured sampler and classifier.");
// The older external btree263 example uses Snapshot 1 with the 26.2 sampler.
// Only the release profile should match the final 26.3 generator.
Check(!NativeMap.Biomes(adapted with { Scale = 4 }).SequenceEqual(NativeMap.Biomes(newer with { Scale = 4 })),
    "The snapshot and final tables lost their distinguishing fixture.");
foreach (int scale in new[] { 1, 4, 16, 64, 256 })
{
    var a = releaseProfile with { Scale = scale };
    var b = newer with { Scale = scale };
    Check(NativeMap.Biomes(a).SequenceEqual(NativeMap.Biomes(b)), $"Imported biome IDs differ at scale {scale}.");
    Check(NativeMap.Render(a).SequenceEqual(NativeMap.Render(b)), $"Imported biome palette differs at scale {scale}.");
    for (int layer = 1; layer <= 6; layer++)
        Check(NativeMap.Render(a with { Layer = layer }).SequenceEqual(NativeMap.Render(b with { Layer = layer })),
            $"Configured climate layer {layer} differs at scale {scale}.");
}
var exactProfiles = ReleaseCatalog.OverworldProfiles();
foreach (int scale in new[] { 1, 4, 16, 64, 256 })
foreach (int width in new[] { 1, 73, 1013, 1024 })
foreach (int center in new[] { -30_000_000, -256, -65, -64, -1, 0, 1, 64, 30_000_000 })
{
    int origin = NativeMapRequest.ViewOrigin(center, width, scale);
    Check(origin % scale == 0 && origin >= -30_000_000 && origin + width * scale - 1 <= 30_000_000,
        "Viewport crossed world border");
    if (Math.Abs(center) <= 256)
        Check(origin + (width/2) * scale == Math.Floor((double)center / scale) * scale, "Misaligned center");
}
Check(exactProfiles.Count == 85, "Missing official releases");
foreach (var profile in exactProfiles)
{
    var request = NativeMapRequest.FromProfile(profile, 8675309, 0, 0, 1472, 352, 0, 1, 1, 1);
    var expected = ProfileRegion.FromRelease(profile.ExactRelease!, request.Seed, 1472, 352, blockY: 0);
    Check(request.Engine == expected.Engine && NativeMap.Biomes(request).Single() == ProfileGenerator.BiomeAt(expected, 1472, 352),
        $"Exact release routing for {profile.Id}");
    if (requireGpu && profile.SupportsClimate)
    {
        foreach (var (x, y, z, scale) in new[] { (1441, 0, 321, 1), (-29999900, -64, 29999000, 4) })
        for (int layer = 0; layer <= 6; ++layer)
        {
            var map = request with { X = x, Y = y, Z = z, Scale = scale, Width = 73, Height = 65, Layer = layer };
            var gpu = NativeMap.Render(map, true, out bool usedGpu);
            Check(usedGpu && gpu.SequenceEqual(NativeMap.Render(map)), $"CUDA frame {profile.Id} scale {scale} layer {layer}");
        }
    }
}
var ice = Map("26.4") with { X = 1472, Y = 0, Z = 352, Seed = 8675309 };
Check(NativeMap.Sample(ice, ice.X, ice.Z) == "ice_caves" && !ice.StructuresEnabled, "26.4 normal Overworld");
Check(NativeMap.BiomeAt(adapted, 68148, 80990) == 188, "Failed to locate the 26.3 dappled forest.");
Check(NativeMap.Sample(adapted, 68148, 80990).EndsWith("dappled_forest", StringComparison.Ordinal),
    "Point inspection did not resolve external biome metadata.");
var rules = Map("climate-rules-example");
var all = rules.BiomeOverrides![0] with { Bounds = Enumerable.Repeat(new[] { int.MinValue, int.MaxValue }, 6).SelectMany(v => v).ToArray() };
var covered = adapted with { BiomeOverrides = new[] { all }, NoiseParameters = noise.NoiseParameters };
foreach (var r in new[] { covered, adapted, releaseProfile, noise, ice with { Scale = 16 } })
{
    var cpuOnly = NativeMap.Render(r, true, out bool usedGpu);
    Check(!usedGpu && cpuOnly.SequenceEqual(NativeMap.Render(r)), "Invalid acceleration of custom/preview query");
}
foreach (var r in new[] { covered, adapted, releaseProfile, noise, ice, newer, original })
{
    long[] seeds = [0, -1, 8675309, long.MinValue, long.MaxValue];
    var batch = ProfileGenerator.SeedBiomes(r.Region, seeds, r.X, r.Z);
    Check(batch.SequenceEqual(seeds.Select(s => NativeMap.BiomeAt(r with { Seed = s }, r.X, r.Z))),
        "Search results disagree with map inspection");
}
Check(NativeMap.Biomes(covered).All(id => id == 256), "Combined profile did not honor the climate override.");
var lookup = new Dictionary<int, int>();
long[] inputs = SeedSearch.Parse(["# order", "seed,spawn_x", "0,0", "18446744073709551615,0",
    "8675309", "-9223372036854775808", "9223372036854775807", "8675309"]);
Check(inputs.SequenceEqual(new long[] {0, -1, 8675309, long.MinValue, long.MaxValue, 8675309}), "64-bit seed import");
try { SeedSearch.Parse(["12", "??"]); throw new InvalidDataException("Missing import error"); }
catch (FormatException ex) { Check(ex.Message.Contains("2"), "Import error line"); }
try { SeedSearch.Range(long.MaxValue, 2); throw new InvalidDataException("Unchecked seed overflow"); }
catch (ArgumentException) { }
foreach (var profile in exactProfiles)
{
    var m = NativeMapRequest.FromProfile(profile, 8675309, 0, 0, 1472, 352, 0, 1, 1, 1);
    var a = new BiomeCondition(1472, 0, 352, NativeMap.BiomeAt(m, 1472, 352), false);
    var b = new BiomeCondition(-29999980, -64, 29999980,
        NativeMap.BiomeAt(m with { Seed = 0, Y = -64 }, -29999980, 29999980), true);
    var climate = ProfileGenerator.ClimateAt(m.Region with { Y = b.Y }, b.X, b.Z);
    Check(profile.SupportsClimate ? climate != null && climate.SequenceEqual(
        ProfileGenerator.Climate6(profile.ExactRelease!, m.Seed, b.X, b.Y, b.Z)) : climate == null,
        $"Point climate for {profile.Id}");
    var expected = inputs.Where(seed => NativeMap.BiomeAt(m with { Seed = seed }, a.X, a.Z) == a.BiomeId &&
        NativeMap.BiomeAt(m with { Seed = seed, Y = b.Y }, b.X, b.Z) != b.BiomeId);
    var search = SeedSearch.Run(m, inputs, [a, b, a], lookup, CancellationToken.None);
    Check(!search.Stopped && search.Tested == inputs.Length && search.Seeds.SequenceEqual(expected),
        $"Compound seed query disagrees with exact point reads for {profile.Id}");
}
var series = SeedSearch.Range(-1024, 2053);
var allHits = SeedSearch.Run(ice, series, [new(1472, 0, 352, 255, true)], lookup, CancellationToken.None);
using var csv = new StringWriter();
allHits.WriteCsv(csv);
Check(allHits.Seeds.Length == series.Length && SeedSearch.Parse(csv.ToString().Split('\n')).SequenceEqual(series),
    "Seed CSV must include matches beyond the first page, in input order");
var stopped = SeedSearch.Run(ice, series, [new(1472, 0, 352, 1, true)], lookup, new CancellationToken(true));
Check(stopped.Stopped && stopped.Tested == 0 && stopped.Seeds.Length == 0, "Cancellation returned untested seeds");
var many = SeedSearch.Range(-32_768, 65_539);
var conditions = new BiomeCondition[] { new(-29_999_980, -64, 29_999_980, 1, true), new(1472, 0, 352, 1, false) };
var reference = SeedSearch.Run(ice, many, conditions, lookup, CancellationToken.None);
var accelerated = SeedSearch.Run(ice, many, conditions, lookup, CancellationToken.None, preferGpu: true);
Check(accelerated.UsedGpu == requireGpu && accelerated.Tested == many.Length &&
    reference.Seeds.Length > 0 && accelerated.Seeds.SequenceEqual(reference.Seeds),
    "CUDA search did not match CPU across the batch boundary or missed a fallback");
Check(NativeMap.TryGpuSeeds(covered, series, 0, 0, 0) == null, "Custom seed search should use the CPU");
var pixels = NativeMap.Render(covered);
Check(pixels[0] == (byte)all.Rgb && pixels[1] == (byte)(all.Rgb >> 8) &&
    pixels[2] == (byte)(all.Rgb >> 16) && pixels[3] == 255, "Unexpected rule color in BGRA.");
Console.WriteLine($"PASS: {NativeMap.Versions.Count} engines, {exactProfiles.Count} releases, CUDA required={requireGpu}, JSON rules, palettes, search and point inspection.");
