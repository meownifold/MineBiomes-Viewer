using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace CubiomesViewer.WinUI;

public sealed partial class MainWindow
{
    private void GridChanged(object sender, RoutedEventArgs e)
    {
        if (DisplayedRequest != null) DrawGrid(DisplayedRequest);
    }

    private void DrawGrid(NativeMapRequest request)
    {
        GridOverlay.Children.Clear();
        if (GridButton.IsChecked != true) return;
        double w = Viewport.ActualWidth, h = Viewport.ActualHeight;
        if (w <= 0 || h <= 0) return;
        double sx = w / (request.Width * request.Scale);
        double sz = h / (request.Height * request.Scale);
        int step = 16;
        while (step * Math.Min(sx, sz) < 14) step *= 2;
        int major = step;
        while (major * Math.Min(sx, sz) < 100) major *= 2;

        var fine = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255));
        var bold = new SolidColorBrush(Color.FromArgb(155, 255, 255, 255));
        var labelBackground = new SolidColorBrush(Color.FromArgb(190, 20, 24, 30));
        var labelText = new SolidColorBrush(Colors.White);

        void Axis(bool vertical, int origin, double scale, double length)
        {
            int first = (int)Math.Ceiling((double)origin / step) * step;
            for (int v = first; v <= origin + length / scale; v += step)
            {
                double offset = Math.Floor((v - origin) * scale) + 0.5;
                bool isMajor = v % major == 0;
                GridOverlay.Children.Add(new Line
                {
                    X1 = vertical ? offset : 0, X2 = vertical ? offset : w,
                    Y1 = vertical ? 0 : offset, Y2 = vertical ? h : offset,
                    StrokeThickness = 1, Stroke = isMajor ? bold : fine
                });
                if (!isMajor || (vertical ? offset > w - 190 : offset < 32 || offset > h - 30)) continue;
                var tag = new Border
                {
                    Background = labelBackground, Padding = new Thickness(4, 1, 4, 1),
                    CornerRadius = new CornerRadius(3),
                    Child = new TextBlock
                    {
                        Text = (vertical ? "X " : "Z ") + Format(v),
                        Foreground = labelText, FontSize = 11
                    }
                };
                Canvas.SetLeft(tag, vertical ? offset + 3 : 4);
                Canvas.SetTop(tag, vertical ? 4 : offset + 3);
                GridOverlay.Children.Add(tag);
            }
        }

        GridOverlay.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, w, h) };
        Axis(true, request.X, sx, w);
        Axis(false, request.Z, sz, h);
    }
}
