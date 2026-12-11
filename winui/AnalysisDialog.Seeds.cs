using Microsoft.UI.Xaml;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace CubiomesViewer.WinUI;

public sealed partial class AnalysisDialog
{
    private readonly nint owner;
    private readonly bool preferGpu;
    private readonly List<BiomeCondition> pinned = new();
    private long[]? imported;
    private SeedMatches? lastSearch;

    private void ClearResults()
    {
        EditButton.Visibility = QuerySummary.Visibility = Visibility.Collapsed;
        RunButton.Visibility = Visibility.Visible;
        lastSearch = null;
        resultRows = Array.Empty<Result>();
        Results.ItemsSource = null;
        IsPrimaryButtonEnabled = false;
        ExportButton.Visibility = Visibility.Collapsed;
    }

    private void EditConditions(object sender, RoutedEventArgs e)
    {
        ClearResults();
        SeedOptions.Visibility = Biome.Visibility = Visibility.Visible;
        Status.Text = "";
        SearchX.Focus(FocusState.Programmatic);
    }

    private BiomeCondition ReadCondition()
    {
        if (Biome.SelectedIndex < 0 || !int.TryParse(SearchX.Text, out int x) ||
            !int.TryParse(SearchY.Text, out int y) || !int.TryParse(SearchZ.Text, out int z))
            throw new ArgumentException("请选择生物群系并输入有效的方块坐标。");
        var rule = new BiomeCondition(x, y, z, biomeChoices[Biome.SelectedIndex].Id, Exclude.IsChecked == true);
        rule.Validate();
        return rule;
    }

    private void RefreshConditions()
    {
        ClearResults();
        Conditions.ItemsSource = pinned.Select(c =>
            $"({c.X}, {c.Y}, {c.Z})  ·  {(c.Exclude ? "排除" : "要求")} {NativeMap.BiomeName(frame, c.BiomeId)}").ToArray();
        Conditions.Visibility = pinned.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = $"已保留 {pinned.Count} 个条件。相同的条件只检查一次。";
    }

    private void PinCondition(object sender, RoutedEventArgs e)
    {
        try
        {
            var rule = ReadCondition();
            if (!pinned.Contains(rule)) pinned.Add(rule);
            RefreshConditions();
        }
        catch (ArgumentException ex) { Status.Text = ex.Message; }
    }

    private void RemoveCondition(object sender, RoutedEventArgs e)
    {
        if (Conditions.SelectedIndex < 0) return;
        pinned.RemoveAt(Conditions.SelectedIndex);
        RefreshConditions();
    }

    private async void ImportSeeds(object sender, RoutedEventArgs e)
    {
        SetInputsEnabled(false);
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".txt");
            picker.FileTypeFilter.Add(".csv");
            InitializeWithWindow.Initialize(picker, owner);
            var file = await picker.PickSingleFileAsync();
            if (file == null || closed) return;
            string path = file.Path;
            var seeds = await Task.Run(() => SeedSearch.Parse(File.ReadLines(path)));
            if (closed) return;
            imported = seeds;
            ClearResults();
            SeedFile.Text = $"{file.Name}  ·  {seeds.Length:N0} 个种子";
            SeedFile.Visibility = UseRange.Visibility = Visibility.Visible;
            RangeInputs.Visibility = Visibility.Collapsed;
            Status.Text = "将按文件顺序筛选种子。";
        }
        catch (Exception ex) { if (!closed) Status.Text = ex.Message; }
        finally { if (!closed) SetInputsEnabled(true); }
    }

    private void ClearSeeds(object sender, RoutedEventArgs e)
    {
        imported = null;
        SeedFile.Visibility = UseRange.Visibility = Visibility.Collapsed;
        RangeInputs.Visibility = Visibility.Visible;
        ClearResults();
        Status.Text = "";
    }

    private async void ExportSeeds(object sender, RoutedEventArgs e)
    {
        if (lastSearch is not { } matches) return;
        ExportButton.IsEnabled = false;
        try
        {
            var picker = new FileSavePicker { SuggestedFileName = $"matching-seeds-{frame.Seed}" };
            picker.FileTypeChoices.Add("CSV", new[] { ".csv" });
            InitializeWithWindow.Initialize(picker, owner);
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;
            string path = file.Path;
            await Task.Run(() =>
            {
                using var writer = new StreamWriter(path);
                matches.WriteCsv(writer);
            });
            if (!closed && lastSearch == matches)
                Status.Text = $"已导出 {matches.Seeds.Length:N0} 个匹配种子至 {file.Name}。";
        }
        catch (Exception ex) { if (!closed) Status.Text = ex.Message; }
        finally { if (!closed) ExportButton.IsEnabled = true; }
    }

    private long[] ReadSeeds()
    {
        if (imported != null) return imported;
        if (!long.TryParse(FirstSeed.Text, out long start) || !int.TryParse(SeedCount.Text, out int length))
            throw new ArgumentException("请输入有效的有符号 64 位起始种子和检查数量。");
        return SeedSearch.Range(start, length);
    }

    private async Task SearchAsync(long[] seeds, BiomeCondition[] rules, CancellationToken token)
    {
        var progress = new Progress<int>(tested =>
        {
            if (!closed && work?.Token == token)
            {
                Working.Value = tested;
                Status.Text = $"已检查 {tested:N0} / {seeds.Length:N0} 个种子…";
            }
        });
        var matches = await Task.Run(() => SeedSearch.Run(frame, seeds, rules, canonicalIds, token, progress, preferGpu));
        if (closed) return;
        lastSearch = matches;
        var anchor = rules[^1];
        QuerySummary.Text = $"共 {rules.Distinct().Count()} 个条件  ·  " +
            $"({anchor.X}, {anchor.Y}, {anchor.Z})  {(anchor.Exclude ? "排除" : "要求")} {Biome.SelectedItem}";
        SeedOptions.Visibility = Biome.Visibility = RunButton.Visibility = Visibility.Collapsed;
        EditButton.Visibility = QuerySummary.Visibility = Visibility.Visible;
        resultRows = matches.Seeds.Take(MaxResults).Select(seed =>
            new Result($"{seed}", seed, anchor.X, anchor.Z, true, anchor.Y)).ToArray();
        ExportButton.Visibility = matches.Seeds.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = (matches.UsedGpu ? "CUDA  ·  " : "CPU  ·  ") + (matches.Stopped ? "已停止。" : "") +
            $"已检查 {matches.Tested:N0} 个种子，匹配 {matches.Seeds.Length:N0} 个，显示 {resultRows.Count:N0} 个。";
    }
}
