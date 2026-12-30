// SPDX-License-Identifier: MPL-2.0
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace STPuzzle;

public sealed class BoardView : FrameworkElement
{
    static readonly Typeface Font = new("Segoe UI Bold");
    static readonly Brush DarkInk = Paint("162038");
    static Brush Paint(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + hex));
        b.Freeze();
        return b;
    }
    static readonly Brush[][] palettes = new[] {
        "FF906E FF5252 FFD54F FFA726 A5D6A7 81C784 81D4FA 64B5F6 7986CB 5C6DC0 B39DDB 9575CD BCAAA4 8D6E63 979797 2F2F2F FFFFFF E6E6E6 D7E3FF",
        "3965D9", "007F72"
    }.Select(s => s.Split(' ').Select(Paint).ToArray()).ToArray();
    public int Palette { get; set; }
    public event Action<int>? Pressed;
    int[] cells = [];
    int n, rows, moving = -1, from;
    double pitch, left, top, lastSize, dpi, duration;
    readonly Dictionary<int, FormattedText> labels = new();
    readonly Stopwatch clock = new();

    public void Show(int[] next, int size, double ms = 0)
    {
        Stop();
        if (ms > 0 && n == size && cells.Length == next.Length)
        {
            int dest = Array.IndexOf(cells, 0);
            from = Array.IndexOf(next, 0);
            if (dest != from && next[dest] == cells[from])
            {
                moving = dest; duration = ms; clock.Restart();
                CompositionTarget.Rendering += Tick;
            }
        }
        cells = next; n = size; rows = cells.Length / n;
        InvalidateVisual();
    }
    void Stop()
    {
        if (moving < 0) return;
        moving = -1;
        CompositionTarget.Rendering -= Tick;
    }
    void Tick(object? sender, EventArgs e)
    {
        if (clock.Elapsed.TotalMilliseconds >= duration) Stop();
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        if (n == 0) return;
        pitch = Math.Min(ActualHeight / rows, ActualWidth / n);
        double gap = Math.Clamp(pitch * .054, 3, 7), size = pitch - gap;
        if (size < 1) return;
        left = (ActualWidth - pitch * n) / 2; top = (ActualHeight - pitch * rows) / 2;
        double scale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (lastSize != size || dpi != scale) { labels.Clear(); lastSize = size; dpi = scale; }
        var soft = (Brush)FindResource("Soft");
        var colors = palettes[Palette];
        double rad = Math.Min(15, size * .15);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        for (int i = 0; i < cells.Length; i++)
        {
            int v = cells[i], r = (v - 1) / n, c = (v - 1) % n;
            int group = Palette == 0 ? (2 * Math.Min(r, c) + (r > c ? 1 : 0)) % colors.Length : 0;
            double x = left + i % n * pitch + gap / 2, y = top + i / n * pitch + gap / 2;
            if (moving == i)
            {
                double z = Math.Pow(Math.Max(0, 1 - clock.Elapsed.TotalMilliseconds / duration), 3);
                x += (from % n - i % n) * pitch * z; y += (from / n - i / n) * pitch * z;
            }
            if (v == 0 && moving >= 0) continue;
            dc.DrawRoundedRectangle(v == 0 ? soft : colors[group], null, new Rect(x, y, size, size), rad, rad);
            if (v == 0) continue;
            if (!labels.TryGetValue(v, out var t))
            {
                var ink = Palette != 0 || group is 8 or 9 or 11 or 13 or 15 ? Brushes.White : DarkInk;
                labels[v] = t = new FormattedText(v.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Font, size * Math.Min(.49, 1.28 / v.ToString().Length), ink, dpi);
            }
            dc.DrawText(t, new Point(x + (size - t.Width) / 2, y + (size - t.Height) / 2 - size * .021));
        }
    }
    int At(Point p)
    {
        if (pitch <= 0 || p.X < left || p.Y < top) return -1;
        int x = (int)((p.X - left) / pitch), y = (int)((p.Y - top) / pitch), z = Array.IndexOf(cells, 0);
        return x < n && y < rows && Math.Abs(z / n - y) + Math.Abs(z % n - x) == 1 ? y * n + x : -1;
    }
    protected override void OnMouseMove(MouseEventArgs e) => Cursor = At(e.GetPosition(this)) >= 0 ? Cursors.Hand : Cursors.Arrow;
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        int i = At(e.GetPosition(this)); if (i >= 0) Pressed?.Invoke(i);
    }
}


public sealed class MoveView : FrameworkElement
{
    const int H = 36;
    int columns = 8, mode = -1, current = -1;
    string path = "";
    double start, height;
    readonly List<(int end, string label)> tokens = [];
    public event Action<int>? Pressed;
    public double RowTop => Math.Max(0, current) / columns * H;
    public void Viewport(double offset, double viewHeight)
    {
        start = offset; height = viewHeight; InvalidateVisual();
    }
    public void Show(string data, int index, int format = 0)
    {
        if (path != data || mode != format)
        {
            path = data; mode = format;
            tokens.Clear();
            for (int i = 0; i < path.Length;)
            {
                char d = path[i]; int j = ++i;
                if (mode == 0) while (i < path.Length && path[i] == d) i++;
                string label = mode == 2 ? "↑↓←→"["UDLR".IndexOf(d)].ToString() : d.ToString();
                tokens.Add((i, i == j ? label : label + (i - j + 1)));
            }
            InvalidateMeasure();
        }
        current = index == 0 ? -1 : tokens.FindIndex(t => t.end >= index);
        InvalidateVisual();
    }
    public string CopyText => mode == 0 ? string.Concat(tokens.Select(t => t.label)) : path;
    protected override Size MeasureOverride(Size s)
    {
        columns = Math.Max(1, (int)(s.Width / (mode == 0 ? 44 : mode == 1 ? 27 : 36)));
        return new Size(s.Width, (tokens.Count + columns - 1) / columns * H);
    }
    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth <= 0) return;
        double w = ActualWidth / columns;
        var bg = (Brush)FindResource("Soft"); var blue = (Brush)FindResource("Blue");
        var ink = (Brush)FindResource("InkBlue");
        int first = Math.Max(0, (int)(start / H) - 1) * columns;
        int end = Math.Min(tokens.Count, ((int)((start + height) / H) + 2) * columns);
        var face = new Typeface(mode == 2 ? "Segoe UI Symbol" : "Consolas Bold");
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        for (int i = first; i < end; i++)
        {
            bool active = current == i;
            double x = w * (i % columns), y = i / columns * H;
            dc.DrawRoundedRectangle(active ? blue : bg, null, new Rect(x + 1.5, y + 2, w - 3, H - 4), 8, 8);
            var text = new FormattedText(tokens[i].label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face,
                mode == 2 ? 20 : Math.Min(17, 1.45 * (w - 3) / tokens[i].label.Length), active ? Brushes.White : ink, dpi);
            dc.DrawText(text, new Point(x + (w - text.Width) / 2, y + (H - text.Height) / 2));
        }
        Cursor = Cursors.Hand;
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        int i = (int)(p.Y / H) * columns + (int)(p.X * columns / ActualWidth);
        if (i >= 0 && i < tokens.Count) Pressed?.Invoke(tokens[i].end);
    }
}
