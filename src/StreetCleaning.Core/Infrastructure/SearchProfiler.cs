using System.Diagnostics;

namespace StreetCleaning.Core.Infrastructure;

/// <summary>Wall-clock and memory snapshot of a solver run (Section 27 profiling).</summary>
public sealed class SearchProfile
{
    public SearchProfile(IReadOnlyDictionary<string, double> sectionSeconds, double totalSeconds,
        long peakMemoryBytes, long workingSetBytes)
    {
        SectionSeconds = sectionSeconds;
        TotalSeconds = totalSeconds;
        PeakMemoryBytes = peakMemoryBytes;
        WorkingSetBytes = workingSetBytes;
    }

    public IReadOnlyDictionary<string, double> SectionSeconds { get; }
    public double TotalSeconds { get; }
    public long PeakMemoryBytes { get; }
    public long WorkingSetBytes { get; }

    public string Format()
    {
        var lines = SectionSeconds.OrderByDescending(kv => kv.Value)
            .Select(kv => $"  {kv.Key,-22} {kv.Value,8:F3}s");
        return string.Join(Environment.NewLine, new[]
        {
            $"Total {TotalSeconds:F3}s  peakGC={PeakMemoryBytes / (1024.0 * 1024.0):F1} MiB  " +
            $"workingSet={WorkingSetBytes / (1024.0 * 1024.0):F1} MiB",
        }.Concat(lines));
    }
}

/// <summary>Lightweight hierarchical profiler for the hybrid solver pipeline.</summary>
public sealed class SearchProfiler
{
    private readonly Dictionary<string, long> _ticks = new();
    private readonly Stopwatch _total = Stopwatch.StartNew();
    private long _peakGcBytes;

    public void SampleMemory()
    {
        _peakGcBytes = Math.Max(_peakGcBytes, GC.GetTotalMemory(false));
    }

    public IDisposable Measure(string section) => new SectionScope(this, section);

    public SearchProfile Finish()
    {
        _total.Stop();
        SampleMemory();
        long workingSet = Process.GetCurrentProcess().WorkingSet64;
        var seconds = _ticks.ToDictionary(kv => kv.Key, kv => kv.Value / (double)Stopwatch.Frequency);
        return new SearchProfile(seconds, _total.Elapsed.TotalSeconds, _peakGcBytes, workingSet);
    }

    private void Add(string section, long ticks)
    {
        lock (_ticks)
            _ticks[section] = _ticks.GetValueOrDefault(section) + ticks;
    }

    private sealed class SectionScope : IDisposable
    {
        private readonly SearchProfiler _owner;
        private readonly string _section;
        private readonly Stopwatch _sw = Stopwatch.StartNew();

        public SectionScope(SearchProfiler owner, string section)
        {
            _owner = owner;
            _section = section;
        }

        public void Dispose()
        {
            _sw.Stop();
            _owner.Add(_section, _sw.ElapsedTicks);
            _owner.SampleMemory();
        }
    }
}
