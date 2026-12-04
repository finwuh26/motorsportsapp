# Changelog

This project follows [Semantic Versioning](https://semver.org/). Changes are recorded here before release.

## 0.2.0 (unreleased)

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
