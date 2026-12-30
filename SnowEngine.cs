using System.Windows;
using System.Windows.Media;
using Point = System.Windows.Point;

namespace Snegopad;

/// <summary>
/// Мягкий общий снегопад и гладкие сугробы на верхних гранях окон.
/// Сугроб рисуется только на участках, где реально есть снег: без полоски и линии.
/// Предельная форма — мягкий купол с насыщением, а не прямоугольник.
/// Нижняя часть экрана не задевается. При движении окно нагревается и сугроб плавно тает,
/// при клике — мягко вздувается облачком снежной пыли.
/// </summary>
internal sealed class SnowEngine
{
    private const int ColumnWidth = 4;
    private const int MaxFlakes = 650;
    private const int MaxMist = 160;

    private struct Flake
    {
        public double X, Y, Vy, R, SwayAmp, SwayFreq, Phase, Opacity;
    }

    private struct Mist
    {
        public double X, Y, R, Alpha, Vx, Vy;
    }

    private sealed class Surface
    {
        public IntPtr Hwnd;
        public double X, Y, Width, Height;
        public double MaxSnow;
        public double LastX, LastY, LastMoveTime;
        public double Heat;
        public double MistAccum;
        public double Seed;
        public bool HasLast;
        public int Z;
        public uint Pid;
        public string ClassName = string.Empty;
        public float[] H = Array.Empty<float>();
        public float[] Lump = Array.Empty<float>();

        public bool NeedsResize(double width) =>
            Math.Max(1, (int)Math.Ceiling(width / ColumnWidth)) != H.Length;

        public void ResizeColumns(double width, double seed)
        {
            int cols = Math.Max(1, (int)Math.Ceiling(width / ColumnWidth));
            if (H.Length == cols) return;
            var next = new float[cols];
            int old = H.Length;
            if (old > 0)
                for (int i = 0; i < cols; i++)
                    next[i] = H[Math.Min(old - 1, (int)((long)i * old / cols))];
            H = next;

            Lump = new float[cols];
            for (int i = 0; i < cols; i++)
            {
                double x = i * 0.085 + seed;
                double v = Math.Sin(x) * 0.55 + Math.Sin(x * 2.13 + 1.4) * 0.30 + Math.Sin(x * 4.7 + 3.1) * 0.15;
                Lump[i] = (float)(0.84 + 0.32 * (0.5 + 0.5 * v));
            }
        }
    }

    private readonly Flake[] _flakes = new Flake[MaxFlakes];
    private int _flakeCount;
    private readonly Mist[] _mist = new Mist[MaxMist];
    private int _mistCount;
    private readonly Dictionary<IntPtr, Surface> _surfaces = new(32);
    private readonly List<Surface> _active = new(32);
    private readonly List<IntPtr> _removeKeys = new(8);
    private readonly HashSet<IntPtr> _seen = new(32);
    private readonly Random _rng = new(20261228);

    private double _virtualLeft, _virtualTop, _virtualWidth, _virtualHeight;
    private double _time;
    private double _relaxAccum;
    private double _density = 1.0;
    private double _speed = 1.0;
    private double _windStrength = 1.0;
    private bool _driftsEnabled = true;
    private double _maxDriftSetting = 36;
    private double _quality = 1.0;
    private double _qualityCap = 1.0;
    private double _avgWorkMs = 1.0;
    private int _workSamples;

    public bool FastMode;
    public bool OverWindows;

    private static readonly LinearGradientBrush DriftBrush = CreateDriftBrush();
    private static readonly SolidColorBrush DriftShadowBrush = MakeBrush(System.Windows.Media.Color.FromArgb(34, 145, 180, 225));
    private static readonly SolidColorBrush SparkleBrush = MakeBrush(System.Windows.Media.Color.FromArgb(150, 255, 255, 255));
    private static readonly SolidColorBrush MistBrush = MakeBrush(System.Windows.Media.Color.FromArgb(65, 222, 240, 255));
    private static readonly SolidColorBrush HaloBrush = MakeBrush(System.Windows.Media.Color.FromArgb(24, 195, 220, 255));
    // Тонкая холодная каёмка, чтобы белые снежинки были видны и на светлых обоях.
    private static readonly SolidColorBrush FlakeRimBrush = MakeBrush(System.Windows.Media.Color.FromArgb(75, 105, 150, 205));
    private static readonly SolidColorBrush[] FlakeBrushes = CreateFlakeBrushes();

    public SnowEngine()
    {
        _virtualWidth = 1920;
        _virtualHeight = 1080;
    }

    public void SetDensity(double v) => _density = Math.Clamp(v, 0.4, 1.8);
    public void SetSpeed(double v) => _speed = Math.Clamp(v, 0.4, 1.8);
    public void SetWind(double v) => _windStrength = Math.Clamp(v, 0.0, 2.0);
    public void SetDriftsEnabled(bool v) => _driftsEnabled = v;
    public void SetMaxDriftHeight(double v)
    {
        _maxDriftSetting = Math.Clamp(v, 8, 45);
        foreach (var s in _surfaces.Values)
        {
            s.MaxSnow = SurfaceCap(s);
            for (int i = 0; i < s.H.Length; i++)
                if (s.H[i] > CapAt(s, i)) s.H[i] = CapAt(s, i);
        }
    }
    public void SetQualityCap(double cap) => _qualityCap = Math.Clamp(cap, 0.35, 1.0);

    public void ResetSnow()
    {
        foreach (var s in _surfaces.Values)
        {
            Array.Clear(s.H);
            s.Heat = 0;
        }
        _mistCount = 0;
    }

    public void Resize(double left, double top, double width, double height)
    {
        _virtualLeft = left;
        _virtualTop = top;
        _virtualWidth = Math.Max(100, width);
        _virtualHeight = Math.Max(100, height);
    }

    public void TrackLoad(double workMs)
    {
        _avgWorkMs = _avgWorkMs * 0.92 + Math.Min(workMs, 100) * 0.08;
        if (++_workSamples < 60) return;
        _workSamples = 0;
        if (_avgWorkMs > 5.5 && _quality > 0.35)
            _quality = Math.Max(0.35, _quality - 0.08);
        else if (_avgWorkMs < 2.5 && _quality < _qualityCap)
            _quality = Math.Min(_qualityCap, _quality + 0.05);
    }

    /// <summary>Мгновенный сдвиг окна из WinEvent: сугроб не отстаёт.</summary>
    public void MoveSurfaceNow(IntPtr hwnd, double x, double y, double width, double height)
    {
        if (!_surfaces.TryGetValue(hwnd, out var s)) return;
        double dt = s.HasLast ? Math.Clamp(_time - s.LastMoveTime, 0.016, 0.1) : 0;
        double dx = s.HasLast ? x - s.LastX : 0;
        double dy = s.HasLast ? y - s.LastY : 0;

        s.X = x;
        s.Y = y;
        s.Width = width;
        s.Height = height;
        s.MaxSnow = SurfaceCap(s);
        if (s.NeedsResize(width)) s.ResizeColumns(width, s.Seed);

        if ((Math.Abs(dx) > 0.1 || Math.Abs(dy) > 0.1) && dt > 0)
        {
            double velocity = Math.Sqrt(dx * dx + dy * dy) / dt;
            if (velocity > 18)
                s.Heat = Math.Min(1.0, s.Heat + Math.Clamp(velocity / 850.0, 0.05, 1.0) * dt * 2.2);
        }
        s.LastX = x;
        s.LastY = y;
        s.LastMoveTime = _time;
        s.HasLast = true;
    }

    /// <summary>Клик по окну: сугроб на мгновение пушисто вздувается облачком пыли.</summary>
    public void PuffWindow(IntPtr hwnd)
    {
        if (!_surfaces.TryGetValue(hwnd, out var s)) return;
        double wind = CurrentWind();
        int bursts = 0;
        for (int i = 0; i < s.H.Length && bursts < 20; i += 2)
        {
            if (s.H[i] < 1.0f) continue;
            float cap = CapAt(s, i);
            s.H[i] = Math.Min(cap * 1.12f, s.H[i] * (1.22f + (float)_rng.NextDouble() * 0.2f));
            SpawnMist(s.X + (i + 0.5) * ColumnWidth, s.Y - s.H[i], wind, 0.8);
            bursts++;
        }
    }

    public void Update(double dt, IReadOnlyList<WindowInfo> windows, bool paused)
    {
        _time += dt;
        double wind = CurrentWind();
        // Список окон и z-порядок обновляются даже на паузе,
        // чтобы сугроб никогда не просвечивал через перекрывающие окна.
        SyncSurfaces(windows);

        if (paused)
        {
            FadeSnow(dt);
            UpdateMist(dt, wind);
            return;
        }

        if (!FastMode)
        {
            _relaxAccum += dt;
            if (_relaxAccum >= 0.18)
            {
                Relax(_relaxAccum);
                _relaxAccum = 0;
            }
        }

        ApplyHeat(dt, wind);
        UpdateMist(dt, wind);
        EnsureFlakeCount();
        UpdateFlakes(dt, wind);
    }

    private double CurrentWind() => _windStrength * (
          Math.Sin(_time * 0.14) * 8
        + Math.Sin(_time * 0.05) * 5
        + Math.Sin(_time * 0.019) * 3);

    private double SurfaceCap(Surface s) => Math.Min(_maxDriftSetting, Math.Max(8, s.Width * 0.14));

    /// <summary>Мягкий купол: центр выше, края ниже, без плоской «крышки».</summary>
    private static float CapAt(Surface s, int i)
    {
        double u = (i + 0.5) / s.H.Length;
        double dome = Math.Pow(Math.Sin(Math.PI * u), 0.5);
        double shape = 0.28 + 0.72 * dome;
        double noise = 0.86 + 0.28 * (0.5 + 0.5 * Math.Sin(i * 0.19 + s.Seed * 2.1));
        return Math.Max(1.5f, (float)(s.MaxSnow * shape * noise));
    }

    private Surface GetOrCreate(IntPtr hwnd)
    {
        if (!_surfaces.TryGetValue(hwnd, out var s))
        {
            s = new Surface
            {
                Hwnd = hwnd,
                Seed = ((hwnd.ToInt64() * 0.000013 + _surfaces.Count * 1.73) % 100.0 + 100.0) % 100.0
            };
            s.MaxSnow = SurfaceCap(s);
            _surfaces[hwnd] = s;
        }
        return s;
    }

    private void SyncSurfaces(IReadOnlyList<WindowInfo> windows)
    {
        _active.Clear();
        _seen.Clear();

        foreach (var w in windows)
        {
            var s = GetOrCreate(w.Hwnd);
            // Windows переиспользует HWND закрытых окон: если сменились процесс или класс —
            // это уже другое окно, и чужой сугроб переносить на него нельзя.
            if (s.Pid != w.Pid || s.ClassName != w.ClassName)
            {
                Array.Clear(s.H);
                s.Heat = 0;
                s.Pid = w.Pid;
                s.ClassName = w.ClassName;
            }
            s.Z = w.Z;
            s.X = w.X;
            s.Y = w.Y;
            s.Width = w.Width;
            s.Height = w.Height;
            s.MaxSnow = SurfaceCap(s);
            if (s.NeedsResize(w.Width)) s.ResizeColumns(w.Width, s.Seed);
            if (!s.HasLast)
            {
                s.LastX = w.X;
                s.LastY = w.Y;
                s.LastMoveTime = _time;
                s.HasLast = true;
            }
            _active.Add(s);
            _seen.Add(w.Hwnd);
        }

        _removeKeys.Clear();
        foreach (var key in _surfaces.Keys)
            if (!_seen.Contains(key)) _removeKeys.Add(key);
        foreach (var key in _removeKeys)
            _surfaces.Remove(key);

        _active.Sort(static (a, b) => a.Y.CompareTo(b.Y));
    }

    /// <summary>На паузе снег не замирает, а мягко и постепенно тает и уходит.</summary>
    private void FadeSnow(double dt)
    {
        double keep = Math.Exp(-1.8 * dt);
        for (int si = 0; si < _active.Count; si++)
        {
            var h = _active[si].H;
            for (int i = 0; i < h.Length; i++)
                if (h[i] > 0) h[i] = h[i] * (float)keep < 0.15f ? 0 : h[i] * (float)keep;
        }
        _flakeCount = Math.Max(0, _flakeCount - (int)Math.Ceiling(110 * dt));
    }

    private void ApplyHeat(double dt, double wind)
    {
        for (int si = 0; si < _active.Count; si++)
        {
            var s = _active[si];
            if (s.Heat <= 0) continue;

            s.Heat *= Math.Exp(-0.75 * dt);
            if (s.Heat < 0.004) { s.Heat = 0; continue; }
            if (!_driftsEnabled) continue;

            double baseMelt = s.Heat * 7.5 * dt;
            var h = s.H;
            int n = h.Length;
            for (int i = 0; i < n; i++)
            {
                if (h[i] <= 0) continue;
                double edge = 1.0 + 0.45 * Math.Clamp(1.0 - Math.Min(i + 1, n - i) / 8.0, 0, 1);
                double melt = baseMelt * edge * (0.75 + 0.5 * s.Lump[i]);
                h[i] = Math.Max(0f, h[i] - (float)melt);
            }

            s.MistAccum += s.Heat * dt * 20;
            int budget = Math.Min(3, (int)s.MistAccum);
            s.MistAccum -= budget;
            for (int b = 0; b < budget; b++)
            {
                int col = -1;
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    int c = _rng.Next(n);
                    if (h[c] > 1.2f) { col = c; break; }
                }
                if (col < 0) break;
                SpawnMist(s.X + (col + 0.5) * ColumnWidth, s.Y - h[col], wind, s.Heat);
            }
        }
    }

    private void SpawnMist(double x, double y, double wind, double heat)
    {
        if (_mistCount >= MaxMist) return;
        ref Mist m = ref _mist[_mistCount++];
        m.X = x + (_rng.NextDouble() - 0.5) * 3;
        m.Y = y - 1;
        m.R = 1.8 + _rng.NextDouble() * 2.8;
        m.Alpha = 0.38 + 0.42 * heat;
        m.Vx = wind * 0.45 + (_rng.NextDouble() - 0.5) * 10;
        m.Vy = -(5 + _rng.NextDouble() * 11);
    }

    private void UpdateMist(double dt, double wind)
    {
        for (int i = 0; i < _mistCount; )
        {
            ref Mist m = ref _mist[i];
            m.X += (m.Vx + wind * 0.3) * dt;
            m.Y += m.Vy * dt;
            m.R += 4.5 * dt;
            m.Alpha -= 0.42 * dt;
            if (m.Alpha <= 0)
            {
                _mist[i] = _mist[--_mistCount];
                continue;
            }
            i++;
        }
    }

    private void Relax(double dt)
    {
        for (int si = 0; si < _active.Count; si++)
        {
            var s = _active[si];
            var h = s.H;
            var lump = s.Lump;
            int n = h.Length;
            if (n < 2) continue;

            double heat = s.Heat;
            double slopeLimit = 3.4 * (1.0 - 0.5 * heat);
            double probability = 0.45 + 0.45 * heat;
            double transfer = 0.22 + 0.12 * heat;

            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < n - 1; i++)
                {
                    float capA = CapAt(s, i), capB = CapAt(s, i + 1);
                    double limit = slopeLimit * 0.5 * (lump[i] + lump[i + 1]);
                    if (_rng.NextDouble() <= probability)
                    {
                        double diff = h[i] - h[i + 1];
                        if (diff > limit)
                        {
                            float m = (float)Math.Min(capB - h[i + 1], (diff - limit) * transfer);
                            if (m > 0) { h[i] -= m; h[i + 1] += m; }
                        }
                        else if (diff < -limit)
                        {
                            float m = (float)Math.Min(capA - h[i], (-diff - limit) * transfer);
                            if (m > 0) { h[i] += m; h[i + 1] -= m; }
                        }
                    }
                    if (h[i] > capA) h[i] = capA;
                }
                if (h[n - 1] > CapAt(s, n - 1)) h[n - 1] = CapAt(s, n - 1);
            }

            float keep = (float)(_driftsEnabled ? Math.Max(0.9, 1.0 - 0.00055 * dt) : Math.Pow(0.80, dt));
            for (int i = 0; i < n; i++)
                if (h[i] > 0) h[i] = Math.Max(0f, h[i] * keep);
        }
    }

    private void EnsureFlakeCount()
    {
        int target = (int)Math.Clamp(
            _virtualWidth * _virtualHeight / 7000.0 * _density * _quality * _qualityCap, 50, MaxFlakes);
        while (_flakeCount < target)
            SpawnFlake(ref _flakes[_flakeCount++], true);
        if (_flakeCount > target)
            _flakeCount = target;
    }

    private void SpawnFlake(ref Flake f, bool fromTop)
    {
        f.X = _virtualLeft + _rng.NextDouble() * _virtualWidth;
        f.Y = fromTop ? _virtualTop - 4 - _rng.NextDouble() * 45 : _virtualTop + _rng.NextDouble() * _virtualHeight;
        f.R = 1.3 + _rng.NextDouble() * 1.7;
        f.Vy = 18 + f.R * 12 + _rng.NextDouble() * 6;
        f.SwayAmp = 2 + _rng.NextDouble() * 5;
        f.SwayFreq = 0.4 + _rng.NextDouble() * 0.4;
        f.Phase = _rng.NextDouble() * Math.PI * 2;
        f.Opacity = 0.72 + _rng.NextDouble() * 0.28;
    }

    private void UpdateFlakes(double dt, double wind)
    {
        double bottomLimit = _virtualTop + _virtualHeight + 12;

        for (int i = 0; i < _flakeCount; i++)
        {
            ref Flake f = ref _flakes[i];
            double prevY = f.Y;
            f.X += (wind + Math.Sin(_time * f.SwayFreq + f.Phase) * f.SwayAmp) * dt;
            f.Y += f.Vy * _speed * dt;

            if (f.X < _virtualLeft - 20) f.X = _virtualLeft + _virtualWidth + 10;
            else if (f.X > _virtualLeft + _virtualWidth + 20) f.X = _virtualLeft - 10;

            bool landed = false;
            if (f.Y <= bottomLimit)
            {
                Surface? hit = null;
                double hitTop = double.MaxValue;
                for (int si = 0; si < _active.Count; si++)
                {
                    var s = _active[si];
                    if (f.X < s.X || f.X >= s.X + s.Width) continue;
                    int col = Math.Clamp((int)((f.X - s.X) / ColumnWidth), 0, s.H.Length - 1);
                    double top = s.Y - s.H[col];
                    if (IsOccluded(s, f.X, top)) continue;
                    if (prevY <= top + 1.5 && f.Y >= top && top < hitTop)
                    {
                        hitTop = top;
                        hit = s;
                    }
                }
                if (hit != null)
                {
                    if (_driftsEnabled)
                    {
                        int col = (int)((f.X - hit.X) / ColumnWidth) + (wind > 3 ? 1 : wind < -3 ? -1 : 0);
                        float added = Deposit(hit, col, 4.2 + f.R * 0.6);
                        // На насыщенном сугробе снежинка незаметно растворяется лёгким паром.
                        if (added < 0.12f && _rng.NextDouble() < 0.3)
                            SpawnMist(f.X, hitTop, wind, 0.18);
                    }
                    landed = true;
                }
            }

            // Нижняя часть экрана не трогаем: просто перезапускаем снежинку сверху.
            if (landed || f.Y > bottomLimit)
                SpawnFlake(ref f, true);
        }
    }

    /// <summary>Узкое осаждение: сначала маленький локальный бугорок, а не тонкая полоса.</summary>
    private float Deposit(Surface s, int center, double volume, int depth = 0)
    {
        double[] kernel = { 0.0, 0.28, 0.44, 0.28, 0.0 };
        float added = 0;
        float overflow = 0;
        for (int k = -2; k <= 2; k++)
        {
            int col = center + k;
            if (col < 0 || col >= s.H.Length) continue;
            float cap = CapAt(s, col);
            float room = cap - s.H[col];
            float want = (float)(volume * kernel[k + 2] * s.Lump[col]);
            if (want <= 0) continue;
            if (room <= 0.1f) { overflow += want * 0.6f; continue; }
            float ease = (float)(0.35 + 0.65 * Math.Clamp(room / Math.Max(4, cap), 0, 1));
            float take = Math.Min(room, want * ease);
            s.H[col] += take;
            added += take;
            overflow += (want - take) * 0.5f;
        }

        if (depth < 2 && overflow > 0.5f)
        {
            int left = Math.Max(0, center - 5);
            int right = Math.Min(s.H.Length - 1, center + 5);
            if (s.H[left] < CapAt(s, left) - 0.5f)
                added += Deposit(s, left, overflow * 0.45, depth + 1);
            if (s.H[right] < CapAt(s, right) - 0.5f)
                added += Deposit(s, right, overflow * 0.45, depth + 1);
        }
        return added;
    }

    private bool IsInsideWindow(double x, double y)
    {
        if (OverWindows) return false;
        for (int i = 0; i < _active.Count; i++)
        {
            var s = _active[i];
            if (y <= s.Y + 1 || y >= s.Y + s.Height) continue;
            if (x >= s.X && x <= s.X + s.Width) return true;
        }
        return false;
    }

    /// <summary>True, если точка закрыта окном, лежащим выше в z-порядке.</summary>
    private bool IsOccluded(Surface s, double x, double y)
    {
        if (OverWindows) return false;
        for (int i = 0; i < _active.Count; i++)
        {
            var other = _active[i];
            if (other.Z >= s.Z) continue;
            if (x >= other.X && x <= other.X + other.Width &&
                y >= other.Y && y <= other.Y + other.Height)
                return true;
        }
        return false;
    }

    private static double DisplayHeight(Surface s, int i, int start, int end)
    {
        float h = s.H[i];
        if (h < 0.25f) return 0;
        double taper = Math.Clamp(Math.Min(i - start + 0.5, end - i + 0.5) / 2.0, 0, 1);
        double micro = Math.Sin(i * 0.85 + s.Seed * 2.3) * 0.4 * Math.Clamp(h / 4.0, 0, 1);
        return Math.Max(0, h * taper + micro);
    }

    public void Render(DrawingContext dc)
    {
        if (_driftsEnabled)
        {
            for (int si = 0; si < _active.Count; si++)
            {
                var s = _active[si];
                var h = s.H;
                int n = h.Length;
                if (n == 0) continue;

                // Участки, где есть снег и где он не закрыт окнами, лежащими выше по z-порядку.
                int pos = 0;
                while (pos < n)
                {
                    if (h[pos] <= 1.0f ||
                        IsOccluded(s, s.X + (pos + 0.5) * ColumnWidth, s.Y - h[pos] * 0.5))
                    {
                        pos++;
                        continue;
                    }
                    int first = pos;
                    while (pos < n && h[pos] > 1.0f &&
                           !IsOccluded(s, s.X + (pos + 0.5) * ColumnWidth, s.Y - h[pos] * 0.5))
                        pos++;
                    int last = pos - 1;

                    int start = Math.Max(0, first - 1);
                    int end = Math.Min(n - 1, last + 1);
                    int span = end - start;
                    int step = FastMode ? 3 : (span > 110 ? 2 : 1);
                    double leftX = s.X + start * ColumnWidth;
                    double rightX = s.X + (end + 1) * ColumnWidth;

                    var geo = new StreamGeometry();
                    using (var ctx = geo.Open())
                    {
                        ctx.BeginFigure(new Point(leftX, s.Y + 0.5), true, true);
                        for (int i = start; i <= end; i += step)
                            ctx.LineTo(new Point(s.X + (i + 0.5) * ColumnWidth, s.Y - DisplayHeight(s, i, start, end)), true, false);
                        ctx.LineTo(new Point(s.X + (end + 0.5) * ColumnWidth, s.Y - DisplayHeight(s, end, start, end)), true, false);
                        ctx.LineTo(new Point(rightX, s.Y + 0.5), true, false);
                    }
                    geo.Freeze();

                    if (!FastMode)
                    {
                        var shadow = new StreamGeometry();
                        using (var ctx = shadow.Open())
                        {
                            ctx.BeginFigure(new Point(leftX, s.Y + 3), true, true);
                            for (int i = start; i <= end; i += step)
                                ctx.LineTo(new Point(s.X + (i + 0.5) * ColumnWidth,
                                    s.Y + 2 - DisplayHeight(s, i, start, end) * 0.92), true, false);
                            ctx.LineTo(new Point(rightX, s.Y + 3), true, false);
                        }
                        shadow.Freeze();
                        dc.DrawGeometry(DriftShadowBrush, null, shadow);
                    }

                    dc.DrawGeometry(DriftBrush, null, geo);

                    if (!FastMode)
                    {
                        for (int i = start + 4; i < end - 3; i += 13)
                        {
                            if (h[i] < 3.0f) continue;
                            double twinkle = 0.5 + 0.5 * Math.Sin(_time * 1.5 + i * 0.65);
                            if (twinkle < 0.6) continue;
                            dc.DrawEllipse(SparkleBrush, null,
                                new Point(s.X + (i + 0.5) * ColumnWidth, s.Y - DisplayHeight(s, i, start, end) + 1.2), 0.8, 0.8);
                        }
                    }
                }
            }
        }

        for (int i = 0; i < _mistCount; i++)
        {
            var m = _mist[i];
            dc.DrawEllipse(MistBrush, null, new Point(m.X, m.Y), m.R, m.R * 0.9);
        }

        bool halos = !FastMode && _quality > 0.6;
        for (int i = 0; i < _flakeCount; i++)
        {
            var f = _flakes[i];
            if (IsInsideWindow(f.X, f.Y)) continue;

            var p = new Point(f.X, f.Y);
            if (_quality > 0.45)
                dc.DrawEllipse(FlakeRimBrush, null, p, f.R * 1.35, f.R * 1.35);
            if (halos && f.R > 2.05)
                dc.DrawEllipse(HaloBrush, null, p, f.R * 2.2, f.R * 2.2);

            int b = Math.Clamp((int)(f.Opacity * FlakeBrushes.Length), 0, FlakeBrushes.Length - 1);
            dc.DrawEllipse(FlakeBrushes[b], null, p, f.R, f.R);
        }
    }

    private static LinearGradientBrush CreateDriftBrush()
    {
        var b = new LinearGradientBrush(
            System.Windows.Media.Color.FromArgb(248, 252, 254, 255),
            System.Windows.Media.Color.FromArgb(232, 225, 240, 252),
            new Point(0, 0), new Point(0, 1));
        b.Freeze();
        return b;
    }

    private static SolidColorBrush MakeBrush(System.Windows.Media.Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    private static SolidColorBrush[] CreateFlakeBrushes()
    {
        var arr = new SolidColorBrush[8];
        for (int i = 0; i < arr.Length; i++)
            arr[i] = MakeBrush(System.Windows.Media.Color.FromArgb((byte)(155 + i * 14), 255, 255, 255));
        return arr;
    }

    public string Diagnostic()
    {
        int drifts = 0;
        foreach (var s in _active) drifts += s.H.Length;
        return $"virtual=({_virtualLeft},{_virtualTop},{_virtualWidth},{_virtualHeight}) " +
               $"surfaces={_active.Count} flakes={_flakeCount}/{_flakes.Length} mist={_mistCount} " +
               $"quality={_quality:F2} cap={_qualityCap:F2} fast={FastMode} over={OverWindows} " +
               $"density={_density:F2} speed={_speed:F2} wind={_windStrength:F2} drifts={_driftsEnabled} cols={drifts}";
    }
}
