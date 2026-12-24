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
        private static void UpdateGHelperStatus()
        {
            _ghelperConfigMode = GetGHelperControllerMode();
            var result = GetActiveHardwareModeFromLog();
            if (result != -1) _ghelperPhysicalMode = result;
        }

        private static int GetGHelperControllerMode()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string ghelperConfigPath = Path.Combine(appData, "GHelper", "config.json");
            if (!File.Exists(ghelperConfigPath)) return 3;

            try
            {
                using (var stream = new FileStream(ghelperConfigPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream))
                {
                    string json = reader.ReadToEnd();
                    using (var doc = JsonDocument.Parse(json))
                    {
                        if (doc.RootElement.TryGetProperty("controller_mode", out var prop))
                        {
                            return prop.GetInt32();
                        }
                    }
                }
            }
            catch { }
            return _ghelperConfigMode;
        }

        private static int GetActiveHardwareModeFromLog()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string logPath = Path.Combine(appData, "GHelper", "log.txt");
            if (!File.Exists(logPath)) return -1;

            try
            {
                using (var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream))
                {
                    long fileLength = stream.Length;
                    long seekPosition = Math.Max(0, fileLength - 4096);
                    stream.Seek(seekPosition, SeekOrigin.Begin);

                    string content = reader.ReadToEnd();
                    string[] lines = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

                    for (int i = lines.Length - 1; i >= 0; i--)
                    {
                        string line = lines[i];
                        if (line.Contains("Controller 1B4C|64:"))
                        {
                            if (line.Contains("5A-D1-01-01-03")) return 3;
                            if (line.Contains("5A-D1-01-01-01")) return 1;
                        }
                    }
                }
            }
            catch { }
            return -1;
        }

        private static void SetupAsusWmiEvents()
        {
            try
            {
                var scope = new System.Management.ManagementScope(@"\\.\root\wmi");
                scope.Connect();
                var query = new System.Management.EventQuery("SELECT * FROM AsusAtkWmiEvent");
                _wmiWatcher = new System.Management.ManagementEventWatcher(scope, query);
                _wmiWatcher.EventArrived += WmiWatcher_EventArrived;
                _wmiWatcher.Start();
                Log("[WMI] Successfully started listening to AsusAtkWmiEvent");
            }
            catch (Exception ex)
            {
                Log($"[WMI] Failed to setup WMI watcher: {ex.Message}");
            }
        }

        private static void WmiWatcher_EventArrived(object sender, System.Management.EventArrivedEventArgs e)
        {
            try
            {
                var eventID = e.NewEvent.Properties["EventID"]?.Value;
                var detail = e.NewEvent.Properties["Detail"]?.Value;
                if (eventID != null)
                {
                    int id = Convert.ToInt32(eventID);
                    int det = detail != null ? Convert.ToInt32(detail) : 0;
                    Log($"[WMI Event Received] EventID = {id} (0x{id:X2}), Detail = {det} (0x{det:X2})");
                    HandleAsusWmiEvent(id, det);
                }
            }
            catch (Exception ex)
            {
                Log($"[WMI Event Error] {ex.Message}");
            }
        }

        private static void HandleAsusWmiEvent(int eventID, int detail)
        {
            try
            {
                string logLine = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] EventID={eventID} (0x{eventID:X2}), Detail={detail} (0x{detail:X2}){Environment.NewLine}";
                File.AppendAllText("wmi_log.txt", logLine);
            }
            catch { }

            // WMI events on this device are unreliable (EventID namespace differs from HID).
            // The HID listener handles all button events directly; no forwarding needed.
        }



        private static Thread? _hidListenerThread;
        private static int _lastHidPressedButton = 0;
        private static DateTime _lastHidPressTime = DateTime.MinValue;
        private static bool _longPressTriggered = false;
        private static System.Threading.Timer? _longPressTimer;
        private static readonly object _hidLock = new object();

        private static void ListenAsusHidLoop()
        {
            Log("[HID Listener] Thread started.");
            // The loop retries every 2 s for as long as no ASUS device is present, so
            // only log the enumeration result when it differs from the previous pass.
            int lastLoggedDeviceCount = -1;
            bool notFoundLogged = false;
            while (_running)
            {
                HidDevice? targetDevice = null;
                try
                {
                    var devices = DeviceList.Local.GetHidDevices(0x0B05);
                    int deviceCount = 0;
                    foreach (var d in devices) deviceCount++;
                    if (deviceCount != lastLoggedDeviceCount)
                    {
                        lastLoggedDeviceCount = deviceCount;
                        notFoundLogged = false;
                        Log($"[HID Listener] Enumerating {deviceCount} ASUS HID devices...");
                    }

                    HidDevice? bestDevice = null;
                    foreach (var device in devices)
                    {
                        if (device.ProductID == 0x1ABE || device.ProductID == 0x1B4C)
                        {
                            int featLen = 0;
                            try { featLen = device.GetMaxFeatureReportLength(); } catch { }
                            if (featLen <= 0) continue;

                            bool hasReport = false;
                            try
                            {
                                hasReport = device.GetReportDescriptor().TryGetReport(ReportType.Feature, 0x5A, out _);
                            }
                            catch { }

                            string path = device.DevicePath?.ToLower() ?? "";
                            Log($"[HID Listener] Candidate device: {path} | PID=0x{device.ProductID:X4} | MaxFeatLen={featLen} | Has0x5A={hasReport}");

                            // Interface 2 (mi_02) and Collection 1 (col01) is the standard hotkey/key events endpoint
                            if (path.Contains("mi_02") && path.Contains("col01"))
                            {
                                bestDevice = device;
                                Log($"[HID Listener] Found perfect target device: {device.DevicePath}");
                                break;
                            }
                            else if (path.Contains("mi_02") && bestDevice == null)
                            {
                                bestDevice = device;
                                Log($"[HID Listener] Interface 2 candidate stored: {device.DevicePath}");
                            }
                            else if (bestDevice == null && hasReport)
                            {
                                bestDevice = device;
                                Log($"[HID Listener] Fallback candidate (has 0x5A) stored: {device.DevicePath}");
                            }
                        }
                    }
                    targetDevice = bestDevice;
                }
                catch (Exception ex)
                {
                    Log($"[HID Listener] Error enumerating devices: {ex.Message}");
                }

                if (targetDevice == null)
                {
                    if (!notFoundLogged)
                    {
                        notFoundLogged = true;
                        Log("[HID Listener] Target device not found. Retrying every 2s...");
                    }
                    Thread.Sleep(2000);
                    continue;
                }

                Log($"[HID Listener] Found target device PID: 0x{targetDevice.ProductID:X4}. Attempting to open read stream...");
                // Log the next enumeration again once this connection ends.
                lastLoggedDeviceCount = -1;
                notFoundLogged = false;

                HidStream? readStream = null;
                try
                {
                    // 1. Open read stream first
                    readStream = targetDevice.Open();
                    Log("[HID Listener] Read stream opened successfully.");

                    // 2. Initialize input reports (on a temporary stream, while read stream is active)
                    try
                    {
                        using (var writeStream = targetDevice.Open())
                        {
                            byte[] initPayload = new byte[targetDevice.GetMaxFeatureReportLength()];
                            initPayload[0] = 0x5A;
                            byte[] nameBytes = Encoding.ASCII.GetBytes("ASUS Tech.Inc.");
                            Array.Copy(nameBytes, 0, initPayload, 1, nameBytes.Length);
                            writeStream.SetFeature(initPayload);
                            Log("[HID Listener] Sent ASUS Tech.Inc. feature report initialization (while read stream is active).");
                        }
                    }
                    catch (Exception ex)
                    {
                        Log($"[HID Listener] Initialization write failed: {ex.Message}");
                    }

                    // 3. Persistent read loop
                    while (_running)
                    {
                        readStream.ReadTimeout = int.MaxValue; // Wait indefinitely for data
                        byte[] data;
                        try
                        {
                            data = readStream.Read();
                        }
                        catch (Exception ex)
                        {
                            Log($"[HID Listener] Read error: {ex.Message}");
                            break;
                        }

                        if (data.Length > 1 && data[0] == 0x5A)
                        {
                            int eventId = data[1];
                            if (eventId != 236) // Filter heartbeat
                            {
                                HandleAsusHidEvent(eventId);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log($"[HID Listener] Exception: {ex.Message}");
                }
                finally
                {
                    if (readStream != null)
                    {
                        try { readStream.Dispose(); } catch { }
                    }
                }

                if (_running)
                {
                    Thread.Sleep(2000);
                }
            }
            Log("[HID Listener] Thread finished.");
        }

        private static void HandleAsusHidEvent(int eventId)
        {
            lock (_hidLock)
            {
                if (eventId > 0)
                {
                    // Ignore repeats or overlapping button presses for hold timing
                    if (_lastHidPressedButton == eventId) return;

                    // A button was pressed down
                    _lastHidPressedButton = eventId;
                    _lastHidPressTime = DateTime.UtcNow;
                    _longPressTriggered = false;

                    Log($"[HID Event] Button pressed down: {eventId} (0x{eventId:X2})");

                    // Cancel existing timer
                    _longPressTimer?.Dispose();

                    // Command Center button (166) mapping removed ??pass through to ASUS system.
                    if (eventId == 166) return;
                }
                else
                {
                    // eventId == 0 (Button released)
                    int releasedButton = _lastHidPressedButton;
                    if (releasedButton != 0)
                    {
                        double heldMs = (DateTime.UtcNow - _lastHidPressTime).TotalMilliseconds;
                        Log($"[HID Event] Button released: {releasedButton} (0x{releasedButton:X2}). HeldMs={heldMs:F0} LongPressed={_longPressTriggered}");

                        // The ASUS driver sends release as an immediate pulse (~1 ms).
                        // Only cancel the long-press timer when this looks like a genuine
                        // early release (user let go before 800 ms but clearly after the pulse).
                        if (heldMs > 200)
                        {
                            _longPressTimer?.Dispose();
                            _longPressTimer = null;
                            _longPressTriggered = false;
                            _lastHidPressedButton = 0;
                        }
                        // If heldMs <= 200 (pulse), leave the timer running so it fires at 800 ms.
                    }
                }
            }
        }
    }
}
