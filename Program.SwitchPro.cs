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
        private static void SendSwitchProSubcommand(HidStream stream, byte subcommand, byte[] arguments)
        {
            int outputLen = 64;
            try
            {
                outputLen = stream.Device.GetMaxOutputReportLength();
                if (outputLen <= 0) outputLen = 64;
            }
            catch { }

            byte[] packet = new byte[outputLen];
            packet[0] = 0x01; // Output report ID
            packet[1] = _switchPacketNumber++; // Packet number (0-15)
            _switchPacketNumber &= 0x0F;

            // Rumble data (neutral rumble)
            if (packet.Length > 9)
            {
                packet[2] = 0x00; packet[3] = 0x01; packet[4] = 0x40; packet[5] = 0x40;
                packet[6] = 0x00; packet[7] = 0x01; packet[8] = 0x40; packet[9] = 0x40;
            }

            if (packet.Length > 10)
            {
                packet[10] = subcommand;
            }
            if (arguments != null && arguments.Length > 0 && packet.Length > 11)
            {
                Array.Copy(arguments, 0, packet, 11, Math.Min(arguments.Length, packet.Length - 11));
            }

            stream.Write(packet, 0, packet.Length);
        }

        private static short ScaleSwitchAxis(int raw, int center)
        {
            int centered = raw - center;
            int halfRange = centered >= 0 ? (4095 - center) : center;
            if (halfRange <= 0) return 0;
            int scaled = centered * 32767 / halfRange;
            return (short)Math.Clamp(scaled, -32768, 32767);
        }

        private static void ListenSwitchProHidLoop()
        {
            Log("[SwitchPro HID] Thread started.");
            while (_running)
            {
                HidDevice? targetDevice = null;
                try
                {
                    var devices = DeviceList.Local.GetHidDevices(0x057E);
                    foreach (var device in devices)
                    {
                        if (device.ProductID == 0x2009) // Switch Pro Controller
                        {
                            targetDevice = device;
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log($"[SwitchPro HID] Error enumerating devices: {ex.Message}");
                }

                if (targetDevice == null)
                {
                    Thread.Sleep(3000);
                    continue;
                }

                Log($"[SwitchPro HID] Found Nintendo Switch Pro Controller (0x2009). Attempting to open...");

                HidStream? readStream = null;
                try
                {
                    readStream = targetDevice.Open();
                    // Bound writes too. Without a WriteTimeout, the heartbeat/subcommand
                    // Write() below can block indefinitely on a dead Bluetooth handle
                    // (controller asleep/out of range), so consecutiveTimeouts would
                    // never reach the reconnect threshold — the read-side reconnect fix
                    // would be defeated by a stuck write.
                    readStream.WriteTimeout = 1000;
                    Log("[SwitchPro HID] Read stream opened successfully.");

                    // Initialize the controller
                    // 1. Enable IMU (Optional, but helps wake up the sensors)
                    SendSwitchProSubcommand(readStream, 0x40, new byte[] { 0x01 });
                    Thread.Sleep(20);

                    // 2. Set input report mode to 0x30 (Full mode)
                    SendSwitchProSubcommand(readStream, 0x03, new byte[] { 0x30 });
                    Thread.Sleep(20);

                    bool calibrated = false;
                    int centerLX = 2048, centerLY = 2048;
                    int centerRX = 2048, centerRY = 2048;
                    double gyroBiasX = 0, gyroBiasY = 0, gyroBiasZ = 0;
                    int calSamples = 0;
                    long sumLX = 0, sumLY = 0, sumRX = 0, sumRY = 0;
                    double sumGyroX = 0, sumGyroY = 0, sumGyroZ = 0;
                    double minGyroX = double.MaxValue, maxGyroX = double.MinValue;
                    double minGyroY = double.MaxValue, maxGyroY = double.MinValue;
                    double minGyroZ = double.MaxValue, maxGyroZ = double.MinValue;
                    DateTime lastCalRetryLogTime = DateTime.MinValue;

                    // Consecutive 1 s read timeouts before we give up on this stream and
                    // re-enumerate. A live Pro Controller streams continuously, so several
                    // seconds of silence means the handle has gone stale (BT hiccup, another
                    // app grabbed it, controller slept). Without this the loop would spin on a
                    // zombie stream forever — appearing as "controller not detected" until a
                    // manual restart.
                    int consecutiveTimeouts = 0;
                    const int MaxConsecutiveTimeouts = 5;
                    int consecutiveNon30Reports = 0;
                    DateTime lastSubcommandRetryTime = DateTime.UtcNow;
                    // Real elapsed time between gyro frames, so the Switch cursor
                    // displacement integrates angle (deg/s × dt) exactly like the Ally
                    // path — report-rate independent. 0 = no previous frame yet.
                    long lastGyroTickMs = 0;

                    while (_running)
                    {
                        readStream.ReadTimeout = 1000;
                        byte[] data;
                        try
                        {
                            data = readStream.Read();
                        }
                        catch (Exception ex)
                        {
                            bool isTimeout = ex is TimeoutException || ex.Message.Contains("after some time");
                            if (isTimeout)
                            {
                                consecutiveTimeouts++;
                                if (consecutiveTimeouts >= MaxConsecutiveTimeouts)
                                {
                                    Log($"[SwitchPro HID] No data for {consecutiveTimeouts}s — stream stale, reconnecting...");
                                    break; // fall through to dispose + re-enumerate
                                }
                                // Send heartbeat to keep the controller in reporting mode
                                try
                                {
                                    SendSwitchProSubcommand(readStream, 0x03, new byte[] { 0x30 });
                                }
                                catch
                                {
                                    Log("[SwitchPro HID] Heartbeat write failed — stream dead, reconnecting...");
                                    break;
                                }
                                continue;
                            }
                            else
                            {
                                Log($"[SwitchPro HID] Read error: {ex.Message}");
                                break; // exit loop to dispose and re-enumerate
                            }
                        }

                        consecutiveTimeouts = 0;

                        if (data.Length >= 49 && data[0] == 0x30)
                        {
                            consecutiveNon30Reports = 0;
                            // Decode battery info from data[2]
                            byte batByte = data[2];
                            int batLevel = (batByte >> 4) & 0x0F;
                            _switchBatteryCharging = (batByte & 0x10) != 0 || (batByte & 0x01) != 0;
                            _switchBatteryPercentage = batLevel switch
                            {
                                >= 8 => 100,
                                >= 6 => 70,
                                >= 4 => 30,
                                >= 2 => 10,
                                _ => 2
                            };
                            _switchBatteryLevelText = batLevel switch
                            {
                                >= 8 => "滿電量 (Full)",
                                >= 6 => "中等 (Medium)",
                                >= 4 => "電量低 (Low)",
                                >= 2 => "電量極低 (Critical)",
                                _ => "電量空 (Empty)"
                            };

                            // Decode buttons
                            byte b3 = data[3];
                            byte b4 = data[4];
                            byte b5 = data[5];

                            ushort wButtons = 0;
                            if ((b3 & 0x08) != 0) wButtons |= 0x1000; // A
                            if ((b3 & 0x04) != 0) wButtons |= 0x2000; // B
                            if ((b3 & 0x02) != 0) wButtons |= 0x4000; // X
                            if ((b3 & 0x01) != 0) wButtons |= 0x8000; // Y
                            if ((b3 & 0x40) != 0) wButtons |= 0x0200; // RB
                            byte rtVal = (byte)((b3 & 0x80) != 0 ? 255 : 0); // ZR

                            if ((b4 & 0x01) != 0) wButtons |= 0x0020; // Back (Minus)
                            if ((b4 & 0x02) != 0) wButtons |= 0x0010; // Start (Plus)
                            if ((b4 & 0x08) != 0) wButtons |= 0x0040; // LStickClick
                            if ((b4 & 0x04) != 0) wButtons |= 0x0080; // RStickClick

                            if ((b5 & 0x02) != 0) wButtons |= 0x0001; // DPad Up
                            if ((b5 & 0x01) != 0) wButtons |= 0x0002; // DPad Down
                            if ((b5 & 0x08) != 0) wButtons |= 0x0004; // DPad Left
                            if ((b5 & 0x04) != 0) wButtons |= 0x0008; // DPad Right
                            if ((b5 & 0x40) != 0) wButtons |= 0x0100; // LB
                            byte ltVal = (byte)((b5 & 0x80) != 0 ? 255 : 0); // ZL

                            // Decode sticks (12-bit)
                            int rawLX = data[6] | ((data[7] & 0x0F) << 8);
                            int rawLY = (data[7] >> 4) | (data[8] << 4);
                            int rawRX = data[9] | ((data[10] & 0x0F) << 8);
                            int rawRY = (data[10] >> 4) | (data[11] << 4);

                            // Decode raw gyroscope samples
                            double avgGyroX = 0, avgGyroY = 0, avgGyroZ = 0;
                            double rGyroX = 0, rGyroY = 0, rGyroZ = 0;
                            for (int f = 0; f < 3; f++)
                            {
                                // IMU data starts at byte 13 of a 0x30 report (3 frames × 12
                                // bytes: accel 0-5, gyro 6-11). The base used to be 12, which
                                // shifted every gyro read by one byte and produced garbage /
                                // huge calibration bias. Sticks (bytes 6-11) were unaffected.
                                int offset = 13 + f * 12;
                                rGyroX += (short)(data[offset + 6] | (data[offset + 7] << 8));
                                rGyroY += (short)(data[offset + 8] | (data[offset + 9] << 8));
                                rGyroZ += (short)(data[offset + 10] | (data[offset + 11] << 8));
                            }
                            avgGyroX = rGyroX / 3.0;
                            avgGyroY = rGyroY / 3.0;
                            avgGyroZ = rGyroZ / 3.0;

                            // On-demand recalibration (tray menu): restart bias capture.
                            if (_switchGyroRecalibrate)
                            {
                                _switchGyroRecalibrate = false;
                                calibrated = false;
                                calSamples = 0;
                                sumLX = sumLY = sumRX = sumRY = 0;
                                sumGyroX = sumGyroY = sumGyroZ = 0;
                                minGyroX = double.MaxValue; maxGyroX = double.MinValue;
                                minGyroY = double.MaxValue; maxGyroY = double.MinValue;
                                minGyroZ = double.MaxValue; maxGyroZ = double.MinValue;
                                Log("[SwitchPro HID] Recalibrating gyro/stick bias...");
                            }

                            // Simple auto-calibration with stillness verification
                            if (!calibrated)
                            {
                                sumLX += rawLX;
                                sumLY += rawLY;
                                sumRX += rawRX;
                                sumRY += rawRY;
                                sumGyroX += avgGyroX;
                                sumGyroY += avgGyroY;
                                sumGyroZ += avgGyroZ;

                                if (avgGyroX < minGyroX) minGyroX = avgGyroX;
                                if (avgGyroX > maxGyroX) maxGyroX = avgGyroX;
                                if (avgGyroY < minGyroY) minGyroY = avgGyroY;
                                if (avgGyroY > maxGyroY) maxGyroY = avgGyroY;
                                if (avgGyroZ < minGyroZ) minGyroZ = avgGyroZ;
                                if (avgGyroZ > maxGyroZ) maxGyroZ = avgGyroZ;

                                calSamples++;
                                if (calSamples >= 100)
                                {
                                    double diffX = maxGyroX - minGyroX;
                                    double diffY = maxGyroY - minGyroY;
                                    double diffZ = maxGyroZ - minGyroZ;
                                    const double calStillnessThreshold = 30.0; // ~2 deg/s stillness window

                                    if (diffX < calStillnessThreshold && diffY < calStillnessThreshold && diffZ < calStillnessThreshold)
                                    {
                                        centerLX = (int)(sumLX / 100);
                                        centerLY = (int)(sumLY / 100);
                                        centerRX = (int)(sumRX / 100);
                                        centerRY = (int)(sumRY / 100);
                                        gyroBiasX = sumGyroX / 100.0;
                                        gyroBiasY = sumGyroY / 100.0;
                                        gyroBiasZ = sumGyroZ / 100.0;
                                        calibrated = true;
                                        Log($"[SwitchPro HID] Calibration complete (controller still): CenterLX={centerLX}, CenterLY={centerLY}, CenterRX={centerRX}, CenterRY={centerRY}, GyroBiasX={gyroBiasX:F2}, GyroBiasY={gyroBiasY:F2}, GyroBiasZ={gyroBiasZ:F2}");
                                    }
                                    else
                                    {
                                        // Discard and retry if moving
                                        calSamples = 0;
                                        sumLX = sumLY = sumRX = sumRY = 0;
                                        sumGyroX = sumGyroY = sumGyroZ = 0;
                                        minGyroX = double.MaxValue; maxGyroX = double.MinValue;
                                        minGyroY = double.MaxValue; maxGyroY = double.MinValue;
                                        minGyroZ = double.MaxValue; maxGyroZ = double.MinValue;

                                        if ((DateTime.UtcNow - lastCalRetryLogTime).TotalSeconds >= 3)
                                        {
                                            Log($"[SwitchPro HID] Controller moving during calibration (diffX={diffX:F1}, diffY={diffY:F1}, diffZ={diffZ:F1}). Retrying calibration...");
                                            lastCalRetryLogTime = DateTime.UtcNow;
                                        }
                                    }
                                }
                            }
                            else if (_config.GyroAutoCalibrate)
                            {
                                // Continuous drift correction: while the controller is held
                                // still (gyro near the current bias), slowly track the bias
                                // toward the live reading. Motion exceeds the window and
                                // freezes adaptation, so it never eats real input.
                                double dX = avgGyroX - gyroBiasX;
                                double dY = avgGyroY - gyroBiasY;
                                double dZ = avgGyroZ - gyroBiasZ;
                                if (Math.Abs(dX) < SwitchStillRaw && Math.Abs(dY) < SwitchStillRaw && Math.Abs(dZ) < SwitchStillRaw)
                                {
                                    const double a = 0.02;
                                    gyroBiasX += dX * a;
                                    gyroBiasY += dY * a;
                                    gyroBiasZ += dZ * a;
                                }
                            }

                            // Scale and normalize sticks (Switch native Y axis is bottom-low, top-high, matching standard XInput Y polarity)
                            short sThumbLX = ScaleSwitchAxis(rawLX, centerLX);
                            short sThumbLY = ScaleSwitchAxis(rawLY, centerLY);
                            short sThumbRX = ScaleSwitchAxis(rawRX, centerRX);
                            short sThumbRY = ScaleSwitchAxis(rawRY, centerRY);

                            // Process Gyroscope Mouse Movement
                            if (calibrated && _mappingActive && _config.EnableGyroMouse)
                            {
                                // Determine activation button status
                                bool buttonPressed = false;
                                string btn = _config.GyroActivationButton;
                                if (!string.IsNullOrEmpty(btn))
                                {
                                    // Triggers must be pressed to the bottom (hard threshold)
                                    // to count as "held" for gyro activation — a deliberate
                                    // full pull, not a light touch.
                                    if (btn.Equals("LT", StringComparison.OrdinalIgnoreCase) || btn.Equals("ZL", StringComparison.OrdinalIgnoreCase))
                                        buttonPressed = ltVal >= _config.TriggerHardThreshold;
                                    else if (btn.Equals("RT", StringComparison.OrdinalIgnoreCase) || btn.Equals("ZR", StringComparison.OrdinalIgnoreCase))
                                        buttonPressed = rtVal >= _config.TriggerHardThreshold;
                                    else if (XInputButtons.TryGetValue(btn, out ushort mask))
                                        buttonPressed = (wButtons & mask) != 0;
                                }

                                bool isGyroActive = false;
                                string mode = _config.GyroActivationMode;
                                if (string.IsNullOrEmpty(mode) || mode.Equals("AlwaysOn", StringComparison.OrdinalIgnoreCase))
                                {
                                    isGyroActive = true;
                                }
                                else if (mode.Equals("HoldToActivate", StringComparison.OrdinalIgnoreCase))
                                {
                                    isGyroActive = buttonPressed;
                                }
                                else if (mode.Equals("HoldToPause", StringComparison.OrdinalIgnoreCase))
                                {
                                    isGyroActive = !buttonPressed;
                                }
                                else if (mode.Equals("LTwithRStick", StringComparison.OrdinalIgnoreCase))
                                {
                                    // Activate gyro only when LT is held AND right stick is being moved (outside deadzone)
                                    bool ltHeld = ltVal >= _config.TriggerLightThreshold;
                                    double rStickMag = Math.Sqrt((double)sThumbRX * sThumbRX + (double)sThumbRY * sThumbRY);
                                    double rDeadX = _config.RStickDeadzoneX > 0 ? _config.RStickDeadzoneX : _config.Deadzone;
                                    double rDeadY = _config.RStickDeadzoneY > 0 ? _config.RStickDeadzoneY : _config.Deadzone;
                                    double rDeadAvg = (rDeadX + rDeadY) / 2.0;
                                    bool rStickActive = rStickMag > rDeadAvg;
                                    isGyroActive = ltHeld && rStickActive;
                                }

                                if (isGyroActive)
                                {
                                    // Switch Pro IMU gyro axes (controller held normally):
                                    //   X = roll  (tilt left / right)
                                    //   Y = pitch (tilt forward / back)
                                    //   Z = yaw   (turn left / right)
                                    double calRoll = avgGyroX - gyroBiasX;
                                    double calPitch = avgGyroY - gyroBiasY;
                                    double calYaw = avgGyroZ - gyroBiasZ;

                                    // Convert to deg/s up front so the displacement is
                                    // angle-based (deg/s × dt), identical to the Ally path.
                                    double rollDps = calRoll * SwitchDpsPerLsb;
                                    double pitchDps = calPitch * SwitchDpsPerLsb;
                                    double yawDps = calYaw * SwitchDpsPerLsb;

                                    LiveGyroPitch = pitchDps;
                                    LiveGyroRoll = rollDps;
                                    LiveGyroYaw = yawDps;

                                    // Horizontal source: Player space mixes yaw + roll so turning
                                    // works at any device tilt; otherwise pure Yaw (or Roll).
                                    double horizDps;
                                    if (_config.GyroSpace.Equals("player", StringComparison.OrdinalIgnoreCase))
                                        horizDps = yawDps + rollDps;
                                    else
                                        horizDps = _config.GyroHorizontalAxis.Equals("Roll", StringComparison.OrdinalIgnoreCase) ? rollDps : yawDps;
                                    double vertDps = pitchDps;

                                    double signX = _config.GyroInvertX ? 1.0 : -1.0;
                                    double signY = _config.GyroInvertY ? 1.0 : -1.0;

                                    // Real elapsed time since the previous gyro frame (seconds).
                                    long nowMs = Environment.TickCount64;
                                    double gyroDt = lastGyroTickMs == 0 ? 0.0 : (nowMs - lastGyroTickMs) / 1000.0;
                                    lastGyroTickMs = nowMs;

                                    // Angular speed (deg/s) drives the pipeline's tightening /
                                    // sensitivity-curve / smoothing thresholds.
                                    double speedDps = Math.Sqrt(horizDps * horizDps + vertDps * vertDps);

                                    // Skip the first frame and any long stall so re-activation
                                    // doesn't produce a jump (mirrors the Ally path).
                                    if (gyroDt > 0.0 && gyroDt <= 0.2)
                                    {
                                        var (moveX, moveY) = GyroPipeline.BaseVelocity(
                                            horizDps, vertDps, gyroDt, signX, signY,
                                            _config.GyroSensitivityX, _config.GyroSensitivityY, GetEffectiveYAxisRatio());

                                        var (dx, dy) = _switchGyroPipeline.Process(moveX, moveY, speedDps, _config, GetGyroAppSensitivity());
                                        if (dx != 0 || dy != 0)
                                            InputSimulator.MoveMouse(dx, dy);
                                    }
                                }
                                else
                                {
                                    lastGyroTickMs = 0; // reset dt so re-activation doesn't jump
                                    _switchGyroPipeline.Reset();
                                }
                            }

                            lock (_switchStateLock)
                            {
                                _switchState.Gamepad.wButtons = wButtons;
                                _switchState.Gamepad.sThumbLX = sThumbLX;
                                _switchState.Gamepad.sThumbLY = sThumbLY;
                                _switchState.Gamepad.sThumbRX = sThumbRX;
                                _switchState.Gamepad.sThumbRY = sThumbRY;
                                _switchState.Gamepad.bLeftTrigger = ltVal;
                                _switchState.Gamepad.bRightTrigger = rtVal;
                                _switchStateConnected = true;
                                _lastSwitchActiveTime = DateTime.UtcNow;
                            }
                        }
                        else
                        {
                            consecutiveNon30Reports++;
                            if (consecutiveNon30Reports >= 120 && (DateTime.UtcNow - lastSubcommandRetryTime).TotalSeconds >= 2)
                            {
                                Log($"[SwitchPro HID] Received {consecutiveNon30Reports} consecutive non-0x30 reports (Report ID: 0x{data[0]:X2}). Controller might be in simple HID mode. Re-sending initialization subcommands...");
                                try
                                {
                                    SendSwitchProSubcommand(readStream, 0x40, new byte[] { 0x01 });
                                    Thread.Sleep(20);
                                    SendSwitchProSubcommand(readStream, 0x03, new byte[] { 0x30 });
                                    Thread.Sleep(20);
                                }
                                catch (Exception ex)
                                {
                                    Log($"[SwitchPro HID] Failed to re-send initialization subcommands: {ex.Message}");
                                }
                                consecutiveNon30Reports = 0;
                                lastSubcommandRetryTime = DateTime.UtcNow;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log($"[SwitchPro HID] Loop error: {ex.Message}");
                }
                finally
                {
                    if (readStream != null)
                    {
                        try { readStream.Dispose(); } catch { }
                    }
                    lock (_switchStateLock)
                    {
                        _switchStateConnected = false;
                    }
                }

                if (_running)
                {
                    Thread.Sleep(3000);
                }
            }
            Log("[SwitchPro HID] Thread finished.");
        }
    }
}
