using System;
using HidSharp;
using HidSharp.Reports;

namespace JoyGlide
{
    public static class AsusHardwareController
    {
        private const int ASUS_VID = 0x0B05;
        private const byte INPUT_REPORT_ID = 0x5A;
        private static readonly int[] GamepadPIDs = { 0x1ABE, 0x1B4C }; // Original Ally and Ally X

        public static void SetMode(byte mode)
        {
            try
            {
                Program.Log($"[HardwareController] Attempting to set hardware mode to: {mode} (1=Gamepad, 3=Desktop)");
                var devices = DeviceList.Local.GetHidDevices(ASUS_VID);
                int count = 0;
                foreach (var device in devices)
                {
                    if (Array.IndexOf(GamepadPIDs, device.ProductID) >= 0)
                    {
                        count++;
                        int featLen = 0;
                        try { featLen = device.GetMaxFeatureReportLength(); } catch { }
                        Program.Log($"[HardwareController] Found ASUS device PID: 0x{device.ProductID:X4}, MaxFeatureReportLen: {featLen}");
                        if (featLen <= 0) continue;

                        bool hasReport = false;
                        try
                        {
                            hasReport = device.GetReportDescriptor().TryGetReport(ReportType.Feature, INPUT_REPORT_ID, out _);
                        }
                        catch (Exception ex)
                        {
                            Program.Log($"[HardwareController] Error checking report descriptor: {ex.Message}");
                        }

                        Program.Log($"[HardwareController] Has feature report ID 0x5A: {hasReport}");

                        if (hasReport)
                        {
                            using (var stream = device.Open())
                            {
                                byte[] payload = new byte[featLen];
                                payload[0] = INPUT_REPORT_ID;
                                payload[1] = 0xD1;
                                payload[2] = 0x01;
                                payload[3] = 0x01;
                                payload[4] = mode; // 1 = Gamepad, 3 = Desktop (Mouse)
                                
                                stream.SetFeature(payload);
                                Program.Log($"[HardwareController] Successfully sent feature report to set mode to {mode}");
                            }
                        }
                    }
                }
                if (count == 0)
                {
                    Program.Log("[HardwareController] No matching ASUS PID (0x1ABE or 0x1B4C) devices found!");
                }
            }
            catch (Exception ex)
            {
                Program.Log($"[HardwareController] Exception setting mode: {ex.ToString()}");
            }
        }
    }
}
