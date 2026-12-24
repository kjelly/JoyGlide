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
        // Snapping state (Left Stick)
        private static Direction _currentDir = Direction.None;
        private static AxisPreference _lockedAxis = AxisPreference.None;
        private static DateTime _lastEventTime = DateTime.MinValue;
        private static bool _isRepeating = false;

        private static bool IsPerpendicular(Direction d1, Direction d2)
        {
            if (d1 == Direction.None || d2 == Direction.None) return false;
            bool isD1Horizontal = d1 == Direction.Left || d1 == Direction.Right;
            bool isD2Horizontal = d2 == Direction.Left || d2 == Direction.Right;
            return isD1Horizontal != isD2Horizontal;
        }

        private static void ProcessLeftStickInput(short sThumbLX, short sThumbLY)
        {
            // When the quick-action overlay is open, the left stick is owned by the overlay
            // navigator. Skipping here prevents the normal key-snap pipeline from also
            // sending arrow keys to the foreground window.
            if (_quickActionOverlayVisible) return;
            double x = Math.Clamp(sThumbLX - _learned.LStickDriftOffsetX, -32767, 32767) / 32767.0;
            double y = Math.Clamp(sThumbLY - _learned.LStickDriftOffsetY, -32767, 32767) / 32767.0;
            double magnitude = Math.Sqrt(x * x + y * y);
            if (magnitude > 1.0) magnitude = 1.0;
            double magnitudeVal = magnitude * 32767.0;

            if (magnitudeVal < _config.Deadzone)
            {
                TransitionTo(Direction.None);
                _lockedAxis = AxisPreference.None;
                return;
            }

            // (Removed stick-based _lbComboTriggered to prevent stick drift from
            //  blocking LB quick-tap → ShowQuickActions)

            // 5. Deadzone
            // Scaled Deadzone mapping (0.0 to 1.0)
            double scaledMagnitude = (magnitudeVal - _config.Deadzone) / (32767.0 - _config.Deadzone);
            if (scaledMagnitude < 0.0) scaledMagnitude = 0.0;
            if (scaledMagnitude > 1.0) scaledMagnitude = 1.0;

            // Calculate angle in degrees [0, 360)
            double angle = Math.Atan2(y, x) * 180.0 / Math.PI;
            if (angle < 0) angle += 360.0;

            // Apply Axis Snapping
            angle = ApplyAxisSnapping(angle);

            Direction targetDir = EvaluateDirection(angle);

            bool terminalActive = IsTerminalActive();
            bool axisLockEnabled = _config.EnableLStickAxisLock || (terminalActive && _config.EnableTerminalAxisLock);

            // Filter targetDir based on locked axis if enabled
            if (axisLockEnabled && _lockedAxis != AxisPreference.None)
            {
                if (targetDir != Direction.None)
                {
                    AxisPreference targetAxis = (targetDir == Direction.Left || targetDir == Direction.Right)
                        ? AxisPreference.Horizontal
                        : AxisPreference.Vertical;

                    if (targetAxis != _lockedAxis)
                    {
                        targetDir = Direction.None;
                    }
                }
            }

            double startAngleThreshold = terminalActive ? _config.TerminalStartAngleThresholdDegrees : _config.StartAngleThresholdDegrees;
            double keepAngleThreshold = terminalActive ? _config.TerminalKeepAngleThresholdDegrees : _config.KeepAngleThresholdDegrees;

            // Snapping State Machine with Hysteresis
            if (_currentDir == Direction.None)
            {
                if (targetDir != Direction.None)
                {
                    double diff = GetAngleDifference(angle, GetTargetAngle(targetDir));
                    if (diff <= startAngleThreshold)
                    {
                        TransitionTo(targetDir);
                    }
                }
            }
            else
            {
                double diff = GetAngleDifference(angle, GetTargetAngle(_currentDir));
                if (diff > keepAngleThreshold)
                {
                    Direction oldDir = _currentDir;
                    TransitionTo(Direction.None);

                    // Immediately re-evaluate in the same tick if allowed
                    bool allowImmediate = true;
                    if (terminalActive && IsPerpendicular(oldDir, targetDir))
                    {
                        allowImmediate = false;
                    }

                    if (allowImmediate && targetDir != Direction.None)
                    {
                        double newDiff = GetAngleDifference(angle, GetTargetAngle(targetDir));
                        if (newDiff <= startAngleThreshold)
                        {
                            TransitionTo(targetDir);
                        }
                    }
                }
            }

            // Handle Key Auto-Repeat
            if (_currentDir != Direction.None)
            {
                var mapping = _config.ActiveKeys[_currentDir];
                double elapsed = (DateTime.UtcNow - _lastEventTime).TotalMilliseconds;

                double minDelay = terminalActive ? _config.TerminalRepeatDelayMinMs : _config.RepeatDelayMs;
                double maxDelay = terminalActive ? _config.TerminalRepeatDelayMaxMs : _config.LStickRepeatDelayMaxMs;
                double currentDelay = minDelay;
                if (_config.EnableLStickDynamicRepeat && maxDelay > minDelay)
                {
                    currentDelay = maxDelay - (maxDelay - minDelay) * scaledMagnitude;
                }

                double minInterval = terminalActive ? _config.TerminalRepeatIntervalMinMs : _config.RepeatIntervalMs;
                double maxInterval = terminalActive ? _config.TerminalRepeatIntervalMaxMs : _config.LStickRepeatIntervalMaxMs;
                double currentInterval = minInterval;
                if (_config.EnableLStickDynamicRepeat && maxInterval > minInterval)
                {
                    currentInterval = maxInterval - (maxInterval - minInterval) * scaledMagnitude;
                }

                // The switcher animates each move; faster repeats overshoot the target.
                if ((_config.TaskSwitcherRepeatDelayMs > 0 || _config.TaskSwitcherRepeatIntervalMs > 0)
                    && IsTaskSwitcherActive())
                {
                    currentDelay = StretchForTaskSwitcher(currentDelay, minDelay, _config.TaskSwitcherRepeatDelayMs);
                    currentInterval = StretchForTaskSwitcher(currentInterval, minInterval, _config.TaskSwitcherRepeatIntervalMs);
                }

                double freqScale = GetLtFrequencyScale(currentInterval);
                currentDelay *= freqScale;
                currentInterval *= freqScale;

                if (!_isRepeating)
                {
                    if (elapsed >= currentDelay)
                    {
                        InputSimulator.SendKeyDown(mapping.VirtualKey, mapping.IsExtended);
                        _lastEventTime = DateTime.UtcNow;
                        _isRepeating = true;
                    }
                }
                else
                {
                    if (elapsed >= currentInterval)
                    {
                        InputSimulator.SendKeyDown(mapping.VirtualKey, mapping.IsExtended);
                        _lastEventTime = DateTime.UtcNow;
                    }
                }
            }
        }

        /// <summary>
        /// Stretch a repeat time for the task switcher: a full push lands on
        /// <paramref name="switcherFullPushMs"/> and lighter pushes keep their
        /// proportion to it, so stick depth still sets the pace. Never speeds up.
        /// </summary>
        internal static double StretchForTaskSwitcher(double currentMs, double fullPushMs, double switcherFullPushMs)
        {
            if (switcherFullPushMs <= fullPushMs) return currentMs;
            if (fullPushMs <= 0) return Math.Max(currentMs, switcherFullPushMs);
            return currentMs * (switcherFullPushMs / fullPushMs);
        }

        private static Direction EvaluateDirection(double angle)
        {
            double verticalHalf = _config.VerticalSectorAngleDegrees / 2.0;
            double horizontalHalf = 90.0 - verticalHalf;

            if (GetAngleDifference(angle, 0.0) < horizontalHalf || GetAngleDifference(angle, 360.0) < horizontalHalf) return Direction.Right;
            if (GetAngleDifference(angle, 90.0) < verticalHalf) return Direction.Up;
            if (GetAngleDifference(angle, 180.0) < horizontalHalf) return Direction.Left;
            if (GetAngleDifference(angle, 270.0) < verticalHalf) return Direction.Down;
            return Direction.None;
        }

        private static double GetTargetAngle(Direction dir)
        {
            return dir switch
            {
                Direction.Right => 0.0,
                Direction.Up => 90.0,
                Direction.Left => 180.0,
                Direction.Down => 270.0,
                _ => 0.0
            };
        }

        private static double GetAngleDifference(double a, double b)
        {
            double diff = Math.Abs(a - b);
            if (diff > 180.0)
            {
                diff = 360.0 - diff;
            }
            return diff;
        }

        internal static void TransitionTo(Direction newDir)
        {
            if (_currentDir == newDir) return;

            // Release previous key
            if (_currentDir != Direction.None)
            {
                if (_config.ActiveKeys.TryGetValue(_currentDir, out var mapping))
                {
                    InputSimulator.SendKeyUp(mapping.VirtualKey, mapping.IsExtended);
                }
            }

            // Press new key
            _currentDir = newDir;
            _lastEventTime = DateTime.UtcNow;
            _isRepeating = false;

            if (_currentDir != Direction.None)
            {
                if (_config.HapticStickSnap)
                {
                    TriggerHapticRumble(18000, 18000, 30);
                }
                if (_lockedAxis == AxisPreference.None)
                {
                    _lockedAxis = (_currentDir == Direction.Left || _currentDir == Direction.Right)
                        ? AxisPreference.Horizontal
                        : AxisPreference.Vertical;
                }

                if (_config.ActiveKeys.TryGetValue(_currentDir, out var mapping))
                {
                    InputSimulator.SendKeyDown(mapping.VirtualKey, mapping.IsExtended);
                }
            }
        }

        private static double ApplyAxisSnapping(double angle)
        {
            double snapRange = _config.LStickAxisSnapRangeDegrees;
            if (snapRange <= 0.0) return angle;

            double[] axes = { 0.0, 90.0, 180.0, 270.0, 360.0 };
            foreach (double axis in axes)
            {
                if (GetAngleDifference(angle, axis) <= snapRange)
                {
                    return axis == 360.0 ? 0.0 : axis;
                }
            }
            return angle;
        }
    }
}
