using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace CubiomesViewer.WinUI;

public sealed partial class AnalysisDialog : ContentDialog
{
    private sealed record Choice(int Id, string Name)
    {
        public override string ToString() => Name;
    }
    internal sealed record Result(string Text, long Seed, int X, int Z, bool CanNavigate, int? Y = null)
    {
        public override string ToString() => Text;
    }
    private const int MaxResults = 500;
    private readonly NativeMapRequest frame;
    private readonly Choice[] biomeChoices;
    private readonly IReadOnlyList<StructureType> structureChoices;
    private readonly Dictionary<int, int> canonicalIds;
    private IReadOnlyList<Result> resultRows = Array.Empty<Result>();
    private CancellationTokenSource? work;
    private int[]? biomeMap;
    private bool closed;
    internal Result? Selection => Results.SelectedIndex >= 0 && Results.SelectedIndex < resultRows.Count
        ? resultRows[Results.SelectedIndex] : null;

    internal AnalysisDialog(NativeMapRequest frame, string version, nint owner, bool preferGpu)
    {
        this.frame = frame;
        this.owner = owner;
        this.preferGpu = preferGpu;
        InitializeComponent();
        MapSummary.Text = $"{version}  ·  种子 {frame.Seed}  ·  Y {frame.Y}  ·  {frame.Scale} 方块/采样";
        SearchX.Text = frame.FocusX.ToString();
        SearchY.Text = frame.Y.ToString();
        SearchZ.Text = frame.FocusZ.ToString();
        FirstSeed.Text = frame.Seed.ToString();
        var customCount = frame.HasRules ? frame.BiomeOverrides!.Count : 0;
        var names = Enumerable.Range(0, 256 + customCount)
            .Where(id => NativeMap.HasBiome(frame, id))
            .Select(id => new Choice(id, NativeMap.BiomeName(frame, id)))
            .GroupBy(item => item.Name.Contains(':') ? item.Name : "minecraft:" + item.Name).ToList();
        canonicalIds = names.SelectMany(group => group.Select(item => (item.Id, Canonical: group.First().Id)))
            .ToDictionary(item => item.Id, item => item.Canonical);
        biomeChoices = names.Select(group => group.First()).OrderBy(item => item.Name, StringComparer.Ordinal).ToArray();
        Biome.ItemsSource = biomeChoices.Select(item => item.Name).ToArray();
        if (biomeChoices.Length > 0) Biome.SelectedIndex = Math.Max(0, Array.FindIndex(biomeChoices, item => item.Name == "plains"));
        structureChoices = frame.StructuresEnabled ? NativeMap.StructureTypes(frame.Generator, frame.Dimension) : Array.Empty<StructureType>();
        Structure.ItemsSource = structureChoices.Select(item => item.Style.Label).ToArray();
        if (Structure.Items.Count != 0) Structure.SelectedIndex = 0;
    }

    private async void StartAnalysis(object sender, RoutedEventArgs e)
    {
        Form.Width = Math.Clamp(XamlRoot.Size.Width - 100, 300, 480);
        await Calculate();
    }
    private async void RunClick(object sender, RoutedEventArgs e) => await Calculate();
    private void CancelClick(object sender, RoutedEventArgs e) => work?.Cancel();
    private void StopWork(ContentDialog sender, ContentDialogClosedEventArgs args) { closed = true; work?.Cancel(); }
    private void SelectResult(object sender, SelectionChangedEventArgs e) => IsPrimaryButtonEnabled = Selection?.CanNavigate == true;

    private void ModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SeedOptions == null) return;
        int mode = Mode.SelectedIndex;
        SeedOptions.Visibility = mode == 2 ? Visibility.Visible : Visibility.Collapsed;
        Biome.Visibility = mode is 1 or 2 ? Visibility.Visible : Visibility.Collapsed;
        Structure.Visibility = mode == 3 ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = mode == 3 && !frame.StructuresEnabled ? "此版本配置未启用结构定位。" : "";
        RunButton.IsEnabled = mode != 3 || Structure.SelectedItem != null;
        ClearResults();
    }

    private async Task Calculate()
    {
        if (work != null || closed) return;
        int mode = Mode.SelectedIndex;
        int id = Biome.SelectedIndex >= 0 ? biomeChoices[Biome.SelectedIndex].Id : -1;
        int type = Structure.SelectedIndex >= 0 ? structureChoices[Structure.SelectedIndex].Id : -1;
        long[]? seeds = null;
        BiomeCondition[]? rules = null;
        if (mode == 2)
        {
            try
            {
                rules = pinned.Append(ReadCondition()).ToArray();
                seeds = ReadSeeds();
            }
            catch (ArgumentException ex) { Status.Text = ex.Message; return; }
        }
        using var cts = new CancellationTokenSource();
        work = cts;
        SetInputsEnabled(false);
        CancelButton.Visibility = Working.Visibility = Visibility.Visible;
        Status.Text = "正在计算…";
        ClearResults();
        Working.IsIndeterminate = mode != 2;
        Working.Value = 0;
        Working.Maximum = seeds?.Length ?? 1;
        try
        {
            if (seeds != null && rules != null)
            {
                await SearchAsync(seeds, rules, cts.Token);
                if (closed) return;
            }
            else
            {
                var output = await Task.Run(() => Compute(mode, id, type, cts.Token), cts.Token);
                if (closed) return;
                cts.Token.ThrowIfCancellationRequested();
                resultRows = output.Rows;
                Status.Text = output.Summary;
            }
            Results.ItemsSource = resultRows.Select(row => row.Text).ToArray();
        }
        catch (OperationCanceledException) { if (!closed) Status.Text = "已停止。"; }
        catch (Exception ex) { if (!closed) Status.Text = ex.Message; }
        finally
        {
            work = null;
            if (!closed)
            {
                SetInputsEnabled(true);
                CancelButton.Visibility = Working.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void SetInputsEnabled(bool enabled)
    {
        Mode.IsEnabled = RunButton.IsEnabled = Biome.IsEnabled = Structure.IsEnabled = enabled;
        SeedOptions.IsEnabled = enabled;
    }

    private (List<Result> Rows, string Summary) Compute(int mode, int id, int type,
        CancellationToken token)
    {
        var rows = new List<Result>();
        if (mode == 3)
        {
            var structures = NativeMap.FindStructures(frame, type);
            foreach (var s in StructureLayer.ByDistance(frame, structures))
                rows.Add(new($"{s.Name}  ·  X {s.X}, Z {s.Z}", frame.Seed, s.X, s.Z, true));
            return (rows, $"找到 {rows.Count:N0} 处结构。");
        }
        biomeMap ??= NativeMap.Biomes(frame);
        token.ThrowIfCancellationRequested();
        if (mode == 0)
        {
            var counts = new Dictionary<int, int>();
            foreach (int biome in biomeMap)
            {
                int key = canonicalIds.GetValueOrDefault(biome, biome);
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
            foreach (var group in counts.OrderByDescending(g => g.Value))
                rows.Add(new($"{NativeMap.BiomeName(frame, group.Key)}  ·  {group.Value:N0}  ({(double)group.Value / biomeMap.Length:P1})",
                    frame.Seed, 0, 0, false));
            return (rows, $"{biomeMap.Length:N0} 个采样点，{rows.Count} 种生物群系。");
        }
        int hits = 0;
        for (int index = 0; index < biomeMap.Length; index++)
        {
            if ((index & 4095) == 0) token.ThrowIfCancellationRequested();
            if (canonicalIds.GetValueOrDefault(biomeMap[index], biomeMap[index]) != id) continue;
            hits++;
            if (rows.Count >= MaxResults) continue;
            int px = frame.X + index % frame.Width * frame.Scale;
            int pz = frame.Z + index / frame.Width * frame.Scale;
            rows.Add(new($"X {px}, Z {pz}", frame.Seed, px, pz, true));
        }
        return (rows, $"按当前地图比例找到 {hits:N0} 个匹配采样点，列出 {rows.Count:N0} 个。");
    }
}
