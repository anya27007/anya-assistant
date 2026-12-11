// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;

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
/// Окно интерактивного чата: история сообщений, поле ввода, подсказки команд.
/// Оформление — в стиле OpenCode.
/// </summary>
// История рисуется собственными строками-метками: так у каждого типа сообщения
// свой цвет и фон. Поле ввода использует Editor из Terminal.Gui.Editor в
// однострочном режиме.
internal sealed class ChatWindow : Window, IChatCommandHost
{
    private const string BaseHint = "enter — отправить   / — команды";
    private const string SuggestionHint = "↑↓ — выбор   enter — подставить   esc — скрыть";
    private const string SendingHint = "ожидание ответа…   ctrl+c — отменить";
    private const string NotFoundHint = "команда не найдена. /help — список команд";
    private const string NotFoundText = "команда не найдена";
    private const string PlaceholderText = "введите сообщение…";
    private const int MaxInputLength = 4000;
    private const int MaxEntries = 2000;
    private const int MaxSuggestionListHeight = 8;
    private const int HistoryScrollLines = 10;

    // Блок ввода: отступ, строка ввода, пустая строка, строка модели, отступ.
    private const int InputBoxHeight = 5;
    private const int InputBoxPercent = 60;

    // Внешние отступы окна и зазоры между элементами.
    private const int SideMargin = 2;
    private const int TopMargin = 1;
    private const int HintGap = 1;
    private const int GapAboveInput = 1;

    // Под блоком ввода в режиме чата: зазор до подсказки (HintGap), подсказка (1), нижний отступ (1).
    private const int ChatBottomReserve = InputBoxHeight + HintGap + 2;

    // Логотип: 3 строки терминала = 6 пиксельных строк, буква 5 пикселей в ширину.
    private const int LogoGlyphWidth = 5;
    private const int LogoHalfWidth = (LogoGlyphWidth * 2) + 1;
    private const int LogoHeight = 3;

    private const string SubtitleCommand1 = "/help";
    private const string SubtitleText1 = " список команд   ";
    private const string SubtitleCommand2 = "/close";
    private const string SubtitleText2 = " выход";

    // Палитра OpenCode.
    private static readonly Color Background = new (0x0A, 0x0A, 0x0A);
    private static readonly Color Panel = new (0x1C, 0x1C, 0x1C);
    private static readonly Color TextColor = new (0xEE, 0xEE, 0xEE);
    private static readonly Color MessageColor = new (0xFF, 0xFF, 0xFF);
    private static readonly Color Muted = new (0x80, 0x80, 0x80);
    private static readonly Color Accent = new (0xF4, 0x72, 0xB6);
    private static readonly Color OnAccent = new (0x0A, 0x0A, 0x0A);

    // Схемы строк истории.
    private static readonly Scheme PlainRowScheme = Make (new Attribute (MessageColor, Background));
    private static readonly Scheme PanelRowScheme = Make (new Attribute (MessageColor, Panel));
    private static readonly Scheme BarRowScheme = Make (new Attribute (Accent, Accent));

    // Список команд: выбранная строка — тёмно-розовая.
    private static readonly Color Selection = new (0x3A, 0x1F, 0x30);
    private static readonly Scheme NameRowScheme = Make (new Attribute (TextColor, Panel, TextStyle.Bold));
    private static readonly Scheme NameSelectedScheme = Make (new Attribute (TextColor, Selection, TextStyle.Bold));
    private static readonly Scheme DescRowScheme = Make (new Attribute (Muted, Panel));
    private static readonly Scheme DescSelectedScheme = Make (new Attribute (TextColor, Selection));

    // Пиксельные строчные буквы. «#» — закрашенный пиксель.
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

    private static readonly string LogoLeftText = BuildLogo (GlyphA, GlyphN);
    private static readonly string LogoRightText = BuildLogo (GlyphY, GlyphA);

    private readonly IApplication _app;
    private readonly ChatCommandRegistry _commands;
    private readonly IChatBackend _backend;
    private readonly List<ChatEntry> _entries = [];
    private readonly List<HistoryRow> _rows = [];
    private readonly List<HistorySlot> _slots = [];
    private readonly List<IChatCommand> _suggestions = [];

    private readonly View _logo;
    private readonly View _subtitle;
    private readonly View _inputBox;
    private readonly View _accent;
    private readonly Label _placeholder;
    private readonly Label _modelKind;
    private readonly Label _modelDot;
    private readonly Label _modelName;
    private readonly View _history;
    private readonly Label _hint;
    private readonly Editor _input;
    private readonly View _commandList;
    private readonly List<SuggestionSlot> _suggestionSlots = [];

    private CancellationTokenSource? _sendCts;
    private bool _isSending;
    private bool _isTruncatingInput;
    private bool _isClosed;
    private bool _isWelcome = true;
    private bool _disposed;

    // Состояние отрисовки истории.
    private bool _rowsStale = true;
    private bool _historyDirty = true;
    private int _rowsWidth;
    private int _renderedWidth;
    private int _renderedHeight;
    private int _scrollOffset;

    // Состояние списка команд.
    private int _selectedSuggestion;
    private int _suggestionTop;

    private enum EntryKind
    {
        User,
        Anya,
        System
    }

    private enum RowKind
    {
        Gap,
        Plain,
        Panel
    }

    private readonly record struct ChatEntry (EntryKind Kind, string Text);

    private readonly record struct HistoryRow (RowKind Kind, string Text);

    private sealed class HistorySlot
    {
        public HistorySlot (Label bar, Label text)
        {
            Bar = bar;
            Text = text;
        }

        public Label Bar { get; }

        public Label Text { get; }

        public RowKind? Kind { get; set; }

        public string? Content { get; set; }
    }

    private sealed class SuggestionSlot
    {
        public SuggestionSlot (Label marker, Label name, Label description)
        {
            Marker = marker;
            Name = name;
            Description = description;
        }

        public Label Marker { get; }

        public Label Name { get; }

        public Label Description { get; }

        public void Show (string name, string description, int nameWidth, bool selected)
        {
            Marker.Visible = true;
            Name.Visible = true;
            Description.Visible = true;

            Name.Width = nameWidth;
            Name.Text = $" {name}";
            Description.X = 1 + nameWidth;
            Description.Text = description;

            Marker.SetScheme (selected ? BarRowScheme : PanelRowScheme);
            Name.SetScheme (selected ? NameSelectedScheme : NameRowScheme);
            Description.SetScheme (selected ? DescSelectedScheme : DescRowScheme);
        }

        public void ShowMessage (string message)
        {
            Marker.Visible = true;
            Name.Visible = true;
            Description.Visible = false;

            Marker.SetScheme (PanelRowScheme);
            Name.Width = Dim.Fill ();
            Name.Text = $" {message}";
            Name.SetScheme (DescRowScheme);
        }

        public void Hide ()
        {
            Marker.Visible = false;
            Name.Visible = false;
            Description.Visible = false;
        }
    }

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

        Title = "Anya assistant";
        BorderStyle = LineStyle.None;
        SetScheme (Make (new Attribute (TextColor, Background)));

        // левая половина серая, правая белая.
        _logo = new View
        {
            Width = (LogoHalfWidth * 2) + 1,
            Height = LogoHeight
        };

        Label logoLeft = new ()
        {
            X = 0,
            Y = 0,
            Width = LogoHalfWidth,
            Height = LogoHeight,
            Text = LogoLeftText
        };
        logoLeft.SetScheme (Make (new Attribute (Muted, Background)));

        Label logoRight = new ()
        {
            X = LogoHalfWidth + 1,
            Y = 0,
            Width = LogoHalfWidth,
            Height = LogoHeight,
            Text = LogoRightText
        };
        logoRight.SetScheme (Make (new Attribute (TextColor, Background)));

        _logo.Add (logoLeft, logoRight);

        // команды розовые и жирные, пояснения серые.
        int subtitleWidth = SubtitleCommand1.Length + SubtitleText1.Length
            + SubtitleCommand2.Length + SubtitleText2.Length;

        _subtitle = new View
        {
            Width = subtitleWidth,
            Height = 1
        };

        Label subtitleCommand1 = CreateInlineLabel (SubtitleCommand1, null, Accent, Background, bold: true);
        Label subtitleText1 = CreateInlineLabel (SubtitleText1, subtitleCommand1, Muted, Background);
        Label subtitleCommand2 = CreateInlineLabel (SubtitleCommand2, subtitleText1, Accent, Background, bold: true);
        Label subtitleText2 = CreateInlineLabel (SubtitleText2, subtitleCommand2, Muted, Background);

        _subtitle.Add (subtitleCommand1, subtitleText1, subtitleCommand2, subtitleText2);

        // серая панель, розовая полоса слева.
        _inputBox = new View
        {
            X = Pos.Center (),
            Y = Pos.Percent (50),
            Width = Dim.Percent (InputBoxPercent),
            Height = InputBoxHeight,
            CanFocus = true
        };
        _inputBox.SetScheme (CreateInputScheme ());

        // Логотип и подпись выравниваются по левому краю поля ввода.
        _logo.X = Pos.Left (_inputBox);
        _subtitle.X = Pos.Left (_inputBox);
        _logo.Y = Pos.Top (_inputBox) - 8;
        _subtitle.Y = Pos.Top (_inputBox) - 3;

        _accent = new View
        {
            X = 0,
            Y = 0,
            Width = 1,
            Height = Dim.Fill ()
        };
        _accent.SetScheme (BarRowScheme);

        _input = new Editor
        {
            X = 2,
            Y = 1,
            Width = Dim.Fill (2),
            Height = 1,
            Multiline = false,
            WordWrap = false
        };
        _input.SetScheme (CreateInputScheme ());
        _input.ContentChanged += (_, _) => OnInputContentChanged ();
        _input.KeyDown += OnInputKeyDown;

        // Серая подсказка в пустом поле, чтобы поле ввода было видно.
        _placeholder = new Label
        {
            X = 2,
            Y = 1,
            Width = PlaceholderText.Length,
            Height = 1,
            Text = PlaceholderText
        };
        _placeholder.SetScheme (Make (new Attribute (Muted, Panel)));

        _modelKind = new Label
        {
            X = 2,
            Y = 3,
            Width = Dim.Auto (),
            Height = 1,
            Text = "commandonly"
        };
        _modelKind.SetScheme (Make (new Attribute (Accent, Panel, TextStyle.Bold)));

        _modelDot = new Label
        {
            X = Pos.Right (_modelKind) + 1,
            Y = 3,
            Width = 1,
            Height = 1,
            Text = "·"
        };
        _modelDot.SetScheme (Make (new Attribute (Muted, Panel)));

        _modelName = new Label
        {
            X = Pos.Right (_modelDot) + 1,
            Y = 3,
            Width = Dim.Auto (),
            Height = 1,
            Text = "ядро не подключено"
        };
        _modelName.SetScheme (Make (new Attribute (TextColor, Panel, TextStyle.Bold)));

        _inputBox.Add (_accent, _input, _placeholder, _modelKind, _modelDot, _modelName);

        // История: контейнер строк с внешними отступами от краёв окна.
        _history = new View
        {
            X = SideMargin,
            Y = TopMargin,
            Width = Dim.Fill (SideMargin * 2),
            Height = Dim.Fill (ChatBottomReserve + TopMargin + GapAboveInput),
            CanFocus = false
        };
        _history.SetScheme (PlainRowScheme);

        // Подсказка стоит через строку под блоком ввода, справа по краю блока.
        _hint = new Label
        {
            X = Pos.Left (_inputBox),
            Y = Pos.Bottom (_inputBox) + HintGap,
            Width = Dim.Width (_inputBox),
            Height = 1,
            Text = BaseHint,
            TextAlignment = Alignment.End
        };
        _hint.SetScheme (Make (new Attribute (Muted, Background)));

        _commandList = new View
        {
            X = Pos.Center (),
            Y = Pos.AnchorEnd (12),
            Width = Dim.Percent (InputBoxPercent),
            Height = 1,
            CanFocus = false,
            Visible = false
        };
        _commandList.SetScheme (PanelRowScheme);

        Add (_history, _logo, _subtitle, _inputBox, _hint, _commandList);

        ApplyLayout (welcome: true);
        SetHint (BaseHint);

        // Размер окна известен только после раскладки: перерисовываем историю тогда.
        SubViewsLaidOut += (_, _) => RenderHistory ();

        // Фокус ставим после инициализации, иначе курсор может не появиться.
        Initialized += (_, _) => _input.SetFocus ();
        _input.SetFocus ();
    }

    /// <summary>
    /// Добавляет в историю сообщение пользователя. Вызывать из потока интерфейса.
    /// </summary>
    /// <param name="text">Текст сообщения.</param>
    public void AddUserMessage (string text)
    {
        if (_disposed || string.IsNullOrWhiteSpace (text))
        {
            return;
        }

        AppendEntry (EntryKind.User, text);
    }

    /// <summary>
    /// Добавляет в историю сообщение Anya. Метод можно вызывать из фонового потока.
    /// </summary>
    /// <param name="text">Текст ответа.</param>
    public void AddAnyaMessage (string text)
    {
        if (string.IsNullOrWhiteSpace (text))
        {
            return;
        }

        RunOnUiThread (() => AppendEntry (EntryKind.Anya, text));
    }

    /// <inheritdoc />
    public void ClearHistory ()
        => RunOnUiThread (() =>
        {
            _entries.Clear ();
            _input.Text = string.Empty;
            HideSuggestions ();
            _placeholder.Visible = true;
            _rowsStale = true;
            _historyDirty = true;
            _scrollOffset = 0;

            // Пустая история возвращает стартовый экран с логотипом.
            ApplyLayout (welcome: true);
            RenderHistory ();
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

        RunOnUiThread (() => AppendEntry (EntryKind.System, text));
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

        IReadOnlyList<IChatCommand> commands = _commands.ExtractCommands (text);

        if (commands.Count > 0)
        {
            await RunCommandsAsync (commands).ConfigureAwait (false);
            return;
        }

        // Подсказка лишь дописывает команду (в том числе внутри текста);
        // выполнение произойдёт следующим Enter.
        IChatCommand? selected = GetSelectedSuggestion ();

        if (selected is not null)
        {
            FillSuggestion (selected);
            return;
        }

        if (text.StartsWith ('/'))
        {
            HandleUnknownCommand (text);
            return;
        }

        await SendToBackendAsync (text);
    }

    /// <summary>
    /// Выполняет команды, найденные внутри сообщения, по очереди.
    /// Остальной текст сообщения отбрасывается.
    /// </summary>
    private async Task RunCommandsAsync (IReadOnlyList<IChatCommand> commands)
    {
        _input.Text = string.Empty;
        HideSuggestions ();

        foreach (IChatCommand command in commands)
        {
            await RunCommandAsync (command, string.Empty).ConfigureAwait (false);

            if (_disposed || _isClosed)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Слэш-ввод, в котором нет известной команды, сообщает об ошибке.
    /// </summary>
    private void HandleUnknownCommand (string text)
    {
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

        int selected = _selectedSuggestion;

        if (selected < 0 || selected >= _suggestions.Count)
        {
            selected = 0;
        }

        return _suggestions[selected];
    }

    private void FillSuggestion (IChatCommand command)
    {
        string text = _input.Text ?? string.Empty;

        if (TryGetCommandToken (text, out _, out int start, out int length))
        {
            // Заменяем только набираемое слово, текст вокруг него сохраняется.
            _input.Text = string.Concat (text.AsSpan (0, start), command.Name, text.AsSpan (start + length));
            _input.CaretOffset = start + command.Name.Length;
            return;
        }

        _input.Text = command.Name;
        _input.CaretOffset = command.Name.Length;
    }

    /// <summary>
    /// Находит слово под курсором, если оно является набираемой слэш-командой.
    /// </summary>
    private bool TryGetCommandToken (string text, out string token)
        => TryGetCommandToken (text, out token, out _, out _);

    private bool TryGetCommandToken (string text, out string token, out int start, out int length)
    {
        token = string.Empty;
        start = 0;
        length = 0;

        int caret = Math.Clamp (_input.CaretOffset, 0, text.Length);

        while (caret > 0 && !char.IsWhiteSpace (text[caret - 1]))
        {
            caret--;
        }

        start = caret;

        int end = start;

        while (end < text.Length && !char.IsWhiteSpace (text[end]))
        {
            end++;
        }

        length = end - start;
        token = text[start..end];

        return token.StartsWith ('/');
    }

    private void OnInputContentChanged ()
    {
        if (_disposed)
        {
            return;
        }

        _placeholder.Visible = string.IsNullOrEmpty (_input.Text);

        if (_isTruncatingInput)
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

        // Подсказки появляются для слова под курсором, даже если перед ним есть текст.
        if (!TryGetCommandToken (input, out string token))
        {
            HideSuggestions ();
            return;
        }

        _suggestions.Clear ();
        _suggestions.AddRange (_commands.Suggest (token));

        if (_suggestions.Count == 0)
        {
            ShowNotFound (token);
            return;
        }

        _selectedSuggestion = 0;
        _suggestionTop = 0;
        ShowSuggestionRows ();
        SetHint (SuggestionHint);
    }

    private void ShowNotFound (string prefix)
    {
        _suggestions.Clear ();
        _selectedSuggestion = 0;
        _suggestionTop = 0;

        EnsureSuggestionSlots (1);

        for (int index = 0; index < _suggestionSlots.Count; index++)
        {
            if (index == 0)
            {
                _suggestionSlots[index].ShowMessage ($"{NotFoundText}: {prefix}");
            }
            else
            {
                _suggestionSlots[index].Hide ();
            }
        }

        _commandList.Height = 1;
        _commandList.Y = Pos.Top (_inputBox) - 2;
        _commandList.Visible = true;
        UpdateWelcomeVisibility ();
        SetHint (NotFoundHint);
    }

    /// <summary>
    /// Рисует список команд над блоком ввода: имя, описание, выбранная строка выделена.
    /// </summary>
    private void ShowSuggestionRows ()
    {
        int visibleCount = Math.Min (_suggestions.Count, MaxSuggestionListHeight);
        int nameWidth = Math.Min (24, _suggestions.Max (command => command.Name.Length)) + 2;

        EnsureSuggestionSlots (visibleCount);

        if (_selectedSuggestion < _suggestionTop)
        {
            _suggestionTop = _selectedSuggestion;
        }
        else if (_selectedSuggestion >= _suggestionTop + visibleCount)
        {
            _suggestionTop = _selectedSuggestion - visibleCount + 1;
        }

        for (int index = 0; index < _suggestionSlots.Count; index++)
        {
            SuggestionSlot slot = _suggestionSlots[index];

            if (index >= visibleCount)
            {
                slot.Hide ();
                continue;
            }

            int suggestionIndex = _suggestionTop + index;
            IChatCommand command = _suggestions[suggestionIndex];

            slot.Show (command.Name, command.Description, nameWidth, suggestionIndex == _selectedSuggestion);
        }

        _commandList.Height = visibleCount;
        _commandList.Y = Pos.Top (_inputBox) - visibleCount - 1;
        _commandList.Visible = true;
        UpdateWelcomeVisibility ();
    }

    private void EnsureSuggestionSlots (int count)
    {
        while (_suggestionSlots.Count < count)
        {
            int y = _suggestionSlots.Count;

            Label marker = new ()
            {
                X = 0,
                Y = y,
                Width = 1,
                Height = 1,
                Text = " "
            };
            marker.SetScheme (PanelRowScheme);

            Label name = new ()
            {
                X = 1,
                Y = y,
                Width = 10,
                Height = 1,
                HotKeySpecifier = new Rune (0xFFFF)
            };
            name.SetScheme (NameRowScheme);

            Label description = new ()
            {
                X = 11,
                Y = y,
                Width = Dim.Fill (),
                Height = 1,
                HotKeySpecifier = new Rune (0xFFFF)
            };
            description.SetScheme (DescRowScheme);

            _commandList.Add (marker, name, description);
            _suggestionSlots.Add (new SuggestionSlot (marker, name, description));
        }
    }

    /// <summary>
    /// Логотип и подзаголовок видны только на стартовом экране и не мешают списку команд.
    /// </summary>
    private void UpdateWelcomeVisibility ()
    {
        bool show = _isWelcome && !_commandList.Visible;

        _logo.Visible = show;
        _subtitle.Visible = show;
    }

    private void HideSuggestions ()
    {
        _suggestions.Clear ();
        _commandList.Visible = false;
        UpdateWelcomeVisibility ();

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
            _scrollOffset = int.MaxValue;
            _historyDirty = true;
            RenderHistory ();
            key.Handled = true;
            return;
        }

        if (key.IsCtrl && key.NoCtrl.KeyCode == Key.End.KeyCode)
        {
            _scrollOffset = 0;
            _historyDirty = true;
            RenderHistory ();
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

    /// <summary>
    /// Прокручивает историю. Отрицательное значение — вверх, положительное — вниз.
    /// </summary>
    private void ScrollHistory (int lines)
    {
        long target = (long) _scrollOffset - lines;
        _scrollOffset = (int) Math.Clamp (target, 0, int.MaxValue);
        _historyDirty = true;
        RenderHistory ();
    }

    private void MoveSelection (int delta)
    {
        int count = _suggestions.Count;
        _selectedSuggestion = (_selectedSuggestion + delta + count) % count;
        ShowSuggestionRows ();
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

        _hint.Text = $"{text} ";
    }

    /// <summary>
    /// Переключает приветственный вид (логотип по центру) и режим чата
    /// (история сверху, блок ввода во всю ширину внизу).
    /// </summary>
    private void ApplyLayout (bool welcome)
    {
        _isWelcome = welcome;
        _history.Visible = !welcome;
        UpdateWelcomeVisibility ();

        _inputBox.Y = welcome ? Pos.Percent (50) : Pos.AnchorEnd (ChatBottomReserve);
        _inputBox.X = welcome ? Pos.Center () : SideMargin;
        _inputBox.Width = welcome ? Dim.Percent (InputBoxPercent) : Dim.Fill (SideMargin * 2);

        _commandList.X = welcome ? Pos.Center () : SideMargin;
        _commandList.Width = welcome ? Dim.Percent (InputBoxPercent) : Dim.Fill (SideMargin * 2);
    }

    private void AppendEntry (EntryKind kind, string text, bool reveal = true)
    {
        if (reveal && _isWelcome)
        {
            ApplyLayout (welcome: false);
        }

        _entries.Add (new ChatEntry (kind, text));

        while (_entries.Count > MaxEntries)
        {
            _entries.RemoveAt (0);
        }

        _rowsStale = true;
        _historyDirty = true;
        _scrollOffset = 0;

        RenderHistory ();
    }

    /// <summary>
    /// Раскладывает сообщения по строкам и записывает видимые строки в метки.
    /// </summary>
    private void RenderHistory ()
    {
        if (_disposed)
        {
            return;
        }

        int width = Viewport.Width;
        int height = Viewport.Height;

        if (width < 8 || height < 1)
        {
            return;
        }

        bool resized = width != _renderedWidth || height != _renderedHeight;

        if (!_historyDirty && !resized && !_rowsStale)
        {
            return;
        }

        if (_rowsStale || width != _rowsWidth)
        {
            BuildRows (width);
            _rowsWidth = width;
            _rowsStale = false;
        }

        EnsureSlots (height);

        int maxOffset = Math.Max (0, _rows.Count - height);
        _scrollOffset = Math.Clamp (_scrollOffset, 0, maxOffset);

        int start = _rows.Count > height ? _rows.Count - height - _scrollOffset : 0;

        for (int index = 0; index < _slots.Count; index++)
        {
            HistorySlot slot = _slots[index];

            if (index >= height)
            {
                slot.Bar.Visible = false;
                slot.Text.Visible = false;
                continue;
            }

            int rowIndex = start + index;
            HistoryRow? row = rowIndex < _rows.Count ? _rows[rowIndex] : null;

            ApplyRow (slot, row);
        }

        _renderedWidth = width;
        _renderedHeight = height;
        _historyDirty = false;
    }

    private static void ApplyRow (HistorySlot slot, HistoryRow? row)
    {
        RowKind kind = row?.Kind ?? RowKind.Gap;
        string content = row is null || kind == RowKind.Gap ? string.Empty : $" {row.Value.Text}";

        slot.Text.Visible = true;

        if (slot.Kind != kind)
        {
            slot.Text.SetScheme (kind switch
            {
                RowKind.Panel => PanelRowScheme,
                _ => PlainRowScheme
            });

            slot.Bar.Visible = kind == RowKind.Panel;
            slot.Kind = kind;
        }

        if (!string.Equals (slot.Content, content, StringComparison.Ordinal))
        {
            slot.Text.Text = content;
            slot.Content = content;
        }
    }

    private void EnsureSlots (int count)
    {
        while (_slots.Count < count)
        {
            int y = _slots.Count;

            Label bar = new ()
            {
                X = 1,
                Y = y,
                Width = 1,
                Height = 1,
                Text = " ",
                Visible = false
            };
            bar.SetScheme (BarRowScheme);

            Label text = new ()
            {
                X = 2,
                Y = y,
                Width = Dim.Fill (1),
                Height = 1,

                // Символ «_» в тексте сообщения не должен становиться горячей клавишей.
                HotKeySpecifier = new Rune (0xFFFF)
            };
            text.SetScheme (PlainRowScheme);

            _history.Add (bar, text);
            _slots.Add (new HistorySlot (bar, text));
        }
    }

    /// <summary>
    /// Строит список строк истории по ширине окна.
    /// Пользователь — панель с розовой полосой, Anya и система — белый текст.
    /// </summary>
    private void BuildRows (int width)
    {
        int textWidth = Math.Max (8, width - 4);

        _rows.Clear ();

        for (int index = 0; index < _entries.Count; index++)
        {
            ChatEntry entry = _entries[index];

            bool needGap = index > 0;

            if (needGap)
            {
                _rows.Add (new HistoryRow (RowKind.Gap, string.Empty));
            }

            List<string> lines = WrapText (entry.Text, textWidth);

            switch (entry.Kind)
            {
                case EntryKind.User:
                    _rows.Add (new HistoryRow (RowKind.Panel, string.Empty));

                    foreach (string line in lines)
                    {
                        _rows.Add (new HistoryRow (RowKind.Panel, line));
                    }

                    _rows.Add (new HistoryRow (RowKind.Panel, string.Empty));
                    break;

                case EntryKind.Anya:
                    foreach (string line in lines)
                    {
                        _rows.Add (new HistoryRow (RowKind.Plain, line));
                    }

                    break;

                default:
                    foreach (string line in lines)
                    {
                        _rows.Add (new HistoryRow (RowKind.Plain, line));
                    }

                    break;
            }
        }
    }

    private static List<string> WrapText (string text, int width)
    {
        List<string> lines = [];

        string normalized = text
            .Replace ("\r\n", "\n", StringComparison.Ordinal)
            .Replace ('\r', '\n')
            .Replace ("\t", "    ", StringComparison.Ordinal);

        foreach (string paragraph in normalized.Split ('\n'))
        {
            WrapParagraph (paragraph.TrimEnd (), width, lines);
        }

        return lines;
    }

    private static void WrapParagraph (string paragraph, int width, List<string> lines)
    {
        if (paragraph.Length <= width)
        {
            lines.Add (paragraph);
            return;
        }

        // Отступ в начале строки сохраняется на всех продолжениях.
        int indent = 0;

        while (indent < paragraph.Length && paragraph[indent] == ' ')
        {
            indent++;
        }

        indent = Math.Min (indent, width / 2);
        string prefix = new (' ', indent);
        string remaining = paragraph;

        while (remaining.Length > width)
        {
            int split = remaining.LastIndexOf (' ', width);

            if (split > indent)
            {
                lines.Add (remaining[..split].TrimEnd ());
                remaining = prefix + remaining[split..].TrimStart ();
            }
            else
            {
                lines.Add (remaining[..width]);
                remaining = prefix + remaining[width..];
            }
        }

        lines.Add (remaining);
    }

    /// <summary>
    /// Рисует пиксельные буквы полублоками: две пиксельные строки на одну строку терминала.
    /// </summary>
    private static string BuildLogo (string[] first, string[] second)
    {
        string[][] glyphs = [first, second];
        int pixelRows = first.Length;
        int width = (LogoGlyphWidth * glyphs.Length) + (glyphs.Length - 1);

        string[] pixels = new string[pixelRows + (pixelRows % 2)];

        for (int row = 0; row < pixels.Length; row++)
        {
            pixels[row] = row < pixelRows
                ? string.Join ('.', glyphs.Select (glyph => glyph[row]))
                : new string ('.', width);
        }

        List<string> lines = [];

        for (int row = 0; row < pixels.Length; row += 2)
        {
            char[] line = new char[width];

            for (int column = 0; column < width; column++)
            {
                bool top = pixels[row][column] == '#';
                bool bottom = pixels[row + 1][column] == '#';

                line[column] = (top, bottom) switch
                {
                    (true, true) => '█',
                    (true, false) => '▀',
                    (false, true) => '▄',
                    _ => ' '
                };
            }

            lines.Add (new string (line));
        }

        return string.Join ('\n', lines);
    }

    /// <summary>
    /// Создаёт метку для строки из нескольких цветных фрагментов.
    /// </summary>
    private static Label CreateInlineLabel (string text, Label? previous, Color foreground, Color background, bool bold = false)
    {
        Label label = new ()
        {
            X = previous is null ? 0 : Pos.Right (previous),
            Y = 0,
            Width = text.Length,
            Height = 1,
            Text = text
        };
        label.SetScheme (Make (new Attribute (foreground, background, bold ? TextStyle.Bold : TextStyle.None)));

        return label;
    }

    /// <summary>
    /// Собирает схему, где все роли используют один атрибут.
    /// </summary>
    /// <param name="normal">Основной атрибут.</param>
    /// <param name="selected">Атрибут выделения. Если не задан, равен основному.</param>
    /// <param name="selectOnActive">Использовать выделение для ролей фокуса и активного элемента.</param>
    private static Scheme Make (Attribute normal, Attribute? selected = null, bool selectOnActive = false)
    {
        Attribute highlight = selected ?? normal;
        Attribute active = selectOnActive ? highlight : normal;

        return new Scheme
        {
            Normal = normal,
            HotNormal = normal,
            Focus = active,
            HotFocus = active,
            Active = active,
            HotActive = active,
            Highlight = highlight,
            Editable = normal,
            ReadOnly = normal,
            Disabled = new Attribute (Muted, normal.Background)
        };
    }

    private static Scheme CreateInputScheme ()
        => Make (
            new Attribute (TextColor, Panel),
            new Attribute (OnAccent, Accent));
}
