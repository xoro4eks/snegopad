using System.Globalization;
using System.IO;
using Microsoft.Win32;

namespace Snegopad;

public sealed class Settings
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "Snegopad";

    /// <summary>Множитель количества снежинок.</summary>
    public double Density { get; set; } = 1.0;

    /// <summary>Множитель скорости падения.</summary>
    public double Speed { get; set; } = 1.0;

    /// <summary>Множитель силы ветра.</summary>
    public double Wind { get; set; } = 1.0;

    /// <summary>Накапливать ли снег на гранях окон.</summary>
    public bool DriftsEnabled { get; set; } = true;

    /// <summary>Предельная высота сугроба в DIP.</summary>
    public double MaxDriftHeight { get; set; } = 36;

    /// <summary>0 — авто (60 Гц на GPU, 30 Гц без GPU), иначе 30 или 60.</summary>
    public int FpsLimit { get; set; }

    /// <summary>Язык интерфейса: ru или en.</summary>
    public string Language { get; set; } = "en";

    /// <summary>Показывать снег также поверх развёрнутых окон.</summary>
    public bool SnowOverWindows { get; set; }

    /// <summary>Показывать ли подсказку при первом запуске.</summary>
    public bool TipShown { get; set; }

    /// <summary>Экспериментальный режим: снеговички, папки внизу и рассыпание о стену.</summary>
    public bool Experimental { get; set; }

    /// <summary>Пауза не сохраняется между запусками.</summary>
    public bool Paused { get; set; }

    public static string ConfigDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);

    private static string ConfigPath => Path.Combine(ConfigDir, "settings.ini");

    public static Settings Load()
    {
        var s = new Settings();
        try
        {
            if (!File.Exists(ConfigPath)) return s;
            foreach (var raw in File.ReadAllLines(ConfigPath))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';')) continue;
                int idx = line.IndexOf('=');
                if (idx < 0) continue;
                string key = line[..idx].Trim();
                string val = line[(idx + 1)..].Trim();

                switch (key.ToLowerInvariant())
                {
                    case "density":
                        if (TryDouble(val, out double d)) s.Density = Math.Clamp(d, 0.4, 1.8);
                        break;
                    case "speed":
                        if (TryDouble(val, out double sp)) s.Speed = Math.Clamp(sp, 0.4, 1.8);
                        break;
                    case "wind":
                        if (TryDouble(val, out double w)) s.Wind = Math.Clamp(w, 0.0, 2.0);
                        break;
                    case "driftsenabled":
                        s.DriftsEnabled = !val.Equals("0", StringComparison.Ordinal);
                        break;
                    case "maxdriftheight":
                        if (TryDouble(val, out double h)) s.MaxDriftHeight = Math.Clamp(h, 8, 45);
                        break;
                    case "fpslimit":
                        if (int.TryParse(val, out int fps)) s.FpsLimit = fps == 30 || fps == 60 ? fps : 0;
                        break;
                    case "experimental":
                        s.Experimental = val == "1";
                        break;
                    case "language":
                        if (val.Equals("en", StringComparison.OrdinalIgnoreCase) ||
                            val.Equals("ru", StringComparison.OrdinalIgnoreCase))
                            s.Language = val.ToLowerInvariant();
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Write(ex);
        }
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(ConfigDir);
            string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
            File.WriteAllText(ConfigPath,
                "# Настройки «Снегопад»\r\n" +
                $"Density={F(Density)}\r\n" +
                $"Speed={F(Speed)}\r\n" +
                $"Wind={F(Wind)}\r\n" +
                $"DriftsEnabled={(DriftsEnabled ? 1 : 0)}\r\n" +
                $"MaxDriftHeight={F(MaxDriftHeight)}\r\n" +
                $"FpsLimit={FpsLimit}\r\n" +
                $"Language={Language}\r\n" +
                $"Experimental={(Experimental ? 1 : 0)}\r\n");
        }
        catch (Exception ex)
        {
            Logger.Write(ex);
        }
    }

    private static bool TryDouble(string s, out double v) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    public bool Autostart
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
            return key?.GetValue(AppName) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (key == null) return;
            if (value)
            {
                var exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe))
                    key.SetValue(AppName, $"\"{exe}\"");
            }
            else
            {
                key.DeleteValue(AppName, false);
            }
        }
    }
}
