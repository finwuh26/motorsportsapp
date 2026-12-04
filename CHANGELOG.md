# Changelog

This project follows [Semantic Versioning](https://semver.org/). Changes are recorded here before release.

## 0.3.0 (unreleased)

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
