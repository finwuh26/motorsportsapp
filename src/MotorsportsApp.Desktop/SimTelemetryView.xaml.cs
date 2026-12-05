using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MotorsportsApp.Core.ViewModels;

namespace MotorsportsApp.Desktop;

public partial class SimTelemetryView : UserControl
{
    private readonly DispatcherTimer display = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };

    public SimTelemetryView()
    {
        InitializeComponent();
        display.Tick += (_, _) =>
        {
            if (DataContext is SimTelemetryViewModel { Listening: true } model)
                model.Refresh(DateTimeOffset.UtcNow);
            else
                display.Stop();
        };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
                Stop();
        };
        Unloaded += (_, _) => Stop();
    }

    private void ListenClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SimTelemetryViewModel model)
            return;
        model.StartCommand.Execute(null);
        if (model.Listening)
            display.Start();
    }

    private void Stop()
    {
        display.Stop();
        if (DataContext is SimTelemetryViewModel model)
            model.Stop();
    }

    private async void ExportClick(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow workbench)
            await workbench.ExportSimTimingAsync();
    }
}
