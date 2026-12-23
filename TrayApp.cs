using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace nin9;

internal sealed class TrayApp : ApplicationContext
{
    // private const int LowBattery = 20;
    private readonly NotifyIcon _tray;
    private readonly MouseDevice _mouse = new();
    private readonly System.Windows.Forms.Timer _tick;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _menuStatus;
    private readonly ToolStripMenuItem _menuStartup;
    private readonly EventWaitHandle _wake;
    private readonly RegisteredWaitHandle _wakeReg;
    private readonly DeviceWatch _watch;
    private volatile bool _showRequested;
    private volatile bool _rescan;
    private long _lastTry;
    private bool _warned;
    private bool _sending;
    private long _nextPulse;
    private string? _accel;
    private bool _accelBusy;
    private long _nextAccel;
    private readonly SpeedMeter _meter = new();
    private bool _atTop;
    private long _nextBuzz;

    private MouseConfig _config;
    private SettingsWindow? _settings;

    public TrayApp()
    {
        _config = ConfigStore.Load();

        _menu = new ContextMenuStrip
        {
            Renderer = new DarkMenuRenderer(),
            BackColor = Dark.Card,
            ForeColor = Dark.Text,
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 9f),
        };
        _menuStatus = new ToolStripMenuItem("") { Enabled = false };
        _menuStartup = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true };
        _menuStartup.Click += (_, _) => AutoStart.Set(_menuStartup.Checked);
        var settings = new ToolStripMenuItem("Settings...");
        settings.Click += (_, _) => OpenSettings();
        var exit = new ToolStripMenuItem("Exit");
        exit.Click += (_, _) => ExitApp();
        _menu.Items.AddRange(new ToolStripItem[] { _menuStatus, new ToolStripSeparator(), settings, _menuStartup, new ToolStripSeparator(), exit });
        _menu.Opening += (_, _) =>
        {
            _menuStatus.Text = Status();
            _menuStartup.Checked = AutoStart.IsEnabled();
        };

        // the menu put winforms' context on this thread, the read thread hops over with it
        var ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _mouse.LevelChanged += i => ui.Post(_ => OnLevel(i), null);
        _mouse.TryConnect();
        _meter.Moved += OnMoved;

        _tray = new NotifyIcon { Icon = LoadIcon(SystemInformation.SmallIconSize.Width), Text = "NIN9", Visible = true, ContextMenuStrip = _menu };
        _tray.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) OpenSettings(); };

        // pool thread, so only a flag
        _wake = new EventWaitHandle(false, EventResetMode.AutoReset, Program.WakeName);
        _wakeReg = ThreadPool.RegisterWaitForSingleObject(_wake, (_, _) => _showRequested = true, null, -1, false);
        _watch = new DeviceWatch(() => _rescan = true);

        _tick = new System.Windows.Forms.Timer { Interval = 500 };
        _tick.Tick += (_, _) => Sync();
        _tick.Start();

        if (ConfigStore.LoadError != null)
        {
            _tray.ShowBalloonTip(1500, "Settings file couldn't be read", "Defaults are loaded. The old file is next to config.json as config.json.bad.", ToolTipIcon.Warning);
        }
        if (ConfigStore.FirstRun) OpenSettings();
    }

    private string Status() => !_mouse.Connected ? "Dongle not found"
        : _mouse.Battery < 0 ? "IN9 asleep"
        : $"IN9 {_mouse.Battery}%{(_mouse.Charging ? " charging" : "")}";

    private void Sync()
    {
        if (_showRequested)
        {
            _showRequested = false;
            OpenSettings();
        }

        long now = Environment.TickCount64;
        if (!_mouse.Connected && (_rescan || now - _lastTry > 3000))
        {
            _rescan = false;
            _lastTry = now;
            _mouse.TryConnect();
        }

        string tip = $"NIN9 · {Status()}";
        if (_tray.Text != tip) _tray.Text = tip;
        CheckBattery();
        SyncAccel();
        _meter.ForBuzz(_config.AccelOn && _config.AccelBuzz && _config.BuzzLevel > 0 && _accel != null);
    }

    // one buzz each time the boost tops out. has to drop under half before it can go again
    private void OnMoved(double counts)
    {
        if (!_config.AccelOn || !_config.AccelBuzz || _config.BuzzLevel == 0 || _accel == null) return;
        double share = RawAccel.Share(_config, RawAccel.HandSpeed(_config, counts / _config.ActiveLevel.Value));
        if (share < 0.5) _atTop = false;
        if (share < 0.9 || _atTop) return;
        _atTop = true;

        long now = Environment.TickCount64;
        if (now < _nextBuzz || !_mouse.Awake) return;
        _nextBuzz = now + 1000;
        var block = Packets.Buzz(_config);
        Task.Run(() => _mouse.Together(() => _mouse.Send("boost buzz", block)));
    }

    // the driver forgets on shutdown, and it needs the dpi we're on. never touched if
    // acceleration hasnt been on, someone could be running Raw Accel on their own
    private async void SyncAccel()
    {
        if (_accelBusy || Environment.TickCount64 < _nextAccel || (!_config.AccelOn && _accel == null)) return;
        var want = RawAccel.Settings(_config);
        if (want == _accel || RawAccel.State != DriverState.Ready) return;

        _accelBusy = true;
        if (await Task.Run(() => RawAccel.Push(want))) _accel = want;
        else _nextAccel = Environment.TickCount64 + 30000;
        _accelBusy = false;
    }

    // once per drain. charging or getting back 5 over arms it again
    private void CheckBattery()
    {
        int level = _mouse.Battery;
        if (level <= 0) return;
        if (_mouse.Charging || level > _config.LowPercent + 5) _warned = false;
        else if (_config.LowAlert && level <= _config.LowPercent && !_warned)
        {
            _warned = true;
            Log.Write($"battery low, {level}%");
            _tray.ShowBalloonTip(10000, "Mouse battery low", $"Your IN9 is at {level}%. Time to charge it.", ToolTipIcon.Warning);
        }

        // a little slack so it doesnt flip back and forth
        int limit = _config.LowPercent + (_config.Pulsing ? 2 : 0);
        bool want = _config.LowPulse && _config.LightSent && !_mouse.Charging && level <= limit;
        if (want != _config.Pulsing && _mouse.Awake && !_sending && Environment.TickCount64 > _nextPulse) SetPulse(want);
    }

    private async void SetPulse(bool on)
    {
        _sending = true;
        var error = await Task.Run(() => SendLight(on));
        _sending = false;
        if (error != null)
        {
            _nextPulse = Environment.TickCount64 + 10000;
            return;
        }
        _config.Pulsing = on;
        ConfigStore.Save(_config);
    }

    // breathing has no brightness of its own, so half brightness is half red
    private string? SendLight(bool pulse)
    {
        var c = _config.Clone();
        if (pulse) (c.LightMode, c.LightColor) = (2, "#800000");
        return _mouse.Together(() => _mouse.Send("begin", Packets.Bracket())
            ?? _mouse.Send(pulse ? "low battery pulse" : "normal lights", Packets.Light(c))
            ?? _mouse.Send("end", Packets.Bracket()));
    }

    private void OnLevel(int level)
    {
        // levels arent ours till we've sent them once, dont track them before that
        if (!_config.DpiSent || _config.Active == level) return;
        _config.Active = level;
        ConfigStore.Save(_config);
        _settings?.LevelChanged(level);
    }

    private void OpenSettings()
    {
        if (_settings != null)
        {
            _settings.WindowState = FormWindowState.Normal;
            _settings.Activate();
            return;
        }
        ShowSettings(null);
    }

    private void ShowSettings(SettingsWindow.ReopenArgs? from)
    {
        var w = new SettingsWindow(_mouse, _meter, _config, from);
        w.Saved += c =>
        {
            c.Pulsing = _config.Pulsing;
            if (c.LowAlert != _config.LowAlert || c.LowPercent != _config.LowPercent) _warned = false;
            _config = c;
            ConfigStore.Save(c);
        };
        w.FormClosed += (s, _) =>
        {
            if (ReferenceEquals(_settings, s)) _settings = null;
        };
        w.Reopen += ShowSettings;
        _settings = w;
        w.Show();
        w.Activate();
    }

    internal static string GetVersion()
    {
        var info = typeof(TrayApp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
        return info.Split('+')[0];
    }

    internal static Icon LoadIcon(int size)
    {
        using var s = typeof(TrayApp).Assembly.GetManifestResourceStream("nin9.ico")!;
        return new Icon(s, size, size);
    }

    private void ExitApp()
    {
        _tick.Stop();
        _settings?.Close();

        // nobody left to put the lights back after this
        if (_config.Pulsing && _mouse.Awake && SendLight(false) == null)
        {
            _config.Pulsing = false;
            ConfigStore.Save(_config);
        }
        _tray.Visible = false;
        Application.Exit();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tick.Dispose();
            _wakeReg.Unregister(null);
            _wake.Dispose();
            _watch.Dispose();
            _tray.Dispose();
            _menu.Dispose();
            _meter.Dispose();
            _mouse.Dispose();
        }
        base.Dispose(disposing);
    }
}
