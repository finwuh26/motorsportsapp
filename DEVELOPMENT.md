# Development

Use the SDK in [global.json](global.json). The framework-independent projects and tests run on Linux and Windows. WPF cross-compiles on Linux and runs on Windows.

```sh
dotnet restore MotorsportsApp.slnx --locked-mode
dotnet build MotorsportsApp.slnx -c Release --no-restore
dotnet test tests/MotorsportsApp.Tests -c Release
dotnet run --project tools/Probe -c Release
```

The tests use controlled HTTP handlers and a real temporary SQLite database. They do not need credentials or external networks. To run a small real-data probe with public requests, run `dotnet run --project tools/Probe -c Release -- --public-apis`. Rate limits apply.

On Windows, run `MotorsportsWorkbench.exe --smoke-test <output-directory>` against a portable development build to exercise WPF replay, workspace loading and screenshot capture with a separate local profile. Check the exit code and `desktop-smoke.txt`.

Update the relevant lock files when changing packages. Use `dotnet restore MotorsportsApp.slnx --force-evaluate` for normal builds, then `dotnet restore src/MotorsportsApp.Desktop -p:BuildPortable=true --force-evaluate` for the portable build. Review the resulting audit and lock changes before committing.

See [architecture](ARCHITECTURE.md), [data sources](docs/DATA-SOURCES.md) and [contributing](CONTRIBUTING.md).
