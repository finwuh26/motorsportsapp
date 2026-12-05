using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MotorsportsApp.Core.ViewModels;
using MotorsportsApp.Data;
using MotorsportsApp.Services.Analysis;
using MotorsportsApp.Services.ApiClients;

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
            if (!model.CanAlign || model.Comparison?.Points.Count is < 201 || model.PaceRows.Length == 0
                || model.Classification.Length != 8)
                throw new InvalidOperationException("Demo analysis was not populated.");
            var filteredLaps = model.PaceA.Points.Length;
            model.ExcludePitAndOpening = false;
            if (model.PaceA.Points.Length <= filteredLaps)
                throw new InvalidOperationException("Lap pace filter did not update.");
            model.ExcludePitAndOpening = true;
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
            model.BookmarkLabel = "Replay review";
            model.AddBookmarkCommand.Execute(null);
            await model.SaveCurrentCommand.ExecuteAsync(null);
            if (model.SelectedSavedSession is not { Key: 0 } || model.Bookmarks.Length != 1)
                throw new InvalidOperationException("The saved session or bookmark was missing.");
            model.ShowDemoCommand.Execute(null);
            await model.OpenSavedCommand.ExecuteAsync(null);
            if (Math.Abs(model.Cursor - startCursor) > .01 || model.TraceA?.Samples.Length is not > 250 ||
                model.Bookmarks.SingleOrDefault()?.Label != "Replay review")
                throw new InvalidOperationException("The offline copy did not restore the cursor, traces and bookmark.");
            model.SelectedBookmark = model.Bookmarks[0];
            model.Cursor = 0;
            model.JumpBookmarkCommand.Execute(null);
            if (Math.Abs(model.Cursor - startCursor) > .01)
                throw new InvalidOperationException("The replay bookmark did not seek.");
            if (model.SelectedPitCycle is not { Change: not null } cycle)
                throw new InvalidOperationException("The demo did not populate a comparable pit cycle.");
            model.Workspace = 2;
            model.JumpPitCycleCommand.Execute("before");
            if ((model.CurrentTime - cycle.Before).Duration() > TimeSpan.FromMilliseconds(1))
                throw new InvalidOperationException("The pit cycle did not seek to its earlier timing sample.");
            model.JumpPitCycleCommand.Execute("after");
            if ((model.CurrentTime - cycle.After).Duration() > TimeSpan.FromMilliseconds(1))
                throw new InvalidOperationException("The pit cycle did not seek to its later timing sample.");
            model.Cursor = startCursor;
            model.Workspace = WorkbenchViewModel.TimelineWorkspace;
            model.TimelineCategory = 1;
            await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
            if (!timeline.IsVisible || model.SelectedTimelineEvent is not { Driver: { } first, OtherDriver: { } second } exchange)
                throw new InvalidOperationException("Race timeline or its demo exchanges were missing.");
            model.TimelineDriver = model.TimelineDrivers.Single(item => item.DriverNumber == second);
            if (!model.VisibleTimeline.Contains(exchange) || model.VisibleTimeline.Any(item => item.Driver != second && item.OtherDriver != second))
                throw new InvalidOperationException("Timeline driver filtering missed one side of a position exchange.");
            model.TimelineDriver = model.TimelineDrivers[0];
            model.JumpTimelineCommand.Execute("lead-in");
            if (Math.Abs(model.Cursor - Math.Max(0, exchange.Seconds - 10)) > .01)
                throw new InvalidOperationException("The race timeline did not seek to the lead-in.");
            model.BookmarkTimelineCommand.Execute(null);
            if (Math.Abs(model.Cursor - Math.Max(0, exchange.Seconds - 10)) > .01 ||
                !model.Bookmarks.Any(item => item.Seconds == exchange.Seconds && item.Label == exchange.Detail))
                throw new InvalidOperationException("The race timeline bookmark was missing or moved the playhead.");
            model.ReviewTimelinePairCommand.Execute(null);
            if (model.Workspace != 2 || model.DriverA?.DriverNumber != first || model.DriverB?.DriverNumber != second ||
                Math.Abs(model.Cursor - exchange.Seconds) > .01)
                throw new InvalidOperationException("The race timeline did not transfer the pair to Strategy.");
            await model.OpenSavedCommand.ExecuteAsync(null);
            model.TimelineCategory = 0;
            model.TimelineSearch = "yellow flag";
            if (model.VisibleTimeline is not [{ Kind: RaceEventKind.RaceControl }])
                throw new InvalidOperationException("Timeline search did not filter race control.");
            model.TimelineSearch = "";
            const string weekendResponse = """
                {"MRData":{"RaceTable":{"Races":[
                 {"round":"23","raceName":"Abu Dhabi Grand Prix","date":"2026-12-06","time":"13:00:00Z",
                  "FirstPractice":{"date":"2026-12-04","time":"09:30:00Z"},
                  "SecondPractice":{"date":"2026-12-04","time":"13:00:00Z"},
                  "ThirdPractice":{"date":"2026-12-05","time":"10:30:00Z"},
                  "Qualifying":{"date":"2026-12-05","time":"14:00:00Z"}}]}}}
                """;
            await new LocalStorage(Path.Combine(folder, "profile")).PutAsync("https://api.jolpi.ca/ergast/f1/2026/?limit=100",
                Encoding.UTF8.GetBytes(weekendResponse), DateTimeOffset.UtcNow, default);
            model.WeekendYear = 2026;
            await model.LoadWeekendsCommand.ExecuteAsync(null);
            if (model.SelectedWeekend?.Sessions.Length != 5 || model.SelectedWeekend.Sessions[3].Start?.UtcDateTime.Hour != 14)
                throw new InvalidOperationException("The weekend guide did not load scheduled practices, qualifying and race.");
            string[] tabs = ["timing", "telemetry", "strategy", "championship", "pace", "results", "live", "saved", "timeline"];
            for (var i = 0; i < tabs.Length; i++)
            {
                model.Workspace = i;
                if (i == WorkbenchViewModel.SavedWorkspace && model.RefreshSavedCommand.ExecutionTask is { } loading)
                    await loading;
                await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                if (i == WorkbenchViewModel.LiveWorkspace &&
                    (timeline.IsVisible || model.Live.CanStart || model.Live.Timing.Length > 0 || model.Live.Connection != "Disconnected"))
                    throw new InvalidOperationException("The live workspace showed replay controls or initiated a connection.");
                if (i == WorkbenchViewModel.SavedWorkspace)
                    VerifySavedSelection(window);
                if (i == WorkbenchViewModel.TimelineWorkspace)
                    await VerifyTimelineScroll(window);
                Capture(window, Path.Combine(folder, tabs[i] + ".png"));
                if (i == WorkbenchViewModel.LiveWorkspace && window.FindName("LiveModes") is TabControl liveModes)
                {
                    liveModes.SelectedIndex = 1;
                    await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                    Capture(window, Path.Combine(folder, "openf1-live.png"));
                    liveModes.SelectedIndex = 2;
                    await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                    await VerifySimLoopback(model);
                    model.Sim.SimStatus = "CI protocol fixture · synthetic game packet";
                    await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                    Capture(window, Path.Combine(folder, "sim-telemetry.png"));
                    liveModes.SelectedIndex = 3;
                    if (model.Clubs is not { Busy: false, Snapshot: null } club)
                        throw new InvalidOperationException("The public timing tab started a network operation automatically.");
                    club.Active = new ClubListing("fixture-demo", "Club timing · CI fixture", "live", true, null);
                    club.Snapshot = new ClubTimingFrame(DateTimeOffset.UtcNow, "Fixture circuit", "Synthetic practice",
                        "Green", [new(1, "12", "A", 8, "00:01:02.100", "00:01:01.850", "", "")]);
                    club.Notice = "CI protocol fixture · synthetic timing";
                    await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                    Capture(window, Path.Combine(folder, "public-motorsport.png"));
                    liveModes.SelectedIndex = 0;
                    await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
                    if (model.Sim.Listening)
                        throw new InvalidOperationException("The sim listener remained active after leaving its tab.");
                }
            }
            if (bindingErrors.GetStringBuilder().Length > 0)
                throw new InvalidOperationException(bindingErrors.ToString());
            using var process = Process.GetCurrentProcess();
            File.WriteAllText(Path.Combine(folder, "desktop-smoke.txt"),
                FormattableString.Invariant($"Demo, analysis, offline restore, bookmarks, pit cycle review, race timeline, nine workspaces, weekend schedule, sim loopback, public timing, themed scrolling, selection contrast, live isolation and timer passed.\nFirst layout: {firstLayout:0.0} ms\nWorking set after nine workspaces: {process.WorkingSet64 / 1048576d:0.0} MiB\n"));
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(folder, "desktop-smoke.txt"), error.ToString());
            return 1;
        }
        finally { PresentationTraceSources.DataBindingSource.Listeners.Remove(listener); }
    }

    private static async Task VerifyTimelineScroll(MainWindow window)
    {
        var grid = FindVisual<DataGrid>(window);
        var viewer = grid is null ? null : FindVisual<ScrollViewer>(grid);
        if (viewer is null || viewer.Template.FindName("PART_VerticalScrollBar", viewer) is not ScrollBar bar ||
            bar.Template.FindName("PART_Track", bar) is not Track)
            throw new InvalidOperationException("The themed timeline scrollbar did not render.");
        viewer.ScrollToTop();
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
        viewer.PageDown();
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
        if (viewer.VerticalOffset <= 0 || bar.Value <= 0)
            throw new InvalidOperationException("Paging did not move the timeline scrollbar.");
        viewer.ScrollToTop();
        await window.Dispatcher.InvokeAsync(window.UpdateLayout, DispatcherPriority.ApplicationIdle);
    }

    private static async Task VerifySimLoopback(WorkbenchViewModel model)
    {
        int port;
        using (var reserved = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            port = ((IPEndPoint)reserved.Client.LocalEndPoint!).Port;
        model.Sim.PortText = port.ToString(CultureInfo.InvariantCulture);
        model.Sim.StartCommand.Execute(null);
        if (!model.Sim.Listening)
            throw new InvalidOperationException("The sim listener could not bind loopback.");
        using var sender = new UdpClient(AddressFamily.InterNetwork);
        var payload = new byte[1352];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, 2025);
        payload[5] = 1;
        payload[6] = 6;
        BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(7), 42);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(29), 248);
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(31), .625f);
        payload[44] = 6;
        await sender.SendAsync(payload, payload.Length, new IPEndPoint(IPAddress.Loopback, port));
        for (var attempt = 0; attempt < 50 && model.Sim.Frame is null; attempt++)
        {
            await Task.Delay(20);
            model.Sim.Refresh(DateTimeOffset.UtcNow);
        }
        if (model.Sim.Frame is not { Speed: 248, Gear: 6 } || model.Sim.Samples.Length != 1)
            throw new InvalidOperationException("The sim view did not receive its loopback fixture.");
    }

    private static void VerifySavedSelection(MainWindow window)
    {
        var grid = (DataGrid)window.FindName("SavedSessionGrid");
        if (grid.ItemContainerGenerator.ContainerFromItem(grid.SelectedItem) is not DataGridRow row ||
            !row.IsSelected ||
            FindVisual<DataGridCell>(row) is not { IsSelected: true } cell ||
            FindVisual<TextBlock>(cell) is not { Foreground: SolidColorBrush foreground } ||
            cell.Background is not SolidColorBrush background ||
            ContrastRatio(foreground.Color, background.Color) < 4.5)
            throw new InvalidOperationException("Saved session text did not meet normal text contrast when selected.");
    }

    private static T? FindVisual<T>(DependencyObject element) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(element); index++)
        {
            var child = VisualTreeHelper.GetChild(element, index);
            if ((child as T ?? FindVisual<T>(child)) is { } match)
                return match;
        }
        return null;
    }

    private static double ContrastRatio(Color foreground, Color background)
    {
        static double Linearize(byte component)
        {
            var value = component / 255d;
            return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        }

        static double Luminance(Color color) =>
            .2126 * Linearize(color.R) + .7152 * Linearize(color.G) + .0722 * Linearize(color.B);

        var first = Luminance(foreground);
        var second = Luminance(background);
        return (Math.Max(first, second) + .05) / (Math.Min(first, second) + .05);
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
