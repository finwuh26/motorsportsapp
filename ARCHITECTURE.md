# Architecture

| Project | Responsibility |
| --- | --- |
| Desktop | Native WPF composition, reusable dark control templates, title chrome, tray lifecycle, file dialogs and custom plots. |
| Core | CommunityToolkit MVVM commands, session selection, favourites, playback and workspace preferences. |
| Services | Provider-specific contracts, bounded asynchronous HTTP, local archive orchestration, export and update verification. |
| Models | Provider-neutral records and an immutable-by-convention replay index. |
| Data | Parameterized SQLite response storage, atomic preference writes and bounded local diagnostics. |

The shell starts with the deterministic offline demo. Network requests begin only after an explicit action. Each provider has its own routing and rate gate. Responses are size limited, validated and written to the cache before they reach the view model. Cancellation flows from desktop commands to HTTP and SQLite scheduling. Optional archive feeds can fail independently. The UI preserves the old session until a new one is ready.

Replay indexes events by driver once. Each frame uses binary lookup of the most recent recorded value at or before the cursor. Completed laps appear only after an observed start plus a positive lap time. Tyre age uses a recorded lap boundary and provider stint starting age. Positions, gaps and intervals can arrive at different times and are shown as last known observations. Unavailable values remain blank. Adjusting the replay slider creates a new frame without re-fetching data.

Plots render into retained WPF geometries and cache their static layers between pointer updates. Brake, gear and DRS status use step lines. A gap in samples breaks the line. The car chart supports elapsed time and a sector-calibrated progress axis when both speed feeds pass coverage checks. A linked cursor locates the nearest recorded GPS sample on lap A. Pace and classification are computed at session or selection changes, independently of replay frames. GPS geometry uses OpenF1 relative coordinates and the active lap, with hover and keyboard inspection. The timing grid uses recycled rows. The replay timer stops when playback pauses or the window is minimized.

## Storage and distribution

Storage lives under `%LOCALAPPDATA%\MotorsportsWorkbench`. Raw response payloads are limited to 80 MiB and 240 entries. SQLite pages, indexes and the WAL add overhead. HTTP and disk gates bound concurrent requests and database work within a process. The old prototype database remains separate.

The Windows x64 artifact is built from the pinned SDK and checked-in lock files. A portable bundle embeds the desktop runtime and extracts native dependencies as needed. NSIS packages the same portable artifact for per-user installation.

The stable update protocol starts with [the manifest verifier](docs/UPDATES.md). A signing key, delivery location and installer consent flow are release tasks.

Live session discovery and polling run on a separate view model and bounded timing state. The HTTP transport shares OpenF1 pacing between archival and live requests, and live responses bypass the cache. [Read the live flow](docs/LIVE.md).

Saved reviews use a separate SQLite table and explicit capacity limits. The versioned local payload preserves the cursor, notes and loaded traces. Replay cues are computed from recorded lap starts and race-control messages when the session or selected driver changes. [Offline review behavior](docs/SAVED-SESSIONS.md)
