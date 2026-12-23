namespace nin9;

// the bytes INPHIC HUB sends to this mouse (model 0x90). each block goes out in a 64 byte
// frame: 04, length, 00, block, 16 bit sum of everything before it
internal static class Packets
{
    public static byte[] Frame(byte[] block)
    {
        var f = new byte[64];
        f[0] = 4;
        f[1] = (byte)(block.Length + 5);
        block.CopyTo(f, 3);
        PutSum(f, 0, block.Length + 3);
        return f;
    }

    // big endian sum of from..at, written at at
    private static void PutSum(byte[] b, int from, int at)
    {
        int sum = 0;
        for (int i = from; i < at; i++) sum += b[i];
        b[at] = (byte)(sum >> 8);
        b[at + 1] = (byte)sum;
    }

    // HUB sends this before and after every apply. no idea what it means
    public static byte[] Bracket() => new byte[] { 0x0C, 0x0A, 0x01, 0xFE, 0x01, 0xFE, 0, 0, 0, 0 };

    public static byte[] Rate(MouseConfig c)
    {
        var b = new byte[9];
        b[0] = 0x06;
        b[1] = 9;
        b[2] = 1;
        b[3] = (byte)(c.WirelessRate << 4 | c.WiredRate);
        b[4] = (byte)~b[3];
        return b;
    }

    public static byte[] Dpi(MouseConfig c)
    {
        var b = new byte[56];
        b[0] = 0x04;
        b[1] = 56;
        b[2] = 1;
        b[3] = (byte)((c.Lift2mm ? 0x10 : 0) | (c.Ripple ? 1 : 0));
        b[4] = (byte)((c.AngleSnap ? 0x10 : 0) | (c.MotionSync ? 1 : 0));

        for (int i = 0; i < MouseConfig.Levels; i++)
        {
            var l = c.Dpi[i];
            if (l.On) b[5] |= (byte)(1 << i);

            int n = l.Value / 50 - 1;
            b[8 + i] = (byte)n;
            b[16 + i] = (byte)(n >> 8);

            var rgb = Colours.ForMouse(l.Color);
            b[25 + i * 3] = rgb.R;
            b[26 + i * 3] = rgb.G;
            b[27 + i * 3] = rgb.B;
        }

        b[24] = (byte)(c.Active + 1);
        b[49] = 1;
        PutSum(b, 3, 50);
        return b;
    }

    // 3 bytes for each of 18 slots, this mouse only has six of them
    public static byte[] Buttons(MouseConfig c)
    {
        var b = new byte[59];
        b[0] = 0x08;
        b[1] = 59;
        b[2] = 1;

        // the rest keep what HUB puts there
        for (int i = 0; i < 18; i++) b[3 + i * 3] = i switch { 5 or 8 => 0x3C, 16 => 0x09, 17 => 0x0A, _ => 0x01 };
        for (int i = 0; i < c.Buttons.Count; i++) ButtonActions.Code(c.Buttons[i]).CopyTo(b, 3 + ButtonActions.Physical[i].Slot * 3);
        PutSum(b, 3, 57);
        return b;
    }

    // first pair is the wake mode, HUB hides that one and leaves it at 1
    public static byte[] Buzz(MouseConfig c) => new byte[] { 0x07, 8, 1, 0xFE, (byte)c.BuzzLevel, (byte)~c.BuzzLevel, 0, 0 };

    public static byte[] Light(MouseConfig c)
    {
        var rgb = Colours.ForMouse(c.LightColor);
        var b = new byte[15];
        b[0] = 0x05;
        b[1] = 15;
        b[2] = 1;
        b[3] = (byte)c.LightMode;
        b[4] = (byte)((c.DeepSleepMinutes & 0xF0) | (9 - c.Speed));

        // only the two steady modes take a brightness, HUB sends 8 for the rest
        int bright = c.LightMode is 1 or 5 ? c.Brightness : 8;
        b[5] = (byte)(c.DeepSleepMinutes << 4 | bright);
        b[6] = rgb.R;
        b[7] = rgb.G;
        b[8] = rgb.B;
        b[9] = (byte)c.SleepHalfMinutes;
        b[10] = (byte)(c.KeyResponseMs / 2);
        PutSum(b, 3, 11);
        return b;
    }
}
