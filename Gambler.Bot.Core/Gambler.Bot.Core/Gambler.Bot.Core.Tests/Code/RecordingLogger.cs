using Microsoft.Extensions.Logging;

namespace Gambler.Bot.Core.Tests.Code;

/// <summary>Passes everything on, and keeps the warnings and errors so a failing test can say why.</summary>
public sealed class RecordingLogger(ILogger inner) : ILogger
{
    readonly List<string> _warnings = new();

    public string[] Warnings { get { lock (_warnings) return _warnings.ToArray(); } }

    public void Clear() { lock (_warnings) _warnings.Clear(); }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => inner.BeginScope(state);

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        inner.Log(logLevel, eventId, state, exception, formatter);
        if (logLevel >= LogLevel.Warning)
            lock (_warnings)
                _warnings.Add(formatter(state, exception));
    }
}
