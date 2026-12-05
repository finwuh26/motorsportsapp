using System.Windows.Controls;
using MotorsportsApp.Core.ViewModels;

namespace MotorsportsApp.Desktop;

public partial class ClubTimingView : UserControl
{
    public ClubTimingView()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
                Stop();
        };
        Unloaded += (_, _) => Stop();
    }

    private void Stop()
    {
        if (DataContext is ClubTimingViewModel model)
            model.Stop();
    }
}
