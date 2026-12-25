using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using Xunit;

namespace AnyaAssistant.Application.Tests.Agent;

public class AgentServiceTests
{
    [Fact]
    public async Task ProcessAsync_LowRiskTool_ExecutesTool()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");

        Assert.Equal(1, response.ToolCalls.Count);
        Assert.Equal(ToolCallStatus.Executed, response.ToolCalls[0].Status);
        Assert.Equal("Tool executed", response.ToolCalls[0].Result);
        Assert.Equal(1, tool.ExecutionCount);
    }

    [Fact]
    public async Task ProcessAsync_UnknownTool_ReturnsNotFound()
    {
        var brain = new TestBrain(ToolCallResponse("UnknownTool"));

        var agent = CreateAgent(brain: brain);

        var response = await agent.ProcessAsync("Test request");

        Assert.Equal(
            ToolCallStatus.NotFound,
            response.ToolCalls[0].Status);
    }

    [Fact]
    public async Task ProcessAsync_CriticalRiskTool_RequiresExplicitConfirmation()
    {
        var tool = new TestTool(RiskLevel.Critical);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");

        var result = response.ToolCalls[0];

        Assert.Equal(ToolCallStatus.PendingConfirmation, result.Status);
        Assert.True(result.RequiresExplicitConfirmation);
        Assert.Equal(0, tool.ExecutionCount);
    }

    [Fact]
    public async Task ConfirmAsync_Critical_PlainYesDoesNotExecute_ExplicitYesExecutes()
    {
        var tool = new TestTool(RiskLevel.Critical);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");
        var id = response.ToolCalls[0].ConfirmationId!.Value;

        var plain = await agent.ConfirmAsync(id, true);

        Assert.Equal(ToolCallStatus.PendingConfirmation, plain.Status);
        Assert.Equal(0, tool.ExecutionCount);

        var explicitResult = await agent.ConfirmAsync(id, true, explicitConfirmation: true);

        Assert.Equal(ToolCallStatus.Executed, explicitResult.Status);
        Assert.Equal(1, tool.ExecutionCount);
    }

    [Fact]
    public async Task ConfirmAsync_Critical_DeclineDoesNotNeedExplicitFlag()
    {
        var tool = new TestTool(RiskLevel.Critical);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");
        var id = response.ToolCalls[0].ConfirmationId!.Value;

        var result = await agent.ConfirmAsync(id, false);

        Assert.Equal(ToolCallStatus.Denied, result.Status);
        Assert.Equal(0, tool.ExecutionCount);
    }

    [Fact]
    public async Task ProcessAsync_DangerousRiskTool_RequiresConfirmation()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");

        var result = response.ToolCalls[0];

        Assert.Equal(
            ToolCallStatus.PendingConfirmation,
            result.Status);

        Assert.NotNull(result.ConfirmationId);
        Assert.Equal(0, tool.ExecutionCount);
    }

    [Fact]
    public async Task ConfirmAsync_ConfirmedRequest_ExecutesTool()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");
        var confirmationId = response.ToolCalls[0].ConfirmationId;

        Assert.NotNull(confirmationId);

        var result = await agent.ConfirmAsync(confirmationId.Value, true);

        Assert.Equal(ToolCallStatus.Executed, result.Status);
        Assert.Equal(1, tool.ExecutionCount);
    }

    [Fact]
    public async Task ConfirmAsync_UsesPreparedActionCapturedBeforeConfirmation()
    {
        var tool = new PreparedTestTool();
        var agent = CreateAgent(tool, new TestBrain(ToolCallResponse(tool.Name)));

        var response = await agent.ProcessAsync("Open the selected application");
        var confirmationId = response.ToolCalls[0].ConfirmationId;

        Assert.NotNull(confirmationId);
        Assert.Equal(1, tool.PrepareCount);
        Assert.Equal(0, tool.PreparedExecutionCount);
        Assert.Equal(0, tool.ExecuteCount);

        var result = await agent.ConfirmAsync(confirmationId.Value, true);

        Assert.Equal(ToolCallStatus.Executed, result.Status);
        Assert.Equal("prepared target executed", result.Result);
        Assert.Equal(1, tool.PreparedExecutionCount);
        Assert.Equal(0, tool.ExecuteCount);
        Assert.Equal(1, tool.PrepareCount);
    }

    [Fact]
    public async Task ConfirmAsync_DeclinedPreparedAction_DoesNotExecute()
    {
        var tool = new PreparedTestTool();
        var agent = CreateAgent(tool, new TestBrain(ToolCallResponse(tool.Name)));

        var response = await agent.ProcessAsync("Open the selected application");
        var confirmationId = response.ToolCalls[0].ConfirmationId;

        Assert.NotNull(confirmationId);

        var result = await agent.ConfirmAsync(confirmationId.Value, false);

        Assert.Equal(ToolCallStatus.Denied, result.Status);
        Assert.Equal(0, tool.PreparedExecutionCount);
        Assert.Equal(0, tool.ExecuteCount);
    }

    [Fact]
    public async Task ConfirmAsync_DeclinedRequest_DoesNotExecuteTool()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");
        var confirmationId = response.ToolCalls[0].ConfirmationId;

        Assert.NotNull(confirmationId);

        var result = await agent.ConfirmAsync(confirmationId.Value, false);

        Assert.Equal(ToolCallStatus.Denied, result.Status);
        Assert.Equal(0, tool.ExecutionCount);
    }

    [Fact]
    public async Task ConfirmAsync_AlreadyUsedConfirmation_ReturnsNotFound()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");
        var confirmationId = response.ToolCalls[0].ConfirmationId;

        Assert.NotNull(confirmationId);

        await agent.ConfirmAsync(confirmationId.Value, true);

        var secondResult = await agent.ConfirmAsync(confirmationId.Value, true);

        Assert.Equal(ToolCallStatus.NotFound, secondResult.Status);
        Assert.Equal(1, tool.ExecutionCount);
    }

    [Fact]
    public async Task ProcessAsync_ConfirmationHandler_ExecutesToolAndFeedsResultBackToBrain()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var brain = new TestBrain(
            ToolCallResponse(tool.Name),
            new BrainResponse { Text = "Final" });

        var response = await CreateAgent(tool, brain).ProcessAsync(
            "Test request",
            (_, _) => ValueTask.FromResult(new AgentConfirmation(true)));

        Assert.Equal(2, response.Iterations);
        Assert.Equal(1, response.ToolCalls.Count);
        Assert.Equal(ToolCallStatus.Executed, response.ToolCalls[0].Status);
        Assert.Equal(1, tool.ExecutionCount);
        Assert.Equal(2, brain.Requests.Count);
        Assert.Equal("Executed", brain.Requests[1].ToolResults[0].Status);
        Assert.Equal("Tool executed", brain.Requests[1].ToolResults[0].Content);
        Assert.Equal("Final", response.BrainText);
    }

    [Fact]
    public async Task ProcessAsync_ConfirmationHandler_DeclineIsReportedToBrain()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var brain = new TestBrain(
            ToolCallResponse(tool.Name),
            new BrainResponse { Text = "Cancelled" });

        var response = await CreateAgent(tool, brain).ProcessAsync(
            "Test request",
            (_, _) => ValueTask.FromResult(new AgentConfirmation(false)));

        Assert.Equal(ToolCallStatus.Denied, response.ToolCalls[0].Status);
        Assert.Equal(0, tool.ExecutionCount);
        Assert.Equal("Denied", brain.Requests[1].ToolResults[0].Status);
        Assert.Equal("Cancelled", response.BrainText);
    }

    [Fact]
    public async Task ProcessAsync_ConfirmationHandler_CriticalRequiresExplicitFlag()
    {
        var tool = new TestTool(RiskLevel.Critical);
        var brain = new TestBrain(
            ToolCallResponse(tool.Name),
            new BrainResponse { Text = "Final" });

        var response = await CreateAgent(tool, brain).ProcessAsync(
            "Test request",
            (_, _) => ValueTask.FromResult(new AgentConfirmation(true, Explicit: true)));

        Assert.Equal(ToolCallStatus.Executed, response.ToolCalls[0].Status);
        Assert.Equal(1, tool.ExecutionCount);
    }

    [Fact]
    public async Task ProcessAsync_ConfirmationHandler_PlainYesForCriticalLeavesPending()
    {
        var tool = new TestTool(RiskLevel.Critical);
        var brain = new TestBrain(ToolCallResponse(tool.Name));

        var response = await CreateAgent(tool, brain).ProcessAsync(
            "Test request",
            (_, _) => ValueTask.FromResult(new AgentConfirmation(true)));

        Assert.Equal(ToolCallStatus.PendingConfirmation, response.ToolCalls[0].Status);
        Assert.Equal(0, tool.ExecutionCount);
        Assert.Equal(1, brain.Requests.Count);
    }

    [Fact]
    public async Task ProcessAsync_ToolThrowsException_ReturnsFailed()
    {
        var tool = new TestTool(RiskLevel.Safe)
        {
            Execute = (_, _) =>
                throw new InvalidOperationException("Test error")
        };

        var agent = CreateAgent(tool);

        var response = await agent.ProcessAsync("Test request");

        Assert.Equal(ToolCallStatus.Failed, response.ToolCalls[0].Status);
        Assert.Equal("Test error", response.ToolCalls[0].Reason);
    }

    [Fact]
    public async Task ProcessAsync_PassesAvailableToolsToBrain()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var brain = new TestBrain(new BrainResponse { Text = "Hello" });
        var agent = CreateAgent(tool, brain);

        var response = await agent.ProcessAsync("Hello");

        Assert.Equal("Hello", response.BrainText);
        Assert.NotNull(brain.LastRequest);
        Assert.Equal(1, brain.LastRequest.AvailableTools.Count);
        Assert.Equal(tool.Name, brain.LastRequest.AvailableTools[0].Name);
    }

    [Fact]
    public async Task ProcessAsync_LoopsUntilBrainReturnsNoToolCalls()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var brain = new TestBrain(
            ToolCallResponse(tool.Name),
            ToolCallResponse(tool.Name),
            new BrainResponse { Text = "Final" });

        var response = await CreateAgent(tool, brain).ProcessAsync("Test request");

        Assert.Equal(3, response.Iterations);
        Assert.Equal(2, tool.ExecutionCount);
        Assert.Equal("Final", response.BrainText);
        Assert.False(response.IterationLimitReached);
    }

    [Fact]
    public async Task ProcessAsync_PassesToolResultsBackToBrain()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var brain = new TestBrain(
            ToolCallResponse(tool.Name),
            new BrainResponse { Text = "Done" });

        await CreateAgent(tool, brain).ProcessAsync("Test request");

        Assert.Equal(2, brain.Requests.Count);
        Assert.Equal(0, brain.Requests[0].ToolResults.Count);
        Assert.Equal(1, brain.Requests[1].ToolResults.Count);
        Assert.Equal("Executed", brain.Requests[1].ToolResults[0].Status);
        Assert.Equal("Tool executed", brain.Requests[1].ToolResults[0].Content);
        Assert.Equal(1, brain.Requests[1].PreviousToolCalls.Count);
    }

    [Fact]
    public async Task ProcessAsync_StopsAtIterationLimit()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var brain = new TestBrain(repeatLast: true, ToolCallResponse(tool.Name));
        var agent = CreateAgent(tool, brain, new AgentOptions { MaxIterations = 3 });

        var response = await agent.ProcessAsync("Test request");

        Assert.True(response.IterationLimitReached);
        Assert.Equal(3, response.Iterations);
        Assert.True(brain.Requests[^1].FinalAnswerOnly);
        Assert.Equal(2, tool.ExecutionCount);
    }

    [Fact]
    public async Task ProcessAsync_StopsLoopWhenConfirmationIsPending()
    {
        var tool = new TestTool(RiskLevel.Dangerous);
        var brain = new TestBrain(repeatLast: true, ToolCallResponse(tool.Name));

        var response = await CreateAgent(tool, brain).ProcessAsync("Test request");

        Assert.Equal(1, response.Iterations);
        Assert.Equal(1, response.ToolCalls.Count);
        Assert.Equal(ToolCallStatus.PendingConfirmation, response.ToolCalls[0].Status);
    }

    [Fact]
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

        Assert.Equal(1, response.ToolCalls.Count);
        Assert.Equal(ToolCallStatus.PendingConfirmation, response.ToolCalls[0].Status);
        Assert.Equal(0, dangerous.ExecutionCount);
        Assert.Equal(0, safe.ExecutionCount);
    }

    [Fact]
    public async Task ProcessAsync_UnknownToolIsReportedBackToBrain()
    {
        var brain = new TestBrain(
            ToolCallResponse("UnknownTool"),
            new BrainResponse { Text = "Sorry" });

        var response = await CreateAgent(brain: brain).ProcessAsync("Test request");

        Assert.Equal("NotFound", brain.Requests[1].ToolResults[0].Status);
        Assert.Equal("Sorry", response.BrainText);
    }

    [Fact]
    public async Task ProcessAsync_CancelledToken_Throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateAgent().ProcessAsync("Test request", cts.Token));
    }

    [Fact]
    public async Task ProcessAsync_UsesDescriberTextForConfirmationPrompt()
    {
        var tool = new DescribingTool();
        var response = await CreateAgent(tool, new TestBrain(ToolCallResponse(tool.Name))).ProcessAsync("Open it");

        Assert.Equal("Open «X»?", response.ToolCalls[0].ConfirmationPrompt);
    }

    [Fact]
    public async Task ProcessAsync_WhenDescriberThrows_ReturnsFailedWithoutAskingUser()
    {
        var tool = new DescribingTool { Throw = true };
        var response = await CreateAgent(tool, new TestBrain(ToolCallResponse(tool.Name))).ProcessAsync("Open it");

        Assert.Equal(ToolCallStatus.Failed, response.ToolCalls[0].Status);
        Assert.Null(response.ToolCalls[0].ConfirmationId);
    }

    [Fact]
    public void GetTools_ReturnsRegisteredTools()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var agent = CreateAgent(tool);

        var tools = agent.GetTools();

        Assert.Equal(1, tools.Count);
        Assert.Equal(tool.Name, tools[0].Name);
        Assert.Equal("Test tool", tools[0].Description);
        Assert.Equal(RiskLevel.Safe, tools[0].RiskLevel);
    }

    [Fact]
    public async Task ExecuteToolAsync_SafeTool_ExecutesDirectly()
    {
        var tool = new TestTool(RiskLevel.Safe);
        var agent = CreateAgent(tool);

        var result = await agent.ExecuteToolAsync(
            tool.Name,
            "{}",
            confirmationHandler: null);

        Assert.Equal(ToolCallStatus.Executed, result.Status);
        Assert.Equal("Tool executed", result.Result);
        Assert.Equal(1, tool.ExecutionCount);
    }

    [Fact]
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
                Assert.Equal(ToolCallStatus.PendingConfirmation, pending.Status);
                return ValueTask.FromResult(new AgentConfirmation(true));
            });

        Assert.Equal(1, confirmations);
        Assert.Equal(ToolCallStatus.Executed, result.Status);
        Assert.Equal(1, tool.ExecutionCount);
    }

    [Fact]
    public async Task ExecuteToolAsync_UnknownTool_ReturnsNotFound()
    {
        var agent = CreateAgent();

        var result = await agent.ExecuteToolAsync(
            "UnknownTool",
            "{}",
            confirmationHandler: null);

        Assert.Equal(ToolCallStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task ProcessAsync_LocalReadThenWebFetch_EscalatesToDangerousWithWarning()
    {
        var read = new NamedTestTool(ToolNames.ReadFile, RiskLevel.Safe);
        var web = new NamedTestTool(ToolNames.WebFetch, RiskLevel.Moderate);
        var brain = new TestBrain(
            ToolCallResponse(read.Name),
            ToolCallResponse(web.Name),
            new BrainResponse { Text = "Done" });
        var agent = CreateAgentWithTools(
            brain,
            null,
            read,
            web);

        var response = await agent.ProcessAsync("Test request");

        Assert.Equal(2, response.ToolCalls.Count);
        Assert.Equal(ToolCallStatus.Executed, response.ToolCalls[0].Status);
        var pending = response.ToolCalls[1];
        Assert.Equal(ToolCallStatus.PendingConfirmation, pending.Status);
        Assert.NotNull(pending.ConfirmationPrompt);
        Assert.Contains("локальные файлы", pending.ConfirmationPrompt);
        Assert.Contains("утечку", pending.ConfirmationPrompt);
        Assert.Equal(0, web.ExecutionCount);
        Assert.Equal(1, read.ExecutionCount);

        var webSummary = agent.GetTools().Single(summary => summary.Name == web.Name);
        Assert.Equal(RiskLevel.Moderate, webSummary.RiskLevel);
    }

    [Fact]
    public async Task ProcessAsync_LocalSearchThenWebSearch_EscalatesToDangerous()
    {
        var search = new NamedTestTool(ToolNames.SearchFiles, RiskLevel.Safe);
        var web = new NamedTestTool(ToolNames.WebSearch, RiskLevel.Moderate);
        var brain = new TestBrain(
            ToolCallResponse(search.Name),
            ToolCallResponse(web.Name));
        var agent = CreateAgentWithTools(brain, null, search, web);

        var response = await agent.ProcessAsync("Test request");

        Assert.Equal(ToolCallStatus.Executed, response.ToolCalls[0].Status);
        Assert.Equal(
            ToolCallStatus.PendingConfirmation,
            response.ToolCalls[1].Status);
        Assert.Equal(0, web.ExecutionCount);
    }

    [Fact]
    public async Task ProcessAsync_WebFetchWithoutLocalRead_ExecutesAsModerate()
    {
        var web = new NamedTestTool(ToolNames.WebFetch, RiskLevel.Moderate);
        var brain = new TestBrain(
            ToolCallResponse(web.Name),
            new BrainResponse { Text = "Done" });
        var agent = CreateAgentWithTools(brain, null, web);

        var response = await agent.ProcessAsync("Test request");

        Assert.Equal(1, response.ToolCalls.Count);
        Assert.Equal(ToolCallStatus.Executed, response.ToolCalls[0].Status);
        Assert.Equal(1, web.ExecutionCount);
    }

    [Fact]
    public async Task ProcessAsync_WebFetchWithQuery_EvaluatedAsDangerousAndConfirmed()
    {
        var web = new EvaluatedWebTool();
        var brain = new TestBrain(
            ToolCallResponse(web.Name, """{"url":"https://example.org/?secret=1"}"""),
            new BrainResponse { Text = "Done" });
        var agent = CreateAgentWithTools(brain, null, web);

        var response = await agent.ProcessAsync("Test request");

        Assert.Equal(ToolCallStatus.PendingConfirmation, response.ToolCalls[0].Status);
        Assert.Contains("https://example.org/?secret=1", response.ToolCalls[0].ConfirmationPrompt);
        Assert.False(response.ToolCalls[0].ConfirmationPrompt!.Contains("локальные файлы", StringComparison.Ordinal));
        Assert.Equal(0, web.ExecutionCount);

        var confirmed = await agent.ConfirmAsync(response.ToolCalls[0].ConfirmationId!.Value, true);
        Assert.Equal(ToolCallStatus.Executed, confirmed.Status);
        Assert.Equal(1, web.ExecutionCount);
    }

    [Fact]
    public async Task ProcessAsync_WebFetchWithoutQuery_ExecutesWithoutConfirmation()
    {
        var web = new EvaluatedWebTool();
        var brain = new TestBrain(
            ToolCallResponse(web.Name, """{"url":"https://example.org/"}"""),
            new BrainResponse { Text = "Done" });
        var agent = CreateAgentWithTools(brain, null, web);

        var response = await agent.ProcessAsync("Test request");

        Assert.Equal(ToolCallStatus.Executed, response.ToolCalls[0].Status);
        Assert.Equal(1, web.ExecutionCount);
    }

    [Fact]
    public async Task ProcessAsync_EscalatedWebCall_ParticipatesInDuplicateProtection()
    {
        var read = new NamedTestTool(ToolNames.ReadFile, RiskLevel.Safe);
        var web = new NamedTestTool(ToolNames.WebFetch, RiskLevel.Moderate);
        var brain = new TestBrain(
            ToolCallResponse(read.Name),
            ToolCallResponse(web.Name),
            ToolCallResponse(web.Name));
        var agent = CreateAgentWithTools(brain, null, read, web);
        var confirmations = 0;

        var response = await agent.ProcessAsync(
            "Test request",
            (_, _) =>
            {
                confirmations++;
                return ValueTask.FromResult(new AgentConfirmation(true));
            });

        Assert.Equal(1, confirmations);
        Assert.Equal(1, web.ExecutionCount);
        Assert.Equal("Действие уже выполнено.", response.BrainText);
    }

    [Fact]
    public async Task ProcessAsync_RepeatedSuccessfulOpenApp_ReportsSuccessWithoutLaunchingAgain()
    {
        var tool = new NamedTestTool(ToolNames.OpenApp, RiskLevel.Dangerous);
        var brain = new TestBrain(
            ToolCallResponse(tool.Name, """{"application":"блокнот"}"""),
            ToolCallResponse(tool.Name, """{ "application": "Блокнот" }"""),
            ToolCallResponse(tool.Name, """{"application":"блокнот"}"""),
            new BrainResponse { Text = "Приложение открыто." });
        var agent = CreateAgentWithTools(brain, null, tool);
        var confirmations = 0;
        ValueTask<AgentConfirmation> Confirm(ToolCallResult _, CancellationToken __)
        {
            confirmations++;
            return ValueTask.FromResult(new AgentConfirmation(true));
        }

        var response = await agent.ProcessAsync("открой блокнот", Confirm);

        Assert.Equal("Приложение открыто.", response.BrainText);
        Assert.Equal(ToolCallStatus.Executed, Assert.Single(response.ToolCalls).Status);
        Assert.Equal(1, tool.ExecutionCount);
        Assert.Equal(1, confirmations);

        Assert.Equal(ToolCallStatus.Executed, Assert.Single((await agent.ProcessAsync("открой блокнот", Confirm)).ToolCalls).Status);
        Assert.Equal(2, tool.ExecutionCount);
        Assert.Equal(2, confirmations);
    }

    [Fact]
    public async Task ProcessAsync_DefaultConfirmationPrompt_IncludesNameAndTruncatedArguments()
    {
        var tool = new NamedTestTool("SecretTool", RiskLevel.Dangerous);
        var arguments = "{\"payload\":\"" + new string('x', 1000) + "\"}";
        var brain = new TestBrain(new BrainResponse
        {
            ToolCalls =
            [
                new ToolCallRequest { ToolName = tool.Name, Arguments = arguments }
            ]
        });
        var agent = CreateAgentWithTools(brain, null, tool);

        var response = await agent.ProcessAsync("Test request");
        var prompt = response.ToolCalls[0].ConfirmationPrompt;

        Assert.NotNull(prompt);
        Assert.Contains("SecretTool", prompt);
        Assert.Contains("Аргументы:", prompt);
        Assert.Contains("…", prompt);
        Assert.False(prompt!.Contains(new string('x', 600), StringComparison.Ordinal));
        Assert.True(prompt.Length < 600, $"Длина промпта: {prompt.Length}.");
    }

    [Fact]
    public async Task ProcessAsync_DefaultConfirmationPrompt_DoesNotSplitSurrogatePair()
    {
        var tool = new NamedTestTool("UnicodeTool", RiskLevel.Dangerous);
        var arguments = "{\"x\":\"" + new string('a', 493) + "😀 tail\"}";
        var brain = new TestBrain(new BrainResponse
        {
            ToolCalls =
            [
                new ToolCallRequest { ToolName = tool.Name, Arguments = arguments }
            ]
        });
        var agent = CreateAgentWithTools(brain, null, tool);

        var response = await agent.ProcessAsync("Test request");
        var prompt = response.ToolCalls[0].ConfirmationPrompt!;

        Assert.False(HasLoneSurrogate(prompt));
        Assert.False(prompt.Contains('\uD83D'));
    }

    [Fact]
    public async Task ProcessAsync_ToolTimeout_ReturnsFailedResult()
    {
        var tool = new TestTool(RiskLevel.Safe)
        {
            Execute = async (_, cancellationToken) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
                return "done";
            }
        };
        var agent = CreateAgent(
            tool,
            options: new AgentOptions
            {
                ToolExecutionTimeout = TimeSpan.FromMilliseconds(50)
            });

        var response = await agent.ProcessAsync("Test request");

        Assert.Equal(1, response.ToolCalls.Count);
        Assert.Equal(ToolCallStatus.Failed, response.ToolCalls[0].Status);
        Assert.Contains("не ответил", response.ToolCalls[0].Reason);
    }

    [Fact]
    public async Task ProcessAsync_ToolIgnoringCancellation_TimesOutAsFailed()
    {
        var tool = new TestTool(RiskLevel.Safe)
        {
            Execute = async (_, _) =>
            {
                await Task.Delay(300);
                return "done";
            }
        };
        var agent = CreateAgent(
            tool,
            options: new AgentOptions
            {
                ToolExecutionTimeout = TimeSpan.FromMilliseconds(30)
            });

        var response = await agent.ProcessAsync("Test request");

        Assert.Equal(ToolCallStatus.Failed, response.ToolCalls[0].Status);
        Assert.Contains("остановлен", response.ToolCalls[0].Reason);
    }

    [Fact]
    public async Task ProcessAsync_MultipleTools_AuditsImmediatelyAndOnce()
    {
        var store = new RecordingStore();
        var auditSeenBySecond = false;
        var first = new CallbackTool(
            "FirstTool",
            RiskLevel.Safe,
            (_, _) => Task.FromResult("one"));
        var second = new CallbackTool(
            "SecondTool",
            RiskLevel.Safe,
            (_, _) =>
            {
                auditSeenBySecond = store.Audits.Contains("FirstTool:Executed");
                return Task.FromResult("two");
            });
        var registry = new ToolRegistry();
        registry.Register(first);
        registry.Register(second);
        var brain = new TestBrain(
            new BrainResponse
            {
                ToolCalls =
                [
                    new ToolCallRequest { ToolName = first.Name, Arguments = "{}" },
                    new ToolCallRequest { ToolName = second.Name, Arguments = "{}" }
                ]
            },
            new BrainResponse { Text = "Done" });
        var agent = new AgentService(
            brain,
            registry,
            new PermissionService(new RiskClassifier()),
            store: store);

        await agent.ProcessAsync("Test request");

        Assert.True(auditSeenBySecond);
        Assert.Equal(
            new[] { "FirstTool:Executed", "SecondTool:Executed" },
            store.Audits);
        Assert.Equal(1, store.Saves.Count);
        Assert.Equal(("Test request", "Done"), store.Saves[0]);
    }

    [Fact]
    public async Task ProcessAsync_DeniedTool_AuditsAtDecisionWithoutDuplicates()
    {
        var store = new RecordingStore();
        var tool = new NamedTestTool("DenyTool", RiskLevel.Dangerous);
        var brain = new TestBrain(
            ToolCallResponse(tool.Name),
            new BrainResponse { Text = "Cancelled" });
        var registry = new ToolRegistry();
        registry.Register(tool);
        var agent = new AgentService(
            brain,
            registry,
            new PermissionService(new RiskClassifier()),
            store: store);

        var response = await agent.ProcessAsync(
            "Test request",
            (_, _) => ValueTask.FromResult(new AgentConfirmation(false)));

        Assert.Equal(ToolCallStatus.Denied, response.ToolCalls[0].Status);
        Assert.Equal(new[] { "DenyTool:Denied" }, store.Audits);
        Assert.Equal(1, store.Saves.Count);
    }

    [Fact]
    public async Task ProcessAsync_FailedTool_AuditsFailedOnce()
    {
        var store = new RecordingStore();
        var tool = new TestTool(RiskLevel.Safe)
        {
            Execute = (_, _) => throw new InvalidOperationException("boom")
        };
        var agent = CreateAgent(tool, store: store);

        var response = await agent.ProcessAsync("Test request");

        Assert.Equal(ToolCallStatus.Failed, response.ToolCalls[0].Status);
        Assert.Equal(new[] { "TestTool:Failed" }, store.Audits);
        Assert.Equal(1, store.Saves.Count);
    }

    [Fact]
    public async Task ConfirmAsync_PreparedAction_AuditsExecutedImmediately()
    {
        var store = new RecordingStore();
        var tool = new PreparedTestTool();
        var agent = CreateAgent(
            tool,
            new TestBrain(ToolCallResponse(tool.Name)),
            store: store);

        var response = await agent.ProcessAsync("Open the selected application");
        var confirmationId = response.ToolCalls[0].ConfirmationId!.Value;
        Assert.Equal(0, store.Audits.Count);

        var result = await agent.ConfirmAsync(confirmationId, true);

        Assert.Equal(ToolCallStatus.Executed, result.Status);
        Assert.Equal(new[] { "PreparedTestTool:Executed" }, store.Audits);
    }

    [Fact]
    public async Task ProcessAsync_InvalidArguments_ReturnsFailedNamingField()
    {
        var tool = new SchemaTestTool(
            "SchemaTool",
            RiskLevel.Safe,
            """{"type":"object","properties":{"name":{"type":"string","minLength":2}},"required":["name"],"additionalProperties":false}""");
        var brain = new TestBrain(new BrainResponse
        {
            ToolCalls =
            [
                new ToolCallRequest { ToolName = tool.Name, Arguments = "{}" }
            ]
        });
        var agent = CreateAgentWithTools(brain, null, tool);

        var response = await agent.ProcessAsync("Test request");

        Assert.Equal(ToolCallStatus.Failed, response.ToolCalls[0].Status);
        Assert.Contains("name", response.ToolCalls[0].Reason);
        Assert.Equal(0, tool.ExecutionCount);
    }

    private static bool HasLoneSurrogate(string text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            if (char.IsHighSurrogate(text[index]))
            {
                if (index + 1 >= text.Length
                    || !char.IsLowSurrogate(text[index + 1]))
                {
                    return true;
                }

                index++;
            }
            else if (char.IsLowSurrogate(text[index]))
            {
                return true;
            }
        }

        return false;
    }

    private static BrainResponse ToolCallResponse(string toolName, string arguments = "{}") => new()
    {
        ToolCalls = new[] { new ToolCallRequest { ToolName = toolName, Arguments = arguments } }
    };

    private static AgentService CreateAgent(
        ITool? tool = null,
        TestBrain? brain = null,
        AgentOptions? options = null,
        IConversationStore? store = null)
    {
        tool ??= new TestTool(RiskLevel.Safe);

        // По умолчанию Brain просит инструмент один раз, затем отвечает без вызовов.
        brain ??= new TestBrain(
            ToolCallResponse(tool.Name),
            new BrainResponse());

        var registry = new ToolRegistry();
        registry.Register(tool);

        var permissionService = new PermissionService(new RiskClassifier());

        return new AgentService(
            brain,
            registry,
            permissionService,
            options,
            store);
    }

    private static AgentService CreateAgentWithTools(
        TestBrain brain,
        IConversationStore? store,
        params ITool[] tools)
    {
        var registry = new ToolRegistry();
        foreach (var tool in tools)
        {
            registry.Register(tool);
        }

        return new AgentService(
            brain,
            registry,
            new PermissionService(new RiskClassifier()),
            store: store);
    }

    private sealed class RecordingStore : IConversationStore
    {
        public List<string> Audits { get; } = new();

        public List<(string Question, string Answer)> Saves { get; } = new();

        public IReadOnlyList<Turn> Recent() => Array.Empty<Turn>();

        public void Save(string question, string answer) =>
            Saves.Add((question, answer));

        public void Audit(string tool, string status) =>
            Audits.Add($"{tool}:{status}");
    }

    private sealed class CallbackTool(
        string name,
        RiskLevel riskLevel,
        Func<string, CancellationToken, Task<string>> execute) : ITool
    {
        public string Name => name;
        public string Description => "Callback tool";
        public RiskLevel RiskLevel => riskLevel;
        public string ParametersJsonSchema => "{}";

        public Task<string> ExecuteAsync(
            string arguments,
            CancellationToken cancellationToken = default) =>
            execute(arguments, cancellationToken);
    }

    private sealed class SchemaTestTool(
        string name,
        RiskLevel riskLevel,
        string schema) : ITool
    {
        public string Name => name;
        public string Description => "Schema tool";
        public RiskLevel RiskLevel => riskLevel;
        public string ParametersJsonSchema => schema;
        public int ExecutionCount { get; private set; }

        public Task<string> ExecuteAsync(
            string arguments,
            CancellationToken cancellationToken = default)
        {
            ExecutionCount++;
            return Task.FromResult("ok");
        }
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

    private sealed class EvaluatedWebTool : ITool, IRiskEvaluator, IConfirmationDescriber
    {
        public string Name => ToolNames.WebFetch;
        public string Description => "Fetch web page";
        public RiskLevel RiskLevel => RiskLevel.Moderate;
        public string ParametersJsonSchema =>
            """{"type":"object","properties":{"url":{"type":"string"}},"required":["url"],"additionalProperties":false}""";
        public int ExecutionCount { get; private set; }

        public RiskLevel EffectiveRiskFor(string arguments) =>
            arguments.Contains("?", StringComparison.Ordinal) ? RiskLevel.Dangerous : RiskLevel.Moderate;

        public string DescribeAction(string arguments) => "Полный адрес: " + arguments;

        public Task<string> ExecuteAsync(string arguments, CancellationToken cancellationToken = default)
        {
            ExecutionCount++;
            return Task.FromResult("fetched");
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
