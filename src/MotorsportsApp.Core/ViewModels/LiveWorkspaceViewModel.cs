using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MotorsportsApp.Models.Domain;
using MotorsportsApp.Services.Analysis;
using MotorsportsApp.Services.ApiClients;

namespace MotorsportsApp.Core.ViewModels;

public sealed partial class LiveWorkspaceViewModel(OpenF1Live provider) : ObservableObject, IDisposable
{
    private string? token;
    private CancellationTokenSource? pending;
    private DateTimeOffset? latestTimingAt;
    private DateTimeOffset? lastResponseAt;

    [ObservableProperty] private SessionInfo[] sessions = [];
    [ObservableProperty] private SessionInfo? selectedSession;
    [ObservableProperty] private SessionInfo? activeSession;
    [ObservableProperty] private TimingRow[] timing = [];
    [ObservableProperty] private ControlMessage[] messages = [];
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string connection = "Disconnected";
    [ObservableProperty] private string status = "Add an OpenF1 access token to find current sessions.";
    [ObservableProperty] private string weather = "Waiting for weather";
    [ObservableProperty] private string freshness = "No timing received";
    [ObservableProperty] private bool isReceiving;

    public bool IsIdle => !IsBusy;
    public bool CanStart => IsIdle && token is not null && SelectedSession is not null;
    public bool CanRefresh => IsIdle && token is not null;
    public bool CanDisconnect => IsBusy || token is not null;
    public bool CanExport => latestTimingAt.HasValue && ActiveSession is not null && Timing.Length > 0;

    public LiveTimingSnapshot? CaptureTiming() => CanExport && latestTimingAt is { } timingAt && ActiveSession is { } session
        ? new LiveTimingSnapshot(session.SessionKey, DateTimeOffset.UtcNow, timingAt, lastResponseAt, Connection, Timing)
        : null;

    partial void OnSelectedSessionChanged(SessionInfo? value) => OnPropertyChanged(nameof(CanStart));
    partial void OnIsBusyChanged(bool value) => RefreshAvailability();

    private void RefreshAvailability()
    {
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanRefresh));
        OnPropertyChanged(nameof(CanDisconnect));
    }

    public Task SetTokenAsync(string candidate)
    {
        if (IsBusy)
            return Task.CompletedTask;
        candidate = candidate.Trim();
        if (!OpenF1Live.IsValidToken(candidate))
        {
            Status = "Paste the OpenF1 access token without quotes or a Bearer prefix.";
            return Task.CompletedTask;
        }
        token = candidate;
        return RefreshAsync();
    }

    [RelayCommand]
    private Task RefreshAsync() => token is not { } access ? Task.CompletedTask : RunAsync(async cancellation =>
    {
        Connection = "Finding sessions";
        Status = "Checking the current OpenF1 session window…";
        Sessions = [];
        SelectedSession = null;
        ActiveSession = null;
        ClearFrame();
        var sessions = await provider.DiscoverAsync(access, cancellation);
        cancellation.ThrowIfCancellationRequested();
        Sessions = sessions;
        SelectedSession = Sessions.FirstOrDefault();
        Connection = "Ready";
        Status = Sessions.Length == 0 ? "OpenF1 reports no sessions in the current live window. Refresh near the scheduled start."
            : "Choose a session and select Start live.";
    });

    [RelayCommand]
    private Task StartAsync() => !CanStart || token is not { } access || SelectedSession is not { } session
        ? Task.CompletedTask : RunAsync(async cancellation =>
        {
            ActiveSession = session;
            ClearFrame();
            Connection = "Connecting";
            Status = "Waiting for the first observations from OpenF1…";
            await foreach (var update in provider.FollowAsync(session, access, cancellation))
            {
                cancellation.ThrowIfCancellationRequested();
                latestTimingAt = update.LastTimingAt;
                lastResponseAt = update.LastResponseAt;
                Timing = update.Frame.Rows;
                OnPropertyChanged(nameof(CanExport));
                Messages = update.Frame.Messages;
                Weather = FormatWeather(update.Frame.Weather);
                Freshness = update.LastTimingAt is { } time ? $"Latest timing {time.UtcDateTime:HH:mm:ss} UTC"
                    : "No timing timestamp received";
                if (update.LastResponseAt is { } response)
                    Freshness += $"  ·  Last response {response.UtcDateTime:HH:mm:ss} UTC";
                Connection = update.State switch
                {
                    LiveFeedState.Receiving => "Receiving",
                    LiveFeedState.Delayed => "Stale timing",
                    LiveFeedState.Retrying => "Reconnecting",
                    LiveFeedState.Ended => "Window ended",
                    _ => "Waiting for timing"
                };
                IsReceiving = update.State == LiveFeedState.Receiving;
                Status = update.Detail;
            }
        });

    [RelayCommand]
    private void Stop()
    {
        token = null;
        pending?.Cancel();
        SelectedSession = null;
        Sessions = [];
        IsReceiving = false;
        Connection = "Disconnected";
        Status = Timing.Length > 0 ? "Disconnected. The last received frame remains on screen."
            : "Add an OpenF1 access token to find current sessions.";
        RefreshAvailability();
    }

    private async Task RunAsync(Func<CancellationToken, Task> run)
    {
        if (IsBusy)
            return;
        using var operation = new CancellationTokenSource();
        pending = operation;
        IsBusy = true;
        IsReceiving = false;
        try
        {
            await run(operation.Token);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (LiveAccessException error)
        {
            if (operation.IsCancellationRequested)
                return;
            token = null;
            Sessions = [];
            SelectedSession = null;
            Connection = "Access required";
            Status = error.Message;
        }
        catch (ProviderException error)
        {
            if (operation.IsCancellationRequested)
                return;
            Connection = "Unavailable";
            Status = error.Message;
        }
        finally
        {
            pending = null;
            IsReceiving = false;
            IsBusy = false;
        }
    }

    private void ClearFrame()
    {
        latestTimingAt = null;
        lastResponseAt = null;
        Timing = [];
        OnPropertyChanged(nameof(CanExport));
        Messages = [];
        Weather = "Waiting for weather";
        Freshness = "No timing received";
    }

    private static string FormatWeather(Weather? value) => value is null ? "Waiting for weather"
        : $"{Temperature(value.AirTemperature)} air  ·  {Temperature(value.TrackTemperature)} track"
            + (value.Rainfall is { } rain ? (rain == 1 ? "  ·  Rain" : "  ·  Dry") : "");

    private static string Temperature(double? value) => value is { } number ? $"{number:0.#} °C" : "—";

    public void Dispose()
    {
        token = null;
        pending?.Cancel();
    }
}
