using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace JoyGlide
{
    public class CustomKeyboardOverlay : Form
    {
        // ── Win32 Topmost & Focus Prevention ────────────────────────────────
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;

        [DllImport("user32.dll", CharSet = CharSet.Auto, ExactSpelling = true)]
        public static extern short GetKeyState(int keyCode);

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000008; // WS_EX_NOACTIVATE | WS_EX_TOPMOST
                return cp;
            }
        }

        // ── Layout Definition ───────────────────────────────────────────────
        private static readonly string[,] LayoutNormal = new string[6, 12]
        {
            // Ring 0 (Inner): Letters a-l
            { "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l" },
            // Ring 1 (Mid-Inner): Letters m-x
            { "m", "n", "o", "p", "q", "r", "s", "t", "u", "v", "w", "x" },
            // Ring 2 (Mid): Letters y, z, Enter, Tab, Esc, and symbols
            { "y", "z", "Enter", "Tab", "Esc", "`", "-", "=", "[", "]", "\\", ";" },
            // Ring 3 (Mid-Outer): Numbers 0-9, ', ,
            { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "'", "," },
            // Ring 4 (Outer): System / Modifier keys
            { ".", "/", "Del", "Home", "End", "PgUp", "PgDn", "Ins", "PrtSc", "Win", "Ctrl", "Alt" },
            // Ring 5 (Outermost): Function keys F1-F12
            { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12" }
        };

        private static readonly string[,] LayoutShifted = new string[6, 12]
        {
            // Ring 0
            { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L" },
            // Ring 1
            { "M", "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X" },
            // Ring 2
            { "Y", "Z", "Enter", "Tab", "Esc", "~", "_", "+", "{", "}", "|", ":" },
            // Ring 3
            { ")", "!", "@", "#", "$", "%", "^", "&", "*", "(", "\"", "<" },
            // Ring 4
            { ">", "?", "Del", "Home", "End", "PgUp", "PgDn", "Ins", "PrtSc", "Win", "Ctrl", "Alt" },
            // Ring 5
            { "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12" }
        };

        // ── State Variables ─────────────────────────────────────────────────
        private int _selectedRing = -1;     // [0, 5]
        private int _selectedSector = -1;   // [0, 11]

        private bool _shiftActive = false;
        private bool _ctrlActive = false;
        private bool _altActive = false;
        private bool _winActive = false;

        // Dial Dimensions
        private readonly int[] R = { 50, 90, 130, 170, 210, 250, 290 };
        private const int CX = 300;
        private const int CY = 300;

        public CustomKeyboardOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Color.FromArgb(15, 15, 23);
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Opacity = 0.90;
            Size = new Size(600, 600);

            // Center on the screen containing the cursor
            var screen = Screen.FromPoint(Cursor.Position);
            Location = new Point(
                screen.Bounds.X + (screen.Bounds.Width - Width) / 2,
                screen.Bounds.Y + (screen.Bounds.Height - Height) / 2);

            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.DoubleBuffer |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Apply circular region to the form
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(0, 0, Width, Height);
                Region = new Region(path);
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
        }

        // ── Input State Update API ──────────────────────────────────────────

        public void SetShift(bool active)
        {
            if (_shiftActive != active)
            {
                _shiftActive = active;
                Invalidate();
            }
        }

        public void UpdateStickState(short lx, short ly)
        {
            double rawR = Math.Sqrt((double)lx * lx + (double)ly * ly);
            double r = rawR / 32768.0;
            if (r > 1.0) r = 1.0;

            int ring = -1;
            int sector = -1;

            if (r >= 0.15)
            {
                // Map r to ring index 0 to 5
                double rNorm = (r - 0.15) / (1.0 - 0.15);
                ring = (int)(rNorm * 6.0);
                if (ring < 0) ring = 0;
                if (ring > 5) ring = 5;

                // Map angle to clock hour sector (0 = 12 o'clock, 3 = 3 o'clock, etc.)
                double angle = Math.Atan2(ly, lx) * 180.0 / Math.PI;
                // Rotate so 12 o'clock is 0. Plus 15 degrees to center the sector.
                double shiftedAngle = (90.0 - angle) + 15.0;
                if (shiftedAngle < 0) shiftedAngle += 360.0;
                if (shiftedAngle >= 360.0) shiftedAngle -= 360.0;
                sector = (int)(shiftedAngle / 30.0) % 12;
            }

            if (_selectedRing != ring || _selectedSector != sector)
            {
                _selectedRing = ring;
                _selectedSector = sector;
                Invalidate();
            }
        }

        public void UpdateSelection(int ring, int sector)
        {
            if (_selectedRing != ring || _selectedSector != sector)
            {
                _selectedRing = ring;
                _selectedSector = sector;
                Invalidate();
            }
        }

        // ── Input Simulation ────────────────────────────────────────────────

        public void TypeSelectedKey()
        {
            if (_selectedRing == -1 || _selectedSector == -1) return;

            string key = _shiftActive ? LayoutShifted[_selectedRing, _selectedSector] : LayoutNormal[_selectedRing, _selectedSector];

            // Handle toggles
            if (key == "Ctrl")
            {
                _ctrlActive = !_ctrlActive;
                Invalidate();
                return;
            }
            if (key == "Alt")
            {
                _altActive = !_altActive;
                Invalidate();
                return;
            }
            if (key == "Win")
            {
                _winActive = !_winActive;
                Invalidate();
                return;
            }

            // If it's a character and no modifiers are active, send as Unicode (very robust across different layouts)
            if (key.Length == 1 && !_ctrlActive && !_altActive && !_winActive)
            {
                char ch = key[0];
                if (ch >= 'a' && ch <= 'z')
                {
                    bool isCaps = (GetKeyState(0x14) & 1) != 0;
                    bool shouldUpper = _shiftActive ^ isCaps;
                    ch = shouldUpper ? char.ToUpper(ch) : char.ToLower(ch);
                }
                else if (ch >= 'A' && ch <= 'Z')
                {
                    bool isCaps = (GetKeyState(0x14) & 1) != 0;
                    bool shouldUpper = _shiftActive ^ isCaps;
                    ch = shouldUpper ? char.ToUpper(ch) : char.ToLower(ch);
                }

                InputSimulator.SendUnicodeChar(ch);
                return;
            }

            // Standard or special keys (uses virtual key codes, required for shortcuts)
            ushort vk = 0;
            bool charShift = false;

            if (key.Length == 1)
            {
                vk = CharacterToVk(key[0], out charShift);
            }
            else
            {
                switch (key)
                {
                    case "Enter": vk = 0x0D; break;
                    case "Tab": vk = 0x09; break;
                    case "Esc": vk = 0x1B; break;
                    case "Del": vk = 0x2E; break;
                    case "Home": vk = 0x24; break;
                    case "End": vk = 0x23; break;
                    case "PgUp": vk = 0x21; break;
                    case "PgDn": vk = 0x22; break;
                    case "Ins": vk = 0x2D; break;
                    case "PrtSc": vk = 0x2C; break;
                    case "F1": vk = 0x70; break;
                    case "F2": vk = 0x71; break;
                    case "F3": vk = 0x72; break;
                    case "F4": vk = 0x73; break;
                    case "F5": vk = 0x74; break;
                    case "F6": vk = 0x75; break;
                    case "F7": vk = 0x76; break;
                    case "F8": vk = 0x77; break;
                    case "F9": vk = 0x78; break;
                    case "F10": vk = 0x79; break;
                    case "F11": vk = 0x7A; break;
                    case "F12": vk = 0x7B; break;
                }
            }

            if (vk != 0)
            {
                // Send VK with persistent modifiers combined
                SendVkTap(vk, charShift, _ctrlActive, _altActive, _winActive);

                // Reset modifiers after one keypress
                _ctrlActive = false;
                _altActive = false;
                _winActive = false;
                Invalidate();
            }
        }

        private void SendVkTap(ushort vk, bool shift, bool ctrl, bool alt, bool win)
        {
            if (vk == 0) return;

            // Press modifiers
            if (ctrl) InputSimulator.SendKeyDown(0x11, false); // VK_CONTROL
            if (alt) InputSimulator.SendKeyDown(0x12, false); // VK_MENU
            if (win) InputSimulator.SendKeyDown(0x5B, false); // VK_LWIN
            if (shift) InputSimulator.SendKeyDown(0x10, false); // VK_SHIFT

            // Tap key
            InputSimulator.SendKeyTap(vk, IsKeyExtended(vk));

            // Release modifiers
            if (shift) InputSimulator.SendKeyUp(0x10, false);
            if (win) InputSimulator.SendKeyUp(0x5B, false);
            if (alt) InputSimulator.SendKeyUp(0x12, false);
            if (ctrl) InputSimulator.SendKeyUp(0x11, false);
        }

        private bool IsKeyExtended(ushort vk)
        {
            return (vk >= 33 && vk <= 46) || (vk == 91 || vk == 92);
        }

        private static ushort CharacterToVk(char c, out bool requiresShift)
        {
            requiresShift = false;
            if (c >= 'a' && c <= 'z') return (ushort)(0x41 + (c - 'a'));
            if (c >= 'A' && c <= 'Z') { requiresShift = true; return (ushort)(0x41 + (c - 'A')); }
            if (c >= '0' && c <= '9') return (ushort)(0x30 + (c - '0'));

            switch (c)
            {
                case ')': requiresShift = true; return 0x30;
                case '!': requiresShift = true; return 0x31;
                case '@': requiresShift = true; return 0x32;
                case '#': requiresShift = true; return 0x33;
                case '$': requiresShift = true; return 0x34;
                case '%': requiresShift = true; return 0x35;
                case '^': requiresShift = true; return 0x36;
                case '&': requiresShift = true; return 0x37;
                case '*': requiresShift = true; return 0x38;
                case '(': requiresShift = true; return 0x39;

                case '`': return 0xC0; // VK_OEM_3
                case '~': requiresShift = true; return 0xC0;
                case '-': return 0xBD; // VK_OEM_MINUS
                case '_': requiresShift = true; return 0xBD;
                case '=': return 0xBB; // VK_OEM_PLUS
                case '+': requiresShift = true; return 0xBB;
                case '[': return 0xDB; // VK_OEM_4
                case '{': requiresShift = true; return 0xDB;
                case ']': return 0xDD; // VK_OEM_6
                case '}': requiresShift = true; return 0xDD;
                case '\\': return 0xDC; // VK_OEM_5
                case '|': requiresShift = true; return 0xDC;
                case ';': return 0xBA; // VK_OEM_1
                case ':': requiresShift = true; return 0xBA;
                case '\'': return 0xDE; // VK_OEM_7
                case '"': requiresShift = true; return 0xDE;
                case ',': return 0xBC; // VK_OEM_COMMA
                case '<': requiresShift = true; return 0xBC;
                case '.': return 0xBE; // VK_OEM_PERIOD
                case '>': requiresShift = true; return 0xBE;
                case '/': return 0xBF; // VK_OEM_2
                case '?': requiresShift = true; return 0xBF;

                case ' ': return 0x20; // VK_SPACE
            }
            return 0;
        }

        // ── Drawing ─────────────────────────────────────────────────────────

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // System CapsLock State
            bool isCaps = (GetKeyState(0x14) & 1) != 0;

            // 1. Draw concentric grid boundaries
            using (var penGrid = new Pen(Color.FromArgb(40, 255, 255, 255), 1f))
            {
                for (int i = 0; i < R.Length; i++)
                {
                    int r = R[i];
                    g.DrawEllipse(penGrid, CX - r, CY - r, r * 2, r * 2);
                }
            }

            // 2. Draw sector radial lines
            using (var penGrid = new Pen(Color.FromArgb(40, 255, 255, 255), 1f))
            {
                for (int s = 0; s < 12; s++)
                {
                    // Sectors are separated at multiples of 30 degrees, offset by 15 degrees.
                    double angleRad = (105.0 - s * 30.0) * Math.PI / 180.0;
                    float xStart = CX + (float)(R[0] * Math.Cos(angleRad));
                    float yStart = CY - (float)(R[0] * Math.Sin(angleRad));
                    float xEnd = CX + (float)(R[R.Length - 1] * Math.Cos(angleRad));
                    float yEnd = CY - (float)(R[R.Length - 1] * Math.Sin(angleRad));
                    g.DrawLine(penGrid, xStart, yStart, xEnd, yEnd);
                }
            }

            // 3. Draw Highlights
            // 3a. Draw persistent active modifiers (Ctrl, Alt, Win)
            for (int r = 0; r < 6; r++)
            {
                for (int s = 0; s < 12; s++)
                {
                    string key = _shiftActive ? LayoutShifted[r, s] : LayoutNormal[r, s];
                    bool activeMod = false;
                    if (key == "Ctrl" && _ctrlActive) activeMod = true;
                    else if (key == "Alt" && _altActive) activeMod = true;
                    else if (key == "Win" && _winActive) activeMod = true;

                    if (activeMod)
                    {
                        DrawCellHighlight(g, r, s, Color.FromArgb(80, 255, 120, 0), Color.FromArgb(200, 255, 120, 0));
                    }
                }
            }

            // 3b. Draw Hover/Selected cell highlight
            if (_selectedRing != -1 && _selectedSector != -1)
            {
                DrawCellHighlight(g, _selectedRing, _selectedSector, Color.FromArgb(80, 0, 150, 255), Color.FromArgb(200, 0, 200, 255));
            }

            // 4. Draw key labels
            for (int r = 0; r < 6; r++)
            {
                for (int s = 0; s < 12; s++)
                {
                    string rawKey = _shiftActive ? LayoutShifted[r, s] : LayoutNormal[r, s];

                    // CapsLock handling for letters
                    string displayKey = rawKey;
                    if (rawKey.Length == 1 && ((rawKey[0] >= 'a' && rawKey[0] <= 'z') || (rawKey[0] >= 'A' && rawKey[0] <= 'Z')))
                    {
                        bool shouldUpper = _shiftActive ^ isCaps;
                        displayKey = shouldUpper ? rawKey.ToUpper() : rawKey.ToLower();
                    }

                    // Prettify special labels with unicode symbols
                    string label = displayKey;
                    switch (displayKey)
                    {
                        case "Enter": label = "↵"; break;
                        case "Tab": label = "⇥"; break;
                        case "Esc": label = "⎋"; break;
                        case "Del": label = "⌦"; break;
                        case "PrtSc": label = "⎙"; break;
                        case "Win": label = "⊞"; break;
                        case "PgUp": label = "⇞"; break;
                        case "PgDn": label = "⇟"; break;
                    }

                    // Calculate center of the cell
                    double midAngleRad = (90.0 - s * 30.0) * Math.PI / 180.0;
                    double rMid = (R[r] + R[r + 1]) / 2.0;
                    float tx = CX + (float)(rMid * Math.Cos(midAngleRad));
                    float ty = CY - (float)(rMid * Math.Sin(midAngleRad));

                    bool isHovered = (r == _selectedRing && s == _selectedSector);
                    bool isToggledMod = (displayKey == "Ctrl" && _ctrlActive) || (displayKey == "Alt" && _altActive) || (displayKey == "Win" && _winActive);

                    Color textColor;
                    if (isHovered) textColor = Color.White;
                    else if (isToggledMod) textColor = Color.FromArgb(255, 220, 100);
                    else textColor = Color.FromArgb(190, 190, 210);

                    using (var font = new Font("Segoe UI", (label.Length > 1) ? 9F : 13F, FontStyle.Bold))
                    using (var brush = new SolidBrush(textColor))
                    {
                        var size = g.MeasureString(label, font);
                        g.DrawString(label, font, brush, tx - size.Width / 2f, ty - size.Height / 2f);
                    }
                }
            }

            // 5. Draw center preview circle
            using (var centerBg = new SolidBrush(Color.FromArgb(28, 28, 42)))
            {
                g.FillEllipse(centerBg, CX - R[0], CY - R[0], R[0] * 2, R[0] * 2);
            }
            using (var centerBorder = new Pen(Color.FromArgb(70, 255, 255, 255), 2f))
            {
                g.DrawEllipse(centerBorder, CX - R[0], CY - R[0], R[0] * 2, R[0] * 2);
            }

            // Render text in the center
            string centerText = "";
            Color centerColor = Color.FromArgb(220, 220, 240);
            float fontSize = 24F;

            if (_selectedRing != -1 && _selectedSector != -1)
            {
                string rawKey = _shiftActive ? LayoutShifted[_selectedRing, _selectedSector] : LayoutNormal[_selectedRing, _selectedSector];
                if (rawKey.Length == 1 && ((rawKey[0] >= 'a' && rawKey[0] <= 'z') || (rawKey[0] >= 'A' && rawKey[0] <= 'Z')))
                {
                    bool shouldUpper = _shiftActive ^ isCaps;
                    centerText = shouldUpper ? rawKey.ToUpper() : rawKey.ToLower();
                }
                else
                {
                    centerText = rawKey;
                    switch (rawKey)
                    {
                        case "Enter": centerText = "↵"; break;
                        case "Tab": centerText = "⇥"; break;
                        case "Esc": centerText = "⎋"; break;
                        case "Del": centerText = "⌦"; break;
                        case "PrtSc": centerText = "⎙"; break;
                        case "Win": centerText = "⊞"; break;
                        case "PgUp": centerText = "⇞"; break;
                        case "PgDn": centerText = "⇟"; break;
                    }
                }
                centerColor = Color.FromArgb(0, 180, 255); // Blue glow when active
                if (centerText.Length > 2) fontSize = 14F;
            }
            else
            {
                // Idle center indicator
                if (_shiftActive)
                {
                    centerText = "⇧";
                    centerColor = Color.FromArgb(0, 180, 255);
                }
                else
                {
                    centerText = "⌨";
                    centerColor = Color.FromArgb(100, 100, 120);
                }
            }

            using (var font = new Font("Segoe UI", fontSize, FontStyle.Bold))
            using (var brush = new SolidBrush(centerColor))
            {
                var size = g.MeasureString(centerText, font);
                g.DrawString(centerText, font, brush, CX - size.Width / 2f, CY - size.Height / 2f);
            }
        }

        private void DrawCellHighlight(Graphics g, int ring, int sector, Color fillColor, Color borderColor)
        {
            using (var path = new GraphicsPath())
            {
                float startAngle = sector * 30f - 105f;
                float sweepAngle = 30f;

                float rOuter = R[ring + 1];
                float rInner = R[ring];

                // Outer arc
                path.AddArc(CX - rOuter, CY - rOuter, rOuter * 2, rOuter * 2, startAngle, sweepAngle);
                // Inner arc in reverse direction
                path.AddArc(CX - rInner, CY - rInner, rInner * 2, rInner * 2, startAngle + sweepAngle, -sweepAngle);
                path.CloseFigure();

                using (var brush = new SolidBrush(fillColor))
                {
                    g.FillPath(brush, path);
                }
                using (var pen = new Pen(borderColor, 1.5f))
                {
                    g.DrawPath(pen, path);
                }
            }
        }
    }
}
