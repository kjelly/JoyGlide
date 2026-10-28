using System;
using Windows.Devices.Sensors;

namespace JoyGlide
{
    /// <summary>
    /// Reads the ROG Ally's built-in IMU gyroscope through the standard Windows
    /// runtime <see cref="Gyrometer"/> API (the Ally X 2025 exposes its Bosch IMU
    /// as device "ALLY").  Reports angular velocity in degrees/second on three
    /// axes:
    ///   • X = pitch  (tilting the device's top edge up / down)
    ///   • Y = roll   (rolling the device left / right)
    ///   • Z = yaw    (turning the device left / right, like a steering wheel)
    ///
    /// We map angular VELOCITY directly to a mouse delta each frame, so there is
    /// no angle integration and therefore no drift accumulation — exactly what is
    /// wanted for momentary fine-aim adjustments.
    /// </summary>
    public sealed class AllyGyro
    {
        public static readonly AllyGyro Instance = new();

        private Gyrometer? _gyro;
        private volatile bool _available;

        // Latest reading (deg/s). Written by the sensor callback, read by the poll loop.
        private double _x, _y, _z;
        private readonly object _lock = new();
        private long _nextStartAttempt;
        private uint _reportInterval;

        /// <summary>True once a gyrometer was found and reporting was started.</summary>
        public bool Available => _available;

        /// <summary>Human-readable status for logging / the tray tooltip.</summary>
        public string Status { get; private set; } = "未啟動";

        public void Start()
        {
            if (_available) return;
            try
            {
                _gyro = Gyrometer.GetDefault();
                if (_gyro == null)
                {
                    _available = false;
                    Status = "找不到陀螺儀 (此裝置未提供 Gyrometer)";
                    return;
                }

                // Drive it as fast as the device allows (Ally minimum ~10 ms),
                // matching the ~10 ms gamepad poll cadence.
                uint min = _gyro.MinimumReportInterval;
                _reportInterval = ControllerPollingPolicy.GyroReportInterval(min, false);
                _gyro.ReportInterval = _reportInterval;
                _gyro.ReadingChanged += OnReadingChanged;
                _available = true;
                Status = $"已啟用 (report interval {_gyro.ReportInterval} ms)";
            }
            catch (Exception ex)
            {
                _available = false;
                Status = "初始化失敗: " + ex.Message;
            }
        }

        internal void UpdateActivity(bool enabled, bool active)
        {
            if (!enabled)
            {
                if (_available) Stop();
                return;
            }
            long now = Environment.TickCount64;
            if (!_available)
            {
                if (now < _nextStartAttempt) return;
                _nextStartAttempt = now + 10000;
                Start();
                Program.Log("[AllyGyro] " + Status);
            }
            if (_gyro == null || !_available) return;
            uint interval = ControllerPollingPolicy.GyroReportInterval(_gyro.MinimumReportInterval, active);
            if (_reportInterval == interval) return;
            try { _gyro.ReportInterval = interval; _reportInterval = interval; }
            catch (Exception ex) { Status = "更新取樣頻率失敗: " + ex.Message; Stop(); }
        }

        public void Stop()
        {
            try
            {
                if (_gyro != null)
                {
                    _gyro.ReadingChanged -= OnReadingChanged;
                    _gyro.ReportInterval = 0; // release the sensor
                }
            }
            catch { }
            _available = false;
        }

        private void OnReadingChanged(Gyrometer sender, GyrometerReadingChangedEventArgs args)
        {
            var r = args.Reading;
            lock (_lock)
            {
                _x = r.AngularVelocityX;
                _y = r.AngularVelocityY;
                _z = r.AngularVelocityZ;
            }
        }

        /// <summary>
        /// Latest angular velocity in deg/s. Returns false if the gyro is
        /// unavailable. Values are NOT deadzoned here — the caller decides.
        /// </summary>
        public bool TryGetVelocity(out double pitchX, out double rollY, out double yawZ)
        {
            if (!_available)
            {
                pitchX = rollY = yawZ = 0;
                return false;
            }
            lock (_lock)
            {
                pitchX = _x;
                rollY = _y;
                yawZ = _z;
            }
            return true;
        }
    }
}
