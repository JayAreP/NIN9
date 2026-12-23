using System.Windows.Forms;

namespace nin9;

// hidden top level window, DBT_DEVNODES_CHANGED gets broadcast to every one of those.
// a message-only window would NOT get it
internal sealed class DeviceWatch : NativeWindow, IDisposable
{
    private const int WmDeviceChange = 0x0219;
    private const int DbtDevNodesChanged = 0x0007;

    private readonly Action _changed;

    public DeviceWatch(Action changed)
    {
        _changed = changed;
        CreateHandle(new CreateParams { Caption = "NIN9DeviceWatch" });
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmDeviceChange && m.WParam == (nint)DbtDevNodesChanged) _changed();
        base.WndProc(ref m);
    }

    public void Dispose() => DestroyHandle();
}
