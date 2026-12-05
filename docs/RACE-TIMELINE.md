# Race Timeline

Open **Timeline** with **Ctrl+9** after loading an archive, a saved copy or the simulated demo. Filter by driver or event category, or search for a car number, driver code or words from a race-control message. To see session-wide race control, select **All drivers**. The table shows elapsed session time.

- **Jump to event** moves the playhead to the record. **Playhead −10 s** gives you a lead-in and pauses playback there.
- **Bookmark event** records the actual event timestamp while keeping the current playhead. Save an offline copy to retain bookmarks.
- **Review pair in Strategy** selects both drivers associated with an exchange and opens the Strategy workspace. Select **Telemetry → Compare laps** to load telemetry for the new pair.
- **Export → Filtered race timeline** writes the rows matching the current filters, including their source, session, UTC timestamps, elapsed seconds and any associated drivers.

For two-car exchanges, the gap columns show estimates from the provider's reported gaps to the leader at targets 15 seconds before and after the event. B is the second-listed car. A positive value means B trails A. Workbench combines samples no more than six seconds apart and 15 seconds old, and requires both samples for the after value to occur after the exchange. A missing or lapped gap stays blank. The changes do not identify why the cars changed position.

The exchange feed is optional and may be incomplete. OpenF1 includes position changes associated with pit stops and penalties as well as on-track moves. If a race has no usable exchanges, Workbench displays individual rank changes from published position updates. A rank change carries one driver and implies no cause or rival. This fallback also keeps older saved copies searchable. Workbench omits events outside the replay range and skips conflicting same-time rank observations.

[OpenF1 data documentation](https://openf1.org/docs/#overtakes) · [Offline session guide](SAVED-SESSIONS.md)
