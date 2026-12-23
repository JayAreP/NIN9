using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace nin9;

// the 2.4G dongle. col03 talks to us (battery, dpi button), col04 takes settings and
// never answers
internal sealed class MouseDevice : IDisposable
{
    private const string Id = "vid_1d57&pid_fa65&mi_02&";
    private const byte Model = 0x90;

    private SafeFileHandle? _status;
    private volatile bool _open;
    private volatile bool _stopping;
    private long _lastSeen;
    private readonly object _gate = new();

    // battery percent, -1 till the first report
    public int Battery { get; private set; } = -1;
    public bool Charging { get; private set; }

    public bool Connected => _open;

    // it reports every 2-4s while its awake
    public bool Awake => _open && Environment.TickCount64 - Interlocked.Read(ref _lastSeen) < 10000;

    // dpi button on the mouse, 0 based. comes in off the read thread
    public event Action<int>? LevelChanged;

    public bool TryConnect()
    {
        if (_open) return true;
        var path = Find("col03");
        if (path == null) return false;

        var h = CreateFile(path, GenericRead, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (h.IsInvalid)
        {
            Log.Write($"status channel wont open, error {Marshal.GetLastWin32Error()}");
            h.Dispose();
            return false;
        }

        _status = h;
        _open = true;
        Log.Write("mouse connected");
        new Thread(() => ReadLoop(h)) { IsBackground = true, Name = "mouse status" }.Start();
        return true;
    }

    private void ReadLoop(SafeFileHandle h)
    {
        var b = new byte[5];
        while (!_stopping && ReadFile(h, b, b.Length, out int n, IntPtr.Zero))
        {
            if (n < 5) continue;

            // battery every 2s would flood it, everything else is worth seeing
            if (b[2] != 0x40) Log.Write($"mouse says {BitConverter.ToString(b)}");
            if (b[1] != Model) continue;
            Interlocked.Exchange(ref _lastSeen, Environment.TickCount64);

            if (b[2] == 0x40)
            {
                Charging = b[3] != 1;
                Battery = Math.Min((int)b[4], 100);
            }
            else if (b[2] == 0x10 && b[3] is >= 1 and <= MouseConfig.Levels)
            {
                LevelChanged?.Invoke(b[3] - 1);
            }
        }

        _open = false;
        Battery = -1;
        h.Dispose();
        if (!_stopping) Log.Write("mouse gone");
    }

    // apply and the low battery pulse both send a few in a row, dont let them mix
    public string? Together(Func<string?> sends)
    {
        lock (_gate) return sends();
    }

    // null = went out. that only means the dongle took it, the mouse never confirms
    public string? Send(string what, byte[] block)
    {
        var path = Find("col04");
        if (path == null) return "Mouse not found";

        using var h = CreateFile(path, GenericWrite, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (h.IsInvalid) return $"Can't open the mouse, error {Marshal.GetLastWin32Error()}";

        var f = Packets.Frame(block);
        bool ok = WriteFile(h, f, f.Length, out _, IntPtr.Zero);
        int err = Marshal.GetLastWin32Error();
        Log.Write($"{what}: {BitConverter.ToString(f, 0, f[1])} {(ok ? "sent" : $"failed, error {err}")}");

        // HUB waits this long between writes too
        Thread.Sleep(500);
        return ok ? null : $"The mouse didn't take it, error {err}";
    }

    private static string? Find(string col)
    {
        HidD_GetHidGuid(out var hid);
        if (CM_Get_Device_Interface_List_Size(out uint len, ref hid, null, 0) != 0 || len < 2) return null;
        var buf = new char[len];
        if (CM_Get_Device_Interface_List(ref hid, null, buf, len, 0) != 0) return null;

        return new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault(p => p.Contains(Id + col, StringComparison.OrdinalIgnoreCase));
    }

    public void Dispose()
    {
        _stopping = true;
        if (_open && _status is { IsClosed: false }) CancelIoEx(_status, IntPtr.Zero);
    }

    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint ShareReadWrite = 3;
    private const uint OpenExisting = 3;

    [DllImport("hid.dll")]
    private static extern void HidD_GetHidGuid(out Guid guid);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_Device_Interface_List_SizeW")]
    private static extern int CM_Get_Device_Interface_List_Size(out uint len, ref Guid cls, string? id, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, EntryPoint = "CM_Get_Device_Interface_ListW")]
    private static extern int CM_Get_Device_Interface_List(ref Guid cls, string? id, [Out] char[] buf, uint len, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadFile(SafeFileHandle h, [Out] byte[] buf, int len, out int read, IntPtr ov);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WriteFile(SafeFileHandle h, byte[] buf, int len, out int wrote, IntPtr ov);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CancelIoEx(SafeFileHandle h, IntPtr ov);
}
