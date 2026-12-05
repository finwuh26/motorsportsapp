using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using MotorsportsApp.Core.ViewModels;
using MotorsportsApp.Data;
using MotorsportsApp.Services.Analysis;
using Forms = System.Windows.Forms;

namespace MotorsportsApp.Desktop;

public partial class MainWindow : Window
{
    private readonly WorkbenchViewModel viewModel;
    private readonly LocalStorage storage;
    private readonly DispatcherTimer playback;
    private readonly Stopwatch stopwatch = new();
    private Forms.NotifyIcon? tray;
    private System.Drawing.Icon? trayIcon;
    private bool isExporting;

    public static ICommand SwitchWorkspace { get; } = new RelayCommand<string>(index =>
    {
        if (Application.Current.MainWindow is MainWindow window && int.TryParse(index, out var value))
            window.viewModel.Workspace = value;
    });
    public static ICommand CancelRequest { get; } = new RelayCommand(() =>
        (Application.Current.MainWindow as MainWindow)?.CancelOperations());

    public MainWindow(WorkbenchViewModel viewModel, LocalStorage storage)
    {
        this.viewModel = viewModel;
        this.storage = storage;
        InitializeComponent();
        DataContext = viewModel;
        playback = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        playback.Tick += PlaybackTick;
        viewModel.PropertyChanged += PreferencesChanged;
        SizeChanged += (_, _) => ResizeSidebar();
        StateChanged += WindowStateChanged;
        Closed += WindowClosed;
        Loaded += (_, _) => RefreshSavedWhenVisible();
        ResizeSidebar();
    }

    private void PreferencesChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(WorkbenchViewModel.IsPlaying):
                if (viewModel.IsPlaying)
                {
                    stopwatch.Restart();
                    playback.Start();
                }
                else
                {
                    playback.Stop();
                    stopwatch.Stop();
                }
                break;
            case nameof(WorkbenchViewModel.ShowControl):
                ResizeSidebar();
                break;
            case nameof(WorkbenchViewModel.IsSavedWorkspace):
                RefreshSavedWhenVisible();
                break;
            case nameof(WorkbenchViewModel.Status):
                if (UIElementAutomationPeer.FromElement(StatusLine) is { } peer)
                    peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
                break;
        }
    }

    private void RefreshSavedWhenVisible()
    {
        if (viewModel.IsSavedWorkspace && viewModel.IsIdle)
            viewModel.RefreshSavedCommand.Execute(null);
    }

    private async void DeleteSavedClick(object sender, RoutedEventArgs e)
    {
        if (viewModel.SelectedSavedSession is not { } selected)
            return;
        var answer = MessageBox.Show(this, $"Remove the saved copy of {selected.Title}?",
            WorkbenchBrand.Name, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes)
            await viewModel.DeleteSavedCommand.ExecuteAsync(selected.Key);
    }

    private void PlaybackTick(object? sender, EventArgs e)
    {
        var elapsed = stopwatch.Elapsed.TotalSeconds;
        stopwatch.Restart();
        viewModel.Advance(elapsed);
    }

    private void ResizeSidebar()
    {
        var available = Math.Max(0, ActualWidth - 48 - 666);
        ControlColumn.Width = new GridLength(viewModel.ShowControl ? Math.Min(viewModel.SidebarWidth, available) : 0);
    }

    private void SidebarResized(object sender, DragCompletedEventArgs e)
    {
        viewModel.SidebarWidth = ControlColumn.ActualWidth;
        ResizeSidebar();
    }

    private void MinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void MaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseClick(object sender, RoutedEventArgs e) => Close();

    private void WindowStateChanged(object? sender, EventArgs e)
    {
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "❐" : "□";
        if (WindowState != WindowState.Minimized)
            return;
        if (viewModel.IsPlaying)
            viewModel.TogglePlaybackCommand.Execute(null);
        if (!viewModel.MinimizeToTray)
            return;

        if (tray is null)
        {
            using var iconStream = Application.GetResourceStream(
                new Uri("pack://application:,,,/Assets/Workbench.ico")).Stream;
            trayIcon = new System.Drawing.Icon(iconStream);
            tray = new Forms.NotifyIcon { Icon = trayIcon, Text = WorkbenchBrand.Name };
            tray.DoubleClick += (_, _) => Dispatcher.Invoke(RestoreFromTray);
            tray.ContextMenuStrip = new Forms.ContextMenuStrip();
            tray.ContextMenuStrip.Items.Add("Open workbench", null, (_, _) => Dispatcher.Invoke(RestoreFromTray));
            tray.ContextMenuStrip.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(Close));
        }
        tray.Visible = true;
        Hide();
    }

    private void RestoreFromTray()
    {
        if (tray is not null)
            tray.Visible = false;
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void WindowClosed(object? sender, EventArgs e)
    {
        viewModel.PropertyChanged -= PreferencesChanged;
        playback.Stop();
        tray?.ContextMenuStrip?.Dispose();
        tray?.Dispose();
        trayIcon?.Dispose();
        viewModel.SavePreferences();
    }

    private void CancelClick(object sender, RoutedEventArgs e) => CancelOperations();
    private void CancelOperations()
    {
        if (viewModel.IsLiveWorkspace && LiveModes.SelectedIndex == 1 && viewModel.Live.CanDisconnect)
        {
            viewModel.Live.StopCommand.Execute(null);
            return;
        }
        if (viewModel.IsLiveWorkspace && LiveModes.SelectedIndex == 2 && viewModel.Sim.Listening)
        {
            viewModel.Sim.Stop();
            return;
        }
        if (viewModel.IsLiveWorkspace && LiveModes.SelectedIndex == 3)
            viewModel.Clubs?.Stop();
        viewModel.LoadWeekendsCommand.Cancel();
        viewModel.OpenScheduledArchiveCommand.Cancel();
        viewModel.FindSessionsCommand.Cancel();
        viewModel.OpenArchiveCommand.Cancel();
        viewModel.CompareCommand.Cancel();
        viewModel.LoadStandingsCommand.Cancel();
        viewModel.LoadCalendarCommand.Cancel();
        viewModel.RefreshSavedCommand.Cancel();
        viewModel.SaveCurrentCommand.Cancel();
        viewModel.OpenSavedCommand.Cancel();
        viewModel.DeleteSavedCommand.Cancel();
    }

    private void OptionsClick(object sender, RoutedEventArgs e) => OpenMenu((Button)sender);
    private void ExportMenuClick(object sender, RoutedEventArgs e) => OpenMenu((Button)sender);
    private void OpenMenu(Button button)
    {
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = PlacementMode.Bottom;
        button.ContextMenu.DataContext = viewModel;
        button.ContextMenu.IsOpen = true;
    }

    private void HelpClick(object sender, RoutedEventArgs e)
    {
        var close = new Button { Content = "Close", IsDefault = true, IsCancel = true, Width = 86, Margin = new Thickness(0, 17, 0, 0) };
        var stack = new StackPanel { Margin = new Thickness(22), MaxWidth = 450 };
        stack.Children.Add(new TextBlock { Text = "Workbench controls", FontSize = 22, FontWeight = FontWeights.SemiBold });
        stack.Children.Add(new TextBlock
        {
            Text = "Ctrl+1–9  Switch workspace\nCtrl+Page Up/Down  Jump laps\nCtrl+P  Play or pause\nCtrl+D  Open the demo\nEsc  Cancel provider requests or disconnect live\nArrow keys  Inspect a focused chart or timeline",
            Margin = new Thickness(0, 12, 0, 10),
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock
        {
            Text = "OpenF1 supplies archived timing and car data. Jolpica-F1 supplies standings and calendars under CC BY-NC-SA 4.0. Demo times, drivers and traces are fictional.",
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(close);
        var dialog = new Window
        {
            Owner = this, Title = "Workbench controls", WindowStyle = WindowStyle.None, Background = (System.Windows.Media.Brush)FindResource("Panel"),
            Foreground = Foreground, FontFamily = FontFamily, FontSize = FontSize,
            Content = new Border { BorderBrush = (System.Windows.Media.Brush)FindResource("Border"),
                BorderThickness = new Thickness(1), Child = stack },
            SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        stack.MouseLeftButtonDown += (_, args) =>
        {
            if (args.ChangedButton == MouseButton.Left && args.GetPosition(stack).Y < 29)
                dialog.DragMove();
        };
        close.Click += (_, _) => dialog.Close();
        dialog.ShowDialog();
    }

    private async void TimingExportClick(object sender, RoutedEventArgs e)
    {
        var data = viewModel.Data;
        var frame = viewModel.Timing;
        var now = viewModel.CurrentTime;
        await SaveExport("timing", "csv", () => Export.TimingCsv(data, now, frame));
    }

    private async void TelemetryExportClick(object sender, RoutedEventArgs e)
    {
        var data = viewModel.Data;
        var traces = new[] { viewModel.TraceA, viewModel.TraceB }.OfType<MotorsportsApp.Models.Domain.LapTrace>().ToArray();
        if (traces.Length == 0)
        {
            viewModel.Status = "Compare laps before exporting telemetry.";
            return;
        }
        await SaveExport("telemetry", "csv", () => Export.TelemetryCsv(data, traces));
    }

    private async void DeltaExportClick(object sender, RoutedEventArgs e)
    {
        if (viewModel.Comparison is not { } comparison)
        {
            viewModel.Status = viewModel.ComparisonNote;
            return;
        }
        var data = viewModel.Data;
        await SaveExport("lap-delta", "csv", () => Export.DeltaCsv(data, comparison));
    }

    private async void PaceExportClick(object sender, RoutedEventArgs e)
    {
        var data = viewModel.Data;
        var series = new[] { viewModel.PaceA, viewModel.PaceB };
        if (series.All(pace => pace.Points.Length == 0))
        {
            viewModel.Status = "No lap times match the pace selection.";
            return;
        }
        await SaveExport("lap-pace", "csv", () => Export.PaceCsv(data, series));
    }

    private async void PitCycleExportClick(object sender, RoutedEventArgs e)
    {
        var data = viewModel.Data;
        var cycles = viewModel.PitCycles;
        if (cycles.Length == 0)
        {
            viewModel.Status = "Choose two race drivers with nearby recorded stops to export pit cycles.";
            return;
        }
        await SaveExport("pit-cycles", "csv", () => Export.PitCyclesCsv(data, cycles));
    }

    private async void TimelineExportClick(object sender, RoutedEventArgs e)
    {
        var data = viewModel.Data;
        var events = viewModel.VisibleTimeline;
        if (events.Length == 0)
        {
            viewModel.Status = "No race timeline events match the filters.";
            return;
        }
        await SaveExport("race-timeline", "csv", () => Export.RaceTimelineCsv(data, events));
    }

    private async void JsonExportClick(object sender, RoutedEventArgs e)
    {
        var data = viewModel.Data;
        var now = viewModel.CurrentTime;
        var a = viewModel.TraceA;
        var b = viewModel.TraceB;
        await SaveExport("session", "json", () => Export.SessionJson(data, now, a, b));
    }

    internal async Task ExportLiveTimingAsync()
    {
        if (viewModel.Live.CaptureTiming() is not { } snapshot)
            return;
        await SaveExport("live-timing", "csv", () => Export.LiveTimingCsv(snapshot),
            snapshot.SessionKey.ToString(), message => viewModel.Live.Status = message);
    }

    internal async Task ExportWeekendCalendarAsync()
    {
        if (viewModel.SelectedWeekend is not { } weekend || !viewModel.CanExportWeekend)
            return;
        var timestamp = DateTimeOffset.UtcNow;
        await SaveExport("weekend", "ics", () => WeekendCalendar.Create(weekend, timestamp),
            $"round-{weekend.Round:00}", message => viewModel.WeekendNotice = message);
    }

    internal async Task ExportSimTimingAsync()
    {
        var samples = viewModel.Sim.Samples;
        if (samples.Length == 0)
            return;
        await SaveExport("telemetry", "csv", () => Export.SimTelemetryCsv(samples),
            "local-gameplay", message => viewModel.Sim.ExportStatus = message);
    }

    private async Task SaveExport(string name, string extension, Func<byte[]> getBytes,
        string? prefix = null, Action<string>? report = null)
    {
        if (isExporting)
            return;
        report ??= message => viewModel.Status = message;
        prefix ??= viewModel.Data.IsSample ? "demo" : viewModel.Data.Session.SessionKey.ToString();
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = $"{extension.ToUpperInvariant()} (*.{extension})|*.{extension}",
            FileName = $"{prefix}-{name}.{extension}",
            DefaultExt = extension, AddExtension = true, OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true)
            return;
        isExporting = true;
        try
        {
            await Task.Run(() => LocalStorage.WriteAtomic(dialog.FileName, getBytes()));
            report("Export saved");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            storage.Log("warning", "export_write", error.GetType().Name);
            report("Could not write the export. Choose a folder you can write to.");
        }
        finally { isExporting = false; }
    }
}
