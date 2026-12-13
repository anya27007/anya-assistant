// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Cli.Hosting;
using AnyaAssistant.Cli.Ui;

namespace AnyaAssistant.Cli.Tests.Hosting;

[TestClass]
public sealed class ApplicationChatBackendTests
{
    [TestMethod]
    public async Task SendAsync_MapsToolActivitiesAndConfirmation ()
    {
        FakeTool tool = new ();
        FakeBrain brain = new (
            new BrainResponse
            {
                ToolCalls =
                [
                    new ToolCallRequest { ToolName = tool.Name, Arguments = "{}" }
                ]
            },
            new BrainResponse { Text = "Готово" });

        ToolRegistry registry = new ();
        registry.Register (tool);

        AgentService agent = new (
            brain,
            registry,
            new PermissionService (new RiskClassifier ()));

        ApplicationChatBackend backend = new (agent);
        int confirmations = 0;

        ChatReply reply = await backend.SendAsync (
            "открой",
            (request, _) =>
            {
                confirmations++;
                Assert.AreEqual (tool.Name, request.ToolName);
                Assert.IsFalse (request.RequiresExplicitConfirmation);
                return ValueTask.FromResult (
                    new ChatConfirmationDecision (Confirmed: true, Explicit: false));
            },
            CancellationToken.None);

        Assert.AreEqual (1, confirmations);
        Assert.AreEqual ("Готово", reply.Text);
        Assert.HasCount (1, reply.ToolActivities);
        Assert.AreEqual ("Executed", reply.ToolActivities[0].Status);
        Assert.AreEqual ("opened", reply.ToolActivities[0].Detail);
        Assert.IsFalse (reply.IterationLimitReached);
    }

    private sealed class FakeBrain : IBrain
    {
        private readonly Queue<BrainResponse> _responses;

        public FakeBrain (params BrainResponse[] responses)
            => _responses = new Queue<BrainResponse> (responses);

        public Task<BrainResponse> ProcessAsync (
            BrainRequest request,
            CancellationToken cancellationToken = default)
            => Task.FromResult (
                _responses.Count > 0
                    ? _responses.Dequeue ()
                    : new BrainResponse ());
    }

    private sealed class FakeTool : ITool
    {
        public string Name => "test.open";
        public string Description => "Test tool";
        public RiskLevel RiskLevel => RiskLevel.Dangerous;
        public string ParametersJsonSchema => "{}";

        public Task<string> ExecuteAsync (
            string arguments,
            CancellationToken cancellationToken = default)
            => Task.FromResult ("opened");
    }
}
