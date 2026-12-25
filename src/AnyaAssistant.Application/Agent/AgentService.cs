using System.Collections.Concurrent;
using System.Text.Json;
using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Tools;

namespace AnyaAssistant.Application.Agent;

/// <summary>
/// Agent Orchestrator. Цикл: brain → tool call → permission → tool result → brain.
/// Цикл заканчивается, когда Brain не просит инструменты, когда нужно подтверждение
/// пользователя или когда достигнут лимит итераций.
/// </summary>
public sealed class AgentService
{
    private const int MaxPromptArgumentsLength = 500;

    private const string LocalContentWarning =
        "⚠ В этой сессии уже читались локальные файлы. "
        + "Проверьте URL/запрос на утечку данных: не отправляйте содержимое файлов во внешнюю сеть.";

    private readonly IConversationStore? _store;
    private readonly TimeProvider _clock;
    private readonly object _pendingLock = new();

    private void ExpirePending()
    {
        var now = _clock.GetUtcNow();
        foreach (var pair in _pendingConfirmations)
            if (pair.Value.Expires <= now)
                _pendingConfirmations.TryRemove(pair.Key, out _);
    }

    private readonly IBrain _brain;
    private readonly ToolRegistry _toolRegistry;
    private readonly IPermissionService _permissionService;
    private readonly int _maxIterations;
    private readonly TimeSpan _toolTimeout;

    private readonly SessionSecurityState _securityState;

    private readonly ConcurrentDictionary<Guid, PendingConfirmation>
        _pendingConfirmations = new();

    public AgentService(
        IBrain brain,
        ToolRegistry toolRegistry,
        IPermissionService permissionService,
        AgentOptions? options = null, IConversationStore? store = null, TimeProvider? clock = null)
        : this(new SessionSecurityState(), brain, toolRegistry, permissionService, options, store, clock)
    {
    }

    public AgentService(
        SessionSecurityState securityState,
        IBrain brain,
        ToolRegistry toolRegistry,
        IPermissionService permissionService,
        AgentOptions? options = null, IConversationStore? store = null, TimeProvider? clock = null)
    {
        _securityState = securityState ?? throw new ArgumentNullException(nameof(securityState));
        _store = store;
        _clock = clock ?? TimeProvider.System;
        _brain = brain ?? throw new ArgumentNullException(nameof(brain));
        _toolRegistry = toolRegistry
            ?? throw new ArgumentNullException(nameof(toolRegistry));
        _permissionService = permissionService
            ?? throw new ArgumentNullException(nameof(permissionService));

        _maxIterations = options?.MaxIterations ?? AgentOptions.DefaultMaxIterations;
        _toolTimeout = options?.ToolExecutionTimeout ?? TimeSpan.FromSeconds(60);

        if (_maxIterations < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "MaxIterations должен быть не меньше 1.");
        }

        if (_toolTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "ToolExecutionTimeout должен быть больше нуля.");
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
    public Task<AgentResponse> ProcessAsync(
        string message,
        AgentConfirmationHandler? confirmationHandler,
        CancellationToken cancellationToken = default) =>
        ProcessAsync(message, confirmationHandler, null, cancellationToken);

    internal async Task<AgentResponse> ProcessAsync(
        string message,
        AgentConfirmationHandler? confirmationHandler,
        Profile? profile,
        CancellationToken cancellationToken,
        bool unlimitedIterations = false)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();

        var availableTools = _toolRegistry.GetDefinitions();
        var brain = _brain.CreateRequestScope();

        var results = new List<ToolCallResult>();
        var previousCalls = new List<ToolCallRequest>();
        var toolResults = new List<ToolResultInfo>();

        var lastText = string.Empty;
        var history = _store?.Recent() ?? [];
        var iterations = 0;
        var limitReached = false;

        var stop = false;
        while (!stop)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!unlimitedIterations && iterations >= _maxIterations)
            {
                limitReached = true;
                break;
            }

            iterations++;
            var finalAnswerOnly = !unlimitedIterations && iterations == _maxIterations && results.Count > 0;

            var brainResponse = await brain.ProcessAsync(
                new BrainRequest
                {
                    History = history,
                    Message = message,
                    FinalAnswerOnly = finalAnswerOnly,
                    UserName = profile?.Name ?? "",
                    UserPreferences = profile?.Preferences ?? "",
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

            if (finalAnswerOnly)
            {
                limitReached = true;
                break;
            }

            var waitingForUser = false;
            var processedCall = false;
            string? repeatedSuccess = null;

            foreach (var toolCall in brainResponse.ToolCalls)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Повторный запрос того же действия проверяем по эффективному риску:
                // «заражённый» сетевой вызов тоже нельзя повторить без нового решения.
                var tool = _toolRegistry.Get(toolCall.ToolName);
                if (tool is not null
                    && GetEffectiveRisk(tool, toolCall.Arguments) is RiskLevel.Dangerous or RiskLevel.Critical)
                {
                    var previous = previousCalls.FindIndex(call => IsSameCall(call, toolCall));
                    if (previous >= 0)
                    {
                        if (results[previous].Status == ToolCallStatus.Executed)
                        {
                            repeatedSuccess = toolCall.ToolName == ToolNames.OpenApp
                                ? "Приложение открыто."
                                : "Действие уже выполнено.";
                            continue;
                        }

                        lastText = "Повторный запрос того же действия остановлен.";
                        stop = true;
                        break;
                    }
                }

                var result = await ProcessToolCallAsync(
                    toolCall,
                    cancellationToken);
                processedCall = true;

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

            if (!stop && !processedCall && repeatedSuccess != null)
            {
                lastText = repeatedSuccess;
                break;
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

        if (!limitReached && results.All(r => r.Status != ToolCallStatus.PendingConfirmation))
            _store?.Save(message, lastText);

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

        ExpirePending();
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
            return Denied(pending.Tool.Name, "Пользователь отклонил действие.");
        }

        var currentTool = _toolRegistry.Get(pending.Tool.Name);

        if (!ReferenceEquals(currentTool, pending.Tool))
        {
            return Denied(
                pending.Tool.Name,
                "Зарегистрированный инструмент изменился.");
        }

        var permissionResult = _permissionService.CheckPermission(
            new PermissionRequest
            {
                ToolName = pending.Tool.Name,
                RiskLevel = pending.EffectiveRisk
            });

        if (permissionResult.Decision == PermissionDecision.Deny)
        {
            return Denied(pending.Tool.Name, permissionResult.Reason);
        }

        if (pending.PreparedAction is not null)
        {
            try
            {
                var result = await ExecuteWithTimeoutAsync(
                    pending.PreparedAction.ExecuteAsync,
                    cancellationToken);

                MarkLocalContentRead(pending.Tool);

                var executed = new ToolCallResult
                {
                    ToolName = pending.Tool.Name,
                    Status = ToolCallStatus.Executed,
                    Result = result ?? string.Empty
                };
                _store?.Audit(executed.ToolName, executed.Status.ToString());
                return executed;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                return Failed(pending.Tool.Name, exception.Message);
            }
        }

        return await ExecuteToolAsync(
            pending.Tool,
            pending.Arguments,
            cancellationToken);
    }

    private ToolCallResult Denied(string toolName, string reason)
    {
        var result = new ToolCallResult
        {
            ToolName = toolName,
            Status = ToolCallStatus.Denied,
            Reason = reason
        };
        _store?.Audit(result.ToolName, result.Status.ToString());
        return result;
    }

    private ToolCallResult Failed(string toolName, string reason)
    {
        var result = new ToolCallResult
        {
            ToolName = toolName,
            Status = ToolCallStatus.Failed,
            Reason = reason
        };
        _store?.Audit(result.ToolName, result.Status.ToString());
        return result;
    }

    private static ToolCallResult NotFoundConfirmation() => new()
    {
        Status = ToolCallStatus.NotFound,
        Reason = "Подтверждение не найдено, уже использовано или просрочено."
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
                Reason = $"Инструмент «{toolCall.ToolName}» недоступен. Проверьте плагины."
            };
        }

        try
        {
            ToolArgumentValidator.Validate(
                toolCall.Arguments,
                tool.ParametersJsonSchema);

            var effectiveRisk = GetEffectiveRisk(tool, toolCall.Arguments);

            var permissionResult = _permissionService.CheckPermission(
                new PermissionRequest
                {
                    ToolName = tool.Name,
                    RiskLevel = effectiveRisk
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
                        permissionResult,
                        effectiveRisk);

                case PermissionDecision.Deny:
                default:
                    return Denied(tool.Name, permissionResult.Reason);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return Failed(tool.Name, exception.Message);
        }
    }

    private ToolCallResult RegisterPendingConfirmation(
        ITool tool,
        string arguments,
        PermissionResult permissionResult,
        RiskLevel effectiveRisk)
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
            // Защита плагинов: даже без IConfirmationDescriber пользователь видит,
            // что именно будет выполнено.
            prompt = $"Выполнить инструмент «{tool.Name}»?"
                + $"\nАргументы: {FormatArgumentsForPrompt(arguments)}";
        }

        if (_securityState.LocalContentRead && IsNetworkTool(tool.Name))
        {
            prompt += Environment.NewLine + LocalContentWarning;
        }

        var requiresExplicit =
            permissionResult.Decision == PermissionDecision.RequireExplicitConfirmation;

        var confirmationId = Guid.NewGuid();

        lock (_pendingLock)
        {
            ExpirePending();
            if (_pendingConfirmations.Count >= 128)
                throw new InvalidOperationException("Слишком много ожидающих подтверждений.");
            _pendingConfirmations.TryAdd(
                confirmationId,
                new PendingConfirmation
                {
                    Expires = _clock.GetUtcNow().AddMinutes(5),
                    Tool = tool,
                    Arguments = arguments,
                    Prompt = prompt,
                    RequiresExplicit = requiresExplicit,
                    EffectiveRisk = effectiveRisk,
                    PreparedAction = preparedAction
                });
        }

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
            var result = await ExecuteWithTimeoutAsync(
                token => tool.ExecuteAsync(arguments, token),
                cancellationToken);

            MarkLocalContentRead(tool);

            var executed = new ToolCallResult
            {
                ToolName = tool.Name,
                Status = ToolCallStatus.Executed,
                Result = result ?? string.Empty
            };
            _store?.Audit(executed.ToolName, executed.Status.ToString());
            return executed;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return Failed(tool.Name, exception.Message);
        }
    }

    private async Task<string> ExecuteWithTimeoutAsync(
        Func<CancellationToken, Task<string>> action,
        CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(_toolTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeout.Token);

        try
        {
            // WaitAsync гарантирует возврат по таймауту, даже если инструмент
            // игнорирует переданный CancellationToken.
            return await action(linked.Token).WaitAsync(linked.Token);
        }
        catch (OperationCanceledException) when (
            !cancellationToken.IsCancellationRequested
            && timeout.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"Инструмент не ответил за {_toolTimeout.TotalSeconds:0.#} секунд и был остановлен.");
        }
    }

    private static string FormatArgumentsForPrompt(string arguments)
    {
        var text = string.IsNullOrWhiteSpace(arguments) ? "{}" : arguments;

        if (text.Length <= MaxPromptArgumentsLength)
        {
            return text;
        }

        var cut = MaxPromptArgumentsLength;
        if (char.IsHighSurrogate(text[cut - 1]))
        {
            cut--;
        }

        return text[..cut] + "…";
    }

    private static bool IsSameCall(ToolCallRequest first, ToolCallRequest second)
    {
        if (first.ToolName != second.ToolName)
            return false;
        if (first.Arguments == second.Arguments)
            return true;

        try
        {
            using var firstJson = JsonDocument.Parse(first.Arguments);
            using var secondJson = JsonDocument.Parse(second.Arguments);
            var left = firstJson.RootElement;
            var right = secondJson.RootElement;
            if (first.ToolName == ToolNames.OpenApp
                && left.ValueKind == JsonValueKind.Object && right.ValueKind == JsonValueKind.Object
                && left.EnumerateObject().Count() == 1 && right.EnumerateObject().Count() == 1
                && left.TryGetProperty("application", out var leftApp) && leftApp.ValueKind == JsonValueKind.String
                && right.TryGetProperty("application", out var rightApp) && rightApp.ValueKind == JsonValueKind.String)
            {
                return string.Equals(leftApp.GetString()?.Trim(), rightApp.GetString()?.Trim(), StringComparison.OrdinalIgnoreCase);
            }

            return JsonElement.DeepEquals(left, right);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsLocalContentTool(string toolName) =>
        toolName == ToolNames.ReadFile || toolName == ToolNames.SearchFiles;

    private static bool IsNetworkTool(string toolName) =>
        toolName == ToolNames.WebFetch || toolName == ToolNames.WebSearch;

    private static RiskLevel EvaluateArgumentRisk(ITool tool, string arguments)
    {
        RiskLevel risk = tool.RiskLevel;

        if (tool is IRiskEvaluator evaluator)
        {
            try
            {
                RiskLevel evaluated = evaluator.EffectiveRiskFor(arguments);
                if (evaluated > risk)
                {
                    risk = evaluated;
                }
            }
            catch (Exception exception) when (exception is ArgumentException
                or System.Text.Json.JsonException)
            {
                // Некорректные аргументы отклонит валидатор схемы либо сам инструмент.
                // Здесь важно не уронить цикл проверки повторов.
            }
        }

        return risk;
    }

    private RiskLevel GetEffectiveRisk(ITool tool, string arguments)
    {
        var risk = EvaluateArgumentRisk(tool, arguments);

        if (_securityState.LocalContentRead
            && IsNetworkTool(tool.Name)
            && risk < RiskLevel.Dangerous)
        {
            return RiskLevel.Dangerous;
        }

        return risk;
    }

    private void MarkLocalContentRead(ITool tool)
    {
        if (IsLocalContentTool(tool.Name))
        {
            _securityState.MarkLocalContentRead();
        }
    }
}
