using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms;

namespace nin9;

internal enum DriverState { Missing, NeedsRestart, Ready, Leaving }

// Raw Accel by a1xd does the real work, we write its settings file and run its writer.
// everything is off by default in there and only the IN9 gets switched on
internal static class RawAccel
{
    public const string Url = "https://github.com/RawAccelOfficial/rawaccel";
    public const string RuntimeUrl = "https://aka.ms/vs/17/release/vc_redist.x64.exe";
    private const string Device = @"HID\\VID_1D57&PID_FA65&MI_01";

    private static readonly string Dir = Path.Combine(AppContext.BaseDirectory, "RawAccel");
    // private static readonly string SettingsPath = Path.Combine(ConfigStore.Dir, "rawaccel.json");

    // NIN9 and NUP9 both use this one, the driver only holds one set for the whole pc
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmolRawAccel", "settings.json");

    public static string? LastError { get; private set; }

    public static DriverState State
    {
        get
        {
            bool file = File.Exists(Path.Combine(Environment.SystemDirectory, @"drivers\rawaccel.sys"));
            bool live = Loaded();
            return file ? live ? DriverState.Ready : DriverState.NeedsRestart : live ? DriverState.Leaving : DriverState.Missing;
        }
    }

    public static bool HasRuntime => File.Exists(Path.Combine(Environment.SystemDirectory, "msvcp140.dll"))
        && File.Exists(Path.Combine(Environment.SystemDirectory, "vcruntime140_1.dll"));

    // natural has no smooth setting, its decay rate does the same job
    private static double Decay(MouseConfig c) => 0.3 * Math.Pow(0.01, c.AccelSmooth / 100.0);

    // how much faster the pointer goes at a hand speed in inches a second. same maths as
    // accel-jump.hpp and accel-natural.hpp with gain off
    public static double Boost(MouseConfig c, double x)
    {
        double start = c.AccelStart, extra = c.AccelMax / 100.0 - 1;
        if (c.AccelCurve == 0)
        {
            double width = c.AccelSmooth / 100.0 * start;
            if (width < 1) return x < start ? 1 : 1 + extra;
            return 1 + extra / (1 + Math.Exp(2 * Math.PI / width * (start - x)));
        }
        if (x <= start) return 1;
        double past = start - x;
        return 1 + extra * (1 - (start - Math.Exp(Decay(c) / extra * past) * past) / x);
    }

    // raw input comes after the driver, so take its boost back off
    public static double HandSpeed(MouseConfig c, double got)
    {
        double lo = got / (c.AccelMax / 100.0), hi = got;
        for (int i = 0; i < 20; i++)
        {
            double mid = (lo + hi) / 2;
            if (mid * Boost(c, mid) < got) lo = mid;
            else hi = mid;
        }
        return hi;
    }

    // how much of the boost is on, 0 to 1. natural never quite gets to its max, so its
    // measured against what it does at 100 in/s
    public static double Share(MouseConfig c, double hand) => (Boost(c, hand) - 1) / (Boost(c, Math.Max(100, hand)) - 1);

    public static string Settings(MouseConfig c)
    {
        string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
        double dpi = c.ActiveLevel.Value;
        string mode = !c.AccelOn ? "noaccel" : c.AccelCurve == 0 ? "jump" : "natural";
        string curve = $$"""
            {
                    "mode": "{{mode}}", "Gain / Velocity": false, "inputOffset": {{(c.AccelCurve == 0 ? 0 : c.AccelStart)}}, "outputOffset": 0,
                    "acceleration": 0.005, "decayRate": {{N(Decay(c))}}, "gamma": 1, "motivity": 1.5, "exponentClassic": 2, "scale": 1,
                    "exponentPower": 0.05, "limit": {{N(c.AccelMax / 100.0)}}, "syncSpeed": 5, "smooth": {{N(c.AccelSmooth / 100.0)}},
                    "Cap / Jump": { "x": {{c.AccelStart}}, "y": {{N(c.AccelMax / 100.0)}} }, "Cap mode": "output", "data": []
                  }
            """;

        // output dpi = mouse dpi cancels its 1000 dpi scaling, so slow moves feel the same as without it
        string device = $$"""

                {
                  "name": "Inphic IN9", "profile": "nin9", "id": "{{Device}}",
                  "config": {
                    "disable": false, "Use constant time interval based on polling rate": false,
                    "DPI (normalizes input speed unit: counts/ms -> in/s)": {{N(dpi)}},
                    "Polling rate Hz (keep at 0 for automatic adjustment)": 0
                  }
                }

            """;
        return $$"""
            {
              "version": "1.7.0",
              "defaultDeviceConfig": {
                "disable": true, "Use constant time interval based on polling rate": false,
                "DPI (normalizes input speed unit: counts/ms -> in/s)": 0,
                "Polling rate Hz (keep at 0 for automatic adjustment)": 0
              },
              "profiles": [
                {
                  "name": "nin9",
                  "Stretches domain for horizontal vs vertical inputs": { "x": 1, "y": 1 },
                  "Stretches accel range for horizontal vs vertical inputs": { "x": 1, "y": 1 },
                  "Whole or horizontal accel parameters": {{curve}},
                  "Vertical accel parameters": {{curve}},
                  "Input speed calculation parameters": {
                    "Whole/combined accel (set false for 'by component' mode)": true, "lpNorm": 2,
                    "Time in ms after which an input is weighted at half its original value.": 3,
                    "Time in ms after which scale is weighted at half its original value.": 0,
                    "Time in ms after which an output is weighted at half its original value.": 0
                  },
                  "Output DPI": {{N(dpi)}},
                  "Y/X output DPI ratio (vertical sens multiplier)": 1,
                  "L/R output DPI ratio (left sens multiplier)": 1,
                  "U/D output DPI ratio (up sens multiplier)": 1,
                  "Degrees of rotation": 0, "Degrees of angle snapping": 0, "Input Speed Cap": 0
                }
              ],
              "devices": [{{(c.AccelOn ? device : "")}}]
            }
            """;
    }

    // ours, plus whatever the other mouse's app put in there
    public static string Merge(string ours, string? shared)
    {
        if (shared == null) return ours;
        var mine = JsonNode.Parse(ours)!;
        try
        {
            var all = JsonNode.Parse(shared);
            foreach (var (list, key) in new[] { ("profiles", "name"), ("devices", "profile") })
            {
                foreach (var item in all?[list]?.AsArray() ?? [])
                {
                    if ((string?)item?[key] != "nin9") mine[list]!.AsArray().Add(item?.DeepClone());
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            Log.Error("shared acceleration file", ex);
            return ours;
        }
        return mine.ToJsonString();
    }

    // takes a second or so, the driver waits on purpose
    public static bool Push(string settings)
    {
        using var turn = new Mutex(false, @"Local\SmolRawAccel");
        try
        {
            turn.WaitOne();
        }
        catch (AbandonedMutexException)
        {
            // the other app died holding it, its ours now
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, Merge(settings, File.Exists(SettingsPath) ? File.ReadAllText(SettingsPath) : null));
            var start = new ProcessStartInfo(Path.Combine(Dir, "writer.exe")) { WorkingDirectory = Dir, UseShellExecute = false };
            start.ArgumentList.Add(SettingsPath);
            using var p = Process.Start(start)!;

            // it only hangs around when its showing an error box
            bool done = p.WaitForExit(15000);
            if (!done) p.Kill();
            LastError = done && p.ExitCode == 0 ? null : "Raw Accel didn't take the settings";
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
        finally
        {
            turn.ReleaseMutex();
        }
        Log.Write(LastError == null ? "acceleration sent" : $"acceleration failed: {LastError}");
        return LastError == null;
    }

    // their own console programs, windows asks for admin
    public static void RunSetup(bool install)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Dir, install ? "installer.exe" : "uninstaller.exe")) { WorkingDirectory = Dir, UseShellExecute = true });
            Log.Write(install ? "driver installer started" : "driver remover started");
        }
        catch (Exception ex)
        {
            Log.Error("driver setup", ex);
        }
    }

    public static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    private static bool Loaded()
    {
        var h = CreateFileW(@"\\.\rawaccel", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (h == new IntPtr(-1)) return false;
        CloseHandle(h);
        return true;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint create, uint flags, IntPtr template);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr h);
}

// hand speed off raw input, IN9 only. one for the whole app, windows only lets a process
// have one listener
internal sealed class SpeedMeter : NativeWindow, IDisposable
{
    private readonly Dictionary<IntPtr, bool> _ours = new();
    private double _counts;
    private long _since = Stopwatch.GetTimestamp();
    private double _burst;
    private long _burstSince;
    private bool _graph;
    private bool _buzz;
    private bool _test;

    public SpeedMeter() => CreateHandle(new CreateParams());

    // counts a second, about every 10 ms while its moving
    public event Action<double>? Moved;

    public RateProbe Probe { get; } = new();

    public void ForGraph(bool on) => Listen(on, _buzz, _test);
    public void ForBuzz(bool on) => Listen(_graph, on, _test);
    public void ForTest(bool on) => Listen(_graph, _buzz, on);

    private void Listen(bool graph, bool buzz, bool test)
    {
        bool was = _graph || _buzz || _test, on = graph || buzz || test;
        (_graph, _buzz, _test) = (graph, buzz, test);
        if (was == on) return;

        // 0x100 = in the background too, games have the focus
        var d = new RawDevice { Page = 1, Usage = 2, Flags = on ? 0x100u : 1u, Target = on ? Handle : IntPtr.Zero };
        RegisterRawInputDevices(ref d, 1, Marshal.SizeOf<RawDevice>());
    }

    public void Dispose()
    {
        Listen(false, false, false);
        DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x00FF) Take(m.LParam);
        base.WndProc(ref m);
    }

    private unsafe void Take(IntPtr input)
    {
        byte* b = stackalloc byte[64];
        int size = 64;
        if (GetRawInputData(input, 0x10000003, b, ref size, 24) < 48 || *(int*)b != 0) return;

        var dev = *(IntPtr*)(b + 8);
        if (_test && (*(int*)(b + 36) | *(int*)(b + 40)) != 0) Probe.Add(dev, GetMessageTime());
        if (!_ours.TryGetValue(dev, out bool ours))
        {
            char* name = stackalloc char[300];
            int n = 300;
            ours = GetRawInputDeviceInfoW(dev, 0x20000007, name, ref n) > 0 && new string(name).Contains("VID_1D57&PID_FA65", StringComparison.OrdinalIgnoreCase);
            _ours[dev] = ours;
        }
        if (ours) Add(Math.Sqrt(Math.Pow(*(int*)(b + 36), 2) + Math.Pow(*(int*)(b + 40), 2)), Stopwatch.GetTimestamp());
    }

    private void Add(double counts, long now)
    {
        _counts += counts;
        double ms = Stopwatch.GetElapsedTime(_burstSince, now).TotalMilliseconds;
        if (ms > 40)
        {
            // it was sitting still, start over
            (_burst, _burstSince) = (0, now);
            return;
        }
        _burst += counts;
        if (ms < 10) return;
        double speed = _burst * 1000 / ms;
        (_burst, _burstSince) = (0, now);
        Moved?.Invoke(speed);
    }

    // inches a second since the last call
    public double Read(int dpi)
    {
        long now = Stopwatch.GetTimestamp();
        double speed = _counts / dpi / Stopwatch.GetElapsedTime(_since, now).TotalSeconds;
        _counts = 0;
        _since = now;
        return speed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawDevice
    {
        public ushort Page;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [DllImport("user32.dll")]
    private static extern int GetMessageTime();

    [DllImport("user32.dll")]
    private static extern bool RegisterRawInputDevices(ref RawDevice d, int count, int size);

    [DllImport("user32.dll")]
    private static extern unsafe int GetRawInputData(IntPtr input, uint command, byte* data, ref int size, int header);

    [DllImport("user32.dll")]
    private static extern unsafe int GetRawInputDeviceInfoW(IntPtr device, uint command, char* data, ref int size);
}

// hand speed along the bottom, multiplier up the side, dot is the mouse right now
internal sealed class CurveGraph : DarkControl
{
    private const double MaxSpeed = 100;

    private MouseConfig _c = new();
    private double _speed;

    public CurveGraph(int width, int height)
    {
        BackColor = Dark.Card;
        SetStyle(ControlStyles.Selectable, false);
        Size = Styled.Z(width, height);
    }

    public void Show(MouseConfig c)
    {
        _c = c;
        Invalidate();
    }

    public void SetSpeed(double speed)
    {
        // drops off slowly so a flick can be read
        double next = Math.Max(speed, _speed * 0.93);
        if (next < 0.3) next = 0;
        if (next == _speed) return;
        _speed = next;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var f = Dark.F.Small;
        Dark.Box(g, ClientRectangle, Styled.S(6), Dark.Bg, Dark.Edge);

        var plot = Rectangle.FromLTRB(Styled.S(38), Styled.S(14), Width - Styled.S(14), Height - Styled.S(26));
        double top = Math.Max(2, Math.Ceiling(_c.AccelMax / 100.0));
        float X(double v) => plot.X + (float)(v / MaxSpeed * plot.Width);
        float Y(double v) => plot.Bottom - (float)((v - 1) / (top - 1) * plot.Height);

        using var grid = new Pen(Dark.Line);
        for (int m = 1; m <= top; m++)
        {
            g.DrawLine(grid, plot.X, Y(m), plot.Right, Y(m));
            TextRenderer.DrawText(g, $"{m}x", f, new Rectangle(0, (int)Y(m) - f.Height, plot.X - Styled.S(6), f.Height * 2), Dark.Dim, Dark.One | TextFormatFlags.Right);
        }
        for (int v = 0; v <= 100; v += 25)
        {
            g.DrawLine(grid, X(v), plot.Y, X(v), plot.Bottom);
            string t = v == 100 ? "100 in/s" : $"{v}";
            int w = TextRenderer.MeasureText(g, t, f, Size.Empty, TextFormatFlags.NoPadding).Width + Styled.S(10);
            int left = v == 100 ? Width - Styled.S(6) - w : (int)X(v) - w / 2;
            TextRenderer.DrawText(g, t, f, new Rectangle(left, plot.Bottom + Styled.S(4), w, f.Height), Dark.Dim, Dark.One | TextFormatFlags.HorizontalCenter);
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        var pts = new PointF[201];
        for (int i = 0; i < pts.Length; i++)
        {
            double v = i / 200.0 * MaxSpeed;
            pts[i] = new PointF(X(v), Y(RawAccel.Boost(_c, v)));
        }
        var ink = _c.AccelOn ? Dark.Accent : Dark.Dim;
        using var line = new Pen(ink, Math.Max(1.5f, Styled.Scale * 2f)) { LineJoin = LineJoin.Round };
        g.DrawLines(line, pts);

        if (_speed <= 0) return;
        double at = Math.Min(_speed, MaxSpeed);
        float r = Styled.S(5);
        using var dot = new SolidBrush(Dark.Text);
        g.FillEllipse(dot, X(at) - r, Y(RawAccel.Boost(_c, at)) - r, r * 2, r * 2);
        var tag = new Rectangle(plot.X + Styled.S(8), plot.Y + Styled.S(4), plot.Width, f.Height);
        TextRenderer.DrawText(g, $"{_speed:0} in/s", f, tag, Dark.Text, Dark.One);
    }
}
