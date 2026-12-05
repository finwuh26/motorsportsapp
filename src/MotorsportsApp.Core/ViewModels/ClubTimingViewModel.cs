using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MotorsportsApp.Services.ApiClients;

namespace MotorsportsApp.Core.ViewModels;

public sealed partial class ClubTimingViewModel(OpenClubTiming provider) : ObservableObject, IDisposable
{
    [ObservableProperty] private ClubListing[] listings = [];
    [ObservableProperty] private ClubListing? selected;
    [ObservableProperty] private ClubListing? active;
    [ObservableProperty] private ClubTimingFrame? snapshot;
    [ObservableProperty] private bool includeDemos;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private string notice = "Find public sessions to begin.";

    public bool IsIdle => !Busy;
    public bool CanFollow => IsIdle && Selected is { Status: "live" or "recent" };
    public string Source => Active is { IsDemo: true } ? "PROVIDER DEMO · REPLAY" : "PUBLIC FEED · OPEN LIVE TIMING";
    public string FollowLabel => Selected?.Status == "recent" ? "Load latest snapshot" : "Follow snapshots";
    public string Updated => Snapshot?.UpdatedAt is { } at
        ? $"Provider update {at.UtcDateTime:HH:mm:ss} UTC" : "Provider update time unavailable";

    partial void OnSelectedChanged(ClubListing? value)
    {
        OnPropertyChanged(nameof(CanFollow));
        OnPropertyChanged(nameof(FollowLabel));
    }

    partial void OnActiveChanged(ClubListing? value) => OnPropertyChanged(nameof(Source));
    partial void OnSnapshotChanged(ClubTimingFrame? value) => OnPropertyChanged(nameof(Updated));

    partial void OnBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(CanFollow));
    }

    [RelayCommand]
    private async Task FindAsync(CancellationToken token)
    {
        if (Busy)
            return;
        Busy = true;
        Notice = "Checking the public directory…";
        try
        {
            var found = await provider.DiscoverAsync(IncludeDemos, token);
            token.ThrowIfCancellationRequested();
            Listings = found;
            Selected = Listings.FirstOrDefault(item => item.Status == "live") ?? Listings.FirstOrDefault();
            Notice = Listings.Length == 0 ? "No public sessions listed. Enable demos to try the dashboard." :
                $"{Listings.Length} listed pages · choose a live or recent feed.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { Notice = "Directory request cancelled."; }
        catch (ProviderException error) { Notice = error.Message; }
        catch (ClubPageUnavailableException error) { Notice = error.Message; }
        finally { Busy = false; }
    }

    [RelayCommand]
    private async Task FollowAsync(CancellationToken token)
    {
        if (!CanFollow || Selected is not { } entry)
            return;
        Busy = true;
        Active = entry;
        Snapshot = null;
        Notice = "Waiting for a published snapshot…";
        try
        {
            do
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var frame = await provider.SnapshotAsync(entry, token);
                    token.ThrowIfCancellationRequested();
                    if (Snapshot is null || frame.UpdatedAt is null || frame.UpdatedAt != Snapshot.UpdatedAt)
                        Snapshot = frame;
                    Notice = Freshness(frame, entry);
                }
                catch (ProviderException error)
                {
                    Notice = Snapshot is null ? error.Message : "Feed interrupted · showing the previous snapshot.";
                }
                if (entry.Status != "live")
                    break;
                if (Snapshot is { } latest && latest.Flag is "Checkered" or "Chequered")
                    break;
                await Task.Delay(TimeSpan.FromSeconds(5), token);
            }
            while (true);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { Notice = "Following stopped."; }
        catch (ClubPageUnavailableException error)
        {
            Snapshot = null;
            Notice = error.Message;
        }
        finally { Busy = false; }
    }

    private static string Freshness(ClubTimingFrame frame, ClubListing listing)
    {
        if (listing.Status == "recent")
            return "Recent session · latest published snapshot.";
        if (frame.UpdatedAt is null)
            return "Snapshot received · publisher did not supply an update time.";
        return DateTimeOffset.UtcNow - frame.UpdatedAt.Value > TimeSpan.FromSeconds(45)
            ? "No recent provider update · showing the last snapshot."
            : "Following published snapshots.";
    }

    [RelayCommand]
    public void Stop()
    {
        FindCommand.Cancel();
        FollowCommand.Cancel();
    }

    public void Dispose() => Stop();
}
