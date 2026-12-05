namespace MotorsportsApp.Desktop;

public static class WorkbenchBrand
{
    public const string Name = "Motorsports Workbench";
    public const string AppId = "MotorsportsWorkbench";
    public static string Version { get; } = typeof(WorkbenchBrand).Assembly.GetName().Version?.ToString(3) ?? "0";
}
