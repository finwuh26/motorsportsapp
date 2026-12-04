# Lap analysis methodology

## Telemetry and time delta

OpenF1 car speed is sampled at about 3.7 Hz. The workbench offers a time axis for direct inspection of recorded samples and a progress axis for comparing flying laps within the same session.

The progress axis integrates speed over timestamps using trapezoids. Within each sector, each lap's integrated distance is scaled to a shared sector span. The shared spans are weighted by the mean of the two integrated distances. The resulting cumulative delta is **B minus A**. Positive means B reached the same estimated progress later. When both laps qualify for alignment, the delta at each sector boundary and the finish matches the recorded timing within the published rounding tolerance.

The app requires the three sector times to agree with the lap time within 0.05 seconds. It allows up to 0.75 seconds of boundary speed hold at each end of a lap and rejects internal gaps over 1.5 seconds, stationary intervals, and sector distance disagreements over 8%. The total integrated lap distance must be between 1 and 12 km. The app excludes recorded pit-in laps, pit-out laps and opening race laps from alignment. When these checks fail, use elapsed time to inspect the available car samples. Incomplete pit-stop feeds can omit some pit incidents.

Estimated progress inside a sector is sensitive to sample cadence, the recorded lap-start timestamp, speed error and different driving lines. It is a comparative axis, and the app has no surveyed distance, exact corner timing or synchronized world-position solution. The GPS map shows approximate recorded positions for lap A. The chart cursor selects the closest GPS timestamp within one second. Brake is shown as the provider's brake state, with no pedal pressure estimate.

[OpenF1 car data, laps and location](https://openf1.org/docs/) · [FastF1 distance integration](https://github.com/theOehrly/Fast-F1/blob/main/fastf1/core.py) · [FastF1 timing accuracy](https://github.com/theOehrly/Fast-F1/blob/main/docs/data_reference/time_explanation.rst)

## Pace and results

Pace compares recorded durations by lap number. The default filter omits the opening race lap and known pit-in and pit-out laps. The plot leaves gaps for excluded and missing laps. Best and median use only the shown laps. Weather, fuel load, traffic, safety cars and track evolution stay in the observed times.

Results uses OpenF1's separate session-result and starting-grid feeds. For qualifying, the results table shows the latest available phase gap and hovering displays all available phase gaps. On sprint weekends, OpenF1 may associate both starting grids with the qualifying sessions. The workbench matches the race or sprint to its own qualifying session within the meeting. Missing grid data leaves the cell blank. Positions gained require a recorded grid slot and finish position with no DNF, DNS or disqualification flag.

[OpenF1 session results and starting grid](https://openf1.org/docs/#session-result)

## Exports

The aligned CSV carries the estimated progress, both elapsed times, delta, method identifier and the lap sources. The pace CSV contains the active driver's filtered set for each comparison series, lap number, duration, tyre compound where recorded, and pit and opening-lap flags. Archived exports identify OpenF1. Demo exports identify simulated data.
