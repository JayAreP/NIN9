using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace nin9;

// base for the painted bits. takes focus on click so a hotkey box thats listening lets
// go when you click anything else
internal abstract class DarkControl : Control
{
    protected bool Hot;

    protected DarkControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);

        // every click is a click, otherwise fast clicks on Up / Down eat every other one
        SetStyle(ControlStyles.StandardDoubleClick, false);
        TabStop = false;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        base.OnMouseDown(e);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        Hot = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        Hot = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using var b = new SolidBrush(BackColor);
        e.Graphics.FillRectangle(b, ClientRectangle);
    }

    // disabled = drawn at half strength over whatever its sitting on
    protected Color Faded(Color c) => Enabled ? c : Dark.Mix(BackColor, c, 0.5f);
}

// pill buttons, one picked. Hold / Tap / Repeat / Toggle and friends
internal sealed class Chips : DarkControl
{
    private readonly string[] _titles;
    private readonly Rectangle[] _boxes;
    private int _index;
    private int _hover = -1;

    public Chips(params string[] titles) : this(28, titles)
    {
    }

    // padX = both sides together. the lcd row has six and needs them tighter
    public Chips(int padX, string[] titles)
    {
        _titles = titles;
        _boxes = new Rectangle[titles.Length];
        Cursor = Cursors.Hand;

        int x = 0, h = Styled.S(34);
        for (int i = 0; i < titles.Length; i++)
        {
            int w = TextRenderer.MeasureText(titles[i], Dark.F.UiSemi).Width + Styled.S(padX);
            _boxes[i] = new Rectangle(x, 0, w, h);
            x += w + Styled.S(8);
        }
        Size = new Size(x - Styled.S(8), h);
    }

    public event Action? Changed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Index
    {
        get => _index;
        set
        {
            value = Math.Clamp(value, 0, _titles.Length - 1);
            if (value == _index) return;
            _index = value;
            Invalidate();
        }
    }

    private int HitTest(Point p)
    {
        for (int i = 0; i < _boxes.Length; i++)
        {
            if (_boxes[i].Contains(p)) return i;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitTest(e.Location);
        if (h != _hover)
        {
            _hover = h;
            Invalidate();
        }
        base.OnMouseMove(e);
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
        if (i < 0 || !Enabled) return;

        Index = i;
        Changed?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        for (int i = 0; i < _titles.Length; i++)
        {
            bool on = i == _index;
            var r = _boxes[i];
            float radius = r.Height / 2f;
            Dark.Box(g, r, radius, on ? Faded(Dark.Accent) : Color.Empty, on ? Faded(Dark.Accent) : i == _hover ? Dark.EdgeHi : Dark.Edge);
            TextRenderer.DrawText(g, _titles[i], Dark.F.UiSemi, r, on ? Dark.OnAccent : Faded(Dark.Soft), Dark.One | TextFormatFlags.HorizontalCenter);
        }
    }
}

// upper case tabs with an underline under the picked one. M1 M2 M3 and the binding kinds
internal sealed class UnderTabs : DarkControl
{
    private readonly string[] _titles;
    private readonly Rectangle[] _boxes;
    private int _index;

    public UnderTabs(int width, params string[] titles)
    {
        _titles = titles.Select(t => t.ToUpperInvariant()).ToArray();
        _boxes = new Rectangle[titles.Length];
        Cursor = Cursors.Hand;

        int x = 0, h = Styled.S(31);
        for (int i = 0; i < _titles.Length; i++)
        {
            int w = Dark.Tracked(null, _titles[i], Dark.F.Tab, Color.Empty, 0, 0, 1.6f, draw: false);
            _boxes[i] = new Rectangle(x, 0, w, h);
            x += w + Styled.S(26);
        }
        Size = new Size(Styled.S(width), h);
    }

    public event Action? Changed;

    // one colour per tab, the bank colours on the M tabs. null = accent
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color[]? Colours { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Index
    {
        get => _index;
        set
        {
            value = Math.Clamp(value, 0, _titles.Length - 1);
            if (value == _index) return;
            _index = value;
            Invalidate();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        for (int i = 0; i < _boxes.Length; i++)
        {
            var hit = Rectangle.Inflate(_boxes[i], Styled.S(10), 0);
            if (!hit.Contains(e.Location)) continue;

            Index = i;
            Changed?.Invoke();
            return;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int lineY = Height - 1;

        using (var line = new SolidBrush(Dark.Line))
            g.FillRectangle(line, 0, lineY, Width, 1);

        for (int i = 0; i < _titles.Length; i++)
        {
            bool on = i == _index;
            var r = _boxes[i];
            Dark.Tracked(g, _titles[i], Dark.F.Tab, on ? Dark.Text : Dark.Dim, r.X, 0, 1.6f);

            if (!on) continue;
            var c = Colours != null && i < Colours.Length ? Colours[i] : Dark.Accent;
            using var u = new SolidBrush(c);
            g.FillRectangle(u, r.X, lineY - Styled.S(2), r.Width, Styled.S(2));
        }
    }
}

// the mouse button tiles, two accross. -1 = none picked, the G13 groups use that
internal sealed class TileGrid : DarkControl
{
    private readonly string[] _titles;
    private readonly Rectangle[] _boxes;
    private int _index;
    private int _hover = -1;

    public TileGrid(int width, string[] titles)
    {
        _titles = titles;
        _boxes = new Rectangle[titles.Length];
        Cursor = Cursors.Hand;

        int gap = Styled.S(10), h = Styled.S(42);
        int w = (Styled.S(width) - gap) / 2;
        for (int i = 0; i < titles.Length; i++) _boxes[i] = new Rectangle((i % 2) * (w + gap), (i / 2) * (h + gap), w, h);

        int rows = (titles.Length + 1) / 2;
        Size = new Size(Styled.S(width), rows * h + (rows - 1) * gap);
    }

    public event Action? Changed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Index
    {
        get => _index;
        set
        {
            // value = Math.Clamp(value, 0, _titles.Length - 1);
            value = Math.Clamp(value, -1, _titles.Length - 1);
            if (value == _index) return;
            _index = value;
            Invalidate();
        }
    }

    private int HitTest(Point p)
    {
        for (int i = 0; i < _boxes.Length; i++)
        {
            if (_boxes[i].Contains(p)) return i;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitTest(e.Location);
        if (h != _hover)
        {
            _hover = h;
            Invalidate();
        }
        base.OnMouseMove(e);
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
        if (i < 0) return;

        Index = i;
        Changed?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        for (int i = 0; i < _titles.Length; i++)
        {
            bool on = i == _index;
            var r = _boxes[i];
            var fill = on ? Dark.Mix(Dark.Tile, Dark.Accent, 0.14f) : Dark.Tile;
            var edge = on ? Dark.Accent : i == _hover ? Dark.EdgeHi : Dark.Edge;
            Dark.Box(g, r, Styled.S(4), fill, edge);

            var text = new Rectangle(r.X + Styled.S(14), r.Y, r.Width - Styled.S(20), r.Height);
            TextRenderer.DrawText(g, _titles[i], Dark.F.Ui, text, Dark.Text, Dark.One | TextFormatFlags.Left);
        }
    }
}

// plain bordered button. prominent = the orange one
internal sealed class FlatButton : DarkControl
{
    private bool _down;
    private bool _prominent;

    public FlatButton(string text, bool prominent = false, int width = 0, int height = 34)
    {
        Text = text;
        _prominent = prominent;
        Cursor = Cursors.Hand;
        TabStop = true;

        var font = prominent ? Dark.F.UiSemi : Dark.F.Ui;
        int w = width > 0 ? Styled.S(width) : TextRenderer.MeasureText(text, font).Width + Styled.S(prominent ? 40 : 28);
        Size = new Size(w, Styled.S(height));
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Prominent
    {
        get => _prominent;
        set
        {
            if (_prominent == value) return;
            _prominent = value;
            Invalidate();
        }
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Invalidate();
        base.OnTextChanged(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _down = e.Button == MouseButtons.Left;
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _down = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnClick(EventArgs e)
    {
        if (!Enabled) return;
        base.OnClick(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Space or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            e.Handled = true;
            OnClick(EventArgs.Empty);
        }
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Color fill, edge, ink;
        if (_prominent)
        {
            fill = _down ? Dark.Mix(Dark.Accent, Color.Black, 0.15f) : Hot ? Dark.Mix(Dark.Accent, Color.White, 0.12f) : Dark.Accent;
            edge = fill;
            ink = Dark.OnAccent;
        }
        else
        {
            fill = _down ? Dark.Edge : Dark.Tile;
            edge = Hot || (Focused && ShowFocusCues) ? Dark.EdgeHi : Dark.Edge;
            ink = Dark.Text;
        }

        Dark.Box(g, ClientRectangle, Styled.S(4), Faded(fill), Faded(edge));
        TextRenderer.DrawText(g, Text, _prominent ? Dark.F.UiSemi : Dark.F.Ui, ClientRectangle, Faded(ink), Dark.One | TextFormatFlags.HorizontalCenter);
    }
}

// on/off switch
internal sealed class Toggle : DarkControl
{
    private bool _on;

    public Toggle(bool on)
    {
        _on = on;
        Cursor = Cursors.Hand;
        Size = Styled.Z(40, 22);
    }

    public event Action? Changed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _on;
        set
        {
            if (_on == value) return;
            _on = value;
            Invalidate();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (!Enabled) return;
        Checked = !Checked;
        Changed?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        Dark.Box(g, r, r.Height / 2f, Faded(_on ? Dark.Accent : Dark.Edge), Faded(_on ? Dark.Accent : Hot ? Dark.EdgeHi : Dark.Edge));

        int pad = Styled.S(3);
        int d = Height - pad * 2 - 1;
        int x = _on ? Width - pad - d - 1 : pad;
        using var knob = new SolidBrush(Faded(_on ? Color.White : Dark.Soft));
        g.FillEllipse(knob, x, pad, d, d);
    }
}

// little tick box, Record delays
internal sealed class DarkCheck : DarkControl
{
    private bool _on;

    public DarkCheck(string text, bool on)
    {
        Text = text;
        _on = on;
        Cursor = Cursors.Hand;
        Size = new Size(TextRenderer.MeasureText(text, Dark.F.Ui).Width + Styled.S(26), Styled.S(22));
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _on;
        set
        {
            if (_on == value) return;
            _on = value;
            Invalidate();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        Checked = !Checked;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int box = Styled.S(15);
        var r = new Rectangle(0, (Height - box) / 2, box, box);
        Dark.Box(g, r, Styled.S(3), _on ? Dark.Accent : Dark.Bg, _on ? Dark.Accent : Hot ? Dark.EdgeHi : Dark.Edge);

        if (_on)
        {
            using var tick = new Pen(Dark.OnAccent, Math.Max(1.6f, Styled.Scale * 1.6f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLines(tick, new[]
            {
                new PointF(r.X + box * 0.24f, r.Y + box * 0.52f),
                new PointF(r.X + box * 0.45f, r.Y + box * 0.72f),
                new PointF(r.X + box * 0.76f, r.Y + box * 0.28f),
            });
        }

        var text = new Rectangle(box + Styled.S(8), 0, Width - box - Styled.S(8), Height);
        TextRenderer.DrawText(g, Text, Dark.F.Ui, text, Dark.Soft, Dark.One | TextFormatFlags.Left);
    }
}

// whole numbers only, thats all the stick page needs
internal sealed class Slider : DarkControl
{
    private readonly int _min;
    private readonly int _max;
    private readonly int _step;
    private int _value;
    private bool _drag;

    public Slider(int min, int max, int step, int value, int width)
    {
        _min = min;
        _max = max;
        _step = Math.Max(1, step);
        _value = Math.Clamp(value, min, max);
        Cursor = Cursors.Hand;
        TabStop = true;
        Size = new Size(Styled.S(width), Styled.S(22));
    }

    public event Action? Changed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            value = Math.Clamp(value, _min, _max);
            if (value == _value) return;
            _value = value;
            Invalidate();
        }
    }

    private int Knob => Styled.S(16);

    private void SetFrom(int x)
    {
        int pad = Knob / 2;
        float t = Math.Clamp((x - pad) / (float)Math.Max(1, Width - pad * 2), 0f, 1f);
        int v = _min + (int)MathF.Round(t * (_max - _min) / _step) * _step;
        v = Math.Clamp(v, _min, _max);
        if (v == _value) return;

        _value = v;
        Invalidate();
        Changed?.Invoke();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        _drag = true;
        Capture = true;
        SetFrom(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag) SetFrom(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _drag = false;
        Capture = false;
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int by = e.KeyCode == Keys.Left ? -_step : e.KeyCode == Keys.Right ? _step : 0;
        if (by == 0) return;

        int v = Math.Clamp(_value + by, _min, _max);
        if (v == _value) return;
        _value = v;
        Invalidate();
        Changed?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int pad = Knob / 2;
        int track = Styled.S(4);
        int cy = Height / 2;
        float t = (_value - _min) / (float)Math.Max(1, _max - _min);
        int kx = pad + (int)(t * (Width - pad * 2));

        Dark.Box(g, new Rectangle(pad, cy - track / 2, Width - pad * 2, track), track / 2f, Faded(Dark.Edge), Color.Empty);
        Dark.Box(g, new Rectangle(pad, cy - track / 2, Math.Max(track, kx - pad), track), track / 2f, Faded(Dark.Accent), Color.Empty);

        var k = new Rectangle(kx - Knob / 2, cy - Knob / 2, Knob, Knob);
        using (var b = new SolidBrush(Faded(Color.White)))
            g.FillEllipse(b, k);
        using (var p = new Pen(Hot || _drag ? Dark.Accent : Dark.EdgeHi, Math.Max(1f, Styled.Scale)))
            g.DrawEllipse(p, k);
    }
}

// rounded card. children sit on the card colour, the corners show whats behind
internal sealed class Card : Panel
{
    public Card(int width)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Dark.Card;
        Width = Styled.S(width);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var behind = new SolidBrush(Parent?.BackColor ?? Dark.Bg))
            g.FillRectangle(behind, ClientRectangle);

        Dark.Box(g, ClientRectangle, Styled.S(6), Dark.Card, Dark.Edge);
    }
}

// border round a text box, the box itself has none. lights up while its focused
internal sealed class Field : Panel
{
    public Field(TextBox box, int width, int height = 32)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Dark.Bg;
        Size = Styled.Z(width, height);
        Cursor = Cursors.IBeam;

        Box = box;
        box.BorderStyle = BorderStyle.None;
        box.BackColor = Dark.Bg;
        box.ForeColor = Dark.Text;
        box.Font = Dark.F.Ui;
        box.Location = new Point(Styled.S(10), (Height - box.Height) / 2);
        box.Width = Width - Styled.S(20);
        Controls.Add(box);

        box.Enter += (_, _) => Invalidate();
        box.Leave += (_, _) => Invalidate();
        MouseDown += (_, _) => box.Focus();
    }

    public TextBox Box { get; }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var behind = new SolidBrush(Parent?.BackColor ?? Dark.Card))
            g.FillRectangle(behind, ClientRectangle);

        Dark.Box(g, ClientRectangle, Styled.S(4), Dark.Bg, Box.Focused ? Dark.Accent : Dark.Edge);
    }
}

// numeric box in the same frame. the spinner arrows stay windows drawn
internal sealed class NumField : Panel
{
    public NumField(int min, int max, int value, int step, int width)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Dark.Bg;
        Size = Styled.Z(width, 32);

        Num = new NumericUpDown
        {
            Minimum = min,
            Maximum = max,
            Increment = step,
            Value = Math.Clamp(value, min, max),
            BorderStyle = BorderStyle.None,
            BackColor = Dark.Bg,
            ForeColor = Dark.Text,
            Font = Dark.F.Ui,
            TextAlign = HorizontalAlignment.Center,
        };
        Num.Location = new Point(Styled.S(6), (Height - Num.Height) / 2);
        Num.Width = Width - Styled.S(8);
        Controls.Add(Num);
        Dark.DarkScroll(Num);

        Num.Enter += (_, _) => Invalidate();
        Num.Leave += (_, _) => Invalidate();
    }

    public NumericUpDown Num { get; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => (int)Num.Value;
        set => Num.Value = Math.Clamp(value, (int)Num.Minimum, (int)Num.Maximum);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var behind = new SolidBrush(Parent?.BackColor ?? Dark.Card))
            g.FillRectangle(behind, ClientRectangle);

        Dark.Box(g, ClientRectangle, Styled.S(4), Dark.Bg, Num.ContainsFocus ? Dark.Accent : Dark.Edge);
    }
}

// SMALL CAPS header with the wide tracking
internal sealed class CapsLabel : DarkControl
{
    private Color _colour;

    public CapsLabel(string text, Color? colour = null)
    {
        SetStyle(ControlStyles.Selectable, false);
        _colour = colour ?? Dark.Dim;
        Text = text.ToUpperInvariant();
        Fit();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Colour
    {
        get => _colour;
        set
        {
            _colour = value;
            Invalidate();
        }
    }

    public void SetText(string text)
    {
        text = text.ToUpperInvariant();
        if (text == Text) return;
        Text = text;
        Fit();
        Invalidate();
    }

    private void Fit() => Size = new Size(Dark.Tracked(null, Text, Dark.F.Caps, Color.Empty, 0, 0, 1.8f, draw: false) + 2, Styled.S(16));

    protected override void OnMouseDown(MouseEventArgs e)
    {
    }

    protected override void OnPaint(PaintEventArgs e) => Dark.Tracked(e.Graphics, Text, Dark.F.Caps, _colour, 0, 0, 1.8f);
}

// a page: fixed width column that scrolls. everything goes on Sheet in sheet
// coordinates, so the scroll position never leaks into the layout maths
internal sealed class PageHost : Panel
{
    // sheetW leaves room for the scrollbar, which is sized off the real dpi not ours
    public PageHost(Size size, int sheetW)
    {
        Size = size;
        BackColor = Dark.Bg;
        AutoScroll = true;
        DoubleBuffered = true;
        Dark.DarkScroll(this);

        // Sheet = new Panel { Location = Point.Empty, Width = size.Width - SystemInformation.VerticalScrollBarWidth, BackColor = Dark.Bg };
        // ^ thats the system dpi scrollbar, a 150% monitor on a 100% desktop got a sideways bar too
        Sheet = new Panel { Location = Point.Empty, Width = sheetW, BackColor = Dark.Bg };
        Controls.Add(Sheet);
    }

    public Panel Sheet { get; }

    public void Fit(int bottom)
    {
        int h = Math.Max(Height, bottom + Styled.S(26));
        if (Sheet.Height != h) Sheet.Height = h;
    }
}
