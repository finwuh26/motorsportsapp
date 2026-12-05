using System.Net;
using System.Text;
using MotorsportsApp.Core.ViewModels;
using MotorsportsApp.Data;
using MotorsportsApp.Services.ApiClients;

namespace MotorsportsApp.Tests;

public sealed class WeekendHandoffTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "workbench-weekend-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task AnExplicitReplayCheckRefreshesTheCatalogAndOpensTheCompletedSession()
    {
        const string schedule = "https://api.jolpi.ca/ergast/f1/2024/?limit=100";
        const string catalog = "https://api.openf1.org/v1/sessions?year=2024";
        var storage = new LocalStorage(folder);
        var now = DateTimeOffset.UtcNow;
        async Task Cache(string uri, string body) => await storage.PutAsync(uri, Encoding.UTF8.GetBytes(body), now, default);
        await Cache(schedule, """
            {"MRData":{"RaceTable":{"Races":[{"round":"24","raceName":"Abu Dhabi Grand Prix","date":"2024-12-08","time":"13:00:00Z",
              "FirstPractice":{"date":"2024-12-06","time":"09:30:00Z"}}]}}}
            """);
        await Cache(catalog, "[]");
        await Cache("https://api.openf1.org/v1/drivers?session_key=12345", """[{"driver_number":4,"name_acronym":"TST","full_name":"Test Driver","team_name":"Test Team"}]""");
        foreach (var feed in new[] { "laps", "position", "weather", "race_control", "stints", "pit", "session_result" })
            await Cache($"https://api.openf1.org/v1/{feed}?session_key=12345", "[]");

        using var handler = new CalendarHandler();
        using var client = new HttpClient(handler);
        var transport = new ProviderTransport(client, storage);
        using var workbench = new WorkbenchViewModel(new OpenF1Archive(transport), new JolpicaArchive(transport), storage,
            new LiveWorkspaceViewModel(new OpenF1Live(transport)));
        workbench.Workspace = WorkbenchViewModel.LiveWorkspace;
        workbench.WeekendYear = 2024;
        await workbench.LoadWeekendsCommand.ExecuteAsync(null);
        workbench.SelectedScheduledSession = workbench.SelectedWeekend!.Sessions[0];
        Assert.True(workbench.CanOpenScheduledArchive);
        await workbench.OpenScheduledArchiveCommand.ExecuteAsync(null);
        Assert.Equal(new[] { catalog }, handler.Requests);
        Assert.Equal(0, workbench.Workspace);
        Assert.Equal(12345, workbench.Data.Session.SessionKey);
        Assert.Equal(12345, workbench.SelectedSession?.SessionKey);
        Assert.Equal("Disconnected", workbench.Live.Connection);
    }

    private sealed class CalendarHandler : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""
                    [{"session_key":12345,"session_name":"Practice 1","session_type":"Practice","year":2024,
                      "circuit_short_name":"Yas Marina Circuit","date_start":"2024-12-06T09:30:00Z","date_end":"2024-12-06T10:30:00Z"}]
                    """)
            });
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }
}
