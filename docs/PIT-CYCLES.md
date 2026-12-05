# Pit Cycle Review

Open **Strategy** and select drivers A and B. Choose a paired cycle, then use **Replay before** or **Replay after** to inspect its timing. The same driver selections are used in Pace and Telemetry. Focus or hover the race-control summary to read the messages recorded within the window. Use **Export → Paired pit cycles** to export the current pair.

Workbench pairs nearby stops in race sessions when each stop is the other's only candidate within three lap numbers. It excludes windows that extend outside the session or contain another stop by either driver. Before and after targets are at least 30 seconds outside the first and last stop timestamps. If a pit-lane duration is available and greater than 20 seconds, the buffer increases to that duration plus 10 seconds.

At each target, Workbench subtracts A's reported gap to the leader from B's. Positive values mean B trails A. Change is the after gap minus the before gap, so a negative change means B gained time relative to A over the sampled window. Each gap uses the latest observations at or before the target. The two observations must be at most six seconds apart and at most 15 seconds old. A confirmed leader's missing gap counts as zero. Lapped markers, invalid timing and gaps with missing coverage remain blank.

These intervals are observations around the two stops. Traffic, race-control phases, tyres and several laps of pace can all affect the result. Use the replay, race-control messages and stint history to investigate what contributed. A stop pair alone cannot establish an undercut or overcut.

The analysis works with cached and explicitly saved sessions. CSVs include source, analysis method, stop and review timestamps, gaps and recorded messages. The demo continues to be labelled as simulated.

[OpenF1 data documentation](https://openf1.org/docs/) · [Aston Martin strategy guide](https://www.astonmartinf1.com/en-GB/news/feature/strategically-speaking-f1-strategy-explained-with-tom-mccullough)
