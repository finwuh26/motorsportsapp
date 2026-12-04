# Public roadmap

| Priority | Work | Completion criteria |
| --- | --- | --- |
| P0 | Windows release qualification | Run on supported Windows 10 and 11 x64 systems, verify tray and install/uninstall in desktop sessions, review high-DPI and high-contrast accessibility, and measure cold startup and memory on older hardware. |
| P0 | Signed update delivery | Set up publisher-controlled signing and an HTTPS distribution channel. Verify the pinned key and staged binary, offer an explicit install action, and validate key rotation and revocation. |
| P1 | Live qualification and streaming | Exercise the REST client against a paid active session. Evaluate an optional MQTT client if push latency is needed. |
| P1 | Higher-fidelity positional alignment | Validate matched corner timing against a surveyed track reference and synchronized position samples where legitimate data supports it. Sector-aligned estimates and official session results are available now. |
| P2 | More flexible workspaces | Add named layout profiles, per-column persistence and role-specific dashboard presets. Retain the existing keyboard access. |
| P2 | Offline archive management | Add a saved-sessions list and deliberate offline selection and clearing controls. Respect data terms for any import and sharing feature. |

The current workbench supports OpenF1 live session discovery and polling, archive replay, a simulated demo, two-driver lap comparisons, GPS lap traces, sector-aligned estimated deltas, filtered pace, starting grids and classification, stints and pit timing, season context, favourites, CSV and JSON, cache and Windows packaging.
