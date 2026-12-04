# Verification

## Measured performance

Release build on Linux x64, .NET 10.0.15, AMD EPYC 9V74 cloud host. One local run of `dotnet run --project tools/Probe -c Release`.

| Measurement | Result |
| --- | ---: |
| First demo data build plus first replay frame | 27.48 ms |
| Index build for 22 drivers and 118,800 synthetic position and interval events | 37.08 ms |
| Median replay frame, 10,000 seeks after warm-up | 19.80 μs |
| 95th-percentile replay frame | 33.60 μs |
| Allocated managed bytes per frame | 2,725 |
| Peak working set of the headless benchmark process | 55.84 MiB |

These results cover the engine. On [Windows Server 2022 CI](https://github.com/finwuh26/motorsportsapp/actions/runs/47446351761), first WPF layout took 1,395 ms from application startup and working set after visiting and capturing all four workspaces was 248.4 MiB. The layout timer starts in WPF startup and excludes native bundle extraction. The working-set figure includes screenshot buffers. Older Windows hardware, cold-start distribution and long-running GUI memory require dedicated testing.

## Provider integration

The opt-in public probe read OpenF1's 2023 Singapore Grand Prix (session 9165). It parsed 19 drivers, 405 positions, 24,439 intervals, 1,091 laps, 44 stints, 176 weather samples, 76 race control messages and 25 pit stops. The lap-12 trace for car 55 yielded 366 car samples and 382 GPS points. Jolpica returned 24 driver standings rows and 24 races for 2024. No paid or authenticated streaming test was performed.

## Security and build checks

- The baseline restore reported high-severity advisories for SQLitePCLRaw, Microsoft.Extensions.Caching.Memory and System.Text.Json. The redesigned app removes EF, the old cache package and the separately pinned JSON package, and resolves SQLitePCLRaw 2.1.13 with the .NET 10.0.15 runtime.
- The redesigned dependency graph had no advisories reported by NuGet during the audit. Runtime updates still require rebuilding self-contained artifacts.
- A redacted Gitleaks scan checked all fetched refs and every one of the 18 original commit snapshots. No matches were found. Secret scanning cannot establish that no secret was ever present.
- Ten offline regression tests cover replay time boundaries, sample provenance, CSV injection, OpenF1 response schemas and cache reuse, stale-cache backoff, cancellation, Jolpica parsing and signed-manifest tampering.
- Cross-compilation produced Windows PE executables. The portable executable and NSIS installer matched across two consecutive unsigned builds from the same checkout. Windows CI passed workbench launch, replay, workspace rendering, and silent install and uninstall. Production signing, client Windows 10 and 11 tests, and an interactive tray and accessibility walkthrough remain pending.
