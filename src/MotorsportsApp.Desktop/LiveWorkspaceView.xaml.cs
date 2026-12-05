using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using MotorsportsApp.Core.ViewModels;

namespace MotorsportsApp.Desktop;

public partial class LiveWorkspaceView : UserControl
{
    public LiveWorkspaceView() => InitializeComponent();

    private async void ExportTimingClick(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow workbench)
            await workbench.ExportLiveTimingAsync();
    }

    private async void AccessTokenClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not LiveWorkspaceViewModel model)
            return;
        var entry = new PasswordBox
        {
            Margin = new Thickness(0, 12, 0, 12),
            Padding = new Thickness(8), MaxLength = 4096,
            Background = (Brush)FindResource("Raised"), Foreground = (Brush)FindResource("Text"),
            BorderBrush = (Brush)FindResource("Border")
        };
        AutomationProperties.SetName(entry, "OpenF1 access token");
        var panel = new StackPanel { Margin = new Thickness(20), Width = 380 };
        panel.Children.Add(new TextBlock
        {
            Text = "Paste an access token from your OpenF1 setup. Live data requires an account with live access. The token is held in memory until you disconnect or close the app.",
            TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(entry);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var help = new Button { Content = "OpenF1 guide", Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var confirm = new Button { Content = "Find sessions", IsDefault = true, Style = (Style)FindResource("Primary") };
        actions.Children.Add(help);
        actions.Children.Add(cancel);
        actions.Children.Add(confirm);
        panel.Children.Add(actions);
        var dialog = new Window
        {
            Title = "OpenF1 access · " + WorkbenchBrand.Name, Owner = Window.GetWindow(this),
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, SizeToContent = SizeToContent.WidthAndHeight,
            Background = (Brush)FindResource("Panel"), Foreground = (Brush)FindResource("Text"),
            Content = panel
        };
        dialog.Loaded += (_, _) => entry.Focus();
        confirm.Click += (_, _) => dialog.DialogResult = true;
        help.Click += (_, _) =>
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo("https://openf1.org/account") { UseShellExecute = true });
            }
            catch (System.ComponentModel.Win32Exception)
            {
                help.Content = "openf1.org/account";
            }
        };
        if (dialog.ShowDialog() != true)
            return;
        var token = entry.Password;
        entry.Clear();
        await model.SetTokenAsync(token);
    }
}
