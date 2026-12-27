using System;
using System.Collections.Generic;
using System.Linq;

namespace JoyGlide
{
    /// <summary>
    /// Pure helpers for auditing a configuration: resolving a process to its
    /// scope keys (process → groups → global) and finding duplicate key bindings
    /// within the simultaneously-active Layer 2 context (face/DPad buttons +
    /// stick gestures + gesture sequences).  Used by unit tests as a regression
    /// guard, and available for a future startup self-check.
    /// </summary>
    public static class MappingAudit
    {
        private static readonly Direction[] Dirs =
        {
            Direction.Up, Direction.Down, Direction.Left, Direction.Right,
        };

        /// <summary>Scope keys for a process in precedence order: process, then its groups.</summary>
        public static List<string> ScopeKeys(AppConfig c, string proc) => MappingResolver.ScopeKeys(c, proc);

        /// <summary>Normalised comparison signature for an action (null = no-op / unbound).</summary>
        public static string? Signature(ButtonAction? a)
        {
            if (a == null) return null;
            string act = (a.Action ?? "").Trim();
            if (act.Length == 0 || act.Equals("None", StringComparison.OrdinalIgnoreCase)) return null;
            string actl = act.ToLowerInvariant();
            if (actl == "tmuxcommand")
                return $"ctrl+b → {Program.ParseKeyName(a.VirtualKey)}";

            var keys = new List<string>();
            if (a.VirtualKeys != null && a.VirtualKeys.Count > 0) keys.AddRange(a.VirtualKeys);
            else if (!string.IsNullOrEmpty(a.VirtualKey)) keys.Add(a.VirtualKey);
            keys = keys.Where(k => !string.IsNullOrWhiteSpace(k))
                       .Select(k => k.Trim().ToLowerInvariant()).ToList();

            if ((actl == "combopress" || actl == "keypress") && keys.Count > 0)
                return string.Join("+", keys);
            if (actl == "runprocess")
                return "run:" + (a.Path ?? "").ToLowerInvariant();
            return actl;
        }

        /// <summary>
        /// All bindings active at once when <paramref name="proc"/> is focused and
        /// Layer 2 is held, as label → action signature (skips unbound/None).
        /// </summary>
        public static Dictionary<string, string> EffectiveLayer2Signatures(AppConfig c, string proc)
        {
            var resolver = new MappingResolver(c, proc);
            var ctx = new Dictionary<string, string>();
            void Put(string label, ButtonAction? a)
            {
                var s = Signature(a);
                if (s != null) ctx[label] = s;
            }
            foreach (var b in MappingResolver.Layer2Buttons)
                Put("btn:" + b, resolver.Button(b, layer2: true).action);
            // The wheels take their sticks: the gestures drawn there cannot fire.
            bool leftGestures = !c.EnableLetterWheel;
            bool rightGestures = !c.EnableShortcutWheel;
            if (!rightGestures)
                for (int page = 0; page < ShortcutWheel.PageCount; page++)
                    for (int s = -1; s < ShortcutWheel.Sectors.Length; s++)
                        for (int p = 0; p < ShortcutWheel.PadCount; p++)
                            Put("wheel:" + ShortcutWheel.Key(s, p, page == 1), resolver.Wheel(s, p, page == 1).action);
            if (!c.EnableStickGestures) return ctx;
            foreach (var d in Dirs)
            {
                if (leftGestures) Put("L:" + d, resolver.Gesture(d, true).action);
                if (rightGestures) Put("R:" + d, resolver.Gesture(d, false).action);
            }
            int index = 0;
            if (leftGestures)
                foreach (var (entry, _) in resolver.Sequences(true)) Put("Lseq:" + index++, entry.Action);
            index = 0;
            if (rightGestures)
                foreach (var (entry, _) in resolver.Sequences(false)) Put("Rseq:" + index++, entry.Action);
            return ctx;
        }

        /// <summary>
        /// Duplicate combos in <paramref name="proc"/>'s Layer 2 context:
        /// signature → the 2+ inputs that produce it.  Empty = no conflicts.
        /// </summary>
        public static Dictionary<string, List<string>> FindDuplicates(AppConfig c, string proc)
        {
            var bySig = new Dictionary<string, List<string>>();
            foreach (var kv in EffectiveLayer2Signatures(c, proc))
            {
                if (!bySig.TryGetValue(kv.Value, out var list)) { list = new(); bySig[kv.Value] = list; }
                list.Add(kv.Key);
            }
            return bySig.Where(kv => kv.Value.Count > 1)
                        .ToDictionary(kv => kv.Key, kv => kv.Value);
        }
    }
}
