using System.Globalization;
using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.Analysis;

public static class DemoSession
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 13, 0, 0, TimeSpan.Zero);

    public static SessionData Create()
    {
        Driver[] drivers =
        [
            new(17, "ARD", "Alex Arden", "Northstar", "F87966"),
            new(21, "KAI", "Mika Kai", "Vektor", "58C5E6"),
            new(34, "COR", "Taylor Corin", "Northstar", "F87966"),
            new(48, "SOL", "Avery Sol", "Vektor", "58C5E6"),
            new(52, "VAH", "Rowan Vahl", "Apex Coast", "F0C371"),
            new(63, "ISH", "Sasha Ishii", "Apex Coast", "F0C371"),
            new(72, "RAM", "Noah Ramos", "Marrow GP", "9ECC91"),
            new(81, "VER", "Jules Verrier", "Marrow GP", "9ECC91")
        ];
        var laps = new List<Lap>();
        var positions = new List<Position>();
        var intervals = new List<Interval>();
        var stints = new List<Stint>();
        var pits = new List<PitStop>();
        for (var index = 0; index < drivers.Length; index++)
        {
            var number = drivers[index].DriverNumber;
            var pitLap = 5 + index % 3;
            var lapStart = Start.AddSeconds(index * 0.6);
            stints.Add(new(number, 1, 1, pitLap, index < 4 ? "MEDIUM" : "HARD", index % 4));
            stints.Add(new(number, 2, pitLap + 1, 12, index < 4 ? "HARD" : "SOFT", 0));
            for (var lap = 1; lap <= 12; lap++)
            {
                var s1 = 25.1 + Math.Sin(lap * 1.9 + index) * .3 + index * .07;
                var s2 = 32.35 + Math.Cos(lap * 1.7 + index) * .4 + index * .11 + (lap == pitLap ? 19.3 : 0);
                var s3 = 28.9 + Math.Sin(lap * .8 + index) * .28;
                laps.Add(new(number, lap, lapStart, s1 + s2 + s3, s1, s2, s3, lap == pitLap + 1,
                    [2049, 2049, 2048, 2051, 2049, 2049], [2048, 2049, 2049, 2048, 2049, 2049, 2049],
                    [2049, 2049, 2049, 2048, 2049, 2049]));
                if (lap == pitLap)
                    pits.Add(new(number, lap, lapStart.AddSeconds(66), 19.3 + index * .18, 2.2 + index * .1));
                lapStart = lapStart.AddSeconds(s1 + s2 + s3);
            }
        }
        var end = laps.Max(item => item.CompletedAt!.Value);
        var duration = (int)(end - Start).TotalSeconds;
        var exchanges = new List<PositionExchange>();
        var previousOrder = new int[drivers.Length];
        for (var tick = 0; tick <= duration; tick += 4)
        {
            var time = Start.AddSeconds(tick);
            var order = drivers.Select((driver, index) =>
                    (driver, gap: index * 1.9 + Math.Sin(tick / 68d + index) * 2.5 + index * tick / 650d))
                .OrderBy(item => item.gap).ToArray();
            for (var rank = 0; rank < order.Length - 1; rank++)
            {
                var ahead = order[rank].driver.DriverNumber;
                var behind = order[rank + 1].driver.DriverNumber;
                if (previousOrder[rank] == behind && previousOrder[rank + 1] == ahead)
                    exchanges.Add(new(0, time, ahead, behind, rank + 1));
            }
            for (var rank = 0; rank < order.Length; rank++)
            {
                var (driver, gap) = order[rank];
                previousOrder[rank] = driver.DriverNumber;
                positions.Add(new(driver.DriverNumber, time, rank + 1));
                intervals.Add(new(driver.DriverNumber, time,
                    rank == 0 ? null : (gap - order[0].gap).ToString("+0.000", CultureInfo.InvariantCulture),
                    rank == 0 ? null : (gap - order[rank - 1].gap).ToString("+0.000", CultureInfo.InvariantCulture)));
            }
        }
        var weather = Enumerable.Range(0, duration / 60 + 1).Select(minute =>
            new Weather(Start.AddMinutes(minute), 23 + minute * .1, 36.8 + minute * .12, 0, 47, 2.8 + minute * .04)).ToArray();
        ControlMessage[] messages =
        [
            new(Start, "Flag", "GREEN", "LIGHTS OUT · DEMO RACE UNDERWAY"),
            new(Start.AddSeconds(232), "Flag", "YELLOW", "YELLOW FLAG · SECTOR 2"),
            new(Start.AddSeconds(253), "Flag", "GREEN", "TRACK CLEAR · GREEN FLAG"),
            new(Start.AddSeconds(419), "Other", null, "PIT WINDOW OPEN FOR THE LEADING CARS"),
            new(Start.AddSeconds(650), "Other", null, "CAR 52 · LAP TIME DELETED · TRACK LIMITS"),
            new(end, "Flag", "CHEQUERED", "CHEQUERED FLAG · END OF DEMONSTRATION")
        ];
        return new(new(0, "Demo Race", "Race", "Meridian Circuit", null, 2026, Start, end),
            drivers, positions.ToArray(), intervals.ToArray(), laps.ToArray(), stints.ToArray(), weather,
            messages, pits.ToArray(), IsSample: true)
        {
            PositionExchanges = exchanges.ToArray(),
            StartingGrid = drivers.Select((driver, index) => new GridSlot(driver.DriverNumber, index + 1)).ToArray(),
            Results = positions.TakeLast(drivers.Length).OrderBy(position => position.Rank)
                .Select(position => new SessionResult(position.DriverNumber, position.Rank, 12,
                    new[] { 25d, 18, 15, 12, 10, 8, 6, 4 }[position.Rank - 1],
                    intervals.Last(interval => interval.DriverNumber == position.DriverNumber).GapToLeader,
                    false, false, false)).ToArray()
        };
    }

    public static LapTrace Trace(Driver driver, Lap lap)
    {
        var count = (int)(lap.LapDuration!.Value * 4);
        var samples = new CarSample[count + 1];
        var route = new Location[count + 1];
        for (var i = 0; i <= count; i++)
        {
            var progress = (double)i / count;
            var angle = Math.Tau * progress;
            var wave = .57 + .25 * Math.Sin(angle * 5 - .2) + .13 * Math.Cos(angle * 11 + driver.DriverNumber * .06);
            var speed = 90 + 241 * wave;
            var throttle = Math.Clamp(wave * 170 - 30, 0, 100);
            var gear = Math.Clamp((int)(speed / 40), 2, 8);
            var time = lap.DateStart!.Value.AddSeconds(lap.LapDuration.Value * progress);
            samples[i] = new(time, speed, throttle, wave < .42 ? 100 : 0, gear, 7300 + (int)(speed % 39 * 115),
                throttle >= 95 && (progress is > .15 and < .25 or > .57 and < .71) ? 12 : 0);
            var x = 620 * Math.Cos(angle) + 116 * Math.Sin(angle * 3) + 97 * Math.Cos(angle * 2);
            var y = 240 * Math.Sin(angle) - 105 * Math.Cos(angle * 2) + 80 * Math.Sin(angle * 4);
            route[i] = new(time, x, y);
        }
        return new(driver, lap, samples, route);
    }
}
