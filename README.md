# Motorsports Workbench

A native Windows workbench for following and reviewing Formula 1 sessions. Replay timing, inspect car traces, compare stints and look up championship results. The app opens into a fully offline, clearly labelled fictional race.

| Workspace | What you can do |
| --- | --- |
| Live | Discover current sessions, follow OpenF1 timing with your own token, and export clearly timestamped live snapshots. |
| Saved | Keep sessions, bookmarks, the replay cursor and loaded traces for offline reviews. |
| Timing | Scrub recorded positions, gaps and intervals, jump to lap starts and events, and bookmark replay moments. Inspect lap and sector splits, tyre age, weather and race control. Flag favourite drivers and teams. |
| Telemetry | Compare car channels by elapsed time or estimated lap progress. Inspect a sector-aligned time delta, linked GPS trace and available mini-sector status. |
| Strategy | Compare full-session tyre stints and pit windows. Review pit-lane and stationary times where recorded. |
| Championship | Browse historical driver and constructor standings and season calendars from Jolpica-F1. |
| Pace | Compare recorded lap times, medians and best laps, with an optional pit and opening-lap filter. |
| Results | Review provider classifications, starting grids and grid-to-finish changes where data is available. |

## Workbench preview

![Aligned telemetry with time delta and linked GPS trace on the simulated Meridian Circuit](docs/screenshots/telemetry.png)

[Timing and race control](docs/screenshots/timing.png) · [Tyre strategy and pit cycle review](docs/screenshots/strategy.png) · [Lap pace](docs/screenshots/pace.png) · [Session results](docs/screenshots/results.png) · [Weekend guide](docs/screenshots/live.png) · [OpenF1 timing before connection](docs/screenshots/openf1-live.png) · [Sim telemetry with a protocol fixture](docs/screenshots/sim-telemetry.png) · [Saved sessions](docs/screenshots/saved.png) · [Race timeline](docs/screenshots/timeline.png) · [Public motorsport with a protocol fixture](docs/screenshots/public-motorsport.png)

## Run on Windows

Download a Windows x64 installer or the self-contained portable app from the [CI builds](https://github.com/finwuh26/motorsportsapp/actions/workflows/ci.yml). Development builds are unsigned. See [installation and checksums](BUILD.md) for details and supported operating systems.

1. Open the app and press **Play** to explore the simulated session. Use the timeline to jump to a point in the race.
2. To open recorded data, choose an archive year, select **Find sessions**, then choose a completed session and select **Open archive**.
3. Open **Telemetry**, select two drivers and timed laps, and select **Compare laps**. Hover or use the arrow keys on a focused plot to inspect recorded samples.
4. Use **Export** for timing, telemetry, aligned delta and lap pace CSVs, or save the loaded session and selected traces as JSON.

An OpenF1 archive fetch can take several seconds. Previously fetched feeds can be reopened from the local cache. The app shows when an older cached feed is used or when an optional feed is unavailable.

| Shortcut | Action |
| --- | --- |
| Ctrl+1 through Ctrl+9 | Switch workspace |
| Ctrl+Page Up / Ctrl+Page Down | Seek to the previous or next lap start |
| Ctrl+P | Play or pause |
| Ctrl+D | Return to the offline demonstration |
| Esc | Cancel a provider request or disconnect in Live |
| Left and right arrows | Inspect a focused plot or move the replay slider |

## Live timing

Open **Live**, add an OpenF1 access token, choose a discovered session and select **Start live**. Live access requires a provider account with live permissions. Read the [live setup and polling guide](docs/LIVE.md).

## Offline reviews

Save an open session from **Saved** to keep its replay position, bookmarks and loaded traces. Open it later without a provider request. [Offline library guide](docs/SAVED-SESSIONS.md)

## Project status

The **Live** workspace includes a free [weekend guide and official browser timing](docs/LIVE.md), [local gameplay telemetry](docs/SIM-TELEMETRY.md), [public motorsport timing](docs/PUBLIC-MOTORSPORT.md), and optional paid OpenF1 timing in the app.

Race Timeline lets you search published exchanges, pit stops and race-control messages, review the lead-in, and mark moments to revisit. [Timeline guide](docs/RACE-TIMELINE.md). Pit Cycle Review compares reported head-to-head gaps around nearby stops, with replay jumps and race-control context. [Review method](docs/PIT-CYCLES.md). Live timing, historical review and the offline demo are available in this preview. Higher-fidelity positioning and signed automatic delivery are on the [public roadmap](FEATURES.md). [Data coverage and terms](docs/DATA-SOURCES.md), [branding](docs/BRANDING.md), [lap analysis methodology](docs/LAP-ANALYSIS.md), [architecture](ARCHITECTURE.md), [verification](docs/VERIFICATION.md), [maintenance](docs/MAINTENANCE.md) and the [changelog](CHANGELOG.md) describe the implementation in detail.

[Build locally](BUILD.md) · [Develop](DEVELOPMENT.md) · [Contribute](CONTRIBUTING.md) · [Report a security issue](SECURITY.md)

The code is [MIT licensed](LICENSE), © 2026 MotorsportsApp Contributors. The original project was inspired by f1-dash and professional timing systems. Thanks to the contributors to Ergast, OpenF1, Jolpica-F1 and FastF1. Provider data carries its own terms. This community project is independent of Formula 1, the FIA and the teams.
