using System;
using System.Windows;
using System.Windows.Media;
using MotorsportsApp.Services.ApiClients;

namespace MotorsportsApp.Desktop;

public sealed class SimTelemetryPlot : FrameworkElement
{
    private static readonly Brush Brake = PlotStyle.Brush("#F58D7E");

    public static readonly DependencyProperty SamplesProperty = DependencyProperty.Register(nameof(Samples),
        typeof(SimTelemetryFrame[]), typeof(SimTelemetryPlot),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public SimTelemetryFrame[]? Samples { get => (SimTelemetryFrame[]?)GetValue(SamplesProperty); set => SetValue(SamplesProperty, value); }

    protected override void OnRender(DrawingContext drawing)
    {
        if (ActualWidth < 100 || ActualHeight < 90)
            return;

        const double left = 90;
        var width = ActualWidth - left - 12;
        var band = (ActualHeight - 25) / 3;
        var samples = Samples ?? [];
        var bounds = new Rect(left, 5, width, band * 3);
        for (var index = 0; index < 3; index++)
        {
            var top = bounds.Top + index * band;
            drawing.DrawLine(PlotStyle.Grid, new(left, top), new(left + width, top));
            drawing.DrawLine(PlotStyle.Grid, new(left, top + band / 2), new(left + width, top + band / 2));
        }
        drawing.DrawLine(PlotStyle.Grid, bounds.BottomLeft, bounds.BottomRight);
        PlotStyle.Text(this, drawing, "0–400 km/h", 5, 11, PlotStyle.Primary);
        PlotStyle.Text(this, drawing, "Throttle", 5, 11 + band, PlotStyle.Secondary);
        PlotStyle.Text(this, drawing, "Brake", 5, 11 + band * 2, Brake);
        PlotStyle.Text(this, drawing, "−30 s", left, bounds.Bottom + 3);
        PlotStyle.Text(this, drawing, "Latest", Math.Max(left, ActualWidth - 58), bounds.Bottom + 3);
        if (samples.Length == 0)
        {
            PlotStyle.Text(this, drawing, "Waiting for local telemetry", left + 10, 11);
            return;
        }

        DrawSignal(drawing, samples, bounds, band, 0, frame => frame.Speed / 400d, PlotStyle.Primary);
        DrawSignal(drawing, samples, bounds, band, 1, frame => frame.Throttle, PlotStyle.Secondary);
        DrawSignal(drawing, samples, bounds, band, 2, frame => frame.Brake, Brake);
    }

    private static void DrawSignal(DrawingContext drawing, SimTelemetryFrame[] points, Rect bounds, double band,
        int lane, Func<SimTelemetryFrame, double> getValue, Brush color)
    {
        var trace = new StreamGeometry();
        var current = points[^1].ReceivedAt;
        Point position = default;
        using (var path = trace.Open())
        {
            DateTimeOffset? previous = null;
            foreach (var sample in points)
            {
                var x = bounds.Right - Math.Clamp((current - sample.ReceivedAt).TotalSeconds / 30, 0, 1) * bounds.Width;
                var y = bounds.Top + (lane + 1 - Math.Clamp(getValue(sample), 0, 1)) * band;
                position = new(x, y);
                if (previous is null || sample.ReceivedAt - previous.Value > TimeSpan.FromSeconds(1))
                    path.BeginFigure(position, false, false);
                else
                    path.LineTo(position, true, false);
                previous = sample.ReceivedAt;
            }
        }
        trace.Freeze();
        drawing.DrawGeometry(null, new Pen(color, 1.5), trace);
        drawing.DrawEllipse(color, null, position, 2.5, 2.5);
    }
}
