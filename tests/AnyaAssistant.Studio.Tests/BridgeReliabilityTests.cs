// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Abstractions.Tools;
using AnyaAssistant.Runtime;
using AnyaAssistant.UiBridge;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class BridgeReliabilityTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();

    public BridgeReliabilityTests() => TestIsolation.ClearAnyaEnvironment();

    public void Dispose()
    {
        TestIsolation.ClearAnyaEnvironment();
        _temp.Delete(true);
    }

    [Fact]
    public async Task CancelStopsWaitingRequestAndRejectsConcurrentExclusiveRequests()
    {
        using var session = new StudioSession(_temp.FullName, catalog: new EmptyCatalog(), secrets: new EmptySecretStore());
        var messages = new List<string>();
        var confirm = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var bridge = new ChatBridge(session, message =>
        {
            lock (messages) messages.Add(message);
            using var document = JsonDocument.Parse(message);
            if (document.RootElement.GetProperty("type").GetString() == "confirm")
                confirm.TrySetResult(document.RootElement.GetProperty("data").GetProperty("key").GetString()!);
        }, "test");

        var arguments = JsonSerializer.Serialize(new { path = "cancel.txt", content = "не писать", overwrite = true });
        var run = bridge.ReceiveAsync(JsonSerializer.Serialize(new
        {
            channel = "test", id = 2, type = "toolRun", name = ToolNames.WriteFile, arguments
        }));
        await confirm.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await bridge.ReceiveAsync("""{"channel":"test","id":3,"type":"toolRun","name":"system.get_datetime","arguments":"{}"}""");
        lock (messages)
        {
            using var busy = JsonDocument.Parse(messages[^1]);
            Assert.Equal("error", busy.RootElement.GetProperty("type").GetString());
            Assert.Contains("Дождитесь завершения запроса", busy.RootElement.GetProperty("data").GetString());
        }

        await bridge.ReceiveAsync("""{"channel":"test","id":2,"type":"cancel"}""");
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        lock (messages)
        {
            using var cancelled = JsonDocument.Parse(messages[^1]);
            Assert.Equal("error", cancelled.RootElement.GetProperty("type").GetString());
            Assert.Contains("отменён", cancelled.RootElement.GetProperty("data").GetString());
        }
        Assert.False(File.Exists(Path.Combine(session.Workspace, "cancel.txt")));
    }
}
