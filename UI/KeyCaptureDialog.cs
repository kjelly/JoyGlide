using System.Drawing;
using System.Windows.Forms;

namespace JoyGlide
{
    // Modal "press the keys you want" dialog.  Every key press is swallowed and
    // shown, so the dialog is confirmed or cancelled with its buttons only.
    internal sealed class KeyCaptureDialog : Form
    {
        private readonly Label _lblCombo;
        private readonly CheckBox _chkWin;
        private readonly Button _btnOk;
        private Keys _captured = Keys.None;

        public string Result { get; private set; } = "";

        public KeyCaptureDialog()
        {
            Text = "錄製按鍵";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12);

            var layout = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Dock = DockStyle.Fill,
            };

            layout.Controls.Add(new Label
            {
                Text = "請按下要送出的按鍵或組合鍵（例如 Ctrl+Shift+T）。\n" +
                       "完成後用滑鼠點「確定」。",
                AutoSize = true,
                MaximumSize = new Size(360, 0),
            });

            _lblCombo = new Label
            {
                Text = "（尚未按下按鍵）",
                AutoSize = false,
                Width = 360,
                Height = 52,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 14F, FontStyle.Bold),
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(3, 10, 3, 8),
            };
            layout.Controls.Add(_lblCombo);

            _chkWin = new CheckBox { Text = "加上 Win 鍵（Win 組合鍵無法直接錄製）", AutoSize = true };
            _chkWin.CheckedChanged += (_, _) => UpdateCombo();
            layout.Controls.Add(_chkWin);

            layout.Controls.Add(new Label
            {
                Text = "Alt+Tab、Ctrl+Alt+Del 這類由系統攔截的組合鍵無法錄製，請直接在參數欄輸入文字。",
                AutoSize = true,
                MaximumSize = new Size(360, 0),
                ForeColor = Color.Gray,
                Margin = new Padding(3, 4, 3, 8),
            });

            var buttons = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.RightToLeft,
                Dock = DockStyle.Fill,
            };
            var btnCancel = new Button { Text = "取消", Width = 80, Height = 28 };
            btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
            _btnOk = new Button { Text = "確定", Width = 80, Height = 28, Enabled = false };
            _btnOk.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
            var btnClear = new Button { Text = "清除", Width = 80, Height = 28 };
            btnClear.Click += (_, _) => { _captured = Keys.None; _chkWin.Checked = false; UpdateCombo(); };
            buttons.Controls.Add(btnCancel);
            buttons.Controls.Add(_btnOk);
            buttons.Controls.Add(btnClear);
            layout.Controls.Add(buttons);

            Controls.Add(layout);
        }

        // Runs before any control sees the key, so Tab, Enter, Esc, Space, the
        // arrows and Alt+F4 are recorded instead of acting on the dialog.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            if (code != Keys.LWin && code != Keys.RWin)
            {
                _captured = keyData;
                UpdateCombo();
            }
            return true;
        }

        private void UpdateCombo()
        {
            Result = KeyCapture.Format(_captured, _chkWin.Checked);
            _lblCombo.Text = Result.Length > 0 ? Result : "（尚未按下按鍵）";
            _btnOk.Enabled = Result.Length > 0;
        }
    }
}
