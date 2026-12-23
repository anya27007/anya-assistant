// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;

using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Hosting;

using SharpConsoleUI;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Layout;
using SharpConsoleUI.Parsing;

namespace AnyaAssistant.Cli.Ui;

/// <summary>
/// Окно интерактивного чата на SharpConsoleUI
/// </summary>
internal sealed class ChatWindow : IChatCommandHost, IDisposable
{
    private const string BaseHint = "enter — отправить   / — команды";
    private const string SuggestionHint = "↑↓ — выбор   enter — подставить   esc — скрыть";
    private const string SendingHint = "ожидание ответа…   ctrl+c — отменить";
    private const string NotFoundHint = "команда не найдена. /help — список команд";
    private const string PlaceholderText = "введите сообщение…";
    private const int MaxInputLength = 25000;
    private const int MaxEntries = 25000;
    private const int MaxSuggestionListHeight = 8;

    // Исходная палитра OpenCode.
    private static readonly Color Background = new(0x0A, 0x0A, 0x0A);
    private static readonly Color Panel = new(0x1C, 0x1C, 0x1C);
    private static readonly Color TextColor = new(0xEE, 0xEE, 0xEE);
    private static readonly Color Muted = new(0x80, 0x80, 0x80);
    private static readonly Color Accent = new(0xF4, 0x72, 0xB6);
    private static readonly Color Selection = new(0x3A, 0x1F, 0x30);

    private static readonly string[] GlyphA =
    [
        ".###.",
        "....#",
        ".####",
        "#...#",
        ".####"
    ];

    private static readonly string[] GlyphN =
    [
        "####.",
        "#...#",
        "#...#",
        "#...#",
        "#...#"
    ];

    private static readonly string[] GlyphY =
    [
        "#...#",
        "#...#",
        ".####",
        "....#",
        ".###."
    ];

    private readonly ConsoleWindowSystem _windowSystem;
    private readonly ChatCommandRegistry _commands;
    private readonly IChatBackend _backend;
    private readonly bool _useColor;
    private readonly Window _window;
    private readonly ChatTranscriptControl _history;
    private readonly PromptControl _input;
    private readonly MarkupControl _welcome;
    private readonly MarkupControl _suggestionList;
    private readonly MarkupControl _inputAccent;
    private readonly StatusBarControl _statusBar;
    private readonly StatusBarItem _statusItem;
    private readonly GridControl _layout;
    private readonly List<IChatCommand> _suggestions = [];

    private CancellationTokenSource? _sendCts;
    private TaskCompletionSource<ChatConfirmationDecision>? _confirmation;
    private ChatConfirmationRequest? _confirmationRequest;
    private int _selectedSuggestion;
    private bool _isSending;
    private bool _isWelcome = true;
    private bool _isClosed;
    private bool _disposed;
    private bool _resourcesDisposed;

    /// <summary>Создаёт окно чата.</summary>
    public ChatWindow(
        ConsoleWindowSystem windowSystem,
        ChatCommandRegistry commands,
        IChatBackend backend,
        bool useColor = true)
    {
        ArgumentNullException.ThrowIfNull(windowSystem);
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(backend);

        _windowSystem = windowSystem;
        _commands = commands;
        _backend = backend;
        _useColor = useColor;

        Color background = useColor ? Background : Color.Default;
        Color panel = useColor ? Panel : Color.Default;
        Color textColor = useColor ? TextColor : Color.Default;
        Color muted = useColor ? Muted : Color.Default;
        Color accent = useColor ? Accent : Color.Default;

        _window = new WindowBuilder(_windowSystem)
            .WithTitle("Anya assistant")
            .WithColors(textColor, background)
            .AtPosition(0, 0)
            .WithSize(100, 30)
            .WithMinimumSize(60, 18)
            .Borderless()
            .Resizable(false)
            .Movable(false)
            .Closable(false)
            .Maximized()
            .Build();

        // Стартовый экран: пиксельный логотип и розовые команды.
        _welcome = Controls.Markup()
            .AddLine(Markup(BuildLogoLine(GlyphA, GlyphN, 0)))
            .AddLine(Markup(BuildLogoLine(GlyphA, GlyphN, 1)))
            .AddLine(Markup(BuildLogoLine(GlyphA, GlyphN, 2)))
            .AddLine(Markup("\n[#F472B6 bold]Personal assistant for everyday tasks[/]\n"))
            .AddLine(Markup("[#F472B6 bold]/help[/] [#808080]список команд   [/] [#F472B6 bold]/close[/] [#808080]выход[/]"))
            .Build();
        _welcome.HorizontalAlignment = HorizontalAlignment.Left;
        _welcome.VerticalAlignment = VerticalAlignment.Center;
        _welcome.Padding = new Padding(2, 0, 0, 0);

        // История использует исходные цвета: чёрный фон, серая панель пользователя,
        // розовая полоса слева. У Anya и системных сообщений нет лишних карточек.
        _history = new ChatTranscriptControl
        {
            Name = "ChatHistory",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Fill,
            MessagesSelectable = true,
            MessageRailEnabled = true,
            MessageRailColor = accent
        };

        _history.SetRoleStyle(ChatRole.User, new ChatRoleStyle
        {
            Markdown = false,
            ShowHeader = false,
            HeaderStyle = CollapsibleHeaderStyle.Borderless,
            Background = panel,
            Rail = true,
            RailColor = accent,
            Margin = new Margin(1, 0, 1, 1)
        });

        _history.SetRoleStyle(ChatRole.Assistant, new ChatRoleStyle
        {
            Markdown = true,
            ShowHeader = false,
            HeaderStyle = CollapsibleHeaderStyle.Borderless,
            Background = background,
            Rail = false,
            Margin = new Margin(1, 0, 1, 1)
        });

        _history.SetRoleStyle(ChatRole.System, new ChatRoleStyle
        {
            Markdown = false,
            ShowHeader = false,
            HeaderStyle = CollapsibleHeaderStyle.Borderless,
            Background = background,
            Rail = false,
            Margin = new Margin(1, 0, 1, 1)
        });

        _suggestionList = Controls.Markup().Build();
        _inputAccent = Controls.Markup().AddLine(Markup("[#F472B6]▌[/]")).Build();
        _inputAccent.VerticalAlignment = VerticalAlignment.Fill;
        _suggestionList.Visible = false;
        _suggestionList.HorizontalAlignment = HorizontalAlignment.Stretch;

        _input = Controls.Prompt()
            .WithPlaceholder(PlaceholderText)
            .WithMaxLength(MaxInputLength)
            .WithInputBackgroundColor(panel)
            .WithInputFocusedBackgroundColor(panel)
            .WithInputForegroundColor(textColor)
            .WithInputFocusedForegroundColor(textColor)
            .UnfocusOnEnter(false)
            .WithHistory()
            .OnEntered((_, text) => HandleEntered(text))
            .OnInputChanged((_, text) => UpdateSuggestions(text))
            .Build();
        _input.HorizontalAlignment = HorizontalAlignment.Stretch;

        _statusBar = Controls.StatusBar()
            .WithBackgroundColor(background)
            .WithForegroundColor(muted)
            .Build();
        _statusItem = _statusBar.AddLeftText(Markup($"[#808080]{BaseHint}[/]"));
        _statusBar.AddRightText(Markup("[#808080]Anya assistant[/]"));

        // Без рамок и декоративных панелей: только история, ввод и подсказка.
        _layout = Controls.Grid()
            .Columns(GridLength.Cells(1), GridLength.Star(1))
            .Rows(
                GridLength.Star(1),
                GridLength.Auto(),
                GridLength.Auto(),
                GridLength.Auto())
            .RowGap(1)
            .Place(_history, 0, 0, colSpan: 2)
            .Place(_welcome, 0, 0, colSpan: 2)
            .Place(_suggestionList, 1, 0, colSpan: 2)
            .Place(_inputAccent, 2, 0)
            .Place(_input, 2, 1)
            .Place(_statusBar, 3, 0, colSpan: 2)
            .WithVerticalAlignment(VerticalAlignment.Fill)
            .WithAlignment(HorizontalAlignment.Stretch)
            .Build();

        _window.AddControl(_layout);
        _window.PreviewKeyPressed += HandleKeyPressed;

        ApplyLayout(welcome: true);
        SetHint(BaseHint);
    }

    public void Show() => _windowSystem.AddWindow(_window);

    /// <summary>Добавляет сообщение пользователя в историю.</summary>
    public void AddUserMessage(string text)
    {
        if (_disposed || string.IsNullOrWhiteSpace(text))
            return;

        RunOnUiThread(() => AppendMessage(ChatRole.User, text));
    }

    /// <summary>Добавляет ответ Anya в историю.</summary>
    public void AddAnyaMessage(string text)
    {
        if (_disposed || string.IsNullOrWhiteSpace(text))
            return;

        RunOnUiThread(() => AppendMessage(ChatRole.Assistant, text));
    }

    /// <inheritdoc />
    public void WriteSystemMessage(string text)
    {
        if (_disposed || string.IsNullOrWhiteSpace(text))
            return;

        RunOnUiThread(() => AppendMessage(ChatRole.System, text));
    }

    /// <inheritdoc />
    public void ClearHistory()
    {
        RunOnUiThread(() =>
        {
            foreach (ChatMessageId id in _history.MessageIds.ToArray())
                _history.RemoveMessage(id);

            _input.SetInput(string.Empty);
            HideSuggestions();
            ApplyLayout(welcome: true);
        });
    }

    /// <inheritdoc />
    public void Close()
    {
        if (_disposed || _isClosed)
            return;

        _isClosed = true;
        _disposed = true;
        CancelCurrentRequest();
        _windowSystem.Shutdown(0);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_resourcesDisposed)
            return;

        _resourcesDisposed = true;
        _disposed = true;
        _sendCts?.Dispose();
        _history.Dispose();
    }

    internal static bool KeepDraft(bool sending, bool confirming) => sending && !confirming;

    private void HandleEntered(string rawText)
    {
        string text = rawText.Trim();
        if (text.Length == 0)
            return;

        if (KeepDraft(_isSending, _confirmation is not null))
        {
            _input.SetInput(rawText);
            SetHint("Дождитесь ответа. Введённый текст сохранён.");
            return;
        }

        if (_confirmation is not null)
        {
            HandleConfirmationInput(text);
            return;
        }

        if (_suggestions.Count > 0)
        {
            IChatCommand selected = _suggestions[_selectedSuggestion];
            int tokenStart = text.LastIndexOfAny([' ', '\t', '\n']) + 1;
            string token = text[tokenStart..];
            if (token.StartsWith('/')
                && !string.Equals(token, selected.Name, StringComparison.OrdinalIgnoreCase))
            {
                _input.SetInput(string.Concat(
                    text.AsSpan(0, tokenStart),
                    selected.Name,
                    text.AsSpan(tokenStart + token.Length)));
                HideSuggestions();
                return;
            }
        }

        _input.SetInput(string.Empty);
        HideSuggestions();
        _ = SendAsync(text);
    }

    private async Task SendAsync(string text)
    {
        if (_disposed || _isSending)
            return;

        if (text.Length > MaxInputLength)
        {
            WriteSystemMessage($"Сообщение слишком длинное: максимум {MaxInputLength} символов.");
            return;
        }

        IReadOnlyList<IChatCommand> commands = _commands.ExtractCommands(text);
        if (commands.Count > 0)
        {
            string arguments = ExtractCommandArguments(text);
            foreach (IChatCommand command in commands)
            {
                await RunCommandAsync(command, arguments).ConfigureAwait(false);
                if (_disposed || _isClosed)
                    return;
            }
            return;
        }

        // Остальные slash-команды (/name, /chat, /history, /undo, /write, /agent и т.п.)
        // принадлежат единому ChatSession в Application и обрабатываются через backend.
        await SendToBackendAsync(text).ConfigureAwait(false);
    }

    private async Task SendToBackendAsync(string text)
    {
        _isSending = true;
        using CancellationTokenSource cts = new();
        _sendCts = cts;

        await OnUiAsync(() =>
        {
            ApplyLayout(welcome: false);
            AppendMessage(ChatRole.User, text);
            SetHint(SendingHint);
        }).ConfigureAwait(false);

        try
        {
            ChatReply reply = await Task.Run(async () =>
                await _backend.SendAsync(text, RequestConfirmationAsync, cts.Token), cts.Token)
                .ConfigureAwait(false);

            await OnUiAsync(() =>
            {
                foreach (ChatToolActivity activity in reply.ToolActivities)
                    AppendToolActivity(activity);

                if (string.IsNullOrWhiteSpace(reply.Text))
                    AppendMessage(ChatRole.System, "Диалоговое ядро вернуло пустой ответ.");
                else
                    AppendMessage(ChatRole.Assistant, reply.Text);

                if (reply.IterationLimitReached)
                {
                    AppendMessage(
                        ChatRole.System,
                        "Достигнут лимит итераций агента. Запрос остановлен.");
                }
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            await OnUiAsync(() => AppendMessage(ChatRole.System, "Запрос отменён.")).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            await OnUiAsync(() => AppendMessage(ChatRole.System, $"Ошибка: {exception.Message}")).ConfigureAwait(false);
        }
        finally
        {
            if (ReferenceEquals(_sendCts, cts))
                _sendCts = null;

            _isSending = false;
            await OnUiAsync(() => SetHint(BaseHint)).ConfigureAwait(false);
        }
    }

    private void AppendToolActivity(ChatToolActivity activity)
    {
        string status = activity.Status switch
        {
            "Executed" => "выполнено",
            "Denied" => "запрещено",
            "Failed" => "ошибка",
            "NotFound" => "инструмент не найден",
            "PendingConfirmation" => "ожидает подтверждения",
            _ => activity.Status
        };

        string message = $"Инструмент «{activity.ToolName}»: {status}.";
        string detail = activity.ToolName == AnyaAssistant.Abstractions.Tools.ToolNames.WebSearch && activity.Status == "Executed"
            ? string.Empty
            : activity.Detail?.Trim() ?? string.Empty;

        if (detail.Length > 0)
        {
            if (detail.Length > 2000)
                detail = string.Concat(detail.AsSpan(0, 2000), "…");

            message = string.Concat(message, Environment.NewLine, detail);
        }

        AppendMessage(ChatRole.System, message);
    }

    private async ValueTask<ChatConfirmationDecision> RequestConfirmationAsync(
        ChatConfirmationRequest request,
        CancellationToken cancellationToken)
    {
        TaskCompletionSource<ChatConfirmationDecision> completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        await OnUiAsync(() =>
        {
            if (_disposed)
            {
                completion.TrySetCanceled(cancellationToken);
                return;
            }

            _confirmation = completion;
            _confirmationRequest = request;

            AppendMessage(
                ChatRole.System,
                string.IsNullOrWhiteSpace(request.Prompt)
                    ? $"Инструмент «{request.ToolName}» запрашивает подтверждение."
                    : request.Prompt);

            AppendMessage(
                ChatRole.System,
                request.RequiresExplicitConfirmation
                    ? "Для подтверждения введите yes, для отмены — no."
                    : "Подтвердить действие? y — да, n — нет.");

            SetHint(request.RequiresExplicitConfirmation
                ? "подтверждение: введите yes или no"
                : "подтверждение: y или n");
        }).ConfigureAwait(false);

        using CancellationTokenRegistration registration = cancellationToken.Register(
            () => completion.TrySetCanceled(cancellationToken));

        try
        {
            return await completion.Task.ConfigureAwait(false);
        }
        finally
        {
            await OnUiAsync(() =>
            {
                if (ReferenceEquals(_confirmation, completion))
                {
                    _confirmation = null;
                    _confirmationRequest = null;
                    SetHint(_isSending ? SendingHint : BaseHint);
                }
            }).ConfigureAwait(false);
        }
    }

    private void HandleConfirmationInput(string text)
    {
        bool confirmed = text.Equals("y", StringComparison.OrdinalIgnoreCase)
            || text.Equals("yes", StringComparison.OrdinalIgnoreCase)
            || text.Equals("д", StringComparison.OrdinalIgnoreCase)
            || text.Equals("да", StringComparison.OrdinalIgnoreCase);

        bool denied = text.Equals("n", StringComparison.OrdinalIgnoreCase)
            || text.Equals("no", StringComparison.OrdinalIgnoreCase)
            || text.Equals("н", StringComparison.OrdinalIgnoreCase)
            || text.Equals("нет", StringComparison.OrdinalIgnoreCase);

        bool requiresExplicit = _confirmationRequest?.RequiresExplicitConfirmation == true;
        bool explicitlyConfirmed = text.Equals("yes", StringComparison.OrdinalIgnoreCase);

        if (requiresExplicit && confirmed && !explicitlyConfirmed)
        {
            WriteSystemMessage("Для этого действия требуется явное подтверждение: введите yes.");
            _input.SetInput(string.Empty);
            return;
        }

        if (!confirmed && !denied)
        {
            WriteSystemMessage(requiresExplicit
                ? "Непонятный ответ. Введите yes для подтверждения или no для отмены."
                : "Непонятный ответ. Введите y для подтверждения или n для отмены.");
            _input.SetInput(string.Empty);
            return;
        }

        TaskCompletionSource<ChatConfirmationDecision>? completion = _confirmation;
        _confirmation = null;
        _confirmationRequest = null;
        _input.SetInput(string.Empty);
        HideSuggestions();
        SetHint(SendingHint);

        completion?.TrySetResult(new ChatConfirmationDecision(
            Confirmed: confirmed,
            Explicit: explicitlyConfirmed));
    }

    private static string ExtractCommandArguments(string text)
    {
        string trimmed = text.TrimStart();
        int index = 0;
        while (index < trimmed.Length && !char.IsWhiteSpace(trimmed[index]))
            index++;
        return index >= trimmed.Length ? string.Empty : trimmed[(index + 1)..].Trim();
    }

    private async Task RunCommandAsync(IChatCommand command, string arguments = "")
    {
        _isSending = true;
        using CancellationTokenSource cts = new();
        _sendCts = cts;

        try
        {
            ChatCommandContext context = new(this, _commands.Commands, arguments);
            await command.ExecuteAsync(context, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            WriteSystemMessage("Запрос отменён.");
        }
        catch (Exception exception)
        {
            WriteSystemMessage($"Ошибка команды {command.Name}: {exception.Message}");
        }
        finally
        {
            if (ReferenceEquals(_sendCts, cts))
                _sendCts = null;

            _isSending = false;
            RunOnUiThread(() => SetHint(BaseHint));
        }
    }

    private void UpdateSuggestions(string input)
    {
        if (_disposed || _isSending)
        {
            HideSuggestions();
            return;
        }

        int tokenStart = input.LastIndexOfAny([' ', '\t', '\n']) + 1;
        string token = input[tokenStart..];
        if (!token.StartsWith('/'))
        {
            HideSuggestions();
            return;
        }

        _suggestions.Clear();
        _suggestions.AddRange(_commands.Suggest(token));
        _selectedSuggestion = 0;

        if (_suggestions.Count == 0)
        {
            _suggestionList.Text = Markup($"[#808080]команда не найдена: {MarkupParser.Escape(TerminalText.Sanitize(token))}[/]");
            _suggestionList.Visible = true;
            SetHint(NotFoundHint);
            return;
        }

        RenderSuggestions();
        SetHint(SuggestionHint);
    }

    private void RenderSuggestions()
    {
        int visibleCount = Math.Min(_suggestions.Count, MaxSuggestionListHeight);
        StringBuilder markup = new();

        for (int index = 0; index < visibleCount; index++)
        {
            IChatCommand command = _suggestions[index];
            bool selected = index == _selectedSuggestion;
            string nameStyle = selected
                ? "#EEEEEE on #3A1F30 bold"
                : "#EEEEEE on #1C1C1C bold";
            string descriptionStyle = selected
                ? "#EEEEEE on #3A1F30"
                : "#808080 on #1C1C1C";

            markup.Append("[#F472B6] [/]");
            markup.Append('[').Append(nameStyle).Append("] ")
                .Append(MarkupParser.Escape(TerminalText.Sanitize(command.Name))).Append(" [/]");
            markup.Append('[').Append(descriptionStyle).Append("]  ")
                .Append(MarkupParser.Escape(TerminalText.Sanitize(command.Description))).Append(" [/]");
            if (index + 1 < visibleCount)
                markup.AppendLine();
        }

        _suggestionList.Text = Markup(markup.ToString ());
        _suggestionList.Visible = true;
    }

    private void MoveSelection(int delta)
    {
        if (_suggestions.Count == 0)
            return;

        _selectedSuggestion = (_selectedSuggestion + delta + _suggestions.Count) % _suggestions.Count;
        RenderSuggestions();
    }

    private void HideSuggestions()
    {
        _suggestions.Clear();
        _suggestionList.Visible = false;
        if (!_isSending)
            SetHint(BaseHint);
    }

    private void HandleKeyPressed(object? sender, KeyPressedEventArgs e)
    {
        ConsoleKey key = e.KeyInfo.Key;
        bool ctrl = e.KeyInfo.Modifiers.HasFlag(ConsoleModifiers.Control);

        if (ctrl && key == ConsoleKey.C)
        {
            e.Handled = true;
            CancelCurrentRequest();
            return;
        }

        if (ctrl && key == ConsoleKey.Q)
        {
            e.Handled = true;
            Close();
            return;
        }

        if (_suggestions.Count == 0)
        {
            if (key == ConsoleKey.Escape && _suggestionList.Visible)
            {
                e.Handled = true;
                HideSuggestions();
            }
            return;
        }

        if (key == ConsoleKey.UpArrow)
        {
            e.Handled = true;
            MoveSelection(-1);
        }
        else if (key == ConsoleKey.DownArrow)
        {
            e.Handled = true;
            MoveSelection(1);
        }
        else if (key == ConsoleKey.Escape)
        {
            e.Handled = true;
            HideSuggestions();
        }
    }

    private void AppendMessage(ChatRole role, string text)
    {
        if (_disposed)
            return;

        if (_isWelcome)
            ApplyLayout(welcome: false);

        // Ответы ассистента рендерятся как Markdown средствами SharpConsoleUI.
        // Остальные роли экранируем, чтобы пользовательский ввод не попал в markup.
        string sanitized = TerminalText.Sanitize(text);
        string content = role == ChatRole.Assistant
            ? sanitized
            : MarkupParser.Escape(sanitized);

        if (_history.MessageIds.Count >= MaxEntries)
            _history.RemoveMessage(_history.MessageIds[0]);
        _history.AddMessage(role, content);
    }

    private void ApplyLayout(bool welcome)
    {
        _isWelcome = welcome;
        _welcome.Visible = welcome;
        _history.Visible = !welcome;
    }

    private void SetHint(string text)
    {
        if (_disposed)
            return;

        _statusItem.Label = Markup($"[#808080]{MarkupParser.Escape(TerminalText.Sanitize(text))}[/]");
    }

    public void CancelCurrentRequest()
    {
        try
        {
            _sendCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Запрос уже завершился.
        }
    }

    private void RunOnUiThread(Action action)
    {
        if (_disposed)
            return;

        _windowSystem.EnqueueOnUIThread(() =>
        {
            if (!_disposed)
                action();
        });
    }

    private Task OnUiAsync(Action action)
    {
        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _windowSystem.EnqueueOnUIThread(() =>
        {
            try
            {
                if (!_disposed)
                    action();
                completion.SetResult();
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        });
        return completion.Task;
    }

    private string Markup (string value)
        => _useColor ? value : MarkupParser.Remove (value);

    private static string BuildLogoLine(string[] first, string[] second, int terminalRow)
    {
        int pixelRow = terminalRow * 2;
        string left = BuildLogo(first, second, pixelRow);
        string right = BuildLogo(GlyphY, GlyphA, pixelRow);
        return $"[#808080]{left}[/] [#EEEEEE]{right}[/]";
    }

    private static string BuildLogo(string[] first, string[] second, int pixelRow)
    {
        string[][] glyphs = [first, second];
        int width = 11;
        string top = string.Join('.', glyphs.Select(glyph => glyph[pixelRow]));
        string bottom = pixelRow + 1 < first.Length
            ? string.Join('.', glyphs.Select(glyph => glyph[pixelRow + 1]))
            : new string('.', width);

        char[] line = new char[width];
        for (int column = 0; column < width; column++)
        {
            bool upper = top[column] == '#';
            bool lower = bottom[column] == '#';
            line[column] = (upper, lower) switch
            {
                (true, true) => '█',
                (true, false) => '▀',
                (false, true) => '▄',
                _ => ' '
            };
        }

        return new string(line);
    }
}
