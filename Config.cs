using System.Drawing;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace nin9;

// everything the mouse holds. it cant be read back, so this file is the only record
internal sealed class MouseConfig
{
    public const int Levels = 8;
    public const int MinDpi = 50;
    public const int MaxDpi = 30000;

    // false = never sent from here, the mouse still has whatever it had before
    public bool DpiSent { get; set; }
    public bool LightSent { get; set; }
    public bool RateSent { get; set; }
    public bool ButtonsSent { get; set; }
    public bool BuzzSent { get; set; }

    // defaults are the ones INPHIC HUB ships for this model
    public List<DpiLevel> Dpi { get; set; } = new()
    {
        new(true, 800, "#FFFF00"), new(true, 1600, "#00FFFF"), new(true, 3200, "#00FF00"), new(true, 6500, "#FF00FF"),
        new(true, 13000, "#0000FF"), new(true, 30000, "#FF0000"), new(false, 500, "#FF4000"), new(false, 500, "#FFFFFF"),
    };
    public int Active { get; set; } = 1;
    public bool Lift2mm { get; set; }
    public bool Ripple { get; set; } = true;
    public bool AngleSnap { get; set; }
    public bool MotionSync { get; set; } = true;

    // 1-7 = 125 to 8000 hz, the wire stops at 4
    public int WirelessRate { get; set; } = 7;
    public int WiredRate { get; set; } = 4;

    public int LightMode { get; set; } = 3;
    public string LightColor { get; set; } = "#00FF00";
    public int Brightness { get; set; } = 8;
    public int Speed { get; set; } = 6;
    public int SleepHalfMinutes { get; set; } = 2;
    public int DeepSleepMinutes { get; set; } = 10;
    public int KeyResponseMs { get; set; } = 8;

    // left, right, wheel, forward, back, dpi
    public List<ButtonBinding> Buttons { get; set; } = DefaultButtons();

    // 0 off, 1 standard, 2 enhanced, 3 burst
    public int BuzzLevel { get; set; } = 1;
    public bool BuzzOnApply { get; set; } = true;

    // pc side, none of these are mouse settings
    public bool LowAlert { get; set; } = true;
    public int LowPercent { get; set; } = 20;
    public bool LowPulse { get; set; }

    // Raw Accel. curve 0 jump, 1 natural. start is inches a second, max is a percent
    public bool AccelOn { get; set; }
    public int AccelCurve { get; set; }
    public int AccelStart { get; set; } = 20;
    public int AccelMax { get; set; } = 150;
    public int AccelSmooth { get; set; } = 50;
    public bool AccelBuzz { get; set; }

    [JsonIgnore]
    public (bool, int, int, int, int, bool) Accel
    {
        get => (AccelOn, AccelCurve, AccelStart, AccelMax, AccelSmooth, AccelBuzz);
        set => (AccelOn, AccelCurve, AccelStart, AccelMax, AccelSmooth, AccelBuzz) = value;
    }

    // mouse is showing the red pulse right now. saved so a restart still knows to undo it
    public bool Pulsing { get; set; }

    public static List<ButtonBinding> DefaultButtons() => new()
    {
        new(ButtonActions.LeftClick), new("Right Click"), new("Middle Click"), new("Forward"), new("Back"), new("DPI Cycle"),
    };

    [JsonIgnore]
    public bool HasLeftClick => Buttons.Any(b => b.Action == ButtonActions.LeftClick);

    [JsonIgnore]
    public DpiLevel ActiveLevel => Dpi[Active];

    public MouseConfig Clone() => JsonSerializer.Deserialize(Json(), ConfigJsonContext.Default.MouseConfig)!;

    public string Json() => JsonSerializer.Serialize(this, ConfigJsonContext.Default.MouseConfig);

    // hand edited files end up here too
    public void Normalize()
    {
        while (Dpi.Count < Levels) Dpi.Add(new DpiLevel(false, 500, "#FFFFFF"));
        if (Dpi.Count > Levels) Dpi.RemoveRange(Levels, Dpi.Count - Levels);
        foreach (var l in Dpi)
        {
            l.Value = Math.Clamp(l.Value / 50 * 50, MinDpi, MaxDpi);
            l.Color = Colours.Hex(Colours.Parse(l.Color));
        }

        Active = Math.Clamp(Active, 0, Levels - 1);
        Dpi[Active].On = true;
        WirelessRate = Math.Clamp(WirelessRate, 1, 7);
        WiredRate = Math.Clamp(WiredRate, 1, 4);
        LightMode = Math.Clamp(LightMode, 0, 6);
        LightColor = Colours.Hex(Colours.Parse(LightColor));
        Brightness = Math.Clamp(Brightness, 1, 8);
        Speed = Math.Clamp(Speed, 1, 8);
        SleepHalfMinutes = Math.Clamp(SleepHalfMinutes, 1, 60);
        DeepSleepMinutes = Math.Clamp(DeepSleepMinutes, 1, 60);
        KeyResponseMs = Math.Clamp(KeyResponseMs / 2 * 2, 4, 50);

        if (Buttons.Count != ButtonActions.Physical.Length) Buttons = DefaultButtons();
        foreach (var b in Buttons)
        {
            if (!ButtonActions.Known(b.Action)) b.Action = "Off";
            b.Mods &= 0x0F;
            if (!KeyNames.Valid(b.Key)) b.Key = 0;
            b.Buzz = Math.Clamp(b.Buzz, 0, 2);
        }
        BuzzLevel = Math.Clamp(BuzzLevel, 0, 3);
        LowPercent = Math.Clamp(LowPercent, 5, 95);
        AccelCurve = Math.Clamp(AccelCurve, 0, 1);
        AccelStart = Math.Clamp(AccelStart, 1, 80);
        AccelMax = Math.Clamp(AccelMax, 110, 400);
        AccelSmooth = Math.Clamp(AccelSmooth, 0, 100);
    }
}

internal sealed class DpiLevel
{
    public DpiLevel()
    {
    }

    public DpiLevel(bool on, int value, string color)
    {
        On = on;
        Value = value;
        Color = color;
    }

    public bool On { get; set; }
    public int Value { get; set; } = 800;
    public string Color { get; set; } = "#FFFFFF";
}

internal static class Colours
{
    public static Color Parse(string? hex)
    {
        try
        {
            return Color.FromArgb(255, ColorTranslator.FromHtml(hex ?? ""));
        }
        catch
        {
            return Color.White;
        }
    }

    // the leds wash out past Lum 50 on the windows picker (goes to 240). same hue and
    // saturation, only whats sent gets this, the ui keeps the real pick
    public static Color ForMouse(string hex)
    {
        const double cap = 50 / 240.0;
        var c = Parse(hex);
        double max = Math.Max(c.R, Math.Max(c.G, c.B)) / 255.0, min = Math.Min(c.R, Math.Min(c.G, c.B)) / 255.0;
        double lum = (max + min) / 2;
        if (lum <= cap) return c;

        double sat = max == min ? 0 : (max - min) / (lum > 0.5 ? 2 - max - min : max + min);
        int Fit(int v)
        {
            double t = max == min ? 0 : (v / 255.0 - min) / (max - min);
            return (int)(255 * cap * (1 - sat + 2 * sat * t));
        }
        return Color.FromArgb(Fit(c.R), Fit(c.G), Fit(c.B));
    }

    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(MouseConfig))]
internal partial class ConfigJsonContext : JsonSerializerContext
{
}
