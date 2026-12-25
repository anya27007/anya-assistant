using System.Runtime.InteropServices;
using System.Text.Json;
using AnyaAssistant.UiBridge;
using Photino.NET;

namespace AnyaAssistant.Desktop;

/// <summary>
/// Значок в системном трее и удержание окна Photino в фоне при закрытии.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const uint TrayIconId = 1;
    private const uint CallbackMessage = 0x8000 + 1;
    private const uint CommandOpen = 1;
    private const uint CommandExit = 2;

    private const uint NifMessage = 0x0001;
    private const uint NifIcon = 0x0002;
    private const uint NifTip = 0x0004;
    private const uint NimAdd = 0x0000;
    private const uint NimDelete = 0x0002;

    private const uint WmClose = 0x0010;
    private const uint WmHotkey = 0x0312;
    private const uint WmNull = 0x0000;
    private const uint WmEndSession = 0x0016;
    private const uint WmNcDestroy = 0x0082;
    private const uint WmContextMenu = 0x007B;
    private const uint WmLeftButtonUp = 0x0202;
    private const uint WmLeftButtonDoubleClick = 0x0203;
    private const uint WmRightButtonUp = 0x0205;

    private const uint MfString = 0x0000;
    private const uint MfSeparator = 0x0800;
    private const uint TpmRightButton = 0x0002;
    private const uint TpmBottomAlign = 0x0020;
    private const uint TpmReturnCmd = 0x0100;

    private const int SwHide = 0;
    private const int SwShow = 5;
    private const int SwShowNoActivate = 8;
    private const int SwRestore = 9;
    private const uint DwmwaCloak = 13;
    private const int IdiApplication = 32512;

    private static readonly UIntPtr SubclassId = new(1);
    private static readonly uint TaskbarCreatedMessage = RegisterWindowMessageW("TaskbarCreated");

    private readonly PhotinoWindow _window;
    private readonly SubclassProc _subclassProc;
    private readonly string _directory;
    private DesktopState _state;
    private GlobalHotkeys? _hotkeys;
    private bool _inTray;
    private bool _webReady;
    private bool _hideWhenReady;
    private IntPtr _windowHandle;
    private IntPtr _icon;
    private bool _ownsIcon;
    private bool _exiting;
    private bool _disposed;

    public TrayIcon(PhotinoWindow window, string directory)
    {
        _window = window;
        _subclassProc = WindowProc;
        _directory = directory;
        _state = DesktopPreferences.Load(directory);
    }

    public void Attach()
    {
        if (_windowHandle != IntPtr.Zero || _disposed) return;

        _windowHandle = _window.WindowHandle;
        if (!SetWindowSubclass(_windowHandle, _subclassProc, SubclassId, IntPtr.Zero))
        {
            _state = _state with { Warning = "Не удалось подключить трей и глобальные клавиши." };
            return;
        }
        _icon = LoadTrayIcon(out _ownsIcon);
        AddIcon();
        _hotkeys = new GlobalHotkeys(_windowHandle);
        var warnings = new List<string>();
        if (_state.Warning != null) warnings.Add(_state.Warning);
        if (!_inTray) warnings.Add("Значок в трее недоступен. Окно останется на экране.");
        foreach (var (_, binding) in _state.Settings.GlobalShortcuts)
            if (!_hotkeys.TryRegister(binding)) warnings.Add(Conflict(binding));
        if (warnings.Count != 0)
            _state = _state with { Warning = string.Join(" ", warnings) };
        else if (_state.Settings.StartHidden)
            HideToTray();
        if (!IsWindowVisible(_windowHandle))
            _ = ShowWindow(_windowHandle, SwShowNoActivate);
    }

    public DesktopState HandleRequest(DesktopRequest request)
    {
        DesktopState? response = null;
        Exception? error = null;
        _window.Invoke(() =>
        {
            // Исключения нельзя передавать через обратный вызов Photino.
            try
            {
                if (request.Settings != null) SaveSettings(request.Settings);
                if (request.Hide && !HideToTray()) throw new InvalidOperationException("Трей недоступен.");
                response = _state;
            }
            catch (Exception ex) { error = ex; }
        });
        return response ?? throw new InvalidOperationException(error?.Message ?? "Окно уже закрыто.", error);
    }

    private static string Conflict(string binding) =>
        $"Не удалось назначить {binding}. Возможно, сочетание занято другой программой.";

    public void WebReady()
    {
        _webReady = true;
        if (!_hideWhenReady) return;
        _ = ShowWindow(_windowHandle, SwHide);
        RestoreRendering();
    }

    private void RestoreRendering()
    {
        if (!_hideWhenReady) return;
        _hideWhenReady = false;
        int cloak = 0;
        _ = DwmSetWindowAttribute(_windowHandle, DwmwaCloak, ref cloak, sizeof(int));
    }

    private void SaveSettings(DesktopPreferences settings)
    {
        if (_hotkeys == null || _exiting) throw new InvalidOperationException("Окно недоступно.");
        if (!_inTray && (settings.StartHidden || settings.CloseToTray))
            throw new InvalidOperationException("Фоновый режим недоступен без значка в трее.");

        // Сначала резервируем новые сочетания. Старые остаются активны до успешной записи.
        try
        {
            foreach (var (_, binding) in settings.GlobalShortcuts)
                if (!_hotkeys.TryRegister(binding)) throw new InvalidOperationException(Conflict(binding));
            settings.Save(_directory);
            _state = new(settings);
        }
        finally
        {
            _hotkeys.Keep(_state.Settings);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _exiting = true;
        _hotkeys?.Dispose();
        RemoveIcon();
        if (_windowHandle != IntPtr.Zero)
        {
            _ = RemoveWindowSubclass(_windowHandle, _subclassProc, SubclassId);
            _windowHandle = IntPtr.Zero;
        }
        if (_ownsIcon && _icon != IntPtr.Zero)
        {
            _ = DestroyIcon(_icon);
        }
        _icon = IntPtr.Zero;
        _ownsIcon = false;
    }

    private IntPtr WindowProc(
        IntPtr hWnd,
        uint message,
        IntPtr wParam,
        IntPtr lParam,
        UIntPtr uIdSubclass,
        IntPtr dwRefData)
    {
        if (message == CallbackMessage)
        {
            HandleTrayMessage(lParam);
            return IntPtr.Zero;
        }
        if (message == WmHotkey && _hotkeys?.GetAction(wParam.ToInt32(), _state.Settings) is { } action)
        {
            if (GetForegroundWindow() == hWnd && !IsIconic(hWnd))
            {
                // В редакторе WebUI это же нажатие может задавать новое сочетание.
                SendAction(action);
            }
            else
            {
                ShowFromTray();
                if (action == "activateVoice") SendAction(action);
            }
            return IntPtr.Zero;
        }
        if (message == WmClose && !_exiting && _state.Settings.CloseToTray && HideToTray())
            return IntPtr.Zero;
        if (message == WmEndSession && wParam != IntPtr.Zero)
        {
            _exiting = true;
        }
        else if (message == WmNcDestroy)
        {
            _exiting = true;
            _hotkeys?.Dispose();
            RemoveIcon();
            _ = RemoveWindowSubclass(hWnd, _subclassProc, SubclassId);
            _windowHandle = IntPtr.Zero;
        }
        else if (message == TaskbarCreatedMessage)
        {
            AddIcon();
            if (!_inTray) ShowFromTray();
            return IntPtr.Zero;
        }
        return DefSubclassProc(hWnd, message, wParam, lParam);
    }

    private void HandleTrayMessage(IntPtr lParam)
    {
        var mouseMessage = (uint)(lParam.ToInt64() & 0xFFFF);
        switch (mouseMessage)
        {
            case WmLeftButtonUp:
            case WmLeftButtonDoubleClick:
                ShowFromTray();
                break;
            case WmRightButtonUp:
            case WmContextMenu:
                ShowMenu();
                break;
        }
    }

    private void ShowMenu()
    {
        if (_windowHandle == IntPtr.Zero || _exiting) return;

        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero) return;
        try
        {
            _ = AppendMenuW(menu, MfString, new UIntPtr(CommandOpen), "Открыть Аню");
            _ = SetMenuDefaultItem(menu, CommandOpen, 0);
            _ = AppendMenuW(menu, MfSeparator, UIntPtr.Zero, null);
            _ = AppendMenuW(menu, MfString, new UIntPtr(CommandExit), "Выход");
            _ = GetCursorPos(out var cursor);
            _ = SetForegroundWindow(_windowHandle);
            var command = TrackPopupMenuEx(
                menu,
                TpmRightButton | TpmBottomAlign | TpmReturnCmd,
                cursor.X,
                cursor.Y,
                _windowHandle,
                IntPtr.Zero);
            _ = PostMessageW(_windowHandle, WmNull, IntPtr.Zero, IntPtr.Zero);
            if (command == CommandOpen) ShowFromTray();
            else if (command == CommandExit) Exit();
        }
        finally
        {
            _ = DestroyMenu(menu);
        }
    }

    private void SendAction(string action)
    {
        // При создании окна WebView2 ещё не готов принимать вызовы Photino.
        if (!_webReady || _exiting) return;
        _window.SendWebMessage(JsonSerializer.Serialize(new { id = 0, type = "desktopAction", data = action }));
    }

    private bool HideToTray()
    {
        if (!_inTray || _windowHandle == IntPtr.Zero || _exiting) return false;
        // WebView2, созданный в скрытом окне, остаётся чёрным после SW_SHOW.
        // До готовности страницы скрываем окно только у композитора Windows.
        if (!_webReady)
        {
            _hideWhenReady = true;
            int cloak = 1;
            _ = DwmSetWindowAttribute(_windowHandle, DwmwaCloak, ref cloak, sizeof(int));
            return true;
        }
        SendAction("hidden");
        _ = ShowWindow(_windowHandle, SwHide);
        return true;
    }

    private void ShowFromTray()
    {
        if (_windowHandle == IntPtr.Zero) return;

        RestoreRendering();
        _ = ShowWindow(_windowHandle, IsIconic(_windowHandle) ? SwRestore : SwShow);
        _ = SetForegroundWindow(_windowHandle);
    }

    private void Exit()
    {
        if (_exiting) return;
        _exiting = true;
        RemoveIcon();
        _window.Close();
    }

    private void AddIcon()
    {
        if (_windowHandle == IntPtr.Zero || _icon == IntPtr.Zero) return;

        var data = new NotifyIconData
        {
            cbSize = (uint)Marshal.SizeOf<NotifyIconData>(),
            hWnd = _windowHandle,
            uID = TrayIconId,
            uFlags = NifMessage | NifIcon | NifTip,
            uCallbackMessage = CallbackMessage,
            hIcon = _icon,
            szTip = "Аня · Локальный ассистент",
            szInfo = string.Empty,
            szInfoTitle = string.Empty
        };
        _inTray = Shell_NotifyIconW(NimAdd, ref data);
    }

    private void RemoveIcon()
    {
        if (_windowHandle == IntPtr.Zero || !_inTray) return;
        _inTray = false;

        var data = new NotifyIconData
        {
            cbSize = (uint)Marshal.SizeOf<NotifyIconData>(),
            hWnd = _windowHandle,
            uID = TrayIconId,
            szTip = string.Empty,
            szInfo = string.Empty,
            szInfoTitle = string.Empty
        };
        _ = Shell_NotifyIconW(NimDelete, ref data);
    }

    private static IntPtr LoadTrayIcon(out bool ownsIcon)
    {
        ownsIcon = false;
        var executable = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(executable)
            && ExtractIconExW(executable, 0, out var large, out var small, 1) > 0)
        {
            var icon = small != IntPtr.Zero ? small : large;
            if (large != IntPtr.Zero && large != icon) _ = DestroyIcon(large);
            if (small != IntPtr.Zero && small != icon) _ = DestroyIcon(small);
            if (icon != IntPtr.Zero)
            {
                ownsIcon = true;
                return icon;
            }
        }
        return LoadIconW(IntPtr.Zero, new IntPtr(IdiApplication));
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr SubclassProc(
        IntPtr hWnd,
        uint message,
        IntPtr wParam,
        IntPtr lParam,
        UIntPtr uIdSubclass,
        IntPtr dwRefData);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("comctl32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowSubclass(
        IntPtr hWnd,
        SubclassProc pfnSubclass,
        UIntPtr uIdSubclass,
        IntPtr dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveWindowSubclass(
        IntPtr hWnd,
        SubclassProc pfnSubclass,
        UIntPtr uIdSubclass);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIconW(uint message, ref NotifyIconData data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessageW(string message);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int command);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hWnd, uint attribute, ref int value, int size);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AppendMenuW(IntPtr menu, uint flags, UIntPtr itemId, string? item);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetMenuDefaultItem(IntPtr menu, uint item, uint byPosition);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(
        IntPtr menu,
        uint flags,
        int x,
        int y,
        IntPtr hWnd,
        IntPtr parameters);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconExW(
        string file,
        int iconIndex,
        out IntPtr largeIcon,
        out IntPtr smallIcon,
        uint iconCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadIconW(IntPtr instance, IntPtr iconName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);
}
