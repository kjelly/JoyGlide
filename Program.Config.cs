namespace JoyGlide
{
    partial class Program
    {
        internal static void StartStickCalibration()
        {
            if (!DriftCalibration.Start(Environment.TickCount64)) return;
            Log("[Calibration] Starting... keep both sticks at rest for 2 seconds...");
            _lastStickProcessTime = DateTime.MinValue;
            Beeps.Enqueue(1000, 200);
        }

        private static void CompleteStickCalibration()
        {
            SaveLearnedConfiguration();
            Log($"[Calibration] Done! R=({_learned.RStickDriftOffsetX},{_learned.RStickDriftOffsetY}) L=({_learned.LStickDriftOffsetX},{_learned.LStickDriftOffsetY})");
            Beeps.Enqueue(1200, 300);
        }

        private static void SaveLearnedConfiguration() => Configuration.SaveLearned(_learned);

        private static void PublishLearned(LearnedConfig values)
        {
            values.KeepMissingDevices(_learned);
            _learned = values;
            ConfigureCalibrators();
        }

        internal static void ParseDInputConfig(DInputConfig cfg)
        {
            static DInputDevice.AxisSource Parse(string s) => s?.ToLowerInvariant() switch
            {
                "x" => DInputDevice.AxisSource.X,
                "y" => DInputDevice.AxisSource.Y,
                "z" => DInputDevice.AxisSource.Z,
                "rx" => DInputDevice.AxisSource.Rx,
                "ry" => DInputDevice.AxisSource.Ry,
                "rz" => DInputDevice.AxisSource.Rz,
                "slider0" => DInputDevice.AxisSource.Slider0,
                "slider1" => DInputDevice.AxisSource.Slider1,
                _ => DInputDevice.AxisSource.None,
            };

            _dinputDeadzone = cfg.Deadzone;
            _diMapLX = Parse(cfg.AxisLX);
            _diMapLY = Parse(cfg.AxisLY);
            _diMapRX = Parse(cfg.AxisRX);
            _diMapRY = Parse(cfg.AxisRY);
            _diMapLT = Parse(cfg.AxisLT);
            _diMapRT = Parse(cfg.AxisRT);
            _diTrigCombined = cfg.TrigCombined;

            Log($"[DInput] Config loaded: deadzone={_dinputDeadzone}, LX={cfg.AxisLX}, LY={cfg.AxisLY}, RX={cfg.AxisRX}, RY={cfg.AxisRY}, LT={cfg.AxisLT}, RT={cfg.AxisRT}, TrigCombined={_diTrigCombined}");
        }

        private static void ConfigureCalibrator(StickRangeCalibrator cal)
        {
            if (_config == null) return;
            cal.PlateauWindow = _config.StickCalPlateauWindow;
            cal.PlateauTightness = _config.StickCalPlateauTightness;
            cal.ActiveRegionFraction = _config.StickCalActiveRegionFraction;
            cal.MaxBoost = _config.StickCalMaxBoost;
        }

        internal static void ConfigureCalibrators()
        {
            if (_config == null) return;

            // Configure and seed static calibrators.  Reach values come from the learned
            // file (config.learned.json), not the user-edited config.json — they are
            // machine-written and would otherwise pollute the user config.
            ConfigureCalibrator(_xinputRStickCal);
            _xinputRStickCal.Seed(_learned.RStickRangeXInput);

            ConfigureCalibrator(_xinputLStickCal);
            _xinputLStickCal.Seed(_learned.LStickRangeXInput);

            ConfigureCalibrator(_switchRStickCal);
            _switchRStickCal.Seed(_learned.RStickRangeSwitch);

            ConfigureCalibrator(_switchLStickCal);
            _switchLStickCal.Seed(_learned.LStickRangeSwitch);

            // Re-configure any existing active DInput calibrators
            lock (_diDevices)
            {
                foreach (var kvp in _dinputRStickCals)
                {
                    ConfigureCalibrator(kvp.Value);
                    if (_learned.RStickRangeDInput.TryGetValue(kvp.Key.ToString(), out double rSaved))
                        kvp.Value.Seed(rSaved);
                }
                foreach (var kvp in _dinputLStickCals)
                {
                    ConfigureCalibrator(kvp.Value);
                    if (_learned.LStickRangeDInput.TryGetValue(kvp.Key.ToString(), out double lSaved))
                        kvp.Value.Seed(lSaved);
                }
            }
        }

        internal static (string controllerName, string lMax, string rMax) GetActiveCalibrationStatus()
        {
            if (_config == null) return ("無作用中手把", "未偵測到", "未偵測到");

            // Determine active controller and show its calibrator ranges
            if (_switchStateConnected)
            {
                double lMaxVal = _switchLStickCal.LearnedMax;
                double rMaxVal = _switchRStickCal.LearnedMax;
                string lStr = lMaxVal > 0 ? $"{lMaxVal:F0} (已校正，放大 {32767.0 / Math.Clamp(lMaxVal, 32767.0 / _config.StickCalMaxBoost, 32767.0):F2}x)" : "未校正 (使用預設)";
                string rStr = rMaxVal > 0 ? $"{rMaxVal:F0} (已校正，放大 {32767.0 / Math.Clamp(rMaxVal, 32767.0 / _config.StickCalMaxBoost, 32767.0):F2}x)" : "未校正 (使用預設)";
                return ("Switch Pro Controller (原生 HID)", lStr, rStr);
            }

            for (uint i = 0; i < 4; i++)
            {
                if (XInputNative.XInputGetState(i, out _) == 0)
                {
                    double lMaxVal = _xinputLStickCal.LearnedMax;
                    double rMaxVal = _xinputRStickCal.LearnedMax;
                    string lStr = lMaxVal > 0 ? $"{lMaxVal:F0} (已校正，放大 {32767.0 / Math.Clamp(lMaxVal, 32767.0 / _config.StickCalMaxBoost, 32767.0):F2}x)" : "未校正 (使用預設)";
                    string rStr = rMaxVal > 0 ? $"{rMaxVal:F0} (已校正，放大 {32767.0 / Math.Clamp(rMaxVal, 32767.0 / _config.StickCalMaxBoost, 32767.0):F2}x)" : "未校正 (使用預設)";
                    return ($"XInput 控制器 #{i + 1}", lStr, rStr);
                }
            }

            lock (_diDevices)
            {
                if (_diDevices.Count > 0)
                {
                    var dev = _diDevices[0]; // show the first one
                    _dinputLStickCals.TryGetValue(dev.Guid, out var lCal);
                    _dinputRStickCals.TryGetValue(dev.Guid, out var rCal);
                    double lMaxVal = lCal?.LearnedMax ?? 0.0;
                    double rMaxVal = rCal?.LearnedMax ?? 0.0;
                    string lStr = lMaxVal > 0 ? $"{lMaxVal:F0} (已校正，放大 {32767.0 / Math.Clamp(lMaxVal, 32767.0 / _config.StickCalMaxBoost, 32767.0):F2}x)" : "未校正 (使用預設)";
                    string rStr = rMaxVal > 0 ? $"{rMaxVal:F0} (已校正，放大 {32767.0 / Math.Clamp(rMaxVal, 32767.0 / _config.StickCalMaxBoost, 32767.0):F2}x)" : "未校正 (使用預設)";
                    return ($"DirectInput: {dev.ProductName}", lStr, rStr);
                }
            }

            return ("無作用中手把", "未偵測到", "未偵測到");
        }

        internal static void ResetStickRangeCalibration()
        {
            _xinputRStickCal.Reset();
            _switchRStickCal.Reset();
            _xinputLStickCal.Reset();
            _switchLStickCal.Reset();
            lock (_diDevices)
            {
                foreach (var c in _dinputRStickCals.Values) c.Reset();
                foreach (var c in _dinputLStickCals.Values) c.Reset();
            }

            if (_config != null)
            {
                _learned.RStickRangeXInput = 0.0;
                _learned.RStickRangeSwitch = 0.0;
                _learned.RStickRangeDInput.Clear();
                _learned.LStickRangeXInput = 0.0;
                _learned.LStickRangeSwitch = 0.0;
                _learned.LStickRangeDInput.Clear();
                SaveLearnedConfiguration();
            }
            Log("[Calibration] Stick range calibration reset.");
        }

        internal static void StartStickDriftCalibrationExternally()
        {
            // Visual prompt from UI thread handled in SettingsForm, here we just start drift cal.
            StartStickCalibration();
        }


        internal static bool IsControllerEnabled(string identifier)
        {
            if (_config.ActiveControllers == null || _config.ActiveControllers.Count == 0 || _config.ActiveControllers.Contains("All"))
            {
                return true;
            }
            if (identifier.StartsWith("DInput: "))
            {
                string guid = identifier.Substring(8);
                return _config.ActiveControllers.Any(x => x.StartsWith("DInput: " + guid, StringComparison.OrdinalIgnoreCase));
            }
            return _config.ActiveControllers.Contains(identifier);
        }

    }
}
