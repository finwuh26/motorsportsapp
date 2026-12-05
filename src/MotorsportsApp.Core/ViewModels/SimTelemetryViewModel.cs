using System.Globalization;
using System.Net.Sockets;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MotorsportsApp.Services.ApiClients;

namespace MotorsportsApp.Core.ViewModels;

public sealed partial class SimTelemetryViewModel : ObservableObject, IDisposable
{
    private SimTelemetryReceiver? receiver;
    private readonly Queue<SimTelemetryFrame> history = new();
    private const int MaxSamples = 300;

    [ObservableProperty] private string portText = "20777";
    [ObservableProperty] private bool listening;
    [ObservableProperty] private string simStatus = "Start the listener to receive telemetry from your game.";
    [ObservableProperty] private string exportStatus = "";
    [ObservableProperty] private SimTelemetryFrame? frame;
    [ObservableProperty] private SimTelemetryFrame[] samples = [];
    public bool CanStart => !Listening;
    public bool CanExport => Samples.Length > 0;

    partial void OnListeningChanged(bool value) => OnPropertyChanged(nameof(CanStart));
    partial void OnSamplesChanged(SimTelemetryFrame[] value) => OnPropertyChanged(nameof(CanExport));

    [RelayCommand]
    private void Start()
    {
        if (receiver is not null)
            return;
        if (!int.TryParse(PortText, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1024 or > 65535)
        {
            SimStatus = "Enter a UDP port from 1024 to 65535.";
            return;
        }
        try
        {
            receiver = SimTelemetryReceiver.Start(port);
        }
        catch (SocketException)
        {
            SimStatus = $"Could not bind local UDP port {port}. Close the other listener or select a different port.";
            return;
        }
        history.Clear();
        ExportStatus = "";
        Samples = [];
        Frame = null;
        Listening = true;
        SimStatus = $"Waiting for game packets on 127.0.0.1:{port}.";
    }

    public void Refresh(DateTimeOffset now)
    {
        if (receiver is null)
            return;
        if (receiver.Faulted)
        {
            Stop();
            SimStatus = "The local telemetry listener stopped. Start it again to resume.";
            return;
        }
        if (receiver.Latest is not { } latest)
            return;
        if (!ReferenceEquals(Frame, latest))
        {
            if (Frame is { } previous &&
                (previous.Session != latest.Session || previous.Format != latest.Format || previous.SessionSeconds > latest.SessionSeconds))
                history.Clear();
            while (history.Count > 0 && (history.Count >= MaxSamples ||
                latest.ReceivedAt - history.Peek().ReceivedAt > TimeSpan.FromSeconds(30)))
                history.Dequeue();
            history.Enqueue(latest);
            Frame = latest;
            Samples = history.ToArray();
        }
        SimStatus = now - latest.ReceivedAt > TimeSpan.FromSeconds(2)
            ? "Signal paused · showing the last received gameplay data."
            : $"Receiving gameplay telemetry · UDP format {latest.Format}";
    }

    [RelayCommand]
    public void Stop()
    {
        if (receiver is null)
            return;
        receiver.Dispose();
        receiver = null;
        Listening = false;
        SimStatus = "Listener stopped · start again to resume.";
    }

    public void Dispose() => Stop();
}
