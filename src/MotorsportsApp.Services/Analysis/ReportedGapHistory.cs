using System.Globalization;
using MotorsportsApp.Models.Domain;

namespace MotorsportsApp.Services.Analysis;

internal sealed class ReportedGapHistory(IEnumerable<Interval> source, IEnumerable<Position> order)
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan MaxSkew = TimeSpan.FromSeconds(6);
    private readonly Interval[] intervals = source.OrderBy(item => item.Date).ToArray();
    private readonly Position[] positions = order.OrderBy(item => item.Date).ToArray();

    public static double? DifferenceAt(ReportedGapHistory a, ReportedGapHistory b, DateTimeOffset time,
        DateTimeOffset? after = null)
    {
        var left = a.At(time, after);
        var right = b.At(time, after);
        return left is { } first && right is { } second && (first.Date - second.Date).Duration() <= MaxSkew
            ? second.Gap - first.Gap : null;
    }

    private (DateTimeOffset Date, double Gap)? At(DateTimeOffset time, DateTimeOffset? after)
    {
        var observation = Latest(intervals, time, static item => item.Date);
        if (observation is null || time - observation.Date > MaxAge || observation.Date <= after)
            return null;
        if (string.IsNullOrWhiteSpace(observation.GapToLeader))
            return Latest(positions, observation.Date, static item => item.Date)?.Rank == 1
                ? (observation.Date, 0d) : null;
        return double.TryParse(observation.GapToLeader, NumberStyles.Float, CultureInfo.InvariantCulture, out var gap) &&
            gap is >= 0 and <= 3600 ? (observation.Date, gap) : null;
    }

    private static T? Latest<T>(T[] items, DateTimeOffset time, Func<T, DateTimeOffset> date) where T : class
    {
        var first = 0;
        var last = items.Length;
        while (first < last)
        {
            var mid = first + (last - first) / 2;
            if (date(items[mid]) <= time)
                first = mid + 1;
            else
                last = mid;
        }
        return first == 0 ? null : items[first - 1];
    }
}
