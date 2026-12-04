using System;
using System.IO;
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

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var storage = new LocalStorage(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MotorsportsWorkbench"));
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
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MotorsportsWorkbench/0.2");
        var transport = new ProviderTransport(client, storage);
        workbench = new WorkbenchViewModel(new OpenF1Archive(transport), new JolpicaArchive(transport), storage);
        MainWindow = new MainWindow(workbench, storage);
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        workbench?.Dispose();
        client?.Dispose();
        base.OnExit(e);
    }
}
