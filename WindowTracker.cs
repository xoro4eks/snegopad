using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Snegopad;

internal readonly struct WindowInfo
{
    public readonly IntPtr Hwnd;
    public readonly double X, Y, Width, Height;
    public readonly int Z;
    public readonly uint Pid;
    public readonly string ClassName;

    public WindowInfo(IntPtr hwnd, double x, double y, double width, double height,
        int z, uint pid, string className)
    {
        Hwnd = hwnd;
        X = x;
        Y = y;
        Width = width;
        Height = height;
        Z = z;
        Pid = pid;
        ClassName = className;
    }
}

/// <summary>
/// Отслеживает видимые окна: полный обход редко, быстрый опрос GetWindowRect
/// каждый кадр + мгновенные события WinEvent. Позиции не отстают, DWM не дёргается.
/// </summary>
internal sealed class WindowTracker : IDisposable
{
    private static readonly int RectSize = Marshal.SizeOf<NativeMethods.RECT>();

    private static readonly HashSet<string> ExcludedClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
        "tooltips_class32", "#32768", "SnegopadOverlay"
    };

    private static readonly HashSet<string> ExcludedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost",
        "TextInputHost", "dwm", "SearchApp"
    };

    private readonly List<WindowInfo> _windows = new(32);
    private readonly Dictionary<IntPtr, (int Dx, int Dy, int Dw, int Dh, double LX, double LY, double LW, double LH)> _dwmOffsets = new(32);
    private readonly Dictionary<IntPtr, (uint Pid, string Class)> _identities = new(32);
    private readonly Dictionary<uint, string> _processNames = new(32);
    private readonly IntPtr _overlayHwnd;
    private readonly uint _shellPid;
    private readonly NativeMethods.EnumWindowsProc _enumProc;
    private readonly NativeMethods.WinEventDelegate _winEventProc;
    private readonly IntPtr _hook;
    private readonly StringBuilder _className = new(128);
    private int _dirty = 1;
    private double _lastRefresh;
    private double _scale = 1.0;
    private int _enumZ;

    public Action<IntPtr, double, double, double, double>? OnWindowMoved;
    public bool IsDragging { get; private set; }
    private long _lastMoveTick;

    public IReadOnlyList<WindowInfo> Windows => _windows;

    public WindowTracker(IntPtr overlayHwnd)
    {
        _overlayHwnd = overlayHwnd;
        NativeMethods.GetWindowThreadProcessId(NativeMethods.GetShellWindow(), out _shellPid);
        _enumProc = EnumCallback;
        _winEventProc = WinEventCallback;
        _hook = NativeMethods.SetWinEventHook(
            NativeMethods.EVENT_OBJECT_DESTROY,
            NativeMethods.EVENT_OBJECT_LOCATIONCHANGE,
            IntPtr.Zero, _winEventProc, 0, 0,
            NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);
    }

    private string ProcessName(uint pid)
    {
        if (_processNames.TryGetValue(pid, out var name)) return name;
        try { name = Process.GetProcessById((int)pid).ProcessName; }
        catch { name = string.Empty; }
        _processNames[pid] = name;
        return name;
    }

    public void SetScale(double scale) => Volatile.Write(ref _scale, scale);

    public bool ShouldRefresh(double nowSeconds)
    {
        IsDragging = _lastMoveTick != 0 && nowSeconds - _lastMoveTick < 0.25;
        return Volatile.Read(ref _dirty) != 0 || nowSeconds - _lastRefresh > 0.50;
    }

    private void WinEventCallback(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (idObject != 0 || idChild != 0) return;
        if (hwnd == IntPtr.Zero || hwnd == _overlayHwnd) return;

        if (eventType == NativeMethods.EVENT_OBJECT_LOCATIONCHANGE)
        {
            if (!_dwmOffsets.TryGetValue(hwnd, out var off)) return;
            if (!_identities.TryGetValue(hwnd, out var id)) return;
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid != id.Pid) { Volatile.Write(ref _dirty, 1); return; } // HWND переиспользован
            if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd)) return;

            if (NativeMethods.GetWindowRect(hwnd, out var rect))
            {
                double s = Volatile.Read(ref _scale);
                if (s <= 0.1) s = 1.0;
                double nx = (rect.Left + off.Dx) / s;
                double ny = (rect.Top + off.Dy) / s;
                double nw = (rect.Width + off.Dw) / s;
                double nh = (rect.Height + off.Dh) / s;
                _dwmOffsets[hwnd] = (off.Dx, off.Dy, off.Dw, off.Dh, nx, ny, nw, nh);
                OnWindowMoved?.Invoke(hwnd, nx, ny, nw, nh);
                _lastMoveTick = Stopwatch.GetTimestamp();
            }
            return;
        }

        Volatile.Write(ref _dirty, 1);
    }

    /// <summary>Полный обход: z-порядок, состав окон, идентичность (PID + класс).</summary>
    public void Refresh(double dipScale)
    {
        Volatile.Write(ref _dirty, 0);
        _scale = dipScale;
        _lastRefresh = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        var keep = new HashSet<IntPtr>();
        for (int i = 0; i < _windows.Count; i++) keep.Add(_windows[i].Hwnd);
        _windows.Clear();
        _enumZ = 0;
        NativeMethods.EnumWindows(_enumProc, new IntPtr((long)(dipScale * 10000)));
        foreach (var key in _dwmOffsets.Keys.ToArray())
            if (!keep.Contains(key)) _dwmOffsets.Remove(key);
        foreach (var key in _identities.Keys.ToArray())
            if (!keep.Contains(key)) _identities.Remove(key);
    }

    /// <summary>Быстрый опрос известных окон без EnumWindows и DWM: вызывается каждый кадр.</summary>
    public void RefreshFast(double dipScale)
    {
        double s = dipScale > 0.1 ? dipScale : 1.0;
        foreach (var pair in _dwmOffsets)
        {
            var off = pair.Value;
            if (!NativeMethods.GetWindowRect(pair.Key, out var rect)) continue;
            double nx = (rect.Left + off.Dx) / s;
            double ny = (rect.Top + off.Dy) / s;
            double nw = (rect.Width + off.Dw) / s;
            double nh = (rect.Height + off.Dh) / s;
            if (Math.Abs(nx - off.LX) < 0.25 && Math.Abs(ny - off.LY) < 0.25 &&
                Math.Abs(nw - off.LW) < 0.25 && Math.Abs(nh - off.LH) < 0.25)
                continue;
            _dwmOffsets[pair.Key] = (off.Dx, off.Dy, off.Dw, off.Dh, nx, ny, nw, nh);
            OnWindowMoved?.Invoke(pair.Key, nx, ny, nw, nh);
            _lastMoveTick = Stopwatch.GetTimestamp();
        }
    }

    private bool EnumCallback(IntPtr hwnd, IntPtr lParam)
    {
        if (hwnd == _overlayHwnd || !NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd))
            return true;

        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == (uint)Environment.ProcessId) return true;

        _className.Clear();
        NativeMethods.GetClassName(hwnd, _className, _className.Capacity);
        string cls = _className.ToString();
        if (ExcludedClasses.Contains(cls)) return true;

        // Оболочка Windows (Snap Layouts, «Пуск», уведомления) не собирает снег;
        // из процессов explorer оставляем только окна «Проводника».
        if (pid == _shellPid && cls != "CabinetWClass" && cls != "ExploreWClass")
            return true;
        if (ExcludedProcesses.Contains(ProcessName(pid)))
            return true;

        if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0
            && cloaked != 0)
            return true;

        if (!NativeMethods.GetWindowRect(hwnd, out var raw)) return true;
        NativeMethods.RECT rect = raw;
        if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS,
                out rect, RectSize) != 0)
            rect = raw;

        double scale = lParam.ToInt64() / 10000.0;
        if (scale <= 0.1) scale = 1.0;

        _dwmOffsets[hwnd] = (rect.Left - raw.Left, rect.Top - raw.Top,
                             rect.Width - raw.Width, rect.Height - raw.Height,
                             rect.Left / scale, rect.Top / scale, rect.Width / scale, rect.Height / scale);
        _identities[hwnd] = (pid, cls);

        if (rect.Width < 40 || rect.Height < 28) return true;

        // EnumWindows идёт сверху вниз по z-порядку: меньший Z = ближе к пользователю.
        _windows.Add(new WindowInfo(hwnd,
            rect.Left / scale, rect.Top / scale, rect.Width / scale, rect.Height / scale,
            _enumZ++, pid, cls));
        return true;
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
            NativeMethods.UnhookWinEvent(_hook);
    }
}
