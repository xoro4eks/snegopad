using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Button = System.Windows.Controls.Button;
using ComboBox = System.Windows.Controls.ComboBox;

namespace Snegopad;

public sealed partial class SettingsWindow : Window
{
    private readonly Settings _settings;
    private readonly Action _onApply;
    private readonly Action _onReset;
    private bool _loading = true;

    public SettingsWindow(Settings settings, Action onApply, Action onReset)
    {
        InitializeComponent();
        _settings = settings;
        _onApply = onApply;
        _onReset = onReset;

        PauseCheck.Click += (_, _) => Apply();
        DriftsCheck.Click += (_, _) => Apply();
        OverWindowsCheck.Click += (_, _) => Apply();
        ExperimentalCheck.Click += (_, _) => Apply();
        AutostartCheck.Click += (_, _) => Apply();
        DensitySlider.ValueChanged += (_, _) => Apply();
        SpeedSlider.ValueChanged += (_, _) => Apply();
        WindSlider.ValueChanged += (_, _) => Apply();
        HeightSlider.ValueChanged += (_, _) => Apply();
        FpsCombo.SelectionChanged += (_, _) => Apply();
        LanguageCombo.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            if (SelectedTag(LanguageCombo) is string lang)
            {
                _settings.Language = lang;
                _settings.Save();
                Localization.Set(lang);
                ApplyLanguage();
            }
        };

        ResetButton.Click += (_, _) => _onReset();
        CloseButton.Click += (_, _) => Hide();
        DoneButton.Click += (_, _) => Hide();
        Closing += (_, e) => { e.Cancel = true; Hide(); };
        Localization.Changed += ApplyLanguage;

        LoadValues();
        _loading = false;

        IntPtr hwnd = new WindowInteropHelper(this).EnsureHandle();
        int dark = 1;
        NativeMethods.DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
    }

    private void Header_Drag(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not Button)
            DragMove();
    }

    public void RefreshFromSettings()
    {
        _loading = true;
        LoadValues();
        _loading = false;
    }

    private void LoadValues()
    {
        PauseCheck.IsChecked = _settings.Paused;
        DriftsCheck.IsChecked = _settings.DriftsEnabled;
        OverWindowsCheck.IsChecked = _settings.SnowOverWindows;
        ExperimentalCheck.IsChecked = _settings.Experimental;
        DensitySlider.Value = _settings.Density;
        SpeedSlider.Value = _settings.Speed;
        WindSlider.Value = _settings.Wind;
        HeightSlider.Value = _settings.MaxDriftHeight;
        SelectByTag(FpsCombo, _settings.FpsLimit.ToString());
        SelectByTag(LanguageCombo, _settings.Language);
        try { AutostartCheck.IsChecked = _settings.Autostart; } catch { AutostartCheck.IsChecked = false; }
        ApplyLanguage();
        UpdateLabels();
    }

    private void Apply()
    {
        if (_loading) return;

        _settings.Paused = PauseCheck.IsChecked == true;
        _settings.DriftsEnabled = DriftsCheck.IsChecked == true;
        _settings.SnowOverWindows = OverWindowsCheck.IsChecked == true;
        _settings.Experimental = ExperimentalCheck.IsChecked == true;
        _settings.Density = DensitySlider.Value;
        _settings.Speed = SpeedSlider.Value;
        _settings.Wind = WindSlider.Value;
        _settings.MaxDriftHeight = HeightSlider.Value;

        if (SelectedTag(FpsCombo) is string fps && int.TryParse(fps, out int limit))
            _settings.FpsLimit = limit;

        try { _settings.Autostart = AutostartCheck.IsChecked == true; } catch { }

        _settings.Save();
        UpdateLabels();
        _onApply();
    }

    private void ApplyLanguage()
    {
        Title = Localization.Text["SettingsTitle"];
        TitleText.Text = "❄  " + Localization.Text["AppTitle"];
        SubtitleText.Text = Localization.Text["SettingsSubtitle"];
        PauseCheck.Content = Localization.Text["PauseSnow"];
        DensityText.Text = Localization.Text["Density"];
        SpeedText.Text = Localization.Text["Speed"];
        WindText.Text = Localization.Text["Wind"];
        DriftsCheck.Content = Localization.Text["Drifts"];
        OverWindowsCheck.Content = Localization.Text["OverWindows"];
        ExperimentalCheck.Content = Localization.Text["Experimental"];
        HeightText.Text = Localization.Text["DriftHeight"];
        FpsText.Text = Localization.Text["Fps"];
        FpsAutoItem.Content = Localization.Text["FpsAuto"];
        Fps30Item.Content = Localization.Text["Fps30"];
        Fps60Item.Content = Localization.Text["Fps60"];
        LanguageText.Text = Localization.Text["Language"];
        LangRuItem.Content = Localization.Text["LangRu"];
        LangEnItem.Content = Localization.Text["LangEn"];
        AutostartCheck.Content = Localization.Text["Autostart"];
        ResetButton.Content = Localization.Text["Reset"];
        DoneButton.Content = Localization.Text["Done"];
    }

    private void UpdateLabels()
    {
        DensityLabel.Text = $"{Math.Round(DensitySlider.Value * 100)}%";
        SpeedLabel.Text = $"{Math.Round(SpeedSlider.Value * 100)}%";
        WindLabel.Text = $"{Math.Round(WindSlider.Value * 100)}%";
        HeightLabel.Text = $"{Math.Round(HeightSlider.Value)} px";
    }

    private static string? SelectedTag(ComboBox combo) =>
        (combo.SelectedItem as ComboBoxItem)?.Tag as string;

    private static void SelectByTag(ComboBox combo, string tag)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem ci && ci.Tag is string t && t == tag)
            {
                combo.SelectedItem = ci;
                return;
            }
        }
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
    }
}
