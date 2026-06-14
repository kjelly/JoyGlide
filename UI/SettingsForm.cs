using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace JoyGlide
{
    /// <summary>
    /// Full settings panel exposing every "feel" control — mouse curve, smoothing,
    /// deadzone, trigger thresholds, LT/RT hand-tuning — with live preview.
    /// Closing the window saves automatically; "放棄變更" restores the snapshot.
    /// </summary>
    public class SettingsForm : Form
    {
        private TabControl _tabs = null!;
        private Button _btnDiscard = null!;
        private Button _btnSaveApply = null!;
        private Button _btnSaveClose = null!;

        // ── snapshots for Discard ──────────────────────────────────────────
        private int _snapDeadzone;
        private double _snapMouseSpeed;
        private MouseCurveMode _snapCurveMode;
        private double _snapMouseSpeedExponent;
        private double _snapPiecewiseThreshold;
        private double _snapPiecewiseLowSpeedMax;
        private double _snapSmoothingFactor;
        private bool _snapDynamicSmoothing;
        private double _snapMinSmoothingFactor;
        private double _snapMaxSmoothingFactor;
        private bool _snapInertia;
        private double _snapEdgeBoostThreshold;
        private double _snapEdgeBoostMultiplier;
        private byte _snapTriggerLight;
        private byte _snapTriggerHard;
        private int _snapRepeatDelay;
        private int _snapRepeatInterval;
        private bool _snapLtFreqScaling;
        private double _snapLtFreqBoostLimit;
        private bool _snapLtSmoothing;
        private double _snapLtExtremeSmoothTarget;
        private bool _snapLtSpeedTransition;
        private double _snapLtDecel;
        private double _snapLtAccel;
        private bool _snapRtSpeedTransition;
        private double _snapRtDecel;
        private double _snapRtAccel;
        private bool _snapDualStickPrecision;
        private double _snapPrecisionLimit;
        private bool _snapDualStickDirectional;
        private bool _snapAmplitudeDependentAccel;

        // ── conditional controls (shown / hidden dynamically) ──────────────
        private NumericUpDown? _nudExponent;
        private Label? _lblExponent;
        private NumericUpDown? _nudPwThreshold;
        private Label? _lblPwThreshold;
        private NumericUpDown? _nudPwLowSpeedMax;
        private Label? _lblPwLowSpeedMax;
        private NumericUpDown? _nudMinSmooth;
        private Label? _lblMinSmooth;
        private NumericUpDown? _nudMaxSmooth;
        private Label? _lblMaxSmooth;

        public SettingsForm()
        {
            Text = "JoyGlide 設定";
            Size = new Size(520, 500);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;

            TakeSnapshot();
            BuildUI();
            PopulateControls();

            FormClosing += OnFormClosing;
        }

        // ── Snapshot ───────────────────────────────────────────────────────
        private void TakeSnapshot()
        {
            var c = Program._config;
            _snapDeadzone = c.Deadzone;
            _snapMouseSpeed = c.MouseSpeed;
            _snapCurveMode = c.MouseCurveMode;
            _snapMouseSpeedExponent = c.MouseSpeedExponent;
            _snapPiecewiseThreshold = c.PiecewiseMouseThreshold;
            _snapPiecewiseLowSpeedMax = c.PiecewiseMouseLowSpeedMax;
            _snapSmoothingFactor = c.MouseSmoothingFactor;
            _snapDynamicSmoothing = c.EnableDynamicMouseSmoothing;
            _snapMinSmoothingFactor = c.MinMouseSmoothingFactor;
            _snapMaxSmoothingFactor = c.MaxMouseSmoothingFactor;
            _snapInertia = c.EnableMouseInertia;
            _snapEdgeBoostThreshold = c.MouseEdgeBoostThreshold;
            _snapEdgeBoostMultiplier = c.MouseEdgeBoostMultiplier;
            _snapTriggerLight = c.TriggerLightThreshold;
            _snapTriggerHard = c.TriggerHardThreshold;
            _snapRepeatDelay = c.RepeatDelayMs;
            _snapRepeatInterval = c.RepeatIntervalMs;
            _snapLtFreqScaling = c.EnableLtFrequencyScaling;
            _snapLtFreqBoostLimit = c.LtFrequencyBoostLimit;
            _snapLtSmoothing = c.EnableLtSmoothingControl;
            _snapLtExtremeSmoothTarget = c.LtExtremeSmoothingTarget;
            _snapLtSpeedTransition = c.EnableLtMouseSpeedTransition;
            _snapLtDecel = c.LtMouseDecelFactor;
            _snapLtAccel = c.LtMouseAccelFactor;
            _snapRtSpeedTransition = c.EnableRtMouseSpeedTransition;
            _snapRtDecel = c.RtMouseDecelFactor;
            _snapRtAccel = c.RtMouseAccelFactor;
            _snapDualStickPrecision = c.EnableDualStickPrecision;
            _snapPrecisionLimit = c.DualStickPrecisionReductionLimit;
            _snapDualStickDirectional = c.EnableDualStickDirectionalSpeed;
            _snapAmplitudeDependentAccel = c.EnableAmplitudeDependentAcceleration;
        }

        private void RestoreSnapshot()
        {
            var c = Program._config;
            c.Deadzone = _snapDeadzone;
            c.MouseSpeed = _snapMouseSpeed;
            c.MouseCurveMode = _snapCurveMode;
            c.MouseSpeedExponent = _snapMouseSpeedExponent;
            c.PiecewiseMouseThreshold = _snapPiecewiseThreshold;
            c.PiecewiseMouseLowSpeedMax = _snapPiecewiseLowSpeedMax;
            c.MouseSmoothingFactor = _snapSmoothingFactor;
            c.EnableDynamicMouseSmoothing = _snapDynamicSmoothing;
            c.MinMouseSmoothingFactor = _snapMinSmoothingFactor;
            c.MaxMouseSmoothingFactor = _snapMaxSmoothingFactor;
            c.EnableMouseInertia = _snapInertia;
            c.MouseEdgeBoostThreshold = _snapEdgeBoostThreshold;
            c.MouseEdgeBoostMultiplier = _snapEdgeBoostMultiplier;
            c.TriggerLightThreshold = _snapTriggerLight;
            c.TriggerHardThreshold = _snapTriggerHard;
            c.RepeatDelayMs = _snapRepeatDelay;
            c.RepeatIntervalMs = _snapRepeatInterval;
            c.EnableLtFrequencyScaling = _snapLtFreqScaling;
            c.LtFrequencyBoostLimit = _snapLtFreqBoostLimit;
            c.EnableLtSmoothingControl = _snapLtSmoothing;
            c.LtExtremeSmoothingTarget = _snapLtExtremeSmoothTarget;
            c.EnableLtMouseSpeedTransition = _snapLtSpeedTransition;
            c.LtMouseDecelFactor = _snapLtDecel;
            c.LtMouseAccelFactor = _snapLtAccel;
            c.EnableRtMouseSpeedTransition = _snapRtSpeedTransition;
            c.RtMouseDecelFactor = _snapRtDecel;
            c.RtMouseAccelFactor = _snapRtAccel;
            c.EnableDualStickPrecision = _snapDualStickPrecision;
            c.DualStickPrecisionReductionLimit = _snapPrecisionLimit;
            c.EnableDualStickDirectionalSpeed = _snapDualStickDirectional;
            c.EnableAmplitudeDependentAcceleration = _snapAmplitudeDependentAccel;
        }

        // ── Form closing ───────────────────────────────────────────────────
        private void OnFormClosing(object? sender, FormClosingEventArgs e)
        {
            // Auto-save on close (X or "儲存並關閉")
            Program.SaveConfiguration();
        }

        // ── Build UI skeleton ──────────────────────────────────────────────
        private void BuildUI()
        {
            _tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 10F)
            };

            _tabs.TabPages.Add(BuildBasicTab());
            _tabs.TabPages.Add(BuildMouseTab());
            _tabs.TabPages.Add(BuildTriggerTab());
            _tabs.TabPages.Add(BuildAdvancedTab());

            Controls.Add(_tabs);

            // Bottom button bar
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(8, 6, 8, 6) };
            _btnDiscard = new Button { Text = "放棄變更", Width = 100, Height = 30, Dock = DockStyle.Left };
            _btnDiscard.Click += (_, _) => { RestoreSnapshot(); Close(); };
            _btnSaveApply = new Button { Text = "儲存並套用", Width = 110, Height = 30, Dock = DockStyle.Left, Margin = new Padding(8, 0, 0, 0) };
            _btnSaveApply.Click += (_, _) => { Program.SaveConfiguration(); };
            _btnSaveClose = new Button { Text = "儲存並關閉", Width = 110, Height = 30, Dock = DockStyle.Right };
            _btnSaveClose.Click += (_, _) => Close();

            // Restart as admin button (visible only when NOT already running as admin)
            if (!Program.IsRunningAsAdmin())
            {
                var btnAdmin = new Button
                {
                    Text = "以系統管理員身分重新啟動",
                    Width = 220,
                    Height = 30,
                    Dock = DockStyle.Right,
                    Margin = new Padding(0, 0, 8, 0),
                    BackColor = System.Drawing.Color.FromArgb(220, 180, 60),
                    UseVisualStyleBackColor = false
                };
                btnAdmin.Click += (_, _) =>
                {
                    Program.SaveConfiguration();
                    Program.RestartAsAdmin();
                };
                bottom.Controls.Add(btnAdmin);
            }

            bottom.Controls.Add(_btnDiscard);
            bottom.Controls.Add(_btnSaveApply);
            bottom.Controls.Add(_btnSaveClose);
            Controls.Add(bottom);
        }

        // ── Tab builders ───────────────────────────────────────────────────

        private TabPage BuildBasicTab()
        {
            var page = MakeTabPage("基本");
            var t = MakeTable(5);
            int r = 0;

            AddNumeric(t, r++, "死區 (Deadzone)", 0, 30000, 500, 0,
                Program._config.Deadzone, v => { Program._config.Deadzone = (int)v; });

            AddNumeric(t, r++, "滑鼠速度 (MouseSpeed)", 1, 100, 1, 1,
                (decimal)Program._config.MouseSpeed, v => { Program._config.MouseSpeed = (double)v; });

            AddNumeric(t, r++, "重複延遲 (RepeatDelayMs)", 50, 1000, 50, 0,
                Program._config.RepeatDelayMs, v => { Program._config.RepeatDelayMs = (int)v; });

            AddNumeric(t, r++, "重複間隔 (RepeatIntervalMs)", 20, 500, 10, 0,
                Program._config.RepeatIntervalMs, v => { Program._config.RepeatIntervalMs = (int)v; });

            page.Controls.Add(t);
            return page;
        }

        private TabPage BuildMouseTab()
        {
            var page = MakeTabPage("滑鼠");
            var t = MakeTable(14);
            int r = 0;

            // -- 曲線模式 --
            var cmbCurve = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                DataSource = Enum.GetValues<MouseCurveMode>(),
                Width = 160
            };
            cmbCurve.SelectedItem = Program._config.MouseCurveMode;
            cmbCurve.SelectedIndexChanged += (_, _) =>
            {
                var mode = (MouseCurveMode)cmbCurve.SelectedItem!;
                Program._config.MouseCurveMode = mode;
                ShowConditionalCurveControls(mode);
            };
            AddControlRow(t, r++, "曲線模式", cmbCurve);

            // -- Exponent (Exponential only) --
            _lblExponent = new Label { Text = "指數 (Exponent)", AutoSize = true };
            _nudExponent = new NumericUpDown { Minimum = 1.0m, Maximum = 4.0m, Increment = 0.1m, DecimalPlaces = 2, Width = 90 };
            _nudExponent.Value = (decimal)Program._config.MouseSpeedExponent;
            _nudExponent.ValueChanged += (_, _) =>
            { Program._config.MouseSpeedExponent = (double)_nudExponent.Value; };
            t.Controls.Add(_lblExponent, 0, r); t.Controls.Add(_nudExponent, 1, r); r++;

            // -- Piecewise threshold --
            _lblPwThreshold = new Label { Text = "分段門檻 (PiecewiseThreshold)", AutoSize = true };
            _nudPwThreshold = new NumericUpDown { Minimum = 0.10m, Maximum = 0.90m, Increment = 0.05m, DecimalPlaces = 2, Width = 90 };
            _nudPwThreshold.Value = (decimal)Program._config.PiecewiseMouseThreshold;
            _nudPwThreshold.ValueChanged += (_, _) =>
            { Program._config.PiecewiseMouseThreshold = (double)_nudPwThreshold.Value; };
            t.Controls.Add(_lblPwThreshold, 0, r); t.Controls.Add(_nudPwThreshold, 1, r); r++;

            // -- Piecewise low speed max --
            _lblPwLowSpeedMax = new Label { Text = "分段低速上限 (PiecewiseLowSpeedMax)", AutoSize = true };
            _nudPwLowSpeedMax = new NumericUpDown { Minimum = 0.05m, Maximum = 0.50m, Increment = 0.05m, DecimalPlaces = 2, Width = 90 };
            _nudPwLowSpeedMax.Value = (decimal)Program._config.PiecewiseMouseLowSpeedMax;
            _nudPwLowSpeedMax.ValueChanged += (_, _) =>
            { Program._config.PiecewiseMouseLowSpeedMax = (double)_nudPwLowSpeedMax.Value; };
            t.Controls.Add(_lblPwLowSpeedMax, 0, r); t.Controls.Add(_nudPwLowSpeedMax, 1, r); r++;

            // -- Smoothing factor --
            AddNumeric(t, r++, "平滑係數 (SmoothingFactor)", 0, 1, 0.05m, 2,
                (decimal)Program._config.MouseSmoothingFactor,
                v => { Program._config.MouseSmoothingFactor = (double)v; });

            // -- Dynamic smoothing --
            var chkDynSmooth = new CheckBox { Text = "動態平滑 (DynamicSmoothing)", AutoSize = true };
            chkDynSmooth.Checked = Program._config.EnableDynamicMouseSmoothing;
            chkDynSmooth.CheckedChanged += (_, _) =>
            {
                Program._config.EnableDynamicMouseSmoothing = chkDynSmooth.Checked;
                _lblMinSmooth!.Visible = _nudMinSmooth!.Visible = chkDynSmooth.Checked;
                _lblMaxSmooth!.Visible = _nudMaxSmooth!.Visible = chkDynSmooth.Checked;
            };
            t.Controls.Add(chkDynSmooth, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkDynSmooth, 2);

            // -- Min/Max smoothing (conditional) --
            _lblMinSmooth = new Label { Text = "  最小平滑係數", AutoSize = true };
            _nudMinSmooth = new NumericUpDown { Minimum = 0, Maximum = 1, Increment = 0.05m, DecimalPlaces = 2, Width = 90 };
            _nudMinSmooth.Value = (decimal)Program._config.MinMouseSmoothingFactor;
            _nudMinSmooth.ValueChanged += (_, _) =>
            { Program._config.MinMouseSmoothingFactor = (double)_nudMinSmooth.Value; };
            t.Controls.Add(_lblMinSmooth, 0, r); t.Controls.Add(_nudMinSmooth, 1, r); r++;

            _lblMaxSmooth = new Label { Text = "  最大平滑係數", AutoSize = true };
            _nudMaxSmooth = new NumericUpDown { Minimum = 0, Maximum = 1, Increment = 0.05m, DecimalPlaces = 2, Width = 90 };
            _nudMaxSmooth.Value = (decimal)Program._config.MaxMouseSmoothingFactor;
            _nudMaxSmooth.ValueChanged += (_, _) =>
            { Program._config.MaxMouseSmoothingFactor = (double)_nudMaxSmooth.Value; };
            t.Controls.Add(_lblMaxSmooth, 0, r); t.Controls.Add(_nudMaxSmooth, 1, r); r++;

            // -- Inertia --
            var chkInertia = new CheckBox { Text = "慣性滑行 (MouseInertia)", AutoSize = true };
            chkInertia.Checked = Program._config.EnableMouseInertia;
            chkInertia.CheckedChanged += (_, _) =>
            { Program._config.EnableMouseInertia = chkInertia.Checked; };
            t.Controls.Add(chkInertia, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkInertia, 2);

            // -- Edge boost --
            AddNumeric(t, r++, "邊緣加速門檻 (EdgeBoostThreshold)", 0.5m, 1.0m, 0.05m, 2,
                (decimal)Program._config.MouseEdgeBoostThreshold,
                v => { Program._config.MouseEdgeBoostThreshold = (double)v; });

            AddNumeric(t, r++, "邊緣加速乘數 (EdgeBoostMultiplier)", 1.0m, 3.0m, 0.1m, 1,
                (decimal)Program._config.MouseEdgeBoostMultiplier,
                v => { Program._config.MouseEdgeBoostMultiplier = (double)v; });

            ShowConditionalCurveControls(Program._config.MouseCurveMode);
            bool dyn = Program._config.EnableDynamicMouseSmoothing;
            _lblMinSmooth.Visible = _nudMinSmooth.Visible = dyn;
            _lblMaxSmooth.Visible = _nudMaxSmooth.Visible = dyn;

            page.Controls.Add(t);
            return page;
        }

        private TabPage BuildTriggerTab()
        {
            var page = MakeTabPage("Trigger");
            var t = MakeTable(3);
            int r = 0;

            AddNumeric(t, r++, "輕按門檻 (LT/RT Light Threshold)", 0, 255, 5, 0,
                Program._config.TriggerLightThreshold,
                v => { Program._config.TriggerLightThreshold = (byte)v; });

            AddNumeric(t, r++, "重按門檻 (LT_Hard/RT_Hard Threshold)", 0, 255, 5, 0,
                Program._config.TriggerHardThreshold,
                v => { Program._config.TriggerHardThreshold = (byte)v; });

            var lbl = new Label
            {
                Text = "輕按門檻以上觸發 LT/RT；重按門檻以上同時觸發 LT_Hard/RT_Hard。\n兩者不互斥，深按時兩個按鈕都會觸發。",
                AutoSize = true,
                MaximumSize = new Size(440, 0),
                ForeColor = Color.Gray,
                Font = new Font("Segoe UI", 9F)
            };
            t.Controls.Add(lbl, 0, r); t.SetColumnSpan(lbl, 2);

            page.Controls.Add(t);
            return page;
        }

        private TabPage BuildAdvancedTab()
        {
            var page = MakeTabPage("進階");
            var t = MakeTable(16);
            int r = 0;

            // ── LT Frequency Scaling ──
            var chkLtFreq = new CheckBox { Text = "LT 深度影響重複頻率 (LtFrequencyScaling)", AutoSize = true };
            chkLtFreq.Checked = Program._config.EnableLtFrequencyScaling;
            chkLtFreq.CheckedChanged += (_, _) =>
            { Program._config.EnableLtFrequencyScaling = chkLtFreq.Checked; };
            t.Controls.Add(chkLtFreq, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkLtFreq, 2);

            AddNumeric(t, r++, "  LT 滿壓時頻率縮放上限 (LtFrequencyBoostLimit)", 0, 1, 0.05m, 2,
                (decimal)Program._config.LtFrequencyBoostLimit,
                v => { Program._config.LtFrequencyBoostLimit = (double)v; });

            // ── LT Smoothing Control ──
            var chkLtSmooth = new CheckBox { Text = "LT 深度控制平滑度 (LtSmoothingControl)", AutoSize = true };
            chkLtSmooth.Checked = Program._config.EnableLtSmoothingControl;
            chkLtSmooth.CheckedChanged += (_, _) =>
            { Program._config.EnableLtSmoothingControl = chkLtSmooth.Checked; };
            t.Controls.Add(chkLtSmooth, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkLtSmooth, 2);

            AddNumeric(t, r++, "  LT 滿壓時目標平滑係數 (LtExtremeSmoothingTarget)", 0, 0.2m, 0.01m, 3,
                (decimal)Program._config.LtExtremeSmoothingTarget,
                v => { Program._config.LtExtremeSmoothingTarget = (double)v; });

            // ── LT Mouse Speed Transition ──
            var chkLtSpeed = new CheckBox { Text = "LT 動態速度過渡 (LtMouseSpeedTransition)", AutoSize = true };
            chkLtSpeed.Checked = Program._config.EnableLtMouseSpeedTransition;
            chkLtSpeed.CheckedChanged += (_, _) =>
            { Program._config.EnableLtMouseSpeedTransition = chkLtSpeed.Checked; };
            t.Controls.Add(chkLtSpeed, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkLtSpeed, 2);

            AddNumeric(t, r++, "  LT 速度過渡起點 (LtMouseDecelFactor)", 0.1m, 3.0m, 0.1m, 2,
                (decimal)Program._config.LtMouseDecelFactor,
                v => { Program._config.LtMouseDecelFactor = (double)v; });

            AddNumeric(t, r++, "  LT 速度過渡終點 (LtMouseAccelFactor)", 0.1m, 5.0m, 0.1m, 2,
                (decimal)Program._config.LtMouseAccelFactor,
                v => { Program._config.LtMouseAccelFactor = (double)v; });

            // ── RT Mouse Speed Transition ──
            var chkRtSpeed = new CheckBox { Text = "RT 動態速度過渡 (RtMouseSpeedTransition)", AutoSize = true };
            chkRtSpeed.Checked = Program._config.EnableRtMouseSpeedTransition;
            chkRtSpeed.CheckedChanged += (_, _) =>
            { Program._config.EnableRtMouseSpeedTransition = chkRtSpeed.Checked; };
            t.Controls.Add(chkRtSpeed, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkRtSpeed, 2);

            AddNumeric(t, r++, "  RT 速度過渡起點 (RtMouseDecelFactor)", 0.1m, 3.0m, 0.1m, 2,
                (decimal)Program._config.RtMouseDecelFactor,
                v => { Program._config.RtMouseDecelFactor = (double)v; });

            AddNumeric(t, r++, "  RT 速度過渡終點 (RtMouseAccelFactor)", 0.1m, 5.0m, 0.1m, 2,
                (decimal)Program._config.RtMouseAccelFactor,
                v => { Program._config.RtMouseAccelFactor = (double)v; });

            // ── Dual Stick ──
            var chkDualPrec = new CheckBox { Text = "雙搖桿精準減速 (DualStickPrecision)", AutoSize = true };
            chkDualPrec.Checked = Program._config.EnableDualStickPrecision;
            chkDualPrec.CheckedChanged += (_, _) =>
            { Program._config.EnableDualStickPrecision = chkDualPrec.Checked; };
            t.Controls.Add(chkDualPrec, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkDualPrec, 2);

            AddNumeric(t, r++, "  精準減速上限 (PrecisionReductionLimit)", 0.1m, 1.0m, 0.05m, 2,
                (decimal)Program._config.DualStickPrecisionReductionLimit,
                v => { Program._config.DualStickPrecisionReductionLimit = (double)v; });

            var chkDualDir = new CheckBox { Text = "雙搖桿同/反向速度加成 (DualStickDirectional)", AutoSize = true };
            chkDualDir.Checked = Program._config.EnableDualStickDirectionalSpeed;
            chkDualDir.CheckedChanged += (_, _) =>
            { Program._config.EnableDualStickDirectionalSpeed = chkDualDir.Checked; };
            t.Controls.Add(chkDualDir, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkDualDir, 2);

            // ── Amplitude Dependent Accel ──
            var chkAmpAccel = new CheckBox { Text = "振幅依賴加速 (AmplitudeDependentAcceleration)", AutoSize = true };
            chkAmpAccel.Checked = Program._config.EnableAmplitudeDependentAcceleration;
            chkAmpAccel.CheckedChanged += (_, _) =>
            { Program._config.EnableAmplitudeDependentAcceleration = chkAmpAccel.Checked; };
            t.Controls.Add(chkAmpAccel, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkAmpAccel, 2);

            page.Controls.Add(t);
            return page;
        }

        // ── Helper: conditional visibility ──────────────────────────────────
        private void ShowConditionalCurveControls(MouseCurveMode mode)
        {
            bool showExp = mode == MouseCurveMode.Exponential;
            bool showPw = mode == MouseCurveMode.Piecewise;
            _lblExponent!.Visible = _nudExponent!.Visible = showExp;
            _lblPwThreshold!.Visible = _nudPwThreshold!.Visible = showPw;
            _lblPwLowSpeedMax!.Visible = _nudPwLowSpeedMax!.Visible = showPw;
        }

        // ── Populate all controls from current _config ──────────────────────
        private void PopulateControls()
        {
            // Already set during Build*, but kept for clarity / future re-use.
        }

        // ── Tab / table helpers ─────────────────────────────────────────────
        private static TabPage MakeTabPage(string title)
        {
            return new TabPage(title) { Padding = new Padding(8) };
        }

        private static TableLayoutPanel MakeTable(int rows)
        {
            var table = new TableLayoutPanel
            {
                ColumnCount = 2,
                RowCount = rows,
                Dock = DockStyle.Fill,
                Padding = new Padding(4)
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            for (int i = 0; i < rows; i++)
                table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            return table;
        }

        private static void AddNumeric(TableLayoutPanel table, int row, string label,
            decimal min, decimal max, decimal step, int decimals,
            decimal currentValue, Action<decimal> onChanged)
        {
            var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left };
            var nud = new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                Increment = step,
                DecimalPlaces = decimals,
                Width = 90
            };
            nud.Value = currentValue;
            nud.ValueChanged += (_, _) => onChanged(nud.Value);
            table.Controls.Add(lbl, 0, row);
            table.Controls.Add(nud, 1, row);
        }

        private static void AddControlRow(TableLayoutPanel table, int row, string label, Control ctrl)
        {
            var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left };
            table.Controls.Add(lbl, 0, row);
            table.Controls.Add(ctrl, 1, row);
        }
    }
}
