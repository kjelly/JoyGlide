using System.Collections.Generic;
using System.Windows.Forms;

namespace JoyGlide
{
    // Turns a key press captured in the settings window into the same text a
    // user would type into an argument box ("Ctrl+Shift+A").  Every name it
    // produces is one Program.ParseKeyName resolves back to the same key.
    internal static class KeyCapture
    {
        internal static bool IsModifier(Keys code) =>
            code == Keys.ControlKey || code == Keys.LControlKey || code == Keys.RControlKey ||
            code == Keys.ShiftKey || code == Keys.LShiftKey || code == Keys.RShiftKey ||
            code == Keys.Menu || code == Keys.LMenu || code == Keys.RMenu ||
            code == Keys.LWin || code == Keys.RWin;

        // Name of a single non-modifier key, or "" when there is none.
        internal static string KeyName(Keys code)
        {
            code &= Keys.KeyCode;
            if (code == Keys.None || IsModifier(code)) return "";
            switch (code)
            {
                case Keys.Return: return "Enter";
                case Keys.Escape: return "Esc";
                case Keys.Back: return "Backspace";
                case Keys.Prior: return "PageUp";
                case Keys.Next: return "PageDown";
                case Keys.Capital: return "CapsLock";
            }
            // Digits stay "D0".."D9": a bare "1" would be read as a key code.
            return code.ToString();
        }

        // keyData is the WinForms value (key code plus Ctrl/Alt/Shift flags).
        // The Win key has no flag there, so the caller passes it separately.
        internal static string Format(Keys keyData, bool win = false)
        {
            var parts = new List<string>(5);
            if ((keyData & Keys.Control) != 0) parts.Add("Ctrl");
            if ((keyData & Keys.Alt) != 0) parts.Add("Alt");
            if ((keyData & Keys.Shift) != 0) parts.Add("Shift");
            if (win) parts.Add("Win");
            string key = KeyName(keyData);
            if (key.Length > 0) parts.Add(key);
            return string.Join("+", parts);
        }

        // Which action a captured combination belongs to.
        internal static string SuggestedAction(string combo) =>
            combo.Contains('+') ? "ComboPress" : "KeyPress";
    }
}
