using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Storage.Pickers;
using Windows.UI;
using WinRT.Interop;

namespace CubiomesViewer.WinUI;

public sealed partial class MainWindow
{
    private StructureType[] SelectedStructures() => StructureChoices.Children.OfType<CheckBox>()
        .Where(box => box.IsChecked == true).Select(box => (StructureType)box.Tag).ToArray();

    private static SolidColorBrush MarkerBrush(StructureType kind)
    {
        int rgb = kind.Style.Rgb;
        return new(Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
    }

    private void UpdateStructureChoices(IReadOnlyList<StructureType> choices)
    {
        var selected = SelectedStructures().ToHashSet();
        StructureChoices.Children.Clear();
        foreach (var kind in choices)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
            {
                Width = 12, Height = 12, Fill = MarkerBrush(kind),
                Stroke = new SolidColorBrush(Colors.Black), StrokeThickness = 1
            });
            row.Children.Add(new TextBlock { Text = kind.Style.Label });
            var box = new CheckBox { Content = row, Tag = kind, IsChecked = selected.Contains(kind) };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, kind.Style.Label);
            ToolTipService.SetToolTip(box, kind.Name);
            box.Click += ChangeStructures;
            StructureChoices.Children.Add(box);
        }
        StructureBox.IsEnabled = choices.Count > 0;
        UpdateStructureLabel();
    }

    private void UpdateStructureLabel()
    {
        var selected = SelectedStructures();
        StructureBox.Content = !StructureBox.IsEnabled ? "当前配置无结构定位" : selected.Length switch
        {
            0 => "显示结构",
            1 => $"结构 · {selected[0].Style.Label}",
            _ => $"结构 · 已选 {selected.Length} 种"
        };
    }

    private void ClearStructures(object sender, RoutedEventArgs e)
    {
        foreach (var box in StructureChoices.Children.OfType<CheckBox>()) box.IsChecked = false;
        ChangeStructures(sender, e);
    }

    private void ChangeStructures(object sender, RoutedEventArgs e)
    {
        UpdateStructureLabel();
        ScheduleRender();
    }

    private void DrawMarkers(NativeMapRequest request)
    {
        StructureOverlay.Children.Clear();
        double sx = Viewport.ActualWidth / (request.Width * request.Scale);
        double sz = Viewport.ActualHeight / (request.Height * request.Scale);
        foreach (var group in _markers.GroupBy(marker => marker.Kind))
        {
            var symbols = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var marker in group)
                symbols.Children.Add(new EllipseGeometry
                {
                    Center = new Point((marker.X - request.X + 0.5) * sx, (marker.Z - request.Z + 0.5) * sz),
                    RadiusX = 3.5, RadiusY = 3.5
                });
            StructureOverlay.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
            {
                Data = symbols, Fill = MarkerBrush(group.Key),
                Stroke = new SolidColorBrush(Colors.Black), StrokeThickness = 1
            });
        }
    }

    private async void OpenLocations(object sender, RoutedEventArgs e)
    {
        if (DisplayedRequest is not { } frame || _markers.Count == 0) return;
        try
        {
            var rows = StructureLayer.ByDistance(frame, _markers);
            var list = new ListView { MaxHeight = 340, SelectionMode = ListViewSelectionMode.Single };
            list.ItemsSource = rows.Take(500).Select(m =>
                $"{m.Name}    X {m.X}   Z {m.Z}    ·    {Math.Sqrt(m.DistanceSquared(frame.FocusX, frame.FocusZ)):N0} 方块").ToArray();
            list.SelectedIndex = 0;
            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(new TextBlock
            {
                Text = $"距中心 ({frame.FocusX}, {frame.FocusZ}) 由近到远，共 {rows.Length:N0} 处估算位置。" +
                    (rows.Length > 500 ? "显示最近 500 处，CSV 包含全部。" : ""),
                TextWrapping = TextWrapping.Wrap
            });
            panel.Children.Add(list);
            var dialog = new ContentDialog
            {
                XamlRoot = Content.XamlRoot, Title = "当前地图的结构", Content = panel,
                PrimaryButtonText = "定位", SecondaryButtonText = "导出 CSV", CloseButtonText = "关闭"
            };
            list.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = list.SelectedIndex >= 0;
            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary && list.SelectedIndex >= 0)
            {
                var target = rows[list.SelectedIndex];
                MoveCenter(target.X, target.Z);
            }
            else if (result == ContentDialogResult.Secondary)
            {
                var picker = new FileSavePicker { SuggestedFileName = $"structures-{frame.Seed}" };
                picker.FileTypeChoices.Add("CSV", new[] { ".csv" });
                InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));
                var file = await picker.PickSaveFileAsync();
                if (file == null) return;
                using var transaction = await file.OpenTransactedWriteAsync();
                transaction.Stream.Size = 0;
                using (var writer = new StreamWriter(transaction.Stream.AsStreamForWrite(), leaveOpen: true))
                    await Task.Run(() => StructureLayer.WriteCsv(writer, frame, rows));
                await transaction.CommitAsync();
                ShowMessage("已导出结构", $"{rows.Length:N0} 处 · {file.Path}", InfoBarSeverity.Success);
            }
        }
        catch (Exception ex) { ShowMessage("结构清单操作失败", ex.Message); }
    }
}
