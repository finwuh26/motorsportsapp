using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using MotorsportsApp.Services.Analysis;

namespace MotorsportsApp.Desktop;

public sealed class PacePlot : FrameworkElement
{
    public static readonly DependencyProperty SeriesAProperty = Register(nameof(SeriesA));
    public static readonly DependencyProperty SeriesBProperty = Register(nameof(SeriesB));
    public PaceSeries? SeriesA { get => (PaceSeries?)GetValue(SeriesAProperty); set => SetValue(SeriesAProperty, value); }
    public PaceSeries? SeriesB { get => (PaceSeries?)GetValue(SeriesBProperty); set => SetValue(SeriesBProperty, value); }

    private const double Left = 55;
    private const double Top = 27;
    private const double Right = 20;
    private const double Bottom = 23;
    private PacePoint[] points = [];
    private DrawingGroup? layers;
    private Size cachedSize;
    private int? selected;
    private int lastLap;
    private double minSeconds;
    private double maxSeconds;
    private double WidthInside => Math.Max(1, ActualWidth - Left - Right);
    private double HeightInside => Math.Max(1, ActualHeight - Top - Bottom);

    private static DependencyProperty Register(string name) => DependencyProperty.Register(name, typeof(PaceSeries),
        typeof(PacePlot), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender,
            (owner, _) => ((PacePlot)owner).Reload()));

    private void Reload()
    {
        points = (SeriesA?.Points ?? []).Concat(SeriesB?.Points ?? []).ToArray();
        if (points.Length > 0)
        {
            lastLap = Math.Max(2, points.Max(point => point.Lap));
            var minimum = points.Min(point => point.Seconds);
            var maximum = points.Max(point => point.Seconds);
            var padding = Math.Max(.25, (maximum - minimum) * .06);
            minSeconds = minimum - padding;
            maxSeconds = maximum + padding;
        }
        layers = null;
        selected = null;
    }

    protected override void OnRender(DrawingContext drawing)
    {
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (ActualWidth < 140 || ActualHeight < 105)
            return;
        if (points.Length == 0)
        {
            PlotStyle.Text(this, drawing, "No lap times match this selection.", Left, Top);
            return;
        }
        if (layers is null || cachedSize != RenderSize)
        {
            var group = new DrawingGroup();
            using (var frame = group.Open())
                DrawLayers(frame);
            group.Freeze();
            layers = group;
            cachedSize = RenderSize;
        }
        drawing.DrawDrawing(layers);
        if (selected is not { } lap)
            return;
        var x = X(lap);
        drawing.DrawLine(PlotStyle.Grid, new Point(x, Top), new Point(x, ActualHeight - Bottom));
        var a = SeriesA?.Points.FirstOrDefault(point => point.Lap == lap);
        var b = SeriesB?.Points.FirstOrDefault(point => point.Lap == lap);
        PlotStyle.Text(this, drawing, $"L{lap:00}", 7, 5);
        PlotStyle.Text(this, drawing, Label(a), Left, 5, PlotStyle.Primary);
        PlotStyle.Text(this, drawing, Label(b), Left + 140, 5, PlotStyle.Secondary);
        DrawMarker(drawing, a, PlotStyle.Primary);
        DrawMarker(drawing, b, PlotStyle.Secondary);
    }

    private void DrawLayers(DrawingContext drawing)
    {
        for (var i = 0; i <= 4; i++)
        {
            var seconds = minSeconds + (maxSeconds - minSeconds) * i / 4;
            var y = Y(seconds);
            drawing.DrawLine(PlotStyle.Grid, new Point(Left, y), new Point(ActualWidth - Right, y));
            PlotStyle.Text(this, drawing, $"{seconds:0.0}s", 4, y - 6);
        }
        var interval = Math.Max(1, (int)Math.Ceiling(lastLap / 8d));
        for (var lap = 1; lap <= lastLap; lap += interval)
        {
            var x = X(lap);
            drawing.DrawLine(PlotStyle.Grid, new Point(x, Top), new Point(x, ActualHeight - Bottom));
            PlotStyle.Text(this, drawing, $"L{lap}", Math.Min(x, ActualWidth - 25), ActualHeight - 17);
        }
        DrawSeries(drawing, SeriesA, PlotStyle.A, PlotStyle.Primary);
        DrawSeries(drawing, SeriesB, PlotStyle.B, PlotStyle.Secondary);
    }

    private void DrawSeries(DrawingContext drawing, PaceSeries? series, Pen line, Brush colour)
    {
        if (series is null)
            return;
        PacePoint? previous = null;
        foreach (var point in series.Points)
        {
            var location = new Point(X(point.Lap), Y(point.Seconds));
            if (previous is { } last && last.Lap + 1 == point.Lap)
                drawing.DrawLine(line, new Point(X(last.Lap), Y(last.Seconds)), location);
            drawing.DrawEllipse(colour, null, location, 2, 2);
            previous = point;
        }
    }

    private void DrawMarker(DrawingContext drawing, PacePoint? point, Brush colour)
    {
        if (point is not null)
            drawing.DrawEllipse(colour, null, new Point(X(point.Lap), Y(point.Seconds)), 4, 4);
    }

    private static string Label(PacePoint? point) => point is null ? "—" :
        $"{point.Seconds:0.000}s  {point.Compound ?? "?"}";

    private double X(int lap) => Left + (lap - 1d) * WidthInside / (lastLap - 1);
    private double Y(double seconds) => Top + (maxSeconds - seconds) * HeightInside / (maxSeconds - minSeconds);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (points.Length == 0)
            return;
        var fraction = Math.Clamp((e.GetPosition(this).X - Left) / WidthInside, 0, 1);
        selected = 1 + (int)Math.Round(fraction * (lastLap - 1));
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (!IsKeyboardFocused)
            selected = null;
        InvalidateVisual();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e) { base.OnMouseDown(e); Focus(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (points.Length == 0 || e.Key is not (Key.Left or Key.Right))
            return;
        selected = Math.Clamp((selected ?? 1) + (e.Key == Key.Left ? -1 : 1), 1, lastLap);
        e.Handled = true;
        InvalidateVisual();
    }
}
