using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace nin9;

// header, icon rail and footer, same shapes as NG13
internal sealed class HeaderBar : DarkControl
{
    private string _summary = "";
    private string _status = "";
    private Color _ink;

    public HeaderBar()
    {
        BackColor = Dark.Bg;
        SetStyle(ControlStyles.Selectable, false);
    }

    public void Set(string summary, string status, Color ink)
    {
        if (summary == _summary && status == _status && ink == _ink) return;
        _summary = summary;
        _status = status;
        _ink = ink;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var f = Dark.F;
        int pad = Styled.S(26);

        int h1 = f.Brand.Height, h2 = f.Caps.Height, gap = Styled.S(5);
        int top = (Height - h1 - gap - h2) / 2;
        Dark.Tracked(g, "INPHIC IN9", f.Brand, Dark.Text, pad, top, 0.6f);
        Dark.Tracked(g, "NIN9", f.Caps, Dark.Dim, pad, top + h1 + gap, 2f);

        int pw = Styled.S(380), ph = Styled.S(44);
        var pill = new Rectangle((Width - pw) / 2, (Height - ph) / 2, pw, ph);
        Dark.Box(g, pill, ph / 2f, Dark.Pill, Dark.PillEdge);
        int tw = Dark.Tracked(null, _summary, f.UiSemi, Color.Empty, 0, 0, 2f, draw: false);
        Dark.Tracked(g, _summary, f.UiSemi, Dark.Text, pill.X + (pw - tw) / 2, pill.Y + (ph - f.UiSemi.Height) / 2, 2f);

        var right = new Rectangle(pill.Right, 0, Width - pad - pill.Right, Height);
        TextRenderer.DrawText(g, _status, f.Ui, right, _ink, Dark.One | TextFormatFlags.Right);
    }
}

internal sealed class IconRail : DarkControl
{
    private static readonly string[] Titles = { "DPI", "LIGHTING", "BUTTONS", "POLLING", "ACCEL", "SYSTEM", "ABOUT" };

    // segoe mdl2: mouse, brightness, keyboard, speed, chart, gear, info
    private static readonly string[] Glyphs = { "\uE962", "\uE706", "\uE765", "\uEC4A", "\uE9D2", "\uE713", "\uE946" };

    private int _selected;
    private int _hover = -1;

    public IconRail() => BackColor = Dark.Rail;

    public event Action<int>? Picked;

    public void Select(int i)
    {
        _selected = i;
        Invalidate();
    }

    // about sits at the bottom
    private Rectangle Item(int i)
    {
        int h = Styled.S(74), pad = Styled.S(8);
        return i < 6 ? new Rectangle(0, pad + i * h, Width, h) : new Rectangle(0, Height - pad - h, Width, h);
    }

    private int HitTest(Point p)
    {
        for (int i = 0; i < Titles.Length; i++)
        {
            if (Item(i).Contains(p)) return i;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int h = HitTest(e.Location);
        if (h == _hover) return;
        _hover = h;
        Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = -1;
        base.OnMouseLeave(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        int i = HitTest(e.Location);
        if (i >= 0) Picked?.Invoke(i);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var f = Dark.F;
        for (int i = 0; i < Titles.Length; i++)
        {
            var r = Item(i);
            var ink = i == _selected ? Dark.Text : i == _hover ? Dark.Soft : Dark.Dim;
            if (i == _selected)
            {
                using var bar = new SolidBrush(Dark.Accent);
                g.FillRectangle(bar, 0, r.Y, Math.Max(2, Styled.S(3)), r.Height);
            }

            int iconH = Styled.S(26), gap = Styled.S(7);
            int top = r.Y + (r.Height - iconH - gap - f.Rail.Height) / 2;
            TextRenderer.DrawText(g, Glyphs[i], f.Icon, new Rectangle(r.X, top, r.Width, iconH), ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            int tw = Dark.Tracked(null, Titles[i], f.Rail, Color.Empty, 0, 0, 1.4f, draw: false);
            Dark.Tracked(g, Titles[i], f.Rail, ink, r.X + (r.Width - tw) / 2, top + iconH + gap, 1.4f);
        }
    }
}

internal sealed class FooterBar : DarkControl
{
    private (string Key, string Value)[] _live = Array.Empty<(string, string)>();
    private bool _awake;
    private string _status = "";
    private bool _failed;

    public FooterBar()
    {
        BackColor = Dark.Rail;
        SetStyle(ControlStyles.Selectable, false);
        Controls.Add(Apply);
        Controls.Add(Revert);
    }

    public FlatButton Apply { get; } = new("Apply", prominent: true);
    public FlatButton Revert { get; } = new("Revert") { Enabled = false };

    protected override void OnMouseDown(MouseEventArgs e)
    {
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Apply.Location = new Point(Width - Styled.S(26) - Apply.Width, (Height - Apply.Height) / 2);
        Revert.Location = new Point(Apply.Left - Styled.S(12) - Revert.Width, Apply.Top);
    }

    public void SetLive(bool awake, params (string, string)[] live)
    {
        if (awake == _awake && live.SequenceEqual(_live)) return;
        _awake = awake;
        _live = live;
        Invalidate();
    }

    public void SetStatus(string text, bool failed)
    {
        if (text == _status && failed == _failed) return;
        _status = text;
        _failed = failed;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var f = Dark.F;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int x = Styled.S(26), d = Styled.S(7);
        var ink = _awake ? Dark.Good : Dark.Dim;
        using (var dot = new SolidBrush(ink)) g.FillEllipse(dot, x, (Height - d) / 2, d, d);
        x = Word(g, "IN9", f.Ui, ink, x + d + Styled.S(6)) + Styled.S(20);

        foreach (var (k, v) in _live)
        {
            x = Word(g, k, f.Ui, Dark.Dim, x) + Styled.S(5);
            x = Word(g, v, f.UiSemi, Dark.Text, x) + Styled.S(20);
        }

        var sr = new Rectangle(x, 0, Math.Max(0, Revert.Left - Styled.S(20) - x), Height);
        TextRenderer.DrawText(g, _status, f.SmallItalic, sr, _failed ? Dark.Warn : Dark.Dim, Dark.One | TextFormatFlags.Right);
    }

    private int Word(Graphics g, string text, Font font, Color colour, int x)
    {
        int w = TextRenderer.MeasureText(g, text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
        TextRenderer.DrawText(g, text, font, new Rectangle(x, 0, w, Height), colour, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        return x + w;
    }
}

// level number, orange when its the one in use. click to pick it
internal sealed class LevelButton : DarkControl
{
    private bool _on;

    public LevelButton(int n)
    {
        Text = n.ToString();
        Cursor = Cursors.Hand;
        Size = Styled.Z(30, 30);
    }

    public void SetOn(bool on)
    {
        if (_on == on) return;
        _on = on;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Dark.Box(e.Graphics, ClientRectangle, Height / 2f, _on ? Dark.Accent : Dark.Tile, _on ? Dark.Accent : Hot ? Dark.EdgeHi : Dark.Edge);
        TextRenderer.DrawText(e.Graphics, Text, Dark.F.UiSemi, ClientRectangle, _on ? Dark.OnAccent : Faded(Dark.Text), Dark.One | TextFormatFlags.HorizontalCenter);
    }
}

internal sealed class Swatch : DarkControl
{
    private Color _colour;

    public Swatch(int w)
    {
        Cursor = Cursors.Hand;
        Size = Styled.Z(w, 30);
    }

    public void Set(Color c)
    {
        if (_colour == c) return;
        _colour = c;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e) =>
        Dark.Box(e.Graphics, ClientRectangle, Styled.S(4), Faded(_colour), Hot ? Dark.Text : Dark.EdgeHi);
}
