using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Runtime;

/// <summary>
/// Простой файловый журнал Studio в общем каталоге данных. Ошибки записи
/// проглатываются: журнал не должен ронять запуск приложения.
/// </summary>
public sealed class StudioFileLoggerProvider(string directory) : ILoggerProvider
{
    private readonly object _gate = new();
    private readonly string _path = Path.Combine(directory, "studio.log");

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose() { }

    private void Write(string line)
    {
        try
        {
            Directory.CreateDirectory(directory);
            lock (_gate) File.AppendAllText(_path, line + Environment.NewLine);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed class FileLogger(StudioFileLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var text = $"{DateTimeOffset.Now:O} {logLevel} {category}: {formatter(state, exception)}";
            if (exception != null) text += Environment.NewLine + exception;
            owner.Write(text);
        }
    }
}
