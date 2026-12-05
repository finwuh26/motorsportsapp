using System;
using System.IO;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Windows;
using MotorsportsApp.Core.ViewModels;
using MotorsportsApp.Data;
using MotorsportsApp.Services.ApiClients;

namespace MotorsportsApp.Desktop;

public partial class App : Application
{
    private HttpClient? client;
    private WorkbenchViewModel? workbench;

    protected override async void OnStartup(StartupEventArgs e)
    {
        var startup = Stopwatch.StartNew();
        base.OnStartup(e);
        var smokeFolder = e.Args is ["--smoke-test", var folder] ? Path.GetFullPath(folder) : null;
        var storage = new LocalStorage(smokeFolder is null ? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), WorkbenchBrand.AppId)
            : Path.Combine(smokeFolder, "profile"));
        DispatcherUnhandledException += (_, args) =>
            storage.Log("error", "dispatcher_unhandled", args.Exception.GetType().Name);
        client = new HttpClient(new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Brotli,
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(8),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        });
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"{WorkbenchBrand.AppId}/{WorkbenchBrand.Version}");
        var transport = new ProviderTransport(client, storage);
        workbench = new WorkbenchViewModel(new OpenF1Archive(transport), new JolpicaArchive(transport), storage,
            new LiveWorkspaceViewModel(new OpenF1Live(transport)),
            new ClubTimingViewModel(new OpenClubTiming(transport)));
        var window = new MainWindow(workbench, storage);
        MainWindow = window;
        window.Show();
        if (smokeFolder is not null)
            Shutdown(await DesktopSmoke.RunAsync(window, workbench, smokeFolder, startup));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        workbench?.Dispose();
        client?.Dispose();
        base.OnExit(e);
    }
}
