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
        private static readonly object _rumbleLock = new object();
        private static DateTime _rumbleUntil = DateTime.MinValue;

        internal static void TriggerHapticRumble(ushort leftSpeed, ushort rightSpeed, int durationMs)
        {
            if (!_config.EnableHaptics) return;

            double intensity = Math.Clamp(_config.HapticIntensity, 0.0, 1.0);
            leftSpeed = (ushort)(leftSpeed * intensity);
            rightSpeed = (ushort)(rightSpeed * intensity);

            lock (_rumbleLock)
            {
                _rumbleUntil = DateTime.UtcNow.AddMilliseconds(durationMs);
            }

            for (uint i = 0; i < 4; i++)
            {
                if (IsControllerEnabled($"XInput #{i + 1}"))
                {
                    try
                    {
                        var vib = new XInputNative.XINPUT_VIBRATION
                        {
                            wLeftMotorSpeed = leftSpeed,
                            wRightMotorSpeed = rightSpeed
                        };
                        XInputNative.XInputSetState(i, ref vib);
                    }
                    catch { }
                }
            }

            System.Threading.Tasks.Task.Run(async () =>
            {
                await System.Threading.Tasks.Task.Delay(durationMs);
                lock (_rumbleLock)
                {
                    if (DateTime.UtcNow < _rumbleUntil)
                        return;
                }
                for (uint i = 0; i < 4; i++)
                {
                    try
                    {
                        var vib = new XInputNative.XINPUT_VIBRATION { wLeftMotorSpeed = 0, wRightMotorSpeed = 0 };
                        XInputNative.XInputSetState(i, ref vib);
                    }
                    catch { }
                }
            });
        }

        public struct BatteryStatusInfo
        {
            public bool Connected;
            public string DeviceName;
            public string LevelText;
            public int Percentage;
            public bool IsCharging;
        }

        internal static BatteryStatusInfo GetCurrentBatteryStatus()
        {
            for (uint i = 0; i < 4; i++)
            {
                if (IsControllerEnabled($"XInput #{i + 1}"))
                {
                    XInputNative.XINPUT_STATE xiState;
                    if (XInputNative.XInputGetState(i, out xiState) == 0)
                    {
                        XInputNative.XINPUT_BATTERY_INFORMATION batInfo;
                        if (XInputNative.XInputGetBatteryInformation(i, XInputNative.BATTERY_DEVTYPE_GAMEPAD, out batInfo) == 0)
                        {
                            if (batInfo.BatteryType == XInputNative.BATTERY_TYPE_DISCONNECTED)
                                continue;

                            var info = new BatteryStatusInfo
                            {
                                Connected = true,
                                DeviceName = $"XInput #{i + 1}"
                            };

                            if (batInfo.BatteryType == XInputNative.BATTERY_TYPE_WIRED)
                            {
                                info.LevelText = "有線連接";
                                info.Percentage = 100;
                                info.IsCharging = false;
                            }
                            else
                            {
                                info.Percentage = batInfo.BatteryLevel switch
                                {
                                    XInputNative.BATTERY_LEVEL_EMPTY => 5,
                                    XInputNative.BATTERY_LEVEL_LOW => 25,
                                    XInputNative.BATTERY_LEVEL_MEDIUM => 60,
                                    XInputNative.BATTERY_LEVEL_FULL => 95,
                                    _ => -1
                                };
                                info.LevelText = batInfo.BatteryLevel switch
                                {
                                    XInputNative.BATTERY_LEVEL_EMPTY => "電量空 (Empty)",
                                    XInputNative.BATTERY_LEVEL_LOW => "電量低 (Low)",
                                    XInputNative.BATTERY_LEVEL_MEDIUM => "中等 (Medium)",
                                    XInputNative.BATTERY_LEVEL_FULL => "滿電量 (Full)",
                                    _ => "未知"
                                };
                            }
                            return info;
                        }
                    }
                }
            }

            if (_switchStateConnected)
            {
                return new BatteryStatusInfo
                {
                    Connected = true,
                    DeviceName = "Switch Pro (HID)",
                    LevelText = _switchBatteryLevelText,
                    Percentage = _switchBatteryPercentage,
                    IsCharging = _switchBatteryCharging
                };
            }

            return new BatteryStatusInfo { Connected = false, DeviceName = "無控制器" };
        }
    }
}
