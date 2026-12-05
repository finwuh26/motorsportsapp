using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MotorsportsApp.Core.ViewModels;

namespace MotorsportsApp.Desktop;

public partial class WeekendGuideView : UserControl
{
    private readonly DispatcherTimer clock = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };

    public WeekendGuideView()
    {
        InitializeComponent();
        clock.Tick += (_, _) => UpdateClock();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                UpdateClock();
                clock.Start();
            }
            else
                clock.Stop();
        };
        Unloaded += (_, _) => clock.Stop();
    }

    private void UpdateClock()
    {
        if (DataContext is WorkbenchViewModel model)
            model.UpdateScheduleClock(DateTimeOffset.UtcNow);
    }

    private async void CalendarExportClick(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow workbench)
            await workbench.ExportWeekendCalendarAsync();
    }

    private void OfficialTimingClick(object sender, RoutedEventArgs e)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("https://www.formula1.com/en/timing/f1-live")
                { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            if (DataContext is WorkbenchViewModel model)
                model.WeekendNotice = "Could not open the browser. Visit formula1.com and choose Live Timing.";
        }
    }
}
