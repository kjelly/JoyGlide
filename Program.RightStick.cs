using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Windows.Forms;
using HidSharp;
using HidSharp.Reports;

namespace JoyGlide
{
    partial class Program
    {
        // Both triggers share the same analog/digital abstraction (TriggerState):
        // analog → pressure, digital (Switch ZL/ZR) → hold-time ramp.
        private static double GetLtFactor()
            => _ltTrigger.Factor(_currentLtVal, _config.TriggerLightThreshold, _config.LtDigitalRampMs, Environment.TickCount64);

        private static double GetRtFactor()
            => _rtTrigger.Factor(_currentRtVal, _config.TriggerLightThreshold, _config.LtDigitalRampMs, Environment.TickCount64);

        // Scale (≤1) to apply to a base repeat interval so LT speeds up key repeat.
        // Rate-based with a hard floor — see LtTuning.RepeatIntervalScale.
        private static double GetLtFrequencyScale(double baseIntervalMs)
        {
            if (!_config.EnableLtFrequencyScaling) return 1.0;
            return LtTuning.RepeatIntervalScale(baseIntervalMs, GetLtFactor(), _config.LtMaxRepeatRateHz, LtAbsFloorMs);
        }

        private static double GetEffectiveYAxisRatio()
        {
            if (_config.AutoDetectMouseYAxisRatio)
            {
                try
                {
                    var primaryScreen = Screen.PrimaryScreen;
                    if (primaryScreen != null)
                    {
                        int w = primaryScreen.Bounds.Width;
                        int h = primaryScreen.Bounds.Height;
                        if (w > 0 && h > 0)
                        {
                            return (double)h / w;
                        }
                    }
                }
                catch { }
            }
            return _config.MouseYAxisRatio;
        }

        private static void ProcessRightStickInput(short sThumbRX, short sThumbRY, short sThumbLX, short sThumbLY)
        {
            // When the quick-action overlay is open, suppress mouse output so the right
            // stick can be repurposed for overlay navigation without also dragging the cursor.
            if (_quickActionOverlayVisible) return;
            double rawX = Math.Clamp(sThumbRX - _learned.RStickDriftOffsetX, -32767, 32767);
            double rawY = Math.Clamp(sThumbRY - _learned.RStickDriftOffsetY, -32767, 32767);
            double rawMag = Math.Sqrt(rawX * rawX + rawY * rawY);

            // Track dt for polling rate independence
            double dt = 0.01;
            if (_lastStickProcessTime != DateTime.MinValue)
            {
                dt = (DateTime.UtcNow - _lastStickProcessTime).TotalSeconds;
            }
            _lastStickProcessTime = DateTime.UtcNow;
            if (dt <= 0.0 || dt > 0.1) dt = 0.01;
            double tickFactor = dt * 100.0;

            // The incoming value is already normalized to the canonical full-scale
            // by the per-source StickRangeCalibrator (applied before MergeState), so
            // every controller reaches RStickFullScale at full physical deflection.
            // Normalize against that fixed reference — identical treatment to the
            // left stick — instead of the old per-session, only-grows, cross-device
            // global learner.
            const double RStickFullScale = 32767.0;

            // Direction vector normalization
            double dirX = 0.0;
            double dirY = 0.0;
            if (rawMag > 0.0)
            {
                dirX = rawX / rawMag;
                dirY = rawY / rawMag;
            }

            double dx = _config.RStickDeadzoneX > 0 ? _config.RStickDeadzoneX : _config.Deadzone;
            double dy = _config.RStickDeadzoneY > 0 ? _config.RStickDeadzoneY : _config.Deadzone;

            bool isInsideDeadzone = false;
            double adjustedMag = 0.0;
            double magnitude = rawMag / RStickFullScale;

            if (_config.EnableEllipticalDeadzone)
            {
                if (rawMag > 0.0)
                {
                    double cosT = rawX / rawMag;
                    double sinT = rawY / rawMag;
                    double termX = cosT / dx;
                    double termY = sinT / dy;
                    double rTheta = 1.0 / Math.Sqrt(termX * termX + termY * termY);

                    if (rawMag < rTheta)
                    {
                        isInsideDeadzone = true;
                    }
                    else
                    {
                        adjustedMag = (rawMag - rTheta) / (RStickFullScale - rTheta);
                        if (adjustedMag > 1.0) adjustedMag = 1.0;
                        if (adjustedMag < 0.0) adjustedMag = 0.0;
                    }
                }
                else
                {
                    isInsideDeadzone = true;
                }
            }
            else
            {
                double circularDeadzone = _config.Deadzone;
                if (rawMag < circularDeadzone)
                {
                    isInsideDeadzone = true;
                }
                else
                {
                    adjustedMag = (rawMag - circularDeadzone) / (RStickFullScale - circularDeadzone);
                    if (adjustedMag > 1.0) adjustedMag = 1.0;
                    if (adjustedMag < 0.0) adjustedMag = 0.0;
                }
            }

            if (isInsideDeadzone)
            {
                // Handle inertia decay if active
                if (_config.EnableMouseInertia)
                {
                    double lastSpeed = Math.Sqrt(_smoothedMoveX * _smoothedMoveX + _smoothedMoveY * _smoothedMoveY);
                    if (!_isInertiaActive && lastSpeed >= _config.MouseInertiaThreshold)
                    {
                        _isInertiaActive = true;
                        _inertiaVelocityX = _smoothedMoveX;
                        _inertiaVelocityY = _smoothedMoveY;
                        _inertiaLastTime = DateTime.UtcNow;
                    }

                    if (_isInertiaActive)
                    {
                        double dtInertia = (DateTime.UtcNow - _inertiaLastTime).TotalSeconds;
                        _inertiaLastTime = DateTime.UtcNow;

                        double inertiaSpeed = Math.Sqrt(_inertiaVelocityX * _inertiaVelocityX + _inertiaVelocityY * _inertiaVelocityY);
                        double decay = _config.MouseInertiaDeceleration * dtInertia;

                        if (inertiaSpeed <= decay || inertiaSpeed <= 0.0)
                        {
                            _isInertiaActive = false;
                            _smoothedMoveX = 0.0;
                            _smoothedMoveY = 0.0;
                            _remainderX = 0.0;
                            _remainderY = 0.0;
                            _rStickPushStartTime = DateTime.MinValue;
                            return;
                        }
                        else
                        {
                            double scale = (inertiaSpeed - decay) / inertiaSpeed;
                            _inertiaVelocityX *= scale;
                            _inertiaVelocityY *= scale;

                            _smoothedMoveX = _inertiaVelocityX;
                            _smoothedMoveY = _inertiaVelocityY;

                            // Apply inertia movement via sub-pixel accumulator
                            _remainderX += _smoothedMoveX;
                            _remainderY += _smoothedMoveY;

                            int inertiaMoveX = (int)Math.Round(_remainderX);
                            int inertiaMoveY = (int)Math.Round(_remainderY);

                            _remainderX -= inertiaMoveX;
                            _remainderY -= inertiaMoveY;

                            if (inertiaMoveX != 0 || inertiaMoveY != 0)
                            {
                                InputSimulator.MoveMouse(inertiaMoveX, inertiaMoveY);
                            }
                            return;
                        }
                    }
                }

                // Normal deadzone stop with rapid decay damping to avoid abrupt cut-off
                _isInertiaActive = false;
                _rStickPushStartTime = DateTime.MinValue;

                if (Math.Abs(_smoothedMoveX) > 0.01 || Math.Abs(_smoothedMoveY) > 0.01)
                {
                    // Decay velocity based on dt (nominal decay factor 0.5 per 10ms)
                    double decayFactor = Math.Pow(0.5, dt / 0.01);
                    _smoothedMoveX *= decayFactor;
                    _smoothedMoveY *= decayFactor;

                    if (Math.Abs(_smoothedMoveX) < 0.15 && Math.Abs(_smoothedMoveY) < 0.15)
                    {
                        _smoothedMoveX = 0.0;
                        _smoothedMoveY = 0.0;
                        _remainderX = 0.0;
                        _remainderY = 0.0;
                    }
                    else
                    {
                        _remainderX += _smoothedMoveX;
                        _remainderY += _smoothedMoveY;

                        int dzMoveX = (int)Math.Round(_remainderX);
                        int dzMoveY = (int)Math.Round(_remainderY);

                        _remainderX -= dzMoveX;
                        _remainderY -= dzMoveY;

                        if (dzMoveX != 0 || dzMoveY != 0)
                        {
                            InputSimulator.MoveMouse(dzMoveX, dzMoveY);
                        }
                    }
                }
                else
                {
                    _smoothedMoveX = 0.0;
                    _smoothedMoveY = 0.0;
                    _remainderX = 0.0;
                    _remainderY = 0.0;
                }
                return;
            }

            // Outside deadzone - cancel inertia immediately
            _isInertiaActive = false;

            if (magnitude > 1.0) magnitude = 1.0;

            if (_rStickPushStartTime == DateTime.MinValue)
            {
                _rStickPushStartTime = DateTime.UtcNow;
            }

            double timeMultiplier = 1.0;
            if (_config.MouseAccelerationTime > 0 && _config.MouseMaxAccelerationMultiplier > 1.0)
            {
                if (_config.EnableAmplitudeDependentAcceleration)
                {
                    double accelThreshold = _config.MouseAccelerationMagnitudeThreshold;
                    if (adjustedMag > accelThreshold)
                    {
                        double magWeight = (adjustedMag - accelThreshold) / (1.0 - accelThreshold);
                        double elapsedSeconds = (DateTime.UtcNow - _rStickPushStartTime).TotalSeconds;
                        double ratio = Math.Min(elapsedSeconds / _config.MouseAccelerationTime, 1.0);
                        double maxPossibleBoost = (_config.MouseMaxAccelerationMultiplier - 1.0) * magWeight;
                        timeMultiplier = 1.0 + ratio * maxPossibleBoost;
                    }
                    else
                    {
                        _rStickPushStartTime = DateTime.UtcNow;
                    }
                }
                else
                {
                    double elapsedSeconds = (DateTime.UtcNow - _rStickPushStartTime).TotalSeconds;
                    double ratio = Math.Min(elapsedSeconds / _config.MouseAccelerationTime, 1.0);
                    timeMultiplier = 1.0 + ratio * (_config.MouseMaxAccelerationMultiplier - 1.0);
                }
            }

            double mouseSpeed = Math.Max(0.0, _config.MouseSpeed);
            double curveMult = MouseCurve.Multiplier(
                _config.MouseCurveMode, adjustedMag, _config.MouseSpeedExponent,
                _config.PiecewiseMouseThreshold, _config.PiecewiseMouseLowSpeedMax);
            double speed = curveMult * mouseSpeed * timeMultiplier;

            // Apply dual-stick directional speed scaling or precision modifier
            if (_config.EnableDualStickDirectionalSpeed)
            {
                double lx = Math.Clamp(sThumbLX - _learned.LStickDriftOffsetX, -32767, 32767) / 32767.0;
                double ly = Math.Clamp(sThumbLY - _learned.LStickDriftOffsetY, -32767, 32767) / 32767.0;
                double lMag = Math.Sqrt(lx * lx + ly * ly);
                if (lMag > 1.0) lMag = 1.0;

                double lAdjustedMag = 0.0;
                if (lMag * 32767.0 > _config.Deadzone)
                {
                    lAdjustedMag = (lMag * 32767.0 - _config.Deadzone) / (32767.0 - _config.Deadzone);
                    if (lAdjustedMag < 0.0) lAdjustedMag = 0.0;
                    if (lAdjustedMag > 1.0) lAdjustedMag = 1.0;
                }

                if (lAdjustedMag > 0.0 && magnitude > 0.0)
                {
                    double rxUnit = dirX;
                    double ryUnit = dirY;

                    double lxUnit = lx / lMag;
                    double lyUnit = ly / lMag;

                    // Dot product of physical stick direction vectors (Y is positive up)
                    double dot = rxUnit * lxUnit + ryUnit * lyUnit;
                    double factor = dot * lAdjustedMag;
                    double multiplier = 1.0;

                    if (factor >= 0.0)
                    {
                        multiplier = 1.0 + factor * _config.DualStickSameDirectionBoostLimit;
                    }
                    else
                    {
                        multiplier = 1.0 + factor * _config.DualStickOppositeDirectionReductionLimit;
                    }

                    speed *= multiplier;
                }
            }
            else if (_config.EnableDualStickPrecision)
            {
                double lx = Math.Clamp(sThumbLX - _learned.LStickDriftOffsetX, -32767, 32767) / 32767.0;
                double ly = Math.Clamp(sThumbLY - _learned.LStickDriftOffsetY, -32767, 32767) / 32767.0;
                double lMag = Math.Sqrt(lx * lx + ly * ly);
                if (lMag > 1.0) lMag = 1.0;

                double lAdjustedMag = 0.0;
                if (lMag * 32767.0 > _config.Deadzone)
                {
                    lAdjustedMag = (lMag * 32767.0 - _config.Deadzone) / (32767.0 - _config.Deadzone);
                    if (lAdjustedMag < 0.0) lAdjustedMag = 0.0;
                    if (lAdjustedMag > 1.0) lAdjustedMag = 1.0;
                }

                double scaleFactor = 1.0 - lAdjustedMag * _config.DualStickPrecisionReductionLimit;
                speed *= scaleFactor;
            }

            // Apply LT speed transition (deceleration to acceleration)
            if (_config.EnableLtMouseSpeedTransition)
            {
                double ltFactor = GetLtFactor();
                double ltSpeedMultiplier = _config.LtMouseDecelFactor + ltFactor * (_config.LtMouseAccelFactor - _config.LtMouseDecelFactor);
                speed *= Math.Max(0.0, ltSpeedMultiplier); // never invert the cursor on misconfig
            }

            // Apply RT speed transition (precision menu navigation when right click dragging)
            if (_config.EnableRtMouseSpeedTransition && _currentRtVal >= _config.TriggerLightThreshold)
            {
                double rtFactor = GetRtFactor();
                double rtSpeedMultiplier = _config.RtMouseDecelFactor + rtFactor * (_config.RtMouseAccelFactor - _config.RtMouseDecelFactor);
                speed *= Math.Max(0.0, rtSpeedMultiplier); // never invert the cursor on misconfig
            }

            // Edge boost acceleration (if pushed past threshold, e.g. 95% deflection).
            // Uses adjustedMag (deadzone-removed, same domain as the curve) so the
            // threshold means the same thing the curve does — not the raw magnitude.
            if (adjustedMag >= _config.MouseEdgeBoostThreshold)
            {
                speed *= _config.MouseEdgeBoostMultiplier;
            }

            // Per-app mouse speed override. Applied as a MULTIPLIER (rescaling the
            // base speed to the app's desired value) so the curve shape, dual-stick,
            // LT/RT and edge-boost work is preserved instead of being discarded.
            string activeProc = GetActiveProcessName().ToLower();
            if (!string.IsNullOrEmpty(activeProc) && _config.AppSpecificMouseSpeed.TryGetValue(activeProc, out double appSpd))
                speed *= mouseSpeed > 0.0 ? appSpd / mouseSpeed : 1.0;

            // OSK cursor precision: when the on-screen keyboard is visible and
            // the cursor is currently sitting inside it, slow the right-stick
            // mouse down so the user can aim at the small key targets. This
            // composes multiplicatively AFTER every other modifier (LT/RT
            // transition, per-app override, edge boost) so it's purely an
            // OSK-region precision nudge.
            speed *= GetOskSpeedMultiplier();

            // Apply polling-rate/dt scale factor to speed
            speed *= tickFactor;

            // Target coordinates, apply YAxisRatio for widescreen aspect ratio correction (e.g. 1920x1080)
            double targetMoveX = dirX * speed;
            double targetMoveY = -dirY * speed * GetEffectiveYAxisRatio();

            // Apply Exponential Moving Average (EMA) smoothing to eliminate hand jitter/noise
            double smoothingFactor = _config.MouseSmoothingFactor;
            if (_config.EnableDynamicMouseSmoothing)
            {
                double minSmooth = _config.MinMouseSmoothingFactor;
                double maxSmooth = Math.Max(minSmooth, _config.MaxMouseSmoothingFactor); // guard min<=max
                smoothingFactor = minSmooth + (maxSmooth - minSmooth) * adjustedMag;
            }

            if (_config.EnableLtSmoothingControl)
            {
                double ltFactor = GetLtFactor();
                smoothingFactor = smoothingFactor * (1.0 - ltFactor) + _config.LtExtremeSmoothingTarget * ltFactor;
            }

            if (smoothingFactor <= 0.0 || smoothingFactor > 1.0) smoothingFactor = 1.0;

            // Convert nominal smoothingFactor (defined for 100Hz/10ms intervals) to time-delta independent alpha
            double timeIndependentAlpha;
            if (smoothingFactor >= 1.0)
            {
                timeIndependentAlpha = 1.0;
            }
            else
            {
                double tau = -0.01 / Math.Log(1.0 - smoothingFactor);
                timeIndependentAlpha = 1.0 - Math.Exp(-dt / tau);
                if (double.IsNaN(timeIndependentAlpha) || timeIndependentAlpha <= 0.0 || timeIndependentAlpha > 1.0)
                {
                    timeIndependentAlpha = smoothingFactor;
                }
            }

            _smoothedMoveX = _smoothedMoveX * (1.0 - timeIndependentAlpha) + targetMoveX * timeIndependentAlpha;
            _smoothedMoveY = _smoothedMoveY * (1.0 - timeIndependentAlpha) + targetMoveY * timeIndependentAlpha;

            // Apply sub-pixel accumulator
            _remainderX += _smoothedMoveX;
            _remainderY += _smoothedMoveY;

            int moveX = (int)Math.Round(_remainderX);
            int moveY = (int)Math.Round(_remainderY);

            _remainderX -= moveX;
            _remainderY -= moveY;

            if (moveX != 0 || moveY != 0)
            {
                InputSimulator.MoveMouse(moveX, moveY);
            }
        }

        private static long _lastGyroTickMs = 0;

        /// <summary>
        /// ROG Ally built-in IMU gyro fine-aim. When enabled and LT is fully
        /// pressed (past the hard threshold), the device's angular velocity is
        /// mapped to a small relative mouse movement so the user can tilt/turn
        /// the handheld to make precise cursor adjustments. Velocity-based, so it
        /// never drifts; releasing LT (or holding still) stops the movement.
        /// </summary>
        private static void ProcessAllyGyroMouse()
        {
            if (!_config.EnableAllyGyro || !AllyGyro.Instance.Available)
            {
                LiveGyroPitch = LiveGyroRoll = LiveGyroYaw = 0;
                _lastGyroTickMs = 0;
                _allyGyroPipeline.Reset();
                return;
            }

            // Activation gate: LT pressed to the bottom (unless disabled in config).
            if (_config.AllyGyroRequireLtBottom && _currentLtVal < _config.TriggerHardThreshold)
            {
                LiveGyroPitch = LiveGyroRoll = LiveGyroYaw = 0;
                _lastGyroTickMs = 0;        // reset dt so re-activation doesn't jump
                _allyGyroPipeline.Reset();
                return;
            }

            if (!AllyGyro.Instance.TryGetVelocity(out double pitchX, out double rollY, out double yawZ))
            {
                LiveGyroPitch = LiveGyroRoll = LiveGyroYaw = 0;
                return;
            }

            LiveGyroPitch = pitchX;
            LiveGyroRoll = rollY;
            LiveGyroYaw = yawZ;

            // Real elapsed time since the previous gyro frame (seconds).
            long now = Environment.TickCount64;
            double dt = _lastGyroTickMs == 0 ? 0.0 : (now - _lastGyroTickMs) / 1000.0;
            _lastGyroTickMs = now;
            if (dt <= 0.0 || dt > 0.2) return;   // first frame or a long stall — skip

            // Horizontal source: Player space mixes yaw + roll so turning works at
            // any device tilt; otherwise pure Yaw (or Roll). Vertical = pitch.
            // (Soft tightening in the pipeline handles the low-speed deadzone, so
            // no hard deg/s cut-off here.)
            double horiz;
            if (_config.GyroSpace.Equals("player", StringComparison.OrdinalIgnoreCase))
                horiz = yawZ + rollY;
            else
                horiz = _config.AllyGyroHorizontalAxis.Equals("Roll", StringComparison.OrdinalIgnoreCase) ? rollY : yawZ;
            double vert = pitchX;

            // deg/s * s = degrees rotated this frame; * (px per degree) = pixels.
            // Default signs: turn device right -> cursor right; tilt top edge down -> cursor down.
            double signX = _config.AllyGyroInvertX ? 1.0 : -1.0;
            double signY = _config.AllyGyroInvertY ? -1.0 : 1.0;
            var (moveX, moveY) = GyroPipeline.BaseVelocity(
                horiz, vert, dt, signX, signY,
                _config.GyroSensitivityX, _config.GyroSensitivityY, GetEffectiveYAxisRatio());

            // Angular speed (deg/s) for the pipeline's deg/s thresholds.
            double speedDps = Math.Sqrt(horiz * horiz + vert * vert);

            var (intX, intY) = _allyGyroPipeline.Process(moveX, moveY, speedDps, _config, GetGyroAppSensitivity());
            // OSK cursor precision: same slowdown as the right-stick path, so
            // gyro fine-aim also becomes precise when the cursor is over the OSK.
            double oskMult = GetOskSpeedMultiplier();
            if (oskMult != 1.0)
            {
                intX = (int)Math.Round(intX * oskMult);
                intY = (int)Math.Round(intY * oskMult);
            }
            if (intX != 0 || intY != 0)
                InputSimulator.MoveMouse(intX, intY);
        }
    }
}
