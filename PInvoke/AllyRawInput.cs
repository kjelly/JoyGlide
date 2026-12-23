using System.Runtime.InteropServices;
using System.Text;
using static JoyGlide.XInputNative;

namespace JoyGlide;

// Reuse the existing hidden tray HWND. No keyboard or mouse registration,
// input grabbing, or change to the controller's hardware mode.
internal sealed class AllyRawInput : Form
{
    private const int WM_INPUT = 0xFF, WM_INPUT_DEVICE_CHANGE = 0xFE;
    private const uint InputSink = 0x100, DeviceNotify = 0x2000, Remove = 1;
    private static readonly uint HeaderSize = (uint)(8 + 2 * IntPtr.Size);
    private readonly byte[] _buffer = new byte[4096];
    private readonly object _sync = new();
    private IntPtr _device;
    private XINPUT_GAMEPAD _latest;
    private bool _enabled, _received, _reportedActivity;

    [StructLayout(LayoutKind.Sequential)]
    private struct Registration
    {
        public ushort Page, Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(in Registration device, uint count, uint size);

    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(IntPtr input, uint command, [Out] byte[] data,
        ref uint size, uint headerSize);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetRawInputDeviceInfo(IntPtr device, uint command,
        StringBuilder name, ref uint length);

    internal void SetEnabled(bool enabled)
    {
        if (_enabled == enabled || IsDisposed) return;
        var registration = new Registration
        {
            Page = 1, Usage = 5, Flags = enabled ? InputSink | DeviceNotify : Remove,
            Target = enabled ? Handle : IntPtr.Zero
        };
        if (!RegisterRawInputDevices(registration, 1, (uint)Marshal.SizeOf<Registration>()))
        {
            Program.Log($"[AllyRaw] Registration failed: {Marshal.GetLastWin32Error()}");
            return;
        }
        _enabled = enabled;
        ClearReading();
        Program.Log($"[AllyRaw] Gamepad input sink enabled={enabled}");
    }

    private void ClearReading()
    {
        _device = IntPtr.Zero;
        _reportedActivity = false;
        lock (_sync) { _received = false; _latest = default; }
    }

    internal bool TrySubstitute(ref XINPUT_GAMEPAD pad)
    {
        lock (_sync)
        {
            if (!AllyGamepadReport.IsNeutral(pad))
            {
                // A fresh XInput action takes priority. Never replay an older
                // raw button press after XInput delivers its release.
                _received = false;
                return false;
            }
            if (!_received) return false;
            pad = _latest;
            return true;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (_enabled && m.Msg == WM_INPUT)
            ReadGamepad(m.LParam);
        else if (m.Msg == WM_INPUT_DEVICE_CHANGE && m.LParam == _device && m.WParam == 2)
            ClearReading();
        base.WndProc(ref m);
    }

    private void ReadGamepad(IntPtr input)
    {
        uint size = (uint)_buffer.Length;
        uint copied = GetRawInputData(input, 0x10000003, _buffer, ref size, HeaderSize);
        int offset = (int)HeaderSize;
        if (copied > _buffer.Length || copied < offset + 8 || BitConverter.ToUInt32(_buffer) != 2) return;
        uint stride = BitConverter.ToUInt32(_buffer, offset);
        uint count = BitConverter.ToUInt32(_buffer, offset + 4);
        if (stride != AllyGamepadReport.Size || count == 0 || count > (copied - offset - 8) / stride) return;

        IntPtr handle = IntPtr.Size == 8 ? new IntPtr(BitConverter.ToInt64(_buffer, 8))
            : new IntPtr(BitConverter.ToInt32(_buffer, 8));
        if (handle == IntPtr.Zero) return;
        if (_device != handle)
        {
            var name = new StringBuilder(512);
            uint length = (uint)name.Capacity;
            if (GetRawInputDeviceInfo(handle, 0x20000007, name, ref length) == uint.MaxValue ||
                !name.ToString().Contains("VID_0B05&PID_1B4C&MI_05&IG_00", StringComparison.OrdinalIgnoreCase))
                return;
            _device = handle;
            Program.Log("[AllyRaw] Received built-in Ally gamepad report");
        }
        int last = offset + 8 + (int)((count - 1) * stride);
        if (!AllyGamepadReport.TryDecode(_buffer.AsSpan(last, (int)stride), out var pad)) return;
        if (!_reportedActivity && (pad.wButtons != 0 || pad.bLeftTrigger > 30 || pad.bRightTrigger > 30 ||
            Math.Abs((int)pad.sThumbRX) > 8000 || Math.Abs((int)pad.sThumbRY) > 8000))
        {
            _reportedActivity = true;
            Program.Log("[AllyRaw] First active gamepad input");
        }
        lock (_sync) { _latest = pad; _received = true; }
    }
}
