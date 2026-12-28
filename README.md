# ❄ Snowfall

Honestly, I just wanted snow on my desktop. Not a screensaver, not one of those heavy "winter wallpaper" apps that eats your RAM and gets in the way — just small, quiet flakes falling behind my windows while I work.

Windows 11 didn't have anything like that which felt right, so I made one.

## What it actually does

- **Snow stays on the desktop.** Flakes fall behind your windows, never on top of what you're reading. One transparent, click-through layer over the screen — you can still click everything normally.
- **Little snowdrifts grow on window tops.** Leave a small Explorer (or Chrome, or anything) window open for a few minutes and a soft white cap slowly builds up along its top edge. It's not a flat ruler line — the profile has a gentle rounded dome, so even after hours it still looks like snow, not a white rectangle.
- **Windows "warm up" when you move them.** Drag a window around and its snowdrift gently softens and melts with a bit of faint steam, then settles again once you let go. Clicking a window gives its snow a little powdery puff. It's a tiny detail, but it makes the whole thing feel alive.
- **Tiny flakes, one calm breeze.** ~1–2.4 px flakes moving in a shared, slightly swaying wind. No confetti explosion, no independent particles flying everywhere.
- **Tried to keep it light.** Hardware-accelerated WPF/DirectX, pooled flakes, capped update rate (60 Hz on a real GPU, auto-drops to 30 Hz with fewer flakes if you're on software rendering), adaptive quality, pauses when the screen is locked, single instance only. Idle it's barely noticeable.
- **Tray menu + fluffy settings.** Double-click the tray icon to pause. Right-click for settings: density, fall speed, wind, snowdrift height, refresh rate, autostart, and RU/EN language. Everything applies live and saves to `%APPDATA%\Snegopad\settings.ini`.
- **Nothing at the bottom.** The taskbar / bottom of the screen is left alone — snow only collects on window tops.

## Getting it

Grab `Snegopad.exe` from Releases (lightweight single-file build, needs the .NET 8 Desktop Runtime) and double-click it. There's no main window — look for the snowflake in the system tray. If you'd rather have one standalone exe with zero dependencies, clone the repo and run `build.bat` — that produces a ~154 MB self-contained build.

To build from source you need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) with Windows Desktop:

```bat
build.bat
```

That produces a single self-contained `publish\Snegopad.exe`.

You can also launch it with `--settings` to open the settings window right away.

## A quick note

It uses `EnumWindows` + `DWMWA_EXTENDED_FRAME_BOUNDS` to find window edges, and keeps track of each window's process and class so snow never leaks from a closed window onto a new one that reused the same HWND. System UI (Snap Layouts, Start menu, notifications) is excluded on purpose, so snow still falls normally when you drag a window to the top edge.

If you run into a weird window that collects snow when it shouldn't (or doesn't collect it when it should), feel free to open an issue — I'd genuinely like to fix it.

---

made for Windows 11 · C# / WPF · no dependencies, no telemetry
