# Local sim telemetry

**Live → Sim telemetry** receives real-time gameplay data from EA Sports F1 25 or its 2026 Season Pack on the same Windows PC. It works without a network service or telemetry subscription. Access to a supported game is required.

1. Turn on UDP telemetry in the game's telemetry settings. Use UDP format **2025** or **2026**.
2. Turn UDP broadcast off and enter **127.0.0.1** as the destination address. Use port **20777**, or the same custom port in both apps.
3. Select **Listen locally** in Workbench and begin driving.
4. The view shows speed, throttle, brake, gear and RPM from the player's car. The chart and CSV contain up to the last 30 seconds of displayed samples, sampled at up to 10 Hz. A break in the signal appears as a break in the chart.

The VM keeps recent data in memory. **Stop**, **Esc**, leaving the tab or closing Workbench ends the listener. Starting a new listener clears the previous trace. The socket binds to the IPv4 loopback address only. Charts and CSVs label the source as local gameplay.

[EA's UDP specification](https://forums.ea.com/blog/f1-games-game-info-hub-en/ea-sports%E2%84%A2-f1%C2%AE25-2026-season-pack-udp-specification/12187347)
