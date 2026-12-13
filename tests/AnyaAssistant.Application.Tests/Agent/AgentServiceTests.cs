using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnyaAssistant.Application.Tests.Agent;

[TestClass]
public class AgentServiceTests
{
    [TestMethod]
    public async Task ProcessAsync_LowRiskTool_ExecutesTool()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");

        Assert.AreEqual(1, response.ToolCalls.Count);
        Assert.AreEqual(ToolCallStatus.Executed, response.ToolCalls[0].Status);
        Assert.AreEqual("Tool executed", response.ToolCalls[0].Result);
        Assert.AreEqual(1, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ProcessAsync_UnknownTool_ReturnsNotFound()
    {
        var brain = new TestBrain(ToolCallResponse("UnknownTool"));

        var agent = CreateAgent(brain: brain);

        var response = await agent.ProcessAsync("Test request");

        Assert.AreEqual(
            ToolCallStatus.NotFound,
            response.ToolCalls[0].Status);
    }

    [TestMethod]
    public async Task ProcessAsync_CriticalRiskTool_RequiresExplicitConfirmation()
    {
        var tool = new TestTool(RiskLevel.Critical);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");

        var result = response.ToolCalls[0];

        Assert.AreEqual(ToolCallStatus.PendingConfirmation, result.Status);
        Assert.IsTrue(result.RequiresExplicitConfirmation);
        Assert.AreEqual(0, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ConfirmAsync_Critical_PlainYesDoesNotExecute_ExplicitYesExecutes()
    {
        var tool = new TestTool(RiskLevel.Critical);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");
        var id = response.ToolCalls[0].ConfirmationId!.Value;

        var plain = await agent.ConfirmAsync(id, true);

        Assert.AreEqual(ToolCallStatus.PendingConfirmation, plain.Status);
        Assert.AreEqual(0, tool.ExecutionCount);

        var explicitResult = await agent.ConfirmAsync(id, true, explicitConfirmation: true);

        Assert.AreEqual(ToolCallStatus.Executed, explicitResult.Status);
        Assert.AreEqual(1, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ConfirmAsync_Critical_DeclineDoesNotNeedExplicitFlag()
    {
        var tool = new TestTool(RiskLevel.Critical);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");
        var id = response.ToolCalls[0].ConfirmationId!.Value;

        var result = await agent.ConfirmAsync(id, false);

        Assert.AreEqual(ToolCallStatus.Denied, result.Status);
        Assert.AreEqual(0, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ProcessAsync_DangerousRiskTool_RequiresConfirmation()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");

        var result = response.ToolCalls[0];

        Assert.AreEqual(
            ToolCallStatus.PendingConfirmation,
            result.Status);

        Assert.IsNotNull(result.ConfirmationId);
        Assert.AreEqual(0, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ConfirmAsync_ConfirmedRequest_ExecutesTool()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");
        var confirmationId = response.ToolCalls[0].ConfirmationId;

        Assert.IsNotNull(confirmationId);

        var result = await agent.ConfirmAsync(confirmationId.Value, true);

        Assert.AreEqual(ToolCallStatus.Executed, result.Status);
        Assert.AreEqual(1, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ConfirmAsync_UsesPreparedActionCapturedBeforeConfirmation()
    {
        var tool = new PreparedTestTool();
        var agent = CreateAgent(tool, new TestBrain(ToolCallResponse(tool.Name)));

        var response = await agent.ProcessAsync("Open the selected application");
        var confirmationId = response.ToolCalls[0].ConfirmationId;

        Assert.IsNotNull(confirmationId);
        Assert.AreEqual(1, tool.PrepareCount);
        Assert.AreEqual(0, tool.PreparedExecutionCount);
        Assert.AreEqual(0, tool.ExecuteCount);

        var result = await agent.ConfirmAsync(confirmationId.Value, true);

        Assert.AreEqual(ToolCallStatus.Executed, result.Status);
        Assert.AreEqual("prepared target executed", result.Result);
        Assert.AreEqual(1, tool.PreparedExecutionCount);
        Assert.AreEqual(0, tool.ExecuteCount);
        Assert.AreEqual(1, tool.PrepareCount);
    }

    [TestMethod]
    public async Task ConfirmAsync_DeclinedPreparedAction_DoesNotExecute()
    {
        var tool = new PreparedTestTool();
        var agent = CreateAgent(tool, new TestBrain(ToolCallResponse(tool.Name)));

        var response = await agent.ProcessAsync("Open the selected application");
        var confirmationId = response.ToolCalls[0].ConfirmationId;

        Assert.IsNotNull(confirmationId);

        var result = await agent.ConfirmAsync(confirmationId.Value, false);

        Assert.AreEqual(ToolCallStatus.Denied, result.Status);
        Assert.AreEqual(0, tool.PreparedExecutionCount);
        Assert.AreEqual(0, tool.ExecuteCount);
    }

    [TestMethod]
    public async Task ConfirmAsync_DeclinedRequest_DoesNotExecuteTool()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");
        var confirmationId = response.ToolCalls[0].ConfirmationId;

        Assert.IsNotNull(confirmationId);

        var result = await agent.ConfirmAsync(confirmationId.Value, false);

        Assert.AreEqual(ToolCallStatus.Denied, result.Status);
        Assert.AreEqual(0, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ConfirmAsync_AlreadyUsedConfirmation_ReturnsNotFound()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");
        var confirmationId = response.ToolCalls[0].ConfirmationId;

        Assert.IsNotNull(confirmationId);

        await agent.ConfirmAsync(confirmationId.Value, true);

        var secondResult = await agent.ConfirmAsync(confirmationId.Value, true);

        Assert.AreEqual(ToolCallStatus.NotFound, secondResult.Status);
        Assert.AreEqual(1, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ProcessAsync_ConfirmationHandler_ExecutesToolAndFeedsResultBackToBrain()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var brain = new TestBrain(
            ToolCallResponse(tool.Name),
            new BrainResponse { Text = "Final" });

        var response = await CreateAgent(tool, brain).ProcessAsync(
            "Test request",
            (_, _) => ValueTask.FromResult(new AgentConfirmation(true)));

        Assert.AreEqual(2, response.Iterations);
        Assert.AreEqual(1, response.ToolCalls.Count);
        Assert.AreEqual(ToolCallStatus.Executed, response.ToolCalls[0].Status);
        Assert.AreEqual(1, tool.ExecutionCount);
        Assert.AreEqual(2, brain.Requests.Count);
        Assert.AreEqual("Executed", brain.Requests[1].ToolResults[0].Status);
        Assert.AreEqual("Tool executed", brain.Requests[1].ToolResults[0].Content);
        Assert.AreEqual("Final", response.BrainText);
    }

    [TestMethod]
    public async Task ProcessAsync_ConfirmationHandler_DeclineIsReportedToBrain()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var brain = new TestBrain(
            ToolCallResponse(tool.Name),
            new BrainResponse { Text = "Cancelled" });

        var response = await CreateAgent(tool, brain).ProcessAsync(
            "Test request",
            (_, _) => ValueTask.FromResult(new AgentConfirmation(false)));

        Assert.AreEqual(ToolCallStatus.Denied, response.ToolCalls[0].Status);
        Assert.AreEqual(0, tool.ExecutionCount);
        Assert.AreEqual("Denied", brain.Requests[1].ToolResults[0].Status);
        Assert.AreEqual("Cancelled", response.BrainText);
    }

    [TestMethod]
    public async Task ProcessAsync_ConfirmationHandler_CriticalRequiresExplicitFlag()
    {
        var tool = new TestTool(RiskLevel.Critical);
        var brain = new TestBrain(
            ToolCallResponse(tool.Name),
            new BrainResponse { Text = "Final" });

        var response = await CreateAgent(tool, brain).ProcessAsync(
            "Test request",
            (_, _) => ValueTask.FromResult(new AgentConfirmation(true, Explicit: true)));

        Assert.AreEqual(ToolCallStatus.Executed, response.ToolCalls[0].Status);
        Assert.AreEqual(1, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ProcessAsync_ConfirmationHandler_PlainYesForCriticalLeavesPending()
    {
        var tool = new TestTool(RiskLevel.Critical);
        var brain = new TestBrain(ToolCallResponse(tool.Name));

        var response = await CreateAgent(tool, brain).ProcessAsync(
            "Test request",
            (_, _) => ValueTask.FromResult(new AgentConfirmation(true)));

        Assert.AreEqual(ToolCallStatus.PendingConfirmation, response.ToolCalls[0].Status);
        Assert.AreEqual(0, tool.ExecutionCount);
        Assert.AreEqual(1, brain.Requests.Count);
    }

    [TestMethod]
    public async Task ProcessAsync_ToolThrowsException_ReturnsFailed()
    {
        var tool = new TestTool(RiskLevel.Safe)
        {
            Execute = (_, _) =>
                throw new InvalidOperationException("Test error")
        };

        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");

        Assert.AreEqual(ToolCallStatus.Failed, response.ToolCalls[0].Status);
        Assert.AreEqual("Test error", response.ToolCalls[0].Reason);
    }

    [TestMethod]
    public async Task ProcessAsync_PassesAvailableToolsToBrain()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var brain = new TestBrain(new BrainResponse { Text = "Hello" });
        var agent = CreateAgent(tool, brain);

        var response = await agent.ProcessAsync("Hello");

        Assert.AreEqual("Hello", response.BrainText);
        Assert.IsNotNull(brain.LastRequest);
        Assert.AreEqual(1, brain.LastRequest.AvailableTools.Count);
        Assert.AreEqual(tool.Name, brain.LastRequest.AvailableTools[0].Name);
    }

    [TestMethod]
    public async Task ProcessAsync_LoopsUntilBrainReturnsNoToolCalls()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var brain = new TestBrain(
            ToolCallResponse(tool.Name),
            ToolCallResponse(tool.Name),
            new BrainResponse { Text = "Final" });

        var response = await CreateAgent(tool, brain).ProcessAsync("Test request");

        Assert.AreEqual(3, response.Iterations);
        Assert.AreEqual(2, tool.ExecutionCount);
        Assert.AreEqual("Final", response.BrainText);
        Assert.IsFalse(response.IterationLimitReached);
    }

    [TestMethod]
    public async Task ProcessAsync_PassesToolResultsBackToBrain()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var brain = new TestBrain(
            ToolCallResponse(tool.Name),
            new BrainResponse { Text = "Done" });

        await CreateAgent(tool, brain).ProcessAsync("Test request");

        Assert.AreEqual(2, brain.Requests.Count);
        Assert.AreEqual(0, brain.Requests[0].ToolResults.Count);
        Assert.AreEqual(1, brain.Requests[1].ToolResults.Count);
        Assert.AreEqual("Executed", brain.Requests[1].ToolResults[0].Status);
        Assert.AreEqual("Tool executed", brain.Requests[1].ToolResults[0].Content);
        Assert.AreEqual(1, brain.Requests[1].PreviousToolCalls.Count);
    }

    [TestMethod]
    public async Task ProcessAsync_StopsAtIterationLimit()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var brain = new TestBrain(repeatLast: true, ToolCallResponse(tool.Name));
        var agent = CreateAgent(tool, brain, new AgentOptions { MaxIterations = 3 });

        var response = await agent.ProcessAsync("Test request");

        Assert.IsTrue(response.IterationLimitReached);
        Assert.AreEqual(3, response.Iterations);
        Assert.AreEqual(3, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ProcessAsync_StopsLoopWhenConfirmationIsPending()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var brain = new TestBrain(repeatLast: true, ToolCallResponse(tool.Name));

        var response = await CreateAgent(tool, brain).ProcessAsync("Test request");

        Assert.AreEqual(1, response.Iterations);
        Assert.AreEqual(1, response.ToolCalls.Count);
        Assert.AreEqual(ToolCallStatus.PendingConfirmation, response.ToolCalls[0].Status);
    }

    [TestMethod]
    public async Task ProcessAsync_StopsRemainingToolCallsWhenFirstNeedsConfirmation()
    {
        var dangerous = new NamedTestTool("DangerousTool", RiskLevel.Dangerous);
        var safe = new NamedTestTool("SafeTool", RiskLevel.Safe);
        var brain = new TestBrain(new BrainResponse
        {
            ToolCalls = new[]
            {
                new ToolCallRequest { ToolName = dangerous.Name, Arguments = "{}" },
                new ToolCallRequest { ToolName = safe.Name, Arguments = "{}" }
            }
        });
        var registry = new ToolRegistry();
        registry.Register(dangerous);
        registry.Register(safe);
        var agent = new AgentService(
            brain,
            registry,
            new PermissionService(new RiskClassifier()));

        var response = await agent.ProcessAsync("Test request");

        Assert.AreEqual(1, response.ToolCalls.Count);
        Assert.AreEqual(ToolCallStatus.PendingConfirmation, response.ToolCalls[0].Status);
        Assert.AreEqual(0, dangerous.ExecutionCount);
        Assert.AreEqual(0, safe.ExecutionCount);
    }

    [TestMethod]
    public async Task ProcessAsync_UnknownToolIsReportedBackToBrain()
    {
        var brain = new TestBrain(
            ToolCallResponse("UnknownTool"),
            new BrainResponse { Text = "Sorry" });

        var response = await CreateAgent(brain: brain).ProcessAsync("Test request");

        Assert.AreEqual("NotFound", brain.Requests[1].ToolResults[0].Status);
        Assert.AreEqual("Sorry", response.BrainText);
    }

    [TestMethod]
    public async Task ProcessAsync_CancelledToken_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        try
        {
            await CreateAgent().ProcessAsync("Test request", cts.Token);
            Assert.Fail("Expected OperationCanceledException.");
        }
        catch (OperationCanceledException) { }
    }

    [TestMethod]
    public async Task ProcessAsync_UsesDescriberTextForConfirmationPrompt()
    {
        var tool = new DescribingTool();
        var response = await CreateAgent(tool, new TestBrain(ToolCallResponse(tool.Name))).ProcessAsync("Open it");

        Assert.AreEqual("Open «X»?", response.ToolCalls[0].ConfirmationPrompt);
    }

    [TestMethod]
    public async Task ProcessAsync_WhenDescriberThrows_ReturnsFailedWithoutAskingUser()
    {
        var tool = new DescribingTool { Throw = true };
        var response = await CreateAgent(tool, new TestBrain(ToolCallResponse(tool.Name))).ProcessAsync("Open it");

        Assert.AreEqual(ToolCallStatus.Failed, response.ToolCalls[0].Status);
        Assert.IsNull(response.ToolCalls[0].ConfirmationId);
    }

    [TestMethod]
    public void GetTools_ReturnsRegisteredTools()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var agent = CreateAgent(tool);

        var tools = agent.GetTools();

        Assert.AreEqual(1, tools.Count);
        Assert.AreEqual(tool.Name, tools[0].Name);
        Assert.AreEqual("Test tool", tools[0].Description);
        Assert.AreEqual(RiskLevel.Safe, tools[0].RiskLevel);
    }

    [TestMethod]
    public async Task ExecuteToolAsync_SafeTool_ExecutesDirectly()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var agent = CreateAgent(tool);

        var result = await agent.ExecuteToolAsync(
            tool.Name,
            "{}",
            confirmationHandler: null);

        Assert.AreEqual(ToolCallStatus.Executed, result.Status);
        Assert.AreEqual("Tool executed", result.Result);
        Assert.AreEqual(1, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ExecuteToolAsync_DangerousTool_UsesConfirmationHandler()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var agent = CreateAgent(tool);
        var confirmations = 0;

        var result = await agent.ExecuteToolAsync(
            tool.Name,
            "{}",
            (pending, _) =>
            {
                confirmations++;
                Assert.AreEqual(ToolCallStatus.PendingConfirmation, pending.Status);
                return ValueTask.FromResult(new AgentConfirmation(true));
            });

        Assert.AreEqual(1, confirmations);
        Assert.AreEqual(ToolCallStatus.Executed, result.Status);
        Assert.AreEqual(1, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ExecuteToolAsync_UnknownTool_ReturnsNotFound()
    {
        var agent = CreateAgent();

        var result = await agent.ExecuteToolAsync(
            "UnknownTool",
            "{}",
            confirmationHandler: null);

        Assert.AreEqual(ToolCallStatus.NotFound, result.Status);
    }

    private static BrainResponse ToolCallResponse(string toolName) => new()
    {
        ToolCalls = new[] { new ToolCallRequest { ToolName = toolName, Arguments = "{}" } }
    };

    private static AgentService CreateAgent(
        ITool? tool = null,
        TestBrain? brain = null,
        AgentOptions? options = null)
    {
        tool ??= new TestTool(RiskLevel.Safe);

        // По умолчанию Brain просит инструмент один раз, затем отвечает без вызовов.
        brain ??= new TestBrain(
            ToolCallResponse(tool.Name),
            new BrainResponse());

        var registry = new ToolRegistry();
        registry.Register(tool);

        var permissionService = new PermissionService(new RiskClassifier());

        return new AgentService(brain, registry, permissionService, options);
    }

    private sealed class TestBrain : IBrain
    {
        private readonly Queue<BrainResponse> _responses;
        private readonly bool _repeatLast;
        private BrainResponse? _last;

        public List<BrainRequest> Requests { get; } = new();

        public BrainRequest? LastRequest => Requests.Count == 0 ? null : Requests[^1];

        public TestBrain(params BrainResponse[] responses)
            : this(false, responses)
        {
        }

        public TestBrain(bool repeatLast, params BrainResponse[] responses)
        {
            _repeatLast = repeatLast;
            _responses = new Queue<BrainResponse>(responses);
        }

        public Task<BrainResponse> ProcessAsync(
            BrainRequest request,
            CancellationToken cancellationToken = default)
        {
            Requests.Add(request);

            if (_responses.Count > 0)
            {
                _last = _responses.Dequeue();
            }
            else if (!_repeatLast)
            {
                _last = new BrainResponse();
            }

            return Task.FromResult(_last ?? new BrainResponse());
        }
    }

    private sealed class PreparedTestTool : ITool, IPreparedConfirmation
    {
        public string Name => "PreparedTestTool";
        public string Description => "Prepared confirmation test tool";
        public RiskLevel RiskLevel => RiskLevel.Dangerous;
        public string ParametersJsonSchema => "{}";
        public int PrepareCount { get; private set; }
        public int PreparedExecutionCount { get; private set; }
        public int ExecuteCount { get; private set; }

        public PreparedConfirmationAction PrepareAction(string arguments)
        {
            PrepareCount++;
            return new PreparedConfirmationAction(
                "Confirm the exact prepared target?",
                _ =>
                {
                    PreparedExecutionCount++;
                    return Task.FromResult("prepared target executed");
                });
        }

        public string DescribeAction(string arguments) => PrepareAction(arguments).Prompt;

        public Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
        {
            ExecuteCount++;
            return Task.FromResult("fallback execution");
        }
    }

    private sealed class NamedTestTool : ITool
    {
        public string Name { get; }
        public string Description => "Test tool";
        public RiskLevel RiskLevel { get; }
        public string ParametersJsonSchema => "{}";
        public int ExecutionCount { get; private set; }

        public NamedTestTool(string name, RiskLevel riskLevel)
        {
            Name = name;
            RiskLevel = riskLevel;
        }

        public Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
        {
            ExecutionCount++;
            return Task.FromResult("executed");
        }
    }

    private sealed class DescribingTool : ITool, IConfirmationDescriber
    {
        public bool Throw { get; init; }
        public string Name => "DescribingTool";
        public string Description => "Describing tool";
        public RiskLevel RiskLevel => RiskLevel.Dangerous;
        public string ParametersJsonSchema => "{}";

        public string DescribeAction(string arguments) =>
            Throw ? throw new ArgumentException("not found") : "Open «X»?";

        public Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default) =>
            Task.FromResult("ok");
    }

    private sealed class TestTool : ITool
    {
        public string Name => "TestTool";

        public string Description => "Test tool";

        public RiskLevel RiskLevel { get; }

        public string ParametersJsonSchema => "{}";

        public int ExecutionCount { get; private set; }

        public Func<string, CancellationToken, Task<string>> Execute { get; set; }
            = (_, _) => Task.FromResult("Tool executed");

        public TestTool(RiskLevel riskLevel)
        {
            RiskLevel = riskLevel;
        }

        public Task<string> ExecuteAsync(
            string arguments,
            CancellationToken cancellationToken = default)
        {
            ExecutionCount++;
            return Execute(arguments, cancellationToken);
        }
    }
}
