using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace nin9;

// one physical button. Mods and Key only count when Action is Keyboard
internal sealed class ButtonBinding
{
    public ButtonBinding()
    {
    }

    public ButtonBinding(string action) => Action = action;

    public string Action { get; set; } = "Off";
    public int Mods { get; set; }
    public int Key { get; set; }

    // 0 off, 1 short, 2 for as long as its held
    public int Buzz { get; set; }

    public override string ToString() => Action != ButtonActions.Keyboard ? Action : KeyNames.Combo(Mods, Key);
}

internal static class ButtonActions
{
    public const string Keyboard = "Keyboard";
    public const string LeftClick = "Left Click";

    // where our six sit in the mouse's 18 slots
    public static readonly (string Name, int Slot)[] Physical =
    {
        ("Left", 0), ("Right", 1), ("Wheel", 2), ("Forward", 7), ("Back", 6), ("DPI", 3),
    };

    // names and codes out of INPHIC HUB
    public static readonly (string Name, byte[] Code)[] Mouse =
    {
        (LeftClick, new byte[] { 0x02, 0, 0 }), ("Right Click", new byte[] { 0x03, 0, 0 }), ("Middle Click", new byte[] { 0x04, 0, 0 }),
        ("Forward", new byte[] { 0x06, 0, 0 }), ("Back", new byte[] { 0x05, 0, 0 }), ("Double Click", new byte[] { 0x07, 0, 0 }),
        ("Fire Button", new byte[] { 0x08, 0, 0 }), ("Sniper Button", new byte[] { 0x10, 0, 0x03 }),
        ("Scroll Up", new byte[] { 0x09, 0, 0 }), ("Scroll Down", new byte[] { 0x0A, 0, 0 }),
        ("Tilt Right", new byte[] { 0x0C, 0, 0 }), ("Tilt Left", new byte[] { 0x0B, 0, 0 }),
        ("DPI Cycle", new byte[] { 0x0D, 0, 0 }), ("DPI +", new byte[] { 0x0E, 0, 0 }), ("DPI -", new byte[] { 0x0F, 0, 0 }),
        ("Off", new byte[] { 0x01, 0, 0 }),
    };

    public static readonly (string Name, byte[] Code)[] Media =
    {
        ("Media Player", new byte[] { 0x15, 0, 0 }), ("Play / Pause", new byte[] { 0x18, 0, 0 }), ("Stop", new byte[] { 0x19, 0, 0 }),
        ("Previous Track", new byte[] { 0x16, 0, 0 }), ("Next Track", new byte[] { 0x17, 0, 0 }),
        ("Volume Up", new byte[] { 0x1B, 0, 0 }), ("Volume Down", new byte[] { 0x1C, 0, 0 }), ("Mute", new byte[] { 0x1A, 0, 0 }),
        ("Browser Home", new byte[] { 0x25, 0, 0 }), ("Browser Back", new byte[] { 0x21, 0, 0 }), ("Browser Forward", new byte[] { 0x20, 0, 0 }),
        ("Browser Refresh", new byte[] { 0x24, 0, 0 }), ("Browser Search", new byte[] { 0x26, 0, 0 }),
        ("Email", new byte[] { 0x1E, 0, 0 }), ("Calculator", new byte[] { 0x1D, 0, 0 }), ("My Computer", new byte[] { 0x23, 0, 0 }),
    };

    public static bool Known(string action) => action == Keyboard || Mouse.Concat(Media).Any(a => a.Name == action);

    public static byte[] Code(ButtonBinding b)
    {
        var code = b.Action == Keyboard
            ? new byte[] { 0x11, (byte)b.Mods, (byte)b.Key }
            : (byte[])Mouse.Concat(Media).First(a => a.Name == b.Action).Code.Clone();
        if (b.Buzz == 1) code[1] |= 0x40;
        if (b.Buzz == 2) code[1] |= 0xC0;
        return code;
    }
}

// the mouse wants usb key codes, windows hands out scan codes
internal static class KeyNames
{
    private static readonly byte[] Plain =
    {
        0x00, 0x29, 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x2D, 0x2E, 0x2A, 0x2B,
        0x14, 0x1A, 0x08, 0x15, 0x17, 0x1C, 0x18, 0x0C, 0x12, 0x13, 0x2F, 0x30, 0x28, 0x00, 0x04, 0x16,
        0x07, 0x09, 0x0A, 0x0B, 0x0D, 0x0E, 0x0F, 0x33, 0x34, 0x35, 0x00, 0x31, 0x1D, 0x1B, 0x06, 0x19,
        0x05, 0x11, 0x10, 0x36, 0x37, 0x38, 0x00, 0x55, 0x00, 0x2C, 0x39, 0x3A, 0x3B, 0x3C, 0x3D, 0x3E,
        0x3F, 0x40, 0x41, 0x42, 0x43, 0x48, 0x47, 0x5F, 0x60, 0x61, 0x56, 0x5C, 0x5D, 0x5E, 0x57, 0x59,
        0x5A, 0x5B, 0x62, 0x63, 0x00, 0x00, 0x64, 0x44, 0x45,
    };

    private static readonly Dictionary<int, byte> Extended = new()
    {
        [0x1C] = 0x58, [0x35] = 0x54, [0x45] = 0x53, [0x47] = 0x4A, [0x48] = 0x52, [0x49] = 0x4B, [0x4B] = 0x50,
        [0x4D] = 0x4F, [0x4F] = 0x4D, [0x50] = 0x51, [0x51] = 0x4E, [0x52] = 0x49, [0x53] = 0x4C, [0x5D] = 0x65,
    };

    // 0 = not a key we can send
    public static int Usage(int scan, bool ext)
    {
        if (ext) return Extended.GetValueOrDefault(scan);
        if (scan is >= 0x64 and <= 0x6E) return scan + 4;
        return scan < Plain.Length ? Plain[scan] : 0;
    }

    public static string Combo(int mods, int key)
    {
        var parts = new List<string>();
        if ((mods & 1) != 0) parts.Add("Ctrl");
        if ((mods & 2) != 0) parts.Add("Shift");
        if ((mods & 4) != 0) parts.Add("Alt");
        if ((mods & 8) != 0) parts.Add("Win");
        if (key != 0) parts.Add(Name(key));
        return string.Join(" + ", parts);
    }

    private static string Name(int key)
    {
        if (key == 0x48) return "Pause";
        if (key is >= 0x68 and <= 0x72) return $"F{key - 0x68 + 13}";
        int scan = Array.IndexOf(Plain, (byte)key), lp = scan << 16;
        if (scan < 0)
        {
            scan = Extended.First(e => e.Value == key).Key;
            lp = scan << 16 | 1 << 24;
        }

        var sb = new StringBuilder(32);
        return GetKeyNameText(lp, sb, sb.Capacity) > 0 ? sb.ToString() : $"Key {key:X2}";
    }

    public static bool Valid(int key) => key == 0 || key is >= 0x68 and <= 0x72 || Array.IndexOf(Plain, (byte)key) > 0 || Extended.ContainsValue((byte)key);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetKeyNameTextW")]
    private static extern int GetKeyNameText(int lParam, StringBuilder text, int size);
}

// shows whats picked, drops a menu, and listens for keys when Keyboard gets picked
internal sealed class PickBox : DarkControl
{
    private bool _listening;
    private int _mods;

    public PickBox(int width)
    {
        Cursor = Cursors.Hand;
        Size = Styled.Z(width, 32);
    }

    public Func<ContextMenuStrip>? MakeMenu;
    public event Action<int, int>? KeyPicked;

    public void Listen()
    {
        _listening = true;
        _mods = 0;
        Focus();
        Invalidate();
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Invalidate();
        base.OnTextChanged(e);
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        _listening = false;
        Invalidate();
        if (MakeMenu == null) return;
        var menu = MakeMenu();
        // it still has to raise the click after it closes
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(this, new Point(0, Height));
    }

    protected override void OnLostFocus(EventArgs e)
    {
        _listening = false;
        Invalidate();
        base.OnLostFocus(e);
    }

    // comes before the form gets tab, enter and alt
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!_listening) return base.ProcessCmdKey(ref msg, keyData);

        int mods = ((keyData & Keys.Control) != 0 ? 1 : 0) | ((keyData & Keys.Shift) != 0 ? 2 : 0) | ((keyData & Keys.Alt) != 0 ? 4 : 0);
        if ((keyData & Keys.KeyCode) is Keys.ControlKey or Keys.ShiftKey or Keys.Menu)
        {
            _mods = mods;
            return true;
        }

        long lp = msg.LParam;
        int key = KeyNames.Usage((int)(lp >> 16) & 0xFF, (lp >> 24 & 1) != 0);
        if (key != 0) Done(mods, key);
        return true;
    }

    // ctrl, shift or alt let go with nothing else pressed
    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (_listening && _mods != 0) Done(_mods, 0);
        e.Handled = true;
    }

    private void Done(int mods, int key)
    {
        _listening = false;
        Invalidate();
        KeyPicked?.Invoke(mods, key);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Dark.Box(g, ClientRectangle, Styled.S(4), Dark.Tile, _listening ? Dark.Accent : Hot ? Dark.EdgeHi : Dark.Edge);
        int pad = Styled.S(10), aw = Styled.S(8);
        var r = new Rectangle(pad, 0, Width - pad * 3 - aw, Height);
        TextRenderer.DrawText(g, _listening ? "Press a key..." : Text, Dark.F.Ui, r, _listening ? Dark.Accent : Dark.Text, Dark.One);

        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var pen = new Pen(Dark.Dim, Math.Max(1f, Styled.Scale * 1.4f));
        int x = Width - pad - aw, y = Height / 2 - aw / 4;
        g.DrawLines(pen, new[] { new Point(x, y), new Point(x + aw / 2, y + aw / 2), new Point(x + aw, y) });
    }
}
