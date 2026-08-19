using System.Text;

namespace CodexWallpaper.Interop;

internal sealed record TargetWindow(IntPtr Hwnd, int ProcessId);

internal enum WindowChangeKind
{
    Foreground,
    MoveSizeStart,
    MoveSizeEnd,
    Location,
    Lifecycle
}

internal sealed class CodexWindowChangedEventArgs(IntPtr hwnd, WindowChangeKind kind) : EventArgs
{
    public IntPtr Hwnd { get; } = hwnd;
    public WindowChangeKind Kind { get; } = kind;
}

internal sealed class CodexWindowFinder : IDisposable
{
    internal const string CodexPackageFamily = "OpenAI.Codex_2p2nqsd0c76g0";

    private readonly NativeMethods.WinEventProc _callback;
    private IntPtr _objectHook;
    private IntPtr _foregroundHook;
    private IntPtr _moveSizeHook;

    public CodexWindowFinder()
    {
        _callback = OnWinEvent;
    }

    public event EventHandler<CodexWindowChangedEventArgs>? WindowChanged;

    public IReadOnlyList<TargetWindow> FindAll()
    {
        var windows = new List<TargetWindow>();
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (TryMatch(hwnd, null, out var target))
            {
                windows.Add(target!);
            }

            return true;
        }, IntPtr.Zero);

        return windows;
    }

    public static bool TryMatch(IntPtr hwnd, int? expectedProcessId, out TargetWindow? target)
    {
        target = null;
        if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd) || !NativeMethods.IsWindowVisible(hwnd))
        {
            return false;
        }

        if (NativeMethods.GetWindow(hwnd, NativeMethods.GwOwner) != IntPtr.Zero)
        {
            return false;
        }

        var style = NativeMethods.GetExtendedStyle(hwnd);
        if ((style & NativeMethods.WsExToolWindow) != 0)
        {
            return false;
        }

        var className = new StringBuilder(128);
        NativeMethods.GetClassName(hwnd, className, className.Capacity);
        if (!className.ToString().StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal))
        {
            return false;
        }

        var processId = NativeMethods.GetProcessId(hwnd);
        if (processId <= 0 || (expectedProcessId.HasValue && expectedProcessId.Value != processId))
        {
            return false;
        }

        if (!NativeMethods.TryGetPackageFamily(processId, out var family) ||
            !string.Equals(family, CodexPackageFamily, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        target = new TargetWindow(hwnd, processId);
        return true;
    }

    public void Start()
    {
        if (_objectHook != IntPtr.Zero)
        {
            return;
        }

        _objectHook = NativeMethods.SetWinEventHook(
            NativeMethods.EventObjectDestroy,
            NativeMethods.EventObjectLocationChange,
            IntPtr.Zero,
            _callback,
            0,
            0,
            NativeMethods.WineventOutOfContext | NativeMethods.WineventSkipOwnProcess);

        _foregroundHook = NativeMethods.SetWinEventHook(
            NativeMethods.EventSystemForeground,
            NativeMethods.EventSystemForeground,
            IntPtr.Zero,
            _callback,
            0,
            0,
            NativeMethods.WineventOutOfContext | NativeMethods.WineventSkipOwnProcess);

        _moveSizeHook = NativeMethods.SetWinEventHook(
            NativeMethods.EventSystemMoveSizeStart,
            NativeMethods.EventSystemMoveSizeEnd,
            IntPtr.Zero,
            _callback,
            0,
            0,
            NativeMethods.WineventOutOfContext | NativeMethods.WineventSkipOwnProcess);
    }

    public void Dispose()
    {
        if (_objectHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_objectHook);
            _objectHook = IntPtr.Zero;
        }

        if (_foregroundHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_foregroundHook);
            _foregroundHook = IntPtr.Zero;
        }

        if (_moveSizeHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_moveSizeHook);
            _moveSizeHook = IntPtr.Zero;
        }
    }

    private void OnWinEvent(
        IntPtr hook,
        uint eventType,
        IntPtr hwnd,
        int objectId,
        int childId,
        uint eventThread,
        uint eventTime)
    {
        if (eventType == NativeMethods.EventSystemForeground)
        {
            WindowChanged?.Invoke(this, new CodexWindowChangedEventArgs(hwnd, WindowChangeKind.Foreground));
            return;
        }

        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        if (eventType == NativeMethods.EventSystemMoveSizeStart)
        {
            WindowChanged?.Invoke(this, new CodexWindowChangedEventArgs(hwnd, WindowChangeKind.MoveSizeStart));
            return;
        }

        if (eventType == NativeMethods.EventSystemMoveSizeEnd)
        {
            WindowChanged?.Invoke(this, new CodexWindowChangedEventArgs(hwnd, WindowChangeKind.MoveSizeEnd));
            return;
        }

        if (objectId != NativeMethods.ObjidWindow || childId != 0)
        {
            return;
        }

        var kind = eventType == NativeMethods.EventObjectLocationChange
            ? WindowChangeKind.Location
            : WindowChangeKind.Lifecycle;
        WindowChanged?.Invoke(this, new CodexWindowChangedEventArgs(hwnd, kind));
    }

    internal static WindowChangeKind ClassifyObjectEvent(uint eventType) =>
        eventType == NativeMethods.EventObjectLocationChange
            ? WindowChangeKind.Location
            : WindowChangeKind.Lifecycle;
}
