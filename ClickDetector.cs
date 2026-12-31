using System.Runtime.InteropServices;

namespace Snegopad;

/// <summary>
/// Лёгкий глобальный перехват ЛКМ: по клику по окну снег мягко «вздувается»,
/// а в экспериментальном режиме позволяет схватить снеговичка и швырнуть его в стену.
/// </summary>
internal sealed class ClickDetector : IDisposable
{
    private const int WH_MOUSE_LL = 14;
    private const int WM_MOUSEMOVE = 0x0200;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_LBUTTONUP = 0x0202;
    private const uint GA_ROOT = 2;

    private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    private readonly LowLevelMouseProc _proc;
    private readonly IntPtr _hook;
    private readonly IntPtr _overlayHwnd;
    private readonly Action<IntPtr> _onWindowClick;
    private readonly Func<bool> _experimental;
    private readonly Func<double, double, string, bool> _onExperimentalMouse;

    public ClickDetector(IntPtr overlayHwnd, Action<IntPtr> onWindowClick,
        Func<bool> experimental, Func<double, double, string, bool> onExperimentalMouse)
    {
        _overlayHwnd = overlayHwnd;
        _onWindowClick = onWindowClick;
        _experimental = experimental;
        _onExperimentalMouse = onExperimentalMouse;
        _proc = Callback;
        _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
    }

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        int msg = wParam.ToInt32();
        if (nCode >= 0 && (msg is WM_MOUSEMOVE or WM_LBUTTONDOWN or WM_LBUTTONUP))
        {
            if (_experimental())
            {
                NativeMethods.GetCursorPos(out var pt);
                string kind = msg == WM_LBUTTONDOWN ? "down" : msg == WM_LBUTTONUP ? "up" : "move";
                if (_onExperimentalMouse(pt.X, pt.Y, kind))
                    return new IntPtr(1); // снеговичок схвачен — не кликаем окно под курсором
                if (msg != WM_LBUTTONDOWN)
                    return CallNextHookEx(_hook, nCode, wParam, lParam);
            }
            if (msg == WM_LBUTTONDOWN)
            {
                NativeMethods.GetCursorPos(out var pt);
                IntPtr under = NativeMethods.WindowFromPoint(pt);
                IntPtr root = under != IntPtr.Zero ? NativeMethods.GetAncestor(under, GA_ROOT) : IntPtr.Zero;
                if (root != IntPtr.Zero && root != _overlayHwnd)
                    _onWindowClick(root);
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
    }
}
