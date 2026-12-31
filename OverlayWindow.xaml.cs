using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Snegopad;

public sealed partial class OverlayWindow : Window
{
    private readonly Settings _settings;
    private readonly SnowEngine _engine = new();
    private readonly WindowTracker _tracker;
    private readonly SnowCanvas _canvas;
    private readonly DispatcherTimer _timer;
    private readonly HwndSource? _source;
    private readonly ClickDetector _clicks;

    private double _scale = 1.0;
    private long _lastTimestamp;
    private double _statusElapsed;
    private double _accum;
    private bool _sessionLocked;
    private readonly bool _softwareRendering;

    public OverlayWindow(Settings settings)
    {
        _settings = settings;
        InitializeComponent();

        _canvas = new SnowCanvas(_engine);
        Root.Children.Add(_canvas);

        IntPtr hwnd = new WindowInteropHelper(this).EnsureHandle();
        int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE,
            ex | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW);

        UpdateScale(hwnd);
        long lastMoveRender = 0;
        _tracker = new WindowTracker(hwnd);
        _tracker.SetScale(_scale);
        _tracker.OnWindowMoved = (h, x, y, w, ht) =>
        {
            _engine.MoveSurfaceNow(h, x, y, w, ht);
            // Сдвигаем сугроб сразу, не дожидаясь тика симуляции (не чаще 60 Гц).
            long now = Stopwatch.GetTimestamp();
            if (now - lastMoveRender >= Stopwatch.Frequency / 60)
            {
                lastMoveRender = now;
                _canvas.InvalidateVisual();
            }
        };
        _clicks = new ClickDetector(hwnd, _engine.PuffWindow,
            () => _engine.Experimental, _engine.OnExperimentalMouse);
        ApplyBounds();

        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        // Без GPU (WARP) снижаем частоту и число снежинок, чтобы не нагружать процессор.
        _softwareRendering = (RenderCapability.Tier >> 16) == 0;
        if (_softwareRendering) _engine.SetQualityCap(0.75);

        ApplySettings();
        _lastTimestamp = Stopwatch.GetTimestamp();
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, OnTick, Dispatcher);
        _timer.Start();
    }

    public void ApplySettings()
    {
        _engine.SetDensity(_settings.Density);
        _engine.SetSpeed(_settings.Speed);
        _engine.SetWind(_settings.Wind);
        _engine.SetDriftsEnabled(_settings.DriftsEnabled);
        _engine.SetMaxDriftHeight(_settings.MaxDriftHeight);
        _engine.SetQualityCap(_softwareRendering ? 0.75 : 1.0);
        _engine.OverWindows = _settings.SnowOverWindows;
        _engine.Experimental = _settings.Experimental;
        _engine.InputScale = _scale;
        _lastTimestamp = Stopwatch.GetTimestamp();
    }

    public void ResetSnow() => _engine.ResetSnow();

    public void ForceRender() => _canvas.InvalidateVisual();

    private double MinFrameTime => _settings.FpsLimit switch
    {
        60 => 1.0 / 60.0,
        30 => 1.0 / 30.0,
        _ => _softwareRendering ? 1.0 / 30.0 : 1.0 / 60.0
    };

    private void UpdateScale(IntPtr hwnd)
    {
        double dpi = NativeMethods.GetDpiForWindow(hwnd);
        _scale = dpi > 0 ? dpi / 96.0 : 1.0;
        _engine.InputScale = _scale;
        _tracker?.SetScale(_scale);
    }

    private void ApplyBounds()
    {
        double vl = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN) / _scale;
        double vt = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN) / _scale;
        double vw = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN) / _scale;
        double vh = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN) / _scale;

        Left = vl;
        Top = vt;
        Width = vw;
        Height = vh;
        _engine.Resize(vl, vt, vw, vh);
        _canvas.InvalidateVisual();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        long now = Stopwatch.GetTimestamp();
        double dt = (now - _lastTimestamp) / (double)Stopwatch.Frequency;
        _lastTimestamp = now;
        if (dt <= 0) return;
        if (dt > 0.05) dt = 0.05;

        // Ограничение частоты: не нагружаем ПК на 120/144 Гц мониторах.
        _accum += dt;
        if (_accum < MinFrameTime) return;
        double step = _accum;
        _accum = 0;

        bool dirty = false;
        if (_tracker.ShouldRefresh(now / (double)Stopwatch.Frequency))
        {
            _tracker.Refresh(_scale);
            dirty = true;
        }
        // Каждый кадр подтягиваем актуальные позиции известных окон без DWM-запросов.
        _tracker.RefreshFast(_scale);
        _engine.FastMode = _tracker.IsDragging;

        var sw = Stopwatch.StartNew();
        _engine.Update(step, _tracker.Windows, _settings.Paused || _sessionLocked);
        sw.Stop();
        _engine.TrackLoad(sw.Elapsed.TotalMilliseconds);
        dirty = true;

        // Диагностика первых 30 секунд: помогает понять, что видит приложение на другом ПК.
        _statusElapsed += step;
        if (_statusElapsed >= 5)
        {
            _statusElapsed = 0;
            try
            {
                string line = $"[{DateTime.Now:HH:mm:ss}] gpuTier={RenderCapability.Tier >> 16} scale={_scale:F2} " +
                              $"paused={_settings.Paused} locked={_sessionLocked} {_engine.Diagnostic()}";
                File.WriteAllText(Path.Combine(Settings.ConfigDir, "status.log"), line + "\r\n");
            }
            catch { }
        }

        if (dirty) _canvas.InvalidateVisual();
    }

    private void OnDisplayChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero) UpdateScale(hwnd);
            ApplyBounds();
        }));
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        _sessionLocked = e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.RemoteDisconnect;
        _lastTimestamp = Stopwatch.GetTimestamp();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_DESTROY = 0x0002;
        const int WM_DPICHANGED = 0x02E0;

        if (msg == WM_DPICHANGED)
        {
            UpdateScale(hwnd);
            ApplyBounds();
        }
        else if (msg == WM_DESTROY)
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            _source?.RemoveHook(WndProc);
            _clicks.Dispose();
            _tracker.Dispose();
            _timer.Stop();
        }
        return IntPtr.Zero;
    }
}
