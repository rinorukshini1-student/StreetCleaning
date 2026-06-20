using System.Diagnostics;

namespace StreetCleaning.Core.Infrastructure;

/// <summary>
/// A combined wall-clock deadline and cooperative cancellation source. The whole search is
/// bounded by a global time limit; components poll <see cref="IsExpired"/> or observe the
/// linked <see cref="Token"/>. External cancellation (e.g. Ctrl+C) is honored too.
/// </summary>
public sealed class TimeBudget : IDisposable
{
    private readonly Stopwatch _stopwatch;
    private readonly CancellationTokenSource _deadlineCts;
    private readonly CancellationTokenSource _linkedCts;
    private readonly TimeSpan _limit;

    public TimeBudget(TimeSpan limit, CancellationToken externalToken = default)
    {
        _limit = limit;
        _stopwatch = Stopwatch.StartNew();
        _deadlineCts = new CancellationTokenSource(limit > TimeSpan.Zero ? limit : Timeout.InfiniteTimeSpan);
        _linkedCts = CancellationTokenSource.CreateLinkedTokenSource(_deadlineCts.Token, externalToken);
    }

    public static TimeBudget FromSeconds(double seconds, CancellationToken externalToken = default) =>
        new(TimeSpan.FromSeconds(seconds), externalToken);

    /// <summary>A token that fires when the deadline passes or external cancellation occurs.</summary>
    public CancellationToken Token => _linkedCts.Token;

    public TimeSpan Elapsed => _stopwatch.Elapsed;

    public TimeSpan Remaining
    {
        get
        {
            var rem = _limit - _stopwatch.Elapsed;
            return rem > TimeSpan.Zero ? rem : TimeSpan.Zero;
        }
    }

    public bool IsExpired => _linkedCts.IsCancellationRequested || _stopwatch.Elapsed >= _limit;

    /// <summary>Throws <see cref="OperationCanceledException"/> if the budget is exhausted.</summary>
    public void ThrowIfExpired() => _linkedCts.Token.ThrowIfCancellationRequested();

    /// <summary>A child budget that expires at the sooner of this budget or the given span.</summary>
    public TimeBudget Slice(double seconds)
    {
        double remaining = Remaining.TotalSeconds;
        return TimeBudget.FromSeconds(Math.Min(seconds, remaining), Token);
    }

    public void Dispose()
    {
        _linkedCts.Dispose();
        _deadlineCts.Dispose();
    }
}
