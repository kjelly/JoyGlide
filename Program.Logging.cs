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
        internal static void Log(string message)
        {
            string formatted = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}";
            // A closed redirected console/pipe must not terminate polling,
            // its watchdog, or a timer that is reporting an input failure.
            try { Console.WriteLine(formatted); } catch { }
            LogWriter.TryWrite(formatted);
        }

        private static void WriteLogLine(string formatted)
        {
            try
            {
                lock (_logLock)
                {
                    if (!_logDirReady)
                    {
                        Directory.CreateDirectory(ConfigDir);
                        _logDirReady = true;
                    }
                    RollLogIfNeeded();
                    File.AppendAllText(LogFilePath, formatted + Environment.NewLine);
                }
            }
            catch { }
        }

        /// <summary>
        /// Verbose/diagnostic logging — only written when EnableVerboseLogging is
        /// on. Use this for any message emitted on the polling hot path so a normal
        /// session does not flood the log or pay the disk-I/O cost every tick.
        /// </summary>
        internal static void LogVerbose(string message)
        {
            if (!_config.EnableVerboseLogging) return;
            Log(message);
        }

        // Must be called while holding _logLock.
        private static void RollLogIfNeeded()
        {
            try
            {
                var fi = new FileInfo(LogFilePath);
                if (!fi.Exists || fi.Length < MaxLogBytes) return;

                string old = Path.ChangeExtension(LogFilePath, ".old.txt");
                if (File.Exists(old)) File.Delete(old);
                File.Move(LogFilePath, old);
            }
            catch { /* best-effort: never let logging break the app */ }
        }

        /// <summary>
        /// Snapshot the system state around a controller input-source transition
        /// (XInput &lt;-&gt; DInput &lt;-&gt; none). Records the foreground app, the live
        /// XInput slots, the Ally's USB driver binding + whether its XInput interface
        /// (MI_05&amp;IG_00) is still present, and which controller-grabbing programs are
        /// running — so when the Ally drops out of XInput we can see exactly what took
        /// it. Runs off the poll thread (the WMI query can take ~1s).
        /// </summary>
        internal static void CaptureControllerDiagnostics(string transition)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine($"[CtrlDiag] ===== source transition {transition} =====");

                // Foreground app (what was focused at the moment the source changed)
                IntPtr fg = GetForegroundWindow();
                GetWindowThreadProcessId(fg, out uint fgPid);
                string fgName = "";
                try { if (fgPid != 0) fgName = System.Diagnostics.Process.GetProcessById((int)fgPid).ProcessName; } catch { }
                var titleSb = new StringBuilder(256);
                GetWindowText(fg, titleSb, titleSb.Capacity);
                sb.AppendLine($"[CtrlDiag] Foreground: pid={fgPid} name={fgName} title='{titleSb}'");

                // Live XInput slots
                var slots = new List<string>();
                for (uint i = 0; i < 4; i++)
                    slots.Add(XInputNative.XInputGetState(i, out _) == 0 ? $"#{i}=ON" : $"#{i}=off");
                sb.AppendLine("[CtrlDiag] XInput slots: " + string.Join(" ", slots));

                // Controller-grabbing programs that may have claimed the pad
                string[] suspects = { "steam", "steamwebhelper", "GameBar", "GameBarFTServer",
                    "XboxPcApp", "GameInputSvc", "gamingservices", "ArmouryCrate.Service",
                    "ArmouryCrateSE", "ArmourySwAgent", "AsusAppService", "GHelper" };
                var running = new List<string>();
                foreach (var s in suspects)
                {
                    try { if (System.Diagnostics.Process.GetProcessesByName(s).Length > 0) running.Add(s); } catch { }
                }
                sb.AppendLine("[CtrlDiag] Controller-grabber processes running: " + string.Join(", ", running));

                // PnP state of the Ally: how many interfaces are present, whether the
                // XInput interface (IG_00) survived, and what driver is bound to MI_05.
                try
                {
                    int count = 0; bool ig00 = false;
                    using (var s = new System.Management.ManagementObjectSearcher(
                        "SELECT DeviceID FROM Win32_PnPEntity WHERE DeviceID LIKE '%VID_0B05&PID_1B4C%'"))
                    {
                        foreach (System.Management.ManagementObject mo in s.Get())
                        {
                            count++;
                            string did = (mo["DeviceID"] as string) ?? "";
                            if (did.Contains("IG_00")) ig00 = true;
                        }
                    }
                    sb.AppendLine($"[CtrlDiag] Ally PnP interfaces present: {count}, XInput interface (MI_05&IG_00) present: {ig00}");

                    using (var s = new System.Management.ManagementObjectSearcher(
                        "SELECT InfName, DriverProviderName, DriverVersion FROM Win32_PnPSignedDriver WHERE DeviceID LIKE '%VID_0B05&PID_1B4C&MI_05%'"))
                    {
                        foreach (System.Management.ManagementObject mo in s.Get())
                            sb.AppendLine($"[CtrlDiag] MI_05 driver: inf={mo["InfName"]} provider={mo["DriverProviderName"]} ver={mo["DriverVersion"]}");
                    }
                }
                catch (Exception ex) { sb.AppendLine($"[CtrlDiag] PnP/WMI query failed: {ex.Message}"); }

                Log(sb.ToString().TrimEnd());
            }
            catch (Exception ex)
            {
                Log($"[CtrlDiag] capture error: {ex.Message}");
            }
        }
    }
}
