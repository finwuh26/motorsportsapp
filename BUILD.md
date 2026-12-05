# Installation and builds

## Install on Windows

Use Windows x64. Supported editions follow the [.NET 10 Windows support matrix](https://learn.microsoft.com/en-us/dotnet/core/install/windows#supported-versions), including supported Windows 11 builds and applicable Windows 10 LTSC or Enterprise releases. Regular Windows 10 Home and Pro installations are outside the target support matrix. ARM64 and 32-bit builds have not been validated.

- **Installer.** Run `MotorsportsWorkbench-Setup-0.6.0-win-x64.exe`. Setup installs only for the current user, adds a Start menu shortcut and registers the uninstall entry. Close the application, including any tray instance, before reinstalling.
- **Portable.** Extract the portable download and run `MotorsportsWorkbench.exe`. The app contains the desktop runtime. Keep the accompanying license with the app when sharing it.
- **Uninstall.** Select **Motorsports Workbench** in Windows **Installed apps** or run `Uninstall.exe` from its installation folder. Preferences, cached feeds and local diagnostics are kept under `%LOCALAPPDATA%\MotorsportsWorkbench`. Close the app and delete that folder to remove those files.

Development packages are unsigned. When checking a CI download, use `Get-FileHash .\MotorsportsWorkbench-Setup-0.6.0-win-x64.exe -Algorithm SHA256` and compare it with the installer hash from the same run.

## Build from source

Install the .NET SDK version in [global.json](global.json). Check [the .NET downloads page](https://dotnet.microsoft.com/download/dotnet/10.0) for an installer.

| Command | Effect |
| --- | --- |
| `build.bat` or `bash build.sh` | Locked restore and Release build |
| `run.bat` | Build and launch the desktop app on Windows |
| `publish.bat` | Build the portable Windows x64 executable into `artifacts/portable` |
| `bash publish.sh` | Cross-publish the portable executable, and also build the installer when NSIS is on PATH |
| `dotnet test tests/MotorsportsApp.Tests -c Release` | Run offline tests on the available OS |

To build the installer with NSIS 3.11 from the repository root, run `makensis -NOCD -DVERSION=0.6.0 packaging/Workbench.nsi` on Linux or `makensis /NOCD /DVERSION=0.6.0 packaging/Workbench.nsi` on Windows. The CI Linux recipe pins the compiler archive checksums. SDK and package pinning support reproducible unsigned builds.
