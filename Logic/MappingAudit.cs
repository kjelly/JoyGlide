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
        private static readonly string[] Layer2Buttons =
        {
            "A", "B", "X", "Y", "RB",
            "DPadUp", "DPadDown", "DPadLeft", "DPadRight",
            "DPadLeftUp", "DPadRightUp", "DPadLeftDown", "DPadRightDown",
        };
        private static readonly Direction[] Dirs =
        {
            Direction.Up, Direction.Down, Direction.Left, Direction.Right,
        };

        /// <summary>Scope keys for a process in precedence order: process, then its groups.</summary>
        public static List<string> ScopeKeys(AppConfig c, string proc)
        {
            var keys = new List<string>();
            if (string.IsNullOrEmpty(proc)) return keys;
            keys.Add(proc);
            if (c.ProcessGroups != null)
                foreach (var kv in c.ProcessGroups)
                    if (kv.Value != null &&
                        kv.Value.Any(m => string.Equals(m, proc, StringComparison.OrdinalIgnoreCase)))
                        keys.Add(kv.Key);
            return keys;
        }

        /// <summary>Normalised comparison signature for an action (null = no-op / unbound).</summary>
        public static string? Signature(ButtonAction? a)
        {
            if (a == null) return null;
            string act = (a.Action ?? "").Trim();
            if (act.Length == 0 || act.Equals("None", StringComparison.OrdinalIgnoreCase)) return null;
            string actl = act.ToLowerInvariant();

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

        private static ButtonAction? ResolveButton(AppConfig c, List<string> ks, string btn)
        {
            foreach (var k in ks)
                if (c.AppSpecificLayer2Mappings.TryGetValue(k, out var d) && d.TryGetValue(btn, out var a))
                    return a;
            return c.Layer2Mappings.TryGetValue(btn, out var g) ? g : null;
        }

        private static ButtonAction? ResolveDir(AppConfig c, List<string> ks, Direction dir, bool left)
        {
            var appMaps = left ? c.AppSpecificLeftStickGestures : c.AppSpecificRightStickGestures;
            foreach (var k in ks)
                if (appMaps.TryGetValue(k, out var d) && d.TryGetValue(dir, out var a))
                    return a;
            var global = left ? c.LeftStickGestures : c.RightStickGestures;
            return global.TryGetValue(dir, out var g) ? g : null;
        }

        private static List<StickGestureSequence> ResolveSeqList(AppConfig c, List<string> ks, bool left)
        {
            var appLists = left ? c.AppSpecificLeftStickGestureSequences
                                : c.AppSpecificRightStickGestureSequences;
            if (appLists != null)
                foreach (var k in ks)
                    if (appLists.TryGetValue(k, out var l) && l != null && l.Count > 0)
                        return l;
            return (left ? c.LeftStickGestureSequences : c.RightStickGestureSequences)
                   ?? new List<StickGestureSequence>();
        }

        /// <summary>
        /// All bindings active at once when <paramref name="proc"/> is focused and
        /// Layer 2 is held, as label → action signature (skips unbound/None).
        /// </summary>
        public static Dictionary<string, string> EffectiveLayer2Signatures(AppConfig c, string proc)
        {
            var ks = ScopeKeys(c, proc);
            var ctx = new Dictionary<string, string>();
            void Put(string label, ButtonAction? a)
            {
                var s = Signature(a);
                if (s != null) ctx[label] = s;
            }
            foreach (var b in Layer2Buttons) Put("btn:" + b, ResolveButton(c, ks, b));
            foreach (var d in Dirs)
            {
                Put("L:" + d, ResolveDir(c, ks, d, true));
                Put("R:" + d, ResolveDir(c, ks, d, false));
            }
            var lseq = ResolveSeqList(c, ks, true);
            for (int i = 0; i < lseq.Count; i++) Put("Lseq:" + i, lseq[i].Action);
            var rseq = ResolveSeqList(c, ks, false);
            for (int i = 0; i < rseq.Count; i++) Put("Rseq:" + i, rseq[i].Action);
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
