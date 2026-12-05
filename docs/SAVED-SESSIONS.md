# Offline reviews

Open a historical session or the demo, scrub to the frame you want to revisit, and select **Saved → Save current session**. The app stores the replay data, current cursor, loaded lap traces and bookmarks. Saving again updates that session's existing copy. To resume, select it in **Saved** and choose **Open offline**.

The **Timing** workspace has jump lists for race-control events and the selected driver's lap starts. Use **Ctrl+Page Up** and **Ctrl+Page Down** to seek across lap starts. Add a name in the bookmark field or leave it blank, then select **Add** at the frame you want to keep. Save the session again to persist bookmark changes.

Copies are kept in your local Workbench profile. SQLite stores a bounded compressed payload alongside catalogue metadata. The library allows up to 20 copies and 128 MiB of compressed payloads, with a 24 MiB per-copy limit. The app keeps explicit saves past ordinary API cache expiry and eviction. Select **Remove copy…** to remove one saved entry.

Recorded trace data is saved only for the laps loaded when you saved the copy. For another lap, open the original archive and fetch its trace. Demo traces remain locally generated. Saved copies retain provider or simulated provenance, and the live feed is outside the offline library.

[Data sources and provider terms](DATA-SOURCES.md)
