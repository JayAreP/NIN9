using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace nin9;

// same layout as NG13: header, icon rail, one page, the mouse on the right, footer. edits
// go in a copy and nothing reaches the mouse till Apply
internal sealed class SettingsWindow : Form
{
    // 96dpi units, Styled.S scales them
    private const int WinW = 1280;
    private const int WinH = 820;
    private const int PageW = 520;
    private const int ColX = 30;
    private const int ColW = 460;
    private const int CardIn = 18;
    private const int CardInW = ColW - CardIn * 2;

    private static readonly string[] Rates = { "125", "250", "500", "1000", "2000", "4000", "8000" };
    private static readonly string[] LightModes = { "Off", "Steady", "Breathing", "Neon", "Cycle breathing", "Steady, DPI color", "Breathing, DPI color" };

    private const int AccelPage = 4;

    private static readonly string[] BuzzNames = { "No buzz", "Short buzz", "While held" };

    private readonly MouseDevice _mouse;
    private readonly DarkFonts _fonts;
    private readonly float _scale;
    private readonly float _dpiScale;
    private MouseConfig _draft;
    private MouseConfig _saved;

    private readonly HeaderBar _header;
    private readonly IconRail _rail;
    private readonly FooterBar _footer;
    private readonly Stage _stage;
    private readonly PageHost[] _pages = new PageHost[7];
    private readonly System.Windows.Forms.Timer _tick;

    private readonly LevelButton[] _pick = new LevelButton[MouseConfig.Levels];
    private readonly Toggle[] _on = new Toggle[MouseConfig.Levels];
    private readonly Slider[] _slide = new Slider[MouseConfig.Levels];
    private readonly NumField[] _num = new NumField[MouseConfig.Levels];
    private readonly Swatch[] _swatch = new Swatch[MouseConfig.Levels];
    private readonly Chips _lift;
    private readonly Toggle _ripple;
    private readonly Toggle _snap;
    private readonly Toggle _sync;

    private readonly TileGrid _mode;
    private readonly Swatch _colour;
    private readonly Slider _bright;
    private readonly Slider _speed;
    private readonly Slider _sleep;
    private readonly Slider _deep;
    private readonly Slider _response;
    private readonly List<(Label Value, int Right, Func<string> Text)> _values = new();

    private readonly Chips _wireless;
    private readonly Chips _wired;
    private readonly Label _dpiNote;
    private readonly Label _lightNote;

    private readonly PickBox[] _action = new PickBox[ButtonActions.Physical.Length];
    private readonly PickBox[] _buzz = new PickBox[ButtonActions.Physical.Length];
    private readonly Chips _buzzLevel;
    private readonly Toggle _buzzApply;
    private readonly Label _buttonNote;
    private readonly Toggle _lowAlert;
    private readonly NumField _lowPercent;
    private readonly Toggle _lowPulse;
    private readonly Toggle _accelOn;
    private readonly Chips _accelCurve;
    private readonly CurveGraph _graph;
    private readonly Slider _accelStart;
    private readonly Slider _accelMax;
    private readonly Slider _accelSmooth;
    private readonly FlatButton _driverAdd;
    private readonly FlatButton _driverRemove;
    private readonly Label _driverNote;
    private readonly SpeedMeter _meter;
    private readonly Toggle _accelBuzz;
    private readonly RateArea _rateArea;
    private readonly System.Windows.Forms.Timer _fast;

    private int _page;
    private int _setting = -1;
    private bool _suspend;
    private bool _busy;
    private bool _shown;
    private bool _rebuildDue;
    private int _round;
    private string _note = "";
    private bool _failed;

    public sealed record ReopenArgs(MouseConfig Draft, int Page, Rectangle Bounds, int Round = 0);

    public event Action<ReopenArgs>? Reopen;
    public event Action<MouseConfig>? Saved;

    public SettingsWindow(MouseDevice mouse, SpeedMeter meter, MouseConfig current, ReopenArgs? from = null)
    {
        _mouse = mouse;
        _meter = meter;
        _saved = current.Clone();
        _draft = from?.Draft ?? current.Clone();

        var anchor = from != null ? Mid(from.Bounds) : Cursor.Position;
        Styled.SyncToMonitor(anchor);
        _dpiScale = Styled.Scale;

        // smaller screens get a smaller window, the fonts follow it down
        var wa = Screen.FromPoint(anchor).WorkingArea;
        float fit = Math.Min((wa.Width - 16 * _dpiScale) / WinW, (wa.Height - 40 * _dpiScale) / WinH);
        _scale = Math.Max(0.5f, Math.Min(_dpiScale, fit));
        Styled.Scale = _scale;
        _fonts = new DarkFonts(_scale);
        Dark.F = _fonts;

        Text = "NIN9";
        Icon = TrayApp.LoadIcon(256);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = Styled.Z(WinW, WinH);
        Location = from != null
            ? new Point(Math.Clamp(from.Bounds.X, wa.Left, Math.Max(wa.Left, wa.Right - Width)), Math.Clamp(from.Bounds.Y, wa.Top, Math.Max(wa.Top, wa.Bottom - Height)))
            : new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);
        // shows through the 1px gaps, thats the hairlines
        BackColor = Dark.Line;
        ForeColor = Dark.Text;
        Font = _fonts.Ui;

        SuspendLayout();
        int line = Math.Max(1, Styled.S(1));
        int w = Styled.S(WinW), h = Styled.S(WinH);
        int bodyY = Styled.S(76) + line, footH = Styled.S(56);
        int bodyH = h - footH - line - bodyY;
        int railW = Styled.S(96), pageW = Styled.S(PageW);
        int stageX = railW + line + pageW + line;

        _header = new HeaderBar { Bounds = new Rectangle(0, 0, w, bodyY - line) };
        _rail = new IconRail { Bounds = new Rectangle(0, bodyY, railW, bodyH) };
        _rail.Picked += ShowPage;
        _stage = new Stage { Bounds = new Rectangle(stageX, bodyY, w - stageX, bodyH) };
        _stage.PagePicked += ShowPage;
        _stage.ButtonPicked += i => _action[i]!.Focus();
        _footer = new FooterBar { Bounds = new Rectangle(0, h - footH, w, footH) };
        _footer.Apply.Click += (_, _) => OnApply();
        _footer.Revert.Click += (_, _) =>
        {
            _draft = _saved.Clone();
            _note = "";
            LoadControls();
        };
        Controls.AddRange(new Control[] { _header, _rail, _stage, _footer });
        for (int i = 0; i < _pages.Length; i++)
        {
            _pages[i] = new PageHost(new Size(pageW, bodyH), Styled.S(ColX + ColW + 6)) { Location = new Point(railW + line, bodyY), Visible = false };
            Controls.Add(_pages[i]);
        }

        // dpi
        var sheet = _pages[0].Sheet;
        int y = PageTitle(sheet, "DPI");
        var levels = AddCard(sheet, y);
        int ry = Styled.S(CardIn);
        for (int i = 0; i < MouseConfig.Levels; i++)
        {
            int n = i;
            _pick[i] = new LevelButton(i + 1) { Location = new Point(Styled.S(CardIn), ry) };
            _pick[i].Click += (_, _) => Edit(() =>
            {
                _draft.Active = n;
                _draft.Dpi[n].On = true;
            });
            _on[i] = new Toggle(false);
            _on[i].Location = new Point(_pick[i].Right + Styled.S(12), ry + (_pick[i].Height - _on[i].Height) / 2);
            _on[i].Changed += () => Edit(() => _draft.Dpi[n].On = _on[n].Checked || _draft.Active == n);

            _swatch[i] = new Swatch(30);
            _swatch[i].Location = new Point(Styled.S(CardIn + CardInW) - _swatch[i].Width, ry);
            _swatch[i].Click += (_, _) => PickColour(_draft.Dpi[n].Color, c => _draft.Dpi[n].Color = c);
            _num[i] = new NumField(MouseConfig.MinDpi, MouseConfig.MaxDpi, 800, 50, 88);
            _num[i].Location = new Point(_swatch[i].Left - Styled.S(10) - _num[i].Width, ry - Styled.S(1));
            _num[i].Num.ValueChanged += (_, _) => Edit(() => _draft.Dpi[n].Value = (_num[n].Value + 25) / 50 * 50);
            int sx = _on[i].Right + Styled.S(12);
            _slide[i] = new Slider(0, 1000, 5, 0, 100) { Width = _num[i].Left - Styled.S(12) - sx };
            _slide[i].Location = new Point(sx, ry + (_pick[i].Height - _slide[i].Height) / 2);
            _slide[i].Changed += () => Edit(() => _draft.Dpi[n].Value = ToDpi(_slide[n].Value));

            levels.Controls.AddRange(new Control[] { _pick[i], _on[i], _slide[i], _num[i], _swatch[i] });
            ry += Styled.S(41);
        }
        levels.Height = ry - Styled.S(11) + Styled.S(CardIn);

        var sensor = AddCard(sheet, levels.Bottom + Styled.S(16));
        _lift = new Chips("1 mm", "2 mm");
        _lift.Changed += () => Edit(() => _draft.Lift2mm = _lift.Index == 1);
        _ripple = MakeToggle(v => _draft.Ripple = v);
        _snap = MakeToggle(v => _draft.AngleSnap = v);
        _sync = MakeToggle(v => _draft.MotionSync = v);
        int sy = Row(sensor, Styled.S(CardIn), "Lift-off distance", _lift);
        sy = Row(sensor, sy, "Ripple control", _ripple);
        sy = Row(sensor, sy, "Angle snap", _snap);
        sy = Row(sensor, sy, "Motion sync", _sync);
        sensor.Height = sy - Styled.S(12) + Styled.S(CardIn);

        _dpiNote = Dark.Label("Not sent from here yet. Apply replaces every level on the mouse.", _fonts.Small, Dark.Warn, ColW);
        _dpiNote.Location = new Point(Styled.S(ColX), sensor.Bottom + Styled.S(12));
        sheet.Controls.Add(_dpiNote);
        _pages[0].Fit(_dpiNote.Bottom);

        // lighting. sleep and key response are in the same packet so they live here too
        sheet = _pages[1].Sheet;
        y = PageTitle(sheet, "Lighting");
        var light = AddCard(sheet, y);
        _mode = new TileGrid(CardInW, LightModes) { Location = Styled.P(CardIn, CardIn) };
        _mode.Changed += () => Edit(() => _draft.LightMode = _mode.Index);
        light.Controls.Add(_mode);
        _colour = new Swatch(88);
        _colour.Click += (_, _) => PickColour(_draft.LightColor, c => _draft.LightColor = c);
        _bright = MakeSlider(1, 8, v => _draft.Brightness = v);
        _speed = MakeSlider(1, 8, v => _draft.Speed = v);
        int ly = Row(light, _mode.Bottom + Styled.S(18), "Color", _colour);
        ly = SliderRow(light, ly, "Brightness", _bright, () => $"{_draft.Brightness}");
        ly = SliderRow(light, ly, "Speed", _speed, () => $"{_draft.Speed}");
        light.Height = ly - Styled.S(14) + Styled.S(CardIn);

        var sleep = AddCard(sheet, light.Bottom + Styled.S(16));
        _sleep = MakeSlider(1, 60, v => _draft.SleepHalfMinutes = v);
        _deep = MakeSlider(1, 60, v => _draft.DeepSleepMinutes = v);
        _response = MakeSlider(2, 25, v => _draft.KeyResponseMs = v * 2);
        int zy = SliderRow(sleep, Styled.S(CardIn), "Sleep after", _sleep, () => $"{_draft.SleepHalfMinutes / 2.0:0.#} min");
        zy = SliderRow(sleep, zy, "Deep sleep after", _deep, () => $"{_draft.DeepSleepMinutes} min");
        zy = SliderRow(sleep, zy, "Key response", _response, () => $"{_draft.KeyResponseMs} ms");
        sleep.Height = zy - Styled.S(14) + Styled.S(CardIn);

        _lightNote = Dark.Label("Not sent from here yet. Apply replaces the lighting, sleep and key response on the mouse.", _fonts.Small, Dark.Warn, ColW);
        _lightNote.Location = new Point(Styled.S(ColX), sleep.Bottom + Styled.S(12));
        sheet.Controls.Add(_lightNote);
        _pages[1].Fit(_lightNote.Bottom);

        // buttons
        sheet = _pages[2].Sheet;
        y = PageTitle(sheet, "Buttons");
        var keys = AddCard(sheet, y);
        int by = Styled.S(CardIn);
        for (int i = 0; i < _action.Length; i++)
        {
            int n = i;
            _action[i] = new PickBox(190) { MakeMenu = () => ActionMenu(n) };
            _action[i].KeyPicked += (mods, key) => Edit(() =>
            {
                var b = _draft.Buttons[n];
                (b.Action, b.Mods, b.Key) = (ButtonActions.Keyboard, mods, key);
            });
            _buzz[i] = new PickBox(120) { MakeMenu = () => BuzzMenu(n) };
            int next = Row(keys, by, ButtonActions.Physical[i].Name, _buzz[i]);
            _action[i].Location = new Point(_buzz[i].Left - Styled.S(10) - _action[i].Width, _buzz[i].Top);
            keys.Controls.Add(_action[i]);
            by = next;
            foreach (var box in new[] { _action[i], _buzz[i] })
            {
                // hovering shows it, clicking keeps it
                box.GotFocus += (_, _) => _stage.SetButton(_setting = n);
                box.MouseEnter += (_, _) => _stage.SetButton(n);
                box.MouseLeave += (_, _) => _stage.SetButton(_setting);
            }
        }
        keys.Height = by - Styled.S(12) + Styled.S(CardIn);

        var buzz = AddCard(sheet, keys.Bottom + Styled.S(16));
        var caps3 = new CapsLabel("Vibration") { Location = Styled.P(CardIn, CardIn) };
        _buzzLevel = new Chips(18, new[] { "Off", "Standard", "Enhanced", "Burst" }) { Location = new Point(Styled.S(CardIn), caps3.Bottom + Styled.S(12)) };
        _buzzLevel.Changed += () => Edit(() => _draft.BuzzLevel = _buzzLevel.Index);
        buzz.Controls.AddRange(new Control[] { caps3, _buzzLevel });
        _buzzApply = MakeToggle(v => _draft.BuzzOnApply = v);
        int vy = Row(buzz, _buzzLevel.Bottom + Styled.S(18), "Buzz on Apply", _buzzApply);
        buzz.Height = vy - Styled.S(12) + Styled.S(CardIn);

        _buttonNote = Dark.Label("Not sent from here yet. Apply replaces every button on the mouse, macros too.", _fonts.Small, Dark.Warn, ColW);
        _buttonNote.Location = new Point(Styled.S(ColX), buzz.Bottom + Styled.S(12));
        sheet.Controls.Add(_buttonNote);
        _pages[2].Fit(_buttonNote.Bottom);

        // polling
        sheet = _pages[3].Sheet;
        y = PageTitle(sheet, "Polling rate");
        var rate = AddCard(sheet, y);
        var caps1 = new CapsLabel("Wireless, Hz") { Location = Styled.P(CardIn, CardIn) };
        _wireless = new Chips(18, Rates) { Location = new Point(Styled.S(CardIn), caps1.Bottom + Styled.S(12)) };
        _wireless.Changed += () => Edit(() => _draft.WirelessRate = _wireless.Index + 1);
        var caps2 = new CapsLabel("Cable, Hz") { Location = new Point(Styled.S(CardIn), _wireless.Bottom + Styled.S(22)) };
        _wired = new Chips(18, Rates[..4]) { Location = new Point(Styled.S(CardIn), caps2.Bottom + Styled.S(12)) };
        _wired.Changed += () => Edit(() => _draft.WiredRate = _wired.Index + 1);
        rate.Controls.AddRange(new Control[] { caps1, _wireless, caps2, _wired });
        rate.Height = _wired.Bottom + Styled.S(CardIn);

        // covers the page and the picture
        _rateArea = new RateArea(_meter) { Bounds = new Rectangle(railW + line, bodyY, w - railW - line, bodyH) };
        Controls.Add(_rateArea);
        _rateArea.BringToFront();
        var checkCard = AddCard(sheet, rate.Bottom + Styled.S(16));
        var check = new FlatButton("Open");
        check.Click += (_, _) => _rateArea.Show();
        checkCard.Height = Row(checkCard, Styled.S(CardIn), "Poll rate checker", check) - Styled.S(12) + Styled.S(CardIn);
        _pages[3].Fit(checkCard.Bottom);

        // acceleration
        sheet = _pages[AccelPage].Sheet;
        y = PageTitle(sheet, "Acceleration");
        var accel = AddCard(sheet, y);
        _accelOn = MakeToggle(v => _draft.AccelOn = v);
        _accelCurve = new Chips("Jump", "Natural");
        _accelCurve.Changed += () => Edit(() => _draft.AccelCurve = _accelCurve.Index);
        _graph = new CurveGraph(CardInW, 116);
        _accelStart = MakeSlider(1, 80, v => _draft.AccelStart = v);
        _accelMax = MakeSlider(11, 40, v => _draft.AccelMax = v * 10);
        _accelSmooth = MakeSlider(0, 100, v => _draft.AccelSmooth = v);
        int ay = Row(accel, Styled.S(CardIn), "Speed up fast moves", _accelOn);
        ay = Row(accel, ay, "Curve", _accelCurve);
        _graph.Location = new Point(Styled.S(CardIn), ay);
        accel.Controls.Add(_graph);
        ay = SliderRow(accel, _graph.Bottom + Styled.S(14), "Kicks in around", _accelStart, () => $"{_draft.AccelStart} in/s");
        ay = SliderRow(accel, ay, "Top boost", _accelMax, () => $"{_draft.AccelMax / 100.0:0.0}x");
        ay = SliderRow(accel, ay, "Smoothness", _accelSmooth, () => $"{_draft.AccelSmooth}%");
        _accelBuzz = MakeToggle(v => _draft.AccelBuzz = v);
        ay = Row(accel, ay, "Buzz at top boost", _accelBuzz);
        accel.Height = ay - Styled.S(12) + Styled.S(CardIn);

        var driver = AddCard(sheet, accel.Bottom + Styled.S(16));
        _driverAdd = new FlatButton("Install");
        _driverAdd.Click += (_, _) =>
        {
            if (RawAccel.HasRuntime) RawAccel.RunSetup(install: true);
            else RawAccel.Open(RawAccel.RuntimeUrl);
        };
        _driverRemove = new FlatButton("Remove");
        _driverRemove.Click += (_, _) => RawAccel.RunSetup(install: false);
        int dy = Row(driver, Styled.S(CardIn), "Raw Accel driver", _driverAdd);
        _driverRemove.Location = new Point(_driverAdd.Right - _driverRemove.Width, _driverAdd.Top);
        driver.Controls.Add(_driverRemove);
        driver.Height = dy - Styled.S(12) + Styled.S(CardIn);

        _driverNote = Dark.Label("", _fonts.Small, Dark.Dim, ColW);
        _driverNote.Location = new Point(Styled.S(ColX), driver.Bottom + Styled.S(12));
        sheet.Controls.Add(_driverNote);
        _pages[AccelPage].Fit(_driverNote.Top + _fonts.Small.Height * 2);

        // system
        sheet = _pages[5].Sheet;
        y = PageTitle(sheet, "System");
        var sys = AddCard(sheet, y);
        var auto = new Toggle(AutoStart.IsEnabled());
        auto.Changed += () => AutoStart.Set(auto.Checked);
        var folder = new FlatButton("Open folder");
        folder.Click += (_, _) =>
        {
            Directory.CreateDirectory(ConfigStore.Dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ConfigStore.Dir) { UseShellExecute = true });
        };
        _lowAlert = new Toggle(false);
        _lowAlert.Changed += SaveAlert;
        _lowPulse = new Toggle(false);
        _lowPulse.Changed += SaveAlert;
        _lowPercent = new NumField(5, 95, 20, 5, 72);
        _lowPercent.Num.ValueChanged += (_, _) => SaveAlert();
        int gy = Row(sys, Styled.S(CardIn), "Start with Windows", auto);
        gy = Row(sys, gy, "Low battery alert", _lowAlert);
        gy = Row(sys, gy, "Pulse red when low", _lowPulse);
        gy = Row(sys, gy, "Low at, %", _lowPercent);
        gy = Row(sys, gy, "Config and log", folder);
        sys.Height = gy - Styled.S(12) + Styled.S(CardIn);
        _pages[5].Fit(sys.Bottom);

        // about
        sheet = _pages[6].Sheet;
        y = PageTitle(sheet, "About");
        var about = AddCard(sheet, y);
        var name = Dark.Label("NIN9", _fonts.Big, Dark.Text);
        name.Location = Styled.P(CardIn, CardIn);
        var ver = Dark.Label($"Version {TrayApp.GetVersion()}", _fonts.Ui, Dark.Soft);
        ver.Location = new Point(Styled.S(CardIn), name.Bottom + Styled.S(10));
        var blurb = Dark.Label("Sets up an Inphic IN9 over its wireless dongle, without INPHIC HUB.", _fonts.Ui, Dark.Dim, CardInW);
        blurb.Location = new Point(Styled.S(CardIn), ver.Bottom + Styled.S(10));
        about.Controls.AddRange(new Control[] { name, ver, blurb });
        about.Height = blurb.Bottom + Styled.S(CardIn);

        var credit = AddCard(sheet, about.Bottom + Styled.S(16));
        var thanks = Dark.Label("Acceleration is Raw Accel, copyright 2020 a1xd, used under the MIT license. Its license is in the RawAccel folder.", _fonts.Ui, Dark.Soft, CardInW);
        thanks.Location = Styled.P(CardIn, CardIn);
        var link = Dark.Label(RawAccel.Url, _fonts.Ui, Dark.Accent);
        link.Location = new Point(Styled.S(CardIn), thanks.Bottom + Styled.S(10));
        link.Cursor = Cursors.Hand;
        link.Click += (_, _) => RawAccel.Open(RawAccel.Url);
        credit.Controls.AddRange(new Control[] { thanks, link });
        credit.Height = link.Bottom + Styled.S(CardIn);
        _pages[6].Fit(credit.Bottom);

        _round = from?.Round ?? 0;
        Styled.KeepFonts(this);
        ResumeLayout(false);
        _fast = new System.Windows.Forms.Timer { Interval = 30 };
        _fast.Tick += (_, _) => _graph.SetSpeed(HandSpeed());
        LoadControls();
        ShowPage(from?.Page ?? 0);

        _tick = new System.Windows.Forms.Timer { Interval = 250 };
        _tick.Tick += (_, _) =>
        {
            SyncLive();
            Rebuild();
        };
        _tick.Start();
    }

    // one composited buffer, otherwise the pages fill in piece by piece
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x02000000;
            return cp;
        }
    }

    private static Point Mid(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    private int PageTitle(Panel sheet, string title)
    {
        var t = Dark.Label(title, _fonts.PageTitle, Dark.Text);
        t.Location = Styled.P(ColX, 22);
        sheet.Controls.Add(t);
        return t.Bottom + Styled.S(16);
    }

    private static Card AddCard(Panel sheet, int y)
    {
        var c = new Card(ColW) { Location = new Point(Styled.S(ColX), y) };
        sheet.Controls.Add(c);
        return c;
    }

    // title left, control right. returns where the next row goes
    private int Row(Card card, int y, string title, Control right)
    {
        var t = Dark.Label(title, _fonts.Body, Dark.Text);
        int h = Math.Max(t.Height, right.Height);
        t.Location = new Point(Styled.S(CardIn), y + (h - t.Height) / 2);
        right.Location = new Point(Styled.S(CardIn + CardInW) - right.Width, y + (h - right.Height) / 2);
        card.Controls.Add(t);
        card.Controls.Add(right);
        return y + h + Styled.S(12);
    }

    private int SliderRow(Card card, int y, string title, Slider slider, Func<string> value)
    {
        var t = Dark.Label(title, _fonts.Body, Dark.Text);
        t.Location = new Point(Styled.S(CardIn), y);
        var v = Dark.Label("", _fonts.UiSemi, Dark.Text);
        v.Top = y;
        slider.Location = new Point(Styled.S(CardIn), t.Bottom + Styled.S(5));
        card.Controls.AddRange(new Control[] { t, v, slider });
        _values.Add((v, Styled.S(CardIn + CardInW), value));
        return slider.Bottom + Styled.S(14);
    }

    private Toggle MakeToggle(Action<bool> set)
    {
        var t = new Toggle(false);
        t.Changed += () => Edit(() => set(t.Checked));
        return t;
    }

    private Slider MakeSlider(int min, int max, Action<int> set)
    {
        var s = new Slider(min, max, 1, min, CardInW);
        s.Changed += () => Edit(() => set(s.Value));
        return s;
    }

    // slider is log scaled, else everything under 3200 lands in the first centimetre
    private static int ToDpi(int at) => (int)Math.Round(MouseConfig.MinDpi * Math.Pow(MouseConfig.MaxDpi / MouseConfig.MinDpi, at / 1000.0) / 50) * 50;
    private static int FromDpi(int dpi) => (int)Math.Round(1000 * Math.Log(dpi / (double)MouseConfig.MinDpi) / Math.Log(MouseConfig.MaxDpi / MouseConfig.MinDpi));

    private void Edit(Action change)
    {
        if (_suspend) return;
        change();
        _note = "";
        LoadControls();
    }

    private ContextMenuStrip NewMenu()
    {
        var menu = new ContextMenuStrip
        {
            Renderer = new DarkMenuRenderer(), BackColor = Dark.Card, ForeColor = Dark.Text, ShowImageMargin = false, Font = _fonts.Ui,
        };
        Styled.KeepFonts(menu);
        return menu;
    }

    private ContextMenuStrip ActionMenu(int n)
    {
        var menu = NewMenu();
        foreach (var (title, list) in new[] { ("Mouse", ButtonActions.Mouse), ("Media", ButtonActions.Media) })
        {
            var sub = new ToolStripMenuItem(title);
            ((ToolStripDropDownMenu)sub.DropDown).ShowImageMargin = false;
            foreach (var (name, _) in list) sub.DropDownItems.Add(name, null, (_, _) => Edit(() => _draft.Buttons[n].Action = name));
            menu.Items.Add(sub);
            Styled.KeepFonts(sub.DropDown);
        }
        // after the menu lets go of the focus
        menu.Items.Add("Keyboard key...", null, (_, _) => BeginInvoke(_action[n].Listen));
        return menu;
    }

    private ContextMenuStrip BuzzMenu(int n)
    {
        var menu = NewMenu();
        for (int i = 0; i < BuzzNames.Length; i++)
        {
            int v = i;
            menu.Items.Add(BuzzNames[i], null, (_, _) => Edit(() => _draft.Buttons[n].Buzz = v));
        }
        return menu;
    }

    // pc side only, so it saves right away like start with windows
    private void SaveAlert()
    {
        if (_suspend) return;
        foreach (var c in new[] { _draft, _saved }) (c.LowAlert, c.LowPulse, c.LowPercent) = (_lowAlert.Checked, _lowPulse.Checked, _lowPercent.Value);
        Saved?.Invoke(_saved.Clone());
        LoadControls();
    }

    private void PickColour(string now, Action<string> set)
    {
        using var dlg = new ColorDialog { Color = Colours.Parse(now), FullOpen = true, AnyColor = true };
        if (dlg.ShowDialog(this) == DialogResult.OK) Edit(() => set(Colours.Hex(dlg.Color)));
    }

    private void ShowPage(int index)
    {
        _page = index;
        _setting = -1;
        _stage.SetPicking(index == 2);
        for (int i = 0; i < _pages.Length; i++) _pages[i].Visible = i == index;
        _rail.Select(index);

        _rateArea.Hide();

        // only listens while the graph is up
        bool live = index == AccelPage;
        if (live == _fast.Enabled) return;
        _meter.ForGraph(live);
        _meter.Read(1);
        _fast.Enabled = live;
    }

    private double HandSpeed()
    {
        double got = _meter.Read(_saved.ActiveLevel.Value);
        return _saved.AccelOn && RawAccel.State == DriverState.Ready ? RawAccel.HandSpeed(_saved, got) : got;
    }

    private void SyncDriver()
    {
        var state = RawAccel.State;
        _driverAdd.Visible = state is DriverState.Missing or DriverState.Leaving;
        _driverRemove.Visible = !_driverAdd.Visible;
        bool warn = RawAccel.LastError != null || state is not DriverState.Ready;
        string note = state switch
        {
            DriverState.Missing when !RawAccel.HasRuntime => "Install gets Microsoft's Visual C++ runtime first, then click it again.",
            DriverState.Missing => "Does nothing without the driver. Installing it needs admin and a restart.",
            DriverState.NeedsRestart => "Restart Windows to finish installing the driver.",
            DriverState.Leaving => "Driver removed, it's gone after a restart.",
            _ => RawAccel.LastError ?? (_saved.AccelOn ? "Running, on the IN9 only." : "Ready."),
        };
        if (_driverNote.Text != note) _driverNote.Text = note;
        _driverNote.ForeColor = warn ? Dark.Warn : Dark.Dim;
    }

    // draft onto the controls
    private void LoadControls()
    {
        Styled.Scale = _scale;
        Dark.F = _fonts;
        _suspend = true;
        var c = _draft;
        for (int i = 0; i < MouseConfig.Levels; i++)
        {
            var l = c.Dpi[i];
            _pick[i].SetOn(c.Active == i);
            _on[i].Checked = l.On;
            _on[i].Enabled = c.Active != i;
            if (ToDpi(_slide[i].Value) != l.Value) _slide[i].Value = FromDpi(l.Value);
            if (_num[i].Value != l.Value) _num[i].Value = l.Value;
            _swatch[i].Set(Colours.Parse(l.Color));
        }
        _lift.Index = c.Lift2mm ? 1 : 0;
        _ripple.Checked = c.Ripple;
        _snap.Checked = c.AngleSnap;
        _sync.Checked = c.MotionSync;

        _mode.Index = c.LightMode;
        _colour.Set(Colours.Parse(c.LightColor));
        _colour.Enabled = c.LightMode is 1 or 2;
        _bright.Value = c.Brightness;
        _bright.Enabled = c.LightMode is 1 or 5;
        _speed.Value = c.Speed;
        _speed.Enabled = c.LightMode is 2 or 3 or 4 or 6;
        _sleep.Value = c.SleepHalfMinutes;
        _deep.Value = c.DeepSleepMinutes;
        _response.Value = c.KeyResponseMs / 2;
        foreach (var (v, right, text) in _values)
        {
            v.Text = text();
            v.Left = right - v.PreferredSize.Width;
        }

        for (int i = 0; i < _action.Length; i++)
        {
            _action[i].Text = c.Buttons[i].ToString();
            _buzz[i].Text = BuzzNames[c.Buttons[i].Buzz];
        }
        _buzzLevel.Index = c.BuzzLevel;
        _buzzApply.Checked = c.BuzzOnApply;
        _buttonNote.Visible = !_saved.ButtonsSent;
        _lowAlert.Checked = c.LowAlert;
        if (_lowPercent.Value != c.LowPercent) _lowPercent.Value = c.LowPercent;
        _lowPercent.Enabled = c.LowAlert || c.LowPulse;
        _lowPulse.Checked = c.LowPulse;
        // cant put the lights back if we never set them
        _lowPulse.Enabled = _saved.LightSent;

        _accelOn.Checked = c.AccelOn;
        _accelCurve.Index = c.AccelCurve;
        _accelStart.Value = c.AccelStart;
        _accelMax.Value = c.AccelMax / 10;
        _accelSmooth.Value = c.AccelSmooth;
        _accelBuzz.Checked = c.AccelBuzz;
        _accelBuzz.Enabled = c.AccelOn && c.BuzzLevel > 0;
        _graph.Show(c);

        _wireless.Index = c.WirelessRate - 1;
        _wired.Index = c.WiredRate - 1;
        _dpiNote.Visible = !_saved.DpiSent;
        _lightNote.Visible = !_saved.LightSent;
        _suspend = false;

        _stage.Show(c);
        SyncLive();
    }

    // which packets differ from whats on the mouse
    private static bool Same(byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b);
    private bool DpiDirty => !_draft.Dpi.Select(l => l.Color).SequenceEqual(_saved.Dpi.Select(l => l.Color)) || !Same(Packets.Dpi(_draft), Packets.Dpi(_saved));
    private bool LightDirty => _draft.LightColor != _saved.LightColor || !Same(Packets.Light(_draft), Packets.Light(_saved));
    private bool RateDirty => !Same(Packets.Rate(_draft), Packets.Rate(_saved));
    private bool ButtonsDirty => !Same(Packets.Buttons(_draft), Packets.Buttons(_saved));
    private bool BuzzDirty => _draft.BuzzLevel != _saved.BuzzLevel;

    private void SyncLive()
    {
        if (_page == AccelPage) SyncDriver();
        bool dirty = _draft.Json() != _saved.Json();
        _footer.SetStatus(_busy ? "sending..." : _note.Length > 0 ? _note : dirty ? "not applied yet" : "", _failed && !_busy);
        _footer.Revert.Enabled = dirty && !_busy;
        _footer.Apply.Enabled = !_busy;

        string battery = _mouse.Battery < 0 ? "–" : $"{_mouse.Battery}%{(_mouse.Charging ? " charging" : "")}";
        string rate = $"{Rates[_draft.WirelessRate - 1]} Hz";
        _footer.SetLive(_mouse.Awake, ("Battery", battery), ("Level", $"{_draft.Active + 1}"));
        _header.Set($"{_draft.ActiveLevel.Value} DPI  ·  {rate.ToUpperInvariant()}  ·  {battery.ToUpperInvariant()}",
            _mouse.Awake ? "Connected" : _mouse.Connected ? "Asleep" : "Dongle not found", _mouse.Awake ? Dark.Good : Dark.Dim);
    }

    // the page youre on always goes out, plus anything thats changed on the others
    private async void OnApply()
    {
        ActiveControl = null;
        // bool light = LightDirty || (_page == 1 && !_saved.LightSent);
        bool dpi = DpiDirty || _page == 0;
        bool light = LightDirty || _page == 1;
        bool rate = RateDirty || _page == 3;
        bool buttons = ButtonsDirty || _page == 2;
        bool level = BuzzDirty || _page == 2;

        if (buttons && !_draft.HasLeftClick)
        {
            _note = "One button has to stay Left Click";
            _failed = true;
            SyncLive();
            return;
        }

        // that one stays on the pc, the tray hands it to the driver
        if (_draft.Accel != _saved.Accel || _page == AccelPage)
        {
            _saved.Accel = _draft.Accel;
            Saved?.Invoke(_saved.Clone());
            _note = _saved.AccelOn && RawAccel.State != DriverState.Ready ? "Saved, but the driver isn't running" : "Saved";
            _failed = _note != "Saved";
            LoadControls();
            if (!dpi && !light && !rate && !buttons && !level && _draft.BuzzOnApply == _saved.BuzzOnApply) return;
        }

        if (!_mouse.Awake)
        {
            _note = _mouse.Connected ? "Mouse is asleep, move it and try again" : "Dongle not found";
            _failed = true;
            SyncLive();
            return;
        }
        if (!dpi && !light && !rate && !buttons && !level && _draft.BuzzOnApply == _saved.BuzzOnApply)
        {
            _note = "Nothing to send";
            _failed = false;
            SyncLive();
            return;
        }

        _busy = true;
        SyncLive();
        var c = _draft.Clone();
        var done = _saved.Clone();
        string? error = await Task.Run(() => _mouse.Together(() =>
        {
            if (_mouse.Send("begin", Packets.Bracket()) is { } b) return b;
            if (rate)
            {
                if (_mouse.Send("poll rate", Packets.Rate(c)) is { } e) return e;
                (done.WirelessRate, done.WiredRate, done.RateSent) = (c.WirelessRate, c.WiredRate, true);
            }
            if (dpi)
            {
                if (_mouse.Send("dpi", Packets.Dpi(c)) is { } e) return e;
                (done.Dpi, done.Active, done.DpiSent) = (c.Dpi, c.Active, true);
                (done.Lift2mm, done.Ripple, done.AngleSnap, done.MotionSync) = (c.Lift2mm, c.Ripple, c.AngleSnap, c.MotionSync);
            }
            if (light)
            {
                if (_mouse.Send("lighting", Packets.Light(c)) is { } e) return e;
                (done.LightMode, done.LightColor, done.Brightness, done.Speed, done.LightSent) = (c.LightMode, c.LightColor, c.Brightness, c.Speed, true);
                (done.SleepHalfMinutes, done.DeepSleepMinutes, done.KeyResponseMs) = (c.SleepHalfMinutes, c.DeepSleepMinutes, c.KeyResponseMs);
            }
            if (buttons)
            {
                if (_mouse.Send("buttons", Packets.Buttons(c)) is { } e) return e;
                (done.Buttons, done.ButtonsSent) = (c.Buttons, true);
            }

            // sending the level again is what we use to make it buzz
            done.BuzzOnApply = c.BuzzOnApply;
            if (level || c.BuzzOnApply)
            {
                if (_mouse.Send("vibration", Packets.Buzz(c)) is { } e) return e;
                (done.BuzzLevel, done.BuzzSent) = (c.BuzzLevel, true);
            }
            return _mouse.Send("end", Packets.Bracket());
        }));

        // keep what did get through even if a later one failed
        (done.LowAlert, done.LowPulse, done.LowPercent) = (_saved.LowAlert, _saved.LowPulse, _saved.LowPercent);
        _saved = done;
        (_draft.DpiSent, _draft.LightSent, _draft.RateSent) = (done.DpiSent, done.LightSent, done.RateSent);
        (_draft.ButtonsSent, _draft.BuzzSent) = (done.ButtonsSent, done.BuzzSent);
        Saved?.Invoke(done.Clone());
        _busy = false;
        _note = error ?? "Sent to the mouse";
        _failed = error != null;
        if (!IsDisposed) LoadControls();
    }

    // dpi button on the mouse itself
    public void LevelChanged(int level)
    {
        if (_draft.Active == _saved.Active) _draft.Active = level;
        _saved.Active = level;
        _draft.Dpi[_draft.Active].On = true;
        LoadControls();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // first guess at the border used the startup dpi, which cut the footer off
        Styled.Scale = _scale;
        ClientSize = Styled.Z(WinW, WinH);

        int on = 1;
        DwmSetWindowAttribute(Handle, 20, ref on, sizeof(int));
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _shown = true;
        ActiveControl = null;

        // dpi moved between building and showing. capped so it cant loop
        if (DeviceDpi == (int)MathF.Round(_dpiScale * 96f) || _round >= 3) return;
        _round++;
        _rebuildDue = true;
        BeginInvoke(Rebuild);
    }

    // layout is baked at one scale, so moving to another monitor means a fresh window
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        Log.Write($"settings window dpi {e.DeviceDpiOld} -> {e.DeviceDpiNew}");
        if (!_shown) return;
        _round = 0;
        _rebuildDue = true;
        BeginInvoke(Rebuild);
    }

    // waits for an apply or the colour picker to finish, the tick asks again
    private void Rebuild()
    {
        if (!_rebuildDue || _busy || IsDisposed || !IsWindowEnabled(Handle)) return;
        _rebuildDue = false;
        var again = new ReopenArgs(_draft.Clone(), _page, Bounds, _round);
        Close();
        Reopen?.Invoke(again);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr hWnd);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tick.Dispose();
            _fast.Dispose();
            _meter.ForGraph(false);
            _meter.ForTest(false);
        }
        base.Dispose(disposing);

        // after the controls, they draw with these right up to the end
        if (disposing) _fonts.Dispose();
    }
}
