# Live timing

OpenF1 offers historical data publicly and reserves live data for accounts with live access. OpenF1 describes the live window as beginning 30 minutes before a session and ending 30 minutes after it. Workbench uses published session timestamps for discovery and stops polling when the selected session's window ends. A schedule change or provider delay can affect when data appears.

[OpenF1 plans and limits](https://openf1.org/) · [Account and token guide](https://openf1.org/account) · [Authentication reference](https://openf1.org/auth.html)

## Free weekend guide

Open **Live → Weekend guide** and load a season. Jolpica supplies scheduled practice, qualifying, sprint and race start times where published. Workbench shows your computer's local time and UTC. Use **Export weekend calendar** to save announced starts in an iCalendar file. These are schedule entries, so a countdown cannot confirm that a session has started or account for same-day delays.

**Open official live timing** opens Formula 1's website in your browser. Its free leaderboard uses an F1 Unlocked account. **Check for free replay** refreshes the OpenF1 catalogue and looks for a matching completed session once the scheduled start has passed. OpenF1's public archive excludes its live window. If multiple completed sessions match, select the session yourself in Timing.

[Formula 1 Live Timing](https://www.formula1.com/en/timing/f1-live) · [Jolpica races endpoint](https://github.com/jolpica/jolpica-f1/blob/main/docs/endpoints/races.md)

## In-app OpenF1 timing

1. Obtain a short-lived access token through your OpenF1 setup. The provider's account guide shows how to exchange your API credentials in a trusted environment.
2. In Workbench, open **Live → OpenF1 live data**, select **Access token…**, and paste the token. The app searches the live window when you submit it.
3. Choose a session and select **Start live**. The session's latest timing, reported positions, intervals, last complete laps, stints, track conditions and race-control notices appear as OpenF1 supplies them.
4. Select **Disconnect** or press **Esc** in the Live workspace to stop and discard the token. The last received frame is retained and labelled as disconnected. An expired or rejected token needs a fresh one.

A current session can be visible before timing begins. An empty discovery result means the provider returned no sessions in the current window. Timing rows can omit gaps or sectors where the provider has no observation. The live workspace does not change the separately loaded historical session or the offline demo.

## Authentication and polling

The desktop client accepts an externally minted token. It sends that token only as a per-request Bearer header to approved OpenF1 HTTPS endpoints. It has no login password field, and its HTTP client disables redirects. The token is held in process memory. Live payloads bypass the on-disk archive cache, and diagnostics contain operation names and exception types.

OpenF1 recommends MQTT or WebSockets for high-frequency live applications. Workbench uses rate-limited REST for a single selected session and shares the same OpenF1 request gate as archived reads. Requests start at least 2.1 seconds apart. A 429 pauses the gate and honors the provider's retry window. Timing, control, laps, weather and stint feeds have separate refresh schedules. The provider cadence and shared request gate determine how fresh each panel can be.

The board distinguishes the provider's latest timing timestamp from the latest successful HTTP response. After 60 seconds without a new timing timestamp it marks the frame stale. HTTP interruptions show a reconnecting state while retaining the previous observations. General ranking comes from OpenF1 timing positions. Final official classification belongs in the archived **Results** workspace when available.

[OpenF1 endpoint reference](https://openf1.org/docs/) · [Authenticated rate limits](https://openf1.org/account)
