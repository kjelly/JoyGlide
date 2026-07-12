using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using HidSharp;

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
        private double _snapLtMaxRepeatRateHz;
        private double _snapLtDigitalRampMs;
        private bool _snapLtSmoothing;
        private double _snapLtExtremeSmoothTarget;
        private bool _snapLtSpeedTransition;
        private double _snapLtDecel;
        private double _snapLtAccel;
        private bool _snapRtSpeedTransition;
        private double _snapRtDecel;
        private double _snapRtAccel;
        private bool _snapEnableOskRtSwitchInputMethod;
        private bool _snapEnableOskCcSwitchInputMethod;
        private bool _snapEnableOskAcSwitchInputMethod;
        private uint _snapOskSwitchInputMethodVK;
        private bool _snapEnableOskCursorPrecision;
        private double _snapOskCursorSpeedMultiplier;
        private int _snapOskCursorEdgePaddingPx;
        private bool _snapDualStickPrecision;
        private double _snapPrecisionLimit;
        private bool _snapDualStickDirectional;
        private bool _snapAmplitudeDependentAccel;

        // ── Stick Range Calibration snapshots ───────────────────────────────
        private int _snapStickCalPlateauWindow;
        private double _snapStickCalPlateauTightness;
        private double _snapStickCalActiveRegionFraction;
        private double _snapStickCalMaxBoost;

        // ── Stick Gestures snapshots ─────────────────────────────────────────
        private bool _snapEnableStickGestures;
        private bool _snapShowStickGestureOverlay;

        // ── Haptics snapshots ────────────────────────────────────────────────
        private bool _snapEnableHaptics;
        private double _snapHapticIntensity;
        private bool _snapHapticSectorChange;
        private bool _snapHapticKeyType;
        private bool _snapHapticStickSnap;
        private bool _snapHapticGestureStroke;
        private bool _snapHapticGestureCommit;
        private bool _snapHapticStateToggle;

        private int _snapGestureStartThreshold;
        private int _snapGestureReleaseThreshold;
        // Per-(stick, direction) snapshot: action type + argument text.
        private readonly Dictionary<(StickGestureOverlay.Stick, Direction), (string Action, string Arg)>
            _snapStickGestures = new();
        // Deep-copied snapshots of the multi-segment sequence lists (for Discard).
        private List<StickGestureSequence> _snapLeftStickSequences = new();
        private List<StickGestureSequence> _snapRightStickSequences = new();
        // Deep-copied snapshots of every mapping the "按鍵對應" tab can edit (for Discard).
        private Dictionary<string, ButtonAction> _snapButtonMappings = new();
        private Dictionary<string, Dictionary<string, ButtonAction>> _snapAppMappings = new();
        private Dictionary<string, ButtonAction> _snapLayer2 = new();
        private Dictionary<string, Dictionary<string, ButtonAction>> _snapAppLayer2 = new();
        private Dictionary<string, Dictionary<Direction, ButtonAction>> _snapAppLeftG = new();
        private Dictionary<string, Dictionary<Direction, ButtonAction>> _snapAppRightG = new();
        private Dictionary<string, List<StickGestureSequence>> _snapAppLeftS = new();
        private Dictionary<string, List<StickGestureSequence>> _snapAppRightS = new();
        private Dictionary<string, List<string>> _snapProcessGroups = new();
        private List<string> _snapActiveControllers = new();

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
            _snapLtMaxRepeatRateHz = c.LtMaxRepeatRateHz;
            _snapLtDigitalRampMs = c.LtDigitalRampMs;
            _snapLtSmoothing = c.EnableLtSmoothingControl;
            _snapLtExtremeSmoothTarget = c.LtExtremeSmoothingTarget;
            _snapLtSpeedTransition = c.EnableLtMouseSpeedTransition;
            _snapLtDecel = c.LtMouseDecelFactor;
            _snapLtAccel = c.LtMouseAccelFactor;
            _snapRtSpeedTransition = c.EnableRtMouseSpeedTransition;
            _snapRtDecel = c.RtMouseDecelFactor;
            _snapRtAccel = c.RtMouseAccelFactor;
            _snapEnableOskRtSwitchInputMethod = c.EnableOskRtSwitchInputMethod;
            _snapEnableOskCcSwitchInputMethod = c.EnableOskCcSwitchInputMethod;
            _snapEnableOskAcSwitchInputMethod = c.EnableOskAcSwitchInputMethod;
            _snapOskSwitchInputMethodVK = c.OskSwitchInputMethodVK;
            _snapEnableOskCursorPrecision = c.EnableOskCursorPrecision;
            _snapOskCursorSpeedMultiplier = c.OskCursorSpeedMultiplier;
            _snapOskCursorEdgePaddingPx = c.OskCursorEdgePaddingPx;
            _snapDualStickPrecision = c.EnableDualStickPrecision;
            _snapPrecisionLimit = c.DualStickPrecisionReductionLimit;
            _snapDualStickDirectional = c.EnableDualStickDirectionalSpeed;
            _snapAmplitudeDependentAccel = c.EnableAmplitudeDependentAcceleration;
            _snapStickCalPlateauWindow = c.StickCalPlateauWindow;
            _snapStickCalPlateauTightness = c.StickCalPlateauTightness;
            _snapStickCalActiveRegionFraction = c.StickCalActiveRegionFraction;
            _snapStickCalMaxBoost = c.StickCalMaxBoost;
            _snapEnableHaptics = c.EnableHaptics;
            _snapHapticIntensity = c.HapticIntensity;
            _snapHapticSectorChange = c.HapticSectorChange;
            _snapHapticKeyType = c.HapticKeyType;
            _snapHapticStickSnap = c.HapticStickSnap;
            _snapHapticGestureStroke = c.HapticGestureStroke;
            _snapHapticGestureCommit = c.HapticGestureCommit;
            _snapHapticStateToggle = c.HapticStateToggle;
            // Stick gesture snapshots.
            _snapEnableStickGestures = c.EnableStickGestures;
            _snapShowStickGestureOverlay = c.ShowStickGestureOverlay;

            _snapGestureStartThreshold = c.GestureStartThreshold;
            _snapGestureReleaseThreshold = c.GestureReleaseThreshold;
            _snapStickGestures.Clear();
            foreach (var kv in c.LeftStickGestures)
                _snapStickGestures[(StickGestureOverlay.Stick.Left, kv.Key)] = (kv.Value.Action, kv.Value.Label);
            foreach (var kv in c.RightStickGestures)
                _snapStickGestures[(StickGestureOverlay.Stick.Right, kv.Key)] = (kv.Value.Action, kv.Value.Label);
            _snapLeftStickSequences = CloneSequences(c.LeftStickGestureSequences);
            _snapRightStickSequences = CloneSequences(c.RightStickGestureSequences);
            _snapButtonMappings = CloneJson(c.ButtonMappings);
            _snapAppMappings = CloneJson(c.AppSpecificMappings);
            _snapLayer2 = CloneJson(c.Layer2Mappings);
            _snapAppLayer2 = CloneJson(c.AppSpecificLayer2Mappings);
            _snapAppLeftG = CloneJson(c.AppSpecificLeftStickGestures);
            _snapAppRightG = CloneJson(c.AppSpecificRightStickGestures);
            _snapAppLeftS = CloneJson(c.AppSpecificLeftStickGestureSequences);
            _snapAppRightS = CloneJson(c.AppSpecificRightStickGestureSequences);
            _snapProcessGroups = CloneJson(c.ProcessGroups);
            _snapActiveControllers = new List<string>(c.ActiveControllers ?? new List<string> { "All" });
        }

        // Generic deep clone via JSON round-trip (used for Discard snapshots).
        private static T CloneJson<T>(T src) where T : new()
        {
            try
            {
                string json = System.Text.Json.JsonSerializer.Serialize(src);
                return System.Text.Json.JsonSerializer.Deserialize<T>(json) ?? new T();
            }
            catch { return new T(); }
        }

        // Deep-copy a sequence list via JSON round-trip so Discard can restore it
        // without sharing references with the live config.
        private static List<StickGestureSequence> CloneSequences(List<StickGestureSequence> src)
        {
            if (src == null) return new();
            try
            {
                string json = System.Text.Json.JsonSerializer.Serialize(src);
                return System.Text.Json.JsonSerializer.Deserialize<List<StickGestureSequence>>(json)
                       ?? new();
            }
            catch { return new(); }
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
            c.LtMaxRepeatRateHz = _snapLtMaxRepeatRateHz;
            c.LtDigitalRampMs = _snapLtDigitalRampMs;
            c.EnableLtSmoothingControl = _snapLtSmoothing;
            c.LtExtremeSmoothingTarget = _snapLtExtremeSmoothTarget;
            c.EnableLtMouseSpeedTransition = _snapLtSpeedTransition;
            c.LtMouseDecelFactor = _snapLtDecel;
            c.LtMouseAccelFactor = _snapLtAccel;
            c.EnableRtMouseSpeedTransition = _snapRtSpeedTransition;
            c.RtMouseDecelFactor = _snapRtDecel;
            c.RtMouseAccelFactor = _snapRtAccel;
            c.EnableOskRtSwitchInputMethod = _snapEnableOskRtSwitchInputMethod;
            c.EnableOskCcSwitchInputMethod = _snapEnableOskCcSwitchInputMethod;
            c.EnableOskAcSwitchInputMethod = _snapEnableOskAcSwitchInputMethod;
            c.OskSwitchInputMethodVK = _snapOskSwitchInputMethodVK;
            c.EnableOskCursorPrecision = _snapEnableOskCursorPrecision;
            c.OskCursorSpeedMultiplier = _snapOskCursorSpeedMultiplier;
            c.OskCursorEdgePaddingPx = _snapOskCursorEdgePaddingPx;
            c.EnableDualStickPrecision = _snapDualStickPrecision;
            c.DualStickPrecisionReductionLimit = _snapPrecisionLimit;
            c.EnableDualStickDirectionalSpeed = _snapDualStickDirectional;
            c.EnableAmplitudeDependentAcceleration = _snapAmplitudeDependentAccel;
            c.StickCalPlateauWindow = _snapStickCalPlateauWindow;
            c.StickCalPlateauTightness = _snapStickCalPlateauTightness;
            c.StickCalActiveRegionFraction = _snapStickCalActiveRegionFraction;
            c.StickCalMaxBoost = _snapStickCalMaxBoost;
            c.EnableHaptics = _snapEnableHaptics;
            c.HapticIntensity = _snapHapticIntensity;
            c.HapticSectorChange = _snapHapticSectorChange;
            c.HapticKeyType = _snapHapticKeyType;
            c.HapticStickSnap = _snapHapticStickSnap;
            c.HapticGestureStroke = _snapHapticGestureStroke;
            c.HapticGestureCommit = _snapHapticGestureCommit;
            c.HapticStateToggle = _snapHapticStateToggle;
            Program.ConfigureCalibrators(); // Re-apply restored calibration config to calibrators
            // Stick gesture restore.
            c.EnableStickGestures = _snapEnableStickGestures;
            c.ShowStickGestureOverlay = _snapShowStickGestureOverlay;
            c.GestureStartThreshold = _snapGestureStartThreshold;

            c.GestureReleaseThreshold = _snapGestureReleaseThreshold;
            c.LeftStickGestures.Clear();
            c.RightStickGestures.Clear();
            foreach (var kv in _snapStickGestures)
            {
                var act = new ButtonAction { Action = kv.Value.Action, Label = kv.Value.Arg };
                if (kv.Key.Item1 == StickGestureOverlay.Stick.Left)
                    c.LeftStickGestures[kv.Key.Item2] = act;
                else
                    c.RightStickGestures[kv.Key.Item2] = act;
            }
            c.LeftStickGestureSequences = CloneSequences(_snapLeftStickSequences);
            c.RightStickGestureSequences = CloneSequences(_snapRightStickSequences);
            c.ButtonMappings = CloneJson(_snapButtonMappings);
            c.AppSpecificMappings = CloneJson(_snapAppMappings);
            c.Layer2Mappings = CloneJson(_snapLayer2);
            c.AppSpecificLayer2Mappings = CloneJson(_snapAppLayer2);
            c.AppSpecificLeftStickGestures = CloneJson(_snapAppLeftG);
            c.AppSpecificRightStickGestures = CloneJson(_snapAppRightG);
            c.AppSpecificLeftStickGestureSequences = CloneJson(_snapAppLeftS);
            c.AppSpecificRightStickGestureSequences = CloneJson(_snapAppRightS);
            c.ProcessGroups = CloneJson(_snapProcessGroups);
            c.ActiveControllers = new List<string>(_snapActiveControllers);
            // Re-parse: JSON clones drop the [JsonIgnore] ParsedVirtualKeys, so
            // rebuild them or restored button mappings won't fire at runtime.
            Program.ParseConfigurationKeys(c);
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
            _tabs.TabPages.Add(BuildGamepadsTab());
            _tabs.TabPages.Add(BuildMonitorTab());
            _tabs.TabPages.Add(BuildMouseTab());
            _tabs.TabPages.Add(BuildTriggerTab());
            _tabs.TabPages.Add(BuildAdvancedTab());
            _tabs.TabPages.Add(BuildStickCalibrationTab());
            _tabs.TabPages.Add(BuildStickGesturesTab());
            _tabs.TabPages.Add(BuildMappingsTab());
            _tabs.TabPages.Add(BuildProcessGroupsTab());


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
            var t = MakeTable(20);
            int r = 0;

            // ── On-Screen Keyboard: RT → switch input method ──
            var chkOskRt = new CheckBox { Text = "螢幕鍵盤開啟時按 RT 切換輸入法 (OskRtSwitchInputMethod)", AutoSize = true };
            chkOskRt.Checked = Program._config.EnableOskRtSwitchInputMethod;
            chkOskRt.CheckedChanged += (_, _) =>
            { Program._config.EnableOskRtSwitchInputMethod = chkOskRt.Checked; };
            t.Controls.Add(chkOskRt, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkOskRt, 2);

            // ── On-Screen Keyboard: Command Center → switch input method ──
            var chkOskCc = new CheckBox { Text = "螢幕鍵盤開啟時按 Command Center 鍵切換輸入法 (OskCcSwitchInputMethod)", AutoSize = true };
            chkOskCc.Checked = Program._config.EnableOskCcSwitchInputMethod;
            chkOskCc.CheckedChanged += (_, _) =>
            { Program._config.EnableOskCcSwitchInputMethod = chkOskCc.Checked; };
            t.Controls.Add(chkOskCc, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkOskCc, 2);

            // ── On-Screen Keyboard: Armoury Crate → switch input method ──
            var chkOskAc = new CheckBox { Text = "螢幕鍵盤開啟時按 Armoury Crate 鍵切換輸入法 (OskAcSwitchInputMethod)", AutoSize = true };
            chkOskAc.Checked = Program._config.EnableOskAcSwitchInputMethod;
            chkOskAc.CheckedChanged += (_, _) =>
            { Program._config.EnableOskAcSwitchInputMethod = chkOskAc.Checked; };
            t.Controls.Add(chkOskAc, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkOskAc, 2);

            // ── On-Screen Keyboard: Keyboard Hook VK code → switch input method ──
            AddNumeric(t, r++, "  螢幕鍵盤開啟時切換輸入法虛擬鍵碼 (OskSwitchInputMethodVK, 例如 135=F24)", 0, 255, 1, 0,
                (decimal)Program._config.OskSwitchInputMethodVK,
                v => { Program._config.OskSwitchInputMethodVK = (uint)v; });

            // ── On-Screen Keyboard: cursor precision (slowdown) ──
            // When the cursor is over the OSK, the right-stick mouse is slowed
            // down so the small key targets are easier to aim at (AGENTS.md
            // §1 — RStick is still the mouse, just slower over the OSK).
            var chkOskCursor = new CheckBox { Text = "螢幕鍵盤區域減速（右搖桿滑鼠在 OSK 上方時減速） (OskCursorPrecision)", AutoSize = true };
            chkOskCursor.Checked = Program._config.EnableOskCursorPrecision;
            chkOskCursor.CheckedChanged += (_, _) =>
            { Program._config.EnableOskCursorPrecision = chkOskCursor.Checked; };
            t.Controls.Add(chkOskCursor, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkOskCursor, 2);

            AddNumeric(t, r++, "  螢幕鍵盤區域減速倍率 (OskCursorSpeedMultiplier, 0.05–1.0)", 0.05m, 1.0m, 0.05m, 2,
                (decimal)Program._config.OskCursorSpeedMultiplier,
                v => { Program._config.OskCursorSpeedMultiplier = (double)v; });

            AddNumeric(t, r++, "  螢幕鍵盤邊緣內收像素（OskCursorEdgePaddingPx）", 0, 64, 1, 0,
                (decimal)Program._config.OskCursorEdgePaddingPx,
                v => { Program._config.OskCursorEdgePaddingPx = (int)v; });

            // ── LT Frequency Scaling ──
            var chkLtFreq = new CheckBox { Text = "LT 深度影響重複頻率 (LtFrequencyScaling)", AutoSize = true };
            chkLtFreq.Checked = Program._config.EnableLtFrequencyScaling;
            chkLtFreq.CheckedChanged += (_, _) =>
            { Program._config.EnableLtFrequencyScaling = chkLtFreq.Checked; };
            t.Controls.Add(chkLtFreq, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkLtFreq, 2);

            AddNumeric(t, r++, "  LT 滿壓時最高重複頻率 (LtMaxRepeatRateHz, 次/秒)", 1, 120, 1m, 0,
                (decimal)Program._config.LtMaxRepeatRateHz,
                v => { Program._config.LtMaxRepeatRateHz = (double)v; });
            AddNumeric(t, r++, "  數位扳機漸進時間 (LtDigitalRampMs, 毫秒)", 0, 3000, 50m, 0,
                (decimal)Program._config.LtDigitalRampMs,
                v => { Program._config.LtDigitalRampMs = (double)v; });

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

        private TabPage BuildStickCalibrationTab()
        {
            var page = MakeTabPage("搖桿校準");
            var t = MakeTable(12);
            int r = 0;

            // Live status labels
            var lblActiveController = new Label { Text = "偵測中...", AutoSize = true, Font = new Font("Segoe UI", 10F, FontStyle.Bold) };
            AddControlRow(t, r++, "目前作用中控制器", lblActiveController);

            var lblLStickRange = new Label { Text = "未偵測到", AutoSize = true };
            AddControlRow(t, r++, "左搖桿實體極限 (Learned Max)", lblLStickRange);

            var lblRStickRange = new Label { Text = "未偵測到", AutoSize = true };
            AddControlRow(t, r++, "右搖桿實體極限 (Learned Max)", lblRStickRange);

            // Calibration buttons
            var btnResetRange = new Button { Text = "重置所有範圍校準", Width = 180, Height = 32 };
            btnResetRange.Click += (s, e) =>
            {
                Program.ResetStickRangeCalibration();
                MessageBox.Show("已重置所有範圍校準！將重新開始學習搖桿最大實體極限。", "JoyGlide", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            AddControlRow(t, r++, "重置實體邊界範圍", btnResetRange);

            var btnStartDriftCal = new Button { Text = "開始置中飄移校正", Width = 180, Height = 32 };
            btnStartDriftCal.Click += (s, e) =>
            {
                MessageBox.Show("請放開雙手，保持左右搖桿靜止 2 秒鐘。\n\n點擊確認後開始校正，完成時會發出嗶聲。", "JoyGlide", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Program.StartStickDriftCalibrationExternally();
            };
            AddControlRow(t, r++, "中心偏移校正", btnStartDriftCal);

            // Add calibration parameters
            var lblParamsHeader = new Label { Text = "── 範圍校準進階參數 ──", AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), Margin = new Padding(0, 10, 0, 5) };
            t.Controls.Add(lblParamsHeader, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(lblParamsHeader, 2);

            // StickCalPlateauWindow
            var nudWindow = new NumericUpDown { Minimum = 5, Maximum = 100, Value = Program._config.StickCalPlateauWindow, Width = 90 };
            nudWindow.ValueChanged += (s, e) => { Program._config.StickCalPlateauWindow = (int)nudWindow.Value; Program.ConfigureCalibrators(); };
            AddControlRow(t, r++, "  高原檢測視窗大小 (PlateauWindow)", nudWindow);

            // StickCalPlateauTightness
            var nudTightness = new NumericUpDown { Minimum = 0.005m, Maximum = 0.100m, Increment = 0.005m, DecimalPlaces = 3, Value = (decimal)Program._config.StickCalPlateauTightness, Width = 90 };
            nudTightness.ValueChanged += (s, e) => { Program._config.StickCalPlateauTightness = (double)nudTightness.Value; Program.ConfigureCalibrators(); };
            AddControlRow(t, r++, "  邊緣抖動容差率 (PlateauTightness)", nudTightness);

            // StickCalActiveRegionFraction
            var nudActiveRegion = new NumericUpDown { Minimum = 0.10m, Maximum = 0.90m, Increment = 0.05m, DecimalPlaces = 2, Value = (decimal)Program._config.StickCalActiveRegionFraction, Width = 90 };
            nudActiveRegion.ValueChanged += (s, e) => { Program._config.StickCalActiveRegionFraction = (double)nudActiveRegion.Value; Program.ConfigureCalibrators(); };
            AddControlRow(t, r++, "  主動校準振幅起點 (ActiveRegionFraction)", nudActiveRegion);

            // StickCalMaxBoost
            var nudMaxBoost = new NumericUpDown { Minimum = 1.0m, Maximum = 5.0m, Increment = 0.1m, DecimalPlaces = 1, Value = (decimal)Program._config.StickCalMaxBoost, Width = 90 };
            nudMaxBoost.ValueChanged += (s, e) => { Program._config.StickCalMaxBoost = (double)nudMaxBoost.Value; Program.ConfigureCalibrators(); };
            AddControlRow(t, r++, "  最大校準放大倍率 (MaxBoost)", nudMaxBoost);

            // Setup a timer to poll calibration status live
            var liveTimer = new System.Windows.Forms.Timer { Interval = 100 };
            liveTimer.Tick += (s, e) =>
            {
                if (page.Disposing || page.IsDisposed)
                {
                    liveTimer.Stop();
                    liveTimer.Dispose();
                    return;
                }

                if (_tabs.SelectedTab == page)
                {
                    var (controllerName, lMax, rMax) = Program.GetActiveCalibrationStatus();
                    lblActiveController.Text = controllerName;
                    lblLStickRange.Text = lMax;
                    lblRStickRange.Text = rMax;
                }
            };
            page.HandleCreated += (s, e) => liveTimer.Start();
            page.HandleDestroyed += (s, e) => { liveTimer.Stop(); liveTimer.Dispose(); };

            page.Controls.Add(t);
            return page;
        }

        // ── Helper: conditional visibility ──────────────────────────────────

        // ?? Stick Gestures tab ????????????????????????????????????????????????
        private TabPage BuildStickGesturesTab()
        {
            var page = MakeTabPage("?▼?");
            var t = MakeTable(20);
            int r = 0;

            // ?? master toggles ?????????????????????????????????????????????
            var chkEnable = new CheckBox { Text = "??▼? (EnableStickGestures)", AutoSize = true };
            chkEnable.Checked = Program._config.EnableStickGestures;
            chkEnable.CheckedChanged += (_, _) =>
            { Program._config.EnableStickGestures = chkEnable.Checked; };
            t.Controls.Add(chkEnable, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkEnable, 2);

            var chkShow = new CheckBox { Text = "憿舐內?恍??Ｘ (ShowStickGestureOverlay)", AutoSize = true };
            chkShow.Checked = Program._config.ShowStickGestureOverlay;
            chkShow.CheckedChanged += (_, _) =>
            { Program._config.ShowStickGestureOverlay = chkShow.Checked; };
            t.Controls.Add(chkShow, 0, r); t.Controls.Add(new Control(), 1, r); r++;
            t.SetColumnSpan(chkShow, 2);

            // ?? thresholds ?????????????????????????????????????????????????
            AddNumeric(t, r++, "韏瑕??瑼?(GestureStartThreshold, 0-32767)", 0, 32767, 500, 0,
                Program._config.GestureStartThreshold,
                v => { Program._config.GestureStartThreshold = (int)v; });

            AddNumeric(t, r++, "??瑼?(GestureReleaseThreshold, 0-32767)", 0, 32767, 500, 0,
                Program._config.GestureReleaseThreshold,
                v => { Program._config.GestureReleaseThreshold = (int)v; });

            // ?? action dropdown options (kept in sync with ButtonAction.Action) ?
            var actionOptions = new[]
            {
                "None", "KeyPress", "ComboPress",
                "MouseLeftClick", "MouseRightClick", "MouseMiddleClick",
                "MouseScrollUp", "MouseScrollDown",
                "ShowOSK", "ShowQuickActions", "CalibrateStick", "RunProcess",
            };

            // ?? Left-stick gesture map ?????????????????????????????????????
            var lblL = new Label
            {
                Text = "撌行?獢踵???(?? LB ????",
                AutoSize = true,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 140, 220),
            };
            t.Controls.Add(lblL, 0, r); t.SetColumnSpan(lblL, 2); r++;

            BuildGestureRows(t, ref r, StickGestureOverlay.Stick.Left, actionOptions);

            // ?? Right-stick gesture map ????????????????????????????????????
            var lblR = new Label
            {
                Text = "?單?獢踵???(?? LB ????",
                AutoSize = true,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                ForeColor = Color.FromArgb(220, 110, 0),
            };
            t.Controls.Add(lblR, 0, r); t.SetColumnSpan(lblR, 2); r++;

            BuildGestureRows(t, ref r, StickGestureOverlay.Stick.Right, actionOptions);

            // ── Multi-segment (combo) gestures ──────────────────────────────
            var lblSeq = new Label
            {
                Text = "多段方向手勢 (依序組合，例：上→右→下)",
                AutoSize = true,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 150, 90),
            };
            t.Controls.Add(lblSeq, 0, r); t.SetColumnSpan(lblSeq, 2); r++;

            BuildSequenceEditor(t, ref r, StickGestureOverlay.Stick.Left, actionOptions);
            BuildSequenceEditor(t, ref r, StickGestureOverlay.Stick.Right, actionOptions);

            // ?? hint ??????????????????????????????????????????????????????
            var hint = new Label
            {
                Text = "Hold LB to enter Layer 2.  A gesture pad appears at the bottom of the screen.\n" +
                       "Push the stick in any direction and release back to centre to commit one gesture;\n" +
                       "any action bound to that direction fires immediately.  Release LB at any time to\n" +
                       "exit and restore the original stick behaviour.  The Argument field uses:\n" +
                       "  KeyPress: a key name (e.g. Enter, A, Tab)\n" +
                       "  ComboPress: '+'-joined (e.g. Ctrl+C, Alt+F4)\n" +
                       "  RunProcess: full executable path.",
                AutoSize = true,
                MaximumSize = new Size(440, 0),
                ForeColor = Color.Gray,
                Font = new Font("Segoe UI", 9F),
            };
            t.Controls.Add(hint, 0, r); t.SetColumnSpan(hint, 2); r++;

            // The gesture tab is now tall (single-direction + multi-segment maps);
            // let it scroll vertically instead of clipping the lower controls.
            t.Dock = DockStyle.Top;
            t.AutoSize = true;
            t.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            page.AutoScroll = true;

            page.Controls.Add(t);
            return page;
        }

        // Helper: build the 4 direction rows (Up/Down/Left/Right) for a given stick.
        // Each row is [direction label] [action dropdown] [argument textbox].
        // Reads from / writes to Program._config.LeftStickGestures or .RightStickGestures.
        private void BuildGestureRows(TableLayoutPanel t, ref int r,
            StickGestureOverlay.Stick stick, string[] actionOptions)
        {
            var dict = (stick == StickGestureOverlay.Stick.Left)
                ? Program._config.LeftStickGestures
                : Program._config.RightStickGestures;

            var dirNames = new (Direction dir, string label)[]
            {
                (Direction.Up,    "??銝"),
                (Direction.Down,  "??銝"),
                (Direction.Left,  "??撌行"),
                (Direction.Right, "???單"),
            };

            foreach (var (dir, name) in dirNames)
            {
                var lbl = new Label { Text = name, AutoSize = true, Anchor = AnchorStyles.Left };

                var cmb = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Width = 130,
                };
                cmb.Items.AddRange(actionOptions);
                string currentAction = "None";
                string currentArg = "";
                if (dict.TryGetValue(dir, out var existing))
                {
                    currentAction = string.IsNullOrEmpty(existing.Action) ? "None" : existing.Action;
                    if (!string.IsNullOrEmpty(existing.Label)) currentArg = existing.Label;
                    else if (!string.IsNullOrEmpty(existing.VirtualKey)) currentArg = existing.VirtualKey;
                    else if (existing.ParsedVirtualKeys != null && existing.ParsedVirtualKeys.Count > 0)
                    {
                        var sb = new System.Text.StringBuilder();
                        foreach (var vk in existing.ParsedVirtualKeys)
                        {
                            if (sb.Length > 0) sb.Append('+');
                            sb.Append("0x").Append(vk.ToString("X2"));
                        }
                        currentArg = sb.ToString();
                    }
                }
                cmb.SelectedItem = currentAction;
                if (cmb.SelectedIndex < 0) cmb.SelectedIndex = 0;

                var txt = new TextBox { Width = 200, Text = currentArg };

                EventHandler onActionChanged = (_, _) =>
                {
                    string a = (string)cmb.SelectedItem!;
                    var act = new ButtonAction { Action = a, Label = txt.Text };
                    if (a.Equals("KeyPress", StringComparison.OrdinalIgnoreCase) ||
                        a.Equals("ComboPress", StringComparison.OrdinalIgnoreCase))
                    {
                        ParseGestureKeyArgument(act, txt.Text);
                    }
                    else if (a.Equals("RunProcess", StringComparison.OrdinalIgnoreCase))
                    {
                        act.Path = txt.Text;
                    }
                    dict[dir] = act;
                };
                EventHandler onArgChanged = (_, _) =>
                {
                    string a = (string)cmb.SelectedItem!;
                    var act = new ButtonAction { Action = a, Label = txt.Text };
                    if (a.Equals("KeyPress", StringComparison.OrdinalIgnoreCase) ||
                        a.Equals("ComboPress", StringComparison.OrdinalIgnoreCase))
                    {
                        ParseGestureKeyArgument(act, txt.Text);
                    }
                    else if (a.Equals("RunProcess", StringComparison.OrdinalIgnoreCase))
                    {
                        act.Path = txt.Text;
                    }
                    dict[dir] = act;
                };
                cmb.SelectedIndexChanged += onActionChanged;
                txt.TextChanged += onArgChanged;

                t.Controls.Add(lbl, 0, r);
                t.Controls.Add(cmb, 1, r);

                r++;
                var lblArg = new Label
                {
                    Text = "    ?",
                    AutoSize = true,
                    Anchor = AnchorStyles.Left,
                    ForeColor = Color.DimGray
                };
                t.Controls.Add(lblArg, 0, r);
                t.Controls.Add(txt, 1, r);
                r++;
            }
        }

        // Build the multi-segment gesture editor for one stick: a list of the
        // currently-bound sequences, plus a compose row (direction sequence +
        // action + argument + Add) and a Remove button.
        private void BuildSequenceEditor(TableLayoutPanel t, ref int r,
            StickGestureOverlay.Stick stick, string[] actionOptions)
        {
            var list = (stick == StickGestureOverlay.Stick.Left)
                ? Program._config.LeftStickGestureSequences
                : Program._config.RightStickGestureSequences;

            var title = new Label
            {
                Text = (stick == StickGestureOverlay.Stick.Left ? "左搖桿" : "右搖桿") + " 多段組合：",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                ForeColor = (stick == StickGestureOverlay.Stick.Left)
                    ? Color.FromArgb(0, 140, 220) : Color.FromArgb(220, 110, 0),
            };
            t.Controls.Add(title, 0, r); t.SetColumnSpan(title, 2); r++;

            var lb = new ListBox { Width = 440, Height = 64, HorizontalScrollbar = true };
            void RefreshList()
            {
                lb.BeginUpdate();
                lb.Items.Clear();
                foreach (var b in list) lb.Items.Add(FormatSequenceBinding(b));
                lb.EndUpdate();
            }
            RefreshList();
            t.Controls.Add(lb, 0, r); t.SetColumnSpan(lb, 2); r++;

            var compose = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Padding(0),
            };
            var txtSeq = new TextBox { Width = 100, PlaceholderText = "上 右 下" };
            var cmb = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 120,
            };
            cmb.Items.AddRange(actionOptions);
            var txtArg = new TextBox { Width = 100, PlaceholderText = "參數 Ctrl+C" };
            var btnAdd = new Button { Text = "新增", Width = 52, Height = 24, Margin = new Padding(4, 1, 0, 0) };
            btnAdd.Click += (_, _) =>
            {
                var seq = ParseDirectionSequence(txtSeq.Text);
                if (seq.Count == 0)
                {
                    MessageBox.Show("請輸入方向序列，例如：上 右 下 / U R D / ↑→↓",
                        "JoyGlide", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string a = cmb.SelectedItem as string ?? "None";
                var act = new ButtonAction { Action = a, Label = txtArg.Text };
                if (a.Equals("KeyPress", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("ComboPress", StringComparison.OrdinalIgnoreCase))
                    ParseGestureKeyArgument(act, txtArg.Text);
                else if (a.Equals("RunProcess", StringComparison.OrdinalIgnoreCase))
                    act.Path = txtArg.Text;
                list.Add(new StickGestureSequence { Sequence = seq, Action = act });
                RefreshList();
                txtSeq.Clear();
                txtArg.Clear();
            };
            compose.Controls.Add(txtSeq);
            compose.Controls.Add(cmb);
            compose.Controls.Add(txtArg);
            compose.Controls.Add(btnAdd);
            t.Controls.Add(compose, 0, r); t.SetColumnSpan(compose, 2); r++;

            var btnRemove = new Button { Text = "刪除選取", Width = 84, Height = 24, Anchor = AnchorStyles.Left };
            btnRemove.Click += (_, _) =>
            {
                int idx = lb.SelectedIndex;
                if (idx >= 0 && idx < list.Count)
                {
                    list.RemoveAt(idx);
                    RefreshList();
                }
            };
            t.Controls.Add(btnRemove, 0, r); t.SetColumnSpan(btnRemove, 2); r++;
        }

        // "↑ → ↓  =  ComboPress (Ctrl+C)" display string for one binding.
        private static string FormatSequenceBinding(StickGestureSequence b)
        {
            var arrows = new System.Text.StringBuilder();
            if (b.Sequence != null)
            {
                foreach (var d in b.Sequence)
                {
                    if (arrows.Length > 0) arrows.Append(' ');
                    arrows.Append(SeqArrow(d));
                }
            }
            string act;
            if (b.Action == null) act = "None";
            else if (!string.IsNullOrEmpty(b.Action.Label)) act = $"{b.Action.Action} ({b.Action.Label})";
            else act = string.IsNullOrEmpty(b.Action.Action) ? "None" : b.Action.Action;
            return $"{arrows}  =  {act}";
        }

        private static string SeqArrow(Direction d) => d switch
        {
            Direction.Up => "↑",
            Direction.Down => "↓",
            Direction.Left => "←",
            Direction.Right => "→",
            _ => "·",
        };

        // Parse a free-form direction sequence into an ordered Direction list.
        // Accepts arrows (↑↓←→), Chinese (上下左右), English words / single
        // letters (up/u, down/d, left/l, right/r), separated by spaces, commas,
        // plus signs, dashes, or nothing at all.  Consecutive duplicates are
        // collapsed (a real stroke never reports the same direction twice).
        private static List<Direction> ParseDirectionSequence(string raw)
        {
            var result = new List<Direction>();
            if (string.IsNullOrWhiteSpace(raw)) return result;

            var token = new System.Text.StringBuilder();
            void Flush()
            {
                if (token.Length == 0) return;
                AddSeqDir(result, ResolveDirectionToken(token.ToString()));
                token.Clear();
            }

            foreach (char ch in raw)
            {
                switch (ch)
                {
                    case '↑': case '上': Flush(); AddSeqDir(result, Direction.Up); break;
                    case '↓': case '下': Flush(); AddSeqDir(result, Direction.Down); break;
                    case '←': case '左': Flush(); AddSeqDir(result, Direction.Left); break;
                    case '→': case '右': Flush(); AddSeqDir(result, Direction.Right); break;
                    default:
                        if (char.IsLetter(ch)) token.Append(ch);
                        else Flush(); // any other char = delimiter
                        break;
                }
            }
            Flush();
            return result;
        }

        private static void AddSeqDir(List<Direction> list, Direction d)
        {
            if (d == Direction.None) return;
            if (list.Count > 0 && list[list.Count - 1] == d) return; // collapse repeats
            list.Add(d);
        }

        private static Direction ResolveDirectionToken(string token) => token.Trim().ToLower() switch
        {
            "up" or "u" => Direction.Up,
            "down" or "d" => Direction.Down,
            "left" or "l" => Direction.Left,
            "right" or "r" => Direction.Right,
            _ => Direction.None,
        };

        // Parse a "Ctrl+Shift+A"-style string into a ButtonAction's
        // VirtualKey (for KeyPress) or VirtualKeys (for ComboPress) + Label.
        private static void ParseGestureKeyArgument(ButtonAction act, string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            var parts = raw.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0) return;
            act.Label = string.Join("+", parts);

            var vks = new List<ushort>();
            foreach (var p in parts)
            {
                if (TryResolveVKey(p, out var vk))
                {
                    vks.Add(vk);
                }
            }
            act.ParsedVirtualKeys = vks;
            if (vks.Count > 0) act.ParsedVirtualKey = vks[^1];
            if (vks.Count == 1)
            {
                act.VirtualKey = vks[0].ToString();
                act.VirtualKeys = new List<string> { vks[0].ToString() };
            }
            else
            {
                var s = new List<string>();
                foreach (var v in vks) s.Add(v.ToString());
                act.VirtualKeys = s;
                act.VirtualKey = vks[^1].ToString();
            }
        }

        // Tiny VK resolver for the gesture UI.  Mirrors the public
        // "ButtonMappings" key format: case-insensitive name.  Falls back
        // to a single-char mapping (A?, 0??) and common names.
        private static bool TryResolveVKey(string token, out ushort vk)
        {
            vk = 0;
            if (string.IsNullOrEmpty(token)) return false;
            if (token.Length == 1)
            {
                char c = token[0];
                if (c >= 'A' && c <= 'Z') { vk = (ushort)c; return true; }
                if (c >= '0' && c <= '9') { vk = (ushort)c; return true; }
            }
            switch (token.ToLowerInvariant())
            {
                case "ctrl": case "control": vk = 0x11; return true;
                case "shift": vk = 0x10; return true;
                case "alt": vk = 0x12; return true;
                case "win": case "lwin": vk = 0x5B; return true;
                case "enter": case "return": vk = 0x0D; return true;
                case "esc": case "escape": vk = 0x1B; return true;
                case "tab": vk = 0x09; return true;
                case "space": vk = 0x20; return true;
                case "backspace": vk = 0x08; return true;
                case "delete": case "del": vk = 0x2E; return true;
                case "home": vk = 0x24; return true;
                case "end": vk = 0x23; return true;
                case "pageup": vk = 0x21; return true;
                case "pagedown": vk = 0x22; return true;
                case "left": vk = 0x25; return true;
                case "up": vk = 0x26; return true;
                case "right": vk = 0x27; return true;
                case "down": vk = 0x28; return true;
                case "insert": vk = 0x2D; return true;
                case "f1": vk = 0x70; return true;
                case "f2": vk = 0x71; return true;
                case "f3": vk = 0x72; return true;
                case "f4": vk = 0x73; return true;
                case "f5": vk = 0x74; return true;
                case "f6": vk = 0x75; return true;
                case "f7": vk = 0x76; return true;
                case "f8": vk = 0x77; return true;
                case "f9": vk = 0x78; return true;
                case "f10": vk = 0x79; return true;
                case "f11": vk = 0x7A; return true;
                case "f12": vk = 0x7B; return true;
            }
            if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                ushort.TryParse(token.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out var hx))
            {
                vk = hx; return true;
            }
            return false;
        }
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
        // ════════════════════════════════════════════════════════════════════
        //  按鍵對應 tab — view & edit every controller→key binding, per scope
        //  (一般 / Layer 2 / 搖桿手勢) and per program (全域 or app-specific).
        // ════════════════════════════════════════════════════════════════════
        private static readonly string[] _allButtons =
        {
            "A", "B", "X", "Y", "LB", "RB", "LT", "LT_Hard", "RT", "RT_Hard",
            "Start", "Back", "LStickClick", "RStickClick",
            "DPadUp", "DPadDown", "DPadLeft", "DPadRight",
            "DPadLeftUp", "DPadRightUp", "DPadLeftDown", "DPadRightDown",
        };
        private static readonly string[] _layer2Buttons =
        {
            "A", "B", "X", "Y",
            "DPadUp", "DPadDown", "DPadLeft", "DPadRight",
            "DPadLeftUp", "DPadRightUp", "DPadLeftDown", "DPadRightDown",
        };
        private static readonly string[] _actionOptionsFull =
        {
            "None", "KeyPress", "ComboPress",
            "MouseLeftClick", "MouseRightClick", "MouseMiddleClick",
            "MouseScrollUp", "MouseScrollDown",
            "ShowOSK", "ShowQuickActions", "CalibrateStick", "RunProcess",
        };

        private TabPage BuildMappingsTab()
        {
            var page = MakeTabPage("按鍵對應");

            var top = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = false,
                Padding = new Padding(6, 6, 6, 4),
            };
            var cmbCat = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
            cmbCat.Items.AddRange(new object[] { "一般按鍵", "Layer 2 按鍵", "左搖桿手勢", "右搖桿手勢" });
            var cmbApp = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 190 };
            void ReloadApps()
            {
                cmbApp.Items.Clear();
                cmbApp.Items.Add("全域 (預設)");
                foreach (var a in KnownApps()) cmbApp.Items.Add(a);
            }
            ReloadApps();
            cmbApp.SelectedIndex = 0;
            cmbCat.SelectedIndex = 0;

            top.Controls.Add(new Label { Text = "類別:", AutoSize = true, Margin = new Padding(3, 8, 3, 0) });
            top.Controls.Add(cmbCat);
            top.Controls.Add(new Label { Text = "程式:", AutoSize = true, Margin = new Padding(14, 8, 3, 0) });
            top.Controls.Add(cmbApp);

            var host = new Panel { Dock = DockStyle.Fill, AutoScroll = true };

            string CurrentApp()
            {
                string s = (cmbApp.Text ?? "").Trim();
                if (s.Length == 0 || s.StartsWith("全域")) return "";
                return s.ToLower();
            }

            void Rebuild()
            {
                host.Controls.Clear();
                var t = MakeTable(2);
                t.Dock = DockStyle.Top; t.AutoSize = true; t.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                int r = 0;
                string cat = cmbCat.SelectedItem as string ?? "一般按鍵";
                string app = CurrentApp();
                var c = Program._config;

                var info = new Label
                {
                    Text = app == "" ? "範圍：全域（所有程式預設）"
                                     : $"範圍：{app}（覆寫全域；未設定的鍵沿用全域）",
                    AutoSize = true,
                    ForeColor = Color.Gray,
                    Margin = new Padding(3, 2, 3, 6),
                };
                t.Controls.Add(info, 0, r); t.SetColumnSpan(info, 2); r++;

                if (cat == "一般按鍵" || cat == "Layer 2 按鍵")
                {
                    bool l2 = cat == "Layer 2 按鍵";
                    foreach (var btn in (l2 ? _layer2Buttons : _allButtons))
                    {
                        string b = btn;
                        Func<ButtonAction?> get = () =>
                        {
                            Dictionary<string, ButtonAction>? d = app == ""
                                ? (l2 ? c.Layer2Mappings : c.ButtonMappings)
                                : (l2 ? (c.AppSpecificLayer2Mappings.TryGetValue(app, out var x) ? x : null)
                                      : (c.AppSpecificMappings.TryGetValue(app, out var y) ? y : null));
                            return d != null && d.TryGetValue(b, out var a) ? a : null;
                        };
                        Action<ButtonAction?> set = (a) =>
                        {
                            Dictionary<string, ButtonAction> d = app == ""
                                ? (l2 ? c.Layer2Mappings : c.ButtonMappings)
                                : (l2 ? EnsureApp(c.AppSpecificLayer2Mappings, app)
                                      : EnsureApp(c.AppSpecificMappings, app));
                            if (a == null) d.Remove(b); else d[b] = a;
                        };
                        AddActionEditorRow(t, r++, b, _actionOptionsFull, get, set);
                    }
                }
                else
                {
                    bool left = cat == "左搖桿手勢";
                    var dirs = new (Direction d, string n)[]
                    {
                        (Direction.Up, "↑ 上"), (Direction.Down, "↓ 下"),
                        (Direction.Left, "← 左"), (Direction.Right, "→ 右"),
                    };
                    foreach (var (dir, nm) in dirs)
                    {
                        Direction dd = dir;
                        Func<ButtonAction?> get = () =>
                        {
                            Dictionary<Direction, ButtonAction>? d = app == ""
                                ? (left ? c.LeftStickGestures : c.RightStickGestures)
                                : (left ? (c.AppSpecificLeftStickGestures.TryGetValue(app, out var x) ? x : null)
                                        : (c.AppSpecificRightStickGestures.TryGetValue(app, out var y) ? y : null));
                            return d != null && d.TryGetValue(dd, out var a) ? a : null;
                        };
                        Action<ButtonAction?> set = (a) =>
                        {
                            Dictionary<Direction, ButtonAction> d = app == ""
                                ? (left ? c.LeftStickGestures : c.RightStickGestures)
                                : (left ? EnsureAppG(c.AppSpecificLeftStickGestures, app)
                                        : EnsureAppG(c.AppSpecificRightStickGestures, app));
                            if (a == null) d.Remove(dd); else d[dd] = a;
                        };
                        AddActionEditorRow(t, r++, nm, _actionOptionsFull, get, set);
                    }
                    Func<List<StickGestureSequence>> ensureSeq = () => app == ""
                        ? (left ? c.LeftStickGestureSequences : c.RightStickGestureSequences)
                        : (left ? EnsureAppS(c.AppSpecificLeftStickGestureSequences, app)
                                : EnsureAppS(c.AppSpecificRightStickGestureSequences, app));
                    AddSequenceEditor(t, ref r, _actionOptionsFull, ensureSeq);
                }

                host.Controls.Add(t);
            }

            cmbCat.SelectedIndexChanged += (_, _) => Rebuild();
            cmbApp.SelectedIndexChanged += (_, _) => Rebuild();
            cmbApp.Leave += (_, _) => Rebuild();
            cmbApp.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Rebuild(); } };

            Rebuild();

            page.Controls.Add(host); // Fill (added first so Top docks above it)
            page.Controls.Add(top);
            return page;
        }

        // ════════════════════════════════════════════════════════════════════
        //  程式群組 tab — define which processes belong to each group.
        // ════════════════════════════════════════════════════════════════════
        private TabPage BuildProcessGroupsTab()
        {
            var page = MakeTabPage("程式群組");
            var t = MakeTable(8);
            t.Dock = DockStyle.Top; t.AutoSize = true; t.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            page.AutoScroll = true;
            int r = 0;

            var lblInfo = new Label
            {
                Text = "群組讓一組程序共用同一套對應（在「按鍵對應」分頁選該群組來編輯動作）。\n" +
                       "程序名請用小寫、不含 .exe，例如 chrome、notepad、windowsterminal。",
                AutoSize = true,
                ForeColor = Color.Gray,
                Margin = new Padding(3, 2, 3, 8),
            };
            t.Controls.Add(lblInfo, 0, r); t.SetColumnSpan(lblInfo, 2); r++;

            var cmbGroup = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 200 };
            var txtMembers = new TextBox
            {
                Multiline = true,
                Width = 380,
                Height = 170,
                ScrollBars = ScrollBars.Vertical,
                AcceptsReturn = true,
                WordWrap = false,
            };

            void ReloadGroups(string? sel = null)
            {
                cmbGroup.Items.Clear();
                foreach (var g in Program._config.ProcessGroups.Keys) cmbGroup.Items.Add(g);
                if (sel != null && cmbGroup.Items.Contains(sel)) cmbGroup.SelectedItem = sel;
                else if (cmbGroup.Items.Count > 0) cmbGroup.SelectedIndex = 0;
                else { cmbGroup.Text = ""; txtMembers.Lines = System.Array.Empty<string>(); }
            }
            void LoadMembers()
            {
                string g = (cmbGroup.Text ?? "").Trim().ToLower();
                txtMembers.Lines = Program._config.ProcessGroups.TryGetValue(g, out var mem)
                    ? mem.ToArray() : System.Array.Empty<string>();
            }

            var rowTop = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            rowTop.Controls.Add(new Label { Text = "群組:", AutoSize = true, Margin = new Padding(3, 8, 3, 0) });
            rowTop.Controls.Add(cmbGroup);
            var btnNew = new Button { Text = "新增群組", Width = 80, Height = 24, Margin = new Padding(8, 1, 0, 0) };
            var btnDel = new Button { Text = "刪除群組", Width = 80, Height = 24, Margin = new Padding(4, 1, 0, 0) };
            rowTop.Controls.Add(btnNew); rowTop.Controls.Add(btnDel);
            t.Controls.Add(rowTop, 0, r); t.SetColumnSpan(rowTop, 2); r++;

            var lblMem = new Label { Text = "成員（每行一個程序名）:", AutoSize = true, Margin = new Padding(3, 6, 3, 2) };
            t.Controls.Add(lblMem, 0, r); t.SetColumnSpan(lblMem, 2); r++;
            t.Controls.Add(txtMembers, 0, r); t.SetColumnSpan(txtMembers, 2); r++;

            var btnApply = new Button { Text = "套用成員", Width = 90, Height = 26, Margin = new Padding(3, 4, 3, 0) };
            t.Controls.Add(btnApply, 0, r); t.SetColumnSpan(btnApply, 2); r++;

            cmbGroup.SelectedIndexChanged += (_, _) => LoadMembers();
            btnApply.Click += (_, _) =>
            {
                string g = (cmbGroup.Text ?? "").Trim().ToLower();
                if (g.Length == 0) { MessageBox.Show("請先選擇或輸入群組名稱。", "JoyGlide"); return; }
                var list = new List<string>();
                foreach (var line in txtMembers.Lines)
                {
                    string s = line.Trim().ToLower();
                    if (s.Length > 0 && !list.Contains(s)) list.Add(s);
                }
                Program._config.ProcessGroups[g] = list;
                ReloadGroups(g);
            };
            btnNew.Click += (_, _) =>
            {
                string g = (cmbGroup.Text ?? "").Trim().ToLower();
                if (g.Length == 0) { MessageBox.Show("請在群組欄輸入新群組名稱後再按新增。", "JoyGlide"); return; }
                if (!Program._config.ProcessGroups.ContainsKey(g))
                    Program._config.ProcessGroups[g] = new List<string>();
                ReloadGroups(g); LoadMembers();
            };
            btnDel.Click += (_, _) =>
            {
                string g = (cmbGroup.SelectedItem as string) ?? (cmbGroup.Text ?? "").Trim().ToLower();
                if (Program._config.ProcessGroups.Remove(g)) { ReloadGroups(); LoadMembers(); }
            };

            ReloadGroups();
            LoadMembers();

            page.Controls.Add(t);
            return page;
        }

        // Builds [label] [action combo] [argument box] bound to get/set delegates.
        private void AddActionEditorRow(TableLayoutPanel t, int row, string label,
            string[] opts, Func<ButtonAction?> get, Action<ButtonAction?> set)
        {
            var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 3, 0) };
            var cmb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
            cmb.Items.AddRange(opts);
            var txt = new TextBox { Width = 190 };

            var cur = get();
            string a = cur?.Action ?? "None";
            if (string.IsNullOrEmpty(a)) a = "None";
            cmb.SelectedItem = a;
            if (cmb.SelectedIndex < 0) cmb.SelectedIndex = 0;
            txt.Text = ActionArgText(cur);

            void Apply()
            {
                string act = cmb.SelectedItem as string ?? "None";
                set(BuildActionFromText(act, txt.Text));
            }
            cmb.SelectedIndexChanged += (_, _) => Apply();
            txt.TextChanged += (_, _) => Apply();

            var flow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            flow.Controls.Add(cmb);
            flow.Controls.Add(txt);
            t.Controls.Add(lbl, 0, row);
            t.Controls.Add(flow, 1, row);
        }

        // Scope-aware multi-segment editor (list + compose row + remove).
        private void AddSequenceEditor(TableLayoutPanel t, ref int r, string[] opts,
            Func<List<StickGestureSequence>> ensureList)
        {
            var lblTitle = new Label
            {
                Text = "多段組合 (依序方向 → 動作)：",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                ForeColor = Color.FromArgb(0, 150, 90),
                Margin = new Padding(3, 8, 3, 2),
            };
            t.Controls.Add(lblTitle, 0, r); t.SetColumnSpan(lblTitle, 2); r++;

            var lb = new ListBox { Width = 440, Height = 64, HorizontalScrollbar = true };
            void Refresh()
            {
                lb.BeginUpdate(); lb.Items.Clear();
                foreach (var b in ensureList()) lb.Items.Add(FormatSequenceBinding(b));
                lb.EndUpdate();
            }
            Refresh();
            t.Controls.Add(lb, 0, r); t.SetColumnSpan(lb, 2); r++;

            var compose = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var txtSeq = new TextBox { Width = 100, PlaceholderText = "上 右 下" };
            var cmb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
            cmb.Items.AddRange(opts);
            var txtArg = new TextBox { Width = 100, PlaceholderText = "Ctrl+C" };
            var btnAdd = new Button { Text = "新增", Width = 52, Height = 24, Margin = new Padding(4, 1, 0, 0) };
            btnAdd.Click += (_, _) =>
            {
                var seq = ParseDirectionSequence(txtSeq.Text);
                if (seq.Count == 0)
                {
                    MessageBox.Show("請輸入方向序列，例如：上 右 下 / U R D / ↑→↓",
                        "JoyGlide", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                var ba = BuildActionFromText(cmb.SelectedItem as string ?? "None", txtArg.Text);
                if (ba == null)
                {
                    MessageBox.Show("請選擇一個動作（不能為 None）。", "JoyGlide",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                ensureList().Add(new StickGestureSequence { Sequence = seq, Action = ba });
                Refresh(); txtSeq.Clear(); txtArg.Clear();
            };
            compose.Controls.Add(txtSeq); compose.Controls.Add(cmb);
            compose.Controls.Add(txtArg); compose.Controls.Add(btnAdd);
            t.Controls.Add(compose, 0, r); t.SetColumnSpan(compose, 2); r++;

            var btnRemove = new Button { Text = "刪除選取", Width = 84, Height = 24, Anchor = AnchorStyles.Left };
            btnRemove.Click += (_, _) =>
            {
                int i = lb.SelectedIndex;
                var l = ensureList();
                if (i >= 0 && i < l.Count) { l.RemoveAt(i); Refresh(); }
            };
            t.Controls.Add(btnRemove, 0, r); t.SetColumnSpan(btnRemove, 2); r++;
        }

        // Build a ButtonAction from an action name + argument text, storing key
        // NAMES (matching config convention) and parsing them for runtime use.
        // Returns null for "None" (meaning: clear the binding).
        private static ButtonAction? BuildActionFromText(string action, string text)
        {
            if (string.IsNullOrEmpty(action) || action.Equals("None", StringComparison.OrdinalIgnoreCase))
                return null;
            string txt = (text ?? "").Trim();
            var ba = new ButtonAction { Action = action };
            if (action.Equals("ComboPress", StringComparison.OrdinalIgnoreCase))
            {
                var parts = txt.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                // Never persist an empty ComboPress — that silently blanks the binding.
                // Treat "no keys yet" as "unset" so the existing mapping is left intact
                // until the user finishes typing a real key combination.
                if (parts.Length == 0) return null;
                ba.VirtualKeys = new List<string>(parts);
                ba.Label = string.Join("+", parts);
            }
            else if (action.Equals("KeyPress", StringComparison.OrdinalIgnoreCase))
            {
                // Same guard for a single-key press with no key specified.
                if (txt.Length == 0) return null;
                ba.VirtualKey = txt;
                ba.Label = txt;
            }
            else if (action.Equals("RunProcess", StringComparison.OrdinalIgnoreCase))
            {
                ba.Path = txt;
                ba.Label = txt;
            }
            else
            {
                ba.Label = action; // MouseLeftClick / ShowOSK / etc. need no argument
            }
            Program.ParseButtonAction(ba);
            return ba;
        }

        // Best-effort editable argument string for an existing action.
        private static string ActionArgText(ButtonAction? a)
        {
            if (a == null) return "";
            string act = a.Action ?? "";
            if (act.Equals("RunProcess", StringComparison.OrdinalIgnoreCase)) return a.Path ?? "";
            if (act.Equals("KeyPress", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(a.VirtualKey) && !IsNumericToken(a.VirtualKey))
                return a.VirtualKey;
            if (act.Equals("ComboPress", StringComparison.OrdinalIgnoreCase) &&
                a.VirtualKeys != null && a.VirtualKeys.Count > 0)
            {
                bool names = true;
                foreach (var k in a.VirtualKeys) if (IsNumericToken(k)) { names = false; break; }
                if (names) return string.Join("+", a.VirtualKeys);
            }
            // Fall back: pull "(...)" out of a descriptive label like "貼上 (Ctrl+V)".
            string lbl = a.Label ?? "";
            int i = lbl.LastIndexOf('('); int j = lbl.LastIndexOf(')');
            if (i >= 0 && j > i) return lbl.Substring(i + 1, j - i - 1);
            return lbl;
        }

        private static bool IsNumericToken(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char ch in s) if (!char.IsDigit(ch)) return false;
            return true;
        }

        // Distinct, sorted list of every program that has any app-specific override.
        private static List<string> KnownApps()
        {
            var set = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var c = Program._config;
            foreach (var k in c.ProcessGroups.Keys) set.Add(k);
            foreach (var k in c.AppSpecificMappings.Keys) set.Add(k);
            foreach (var k in c.AppSpecificLayer2Mappings.Keys) set.Add(k);
            foreach (var k in c.AppSpecificLeftStickGestures.Keys) set.Add(k);
            foreach (var k in c.AppSpecificRightStickGestures.Keys) set.Add(k);
            foreach (var k in c.AppSpecificLeftStickGestureSequences.Keys) set.Add(k);
            foreach (var k in c.AppSpecificRightStickGestureSequences.Keys) set.Add(k);
            return new List<string>(set);
        }

        private static Dictionary<string, ButtonAction> EnsureApp(
            Dictionary<string, Dictionary<string, ButtonAction>> outer, string app)
        {
            if (!outer.TryGetValue(app, out var d)) { d = new(); outer[app] = d; }
            return d;
        }
        private static Dictionary<Direction, ButtonAction> EnsureAppG(
            Dictionary<string, Dictionary<Direction, ButtonAction>> outer, string app)
        {
            if (!outer.TryGetValue(app, out var d)) { d = new(); outer[app] = d; }
            return d;
        }
        private static List<StickGestureSequence> EnsureAppS(
            Dictionary<string, List<StickGestureSequence>> outer, string app)
        {
            if (!outer.TryGetValue(app, out var d)) { d = new(); outer[app] = d; }
            return d;
        }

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

        private TabPage BuildGamepadsTab()
        {
            var page = MakeTabPage("生效手把");

            var layout = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(12)
            };

            var chkAll = new CheckBox
            {
                Text = "套用到所有連線的手把 (全部)",
                AutoSize = true,
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, 12)
            };

            var lblList = new Label
            {
                Text = "選擇生效的手把：",
                AutoSize = true,
                Font = new Font("Segoe UI", 10F),
                Margin = new Padding(0, 0, 0, 6)
            };

            var clbControllers = new CheckedListBox
            {
                Width = 460,
                Height = 250,
                Font = new Font("Segoe UI", 10F),
                CheckOnClick = true
            };

            layout.Controls.Add(chkAll);
            layout.Controls.Add(lblList);
            layout.Controls.Add(clbControllers);

            // Populate the checklist
            var c = Program._config;
            if (c.ActiveControllers == null)
            {
                c.ActiveControllers = new List<string> { "All" };
            }
            bool isAll = c.ActiveControllers.Count == 0 || c.ActiveControllers.Contains("All");
            chkAll.Checked = isAll;
            clbControllers.Enabled = !isAll;

            // Define items list
            var items = new List<ControllerItem>();

            // 1. XInput 1-4
            for (uint i = 0; i < 4; i++)
            {
                string id = $"XInput #{i + 1}";
                bool isConnected = XInputNative.XInputGetState(i, out _) == 0;
                items.Add(new ControllerItem
                {
                    DisplayName = $"XInput 手把 {i + 1}",
                    Identifier = id,
                    IsConnected = isConnected
                });
            }

            // 2. Switch Pro (HID)
            {
                string id = "Switch Pro (HID)";
                bool isConnected = Program._switchStateConnected || DeviceList.Local.GetHidDevices(0x057E).Any(d => d.ProductID == 0x2009);
                items.Add(new ControllerItem
                {
                    DisplayName = "Switch Pro 手把 (HID)",
                    Identifier = id,
                    IsConnected = isConnected
                });
            }

            // 3. DInput controllers
            var connectedDInput = DInputDevice.EnumerateDevices();
            var processedGuids = new HashSet<Guid>();
            foreach (var dev in connectedDInput)
            {
                string guidStr = dev.Guid.ToString();
                string id = $"DInput: {guidStr}|{dev.Name}";
                items.Add(new ControllerItem
                {
                    DisplayName = dev.Name,
                    Identifier = id,
                    IsConnected = true
                });
                processedGuids.Add(dev.Guid);
            }

            // Disconnected saved DInput controllers
            foreach (var activeId in c.ActiveControllers)
            {
                if (activeId.StartsWith("DInput: ", StringComparison.OrdinalIgnoreCase))
                {
                    var parts = activeId.Substring(8).Split('|');
                    if (parts.Length > 0 && Guid.TryParse(parts[0], out var guid))
                    {
                        if (!processedGuids.Contains(guid))
                        {
                            string name = parts.Length > 1 ? parts[1] : "未知 DInput 手把";
                            items.Add(new ControllerItem
                            {
                                DisplayName = name,
                                Identifier = activeId,
                                IsConnected = false
                            });
                        }
                    }
                }
            }

            // Add to CheckedListBox
            foreach (var item in items)
            {
                clbControllers.Items.Add(item);
                // Set checked status
                bool isChecked = !isAll && 
                    (item.Identifier.StartsWith("DInput: ") 
                        ? c.ActiveControllers.Any(x => x.StartsWith("DInput: " + item.Identifier.Substring(8).Split('|')[0], StringComparison.OrdinalIgnoreCase))
                        : c.ActiveControllers.Contains(item.Identifier));
                clbControllers.SetItemChecked(clbControllers.Items.Count - 1, isChecked);
            }

            // Update configuration when items checked
            Action updateConfig = () =>
            {
                if (chkAll.Checked)
                {
                    c.ActiveControllers = new List<string> { "All" };
                    clbControllers.Enabled = false;
                }
                else
                {
                    clbControllers.Enabled = true;
                    c.ActiveControllers = new List<string>();
                    for (int i = 0; i < clbControllers.CheckedItems.Count; i++)
                    {
                        if (clbControllers.CheckedItems[i] is ControllerItem item)
                        {
                            c.ActiveControllers.Add(item.Identifier);
                        }
                    }
                }
            };

            chkAll.CheckedChanged += (s, e) => updateConfig();
            clbControllers.ItemCheck += (s, e) =>
            {
                BeginInvoke(new Action(() => updateConfig()));
            };

            page.Controls.Add(layout);
            return page;
        }

        private TabPage BuildMonitorTab()
        {
            var page = MakeTabPage("即時監測");

            var mainFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(8)
            };

            var monitorTable = new TableLayoutPanel
            {
                Width = 475,
                Height = 155,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 8)
            };
            monitorTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130)); 
            monitorTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130)); 
            monitorTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));  
            monitorTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F)); 
            monitorTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var panelLeft = new DoubleBufferedPanel { Size = new Size(120, 150), Font = new Font("Segoe UI", 8F) };
            var panelRight = new DoubleBufferedPanel { Size = new Size(120, 150), Font = new Font("Segoe UI", 8F) };
            var panelTriggers = new DoubleBufferedPanel { Size = new Size(80, 150), Font = new Font("Segoe UI", 8F) };

            panelLeft.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(25, 25, 35));
                int cx = panelLeft.Width / 2;
                int cy = panelLeft.Height / 2 - 10;
                int rMax = Math.Min(cx, cy) - 5;

                using (var pen = new Pen(Color.FromArgb(60, 60, 80), 1f))
                {
                    g.DrawLine(pen, cx, 0, cx, panelLeft.Height - 20);
                    g.DrawLine(pen, 0, cy, panelLeft.Width, cy);
                    g.DrawEllipse(pen, cx - rMax, cy - rMax, rMax * 2, rMax * 2);
                }

                int dz = Program._config.Deadzone;
                float rDz = (float)((dz / 32768.0) * rMax);
                using (var pen = new Pen(Color.FromArgb(180, 80, 80), 1.2f))
                {
                    pen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
                    g.DrawEllipse(pen, cx - rDz, cy - rDz, rDz * 2, rDz * 2);
                }

                float px = (float)((Program.LiveLX / 32768.0) * rMax) + cx;
                float py = (float)(-(Program.LiveLY / 32768.0) * rMax) + cy;
                using (var pen = new Pen(Color.FromArgb(0, 180, 255), 1.5f))
                {
                    g.DrawLine(pen, cx, cy, px, py);
                }
                using (var brush = new SolidBrush(Color.FromArgb(0, 180, 255)))
                {
                    g.FillEllipse(brush, px - 3.5f, py - 3.5f, 7, 7);
                }

                string text = $"L-Stick (Arrows)\nLX: {Program.LiveLX}\nLY: {Program.LiveLY}";
                using (var font = new Font("Segoe UI", 7.5F))
                using (var brush = new SolidBrush(Color.FromArgb(200, 200, 220)))
                {
                    var sz = g.MeasureString(text, font);
                    g.DrawString(text, font, brush, (panelLeft.Width - sz.Width) / 2, panelLeft.Height - 22);
                }
            };

            panelRight.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(25, 25, 35));
                int cx = panelRight.Width / 2;
                int cy = panelRight.Height / 2 - 10;
                int rMax = Math.Min(cx, cy) - 5;

                using (var pen = new Pen(Color.FromArgb(60, 60, 80), 1f))
                {
                    g.DrawLine(pen, cx, 0, cx, panelRight.Height - 20);
                    g.DrawLine(pen, 0, cy, panelRight.Width, cy);
                    g.DrawEllipse(pen, cx - rMax, cy - rMax, rMax * 2, rMax * 2);
                }

                int dzX = Program._config.RStickDeadzoneX > 0 ? Program._config.RStickDeadzoneX : Program._config.Deadzone;
                int dzY = Program._config.RStickDeadzoneY > 0 ? Program._config.RStickDeadzoneY : Program._config.Deadzone;
                float rDzX = (float)((dzX / 32768.0) * rMax);
                float rDzY = (float)((dzY / 32768.0) * rMax);
                using (var pen = new Pen(Color.FromArgb(180, 80, 80), 1.2f))
                {
                    pen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
                    if (Program._config.EnableEllipticalDeadzone)
                    {
                        g.DrawEllipse(pen, cx - rDzX, cy - rDzY, rDzX * 2, rDzY * 2);
                    }
                    else
                    {
                        float rDzAvg = (rDzX + rDzY) / 2.0f;
                        g.DrawEllipse(pen, cx - rDzAvg, cy - rDzAvg, rDzAvg * 2, rDzAvg * 2);
                    }
                }

                float px = (float)((Program.LiveRX / 32768.0) * rMax) + cx;
                float py = (float)(-(Program.LiveRY / 32768.0) * rMax) + cy;
                using (var pen = new Pen(Color.FromArgb(0, 220, 120), 1.5f))
                {
                    g.DrawLine(pen, cx, cy, px, py);
                }
                using (var brush = new SolidBrush(Color.FromArgb(0, 220, 120)))
                {
                    g.FillEllipse(brush, px - 3.5f, py - 3.5f, 7, 7);
                }

                string text = $"R-Stick (Mouse)\nRX: {Program.LiveRX}\nRY: {Program.LiveRY}";
                using (var font = new Font("Segoe UI", 7.5F))
                using (var brush = new SolidBrush(Color.FromArgb(200, 200, 220)))
                {
                    var sz = g.MeasureString(text, font);
                    g.DrawString(text, font, brush, (panelRight.Width - sz.Width) / 2, panelRight.Height - 22);
                }
            };

            panelTriggers.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.Clear(Color.FromArgb(25, 25, 35));

                int w = panelTriggers.Width;
                int h = panelTriggers.Height - 20;
                int barW = 16;
                int gap = (w - 2 * barW) / 3;
                int ltX = gap;
                int rtX = gap * 2 + barW;

                using (var bgBrush = new SolidBrush(Color.FromArgb(45, 45, 60)))
                {
                    g.FillRectangle(bgBrush, ltX, 10, barW, h - 20);
                    g.FillRectangle(bgBrush, rtX, 10, barW, h - 20);
                }

                int activeH = h - 20;
                float ltPct = Program.LiveLT / 255f;
                float rtPct = Program.LiveRT / 255f;

                using (var ltBrush = new SolidBrush(Color.FromArgb(240, 170, 0)))
                using (var rtBrush = new SolidBrush(Color.FromArgb(240, 80, 0)))
                {
                    g.FillRectangle(ltBrush, ltX, 10 + activeH * (1 - ltPct), barW, activeH * ltPct);
                    g.FillRectangle(rtBrush, rtX, 10 + activeH * (1 - rtPct), barW, activeH * rtPct);
                }

                int lightY = 10 + (int)(activeH * (1 - Program._config.TriggerLightThreshold / 255f));
                int hardY = 10 + (int)(activeH * (1 - Program._config.TriggerHardThreshold / 255f));
                using (var lightPen = new Pen(Color.FromArgb(200, 200, 200), 1f))
                using (var hardPen = new Pen(Color.FromArgb(255, 60, 60), 1.2f))
                {
                    g.DrawLine(lightPen, ltX - 2, lightY, ltX + barW + 2, lightY);
                    g.DrawLine(lightPen, rtX - 2, lightY, rtX + barW + 2, lightY);
                    g.DrawLine(hardPen, ltX - 2, hardY, ltX + barW + 2, hardY);
                    g.DrawLine(hardPen, rtX - 2, hardY, rtX + barW + 2, hardY);
                }

                using (var font = new Font("Segoe UI", 7.5F))
                using (var brush = new SolidBrush(Color.FromArgb(200, 200, 220)))
                {
                    g.DrawString($"LT: {Program.LiveLT}", font, brush, ltX - 2, panelTriggers.Height - 20);
                    g.DrawString($"RT: {Program.LiveRT}", font, brush, rtX - 2, panelTriggers.Height - 20);
                }
            };

            monitorTable.Controls.Add(panelLeft, 0, 0);
            monitorTable.Controls.Add(panelRight, 1, 0);
            monitorTable.Controls.Add(panelTriggers, 2, 0);

            var statsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(4, 2, 4, 2)
            };

            var lblGyroTitle = new Label { Text = "陀螺儀 (IMU)：", AutoSize = true, Font = new Font("Segoe UI", 8F, FontStyle.Bold), ForeColor = Color.LightGray };
            var lblPitch = new Label { Text = "Pitch: 0.00 °/s", AutoSize = true, Font = new Font("Consolas", 8F), ForeColor = Color.FromArgb(220, 220, 220) };
            var lblRoll = new Label { Text = "Roll:  0.00 °/s", AutoSize = true, Font = new Font("Consolas", 8F), ForeColor = Color.FromArgb(220, 220, 220) };
            var lblYaw = new Label { Text = "Yaw:   0.00 °/s", AutoSize = true, Font = new Font("Consolas", 8F), ForeColor = Color.FromArgb(220, 220, 220) };

            var lblBatteryTitle = new Label { Text = "控制器狀態：", AutoSize = true, Font = new Font("Segoe UI", 8F, FontStyle.Bold), ForeColor = Color.LightGray, Margin = new Padding(0, 6, 0, 2) };
            var lblBattery = new Label { Text = "電量: 取得中...", AutoSize = true, Font = new Font("Segoe UI", 8F), ForeColor = Color.FromArgb(220, 220, 220) };

            statsPanel.Controls.Add(lblGyroTitle);
            statsPanel.Controls.Add(lblPitch);
            statsPanel.Controls.Add(lblRoll);
            statsPanel.Controls.Add(lblYaw);
            statsPanel.Controls.Add(lblBatteryTitle);
            statsPanel.Controls.Add(lblBattery);

            monitorTable.Controls.Add(statsPanel, 3, 0);
            mainFlow.Controls.Add(monitorTable);

            var groupHaptics = new GroupBox
            {
                Text = "控制器震動與觸覺回饋設定",
                Width = 475,
                Height = 230,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Padding = new Padding(10)
            };

            var hapticsFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = true,
                Padding = new Padding(4)
            };

            var chkHaptics = new CheckBox
            {
                Text = "啟用觸覺震動回饋 (EnableHaptics)",
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Checked = Program._config.EnableHaptics,
                Margin = new Padding(0, 0, 0, 6)
            };
            chkHaptics.CheckedChanged += (_, _) => { Program._config.EnableHaptics = chkHaptics.Checked; };

            var lblIntensity = new Label
            {
                Text = $"震動強度 (HapticIntensity): {(int)(Program._config.HapticIntensity * 100)}%",
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5F),
                Margin = new Padding(0, 0, 0, 2)
            };

            var tbIntensity = new TrackBar
            {
                Minimum = 0,
                Maximum = 100,
                Value = (int)(Program._config.HapticIntensity * 100),
                TickFrequency = 10,
                Width = 220,
                Height = 35,
                Margin = new Padding(0, 0, 0, 6)
            };
            tbIntensity.ValueChanged += (_, _) =>
            {
                Program._config.HapticIntensity = tbIntensity.Value / 100.0;
                lblIntensity.Text = $"震動強度 (HapticIntensity): {tbIntensity.Value}%";
            };

            var chkSectorChange = new CheckBox { Text = "圓形鍵盤選區切換 (HapticSectorChange)", AutoSize = true, Font = new Font("Segoe UI", 8.5F), Checked = Program._config.HapticSectorChange, Margin = new Padding(0, 0, 0, 4) };
            chkSectorChange.CheckedChanged += (_, _) => { Program._config.HapticSectorChange = chkSectorChange.Checked; };

            var chkKeyType = new CheckBox { Text = "圓形鍵盤確定按鍵 (HapticKeyType)", AutoSize = true, Font = new Font("Segoe UI", 8.5F), Checked = Program._config.HapticKeyType, Margin = new Padding(0, 0, 0, 4) };
            chkKeyType.CheckedChanged += (_, _) => { Program._config.HapticKeyType = chkKeyType.Checked; };

            var chkStickSnap = new CheckBox { Text = "左搖桿磁吸方向對齊 (HapticStickSnap)", AutoSize = true, Font = new Font("Segoe UI", 8.5F), Checked = Program._config.HapticStickSnap, Margin = new Padding(0, 0, 0, 4) };
            chkStickSnap.CheckedChanged += (_, _) => { Program._config.HapticStickSnap = chkStickSnap.Checked; };

            var chkGestureStroke = new CheckBox { Text = "手勢新增筆劃 (HapticGestureStroke)", AutoSize = true, Font = new Font("Segoe UI", 8.5F), Checked = Program._config.HapticGestureStroke, Margin = new Padding(0, 0, 0, 4) };
            chkGestureStroke.CheckedChanged += (_, _) => { Program._config.HapticGestureStroke = chkGestureStroke.Checked; };

            var chkGestureCommit = new CheckBox { Text = "手勢完成確認 (HapticGestureCommit)", AutoSize = true, Font = new Font("Segoe UI", 8.5F), Checked = Program._config.HapticGestureCommit, Margin = new Padding(0, 0, 0, 4) };
            chkGestureCommit.CheckedChanged += (_, _) => { Program._config.HapticGestureCommit = chkGestureCommit.Checked; };

            var chkStateToggle = new CheckBox { Text = "手動暫停/啟動切換 (HapticStateToggle)", AutoSize = true, Font = new Font("Segoe UI", 8.5F), Checked = Program._config.HapticStateToggle, Margin = new Padding(0, 0, 0, 4) };
            chkStateToggle.CheckedChanged += (_, _) => { Program._config.HapticStateToggle = chkStateToggle.Checked; };

            hapticsFlow.Controls.Add(chkHaptics);
            hapticsFlow.Controls.Add(lblIntensity);
            hapticsFlow.Controls.Add(tbIntensity);
            hapticsFlow.Controls.Add(chkSectorChange);
            hapticsFlow.Controls.Add(chkKeyType);
            hapticsFlow.Controls.Add(chkStickSnap);
            hapticsFlow.Controls.Add(chkGestureStroke);
            hapticsFlow.Controls.Add(chkGestureCommit);
            hapticsFlow.Controls.Add(chkStateToggle);

            groupHaptics.Controls.Add(hapticsFlow);
            mainFlow.Controls.Add(groupHaptics);

            var liveTimer = new System.Windows.Forms.Timer { Interval = 33 };
            liveTimer.Tick += (s, e) =>
            {
                try
                {
                    if (page.IsDisposed) return;
                    panelLeft.Invalidate();
                    panelRight.Invalidate();
                    panelTriggers.Invalidate();

                    lblPitch.Text = $"Pitch: {Program.LiveGyroPitch,6:F2} °/s";
                    lblRoll.Text = $"Roll:  {Program.LiveGyroRoll,6:F2} °/s";
                    lblYaw.Text = $"Yaw:   {Program.LiveGyroYaw,6:F2} °/s";

                    var bat = Program.GetCurrentBatteryStatus();
                    if (bat.Connected)
                    {
                        lblBattery.Text = $"裝置: {bat.DeviceName}\n電量: {bat.Percentage}% ({bat.LevelText}){(bat.IsCharging ? " [充電中]" : "")}";
                    }
                    else
                    {
                        lblBattery.Text = "裝置: 未連接手把";
                    }
                }
                catch { }
            };

            page.HandleCreated += (s, e) => liveTimer.Start();
            page.HandleDestroyed += (s, e) => { liveTimer.Stop(); liveTimer.Dispose(); };

            page.Controls.Add(mainFlow);
            return page;
        }

        private class DoubleBufferedPanel : Panel
        {
            public DoubleBufferedPanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
            }
        }

        private class ControllerItem
        {
            public string DisplayName { get; set; } = "";
            public string Identifier { get; set; } = "";
            public bool IsConnected { get; set; }

            public override string ToString()
            {
                return IsConnected ? DisplayName : $"{DisplayName} (未連接)";
            }
        }
    }
}
