using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Forms;
using Color = System.Windows.Media.Color;

namespace WindowsTimer;

internal sealed class Overlay : Window
{
    private readonly Grid grid = new();
    private readonly TextBlock message = new() { Foreground = Brushes.White, FontSize = 25, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center };
    private readonly Border banner;
    private readonly Border[] edges = new Border[4];
    private IntPtr hwnd;
    internal IntPtr Handle => hwnd;
    internal bool IsFullScreenNotice { get; private set; }
    private System.Drawing.Rectangle? lastBounds;

    internal Overlay()
    {
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true; Background = Brushes.Transparent;
        ShowActivated = false; ShowInTaskbar = false; Topmost = true;
        Focusable = false; IsHitTestVisible = false;
        Width = 100; Height = 100;
        Content = grid;
        edges[0] = new Border { Height = 70, VerticalAlignment = VerticalAlignment.Top };
        edges[1] = new Border { Height = 70, VerticalAlignment = VerticalAlignment.Bottom };
        edges[2] = new Border { Width = 70, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        edges[3] = new Border { Width = 70, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        foreach (var edge in edges) grid.Children.Add(edge);
        banner = new Border { Child = message, Background = new SolidColorBrush(Color.FromArgb(210, 25, 28, 33)), CornerRadius = new CornerRadius(10), Padding = new Thickness(22,12,22,12), Margin = new Thickness(0,20,0,0), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        grid.Children.Add(banner);
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x20 | 0x08000000 | 0x80);
        };
    }

    internal void Render(Screen screen, string text, bool edge, bool red, bool pulse, TimeSpan now, bool finished=false)
    {
        if (!IsVisible) { Show(); lastBounds = null; }
        var b = screen.Bounds;
        if (lastBounds != b)
        {
            Native.SetWindowPos(hwnd, new IntPtr(-1), b.X, b.Y, b.Width, b.Height, 0x10);
            lastBounds = b;
        }
        IsFullScreenNotice=finished;
        grid.Background=finished?new SolidColorBrush(Color.FromArgb(224,20,24,32)):Brushes.Transparent;
        banner.VerticalAlignment=finished?VerticalAlignment.Center:VerticalAlignment.Top;
        message.FontSize=finished?36:25;
        message.Text = text;
        banner.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        double strength = pulse ? 0.62 + 0.22 * Math.Sin(now.TotalSeconds * Math.PI) : 0.72;
        var c = red ? Color.FromRgb(235, 60, 65) : Color.FromRgb(255, 158, 36);
        var solid = Color.FromArgb((byte)(255 * strength), c.R, c.G, c.B);
        var transparent = Color.FromArgb(0, c.R, c.G, c.B);
        Point[] starts = { new(0,0), new(0,1), new(0,0), new(1,0) };
        Point[] ends = { new(0,1), new(0,0), new(1,0), new(0,0) };
        for (int i = 0; i < edges.Length; i++)
        {
            edges[i].Visibility = edge&&!finished ? Visibility.Visible : Visibility.Collapsed;
            if (edge) edges[i].Background = new LinearGradientBrush(solid, transparent, starts[i], ends[i]);
        }
    }
}
