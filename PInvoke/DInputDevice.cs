using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace JoyGlide
{
    /// <summary>
    /// Wraps DirectInput8 (dinput8.dll) to read DInput gamepads and normalize
    /// their data into an XInput-style struct.  Many Bluetooth controllers
    /// (e.g. GameSir Nova) only speak DInput and won't appear via the legacy
    /// winmm API, so we talk to dinput8 directly.
    /// </summary>
    public class DInputDevice : IDisposable
    {
        #region COM interface definitions

        // {BF798031-483A-4DA2-AA99-5D64ED369700}
        private static readonly Guid IID_IDirectInput8W = new(0xBF798031, 0x483A, 0x4DA2, 0xAA, 0x99, 0x5D, 0x64, 0xED, 0x36, 0x97, 0x00);

        // {54D41080-DC15-4833-A41B-748F73A38179}
        private static readonly Guid IID_IDirectInputDevice8W = new(0x54D41080, 0xDC15, 0x4833, 0xA4, 0x1B, 0x74, 0x8F, 0x73, 0xA3, 0x81, 0x79);

        // {6F1D2B70-D5A0-11CF-BFC7-444553540000} — DI8DEVCLASS_GAMECTRL
        private static readonly Guid GUID_Joystick = new(0x6F1D2B70, 0xD5A0, 0x11CF, 0xBF, 0xC7, 0x44, 0x45, 0x53, 0x54, 0x00, 0x00);
        // Pointer to custom c_dfDIJoystick2 data format constructed in unmanaged memory
        private static readonly IntPtr _lpcdiDataFormatJoystick2;

        static DInputDevice()
        {
            // Define type constants
            const uint DIDFT_AXIS = 0x00000003;
            const uint DIDFT_BUTTON = 0x0000000C;
            const uint DIDFT_POV = 0x00000010;
            const uint DIDFT_ANYINSTANCE = 0x00FFFF00;
            const uint DIDFT_OPTIONAL = 0x80000000;

            // We need 8 axes + 4 POVs + 128 buttons = 140 objects
            int numObjects = 140;
            int objSize = Marshal.SizeOf<DIOBJECTDATAFORMAT>();
            IntPtr rgodfPtr = Marshal.AllocHGlobal(numObjects * objSize);

            int index = 0;

            // 8 Axes (offsets 0, 4, 8, 12, 16, 20, 24, 28)
            for (int i = 0; i < 8; i++)
            {
                var obj = new DIOBJECTDATAFORMAT
                {
                    pguid = IntPtr.Zero,
                    dwOfs = (uint)(i * 4),
                    dwType = DIDFT_AXIS | DIDFT_ANYINSTANCE | DIDFT_OPTIONAL,
                    dwFlags = 0
                };
                Marshal.StructureToPtr(obj, new IntPtr(rgodfPtr.ToInt64() + index * objSize), false);
                index++;
            }

            // 4 POVs (offsets 32, 36, 40, 44)
            for (int i = 0; i < 4; i++)
            {
                var obj = new DIOBJECTDATAFORMAT
                {
                    pguid = IntPtr.Zero,
                    dwOfs = (uint)(32 + i * 4),
                    dwType = DIDFT_POV | DIDFT_ANYINSTANCE | DIDFT_OPTIONAL,
                    dwFlags = 0
                };
                Marshal.StructureToPtr(obj, new IntPtr(rgodfPtr.ToInt64() + index * objSize), false);
                index++;
            }

            // 128 Buttons (offsets 48 to 175)
            for (int i = 0; i < 128; i++)
            {
                var obj = new DIOBJECTDATAFORMAT
                {
                    pguid = IntPtr.Zero,
                    dwOfs = (uint)(48 + i),
                    dwType = DIDFT_BUTTON | DIDFT_ANYINSTANCE | DIDFT_OPTIONAL,
                    dwFlags = 0
                };
                Marshal.StructureToPtr(obj, new IntPtr(rgodfPtr.ToInt64() + index * objSize), false);
                index++;
            }

            // Now create the DIDATAFORMAT structure
            var df = new DIDATAFORMAT
            {
                dwSize = (uint)Marshal.SizeOf<DIDATAFORMAT>(),
                dwObjSize = (uint)objSize,
                dwFlags = 1, // DIDFT_ABSOLUTE
                dwDataSize = 272, // sizeof(DIJOYSTATE2)
                dwNumObjs = (uint)numObjects,
                rgodf = rgodfPtr
            };

            _lpcdiDataFormatJoystick2 = Marshal.AllocHGlobal(Marshal.SizeOf<DIDATAFORMAT>());
            Marshal.StructureToPtr(df, _lpcdiDataFormatJoystick2, false);

            Program.Log($"[DInput] Custom c_dfDIJoystick2 allocated: 0x{_lpcdiDataFormatJoystick2:X16}");
        }

        private const int DI_OK = 0;
        private const int DIERR_INPUTLOST = unchecked((int)0x8007001E);
        private const int DIERR_NOTACQUIRED = unchecked((int)0x8007001C);
        private const int DIERR_OTHERAPPHASPRIO = unchecked((int)0x80070005);
        private const int DIERR_GENERIC = unchecked((int)0x80004005);

        // Cooperative level flags
        private const int DISCL_EXCLUSIVE = 0x1;
        private const int DISCL_NONEXCLUSIVE = 0x2;
        private const int DISCL_FOREGROUND = 0x4;
        private const int DISCL_BACKGROUND = 0x8;

        // Device enumeration flags
        private const int DIEDFL_ATTACHEDONLY = 0x1;
        private const uint DI8DEVCLASS_GAMECTRL = 4;

        /// <summary>Device instance info returned by EnumDevices callback.</summary>
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DIDEVICEINSTANCEW
        {
            public uint dwSize;
            public Guid guidInstance;
            public Guid guidProduct;
            public uint dwDevType;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string tszInstanceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string tszProductName;
            public Guid guidFFDriver;
            public ushort wUsagePage;
            public ushort wUsage;
        }

        /// <summary>
        /// Full DirectInput joystick state (version 2).
        /// Axes are usually 0–65535 for absolute devices.
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct DIJOYSTATE2
        {
            public int lX;
            public int lY;
            public int lZ;
            public int lRx;
            public int lRy;
            public int lRz;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)]
            public int[] rglSlider;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
            public uint[] rgdwPOV;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)]
            public byte[] rgbButtons;
            public int lVX;
            public int lVY;
            public int lVZ;
            public int lVRx;
            public int lVRy;
            public int lVRz;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)]
            public int[] rglVSlider;
            public int lAX;
            public int lAY;
            public int lAZ;
            public int lARx;
            public int lARy;
            public int lARz;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)]
            public int[] rglASlider;
            public int lFX;
            public int lFY;
            public int lFZ;
            public int lFRx;
            public int lFRy;
            public int lFRz;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 2)]
            public int[] rglFSlider;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DIOBJECTDATAFORMAT
        {
            public IntPtr pguid;
            public uint dwOfs;
            public uint dwType;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DIDATAFORMAT
        {
            public uint dwSize;
            public uint dwObjSize;
            public uint dwFlags;
            public uint dwDataSize;
            public uint dwNumObjs;
            public IntPtr rgodf;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DIPROPHEADER
        {
            public uint dwSize;
            public uint dwHeaderSize;
            public uint dwObj;
            public uint dwHow;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DIPROPRANGE
        {
            public DIPROPHEADER diph;
            public int lMin;
            public int lMax;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DIDEVCAPS
        {
            public uint dwSize;
            public uint dwFlags;
            public uint dwDevType;
            public uint dwAxes;
            public uint dwButtons;
            public uint dwPOVs;
            public uint dwFFSamplePeriod;
            public uint dwFFMinTimeResolution;
            public uint dwFirmwareRevision;
            public uint dwHardwareRevision;
            public uint dwFFDriverVersion;
        }

        // --- COM vtable wrappers ---
        // We use lightweight manual wrappers so we don't need a full interop
        // assembly.  Only the methods we actually call are listed.

        [DllImport("dinput8.dll", PreserveSig = true)]
        private static extern int DirectInput8Create(
            IntPtr hinst,
            uint dwVersion,
            in Guid riidltf,
            out IntPtr ppvOut,
            IntPtr punkOuter);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string? lpModuleName);

        // Callback for EnumDevices
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int DIEnumDevicesCallback(
            in DIDEVICEINSTANCEW lpddi,
            IntPtr pvRef);

        #endregion

        #region Managed COM wrappers

        /// <summary>Minimal managed wrapper around IDirectInput8W.</summary>
        private class Di8Wrapper
        {
            private readonly IntPtr _pUnk;
            public Di8Wrapper(IntPtr pUnk) => _pUnk = pUnk;

            public int EnumDevices(uint dwDevType, DIEnumDevicesCallback callback, IntPtr pvRef, uint dwFlags)
            {
                // IDirectInput8W::EnumDevices is at vtable index 4 (0=QI, 1=AddRef, 2=Release, 3=CreateDevice, 4=EnumDevices)
                return CallVTableI4(_pUnk, 4, dwDevType, callback, pvRef, dwFlags);
            }

            public int CreateDevice(in Guid rguid, out DiDevice8Wrapper device, IntPtr punkOuter)
            {
                device = null!;
                // IDirectInput8W::CreateDevice is at vtable index 3
                IntPtr ptr = IntPtr.Zero;
                int hr = CallVTableCreateDevice(_pUnk, 3, in rguid, out ptr, punkOuter);
                if (hr >= 0 && ptr != IntPtr.Zero)
                    device = new DiDevice8Wrapper(ptr);
                return hr;
            }

            // Release is at vtable index 2 (IUnknown::Release)
            public void Release()
            {
                if (_pUnk != IntPtr.Zero)
                {
                    CallVTableRelease(_pUnk, 2);
                }
            }

            // vtable helpers — we only need two methods so keep it simple
            private static int CallVTableI4(IntPtr pUnk, int slot, uint a, DIEnumDevicesCallback b, IntPtr c, uint d)
            {
                IntPtr vtbl = Marshal.ReadIntPtr(pUnk);
                IntPtr func = Marshal.ReadIntPtr(vtbl + slot * IntPtr.Size);
                var del = Marshal.GetDelegateForFunctionPointer<EnumDevicesDelegate>(func);
                return del(pUnk, a, b, c, d);
            }

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            private delegate int EnumDevicesDelegate(
                IntPtr pThis, uint dwDevType, DIEnumDevicesCallback lpCallback,
                IntPtr pvRef, uint dwFlags);

            private static int CallVTableCreateDevice(IntPtr pUnk, int slot, in Guid rguid, out IntPtr device, IntPtr punkOuter)
            {
                IntPtr vtbl = Marshal.ReadIntPtr(pUnk);
                IntPtr func = Marshal.ReadIntPtr(vtbl + slot * IntPtr.Size);
                var del = Marshal.GetDelegateForFunctionPointer<CreateDeviceDelegate>(func);
                return del(pUnk, in rguid, out device, punkOuter);
            }

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            private delegate int CreateDeviceDelegate(
                IntPtr pThis, in Guid rguid, out IntPtr lplpDirectInputDevice, IntPtr pUnkOuter);

            private static int CallVTableRelease(IntPtr pUnk, int slot)
            {
                IntPtr vtbl = Marshal.ReadIntPtr(pUnk);
                IntPtr func = Marshal.ReadIntPtr(vtbl + slot * IntPtr.Size);
                var del = Marshal.GetDelegateForFunctionPointer<ReleaseDelegate>(func);
                return del(pUnk);
            }

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            private delegate int ReleaseDelegate(IntPtr pThis);
        }

        /// <summary>Minimal managed wrapper around IDirectInputDevice8W.</summary>
        private class DiDevice8Wrapper
        {
            private readonly IntPtr _pUnk;

            public DiDevice8Wrapper(IntPtr pUnk) => _pUnk = pUnk;

            // SetDataFormat is at vtable index 11 (0-based)
            public int SetDataFormat(IntPtr lpdf)
            {
                return CallVTableSetDataFormat(_pUnk, 11, lpdf);
            }

            // SetCooperativeLevel is at vtable index 13
            public int SetCooperativeLevel(IntPtr hwnd, uint dwFlags)
            {
                return CallVTableSetCoop(_pUnk, 13, hwnd, dwFlags);
            }

            // Acquire is at vtable index 7
            public int Acquire()
            {
                return CallVTable0(_pUnk, 7);
            }

            // Unacquire is at vtable index 8
            public int Unacquire()
            {
                return CallVTable0(_pUnk, 8);
            }

            // Poll is at vtable index 25
            public int Poll()
            {
                return CallVTable0(_pUnk, 25);
            }

            // GetDeviceState is at vtable index 9
            public int GetDeviceState(int cbData, ref DIJOYSTATE2 data)
            {
                return CallVTableGetDeviceState(_pUnk, 9, cbData, ref data);
            }

            // GetCapabilities is at vtable index 3
            public int GetCapabilities(ref DIDEVCAPS caps)
            {
                return CallVTableGetCapabilities(_pUnk, 3, ref caps);
            }

            // GetProperty is at vtable index 5
            public int GetProperty(IntPtr rguidProp, IntPtr pdiph)
            {
                return CallVTableGetProperty(_pUnk, 5, rguidProp, pdiph);
            }

            public void ReleaseComRef()
            {
                if (_pUnk != IntPtr.Zero)
                    Marshal.Release(_pUnk);
            }

            // --- vtable call helpers ---
            private static int CallVTable0(IntPtr pUnk, int slot)
            {
                IntPtr vtbl = Marshal.ReadIntPtr(pUnk);
                IntPtr func = Marshal.ReadIntPtr(vtbl + slot * IntPtr.Size);
                var del = Marshal.GetDelegateForFunctionPointer<VTable0Delegate>(func);
                return del(pUnk);
            }

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            private delegate int VTable0Delegate(IntPtr pThis);

            private static int CallVTableSetDataFormat(IntPtr pUnk, int slot, IntPtr lpdf)
            {
                IntPtr vtbl = Marshal.ReadIntPtr(pUnk);
                IntPtr func = Marshal.ReadIntPtr(vtbl + slot * IntPtr.Size);
                var del = Marshal.GetDelegateForFunctionPointer<SetDataFormatDelegate>(func);
                return del(pUnk, lpdf);
            }

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            private delegate int SetDataFormatDelegate(IntPtr pThis, IntPtr lpdf);

            private static int CallVTableSetCoop(IntPtr pUnk, int slot, IntPtr hwnd, uint dwFlags)
            {
                IntPtr vtbl = Marshal.ReadIntPtr(pUnk);
                IntPtr func = Marshal.ReadIntPtr(vtbl + slot * IntPtr.Size);
                var del = Marshal.GetDelegateForFunctionPointer<SetCoopDelegate>(func);
                return del(pUnk, hwnd, dwFlags);
            }

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            private delegate int SetCoopDelegate(IntPtr pThis, IntPtr hwnd, uint dwFlags);

            private static int CallVTableGetDeviceState(IntPtr pUnk, int slot, int cbData, ref DIJOYSTATE2 data)
            {
                IntPtr vtbl = Marshal.ReadIntPtr(pUnk);
                IntPtr func = Marshal.ReadIntPtr(vtbl + slot * IntPtr.Size);
                var del = Marshal.GetDelegateForFunctionPointer<GetDeviceStateDelegate>(func);
                return del(pUnk, cbData, ref data);
            }

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            private delegate int GetDeviceStateDelegate(IntPtr pThis, int cbData, ref DIJOYSTATE2 data);

            private static int CallVTableGetProperty(IntPtr pUnk, int slot, IntPtr rguid, IntPtr pdiph)
            {
                IntPtr vtbl = Marshal.ReadIntPtr(pUnk);
                IntPtr func = Marshal.ReadIntPtr(vtbl + slot * IntPtr.Size);
                var del = Marshal.GetDelegateForFunctionPointer<GetPropertyDelegate>(func);
                return del(pUnk, rguid, pdiph);
            }

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            private delegate int GetPropertyDelegate(IntPtr pThis, IntPtr rguidProp, IntPtr pdiph);

            private static int CallVTableGetCapabilities(IntPtr pUnk, int slot, ref DIDEVCAPS caps)
            {
                IntPtr vtbl = Marshal.ReadIntPtr(pUnk);
                IntPtr func = Marshal.ReadIntPtr(vtbl + slot * IntPtr.Size);
                var del = Marshal.GetDelegateForFunctionPointer<GetCapabilitiesDelegate>(func);
                return del(pUnk, ref caps);
            }

            [UnmanagedFunctionPointer(CallingConvention.StdCall)]
            private delegate int GetCapabilitiesDelegate(IntPtr pThis, ref DIDEVCAPS lpDIDevCaps);
        }

        #endregion

        #region Axis mapping configuration

        public enum AxisSource { None, X, Y, Z, Rx, Ry, Rz, Slider0, Slider1 }

        #endregion

        #region Public state struct

        public struct DI_STATE
        {
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public ushort wButtons;
            public bool Connected;
        }

        #endregion

        #region Per-device cache & lifetime

        private DiDevice8Wrapper? _device;
        private bool _acquired;
        private Guid _deviceGuid;
        private string _productName = "";

        public Guid Guid => _deviceGuid;
        public string ProductName => _productName;

        // DirectInput default axis range is always 0 to 65535
        private const int DI_RANGE_MIN = 0;
        private const int DI_RANGE_MAX = 65535;

        private bool _hasX, _hasY, _hasZ, _hasRx, _hasRy, _hasRz, _hasSlider0, _hasSlider1;
        private int _numButtons;
        private bool _loggedTriggerAutoDetect;
        private DateTime _lastStateHrLogTime = DateTime.MinValue;
        private long _lastAxisDiagMs;

        public bool IsConnected => _device != null;

        public bool IsAsusAllyController =>
            !string.IsNullOrEmpty(_productName) &&
            (_productName.Contains("ROG Xbox Ally", StringComparison.OrdinalIgnoreCase) ||
             _productName.Contains("Asus Xbox", StringComparison.OrdinalIgnoreCase));

        // Axis-less phantom interfaces (see Initialize). They stay enumerated for as
        // long as the pad is attached, so without this the 5 s rescan re-created and
        // re-rejected each one forever, writing four log lines every time.
        private static readonly HashSet<Guid> _phantomGuids = new();

        /// <summary>
        /// Drop remembered phantom interfaces that are no longer attached, so a
        /// reconnected device is examined (and logged) afresh.
        /// </summary>
        internal static void ForgetPhantomsExcept(IEnumerable<Guid> attached)
        {
            lock (_phantomGuids)
            {
                if (_phantomGuids.Count > 0) _phantomGuids.IntersectWith(attached);
            }
        }

        /// <summary>
        /// Enumerate all attached DInput game controllers.
        /// </summary>
        public static List<(Guid Guid, string Name)> EnumerateDevices()
        {
            var list = new List<(Guid Guid, string Name)>();
            try
            {
                int hr = DirectInput8Create(
                    GetModuleHandle(null),
                    0x0800, // DIRECTINPUT_VERSION 0x0800
                    in IID_IDirectInput8W,
                    out IntPtr di8Ptr,
                    IntPtr.Zero);

                if (hr < 0 || di8Ptr == IntPtr.Zero)
                {
                    Program.Log($"[DInput] DirectInput8Create failed during enumeration: hr=0x{hr:X8}");
                    return list;
                }

                var di8 = new Di8Wrapper(di8Ptr);
                var callback = new DIEnumDevicesCallback((in DIDEVICEINSTANCEW inst, IntPtr pv) =>
                {
                    list.Add((inst.guidInstance, inst.tszProductName));
                    return 1; // DIENUM_CONTINUE
                });

                hr = di8.EnumDevices(DI8DEVCLASS_GAMECTRL, callback, IntPtr.Zero, DIEDFL_ATTACHEDONLY);
                di8.Release();
            }
            catch (Exception ex)
            {
                Program.Log($"[DInput] EnumerateDevices exception: {ex}");
            }
            return list;
        }

        /// <summary>
        /// Try to open the specified DInput gamepad.
        /// Returns true on success.
        /// </summary>
        public bool Initialize(Guid guid, string productName)
        {
            if (_device != null) return true;
            lock (_phantomGuids)
            {
                if (_phantomGuids.Contains(guid)) return false;
            }

            try
            {
                // Create IDirectInput8W
                int hr = DirectInput8Create(
                    GetModuleHandle(null),
                    0x0800, // DIRECTINPUT_VERSION 0x0800
                    in IID_IDirectInput8W,
                    out IntPtr di8Ptr,
                    IntPtr.Zero);

                if (hr < 0 || di8Ptr == IntPtr.Zero)
                {
                    Program.Log($"[DInput] DirectInput8Create failed: hr=0x{hr:X8}");
                    return false;
                }

                var di8 = new Di8Wrapper(di8Ptr);

                Program.Log($"[DInput] Initializing device: \"{productName}\" ({guid})");

                // Create device
                hr = di8.CreateDevice(in guid, out var dev, IntPtr.Zero);
                di8.Release();
                if (hr < 0 || dev == null)
                {
                    Program.Log($"[DInput] CreateDevice failed for {guid}: hr=0x{hr:X8}");
                    return false;
                }

                // Set standard joystick data format
                hr = dev.SetDataFormat(_lpcdiDataFormatJoystick2);
                if (hr < 0)
                {
                    Program.Log($"[DInput] SetDataFormat failed: hr=0x{hr:X8}");
                    dev.ReleaseComRef();
                    return false;
                }

                // Set cooperative level (background + non-exclusive) using main UI thread's window handle
                IntPtr hwnd = Program.TrayWindowHandle != IntPtr.Zero ? Program.TrayWindowHandle : Program.GetDesktopWindow();
                Program.Log($"[DInput] SetCooperativeLevel call: hwnd=0x{hwnd:X16}, TrayWindowHandle=0x{Program.TrayWindowHandle:X16}, DISCL=0x{(DISCL_BACKGROUND | DISCL_NONEXCLUSIVE):X8}");
                hr = dev.SetCooperativeLevel(hwnd, (uint)(DISCL_BACKGROUND | DISCL_NONEXCLUSIVE));
                if (hr < 0)
                {
                    Program.Log($"[DInput] SetCooperativeLevel failed: hr=0x{hr:X8}");
                    dev.ReleaseComRef();
                    return false;
                }

                _device = dev;
                _deviceGuid = guid;
                _productName = productName;
                _acquired = false;

                // Query device capabilities
                _numButtons = 12; // default fallback
                var caps = new DIDEVCAPS();
                caps.dwSize = (uint)Marshal.SizeOf<DIDEVCAPS>();
                int capsHr = dev.GetCapabilities(ref caps);
                if (capsHr >= 0)
                {
                    _numButtons = (int)caps.dwButtons;
                    Program.Log($"[DInput] Device \"{productName}\" capabilities: Axes={caps.dwAxes}, Buttons={caps.dwButtons}, POVs={caps.dwPOVs}");

                    // Some devices (notably the ROG Ally) expose several DInput
                    // interface collections for one physical pad; only one carries
                    // the real axes/buttons and the rest report Axes=0 (and sometimes
                    // garbage button counts). Reject the axis-less phantom interfaces
                    // so we don't poll and merge junk — a real gamepad always has axes.
                    if (caps.dwAxes == 0)
                    {
                        Program.Log($"[DInput] Rejecting \"{productName}\" ({guid}) — no axes (phantom interface).");
                        lock (_phantomGuids) _phantomGuids.Add(guid);
                        dev.ReleaseComRef();
                        return false;
                    }
                }
                else
                {
                    Program.Log($"[DInput] GetCapabilities failed: hr=0x{capsHr:X8}");
                }

                // Query supported axes
                _hasX = IsAxisSupported(AxisSource.X);
                _hasY = IsAxisSupported(AxisSource.Y);
                _hasZ = IsAxisSupported(AxisSource.Z);
                _hasRx = IsAxisSupported(AxisSource.Rx);
                _hasRy = IsAxisSupported(AxisSource.Ry);
                _hasRz = IsAxisSupported(AxisSource.Rz);
                _hasSlider0 = IsAxisSupported(AxisSource.Slider0);
                _hasSlider1 = IsAxisSupported(AxisSource.Slider1);

                var supportedAxes = new List<string>();
                if (_hasX) supportedAxes.Add("X");
                if (_hasY) supportedAxes.Add("Y");
                if (_hasZ) supportedAxes.Add("Z");
                if (_hasRx) supportedAxes.Add("Rx");
                if (_hasRy) supportedAxes.Add("Ry");
                if (_hasRz) supportedAxes.Add("Rz");
                if (_hasSlider0) supportedAxes.Add("Slider0");
                if (_hasSlider1) supportedAxes.Add("Slider1");
                Program.Log($"[DInput] Supported axes for \"{productName}\": {string.Join(", ", supportedAxes)}");

                return true;
            }
            catch (Exception ex)
            {
                Program.Log($"[DInput] Initialize exception for {guid}: {ex}");
                DisposeDevice();
                return false;
            }
        }

        /// <summary>
        /// Read current joystick state.  Returns Connected=false when the
        /// device is lost.
        /// </summary>
        public DI_STATE GetState(
            int deadzone = 4000,
            AxisSource mapLX = AxisSource.X,
            AxisSource mapLY = AxisSource.Y,
            AxisSource mapRX = AxisSource.Z,
            AxisSource mapRY = AxisSource.Rz,
            AxisSource mapLT = AxisSource.None,
            AxisSource mapRT = AxisSource.None,
            bool trigIsCombined = false,
            bool logDiag = false)
        {
            DI_STATE result = default;
            if (_device == null)
            {
                result.Connected = false;
                return result;
            }

            try
            {
                // Poll the device
                _device.Poll();

                // Acquire if needed
                if (!_acquired)
                {
                    int hr = _device.Acquire();
                    if (hr < 0)
                    {
                        // Can't acquire yet — not an error, just wait
                        result.Connected = true; // keep trying
                        return result;
                    }
                    _acquired = true;
                }

                var js = new DIJOYSTATE2();
                int stateHr = _device.GetDeviceState(Marshal.SizeOf<DIJOYSTATE2>(), ref js);

                if (stateHr >= 0 && logDiag)
                {
                    string buttonStr = "";
                    if (js.rgbButtons != null)
                    {
                        var pressed = new System.Collections.Generic.List<int>();
                        for (int i = 0; i < js.rgbButtons.Length; i++)
                        {
                            if (js.rgbButtons[i] != 0) pressed.Add(i);
                        }
                        buttonStr = string.Join(",", pressed);
                    }
                    Program.Log($"[DInput Diag] \"{_productName}\" raw axes: X={js.lX}, Y={js.lY}, Z={js.lZ}, Rx={js.lRx}, Ry={js.lRy}, Rz={js.lRz}. Pressed Buttons: [{buttonStr}]");
                }

                if (stateHr == DIERR_INPUTLOST || stateHr == DIERR_NOTACQUIRED)
                {
                    _acquired = false;
                    result.Connected = true; // still connected, will re-acquire next poll
                    if ((DateTime.UtcNow - _lastStateHrLogTime).TotalMilliseconds >= 1000)
                    {
                        _lastStateHrLogTime = DateTime.UtcNow;
                        Program.Log($"[DInput] GetDeviceState returned error: 0x{stateHr:X8} (Not Acquired/Input Lost) for \"{_productName}\"");
                    }
                    return result;
                }

                if (stateHr < 0)
                {
                    result.Connected = true;
                    return result;
                }

                result.Connected = true;

                // --- Map axes ---
                AutoDetectRightStick(ref mapRX, ref mapRY);

                // The ROG (Xbox) Ally's DInput interface puts the RIGHT STICK on
                // Rx (horizontal) and Z (vertical). Rz/Ry are non-stick half-range
                // axes, so the generic config default (RX=Z, RY=Rz) maps the vertical
                // onto a dead axis and treats Z as horizontal — exactly the "up/down
                // moves the cursor left/right, left/right does nothing" symptom.
                // Measured empirically: only Z and Rx sweep the full 0..65535 range.
                if (IsAsusAllyController)
                {
                    mapRX = AxisSource.Rx;
                    mapRY = AxisSource.Z;
                }

                // Auto-detect triggers if they are configured as None
                if (mapLT == AxisSource.None && mapRT == AxisSource.None)
                {
                    if (_hasZ && mapRX != AxisSource.Z && mapRY != AxisSource.Z)
                    {
                        mapLT = AxisSource.Z;
                        mapRT = AxisSource.Z;
                        trigIsCombined = true;
                        if (!_loggedTriggerAutoDetect)
                        {
                            _loggedTriggerAutoDetect = true;
                            Program.Log($"[DInput] Auto-detected triggers for \"{_productName}\" on combined Z axis.");
                        }
                    }
                }

                result.sThumbLX = MapAxis(js, mapLX, deadzone);
                result.sThumbRX = MapAxis(js, mapRX, deadzone);
                // DirectInput Y axes are positive-DOWN, but XInput — and the entire
                // downstream pipeline (right-stick mouse, left-stick arrows) — assume
                // positive-UP. Negate the Y axes so a pad read over DInput behaves
                // identically to the same pad over XInput; otherwise pushing the right
                // stick up moves the cursor DOWN (inverted vertical aim).
                result.sThumbLY = InvertAxis(MapAxis(js, mapLY, deadzone));
                result.sThumbRY = InvertAxis(MapAxis(js, mapRY, deadzone));

                // --- Triggers ---
                if (mapLT != AxisSource.None)
                {
                    int ltRaw = GetAxisRaw(js, mapLT);
                    if (trigIsCombined && mapLT == mapRT)
                    {
                        // Combined: below mid = LT, above mid = RT
                        const int mid = 32767;
                        if (ltRaw < mid)
                            result.bLeftTrigger = (byte)Math.Clamp((mid - ltRaw) * 255 / mid, 0, 255);
                        else
                            result.bRightTrigger = (byte)Math.Clamp((ltRaw - mid) * 255 / (65535 - mid), 0, 255);
                    }
                    else
                    {
                        result.bLeftTrigger = (byte)Math.Clamp(ltRaw * 255 / 65535, 0, 255);
                    }
                }
                if (!trigIsCombined && mapRT != AxisSource.None && mapRT != mapLT)
                {
                    int rtRaw = GetAxisRaw(js, mapRT);
                    result.bRightTrigger = (byte)Math.Clamp(rtRaw * 255 / 65535, 0, 255);
                }

                // --- Buttons ---
                ushort wButtons = 0;
                if (js.rgbButtons != null)
                {
                    bool isModernLayout = _numButtons >= 11;
                    for (int i = 0; i < Math.Min(js.rgbButtons.Length, 32); i++)
                    {
                        if (js.rgbButtons[i] != 0)
                        {
                            if (isModernLayout)
                            {
                                ushort mask = i switch
                                {
                                    0 => 0x1000, // A
                                    1 => 0x2000, // B
                                    2 => 0x4000, // X
                                    3 => 0x8000, // Y
                                    4 => 0x0100, // LB
                                    5 => 0x0200, // RB
                                    8 => 0x0020, // Back / Select
                                    9 => 0x0010, // Start
                                    10 => 0x0040, // LStickClick
                                    11 => 0x0080, // RStickClick
                                    _ => 0
                                };
                                wButtons |= mask;
                            }
                            else
                            {
                                if (DefaultButtonMap.TryGetValue(i, out ushort mask))
                                    wButtons |= mask;
                            }
                        }
                    }

                    // Digital trigger support for modern controllers (ZL/ZR or L2/R2)
                    if (isModernLayout)
                    {
                        if (js.rgbButtons.Length > 6 && js.rgbButtons[6] != 0)
                            result.bLeftTrigger = 255;
                        if (js.rgbButtons.Length > 7 && js.rgbButtons[7] != 0)
                            result.bRightTrigger = 255;
                    }
                }

                // --- DPad from POV ---
                if (js.rgdwPOV != null && js.rgdwPOV.Length > 0)
                    wButtons |= PovToDpadButtons(js.rgdwPOV[0]);

                result.wButtons = wButtons;

                // Diagnostic: when the stick is clearly being pushed, dump the raw
                // axes (gated behind verbose logging so it never floods a normal
                // session). Useful for mapping which physical direction drives which
                // DInput axis on an unfamiliar controller.
                int dX = Math.Abs(js.lX - 32767), dY = Math.Abs(js.lY - 32767), dZ = Math.Abs(js.lZ - 32767);
                int dRx = Math.Abs(js.lRx - 32767), dRy = Math.Abs(js.lRy - 32767), dRz = Math.Abs(js.lRz - 32767);
                int maxDev = Math.Max(Math.Max(Math.Max(dX, dY), Math.Max(dZ, dRx)), Math.Max(dRy, dRz));
                long nowMs = Environment.TickCount64;
                if (maxDev > 12000 && nowMs - _lastAxisDiagMs >= 150)
                {
                    _lastAxisDiagMs = nowMs;
                    Program.LogVerbose($"[AxisDiag] X={js.lX} Y={js.lY} Z={js.lZ} Rx={js.lRx} Ry={js.lRy} Rz={js.lRz}");
                }

                return result;
            }
            catch (Exception ex)
            {
                Program.Log($"[DInput] GetState exception: {ex.Message}");
                DisposeDevice();
                result.Connected = false;
                return result;
            }
        }

        private void DisposeDevice()
        {
            try
            {
                if (_device != null)
                {
                    if (_acquired)
                    {
                        _device.Unacquire();
                        _acquired = false;
                    }
                    _device.ReleaseComRef();
                    _device = null;
                }
            }
            catch { }
        }

        public void Dispose()
        {
            DisposeDevice();
        }

        #endregion

        #region Normalization helpers

        private bool IsAxisPresent(AxisSource src) => src switch
        {
            AxisSource.X => _hasX,
            AxisSource.Y => _hasY,
            AxisSource.Z => _hasZ,
            AxisSource.Rx => _hasRx,
            AxisSource.Ry => _hasRy,
            AxisSource.Rz => _hasRz,
            AxisSource.Slider0 => _hasSlider0,
            AxisSource.Slider1 => _hasSlider1,
            _ => false
        };

        private bool IsAxisSupported(AxisSource src)
        {
            if (src == AxisSource.None) return false;
            if (_device == null) return false;

            uint offset = src switch
            {
                AxisSource.X => 0,
                AxisSource.Y => 4,
                AxisSource.Z => 8,
                AxisSource.Rx => 12,
                AxisSource.Ry => 16,
                AxisSource.Rz => 20,
                AxisSource.Slider0 => 24,
                AxisSource.Slider1 => 28,
                _ => uint.MaxValue
            };

            if (offset == uint.MaxValue) return false;

            var pr = new DIPROPRANGE
            {
                diph = new DIPROPHEADER
                {
                    dwSize = (uint)Marshal.SizeOf<DIPROPRANGE>(),
                    dwHeaderSize = (uint)Marshal.SizeOf<DIPROPHEADER>(),
                    dwObj = offset,
                    dwHow = 1 // DIPH_BYOFFSET
                }
            };

            IntPtr ptr = Marshal.AllocHGlobal(Marshal.SizeOf<DIPROPRANGE>());
            Marshal.StructureToPtr(pr, ptr, false);

            int hr = _device.GetProperty(new IntPtr(4), ptr); // DIPROP_RANGE = 4
            Marshal.FreeHGlobal(ptr);

            return hr >= 0;
        }

        private void AutoDetectRightStick(ref AxisSource mapRX, ref AxisSource mapRY)
        {
            if (IsAxisPresent(mapRX) && IsAxisPresent(mapRY))
                return;

            if (_hasZ && _hasRz)
            {
                mapRX = AxisSource.Z;
                mapRY = AxisSource.Rz;
            }
            else if (_hasRx && _hasRy)
            {
                mapRX = AxisSource.Rx;
                mapRY = AxisSource.Ry;
            }
            else if (_hasZ && _hasRx)
            {
                mapRX = AxisSource.Z;
                mapRY = AxisSource.Rx;
            }
            else if (_hasRx && _hasRz)
            {
                mapRX = AxisSource.Rx;
                mapRY = AxisSource.Rz;
            }
        }

        private int GetAxisRaw(in DIJOYSTATE2 js, AxisSource src)
        {
            if (!IsAxisPresent(src)) return 32767; // Return center value if the axis doesn't exist on the controller!

            return src switch
            {
                AxisSource.X => js.lX,
                AxisSource.Y => js.lY,
                AxisSource.Z => js.lZ,
                AxisSource.Rx => js.lRx,
                AxisSource.Ry => js.lRy,
                AxisSource.Rz => js.lRz,
                AxisSource.Slider0 => js.rglSlider != null && js.rglSlider.Length > 0 ? js.rglSlider[0] : 32767,
                AxisSource.Slider1 => js.rglSlider != null && js.rglSlider.Length > 1 ? js.rglSlider[1] : 32767,
                _ => 32767,
            };
        }

        // Flip an axis value, guarding against short.MinValue (-32768) overflow.
        // MapAxis only ever returns -32767..32767, but stay safe regardless.
        private static short InvertAxis(short v) => v == short.MinValue ? short.MaxValue : (short)(-v);

        private short MapAxis(in DIJOYSTATE2 js, AxisSource src, int deadzone)
        {
            if (src == AxisSource.None) return 0;

            int raw = GetAxisRaw(js, src);
            const int mid = 32767;
            int centered = raw - mid;
            if (Math.Abs(centered) < deadzone) return 0;

            int halfRange = 32767 - deadzone;
            if (halfRange <= 0) return 0;

            int sign = Math.Sign(centered);
            int absVal = Math.Abs(centered) - deadzone;
            int scaled = absVal * 32767 / halfRange;
            if (scaled > 32767) scaled = 32767;
            return (short)(sign * scaled);
        }

        #endregion

        #region Button mapping (DInput → XInput bitmask)

        private static readonly Dictionary<int, ushort> DefaultButtonMap = new()
        {
            { 0,  0x1000 }, // A
            { 1,  0x2000 }, // B
            { 2,  0x4000 }, // X
            { 3,  0x8000 }, // Y
            { 4,  0x0100 }, // LB
            { 5,  0x0200 }, // RB
            { 6,  0x0020 }, // Back / Select
            { 7,  0x0010 }, // Start
            { 8,  0x0040 }, // LStickClick
            { 9,  0x0080 }, // RStickClick
        };

        private static ushort PovToDpadButtons(uint pov)
        {
            if ((pov & 0xFFFF) == 0xFFFF) return 0;
            ushort buttons = 0;
            if (pov >= 31500 || pov <= 4500) buttons |= 0x0001; // Up
            if (pov >= 4500 && pov <= 13500) buttons |= 0x0008; // Right
            if (pov >= 13500 && pov <= 22500) buttons |= 0x0002; // Down
            if (pov >= 22500 && pov <= 31500) buttons |= 0x0004; // Left
            return buttons;
        }

        #endregion
    }
}
