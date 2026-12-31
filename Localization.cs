namespace Snegopad;

/// <summary>Простые ресурсы интерфейса: русский и английский.</summary>
internal static class Localization
{
    public static string Language { get; private set; } = "en";
    public static event Action? Changed;

    private static readonly Dictionary<string, Dictionary<string, string>> Strings = new()
    {
        ["ru"] = new()
        {
            ["AppTitle"] = "Снегопад",
            ["SettingsTitle"] = "Снегопад — настройки",
            ["TrayHeader"] = "❄  Снегопад",
            ["TrayPaused"] = "Снегопад — пауза",
            ["Pause"] = "Пауза",
            ["Resume"] = "Продолжить",
            ["Settings"] = "Настройки…",
            ["ResetSnow"] = "Сбросить сугробы",
            ["Autostart"] = "Автозапуск с Windows",
            ["Help"] = "Как пользоваться",
            ["Exit"] = "Выход",
            ["HelpText"] =
                "«Снегопад» рисует снег поверх рабочего стола, не заходя внутрь окон.\r\n\r\n" +
                "• Маленькие снежинки падают в мягком общем ветре и оседают на верхней границе окон.\r\n" +
                "• Постепенно там вырастают пушистые сугробы, а нижняя часть экрана остаётся свободной.\r\n" +
                "• Пауза, настройки и автозапуск — в меню трея (двойной клик по значку — пауза).",
            ["SettingsSubtitle"] = "пушистые настройки для уютной зимы",
            ["PauseSnow"] = "приостановить снегопад",
            ["Density"] = "плотность снежинок",
            ["Speed"] = "скорость падения",
            ["Wind"] = "сила ветра",
            ["Drifts"] = "накапливать пушистые сугробы",
            ["OverWindows"] = "показывать снег поверх окон",
            ["Experimental"] = "🧪 экспериментальный режим: снеговички",
            ["ExperimentalMenu"] = "Экспериментальный режим: снеговички",
            ["StartupTip"] = "Снегопад запущен! Если снежинки не видны, сверни окна (Win+D) или включи «снег поверх окон» в настройках.",
            ["DriftHeight"] = "высота сугробов",
            ["Fps"] = "частота обновления",
            ["FpsAuto"] = "авто (рекомендуется)",
            ["Fps30"] = "30 FPS (экономнее)",
            ["Fps60"] = "60 FPS (плавнее)",
            ["Language"] = "язык / language",
            ["LangRu"] = "Русский",
            ["LangEn"] = "English",
            ["Reset"] = "сбросить сугробы ☁",
            ["Done"] = "готово ♥",
        },
        ["en"] = new()
        {
            ["AppTitle"] = "Snowfall",
            ["SettingsTitle"] = "Snowfall — Settings",
            ["TrayHeader"] = "❄  Snowfall",
            ["TrayPaused"] = "Snowfall — paused",
            ["Pause"] = "Pause",
            ["Resume"] = "Resume",
            ["Settings"] = "Settings…",
            ["ResetSnow"] = "Clear snowdrifts",
            ["Autostart"] = "Start with Windows",
            ["Help"] = "How to use",
            ["Exit"] = "Exit",
            ["HelpText"] =
                "Snowfall draws snow over your desktop without entering windows.\r\n\r\n" +
                "• Tiny flakes drift in one gentle breeze and settle along the top edge of open windows.\r\n" +
                "• Soft little snowdrifts slowly build up there, while the bottom of the screen stays clear.\r\n" +
                "• Pause, settings and autostart are in the tray menu (double-click the icon to pause).",
            ["SettingsSubtitle"] = "fluffy settings for a cozy winter",
            ["PauseSnow"] = "pause snowfall",
            ["Density"] = "snowflake density",
            ["Speed"] = "falling speed",
            ["Wind"] = "wind strength",
            ["Drifts"] = "accumulate fluffy snowdrifts",
            ["OverWindows"] = "show snow over windows",
            ["Experimental"] = "🧪 experimental mode: snowmen",
            ["ExperimentalMenu"] = "Experimental mode: snowmen",
            ["StartupTip"] = "Snowfall is running! If you don't see flakes, press Win+D or enable \"show snow over windows\" in settings.",
            ["DriftHeight"] = "snowdrift height",
            ["Fps"] = "refresh rate",
            ["FpsAuto"] = "auto (recommended)",
            ["Fps30"] = "30 FPS (lighter)",
            ["Fps60"] = "60 FPS (smoother)",
            ["Language"] = "язык / language",
            ["LangRu"] = "Русский",
            ["LangEn"] = "English",
            ["Reset"] = "clear snowdrifts ☁",
            ["Done"] = "done ♥",
        }
    };

    public static void Set(string lang)
    {
        if (!Strings.ContainsKey(lang)) lang = "en";
        if (Language == lang) return;
        Language = lang;
        Changed?.Invoke();
    }

    public static string Get(string key) =>
        Strings.TryGetValue(Language, out var dict) && dict.TryGetValue(key, out var value) ? value : key;

    public static readonly Accessor Text = new();

    public sealed class Accessor
    {
        public string this[string key] => Get(key);
    }
}
