# Baseline audit

Baseline: `a659eb5`. Scope: all tracked files on main, all fetched branch histories, project references, API integrations, data models, Windows startup, and build scripts.

| Priority | Finding | Implementation order |
| --- | --- | --- |
| P0 | The live timing mock reported a connection and emitted no data. OpenF1 routes dropped the `/v1` base path, DTOs lacked snake-case mapping, and scheduled future sessions could be labelled live. | Build a historical-session provider and an explicitly labelled offline demo. Gate live on documented authenticated access. |
| P0 | The default Ergast host was retired. The composite API treated empty results as interchangeable across unrelated providers. OpenF1 session keys and calendar rounds are different identities. | Use OpenF1 for timing and Jolpica for calendar and standings, with distinct data models. |
| P0 | .NET 8 is outside Microsoft support as of December 2026. Original package references included EF Core SQLite 8.0.0 and pre-release LiveCharts. | Move to .NET 10 LTS, simplify dependencies, generate lock files and audit the full graph. |
| P1 | Startup created an unused EF database in the working directory. Caches were process-only, lacked size bounds and could retain empty results after provider failures. | Open a bounded SQLite response cache on demand under Local AppData. Honor rate limits and reuse cached results during outages. |
| P1 | Startup blocked on remote metadata, API errors went to logs only, and leaderboard updates rebuilt an observable collection per incident. No test or CI infrastructure was present. | Show demo immediately, expose provider state, index replay data, render a single frame at a time and add regression tests. |
| P2 | The WPF shell had two hard-coded columns and stock styling. No data analysis, export, real installer, verified updates or release pipeline existed. | Deliver a native workbench, portable build and installer. Keep signing and live validation as release gates. |

WPF remains suitable for a Windows-only desktop tool. It gives native controls, keyboard and UI Automation support and a retained-mode renderer. Keep MVVM to test the workspace independently. SQLite remains useful for persistent caching, while direct parameterized commands suit key-value responses. Five existing project boundaries remain in place. The previous EF prototype database is left untouched. The original license and credits are preserved.

See [data sources](DATA-SOURCES.md) for provider terms and [verification](VERIFICATION.md) for measured results and remaining validation.
