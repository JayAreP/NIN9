using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace nin9;

// counts reports from whatever pointing device is moving. goes by the time windows stamped
// on each one, so a slow repaint on our side doesnt skew it
internal sealed class RateProbe
{
    private const int Window = 500;
    private static readonly int[] Usual = { 125, 250, 500, 1000, 2000, 4000, 8000 };

    private readonly Queue<(int Time, int Count)> _recent = new();
    private IntPtr _device;
    private int _last;
    private int _count;
    private int _total;
    private double _sum;
    private int _samples;

    public string Name { get; private set; } = "";
    public double Peak { get; private set; }
    public double Average => _samples == 0 ? 0 : _sum / _samples;
    public int Closest => Peak <= 0 ? 0 : Usual.MinBy(u => Math.Abs(Math.Log(Peak / u)));

    public void Reset()
    {
        _recent.Clear();
        (_count, _total, _sum, _samples, Peak) = (0, 0, 0, 0, 0);
    }

    public void Add(IntPtr device, int time)
    {
        if (device != _device || Name.Length == 0)
        {
            Reset();
            _device = device;
            Name = NameOf(device);
        }
        else if (time - _last > 60)
        {
            // it stopped in between, mice go quiet when they sit still
            _recent.Clear();
            (_count, _total) = (0, 0);
        }

        // lots land on the same tick, windows only stamps every few ms
        if (_count > 0 && time != _last)
        {
            _recent.Enqueue((_last, _count));
            _total += _count;
            _count = 0;
            while (_recent.Count > 2 && time - _recent.Peek().Time > Window) _total -= _recent.Dequeue().Count;
        }
        _last = time;
        _count++;
    }

    // reports a second right now, 0 when its not moving
    public double Read(int now)
    {
        if (_recent.Count < 2 || now - _last > 100) return 0;
        int span = _last - _recent.Peek().Time;
        if (span < Window / 2) return 0;
        double hz = _total * 1000.0 / span;
        Peak = Math.Max(Peak, hz);
        _sum += hz;
        _samples++;
        return hz;
    }

    private static unsafe string NameOf(IntPtr device)
    {
        // touchpads, pens and remote sessions come in without one
        if (device == IntPtr.Zero) return "Touchpad or virtual pointer";
        char* path = stackalloc char[512];
        int n = 512;
        if (GetRawInputDeviceInfoW(device, 0x20000007, path, ref n) <= 0) return "Unknown device";

        var h = CreateFileW(new string(path), 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (h == new IntPtr(-1)) return "Pointing device";
        char* name = stackalloc char[128];
        bool ok = HidD_GetProductString(h, name, 254);
        CloseHandle(h);
        string text = ok ? new string(name).Trim() : "";
        return text.Length > 0 ? text : "Pointing device";
    }

    [DllImport("user32.dll")]
    private static extern unsafe int GetRawInputDeviceInfoW(IntPtr device, uint command, char* data, ref int size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint create, uint flags, IntPtr template);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr h);

    [DllImport("hid.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern unsafe bool HidD_GetProductString(IntPtr h, char* text, int bytes);
}

// blank area to swing the mouse about in, only counts while the pointer is inside
internal sealed class RateArea : DarkControl
{
    private const string Note = "Works with any pointing device, not just the IN9. Move it in quick circles, most only report while they move.";

    private readonly SpeedMeter _meter;
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 100 };
    private readonly FlatButton _close = new("Close");
    private readonly Font _huge = new("Segoe UI Semibold", 72 * Styled.Scale, GraphicsUnit.Pixel);
    private double _hz;

    public RateArea(SpeedMeter meter)
    {
        _meter = meter;
        BackColor = Dark.Bg;
        Visible = false;
        _close.Click += (_, _) => Hide();
        Controls.Add(_close);
        _tick.Tick += (_, _) => Sync();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        _close.Location = new Point(Width - Styled.S(26) - _close.Width, Styled.S(20));
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        _meter.Probe.Reset();
        _hz = 0;
        _tick.Enabled = Visible;
        if (!Visible) _meter.ForTest(false);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _meter.ForTest(true);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _meter.ForTest(false);
    }

    private Rectangle Middle => new(0, Height / 2 - Styled.S(110), Width, Styled.S(220));

    private void Sync()
    {
        double hz = _meter.Probe.Read(Environment.TickCount);
        if (hz == _hz) return;
        _hz = hz;
        Invalidate(Middle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var p = _meter.Probe;
        const TextFormatFlags centre = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
        void Line(string text, Font f, Color ink, int y, int h) => TextRenderer.DrawText(g, text, f, new Rectangle(0, y, Width, h), ink, centre);

        TextRenderer.DrawText(g, "Poll rate checker", Dark.F.PageTitle, Styled.P(30, 22), Dark.Text, TextFormatFlags.NoPadding);
        var m = Middle;
        if (p.Peak <= 0)
        {
            Line("Move the mouse around in here", Dark.F.Big, Dark.Soft, m.Y, m.Height);
        }
        else
        {
            Line(p.Name, Dark.F.Body, Dark.Soft, m.Y, Styled.S(40));
            Line($"{_hz:0} Hz", _huge, _hz > 0 ? Dark.Accent : Dark.Dim, m.Y + Styled.S(40), Styled.S(110));
            Line($"Closest standard rate {p.Closest} Hz   ·   Peak {p.Peak:0}   ·   Average {p.Average:0}", Dark.F.Body, Dark.Text, m.Y + Styled.S(160), Styled.S(40));
        }
        Line(Note, Dark.F.Ui, Dark.Dim, Height - Styled.S(60), Styled.S(40));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tick.Dispose();
            _huge.Dispose();
        }
        base.Dispose(disposing);
    }
}
