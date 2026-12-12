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
        var tool = new TestTool(RiskLevel.Low);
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
        var brain = new TestBrain(
            new BrainResponse
            {
                ToolCalls = new[]
                {
                    new ToolCallRequest
                    {
                        ToolName = "UnknownTool",
                        Arguments = "{}"
                    }
                }
            });

        var agent = CreateAgent(brain: brain);

        var response = await agent.ProcessAsync("Test request");

        Assert.AreEqual(
            ToolCallStatus.NotFound,
            response.ToolCalls[0].Status);
    }

    [TestMethod]
    public async Task ProcessAsync_CriticalRiskTool_DeniesExecution()
    {
        var tool = new TestTool(RiskLevel.Critical);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");

        Assert.AreEqual(
            ToolCallStatus.Denied,
            response.ToolCalls[0].Status);

        Assert.AreEqual(0, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ProcessAsync_MediumRiskTool_RequiresConfirmation()
    {
        var tool = new TestTool(RiskLevel.Medium);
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
        var tool = new TestTool(RiskLevel.Medium);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");
        var confirmationId = response.ToolCalls[0].ConfirmationId;

        Assert.IsNotNull(confirmationId);

        var result = await agent.ConfirmAsync(confirmationId.Value, true);

        Assert.AreEqual(ToolCallStatus.Executed, result.Status);
        Assert.AreEqual(1, tool.ExecutionCount);
    }

    [TestMethod]
    public async Task ConfirmAsync_DeclinedRequest_DoesNotExecuteTool()
    {
        var tool = new TestTool(RiskLevel.Medium);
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
        var tool = new TestTool(RiskLevel.Medium);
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
    public async Task ProcessAsync_ToolThrowsException_ReturnsFailed()
    {
        var tool = new TestTool(RiskLevel.Low)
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
        var tool = new TestTool(RiskLevel.Low);
        var brain = new TestBrain(new BrainResponse { Text = "Hello" });
        var agent = CreateAgent(tool, brain);

        var response = await agent.ProcessAsync("Hello");

        Assert.AreEqual("Hello", response.BrainText);
        Assert.IsNotNull(brain.LastRequest);
        Assert.AreEqual(1, brain.LastRequest.AvailableTools.Count);
        Assert.AreEqual(tool.Name, brain.LastRequest.AvailableTools[0].Name);
    }

    private static AgentService CreateAgent(
        TestTool? tool = null,
        TestBrain? brain = null)
    {
        tool ??= new TestTool(RiskLevel.Low);

        brain ??= new TestBrain(
            new BrainResponse
            {
                ToolCalls = new[]
                {
                    new ToolCallRequest
                    {
                        ToolName = tool.Name,
                        Arguments = "{}"
                    }
                }
            });

        var registry = new ToolRegistry();
        registry.Register(tool);

        var permissionService = new PermissionService(new RiskClassifier());

        return new AgentService(brain, registry, permissionService);
    }

    private sealed class TestBrain : IBrain
    {
        private readonly BrainResponse _response;

        public BrainRequest? LastRequest { get; private set; }

        public TestBrain(BrainResponse response)
        {
            _response = response;
        }

        public Task<BrainResponse> ProcessAsync(
            BrainRequest request,
            CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            return Task.FromResult(_response);
        }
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
