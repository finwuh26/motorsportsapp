using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MotorsportsApp.Core.ViewModels;
using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Desktop;

internal static class PlotStyle
{
    public static readonly Brush Primary = Brush("#DDF58D");
    public static readonly Brush Secondary = Brush("#71CDE7");
    public static readonly Brush Muted = Brush("#A6AFB4");
    public static readonly Brush Surface = Brush("#20252A");
    public static readonly Pen Grid = Pen("#343C42", 1);
    public static readonly Pen A = Pen("#DDF58D", 1.5);
    public static readonly Pen B = Pen("#71CDE7", 1.3);
    private static readonly Typeface Mono = new("Consolas");

    public static Brush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    public static Pen Pen(string hex, double thickness)
    {
        var pen = new Pen(Brush(hex), thickness);
        pen.Freeze();
        return pen;
    }

    public static void Text(FrameworkElement view, DrawingContext drawing, string text, double x, double y,
        Brush? foreground = null, double size = 11)
    {
        var label = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            Mono, size, foreground ?? Muted, VisualTreeHelper.GetDpi(view).PixelsPerDip);
        drawing.DrawText(label, new Point(x, y));
    }

    public static StreamGeometry Path(Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            if (points.Length > 0)
            {
                context.BeginFigure(points[0], false, false);
                for (var i = 1; i < points.Length; i++)
                    context.LineTo(points[i], true, false);
            }
        }
        geometry.Freeze();
        return geometry;
    }
}

public sealed class TracePlot : FrameworkElement
{
    public static readonly DependencyProperty TraceAProperty = Register(nameof(TraceA));
    public static readonly DependencyProperty TraceBProperty = Register(nameof(TraceB));
    public LapTrace? TraceA { get => (LapTrace?)GetValue(TraceAProperty); set => SetValue(TraceAProperty, value); }
    public LapTrace? TraceB { get => (LapTrace?)GetValue(TraceBProperty); set => SetValue(TraceBProperty, value); }

    private static readonly Channel[] Channels =
    [
        new("SPEED", "km/h", 350, item => item.Speed),
        new("THROTTLE", "%", 100, item => item.Throttle),
        new("BRAKE", "%", 100, item => item.Brake, true),
        new("GEAR", "", 9, item => item.NGear, true),
        new("RPM", "", 15000, item => item.Rpm),
        new("DRS CODE", "", 16, item => item.Drs, true)
    ];
    private const double Left = 77;
    private const double Top = 22;
    private const double Right = 12;
    private const double Bottom = 18;
    private DrawingGroup? layers;
    private Size layerSize;
    private double? cursor;

    private static DependencyProperty Register(string name) => DependencyProperty.Register(name, typeof(LapTrace),
        typeof(TracePlot), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender,
            (owner, _) => ((TracePlot)owner).layers = null));

    private double Duration => Math.Max(TraceA?.Lap.LapDuration ?? 0, TraceB?.Lap.LapDuration ?? 0);
    private double PlotWidth => Math.Max(1, ActualWidth - Left - Right);
    private double Band => (ActualHeight - Top - Bottom) / Channels.Length;

    protected override void OnRender(DrawingContext drawing)
    {
        var size = RenderSize;
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(size));
        if (size.Width < 130 || size.Height < 155)
            return;
        if (Duration <= 0 || (TraceA?.Samples.Length ?? 0) + (TraceB?.Samples.Length ?? 0) == 0)
        {
            PlotStyle.Text(this, drawing, "Select timed laps to load recorded car data.", 12, 17);
            return;
        }
        if (layers is null || layerSize != size)
        {
            var group = new DrawingGroup();
            using (var frame = group.Open())
                RenderLayers(frame);
            group.Freeze();
            layers = group;
            layerSize = size;
        }
        drawing.DrawDrawing(layers);
        if (cursor is not { } fraction)
            return;
        var time = fraction * Duration;
        var x = Left + fraction * PlotWidth;
        drawing.DrawLine(PlotStyle.A, new Point(x, Top), new Point(x, ActualHeight - Bottom));
        var first = SampleAt(TraceA, time);
        var second = SampleAt(TraceB, time);
        PlotStyle.Text(this, drawing, $"{time:0.000} s", Math.Min(x + 5, ActualWidth - 68), 3, PlotStyle.Primary);
        double readoutX = x > ActualWidth - 116 ? x - 97 : x + 6;
        for (var i = 0; i < Channels.Length; i++)
        {
            var y = Top + i * Band + 3;
            drawing.DrawRectangle(PlotStyle.Surface, null, new Rect(readoutX, y, 90, 15));
            var channel = Channels[i];
            var a = first is not null ? channel.Value(first) : null;
            var b = second is not null ? channel.Value(second) : null;
            PlotStyle.Text(this, drawing, a?.ToString("0.#", CultureInfo.InvariantCulture) ?? "—", readoutX + 3, y, PlotStyle.Primary);
            PlotStyle.Text(this, drawing, b?.ToString("0.#", CultureInfo.InvariantCulture) ?? "—", readoutX + 47, y, PlotStyle.Secondary);
        }
    }

    private void RenderLayers(DrawingContext drawing)
    {
        if (TraceA is { } first)
            PlotStyle.Text(this, drawing, $"A  {first.Driver.NameAcronym} / L{first.Lap.LapNumber:00}", Left, 3, PlotStyle.Primary);
        if (TraceB is { } second)
            PlotStyle.Text(this, drawing, $"B  {second.Driver.NameAcronym} / L{second.Lap.LapNumber:00}", Left + 118, 3, PlotStyle.Secondary);
        for (var tick = 0; tick <= 5; tick++)
        {
            var x = Left + PlotWidth * tick / 5;
            drawing.DrawLine(PlotStyle.Grid, new Point(x, Top), new Point(x, ActualHeight - Bottom));
            PlotStyle.Text(this, drawing, $"{Duration * tick / 5:0}s", Math.Min(x, ActualWidth - 33), ActualHeight - 15);
        }
        for (var i = 0; i < Channels.Length; i++)
        {
            var channel = Channels[i];
            var top = Top + i * Band;
            drawing.DrawLine(PlotStyle.Grid, new Point(Left, top), new Point(Left + PlotWidth, top));
            PlotStyle.Text(this, drawing, channel.Name, 5, top + 5);
            if (Band >= 33 && channel.Unit.Length > 0)
                PlotStyle.Text(this, drawing, channel.Unit, 5, top + 18);
            var maximum = Math.Max(channel.DefaultMaximum,
                Math.Max(Maximum(TraceA, channel), Maximum(TraceB, channel)));
            DrawSignal(drawing, TraceA, channel, top, maximum, PlotStyle.A);
            DrawSignal(drawing, TraceB, channel, top, maximum, PlotStyle.B);
        }
    }

    private static double Maximum(LapTrace? trace, Channel channel) =>
        trace?.Samples.Select(channel.Value).Max() ?? 0;

    private void DrawSignal(DrawingContext drawing, LapTrace? trace, Channel channel, double top, double maximum, Pen pen)
    {
        if (trace?.Lap.DateStart is not { } start)
            return;
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            Point? previous = null;
            DateTimeOffset? previousTime = null;
            foreach (var sample in trace.Samples)
            {
                if (channel.Value(sample) is not { } value)
                {
                    previous = null;
                    continue;
                }
                var elapsed = (sample.Date - start).TotalSeconds;
                var point = new Point(Left + elapsed * PlotWidth / Duration,
                    top + Band - 3 - Math.Clamp(value / maximum, 0, 1) * (Band - 6));
                if (previous is not { } last || sample.Date - previousTime > TimeSpan.FromSeconds(2))
                    context.BeginFigure(point, false, false);
                else
                {
                    if (channel.Step)
                        context.LineTo(new Point(point.X, last.Y), true, false);
                    context.LineTo(point, true, false);
                }
                previous = point;
                previousTime = sample.Date;
            }
        }
        geometry.Freeze();
        drawing.DrawGeometry(null, pen, geometry);
    }

    private static CarSample? SampleAt(LapTrace? trace, double elapsed)
    {
        if (trace?.Lap.DateStart is not { } start || elapsed > trace.Lap.LapDuration || trace.Samples.Length == 0)
            return null;
        var time = start.AddSeconds(elapsed);
        var low = 0;
        var high = trace.Samples.Length;
        while (low < high)
        {
            var mid = low + (high - low) / 2;
            if (trace.Samples[mid].Date < time) low = mid + 1;
            else high = mid;
        }
        var next = Math.Min(low, trace.Samples.Length - 1);
        var previous = Math.Max(0, low - 1);
        var sample = (trace.Samples[next].Date - time).Duration() < (trace.Samples[previous].Date - time).Duration()
            ? trace.Samples[next] : trace.Samples[previous];
        return (sample.Date - time).Duration() < TimeSpan.FromSeconds(1) ? sample : null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        cursor = Math.Clamp((e.GetPosition(this).X - Left) / PlotWidth, 0, 1);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (!IsKeyboardFocused)
            cursor = null;
        InvalidateVisual();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e) { base.OnMouseDown(e); Focus(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is not (Key.Left or Key.Right))
            return;
        cursor = Math.Clamp((cursor ?? 0) + (e.Key == Key.Left ? -.01 : .01), 0, 1);
        e.Handled = true;
        InvalidateVisual();
    }

    private record Channel(string Name, string Unit, double DefaultMaximum, Func<CarSample, double?> Value, bool Step = false);
}

public sealed class RoutePlot : FrameworkElement
{
    public static readonly DependencyProperty TraceProperty = DependencyProperty.Register(nameof(Trace),
        typeof(LapTrace), typeof(RoutePlot), new FrameworkPropertyMetadata(null,
            FrameworkPropertyMetadataOptions.AffectsRender, (owner, _) =>
            {
                var plot = (RoutePlot)owner;
                plot.points = [];
                plot.selected = 0;
            }));
    public LapTrace? Trace { get => (LapTrace?)GetValue(TraceProperty); set => SetValue(TraceProperty, value); }

    private Point[] points = [];
    private StreamGeometry? path;
    private Size cachedSize;
    private int selected;

    protected override void OnRender(DrawingContext drawing)
    {
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (RenderSize.Width < 85 || RenderSize.Height < 75)
            return;
        if (Trace?.Route is not { Length: > 1 } route)
        {
            PlotStyle.Text(this, drawing, "GPS samples unavailable", 12, 13);
            return;
        }
        if (cachedSize != RenderSize || points.Length == 0)
        {
            var xmin = route.Min(item => item.X);
            var xmax = route.Max(item => item.X);
            var ymin = route.Min(item => item.Y);
            var ymax = route.Max(item => item.Y);
            var scale = Math.Min((ActualWidth - 35) / Math.Max(1, xmax - xmin),
                (ActualHeight - 45) / Math.Max(1, ymax - ymin));
            points = route.Select(item => new Point(ActualWidth / 2 + (item.X - (xmin + xmax) / 2) * scale,
                (ActualHeight - 18) / 2 - (item.Y - (ymin + ymax) / 2) * scale)).ToArray();
            path = PlotStyle.Path(points);
            cachedSize = RenderSize;
        }
        for (var x = 15; x < ActualWidth; x += 32)
            drawing.DrawLine(PlotStyle.Grid, new Point(x, 5), new Point(x, ActualHeight - 23));
        for (var y = 5; y < ActualHeight - 23; y += 32)
            drawing.DrawLine(PlotStyle.Grid, new Point(15, y), new Point(ActualWidth - 5, y));
        drawing.DrawGeometry(null, PlotStyle.B, path);
        drawing.DrawEllipse(PlotStyle.Primary, null, points[selected], 4, 4);
        var elapsed = (route[selected].Date - Trace.Lap.DateStart!.Value).TotalSeconds;
        PlotStyle.Text(this, drawing, $"{Trace.Driver.NameAcronym}  L{Trace.Lap.LapNumber:00}    {elapsed:0.000} s", 9, ActualHeight - 20);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (points.Length == 0)
            return;
        var cursor = e.GetPosition(this);
        var distance = double.PositiveInfinity;
        for (var i = 0; i < points.Length; i++)
        {
            var next = (points[i] - cursor).LengthSquared;
            if (next >= distance)
                continue;
            distance = next;
            selected = i;
        }
        InvalidateVisual();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e) { base.OnMouseDown(e); Focus(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (points.Length == 0 || e.Key is not (Key.Left or Key.Right))
            return;
        selected = Math.Clamp(selected + (e.Key == Key.Left ? -4 : 4), 0, points.Length - 1);
        e.Handled = true;
        InvalidateVisual();
    }
}

public sealed class SectorStrip : FrameworkElement
{
    public static readonly DependencyProperty TraceAProperty = Register(nameof(TraceA));
    public static readonly DependencyProperty TraceBProperty = Register(nameof(TraceB));
    public LapTrace? TraceA { get => (LapTrace?)GetValue(TraceAProperty); set => SetValue(TraceAProperty, value); }
    public LapTrace? TraceB { get => (LapTrace?)GetValue(TraceBProperty); set => SetValue(TraceBProperty, value); }
    private static readonly Brush Purple = PlotStyle.Brush("#B693F1");
    private static readonly Brush Green = PlotStyle.Brush("#81C797");
    private static readonly Brush Yellow = PlotStyle.Brush("#D7AF64");

    private static DependencyProperty Register(string name) => DependencyProperty.Register(name, typeof(LapTrace),
        typeof(SectorStrip), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    protected override void OnRender(DrawingContext drawing)
    {
        if (ActualWidth < 120)
            return;
        PlotStyle.Text(this, drawing, "SECTOR SPLITS · SECONDS", 0, 0);
        DrawLap(drawing, TraceA, "A", 19, PlotStyle.Primary);
        DrawLap(drawing, TraceB, "B", 58, PlotStyle.Secondary);
        PlotStyle.Text(this, drawing, "Mini-sectors: provider status colours", 0, 97);
    }

    private void DrawLap(DrawingContext drawing, LapTrace? trace, string label, double y, Brush colour)
    {
        PlotStyle.Text(this, drawing, label, 1, y, colour);
        var width = (ActualWidth - 16) / 3;
        var values = new[] { trace?.Lap.Sector1, trace?.Lap.Sector2, trace?.Lap.Sector3 };
        var segments = new[] { trace?.Lap.SegmentsSector1, trace?.Lap.SegmentsSector2, trace?.Lap.SegmentsSector3 };
        for (var sector = 0; sector < 3; sector++)
        {
            var x = 16 + sector * width;
            var value = values[sector]?.ToString("0.000", CultureInfo.InvariantCulture) ?? "—";
            PlotStyle.Text(this, drawing, $"S{sector + 1} {value}", x, y, colour, width > 85 ? 11 : 9);
            if (segments[sector] is not { Length: > 0 and <= 64 } codes)
                continue;
            var tile = (width - 3) / codes.Length;
            for (var i = 0; i < codes.Length; i++)
            {
                var fill = codes[i] switch { 2048 => Yellow, 2049 => Green, 2051 => Purple, _ => PlotStyle.Surface };
                drawing.DrawRectangle(fill, null, new Rect(x + tile * i, y + 17, Math.Max(0, tile - 1), 9));
            }
        }
    }
}

public sealed class StintStrip : FrameworkElement
{
    public static readonly DependencyProperty RowProperty = DependencyProperty.Register(nameof(Row), typeof(StrategyRow),
        typeof(StintStrip), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LapCountProperty = DependencyProperty.Register(nameof(LapCount), typeof(int),
        typeof(StintStrip), new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsRender));
    public StrategyRow? Row { get => (StrategyRow?)GetValue(RowProperty); set => SetValue(RowProperty, value); }
    public int LapCount { get => (int)GetValue(LapCountProperty); set => SetValue(LapCountProperty, value); }
    private static readonly Brush Soft = PlotStyle.Brush("#A34D47");
    private static readonly Brush Medium = PlotStyle.Brush("#79612D");
    private static readonly Brush Hard = PlotStyle.Brush("#4E5A62");
    private static readonly Brush Intermediate = PlotStyle.Brush("#397358");
    private static readonly Brush Wet = PlotStyle.Brush("#386786");

    protected override void OnRender(DrawingContext drawing)
    {
        if (Row is not { } row || ActualWidth < 20)
            return;
        drawing.DrawRectangle(PlotStyle.Surface, null, new Rect(RenderSize));
        var scale = ActualWidth / Math.Max(1, LapCount);
        foreach (var stint in row.Stints)
        {
            var left = (stint.LapStart - 1) * scale;
            var end = stint.LapEnd ?? stint.LapStart;
            var width = Math.Max(1, (end - stint.LapStart + 1) * scale - 2);
            var colour = stint.Compound switch
            {
                "SOFT" => Soft, "MEDIUM" => Medium, "HARD" => Hard,
                "INTERMEDIATE" => Intermediate, "WET" => Wet, _ => PlotStyle.Surface
            };
            drawing.DrawRectangle(colour, null, new Rect(left, 0, width, ActualHeight));
            if (width > 122)
                PlotStyle.Text(this, drawing, $"{stint.Compound ?? "?"}  {stint.LapStart}–{stint.LapEnd?.ToString() ?? "?"}", left + 5, 6, Brushes.White);
            else if (width > 24)
                PlotStyle.Text(this, drawing, stint.Compound is { Length: > 0 } name ? name[..1] : "?", left + 5, 6, Brushes.White);
        }
        foreach (var pit in row.PitStops)
        {
            var x = (pit.LapNumber - .5) * scale;
            drawing.DrawLine(PlotStyle.A, new Point(x, 0), new Point(x, 5));
        }
    }
}
