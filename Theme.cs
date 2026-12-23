using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace nin9;

// the dark look off NG13
internal static class Dark
{
    public static readonly Color Bg = Hex(0x0D0F13);
    public static readonly Color Rail = Hex(0x0A0C0F);
    public static readonly Color Card = Hex(0x161A20);
    public static readonly Color Tile = Hex(0x1B1F26);
    public static readonly Color Line = Hex(0x1F232A);
    public static readonly Color Edge = Hex(0x2A2F38);
    public static readonly Color EdgeHi = Hex(0x4A515D);
    public static readonly Color Text = Hex(0xE8EAED);
    public static readonly Color Soft = Hex(0xC9CED6);
    public static readonly Color Dim = Hex(0x8A93A0);
    public static readonly Color Good = Hex(0x4ADE80);
    public static readonly Color Warn = Hex(0xF5A524);
    public static readonly Color Accent = Hex(0xFF6B1A);

    // text sitting on the accent fill, black at 85% over orange
    public static readonly Color OnAccent = Hex(0x26100A);

    // the header pill
    public static readonly Color Pill = Hex(0x12151A);
    public static readonly Color PillEdge = Hex(0x2F343D);

    public static Color Hex(int v) => Color.FromArgb((v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);

    // fonts for the WIndow thats open. it builds them at its own scale and owns them
    public static DarkFonts F { get; set; } = null!;

    public static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t),
        (int)(a.G + (b.G - a.G) * t),
        (int)(a.B + (b.B - a.B) * t));

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0.5f)
        {
            path.AddRectangle(r);
            return path;
        }

        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // fill + 1px border, pen sits inside the rect like strokeBorder does
    public static void Box(Graphics g, Rectangle r, float radius, Color fill, Color edge, float width = 1f)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rf = new RectangleF(r.X + width / 2f, r.Y + width / 2f, r.Width - width - 0.5f, r.Height - width - 0.5f);
        using var path = Round(rf, radius);
        if (fill.A > 0)
        {
            using var b = new SolidBrush(fill);
            g.FillPath(b, path);
        }
        if (edge.A > 0)
        {
            using var p = new Pen(edge, width);
            g.DrawPath(p, path);
        }
    }

    // plain label on whatever its added to. wrap > 0 wraps it at that width
    public static Label Label(string text, Font font, Color colour, int wrap = 0)
    {
        // max size before the text or the first measure comes out one long line
        var l = new Label
        {
            AutoSize = true,
            UseMnemonic = false,
            Font = font,
            ForeColor = colour,
            MaximumSize = wrap > 0 ? new Size(Styled.S(wrap), 0) : Size.Empty,
            Text = text,
        };
        l.Size = l.PreferredSize;
        return l;
    }

    public const TextFormatFlags One = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;

    // small caps headers get wide tracking on the mockup. gdi has no letter spacing so
    // its done a char at a time
    public static int Tracked(Graphics? g, string text, Font font, Color colour, int x, int y, float tracking, bool draw = true)
    {
        const TextFormatFlags f = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        float at = x;
        float gap = tracking * Styled.Scale;
        for (int i = 0; i < text.Length; i++)
        {
            string ch = text[i].ToString();
            var sz = g != null ? TextRenderer.MeasureText(g, ch, font, Size.Empty, f) : TextRenderer.MeasureText(ch, font, Size.Empty, f);
            if (draw && g != null) TextRenderer.DrawText(g, ch, font, new Point((int)at, y), colour, f);
            at += sz.Width + (i < text.Length - 1 ? gap : 0);
        }
        return (int)Math.Ceiling(at - x);
    }

    // [DllImport("uxtheme.dll")]
    // private static extern int SetWindowTheme(IntPtr hwnd, string app, string id);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? app, string? id);

    // dark scrollbars on panels and lists, win10 1809 and up. older ones keep the grey
    public static void DarkScroll(Control c)
    {
        void Apply()
        {
            try
            {
                SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
            }
            catch
            {
            }
        }

        if (c.IsHandleCreated) Apply();
        c.HandleCreated += (_, _) => Apply();
    }
}

// pixel sized so the text follows the window's scale exactly. the window can be built
// smaller than the monitor dpi to fit the screen, point sizes wouldnt follow it down
internal sealed class DarkFonts : IDisposable
{
    private readonly List<Font> _all = new();

    public DarkFonts(float scale)
    {
        Font Make(string family, float px, FontStyle style = FontStyle.Regular)
        {
            var f = new Font(family, px * scale, style, GraphicsUnit.Pixel);
            _all.Add(f);
            return f;
        }

        PageTitle = Make("Segoe UI Semibold", 24);
        CardTitle = Make("Segoe UI Semibold", 20);
        Big = Make("Segoe UI Semibold", 18);
        Brand = Make("Segoe UI", 16, FontStyle.Bold);
        Body = Make("Segoe UI", 14);
        BodySemi = Make("Segoe UI Semibold", 14);
        Ui = Make("Segoe UI", 13);
        UiSemi = Make("Segoe UI Semibold", 13);
        Small = Make("Segoe UI", 12);
        SmallItalic = Make("Segoe UI", 12, FontStyle.Italic);
        Caps = Make("Segoe UI Semibold", 11);
        Tab = Make("Segoe UI Semibold", 12);
        Rail = Make("Segoe UI Semibold", 9.5f);
        Mono = Make("Consolas", 12);
        Icon = Make("Segoe MDL2 Assets", 21);

        // windows 10 has it, if its gone the rail draws its own shapes
        HasIcons = string.Equals(Icon.Name, "Segoe MDL2 Assets", StringComparison.OrdinalIgnoreCase);
    }

    public Font PageTitle { get; }
    public Font CardTitle { get; }
    public Font Big { get; }
    public Font Brand { get; }
    public Font Body { get; }
    public Font BodySemi { get; }
    public Font Ui { get; }
    public Font UiSemi { get; }
    public Font Small { get; }
    public Font SmallItalic { get; }
    public Font Caps { get; }
    public Font Tab { get; }
    public Font Rail { get; }
    public Font Mono { get; }
    public Font Icon { get; }
    public bool HasIcons { get; }

    public void Dispose()
    {
        foreach (var f in _all) f.Dispose();
        _all.Clear();
    }
}

// the profile dropdown off the header pill
internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkColorTable()) { }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Dark.Text : Dark.Dim;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var rect = new Rectangle(Point.Empty, e.Item.Size);
        using var bg = new SolidBrush(e.Item.Selected && e.Item.Enabled ? Dark.Tile : Dark.Card);
        e.Graphics.FillRectangle(bg, rect);
        if (!e.Item.Selected || !e.Item.Enabled) return;

        using var bar = new SolidBrush(Dark.Accent);
        e.Graphics.FillRectangle(bar, 0, 0, Math.Max(2, Styled.S(3)), rect.Height);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = Dark.Soft;
        base.OnRenderArrow(e);
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var bg = new SolidBrush(Dark.Card);
        e.Graphics.FillRectangle(bg, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(Dark.Edge);
        var r = e.AffectedBounds;
        e.Graphics.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var r = e.Item.Bounds;
        int y = r.Height / 2;
        using var pen = new Pen(Dark.Line);
        e.Graphics.DrawLine(pen, 8, y, r.Width - 8, y);
    }

    private sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Dark.Card;
        public override Color MenuItemSelected => Dark.Tile;
        public override Color MenuItemBorder => Dark.Tile;
        public override Color MenuBorder => Dark.Edge;
        public override Color ImageMarginGradientBegin => Dark.Card;
        public override Color ImageMarginGradientMiddle => Dark.Card;
        public override Color ImageMarginGradientEnd => Dark.Card;
        public override Color SeparatorDark => Dark.Line;
        public override Color SeparatorLight => Dark.Line;
    }
}
