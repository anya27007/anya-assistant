using System.Collections.Concurrent;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Tools;

namespace AnyaAssistant.Application.Agent;

/// <summary>
/// Agent Orchestrator. Цикл: brain → tool call → permission → tool result → brain.
/// Цикл заканчивается, когда Brain не просит инструменты, когда нужно подтверждение
/// пользователя или когда достигнут лимит итераций.
/// </summary>
public sealed class AgentService
{
    private readonly IBrain _brain;
    private readonly ToolRegistry _toolRegistry;
    private readonly IPermissionService _permissionService;
    private readonly int _maxIterations;

    private readonly ConcurrentDictionary<Guid, PendingConfirmation>
        _pendingConfirmations = new();

    public AgentService(
        IBrain brain,
        ToolRegistry toolRegistry,
        IPermissionService permissionService,
        AgentOptions? options = null)
    {
        _brain = brain ?? throw new ArgumentNullException(nameof(brain));
        _toolRegistry = toolRegistry
            ?? throw new ArgumentNullException(nameof(toolRegistry));
        _permissionService = permissionService
            ?? throw new ArgumentNullException(nameof(permissionService));

        _maxIterations = options?.MaxIterations ?? AgentOptions.DefaultMaxIterations;

        if (_maxIterations < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "MaxIterations должен быть не меньше 1.");
        }
    }

    public Task<AgentResponse> ProcessAsync(
        string message,
        CancellationToken cancellationToken = default)
        => ProcessAsync(message, confirmationHandler: null, cancellationToken);

    /// <summary>
    /// Выполняет полный цикл агента. Если Brain запрашивает опасный инструмент,
    /// <paramref name="confirmationHandler"/> спрашивает пользователя, а результат
    /// подтверждённого или отклонённого вызова возвращается в Brain.
    /// </summary>
    public async Task<AgentResponse> ProcessAsync(
        string message,
        AgentConfirmationHandler? confirmationHandler,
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

        var results = new List<ToolCallResult>();
        var previousCalls = new List<ToolCallRequest>();
        var toolResults = new List<ToolResultInfo>();

        var lastText = string.Empty;
        var iterations = 0;
        var limitReached = false;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (iterations >= _maxIterations)
            {
                limitReached = true;
                break;
            }

            iterations++;

            var brainResponse = await _brain.ProcessAsync(
                new BrainRequest
                {
                    Message = message,
                    AvailableTools = availableTools,
                    PreviousToolCalls = previousCalls.ToArray(),
                    ToolResults = toolResults.ToArray()
                },
                cancellationToken);

            lastText = brainResponse.Text;

            if (brainResponse.ToolCalls.Count == 0)
            {
                break;
            }

            var waitingForUser = false;

            foreach (var toolCall in brainResponse.ToolCalls)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var result = await ProcessToolCallAsync(
                    toolCall,
                    cancellationToken);

                results.Add(result);
                previousCalls.Add(toolCall);
                toolResults.Add(ToResultInfo(result));

                if (result.Status == ToolCallStatus.PendingConfirmation)
                {
                    // Ничего после запроса подтверждения не выполняется до ответа пользователя.
                    waitingForUser = true;
                    break;
                }
            }

            // Пользователь должен решить. Без обработчика запрос остаётся открытым,
            // и цикл останавливается. С обработчиком результат решения возвращается
            // в Brain на следующей итерации.
            if (waitingForUser)
            {
                if (confirmationHandler is null)
                {
                    break;
                }

                var stillPending = false;

                for (var index = 0; index < results.Count; index++)
                {
                    if (results[index].Status != ToolCallStatus.PendingConfirmation)
                    {
                        continue;
                    }

                    var pending = results[index];
                    var decision = await confirmationHandler(
                        pending,
                        cancellationToken);

                    var confirmationId = pending.ConfirmationId
                        ?? throw new InvalidOperationException(
                            "Отложенный вызов не содержит идентификатор подтверждения.");

                    var resolved = await ConfirmAsync(
                        confirmationId,
                        decision.Confirmed,
                        decision.Explicit,
                        cancellationToken);

                    results[index] = resolved;
                    toolResults[index] = ToResultInfo(resolved);

                    if (resolved.Status == ToolCallStatus.PendingConfirmation)
                    {
                        stillPending = true;
                    }
                }

                if (stillPending)
                {
                    break;
                }
            }
        }

        return new AgentResponse
        {
            BrainText = lastText,
            ToolCalls = results,
            Iterations = iterations,
            IterationLimitReached = limitReached
        };
    }

    /// <summary>
    /// Возвращает зарегистрированные инструменты для отображения в хосте.
    /// </summary>
    public IReadOnlyList<ToolSummary> GetTools () =>
        _toolRegistry.GetAll ()
            .Select (tool => new ToolSummary (
                tool.Name,
                tool.Description,
                tool.RiskLevel))
            .OrderBy (tool => tool.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray ();

    /// <summary>
    /// Выполняет конкретный инструмент без Brain, сохраняя проверку разрешений
    /// и подтверждение Dangerous/Critical. Используется one-shot командой <c>tool</c>.
    /// </summary>
    public async Task<ToolCallResult> ExecuteToolAsync (
        string toolName,
        string arguments,
        AgentConfirmationHandler? confirmationHandler,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull (toolName);
        ArgumentNullException.ThrowIfNull (arguments);

        ToolCallResult result = await ProcessToolCallAsync (
            new ToolCallRequest
            {
                ToolName = toolName,
                Arguments = arguments
            },
            cancellationToken);

        if (result.Status != ToolCallStatus.PendingConfirmation
            || confirmationHandler is null)
        {
            return result;
        }

        Guid confirmationId = result.ConfirmationId
            ?? throw new InvalidOperationException (
                "Отложенный вызов не содержит идентификатор подтверждения.");

        AgentConfirmation decision = await confirmationHandler (
            result,
            cancellationToken);

        return await ConfirmAsync (
            confirmationId,
            decision.Confirmed,
            decision.Explicit,
            cancellationToken);
    }

    /// <summary>
    /// Принимает решение пользователя. Для Critical нужен explicitConfirmation = true.
    /// При вызове через ProcessAsync с обработчиком результат подтверждённого
    /// вызова возвращается в Brain на следующей итерации.
    /// </summary>
    public async Task<ToolCallResult> ConfirmAsync(
        Guid confirmationId,
        bool confirmed,
        bool explicitConfirmation = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!_pendingConfirmations.TryGetValue(confirmationId, out var peeked))
        {
            return NotFoundConfirmation();
        }

        // Critical: простого «да» мало. Запрос остаётся открытым.
        if (confirmed && peeked.RequiresExplicit && !explicitConfirmation)
        {
            return new ToolCallResult
            {
                ToolName = peeked.Tool.Name,
                Status = ToolCallStatus.PendingConfirmation,
                Reason = "Для этого действия нужно отдельное явное подтверждение.",
                ConfirmationId = confirmationId,
                ConfirmationPrompt = peeked.Prompt,
                RequiresExplicitConfirmation = true
            };
        }

        if (!_pendingConfirmations.TryRemove(confirmationId, out var pending))
        {
            return NotFoundConfirmation();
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

        var currentTool = _toolRegistry.Get(pending.Tool.Name);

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

        if (pending.PreparedAction is not null)
        {
            try
            {
                var result = await pending.PreparedAction.ExecuteAsync(cancellationToken);
                return new ToolCallResult
                {
                    ToolName = pending.Tool.Name,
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
                    ToolName = pending.Tool.Name,
                    Status = ToolCallStatus.Failed,
                    Reason = exception.Message
                };
            }
        }

        return await ExecuteToolAsync(
            pending.Tool,
            pending.Arguments,
            cancellationToken);
    }

    private static ToolCallResult NotFoundConfirmation() => new()
    {
        Status = ToolCallStatus.NotFound,
        Reason = "Confirmation request was not found or was already used."
    };

    private static ToolResultInfo ToResultInfo(ToolCallResult result) => new()
    {
        ToolName = result.ToolName,
        Status = result.Status.ToString(),
        Content = result.Status == ToolCallStatus.Executed
            ? result.Result
            : result.Reason
    };

    private async Task<ToolCallResult> ProcessToolCallAsync(
        ToolCallRequest toolCall,
        CancellationToken cancellationToken)
    {
        var tool = _toolRegistry.Get(toolCall.ToolName);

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
                case PermissionDecision.RequireExplicitConfirmation:
                    return RegisterPendingConfirmation(
                        tool,
                        toolCall.Arguments,
                        permissionResult);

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

    private ToolCallResult RegisterPendingConfirmation(
        ITool tool,
        string arguments,
        PermissionResult permissionResult)
    {
        // Если инструмент не может описать действие (например, приложение не найдено),
        // исключение уходит наверх и вызов завершается как Failed. Пользователя
        // не просят подтверждать то, что выполнить нельзя.
        PreparedConfirmationAction? preparedAction = null;
        string prompt;
        if (tool is IPreparedConfirmation prepared)
        {
            preparedAction = prepared.PrepareAction(arguments);
            prompt = preparedAction.Prompt;
        }
        else if (tool is IConfirmationDescriber describer)
        {
            prompt = describer.DescribeAction(arguments);
        }
        else
        {
            prompt = $"Выполнить инструмент «{tool.Name}»?";
        }

        var requiresExplicit =
            permissionResult.Decision == PermissionDecision.RequireExplicitConfirmation;

        var confirmationId = Guid.NewGuid();

        _pendingConfirmations.TryAdd(
            confirmationId,
            new PendingConfirmation
            {
                Tool = tool,
                Arguments = arguments,
                Prompt = prompt,
                RequiresExplicit = requiresExplicit,
                PreparedAction = preparedAction
            });

        return new ToolCallResult
        {
            ToolName = tool.Name,
            Status = ToolCallStatus.PendingConfirmation,
            Reason = permissionResult.Reason,
            ConfirmationId = confirmationId,
            ConfirmationPrompt = prompt,
            RequiresExplicitConfirmation = requiresExplicit
        };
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
}
