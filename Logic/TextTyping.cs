using System.Collections.Generic;
using System.Text;

namespace JoyGlide
{
    /// <summary>
    /// The TypeText action: types a stored piece of text into the focused
    /// window. Ordinary characters are sent as Unicode input, so they do not
    /// depend on the keyboard layout or the input method; line breaks and tabs
    /// are sent as real Enter and Tab key presses.
    /// </summary>
    internal static class TextTyping
    {
        internal const string ActionName = "TypeText";

        /// <summary>Longest text typed in one go; anything beyond is dropped.</summary>
        internal const int MaxLength = 2000;

        internal const ushort VkTab = 0x09;
        internal const ushort VkEnter = 0x0D;

        /// <summary>One thing to send: a character, or (when <see cref="Key"/> is set) a key press.</summary>
        internal readonly record struct Step(char Character, ushort Key);

        internal static List<Step> Steps(string? text)
        {
            var steps = new List<Step>();
            if (string.IsNullOrEmpty(text)) return steps;
            for (int i = 0; i < text.Length && steps.Count < MaxLength; i++)
            {
                char ch = text[i];
                if (ch == '\r')
                {
                    // "\r\n" is one line break, not two.
                    if (i + 1 < text.Length && text[i + 1] == '\n') i++;
                    steps.Add(new Step('\0', VkEnter));
                }
                else if (ch == '\n') steps.Add(new Step('\0', VkEnter));
                else if (ch == '\t') steps.Add(new Step('\0', VkTab));
                else if (!char.IsControl(ch)) steps.Add(new Step(ch, 0));
            }
            return steps;
        }

        /// <summary>Settings-window form of the text: one line, with \n, \t and \\ written out.</summary>
        internal static string Escape(string? text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text.Length + 8);
            foreach (char ch in text.Replace("\r\n", "\n"))
            {
                switch (ch)
                {
                    case '\\': sb.Append(@"\\"); break;
                    case '\n': case '\r': sb.Append(@"\n"); break;
                    case '\t': sb.Append(@"\t"); break;
                    default: sb.Append(ch); break;
                }
            }
            return sb.ToString();
        }

        /// <summary>Reverse of <see cref="Escape"/>. An unknown escape is kept as typed.</summary>
        internal static string Unescape(string? text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '\\' && i + 1 < text.Length)
                {
                    char next = text[i + 1];
                    if (next == 'n') { sb.Append('\n'); i++; continue; }
                    if (next == 't') { sb.Append('\t'); i++; continue; }
                    if (next == '\\') { sb.Append('\\'); i++; continue; }
                }
                sb.Append(ch);
            }
            return sb.ToString();
        }

        /// <summary>Short one-line name for menus and the key overview.</summary>
        internal static string DefaultLabel(string? text)
        {
            string flat = Escape(text);
            return flat.Length <= 16 ? flat : flat.Substring(0, 15) + "…";
        }
    }
}
