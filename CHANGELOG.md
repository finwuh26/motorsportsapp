# Changelog

This project follows [Semantic Versioning](https://semver.org/). Changes are recorded here before release.

## 0.9.0 (unreleased)

- Added account-free public motorsport timing with Open Live Timing discovery, timestamped snapshots and separately labelled provider demos.

## 0.8.0 (preview)

- Added the free Weekend guide with local and UTC start times, a link to Formula 1's free browser leaderboard, and a handoff to completed OpenF1 sessions.
- Added an iCalendar export for confirmed start times.
- Added subscription-free local F1 25 and 2026 Season Pack gameplay telemetry with a rolling chart and CSV export.
- Added measured gap context before and after reported position exchanges where both drivers have fresh samples.
- Replaced light native scroll tracks with a dark theme and added Windows scroll, schedule and sim loopback checks.

## 0.7.0 (preview)

- Added driver and text filters in Race Timeline for reported position exchanges, pit stops and race-control messages, with rank-change fallback for older offline copies and gaps in feed availability.
- Added timestamped CSV export, one-click event bookmarks, 10-second replay lead-ins and a shortcut to review both drivers in Strategy.
- Extended the public provider probe and offline round-trip checks to cover position exchanges.

## 0.6.0 (preview)

- Added Pit Cycle Review in Strategy to compare two drivers’ reported gaps before and after nearby stops.
- Added direct replay jumps, race-control context and paired pit cycle CSV exports.
- Added regression coverage for sparse timing, lapped cars, ambiguous stops and replay navigation.

## 0.5.1 (preview)

- Fixed low-contrast text on selected table rows when focus moves to another control.
- Added a Windows smoke check for selected row text contrast.

## 0.5.0 (preview)

- Added a Saved workspace with offline OpenF1 sessions, replay position, loaded traces and bookmarks. Explicit saves survive API cache eviction.
- Added lap-start and race-control jumps, lap stepping shortcuts and named replay bookmarks.
- Added live timing CSV export with source, capture time, provider timing and response timestamps, and connection status.
- Added weekly dependency and public provider checks and regression coverage for persistence and replay navigation.
- Avoided decoding expired cache entries before network refresh and compacting the SQLite cache on read operations.

## 0.4.0

- Added a Live workspace with authenticated session discovery, timing, intervals, last completed lap splits, stints, weather, and race control.
- Added distinct waiting, receiving, stale, reconnecting and disconnected states. Live polling uses the existing OpenF1 rate gate and bypasses the archive cache.
- Unified the main window, access dialog, tray, executable and installer around the Workbench name and icon.
- Added authenticated provider fixtures and a Windows smoke check for isolation between historical replay and Live.

## 0.3.0

- Added a sector-aligned, speed-integrated lap progress axis and B-minus-A delta. Elapsed time stays available if a trace is sparse, includes a pit visit, or lacks matching sectors.
- Linked the primary GPS trace to the telemetry inspection cursor.
- Added a Pace workspace with driver lap-time comparisons, best and median times, and a pit and opening-lap filter.
- Added a Results workspace with OpenF1 classification, race and sprint grid matching, qualifying phase gaps and positions gained where both positions exist.
- Added pace and aligned delta CSV exports, regression tests and Windows smoke coverage for six workspaces.

## 0.2.0

### Added

- Native dark WPF workspaces for timing, telemetry, strategy and championships, with custom title chrome, keyboard navigation and optional tray minimisation.
- Completed OpenF1 archive discovery, timestamp replay, intervals, tyre age, pit stops, race control and weather. Archive and sample modes carry distinct labels.
- Selected-lap telemetry comparisons, sector and mini-sector status, and pointer and keyboard inspection of recorded GPS traces.
- Jolpica driver and constructor standings and season calendars.
- Persistent favourites and workspace preferences, local SQLite response caching, and CSV and JSON export.
- Signed update manifest and payload verification primitives.
- Locked CI builds, automated tests, smoke screenshots, dependency auditing and Windows installer packaging.

### Changed

- Adopted .NET 10 LTS while retaining WPF, MVVM and SQLite.
- Replaced EF and the pre-release chart stack with direct SQLite and WPF drawing primitives. Startup shows the offline demo before any user-requested network work.
- Replaced the retired Ergast client and the placeholder live service with documented archive integrations.
- Migrated configuration and diagnostics to the current user's Local AppData directory.
