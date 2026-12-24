using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace JoyGlide
{
    /// <summary>
    /// "Start when I sign in", done the way Windows itself lists it: a shortcut
    /// in the user's Startup folder. Any shortcut there that points at this
    /// executable counts, whatever its file name, so one the user made by hand
    /// is recognised and switched off like one made here.
    /// </summary>
    internal static class StartupShortcut
    {
        internal const string ShortcutName = "JoyGlide.lnk";

        private const string ApprovalKey =
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";

        internal static string StartupFolder => Environment.GetFolderPath(Environment.SpecialFolder.Startup);

        /// <summary>
        /// Task Manager and Settings switch a startup item off by flagging it
        /// here instead of deleting the shortcut: an odd first byte means off.
        /// </summary>
        internal static bool IsApprovalDisabled(byte[]? value) =>
            value is { Length: > 0 } && (value[0] & 1) != 0;

        internal static bool SamePath(string? a, string? b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
            try
            {
                return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>Shortcuts in <paramref name="folder"/> that start <paramref name="exePath"/>.</summary>
        internal static List<string> FindShortcuts(string folder, string exePath)
        {
            var found = new List<string>();
            if (!Directory.Exists(folder)) return found;
            foreach (string lnk in Directory.GetFiles(folder, "*.lnk"))
                if (SamePath(ReadTarget(lnk), exePath)) found.Add(lnk);
            return found;
        }

        /// <param name="isDisabled">Given a shortcut file name, whether Windows has it switched off.</param>
        internal static bool IsEnabled(string folder, string exePath, Func<string, bool>? isDisabled = null)
        {
            foreach (string lnk in FindShortcuts(folder, exePath))
                if (isDisabled == null || !isDisabled(Path.GetFileName(lnk))) return true;
            return false;
        }

        /// <summary>Make sure one shortcut exists; returns the shortcuts that now start the program.</summary>
        internal static List<string> Enable(string folder, string exePath)
        {
            var existing = FindShortcuts(folder, exePath);
            if (existing.Count > 0) return existing;

            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, ShortcutName);
            WithShortcut(path, shortcut =>
            {
                shortcut.TargetPath = exePath;
                shortcut.WorkingDirectory = Path.GetDirectoryName(exePath) ?? "";
                shortcut.Description = "JoyGlide";
                shortcut.Save();
            });
            return new List<string> { path };
        }

        /// <summary>Delete every shortcut that starts the program; returns how many were removed.</summary>
        internal static int Disable(string folder, string exePath)
        {
            int removed = 0;
            foreach (string lnk in FindShortcuts(folder, exePath))
            {
                File.Delete(lnk);
                removed++;
            }
            return removed;
        }

        internal static string? ReadTarget(string shortcutPath)
        {
            try
            {
                string? target = null;
                WithShortcut(shortcutPath, shortcut => target = shortcut.TargetPath as string);
                return target;
            }
            catch { return null; }
        }

        private static void WithShortcut(string path, Action<dynamic> use)
        {
            Type type = Type.GetTypeFromProgID("WScript.Shell")
                        ?? throw new InvalidOperationException("WScript.Shell is not available.");
            object shell = Activator.CreateInstance(type)!;
            object? shortcut = null;
            try
            {
                shortcut = ((dynamic)shell).CreateShortcut(path);
                use(shortcut!);
            }
            finally
            {
                if (shortcut != null) Marshal.FinalReleaseComObject(shortcut);
                Marshal.FinalReleaseComObject(shell);
            }
        }

        // ── The real Startup folder of the signed-in user ───────────────────

        internal static bool IsEnabledForCurrentUser(string exePath) =>
            IsEnabled(StartupFolder, exePath, IsDisabledByWindows);

        internal static void SetForCurrentUser(string exePath, bool enabled)
        {
            if (!enabled)
            {
                Disable(StartupFolder, exePath);
                return;
            }
            // A shortcut switched off in Task Manager would stay off: clear the flag.
            foreach (string lnk in Enable(StartupFolder, exePath))
                ClearDisabledFlag(Path.GetFileName(lnk));
        }

        private static bool IsDisabledByWindows(string shortcutFileName)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(ApprovalKey);
                return IsApprovalDisabled(key?.GetValue(shortcutFileName) as byte[]);
            }
            catch { return false; }
        }

        private static void ClearDisabledFlag(string shortcutFileName)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(ApprovalKey, writable: true);
                if (key != null && IsApprovalDisabled(key.GetValue(shortcutFileName) as byte[]))
                    key.DeleteValue(shortcutFileName, throwOnMissingValue: false);
            }
            catch { /* the shortcut itself is in place; the flag is best effort */ }
        }
    }
}
