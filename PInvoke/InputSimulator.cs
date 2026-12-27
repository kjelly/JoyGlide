using System;
using System.Runtime.InteropServices;

namespace JoyGlide
{
    public static class InputSimulator
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public UINPUT u;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct UINPUT
        {
            [FieldOffset(0)]
            public MOUSEINPUT mi;
            [FieldOffset(0)]
            public KEYBDINPUT ki;
            [FieldOffset(0)]
            public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        public const uint INPUT_MOUSE = 0;
        public const uint INPUT_KEYBOARD = 1;

        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;

        public const uint MOUSEEVENTF_MOVE = 0x0001;
        public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        public const uint MOUSEEVENTF_LEFTUP = 0x0004;
        public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        public const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        public const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        public const uint MOUSEEVENTF_WHEEL = 0x0800;

        [DllImport("user32.dll", EntryPoint = "SendInput", SetLastError = true)]
        private static extern uint SendInputNative(uint nInputs, INPUT[] pInputs, int cbSize);

        private static readonly InputDeliveryMonitor Delivery = new();
        internal static long FailedDeliveryCalls => Delivery.FailedCalls;

        public static uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize)
        {
            uint sent = SendInputNative(nInputs, pInputs, cbSize);
            int error = sent == nInputs ? 0 : Marshal.GetLastPInvokeError();
            if (Delivery.Record(nInputs, sent, error, Environment.TickCount64) is { } warning) Program.Log(warning);
            return sent;
        }

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private static readonly KeyTapScheduler KeyTaps = new(SendKeyEvent);
        private static readonly InjectedMouseButtons MouseButtons = new(SendMouseButtonRaw);

        public static void SendKeyDown(ushort vk, bool isExtended) => KeyTaps.Key(vk, isExtended, false);
        public static void SendKeyUp(ushort vk, bool isExtended) => KeyTaps.Key(vk, isExtended, true);
        internal static OutputManager CreateOutputManager(Action<bool> dragChanged) =>
            new(KeyTaps, MouseButtons, dragChanged, (x, y) =>
            {
                if (y != 0) SendMouseScroll(y);
                if (x != 0) SendMouseScrollH(x);
            });

        internal static void ReleaseInjectedInput()
        {
            KeyTaps.Cancel();
            MouseButtons.ReleaseAll();
        }

        /// <summary>
        /// The right-hand key to let go of together with <paramref name="vk"/>, or 0.
        /// Other tools (G-Helper's Alt+Tab button) inject the left Alt or Ctrl with the
        /// extended-key flag. The focused window books that as the RIGHT key going down,
        /// and when the focus has moved on before the release it never sees it go up.
        /// From then on every Alt we release leaves that window believing Alt is still
        /// held: arrows arrive as Alt+arrows and the terminal shows its column-select
        /// crosshair until the window is switched away and back.
        /// </summary>
        internal static ushort RightTwin(ushort vk) => vk switch
        {
            0x12 or 0xA4 => 0xA5,
            0x11 or 0xA2 => 0xA3,
            _ => 0,
        };

        private const uint LLKHF_EXTENDED = 0x01;
        private const uint LLKHF_INJECTED = 0x10;

        /// <summary>
        /// True for an injected left Alt or left Ctrl that carries the extended-key flag.
        /// The flag is what tells the right key from the left one, so this event names
        /// the left key and is delivered as the right one. A keyboard never produces it,
        /// and neither does JoyGlide.
        /// </summary>
        internal static bool IsMislabelledLeftModifier(uint vk, uint hookFlags) =>
            vk is 0xA4 or 0xA2 &&
            (hookFlags & (LLKHF_EXTENDED | LLKHF_INJECTED)) == (LLKHF_EXTENDED | LLKHF_INJECTED);

        /// <summary>Sends the key exactly as it arrived, minus the extended-key flag.</summary>
        internal static void ResendWithoutExtendedFlag(ushort vk, ushort scan, bool isUp, UIntPtr extraInfo)
        {
            INPUT[] inputs =
            [
                new()
                {
                    type = INPUT_KEYBOARD,
                    u = new UINPUT
                    {
                        ki = new KEYBDINPUT
                        {
                            wVk = vk,
                            wScan = scan,
                            dwFlags = isUp ? KEYEVENTF_KEYUP : 0,
                            time = 0,
                            dwExtraInfo = extraInfo
                        }
                    }
                }
            ];
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        private static INPUT KeyInput(ushort vk, bool isExtended, bool isUp) => new()
        {
            type = INPUT_KEYBOARD,
            u = new UINPUT
            {
                ki = new KEYBDINPUT
                {
                    wVk = vk,
                    wScan = (ushort)MapVirtualKey(vk, 0),
                    dwFlags = (isExtended ? KEYEVENTF_EXTENDEDKEY : 0) | (isUp ? KEYEVENTF_KEYUP : 0),
                    time = 0,
                    dwExtraInfo = UIntPtr.Zero
                }
            }
        };

        private static void SendKeyEvent(ushort vk, bool isExtended, bool isUp)
        {
            ushort twin = isUp ? RightTwin(vk) : (ushort)0;
            // A right key that really is down belongs to someone else; leave it alone.
            if (twin != 0 && (GetAsyncKeyState(twin) & 0x8000) != 0) twin = 0;
            INPUT[] inputs = twin == 0
                ? [KeyInput(vk, isExtended, isUp)]
                : [KeyInput(vk, isExtended, isUp), KeyInput(twin, true, true)];
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        /// <summary>
        /// Send a single key tap (down followed by up). A 30ms delay is inserted
        /// between the down and up events to simulate a realistic human keypress.
        /// This prevents bugs with Windows Task Switcher (Alt+Tab) moving twice
        /// when Tab down and up are processed atomically in a single SendInput batch.
        /// </summary>
        public static void SendKeyTap(ushort vk, bool isExtended)
        {
            KeyTaps.Tap(vk, isExtended);
        }

        public const uint KEYEVENTF_UNICODE = 0x0004;

        public static void SendUnicodeChar(char ch)
        {
            INPUT[] inputs = new INPUT[2];
            inputs[0].type = INPUT_KEYBOARD;
            inputs[0].u.ki.wVk = 0;
            inputs[0].u.ki.wScan = (ushort)ch;
            inputs[0].u.ki.dwFlags = KEYEVENTF_UNICODE;
            inputs[0].u.ki.time = 0;
            inputs[0].u.ki.dwExtraInfo = UIntPtr.Zero;

            inputs[1].type = INPUT_KEYBOARD;
            inputs[1].u.ki.wVk = 0;
            inputs[1].u.ki.wScan = (ushort)ch;
            inputs[1].u.ki.dwFlags = KEYEVENTF_KEYUP | KEYEVENTF_UNICODE;
            inputs[1].u.ki.time = 0;
            inputs[1].u.ki.dwExtraInfo = UIntPtr.Zero;

            SendInput(2, inputs, Marshal.SizeOf<INPUT>());
        }

        /// <summary>Type a piece of text into the focused window (the TypeText action).</summary>
        internal static void TypeText(string? text)
        {
            foreach (var step in TextTyping.Steps(text))
            {
                if (step.Key != 0)
                {
                    SendKeyEvent(step.Key, false, false);
                    SendKeyEvent(step.Key, false, true);
                }
                else SendUnicodeChar(step.Character);
            }
        }

        public static void MoveMouse(int deltaX, int deltaY)
        {
            Program.LogVerbose($"[MoveMouse] dx={deltaX} dy={deltaY}");
            INPUT[] inputs = new INPUT[1];
            inputs[0] = new INPUT
            {
                type = INPUT_MOUSE,
                u = new UINPUT
                {
                    mi = new MOUSEINPUT
                    {
                        dx = deltaX,
                        dy = deltaY,
                        mouseData = 0,
                        dwFlags = MOUSEEVENTF_MOVE,
                        time = 0,
                        dwExtraInfo = UIntPtr.Zero
                    }
                }
            };
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        public static void SendMouseButton(uint mouseFlags) => MouseButtons.Send(mouseFlags);

        private static bool SendMouseButtonRaw(uint mouseFlags)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0] = new INPUT
            {
                type = INPUT_MOUSE,
                u = new UINPUT
                {
                    mi = new MOUSEINPUT
                    {
                        dx = 0,
                        dy = 0,
                        mouseData = 0,
                        dwFlags = mouseFlags,
                        time = 0,
                        dwExtraInfo = UIntPtr.Zero
                    }
                }
            };
            return SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT))) == 1;
        }

        public static void SendMouseScroll(int scrollAmount)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0] = new INPUT
            {
                type = INPUT_MOUSE,
                u = new UINPUT
                {
                    mi = new MOUSEINPUT
                    {
                        dx = 0,
                        dy = 0,
                        mouseData = unchecked((uint)scrollAmount),
                        dwFlags = MOUSEEVENTF_WHEEL,
                        time = 0,
                        dwExtraInfo = UIntPtr.Zero
                    }
                }
            };
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        public const uint MOUSEEVENTF_HWHEEL = 0x1000;
        public static void SendMouseScrollH(int scrollAmount)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0] = new INPUT
            {
                type = INPUT_MOUSE,
                u = new UINPUT
                {
                    mi = new MOUSEINPUT
                    {
                        mouseData = unchecked((uint)scrollAmount),
                        dwFlags = MOUSEEVENTF_HWHEEL,
                        dwExtraInfo = UIntPtr.Zero
                    }
                }
            };
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        [DllImport("user32.dll")]
        public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        // ActivateKeyboardLayout: directly activate the next keyboard layout.
        // Unlike Win+Space, this does not require the foreground window to
        // cooperate — it manipulates the calling thread's input locale. The
        // KLF_REPLACELANG (0x10) flag replaces the previous layout instead of
        // adding it, and a non-zero return value signals success.
        public const uint KLF_REPLACELANG = 0x00000010;
        public const IntPtr HKL_NEXT = (IntPtr)1;

        [DllImport("user32.dll")]
        public static extern IntPtr ActivateKeyboardLayout(IntPtr hkl, uint flags);

        [DllImport("user32.dll")]
        public static extern IntPtr GetKeyboardLayout(uint idThread);

        public const uint KLF_SETFORPROCESS = 0x00000100;

        /// <summary>
        /// Simulate Win+Space using keybd_event (legacy API).
        /// keybd_event can bypass UIPI restrictions that block SendInput
        /// when the foreground window belongs to a higher-privilege process
        /// (e.g., TextInputHost, TabTip).
        /// Small delays between events ensure the OS registers the hotkey combo.
        /// </summary>
        public static void SendWinSpace()
        {
            const ushort VK_LWIN = 0x5B;
            const ushort VK_SPACE = 0x20;
            const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
            const uint KEYEVENTF_KEYUP = 0x0002;

            KeyTaps.Sequence(new (Action, int)[]
            {
                (() => keybd_event((byte)VK_LWIN, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero), 15),
                (() => keybd_event((byte)VK_SPACE, 0, 0, UIntPtr.Zero), 15),
                (() => keybd_event((byte)VK_SPACE, 0, KEYEVENTF_KEYUP, UIntPtr.Zero), 15),
                (() => keybd_event((byte)VK_LWIN, 0, KEYEVENTF_KEYUP | KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero), 0),
            }, () =>
            {
                keybd_event((byte)VK_SPACE, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                keybd_event((byte)VK_LWIN, 0, KEYEVENTF_KEYUP | KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
            });
        }
    }
}
