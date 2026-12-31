using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using WinApplication = System.Windows.Application;

namespace Snegopad;

internal sealed class TrayController : IDisposable
{
    private readonly Settings _settings;
    private readonly OverlayWindow _overlay;
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _headerItem;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _settingsItem;
    private readonly ToolStripMenuItem _resetItem;
    private readonly ToolStripMenuItem _autostartItem;
    private readonly ToolStripMenuItem _experimentalItem;
    private readonly ToolStripMenuItem _helpItem;
    private readonly ToolStripMenuItem _exitItem;
    private SettingsWindow? _settingsWindow;

    public TrayController(Settings settings, OverlayWindow overlay)
    {
        _settings = settings;
        _overlay = overlay;

        _icon = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = Localization.Text["AppTitle"],
            Visible = true
        };

        _menu = new ContextMenuStrip();
        _headerItem = new ToolStripMenuItem { Enabled = false };
        _menu.Items.Add(_headerItem);
        _menu.Items.Add(new ToolStripSeparator());

        _pauseItem = new ToolStripMenuItem();
        _pauseItem.Click += (_, _) => TogglePause();
        _menu.Items.Add(_pauseItem);

        _settingsItem = new ToolStripMenuItem();
        _settingsItem.Font = new Font(_settingsItem.Font, FontStyle.Bold);
        _settingsItem.Click += (_, _) => ShowSettings();
        _menu.Items.Add(_settingsItem);

        _resetItem = new ToolStripMenuItem();
        _resetItem.Click += (_, _) =>
        {
            _overlay.ResetSnow();
            _overlay.ForceRender();
        };
        _menu.Items.Add(_resetItem);

        _autostartItem = new ToolStripMenuItem();
        _autostartItem.Click += (_, _) =>
        {
            try
            {
                _settings.Autostart = !_settings.Autostart;
                _settings.Save();
                SyncMenu();
            }
            catch (Exception ex) { Logger.Write(ex); }
        };
        _menu.Items.Add(_autostartItem);

        _experimentalItem = new ToolStripMenuItem();
        _experimentalItem.Click += (_, _) =>
        {
            _settings.Experimental = !_settings.Experimental;
            _settings.Save();
            _overlay.ApplySettings();
            SyncMenu();
        };
        _menu.Items.Add(_experimentalItem);

        _helpItem = new ToolStripMenuItem();
        _helpItem.Click += (_, _) => System.Windows.MessageBox.Show(
            Localization.Text["HelpText"], Localization.Text["AppTitle"],
            System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
        _menu.Items.Add(_helpItem);

        _menu.Items.Add(new ToolStripSeparator());
        _exitItem = new ToolStripMenuItem();
        _exitItem.Click += (_, _) => WinApplication.Current.Shutdown();
        _menu.Items.Add(_exitItem);

        _icon.ContextMenuStrip = _menu;
        _icon.DoubleClick += (_, _) => TogglePause();
        _menu.Opening += (_, _) => SyncMenu();
        Localization.Changed += SyncMenu;
        SyncMenu();

        if (!_settings.TipShown)
        {
            _settings.TipShown = true;
            _settings.Save();
            WinApplication.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                try { _icon.ShowBalloonTip(6000, Localization.Text["AppTitle"],
                    Localization.Text["StartupTip"], ToolTipIcon.Info); }
                catch { }
            }));
        }
    }

    public void ShowSettings()
    {
        _settingsWindow ??= new SettingsWindow(
            _settings,
            () => { _overlay.ApplySettings(); SyncMenu(); },
            () => { _overlay.ResetSnow(); _overlay.ForceRender(); });
        _settingsWindow.RefreshFromSettings();
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void TogglePause()
    {
        _settings.Paused = !_settings.Paused;
        _overlay.ForceRender();
        SyncMenu();
    }

    private void SyncMenu()
    {
        _headerItem.Text = Localization.Text["TrayHeader"];
        _pauseItem.Text = _settings.Paused ? Localization.Text["Resume"] : Localization.Text["Pause"];
        _settingsItem.Text = Localization.Text["Settings"];
        _resetItem.Text = Localization.Text["ResetSnow"];
        _autostartItem.Text = Localization.Text["Autostart"];
        _experimentalItem.Text = Localization.Text["ExperimentalMenu"];
        _experimentalItem.Checked = _settings.Experimental;
        _helpItem.Text = Localization.Text["Help"];
        _exitItem.Text = Localization.Text["Exit"];
        _icon.Text = _settings.Paused ? Localization.Text["TrayPaused"] : Localization.Text["AppTitle"];
        try { _autostartItem.Checked = _settings.Autostart; } catch { }
    }

    private static Icon LoadIcon()
    {
        var assembly = Assembly.GetExecutingAssembly();
        string? name = Array.Find(assembly.GetManifestResourceNames(),
            n => n.EndsWith(".ico", StringComparison.OrdinalIgnoreCase));
        if (name != null)
        {
            using var stream = assembly.GetManifestResourceStream(name);
            if (stream != null) return new Icon(stream);
        }
        return System.Drawing.SystemIcons.Application;
    }

    public void Dispose()
    {
        Localization.Changed -= SyncMenu;
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
    }
}
