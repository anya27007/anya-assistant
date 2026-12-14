// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Минимальный провайдер логирования, который всегда пишет в stderr.
/// Нужен, чтобы в JSON-режиме stdout оставался машинно-читаемым.
/// </summary>
internal sealed class StderrLoggerProvider : ILoggerProvider
{
    /// <inheritdoc />
    public ILogger CreateLogger (string categoryName) => new StderrLogger (categoryName);

    /// <inheritdoc />
    public void Dispose ()
    {
    }

    private sealed class StderrLogger : ILogger
    {
        private readonly string _categoryName;

        public StderrLogger (string categoryName)
        {
            _categoryName = categoryName;
        }

        public IDisposable? BeginScope<TState> (TState state)
            where TState : notnull
            => null;

        public bool IsEnabled (LogLevel logLevel)
            => logLevel != LogLevel.None;

        public void Log<TState> (
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled (logLevel))
            {
                return;
            }

            string message = formatter (state, exception);
            Console.Error.WriteLine (
                TerminalText.Sanitize ($"[{logLevel}] {_categoryName}: {message}"));

            if (exception is not null)
            {
                Console.Error.WriteLine (TerminalText.Sanitize (exception.ToString ()));
            }
        }
    }
}
