using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace nin9;

// the mouse picture. the lit parts take the picked colours, click one to get to its page.
// boxes are in picture pixels off in9.png (989x1590)
internal sealed class Stage : Control
{
    private const int PicW = 989;
    private const int PicH = 1590;

    private static readonly Rectangle DpiButton = new(525, 522, 112, 82);
    private static readonly Rectangle DpiLed = new(560, 625, 44, 82);
    private static readonly Rectangle LeftBar = new(270, 640, 235, 210);
    private static readonly Rectangle RightBar = new(660, 640, 225, 235);
    private static readonly Rectangle Hello = new(446, 1022, 260, 52);
    private static readonly Rectangle Logo = new(440, 1310, 230, 190);

    private static readonly (Rectangle Rect, int Page)[] Spots =
    {
        (DpiButton, 0), (DpiLed, 0), (LeftBar, 1), (RightBar, 1), (Logo, 1),
        (new(265, 120, 215, 500), 2), (new(680, 120, 200, 500), 2), (new(520, 190, 125, 295), 2), (new(135, 625, 110, 430), 2),
    };

    // button edges as x, y pairs, same order as ButtonActions.Physical
    private static readonly PointF[][] Shapes = new[]
    {
        new[] { 491, 20, 491, 588, 487, 597, 478, 605, 291, 737, 274, 680, 262, 620, 251, 540, 244, 460, 241, 380, 242, 300, 247, 220, 253, 160, 257, 130, 260, 115, 266, 102, 276, 90, 288, 84, 305, 80, 345, 69, 390, 56, 440, 38 }, // left
        new[] { 670, 28, 740, 75, 800, 113, 840, 135, 867, 149, 878, 158, 886, 170, 893, 190, 900, 235, 905, 280, 910, 340, 912, 400, 912, 460, 908, 560, 897, 670, 872, 768, 690, 623, 676, 612, 670, 600 }, // right
        new[] { 560, 180, 610, 180, 625, 184, 636, 194, 642, 206, 644, 222, 645, 300, 645, 450, 643, 468, 637, 482, 625, 492, 605, 496, 560, 496, 541, 493, 529, 485, 522, 473, 519, 440, 518, 300, 519, 222, 523, 204, 531, 191, 543, 183 }, // wheel
        new[] { 168, 487, 166, 520, 164, 560, 164, 610, 167, 670, 171, 733, 153, 732, 145, 739, 140, 747, 137, 715, 136, 650, 136, 590, 139, 550, 142, 525, 151, 507, 160, 493 }, // forward
        new[] { 178, 796, 185, 828, 195, 865, 212, 922, 228, 972, 240, 1012, 238, 1020, 205, 1047, 200, 1045, 196, 1040, 182, 1005, 165, 942, 151, 880, 143, 820, 144, 808, 150, 802, 162, 797 }, // back
        new[] { 546, 528, 616, 528, 624, 531, 630, 537, 632, 546, 632, 582, 630, 590, 624, 596, 616, 599, 546, 599, 538, 596, 532, 590, 530, 582, 530, 546, 532, 537, 538, 531 }, // dpi
    }.Select(v => v.Chunk(2).Select(p => new PointF(p[0], p[1])).ToArray()).ToArray();

    private readonly Bitmap? _photo = LoadPhoto();
    private Bitmap? _scaled;
    private bool _picking;
    private int _button = -1;
    private int _hoverShape = -1;
    private Bitmap? _lit;
    private Rectangle _pic;
    private float _k;
    private int _hover = -1;

    private Color? _light;
    private bool _keepLight = true;
    private Color _led = Color.Red;
    private string _screen = "";

    public Stage()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = false;
        BackColor = Dark.Bg;
    }

    public event Action<int>? PagePicked;
    public event Action<int>? ButtonPicked;

    // buttons page is up
    public void SetPicking(bool on)
    {
        _hover = _hoverShape = _button = -1;
        _picking = on;
        Invalidate();
    }

    // the button being set, -1 for none
    public void SetButton(int i)
    {
        if (_button == i) return;
        _button = i;
        Invalidate();
    }

    private static Bitmap? LoadPhoto()
    {
        using var s = typeof(Stage).Assembly.GetManifestResourceStream("in9.png");
        if (s == null) return null;

        // gdi+ wants the stream alive as long as the image, so copy it off
        using var img = Image.FromStream(s);
        return new Bitmap(img);
    }

    public void Show(MouseConfig c)
    {
        var level = Colours.Parse(c.ActiveLevel.Color);
        Color? light = c.LightMode switch
        {
            0 => null,
            5 or 6 => level,
            _ => Colours.Parse(c.LightColor),
        };

        // neon and cycle run their own colours, leave the picture as it is
        bool keep = c.LightMode is 3 or 4;
        int hz = 125 << (c.WirelessRate - 1);
        string screen = $"DPI {c.ActiveLevel.Value}\nPOLL {(hz >= 1000 ? hz / 1000 + "K" : hz)}";
        if (light == _light && keep == _keepLight && level == _led && screen == _screen) return;

        _light = light;
        _keepLight = keep;
        _led = level;
        _screen = screen;
        Relight();
        Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);

        int pad = Styled.S(20);
        int aw = Math.Max(1, Width - pad * 2), ah = Math.Max(1, Height - pad * 2);
        _k = Math.Min(aw / (float)PicW, ah / (float)PicH);
        int w = (int)(PicW * _k), h = (int)(PicH * _k);
        _pic = new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);

        // scaled once here, OnPaint just blits it
        _scaled?.Dispose();
        _scaled = null;
        if (_photo == null || w < 2 || h < 2) return;

        _scaled = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(_scaled))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(_photo, new Rectangle(0, 0, w, h));
        }
        Relight();
    }

    private void Relight()
    {
        if (_scaled == null) return;
        _lit?.Dispose();
        _lit = new Bitmap(_scaled);

        if (!_keepLight)
        {
            foreach (var r in new[] { LeftBar, RightBar, Logo }) Tint(r, _light ?? Color.FromArgb(24, 26, 30), blue: true);
        }
        Tint(DpiLed, _led, blue: false);
        DrawScreen();
    }

    // black out HELLO 2050 and put our own two lines there
    private void DrawScreen()
    {
        using var g = Graphics.FromImage(_lit!);
        g.ScaleTransform(_k, _k);
        using var black = new SolidBrush(Color.FromArgb(2, 2, 3));
        g.FillRectangle(black, Hello);

        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var font = new Font("Consolas", 40, FontStyle.Bold, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(Dark.Text);
        var size = g.MeasureString(_screen, font, PointF.Empty, StringFormat.GenericTypographic);

        // the screen sits a degree off level in the photo
        g.TranslateTransform(575, 1048);
        g.RotateTransform(1);
        g.DrawString(_screen, font, ink, -size.Width / 2, -size.Height / 2, StringFormat.GenericTypographic);
    }

    // swap the glow for a colour, strength follows how blue (or red) the pixel was
    private void Tint(Rectangle area, Color to, bool blue)
    {
        var r = Rectangle.Intersect(Rectangle.Round(new RectangleF(area.X * _k, area.Y * _k, area.Width * _k, area.Height * _k)), new Rectangle(Point.Empty, _lit!.Size));
        if (r.Width < 1 || r.Height < 1) return;

        var data = _lit.LockBits(r, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        var row = new int[r.Width];
        for (int y = 0; y < r.Height; y++)
        {
            var at = data.Scan0 + y * data.Stride;
            Marshal.Copy(at, row, 0, row.Length);
            for (int x = 0; x < row.Length; x++)
            {
                var c = Color.FromArgb(row[x]);
                int main = blue ? c.B : c.R;
                float mix = Math.Clamp((main - (blue ? c.R : c.B) - 28) / 50f, 0f, 1f);
                if (mix <= 0) continue;

                float v = main / 255f;
                var lit = Color.FromArgb((int)(to.R * v), (int)(to.G * v), (int)(to.B * v));
                row[x] = Color.FromArgb(c.A, Dark.Mix(c, lit, mix)).ToArgb();
            }
            Marshal.Copy(row, 0, at, row.Length);
        }
        _lit.UnlockBits(data);
    }

    private RectangleF Map(Rectangle r) => new(_pic.X + r.X * _k, _pic.Y + r.Y * _k, r.Width * _k, r.Height * _k);

    // on the buttons page the shapes do the buttons
    private int HitTest(Point p) => Array.FindIndex(Spots, s => !(_picking && (s.Page == 2 || s.Rect == DpiButton)) && Map(s.Rect).Contains(p));

    private int HitShape(Point p)
    {
        if (!_picking || _k <= 0) return -1;
        var at = new PointF((p.X - _pic.X) / _k, (p.Y - _pic.Y) / _k);
        return Array.FindIndex(Shapes, s =>
        {
            using var path = new GraphicsPath();
            path.AddPolygon(s);
            return path.IsVisible(at);
        });
    }

    private void DrawShape(Graphics g, int i)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(_pic.X, _pic.Y);
        g.ScaleTransform(_k, _k);
        using var fill = new SolidBrush(Color.FromArgb(130, Dark.Accent));
        g.FillPolygon(fill, Shapes[i]);
        g.Restore(state);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int s = HitShape(e.Location);
        int h = s >= 0 ? -1 : HitTest(e.Location);
        if (h == _hover && s == _hoverShape) return;
        _hover = h;
        _hoverShape = s;
        Cursor = h >= 0 || s >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = _hoverShape = -1;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        int s = HitShape(e.Location);
        if (s >= 0)
        {
            ButtonPicked?.Invoke(s);
            return;
        }
        int h = HitTest(e.Location);
        if (h >= 0) PagePicked?.Invoke(Spots[h].Page);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (_lit != null) g.DrawImage(_lit, _pic);

        if (_hover >= 0) Dark.Box(g, Rectangle.Round(Map(Spots[_hover].Rect)), Styled.S(6), Color.Empty, Dark.EdgeHi, Math.Max(1f, Styled.Scale * 1.5f));

        int shape = _hoverShape >= 0 ? _hoverShape : _button;
        if (shape >= 0) DrawShape(g, shape);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _photo?.Dispose();
            _scaled?.Dispose();
            _lit?.Dispose();
        }
        base.Dispose(disposing);
    }
}
