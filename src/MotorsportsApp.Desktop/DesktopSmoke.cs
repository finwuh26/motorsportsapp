using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MotorsportsApp.Core.ViewModels;

namespace MotorsportsApp.Desktop;

internal static class DesktopSmoke
{
    public static async Task<int> RunAsync(MainWindow window, WorkbenchViewModel model, string folder, Stopwatch startup)
    {
        Directory.CreateDirectory(folder);
        using var bindingErrors = new StringWriter();
        using var listener = new TextWriterTraceListener(bindingErrors);
        PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        try
        {
            window.Width = 1280;
            window.Height = 800;
            model.ShowControl = true;
            model.MinimizeToTray = false;
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            var firstLayout = startup.Elapsed.TotalMilliseconds;
            if (!model.Data.IsSample || model.Timing.Length != 8 || model.TraceA?.Samples.Length is not > 250)
                throw new InvalidOperationException("Demo did not populate the expected controls.");
            model.TogglePlaybackCommand.Execute(null);
            var startCursor = model.Cursor;
            await Task.Delay(650);
            model.TogglePlaybackCommand.Execute(null);
            if (model.Cursor <= startCursor)
                throw new InvalidOperationException("Replay did not advance.");
            if (window.FindName("ReplaySlider") is not System.Windows.Controls.Slider timeline ||
                Math.Abs(timeline.Value - model.Cursor) > .01 || Math.Abs(timeline.Maximum - model.Duration) > .01)
                throw new InvalidOperationException("The playback cursor did not propagate to the timeline.");
            model.Cursor = startCursor;
            string[] tabs = ["timing", "telemetry", "strategy", "championship"];
            for (var i = 0; i < tabs.Length; i++)
            {
                model.Workspace = i;
                await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                Capture(window, Path.Combine(folder, tabs[i] + ".png"));
            }
            if (bindingErrors.GetStringBuilder().Length > 0)
                throw new InvalidOperationException(bindingErrors.ToString());
            using var process = Process.GetCurrentProcess();
            File.WriteAllText(Path.Combine(folder, "desktop-smoke.txt"),
                FormattableString.Invariant($"Demo, workspace rendering and timer passed.\nFirst layout: {firstLayout:0.0} ms\nWorking set after four workspaces: {process.WorkingSet64 / 1048576d:0.0} MiB\n"));
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(folder, "desktop-smoke.txt"), error.ToString());
            return 1;
        }
        finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(listener); }
    }

    private static void Capture(FrameworkElement element, string path)
    {
        var image = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        image.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = File.Create(path);
        encoder.Save(output);
    }
}
