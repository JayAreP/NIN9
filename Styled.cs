using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace nin9;

// dpi scaling, same as NIN9s big brother NG13
internal static class Styled
{
    // every coordinate is written at 96dpi and scaled here. winforms only grows the
    // font on a hidpi box, the layout numbers are on us.
    public static float Scale { get; set; } = SystemScale();

    // dpi of whichever monitor holds the point. GetDpiForMonitor is live, the system
    // dpi is frozen at sign-in
    public static void SyncToMonitor(Point p)
    {
        int dpi = DpiAt(p);
        Scale = dpi > 0 ? Math.Max(0.5f, dpi / 96f) : SystemScale();
    }

    // live dpi of the monitor under p, 0 if windows wont say
    public static int DpiAt(Point p)
    {
        try
        {
            var mon = MonitorFromPoint(new POINT { X = p.X, Y = p.Y }, MonitorDefaultToNearest);
            if (mon != IntPtr.Zero && GetDpiForMonitor(mon, 0, out uint dx, out _) == 0) return (int)dx;
        }
        catch
        {
        }

        return 0;
    }

    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    private static float SystemScale()
    {
        try
        {
            using var g = Graphics.FromHwnd(IntPtr.Zero);
            return g.DpiX / 96f;
        }
        catch
        {
            return 1f;
        }
    }

    // winforms thinks every font was picked at the dpi the app started on, and scales it again
    // when the window opens on a different one. ours are already right, put them back
    public static void KeepFonts(Control root)
    {
        var font = root.Font;
        root.HandleCreated += (_, _) => root.Font = font;
        foreach (Control c in root.Controls) KeepFonts(c);
    }

    // away from zero, bankers rounding jittered neighbours by a pixel at 250%
    public static int S(int v) => (int)MathF.Round(v * Scale, MidpointRounding.AwayFromZero);

    public static Point P(int x, int y) => new(S(x), S(y));

    public static Size Z(int w, int h) => new(S(w), S(h));
}
