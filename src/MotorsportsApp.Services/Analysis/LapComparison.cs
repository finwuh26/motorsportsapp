using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.Analysis;

public record DeltaPoint(double Progress, double SecondsA, double SecondsB)
{
    public double Delta => SecondsB - SecondsA;
}

public sealed record LapComparison(LapTrace A, LapTrace B, LapAxis AxisA, LapAxis AxisB, IReadOnlyList<DeltaPoint> Points, IReadOnlyList<double> SectorProgress)
{
    public DeltaPoint At(double progress) => new(progress, AxisA.ElapsedAt(progress), AxisB.ElapsedAt(progress));
}

public sealed class LapAxis
{
    private readonly double[] elapsed;
    private readonly double[] progress;

    internal LapAxis(double[] elapsed, double[] progress)
    {
        this.elapsed = elapsed;
        this.progress = progress;
    }

    public double ProgressAt(double seconds) => Interpolate(elapsed, progress, seconds);
    public double ElapsedAt(double fraction) => Interpolate(progress, elapsed, fraction);

    private static double Interpolate(double[] input, double[] output, double query)
    {
        if (!double.IsFinite(query))
            throw new ArgumentOutOfRangeException(nameof(query));
        if (query <= input[0])
            return output[0];
        if (query >= input[^1])
            return output[^1];
        var found = Array.BinarySearch(input, query);
        if (found >= 0)
            return output[found];
        var right = ~found;
        var left = right - 1;
        var fraction = (query - input[left]) / (input[right] - input[left]);
        return output[left] + fraction * (output[right] - output[left]);
    }
}

public static class LapComparisonBuilder
{
    private const double MaximumSampleGap = 1.5;
    private const double MaximumBoundaryGap = 0.75;

    public static (LapComparison? Comparison, string Note) Compare(LapTrace? first, LapTrace? second, SessionData session)
    {
        if (first is null || second is null)
            return (null, "Load two timed laps to compare progress.");
        if (IsPitLap(first.Lap, session) || IsPitLap(second.Lap, session) ||
            IsRaceStart(first.Lap, session) || IsRaceStart(second.Lap, session))
            return (null, "Progress comparison needs two flying laps without pit visits.");
        if (!TrySectors(first.Lap, out var splitsA) || !TrySectors(second.Lap, out var splitsB))
            return (null, "Progress comparison needs a complete set of consistent sector times.");
        if (!TrySpeed(first, splitsA, out var a) || !TrySpeed(second, splitsB, out var b))
            return (null, "Speed coverage is too sparse for progress comparison.");

        var common = new double[4];
        for (var i = 1; i < common.Length; i++)
        {
            var distanceA = a.SplitDistances[i] - a.SplitDistances[i - 1];
            var distanceB = b.SplitDistances[i] - b.SplitDistances[i - 1];
            var mean = (distanceA + distanceB) / 2;
            if (mean <= 0 || Math.Abs(distanceA - distanceB) / mean > .08)
                return (null, "Estimated sector distances differ too much for progress comparison.");
            common[i] = common[i - 1] + mean;
        }
        for (var i = 1; i < common.Length - 1; i++)
            common[i] /= common[^1];
        common[^1] = 1;
        var axisA = BuildAxis(a, splitsA, common);
        var axisB = BuildAxis(b, splitsB, common);
        var points = Enumerable.Range(0, 201).Select(index => index / 200d).Concat(common)
            .Distinct().Order().Select(progress => new DeltaPoint(progress, axisA.ElapsedAt(progress), axisB.ElapsedAt(progress)))
            .ToArray();
        return (new LapComparison(first, second, axisA, axisB, points, common[1..3]), "Estimated within sectors · B − A · positive means B trails");
    }

    public static bool IsRaceStart(Lap lap, SessionData session) => lap.LapNumber == 1 &&
        string.Equals(session.Session.SessionType, "Race", StringComparison.OrdinalIgnoreCase);

    public static bool IsPitLap(Lap lap, SessionData session) => lap.IsPitOutLap ||
        session.PitStops.Any(stop => stop.DriverNumber == lap.DriverNumber && stop.LapNumber == lap.LapNumber);

    private static bool TrySectors(Lap lap, out double[] splits)
    {
        splits = [];
        if (lap is not { Sector1: > 0, Sector2: > 0, Sector3: > 0, LapDuration: > 0 and <= 900, DateStart: not null })
            return false;
        var sum = lap.Sector1.Value + lap.Sector2.Value + lap.Sector3.Value;
        if (!double.IsFinite(sum) || Math.Abs(sum - lap.LapDuration.Value) > 0.05)
            return false;
        splits = [0, lap.Sector1.Value, lap.Sector1.Value + lap.Sector2.Value, lap.LapDuration.Value];
        return splits[2] < splits[3];
    }

    private static bool TrySpeed(LapTrace trace, double[] splits, out IntegratedSpeed result)
    {
        result = null!;
        var start = trace.Lap.DateStart!.Value;
        var end = splits[^1];
        var samples = trace.Samples.Where(sample => sample.Speed is >= 0 and <= 500)
            .Select(sample => new SpeedPoint(SnapToBoundary((sample.Date - start).TotalSeconds, splits), sample.Speed!.Value / 3.6))
            .Where(sample => sample.Seconds >= 0 && sample.Seconds <= end)
            .OrderBy(sample => sample.Seconds).DistinctBy(sample => sample.Seconds).ToList();

        if (samples.Count < 3 || samples[0].Seconds > MaximumBoundaryGap ||
            end - samples[^1].Seconds > MaximumBoundaryGap)
            return false;
        if (samples[0].Seconds > 0)
            samples.Insert(0, new SpeedPoint(0, samples[0].MetresPerSecond));
        if (samples[^1].Seconds < end)
            samples.Add(new SpeedPoint(end, samples[^1].MetresPerSecond));

        var times = new List<double>(samples.Count + 2) { 0 };
        var metres = new List<double>(samples.Count + 2) { 0 };
        var boundaries = new double[4];
        var sector = 1;
        var travelled = 0d;
        for (var i = 1; i < samples.Count; i++)
        {
            var left = samples[i - 1];
            var right = samples[i];
            var gap = right.Seconds - left.Seconds;
            if (gap > MaximumSampleGap || left.MetresPerSecond + right.MetresPerSecond == 0)
                return false;
            var acceleration = (right.MetresPerSecond - left.MetresPerSecond) / gap;
            var endDistance = travelled + gap * (left.MetresPerSecond + right.MetresPerSecond) / 2;
            while (sector < 3 && splits[sector] <= right.Seconds)
            {
                var width = splits[sector] - left.Seconds;
                var distance = travelled + width * (left.MetresPerSecond + acceleration * width / 2);
                boundaries[sector] = splits[sector] == right.Seconds ? endDistance : distance;
                if (splits[sector] < right.Seconds)
                {
                    times.Add(splits[sector]);
                    metres.Add(distance);
                }
                sector++;
            }
            travelled = endDistance;
            times.Add(right.Seconds);
            metres.Add(travelled);
        }
        if (travelled is < 1000 or > 12000)
            return false;
        boundaries[3] = travelled;
        result = new IntegratedSpeed(times.ToArray(), metres.ToArray(), boundaries);
        return true;
    }

    private static double SnapToBoundary(double seconds, double[] splits)
    {
        // Avoid duplicate knots where a tick timestamp and an arithmetic sector boundary differ by roundoff.
        foreach (var boundary in splits)
            if (Math.Abs(seconds - boundary) < .0000001)
                return boundary;
        return seconds;
    }

    private static LapAxis BuildAxis(IntegratedSpeed speed, double[] splits, double[] common)
    {
        var progress = new double[speed.Times.Length];
        var sector = 1;
        for (var i = 0; i < progress.Length - 1; i++)
        {
            if (speed.Times[i] > splits[sector])
                sector++;
            var left = speed.SplitDistances[sector - 1];
            var width = speed.SplitDistances[sector] - left;
            var fraction = (speed.Metres[i] - left) / width;
            progress[i] = common[sector - 1] + fraction * (common[sector] - common[sector - 1]);
        }
        progress[^1] = 1;
        return new LapAxis(speed.Times, progress);
    }

    private sealed record SpeedPoint(double Seconds, double MetresPerSecond);
    private sealed record IntegratedSpeed(double[] Times, double[] Metres, double[] SplitDistances);
}
