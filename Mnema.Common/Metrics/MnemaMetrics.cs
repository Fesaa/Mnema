using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Mnema.Common.Metrics;

public static class MnemaMetrics
{
    public const string MeterName = "Mnema";

    public const string Success = "success";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";

    // The SDK default buckets (0, 5, 10 ... 10000) assume milliseconds, every value here is in seconds
    public static readonly IReadOnlyList<double> RequestBuckets =
        [0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30, 60];

    public static readonly IReadOnlyList<double> TaskBuckets =
        [0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30, 60, 120, 300, 600];

    public static readonly IReadOnlyList<double> JobBuckets =
        [1, 5, 15, 30, 60, 120, 300, 600, 1800, 3600, 7200, 14400];

    public static KeyValuePair<string, object?> Outcome(string outcome) => new("outcome", outcome);

    public static KeyValuePair<string, object?> Outcome(Exception? exception) => Outcome(OutcomeOf(exception));

    public static string OutcomeOf(Exception? exception) => exception switch
    {
        null => Success,
        OperationCanceledException => Cancelled,
        _ => Failed,
    };

    public static KeyValuePair<string, object?> Tag(string key, Enum value) => new(key, value.ToString());

    public static async Task<T> TimeAsync<T>(Func<Task<T>> action, Action<Exception?, TimeSpan> record)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await action();
            record(null, Stopwatch.GetElapsedTime(started));
            return result;
        }
        catch (Exception ex)
        {
            record(ex, Stopwatch.GetElapsedTime(started));
            throw;
        }
    }

    public static async Task TimeAsync(Func<Task> action, Action<Exception?, TimeSpan> record)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            await action();
            record(null, Stopwatch.GetElapsedTime(started));
        }
        catch (Exception ex)
        {
            record(ex, Stopwatch.GetElapsedTime(started));
            throw;
        }
    }
}
