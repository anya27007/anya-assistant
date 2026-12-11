// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.ObjectModel;

using AnyaAssistant.Cli.Commands;

using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.Editor;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

using Attribute = Terminal.Gui.Drawing.Attribute;

namespace AnyaAssistant.Cli.Ui;

/// <summary>
/// Окно интерактивного чата: история сообщений, поле ввода, подсказки команд
/// </summary>
// TextView помечен устаревшим в пользу внешнего пакета tui-cs/Editor; для простого
// прокручиваемого лога встроенного TextView достаточно. Поле ввода использует
// Editor из Terminal.Gui.Editor в однострочном режиме.
internal sealed class ChatWindow : Window, IChatCommandHost
{
    private const string UserAuthor = "Вы";
    private const string AnyaAuthor = "Anya";
    private const string BaseHint =
        "Enter — отправить   / — команды   ↑↓ — выбор   PgUp/PgDn — история   /help";
    private const string SuggestionHint = "↑↓ — выбор   Enter — подставить   Esc — скрыть";
    private const string SendingHint = "Ожидание ответа…   Ctrl+C — отменить";
    private const string NotFoundHint = "Команда не найдена. /help — список команд";
    private const string NotFoundText = "Команда не найдена";
    private const int MaxInputLength = 4000;
    private const int MaxTranscriptLines = 2000;
    private const int MaxSuggestionListHeight = 8;
    private const int HistoryScrollLines = 10;

    private readonly IApplication _app;
    private readonly ChatCommandRegistry _commands;
    private readonly IChatBackend _backend;
    private readonly Queue<string> _transcript = new ();
    private readonly List<IChatCommand> _suggestions = [];

#pragma warning disable CS0618 // TextView оставлен для простого read-only лога, см. комментарий к классу.
    private readonly TextView _history;
#pragma warning restore CS0618
    private readonly Label _hint;
    private readonly Editor _input;
    private readonly ListView _commandList;

    private CancellationTokenSource? _sendCts;
    private bool _isSending;
    private bool _isTruncatingInput;
    private bool _isClosed;
    private bool _disposed;

    /// <summary>
    /// Создаёт окно чата.
    /// </summary>
    /// <param name="app">Приложение Terminal.Gui.</param>
    /// <param name="commands">Реестр команд чата.</param>
    /// <param name="backend">
    /// Источник ответов. Если не задан, используется <see cref="UnavailableChatBackend"/>.
    /// </param>
    public ChatWindow (IApplication app, ChatCommandRegistry commands, IChatBackend? backend = null)
    {
        ArgumentNullException.ThrowIfNull (app);
        ArgumentNullException.ThrowIfNull (commands);

        _app = app;
        _commands = commands;
        _backend = backend ?? new UnavailableChatBackend ();

        Title = "Чат";
        BorderStyle = LineStyle.Dotted;
        SetScheme (CreateBlackScheme ());

#pragma warning disable CS0618 // TextView оставлен для простого read-only лога.
        _history = new TextView
        {
            X = 0,
            Y = 0,
            Width = Dim.Fill (),
            Height = Dim.Fill (2),
            ReadOnly = true,
            CanFocus = false,
            WordWrap = true
        };
#pragma warning restore CS0618

        _hint = new Label
        {
            X = 1,
            Y = Pos.AnchorEnd (2),
            Width = Dim.Fill (),
            Height = 1,
            Text = BaseHint
        };

        _input = new Editor
        {
            X = 0,
            Y = Pos.AnchorEnd (1),
            Width = Dim.Fill (),
            Height = 1,
            Multiline = false,
            WordWrap = false
        };
        _input.ContentChanged += (_, _) => OnInputContentChanged ();
        _input.KeyDown += OnInputKeyDown;

        _commandList = new ListView
        {
            X = 0,
            Y = Pos.AnchorEnd () - 2,
            Width = Dim.Fill (),
            Height = 3,
            BorderStyle = LineStyle.Single,
            Title = "Команды",
            CanFocus = false,
            Visible = false
        };

        Add (_history, _hint, _input, _commandList);

        AppendLine ("Добро пожаловать в чат Anya.");
        AppendLine ("Введите сообщение и нажмите Enter. /help — список команд.");
        AppendLine ($"Доступные команды: {string.Join (" ", _commands.Commands.Select (command => command.Name))}.");
        AppendLine (string.Empty);
        SetHint (BaseHint);

        _input.SetFocus ();
    }

    /// <summary>
    /// Добавляет в историю сообщение пользователя. Вызывать из потока интерфейса.
    /// </summary>
    /// <param name="text">Текст сообщения.</param>
    public void AddUserMessage (string text)
    {
        if (_disposed)
        {
            return;
        }

        AppendMessage (UserAuthor, text);
    }

    /// <summary>
    /// Добавляет в историю сообщение Anya. Метод можно вызывать из фонового потока.
    /// </summary>
    /// <param name="text">Текст ответа.</param>
    public void AddAnyaMessage (string text)
        => RunOnUiThread (() => AppendMessage (AnyaAuthor, text));

    /// <inheritdoc />
    public void ClearHistory ()
        => RunOnUiThread (() =>
        {
            _transcript.Clear ();
            _history.Text = string.Empty;
            AppendLine ("История очищена.");
        });

    /// <inheritdoc />
    public void Close ()
    {
        if (_disposed || _isClosed)
        {
            return;
        }

        _isClosed = true;
        _app.RequestStop ();
    }

    /// <inheritdoc />
    public void WriteSystemMessage (string text)
    {
        if (string.IsNullOrWhiteSpace (text))
        {
            return;
        }

        RunOnUiThread (() => AppendLine (text));
    }

    protected override void Dispose (bool disposing)
    {
        if (disposing)
        {
            _disposed = true;

            CancellationTokenSource? cts = _sendCts;
            _sendCts = null;

            if (cts is not null)
            {
                try
                {
                    cts.Cancel ();
                }
                catch (ObjectDisposedException)
                {
                    // Источник уже освобождён завершившейся отправкой.
                }

                cts.Dispose ();
            }
        }

        base.Dispose (disposing);
    }

    private async Task SendAsync ()
    {
        if (_disposed || _isSending)
        {
            return;
        }

        string raw = _input.Text ?? string.Empty;
        string text = raw.Trim ();

        if (text.Length == 0)
        {
            return;
        }

        if (raw.Length > MaxInputLength)
        {
            WriteSystemMessage ($"Сообщение слишком длинное: максимум {MaxInputLength} символов.");
            return;
        }

        if (text.StartsWith ('/'))
        {
            await HandleCommandAsync (text);
            return;
        }

        await SendToBackendAsync (text);
    }

    private async Task HandleCommandAsync (string text)
    {
        if (_commands.TryParse (text, out IChatCommand? command, out string arguments)
            && command is not null)
        {
            _input.Text = string.Empty;
            HideSuggestions ();
            await RunCommandAsync (command, arguments).ConfigureAwait (false);
            return;
        }

        // Префикс с подсказками лишь подставляет имя команды; выполнение — следующим Enter.
        IChatCommand? selected = GetSelectedSuggestion ();

        if (selected is not null)
        {
            FillSuggestion (selected);
            return;
        }

        WriteSystemMessage ($"Неизвестная команда: {text}. Введите /help, чтобы увидеть список команд.");
        SetHint (NotFoundHint);
    }

    private async Task RunCommandAsync (IChatCommand command, string arguments)
    {
        _isSending = true;
        CancellationTokenSource cts = new ();
        _sendCts = cts;

        try
        {
            ChatCommandContext context = new (this, _commands.Commands, arguments);
            await command.ExecuteAsync (context, cts.Token).ConfigureAwait (false);
        }
        catch (OperationCanceledException)
        {
            WriteSystemMessage ("Запрос отменён.");
        }
        catch (Exception exception)
        {
            WriteSystemMessage ($"Ошибка команды {command.Name}: {exception.Message}");
        }
        finally
        {
            FinishSending (cts);
        }
    }

    private async Task SendToBackendAsync (string text)
    {
        _isSending = true;
        CancellationTokenSource cts = new ();
        _sendCts = cts;

        _input.Text = string.Empty;
        HideSuggestions ();
        SetHint (SendingHint);
        AddUserMessage (text);

        try
        {
            string reply = await _backend.SendAsync (text, cts.Token).ConfigureAwait (false);

            if (string.IsNullOrWhiteSpace (reply))
            {
                WriteSystemMessage ("Диалоговое ядро вернуло пустой ответ.");
            }
            else
            {
                AddAnyaMessage (reply);
            }
        }
        catch (OperationCanceledException)
        {
            WriteSystemMessage ("Запрос отменён.");
        }
        catch (Exception exception)
        {
            WriteSystemMessage ($"Ошибка: {exception.Message}");
        }
        finally
        {
            FinishSending (cts);
        }
    }

    private void FinishSending (CancellationTokenSource cts)
    {
        _isSending = false;

        if (ReferenceEquals (_sendCts, cts))
        {
            _sendCts = null;
        }

        cts.Dispose ();
        RunOnUiThread (() => SetHint (BaseHint));
    }

    private IChatCommand? GetSelectedSuggestion ()
    {
        if (!_commandList.Visible || _suggestions.Count == 0)
        {
            return null;
        }

        int selected = _commandList.SelectedItem ?? 0;

        if (selected < 0 || selected >= _suggestions.Count)
        {
            selected = 0;
        }

        return _suggestions[selected];
    }

    private void FillSuggestion (IChatCommand command)
    {
        _input.Text = command.Name;
        _input.CaretOffset = command.Name.Length;
    }

    private void OnInputContentChanged ()
    {
        if (_disposed || _isTruncatingInput)
        {
            return;
        }

        string text = _input.Text ?? string.Empty;

        // У Editor нет MaxLength, поэтому ограничиваем ввод сами.
        if (text.Length > MaxInputLength)
        {
            _isTruncatingInput = true;

            try
            {
                text = text[..MaxInputLength];
                _input.Text = text;
                _input.CaretOffset = text.Length;
            }
            finally
            {
                _isTruncatingInput = false;
            }
        }

        UpdateSuggestions (text);
    }

    private void UpdateSuggestions (string input)
    {
        if (_disposed || _isSending)
        {
            HideSuggestions ();
            return;
        }

        string text = input.TrimStart ();

        if (!text.StartsWith ('/') || text.IndexOf (' ') >= 0)
        {
            HideSuggestions ();
            return;
        }

        _suggestions.Clear ();
        _suggestions.AddRange (_commands.Suggest (text));

        if (_suggestions.Count == 0)
        {
            ShowNotFound (text);
            return;
        }

        _commandList.SetSource (new ObservableCollection<string> (_suggestions.Select (FormatSuggestion)));
        _commandList.Height = Math.Min (_suggestions.Count + 2, MaxSuggestionListHeight);
        _commandList.SelectedItem = 0;
        _commandList.EnsureSelectedItemVisible ();
        _commandList.Visible = true;
        SetHint (SuggestionHint);
    }

    private void ShowNotFound (string prefix)
    {
        _suggestions.Clear ();
        _commandList.SetSource (new ObservableCollection<string> { $"{NotFoundText}: {prefix}" });
        _commandList.Height = 3;
        _commandList.SelectedItem = null;
        _commandList.Visible = true;
        SetHint (NotFoundHint);
    }

    private void HideSuggestions ()
    {
        _suggestions.Clear ();
        _commandList.Visible = false;

        if (!_isSending)
        {
            SetHint (BaseHint);
        }
    }

    private void OnInputKeyDown (object? sender, Key key)
    {
        if (key.KeyCode == Key.Enter.KeyCode)
        {
            key.Handled = true;
            _ = SendAsync ();
            return;
        }

        if (key.IsCtrl && key.NoCtrl.KeyCode == Key.C.KeyCode)
        {
            if (_isSending && _sendCts is not null)
            {
                try
                {
                    _sendCts.Cancel ();
                }
                catch (ObjectDisposedException)
                {
                    // Запрос уже завершился.
                }

                key.Handled = true;
            }

            return;
        }

        if (key.IsCtrl && key.NoCtrl.KeyCode == Key.Home.KeyCode)
        {
            _history.MoveHome ();
            key.Handled = true;
            return;
        }

        if (key.IsCtrl && key.NoCtrl.KeyCode == Key.End.KeyCode)
        {
            _history.MoveEnd ();
            key.Handled = true;
            return;
        }

        if (key.KeyCode == Key.PageUp.KeyCode)
        {
            ScrollHistory (-HistoryScrollLines);
            key.Handled = true;
            return;
        }

        if (key.KeyCode == Key.PageDown.KeyCode)
        {
            ScrollHistory (HistoryScrollLines);
            key.Handled = true;
            return;
        }

        if (!_commandList.Visible || _suggestions.Count == 0)
        {
            return;
        }

        if (key.KeyCode == Key.CursorUp.KeyCode)
        {
            MoveSelection (-1);
            key.Handled = true;
        }
        else if (key.KeyCode == Key.CursorDown.KeyCode)
        {
            MoveSelection (1);
            key.Handled = true;
        }
        else if (key.KeyCode == Key.Esc.KeyCode)
        {
            HideSuggestions ();
            key.Handled = true;
        }
    }

    private void ScrollHistory (int lines)
    {
        int target = Math.Max (0, _history.Viewport.Y + lines);
        _history.ScrollTo (new System.Drawing.Point (0, target));
    }

    private void MoveSelection (int delta)
    {
        int count = _suggestions.Count;
        int current = _commandList.SelectedItem ?? 0;
        _commandList.SelectedItem = (current + delta + count) % count;
        _commandList.EnsureSelectedItemVisible ();
    }

    private void RunOnUiThread (Action action)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            _app.Invoke (() =>
            {
                if (!_disposed)
                {
                    action ();
                }
            });
        }
        catch (NotInitializedException)
        {
            // Приложение уже остановлено: обновлять интерфейс некуда.
        }
        catch (ObjectDisposedException)
        {
            // Приложение уже освобождено.
        }
    }

    private void SetHint (string text)
    {
        if (_disposed)
        {
            return;
        }

        _hint.Text = text;
    }

    private void AppendMessage (string author, string text)
    {
        if (string.IsNullOrWhiteSpace (text))
        {
            return;
        }

        AppendLine ($"{author}: {text}");
    }

    private void AppendLine (string text)
    {
        _transcript.Enqueue (text);

        while (_transcript.Count > MaxTranscriptLines)
        {
            _transcript.Dequeue ();
        }

        _history.Text = string.Join ('\n', _transcript);
        _history.MoveEnd ();
    }

    private static string FormatSuggestion (IChatCommand command)
        => $"{command.Name}  {command.Description}";

    private static Scheme CreateBlackScheme () => new ()
    {
        Normal = new Attribute (Color.Gray, Color.Black),
        HotNormal = new Attribute (Color.White, Color.Black),
        Focus = new Attribute (Color.White, Color.Black),
        HotFocus = new Attribute (Color.Black, Color.Gray),
        Active = new Attribute (Color.White, Color.DarkGray),
        HotActive = new Attribute (Color.Black, Color.Gray),
        Highlight = new Attribute (Color.Black, Color.Gray),
        Editable = new Attribute (Color.White, Color.Black),
        ReadOnly = new Attribute (Color.Gray, Color.Black),
        Disabled = new Attribute (Color.DarkGray, Color.Black)
    };
}
