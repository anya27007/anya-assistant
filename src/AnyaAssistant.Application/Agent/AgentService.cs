using System.Collections.Concurrent;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Tools;

namespace AnyaAssistant.Application.Agent;

public sealed class AgentService
{
    private readonly IBrain _brain;
    private readonly ToolRegistry _toolRegistry;
    private readonly IPermissionService _permissionService;

    private readonly ConcurrentDictionary<Guid, PendingConfirmation>
        _pendingConfirmations = new();

    public AgentService(
        IBrain brain,
        ToolRegistry toolRegistry,
        IPermissionService permissionService)
    {
        _brain = brain ?? throw new ArgumentNullException(nameof(brain));
        _toolRegistry = toolRegistry
            ?? throw new ArgumentNullException(nameof(toolRegistry));
        _permissionService = permissionService
            ?? throw new ArgumentNullException(nameof(permissionService));
    }

    public async Task<AgentResponse> ProcessAsync(
        string message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();

        var availableTools = _toolRegistry
            .GetAll()
            .Select(tool => new ToolDefinition
            {
                Name = tool.Name,
                Description = tool.Description,
                ParametersJsonSchema = tool.ParametersJsonSchema
            })
            .ToArray();

        var brainResponse = await _brain.ProcessAsync(
            new BrainRequest
            {
                Message = message,
                AvailableTools = availableTools
            },
            cancellationToken);

        var results = new List<ToolCallResult>();

        foreach (var toolCall in brainResponse.ToolCalls)
        {
            cancellationToken.ThrowIfCancellationRequested();

            results.Add(await ProcessToolCallAsync(
                toolCall,
                cancellationToken));
        }

        return new AgentResponse
        {
            BrainText = brainResponse.Text,
            ToolCalls = results
        };
    }

    public async Task<ToolCallResult> ConfirmAsync(
        Guid confirmationId,
        bool confirmed,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!_pendingConfirmations.TryRemove(
                confirmationId,
                out var pending))
        {
            return new ToolCallResult
            {
                Status = ToolCallStatus.NotFound,
                Reason = "Confirmation request was not found or was already used."
            };
        }

        if (!confirmed)
        {
            return new ToolCallResult
            {
                ToolName = pending.Tool.Name,
                Status = ToolCallStatus.Denied,
                Reason = "The user declined the action."
            };
        }

        var currentTool = FindTool(pending.Tool.Name);

        if (!ReferenceEquals(currentTool, pending.Tool))
        {
            return new ToolCallResult
            {
                ToolName = pending.Tool.Name,
                Status = ToolCallStatus.Denied,
                Reason = "The registered tool has changed."
            };
        }

        var permissionResult = _permissionService.CheckPermission(
            new PermissionRequest
            {
                ToolName = pending.Tool.Name,
                RiskLevel = pending.Tool.RiskLevel
            });

        if (permissionResult.Decision == PermissionDecision.Deny)
        {
            return new ToolCallResult
            {
                ToolName = pending.Tool.Name,
                Status = ToolCallStatus.Denied,
                Reason = permissionResult.Reason
            };
        }

        if (permissionResult.Decision != PermissionDecision.Allow
            && permissionResult.Decision != PermissionDecision.RequireConfirmation)
        {
            return new ToolCallResult
            {
                ToolName = pending.Tool.Name,
                Status = ToolCallStatus.Denied,
                Reason = "The permission service returned an unsupported decision."
            };
        }

        return await ExecuteToolAsync(
            pending.Tool,
            pending.Arguments,
            cancellationToken);
    }

    private async Task<ToolCallResult> ProcessToolCallAsync(
        ToolCallRequest toolCall,
        CancellationToken cancellationToken)
    {
        var tool = FindTool(toolCall.ToolName);

        if (tool is null)
        {
            return new ToolCallResult
            {
                ToolName = toolCall.ToolName,
                Status = ToolCallStatus.NotFound,
                Reason = "The requested tool is not registered."
            };
        }

        try
        {
            var permissionResult = _permissionService.CheckPermission(
                new PermissionRequest
                {
                    ToolName = tool.Name,
                    RiskLevel = tool.RiskLevel
                });

            switch (permissionResult.Decision)
            {
                case PermissionDecision.Allow:
                    return await ExecuteToolAsync(
                        tool,
                        toolCall.Arguments,
                        cancellationToken);

                case PermissionDecision.RequireConfirmation:
                    var confirmationId = Guid.NewGuid();

                    _pendingConfirmations.TryAdd(
                        confirmationId,
                        new PendingConfirmation
                        {
                            Tool = tool,
                            Arguments = toolCall.Arguments
                        });

                    return new ToolCallResult
                    {
                        ToolName = tool.Name,
                        Status = ToolCallStatus.PendingConfirmation,
                        Reason = permissionResult.Reason,
                        ConfirmationId = confirmationId
                    };

                case PermissionDecision.Deny:
                default:
                    return new ToolCallResult
                    {
                        ToolName = tool.Name,
                        Status = ToolCallStatus.Denied,
                        Reason = permissionResult.Reason
                    };
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return new ToolCallResult
            {
                ToolName = tool.Name,
                Status = ToolCallStatus.Failed,
                Reason = exception.Message
            };
        }
    }

    private async Task<ToolCallResult> ExecuteToolAsync(
        ITool tool,
        string arguments,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await tool.ExecuteAsync(
                arguments,
                cancellationToken);

            return new ToolCallResult
            {
                ToolName = tool.Name,
                Status = ToolCallStatus.Executed,
                Result = result ?? string.Empty
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return new ToolCallResult
            {
                ToolName = tool.Name,
                Status = ToolCallStatus.Failed,
                Reason = exception.Message
            };
        }
    }

    private ITool? FindTool(string toolName)
    {
        return _toolRegistry.GetAll().FirstOrDefault(
            tool => string.Equals(
                tool.Name,
                toolName,
                StringComparison.Ordinal));
    }
}
