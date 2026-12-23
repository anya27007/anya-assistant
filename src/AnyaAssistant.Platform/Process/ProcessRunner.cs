// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Platform.Process;

/// <summary>Запускает процесс напрямую, без shell, с ограничением времени и размера вывода.</summary>
public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessRunResult> RunAsync(
        ProcessRunRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.FileName))
            throw new ArgumentException("Не указан запускаемый файл.", nameof(request));
        if (string.IsNullOrWhiteSpace(request.WorkingDirectory) || !Directory.Exists(request.WorkingDirectory))
            throw new DirectoryNotFoundException("Рабочий каталог процесса не существует.");
        if (request.Timeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(request), "Таймаут процесса должен быть положительным.");
        if (request.MaxOutputChars < 1)
            throw new ArgumentOutOfRangeException(nameof(request), "Лимит вывода должен быть положительным.");

        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(request.FileName)
        {
            WorkingDirectory = request.WorkingDirectory,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string argument in request.Arguments)
            start.ArgumentList.Add(argument);
        if (request.Environment is not null)
        {
            foreach (var pair in request.Environment)
                start.Environment[pair.Key] = pair.Value;
        }

        using var process = new System.Diagnostics.Process { StartInfo = start };
        try
        {
            if (!process.Start())
                throw new InvalidOperationException($"Не удалось запустить процесс {request.FileName}.");
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException(
                $"Не удалось запустить {request.FileName}: {exception.Message}", exception);
        }

        process.StandardInput.Close();
        using var timeoutCts = new CancellationTokenSource(request.Timeout);
        using var timeoutRegistration = timeoutCts.Token.Register(() => TryKill(process));
        using var cancellationRegistration = cancellationToken.Register(() => TryKill(process));
        Task<(string Text, bool Truncated)> stdoutTask =
            ReadLimitedAsync(process.StandardOutput, request.MaxOutputChars);
        Task<(string Text, bool Truncated)> stderrTask =
            ReadLimitedAsync(process.StandardError, request.MaxOutputChars);

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            try
            {
                await process.WaitForExitAsync(CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
            }
            throw;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var (stdout, stdoutTruncated) = await stdoutTask;
        var (stderr, stderrTruncated) = await stderrTask;
        bool timedOut = timeoutCts.IsCancellationRequested;
        return new ProcessRunResult(
            process.ExitCode,
            stdout,
            stderr,
            timedOut,
            stdoutTruncated || stderrTruncated);
    }

    private static async Task<(string Text, bool Truncated)> ReadLimitedAsync(StreamReader reader, int limit)
    {
        char[] buffer = new char[8192];
        var builder = new StringBuilder(Math.Min(limit, 8192));
        bool truncated = false;
        while (true)
        {
            int read = await reader.ReadAsync(buffer.AsMemory());
            if (read == 0) break;
            int remaining = limit - builder.Length;
            if (remaining > 0)
            {
                int take = Math.Min(remaining, read);
                builder.Append(buffer, 0, take);
                if (take < read) truncated = true;
            }
            else
            {
                truncated = true;
            }
        }
        return (builder.ToString(), truncated);
    }

    private static void TryKill(System.Diagnostics.Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
        catch (Win32Exception)
        {
        }
    }
}
