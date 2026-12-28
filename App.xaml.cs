using System.Windows;

namespace Snegopad;

public partial class App : System.Windows.Application
{
    private static Mutex? _mutex;
    private bool _ownsMutex;
    private TrayController? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Должно вызываться до создания любого окна, чтобы координаты Win32 и WPF совпадали.
        try
        {
            NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
        }
        catch
        {
            // На старых сборках Windows fallback — стандартный DPI.
        }

        _mutex = new Mutex(true, @"Local\Snegopad_DesktopSnow_v1", out _ownsMutex);
        if (!_ownsMutex)
        {
            Shutdown(0);
            return;
        }

        base.OnStartup(e);

        try
        {
            var settings = Settings.Load();
            Localization.Set(settings.Language);
            var overlay = new OverlayWindow(settings);
            _tray = new TrayController(settings, overlay);
            overlay.Show();
            if (e.Args.Any(a => a.Equals("--settings", StringComparison.OrdinalIgnoreCase)))
                _tray.ShowSettings();
        }
        catch (Exception ex)
        {
            Logger.Write(ex);
            System.Windows.MessageBox.Show("Не удалось запустить «Снегопад»: " + ex.Message,
                "Снегопад", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        if (_ownsMutex)
        {
            try { _mutex?.ReleaseMutex(); } catch { }
        }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
