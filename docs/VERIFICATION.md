# Verification

## Measured performance

Release build on Linux x64, .NET 10.0.15, AMD EPYC 9V74 cloud host. One local run of `dotnet run --project tools/Probe -c Release`.

| Measurement | Result |
| --- | ---: |
| First demo data build plus first replay frame | 24.00 ms |
| Index build for 22 drivers and 118,800 synthetic position and interval events | 22.56 ms |
| Median replay frame, 10,000 seeks after warm-up | 21.40 μs |
| 95th-percentile replay frame | 33.40 μs |
| Allocated managed bytes per frame | 2,725 |
| Sector-aligned lap comparison, p50/p95 across 1,000 runs | 347.70 / 619.90 μs |
| Peak working set of the headless benchmark process | 57.65 MiB |

These results cover the engine. On [Windows Server 2022 CI](https://github.com/finwuh26/motorsportsapp/actions/runs/47506970045), first WPF layout took 1,471 ms from application startup and working set after capturing all nine workspaces and twelve views was 261.9 MiB. The layout timer starts in WPF startup and excludes native bundle extraction. The working-set figure includes screenshot buffers. Older Windows hardware, cold-start distribution and long-running GUI memory require dedicated testing.

## Provider integration

The 0.9.0 Open Live Timing probe read 14 public pages and verified an explicitly labelled provider demo with 42 cars and a published timestamp. Two readings from that demo returned increasing timestamps. There were no active non-demo sessions listed during the probe. Fixture tests cover directory filtering, a recent session snapshot, and rejected access.

The 0.8.0 public probe built the Singapore 2023 Race Timeline from 309 records, including 212 position exchanges. Eighty-four exchanges had usable gap estimates on both sides. Reopening the compressed offline copy preserved the exact timeline. Jolpica returned five timed 2026 Abu Dhabi sessions and the Friday practice start times matched the completed OpenF1 records and the official timetable. A direct source spot check found 183 position-exchange records for the 2024 São Paulo race. These feeds include position exchanges for any documented cause.

Pit Cycle Review processed two complete windows for cars 14 and 20 in the 2023 Singapore Grand Prix. The later stops were on laps 44 and 43, and B − A moved from +16.860 s to −4.138 s across the sampled window, which included five race-control messages. A cold calculation against the archived timing data took 13.65 ms on the Linux test host. The car 55/4 pair had incomplete gap coverage and produced no change value.

The opt-in public probe read OpenF1's 2023 Singapore Grand Prix (session 9165). It parsed 19 drivers, 405 positions, 24,439 intervals, 1,091 laps, 44 stints, 176 weather samples, 76 race control messages and 25 pit stops. The lap-12 trace for car 55 yielded 366 car samples and 382 GPS points. The paired lap-12 analysis with car 4 generated 203 estimate points and the recorded end delta was −0.064 seconds for B minus A. The classification returned 19 rows, and the 2023 Melbourne race grid returned 18 listed slots through its qualifying-session key. Jolpica returned 24 driver standings rows and 24 races for 2024. The authenticated REST client was exercised against HTTP fixtures for discovery, per-request token scope, positions, intervals, lap revisions, stints, weather and race control. Tests also cover stale observations, provider throttling, token rejection, cancellation and the end of the live window. Windows smoke testing renders the disconnected Live workspace and verifies its isolation from replay. Saving an offline copy of the Singapore session with two selected traces and a bookmark produced 433,795 compressed bytes. It took 70.6 ms to save and 90.7 ms to reopen on the Linux test host, including restoration of the replay cursor, bookmarks and traces. The EA game UDP decoder has 2025 and 2026 protocol fixtures and local UDP socket tests. Workbench has not been tested while running an actual EA game. An active paid OpenF1 session also remains to be verified.

## Security and build checks

- The baseline restore reported high-severity advisories for SQLitePCLRaw, Microsoft.Extensions.Caching.Memory and System.Text.Json. The redesigned app removes EF, the old cache package and the separately pinned JSON package, and resolves SQLitePCLRaw 2.1.13 with the .NET 10.0.15 runtime.
- The 0.9.0 NuGet audit reported no package advisories across seven projects. Runtime updates still require rebuilding self-contained artifacts.
- Redacted Gitleaks scans checked the fetched original history and changes through 0.9.0. No matches were found. Secret scanning cannot establish that no secret was ever present.
- Fifty-four regression tests cover public timing access and source labels, archive handoff and refresh, calendar serialization, local UDP decoding and ordering, exchange-gap coverage, CSV provenance and injection, unreliable network handling, offline storage, and prior analysis features. The [Linux maintenance PR check](https://github.com/finwuh26/motorsportsapp/actions/runs/47506970103) passed the locked dependency audit and regression tests.
- Cross-compilation produced Windows PE executables. Two NSIS 3.11 invocations produced byte-identical unsigned 0.8.0 installers from the same portable payload on Linux. The 0.4.0 verification also checked repeatability of the unsigned portable build. Windows CI passed workbench launch, replay navigation, offline save and reopen, pit cycle replay jumps, timeline filters, bookmarks and strategy handoff, weekend guide rendering, EA packet loopback, the public timing view, themed scrolling, selected-row contrast, workspace rendering, and silent install and uninstall. Production signing, client Windows 10 and 11 tests, and an interactive tray and accessibility walkthrough remain pending.
