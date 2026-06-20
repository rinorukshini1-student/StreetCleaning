using System.Globalization;

namespace StreetCleaning.Core.Infrastructure;

public enum LogLevel
{
    Trace = 0,
    Debug = 1,
    Info = 2,
    Warn = 3,
    Error = 4,
    None = 5,
}

/// <summary>Minimal logging abstraction so the engine never writes to the console directly.</summary>
public interface ILogger
{
    LogLevel MinimumLevel { get; }

    void Log(LogLevel level, string message);
}

public static class LoggerExtensions
{
    public static void Trace(this ILogger l, string m) => l.Log(LogLevel.Trace, m);
    public static void Debug(this ILogger l, string m) => l.Log(LogLevel.Debug, m);
    public static void Info(this ILogger l, string m) => l.Log(LogLevel.Info, m);
    public static void Warn(this ILogger l, string m) => l.Log(LogLevel.Warn, m);
    public static void Error(this ILogger l, string m) => l.Log(LogLevel.Error, m);
}

/// <summary>A logger that discards everything (default for library use and tests).</summary>
public sealed class NullLogger : ILogger
{
    public static readonly NullLogger Instance = new();

    public LogLevel MinimumLevel => LogLevel.None;

    public void Log(LogLevel level, string message) { }
}

/// <summary>Thread-safe console logger with timestamps and level filtering.</summary>
public sealed class ConsoleLogger : ILogger
{
    private readonly object _gate = new();
    private readonly TextWriter _out;

    public ConsoleLogger(LogLevel minimumLevel = LogLevel.Info, TextWriter? output = null)
    {
        MinimumLevel = minimumLevel;
        _out = output ?? Console.Out;
    }

    public LogLevel MinimumLevel { get; }

    public void Log(LogLevel level, string message)
    {
        if (level < MinimumLevel) return;
        string line = string.Create(CultureInfo.InvariantCulture,
            $"[{DateTime.Now:HH:mm:ss.fff}] {level,-5} {message}");
        lock (_gate)
        {
            _out.WriteLine(line);
        }
    }
}
