using System;
using System.Collections.Generic;
using System.Text;

namespace JoyGlide
{
    /// <summary>One line of the overview: a control and what it does.</summary>
    /// <param name="AppSpecific">True when the mapping comes from an override for the focused program or its group.</param>
    internal readonly record struct KeyOverviewItem(string Key, string Label, bool AppSpecific);

    internal sealed class KeyOverviewSection
    {
        public string Title { get; }
        public List<KeyOverviewItem> Items { get; } = new();
        public KeyOverviewSection(string title) => Title = title;
    }

    /// <summary>
    /// Builds the "按鍵一覽" cheat sheet: every mapping that is actually in
    /// effect for one program, after the app-specific and group overrides have
    /// been applied. The lookup order mirrors Program.GetActiveMapping and
    /// Program.LookupGestureAction: process name, then its groups, then global.
    /// </summary>
    internal static class KeyOverview
    {
        internal const string ActionName = "ShowKeyOverview";

        /// <summary>
        /// Whether focus on <paramref name="process"/> is just the desktop shell
        /// or JoyGlide's own tray menu rather than a program the user works in.
        /// Opening the sheet from the tray must describe the program used before
        /// the click, and passing through the taskbar must not close the sheet.
        /// </summary>
        internal static bool IsShellProcess(string? process)
        {
            if (string.IsNullOrWhiteSpace(process)) return true;
            switch (process.Trim().ToLowerInvariant())
            {
                case "explorer":
                case "joyglide":
                case "shellexperiencehost":
                case "startmenuexperiencehost":
                case "searchhost":
                    return true;
                default:
                    return false;
            }
        }

        private static readonly string[] Buttons =
            { "A", "B", "X", "Y", "LB", "RB", "LT", "RT", "Back", "Start", "LStickClick", "RStickClick" };

        private static readonly string[] DPad =
        {
            "DPadUp", "DPadDown", "DPadLeft", "DPadRight",
            "DPadLeftUp", "DPadRightUp", "DPadLeftDown", "DPadRightDown",
        };

        // Buttons that can carry a Layer 2 mapping (Program._layer2Eligible).
        private static readonly string[] Layer2Buttons = { "A", "B", "X", "Y", "RB", "Start" };

        private static readonly Direction[] Directions =
            { Direction.Up, Direction.Down, Direction.Left, Direction.Right };

        /// <summary>The process name first, then every process group it belongs to.</summary>
        internal static List<string> ScopeKeys(AppConfig config, string? process)
        {
            var keys = new List<string>();
            if (string.IsNullOrEmpty(process)) return keys;
            keys.Add(process);
            if (config.ProcessGroups == null) return keys;
            foreach (var group in config.ProcessGroups)
            {
                if (group.Value == null) continue;
                foreach (string member in group.Value)
                    if (string.Equals(member, process, StringComparison.OrdinalIgnoreCase))
                    {
                        keys.Add(group.Key);
                        break;
                    }
            }
            return keys;
        }

        internal static List<KeyOverviewSection> Build(AppConfig config, string? process)
        {
            var scope = ScopeKeys(config, process);
            var sections = new List<KeyOverviewSection>();

            var buttons = new KeyOverviewSection("按鍵");
            buttons.Items.Add(new("左搖桿", LeftStickLabel(config), false));
            buttons.Items.Add(new("右搖桿", "滑鼠游標", false));
            foreach (string b in Buttons)
                Add(buttons, KeyName(b), Lookup(b, scope, config.AppSpecificMappings, config.ButtonMappings));
            sections.Add(buttons);

            var dpad = new KeyOverviewSection("十字鍵");
            foreach (string b in DPad)
                Add(dpad, KeyName(b), Lookup(b, scope, config.AppSpecificMappings, config.ButtonMappings));
            AddIfAny(sections, dpad);

            var layer2 = new KeyOverviewSection("按住 LB");
            foreach (string b in Layer2Buttons)
                Add(layer2, KeyName(b), Lookup(b, scope, config.AppSpecificLayer2Mappings, config.Layer2Mappings));
            foreach (string b in DPad)
                Add(layer2, KeyName(b), Lookup(b, scope, config.AppSpecificLayer2Mappings, config.Layer2Mappings));
            AddIfAny(sections, layer2);

            if (config.EnableStickGestures)
            {
                AddIfAny(sections, Gestures("按住 LB＋左搖桿", scope, config.AppSpecificLeftStickGestures,
                    config.LeftStickGestures, config.AppSpecificLeftStickGestureSequences, config.LeftStickGestureSequences));
                AddIfAny(sections, Gestures("按住 LB＋右搖桿", scope, config.AppSpecificRightStickGestures,
                    config.RightStickGestures, config.AppSpecificRightStickGestureSequences, config.RightStickGestureSequences));
            }
            return sections;
        }

        private static KeyOverviewSection Gestures(string title, List<string> scope,
            Dictionary<string, Dictionary<Direction, ButtonAction>>? appSingles,
            Dictionary<Direction, ButtonAction>? singles,
            Dictionary<string, List<StickGestureSequence>>? appSequences,
            List<StickGestureSequence>? sequences)
        {
            var section = new KeyOverviewSection(title);
            foreach (Direction d in Directions)
                Add(section, Arrow(d), Lookup(d, scope, appSingles, singles));

            foreach (var (seq, fromApp) in EffectiveSequences(scope, appSequences, sequences))
            {
                var arrows = new StringBuilder();
                foreach (Direction d in seq.Sequence) arrows.Append(Arrow(d));
                Add(section, arrows.ToString(), (seq.Action, fromApp));
            }
            return section;
        }

        /// <summary>
        /// The multi-stroke gestures in effect, as Program.LookupGestureSequence
        /// resolves them: a program's (then its groups') binding for a sequence
        /// wins, and every global sequence it does not rebind still applies.
        /// </summary>
        internal static List<(StickGestureSequence sequence, bool appSpecific)> EffectiveSequences(
            List<string> scope, Dictionary<string, List<StickGestureSequence>>? appSequences,
            List<StickGestureSequence>? sequences)
        {
            var result = new List<(StickGestureSequence, bool)>();
            var seen = new HashSet<string>();

            void AddAll(List<StickGestureSequence>? list, bool fromApp)
            {
                if (list == null) return;
                foreach (var seq in list)
                {
                    if (seq?.Action == null || seq.Sequence == null || seq.Sequence.Count == 0) continue;
                    if (seen.Add(string.Join(",", seq.Sequence))) result.Add((seq, fromApp));
                }
            }

            if (appSequences != null)
                foreach (string key in scope)
                    if (appSequences.TryGetValue(key, out var app)) AddAll(app, true);
            AddAll(sequences, false);
            return result;
        }

        private static (ButtonAction? action, bool appSpecific) Lookup<TKey>(TKey name, List<string> scope,
            Dictionary<string, Dictionary<TKey, ButtonAction>>? appMaps, Dictionary<TKey, ButtonAction>? global)
            where TKey : notnull
        {
            if (appMaps != null)
                foreach (string key in scope)
                    if (appMaps.TryGetValue(key, out var map) && map != null && map.TryGetValue(name, out var a))
                        return (a, true);
            return global != null && global.TryGetValue(name, out var g) ? (g, false) : (null, false);
        }

        private static void Add(KeyOverviewSection section, string key, (ButtonAction? action, bool appSpecific) found)
        {
            string label = Describe(found.action);
            if (label.Length > 0) section.Items.Add(new(key, label, found.appSpecific));
        }

        private static void AddIfAny(List<KeyOverviewSection> sections, KeyOverviewSection section)
        {
            if (section.Items.Count > 0) sections.Add(section);
        }

        /// <summary>Text for an action; empty when the control does nothing.</summary>
        internal static string Describe(ButtonAction? action)
        {
            if (action == null || string.IsNullOrEmpty(action.Action) ||
                action.Action.Equals("None", StringComparison.OrdinalIgnoreCase))
                return "";
            if (!string.IsNullOrWhiteSpace(action.Label)) return action.Label;
            if (action.Action.Equals("KeyPress", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(action.VirtualKey))
                return action.VirtualKey;
            if (action.Action.Equals("ComboPress", StringComparison.OrdinalIgnoreCase) &&
                action.VirtualKeys is { Count: > 0 })
                return string.Join("+", action.VirtualKeys);
            return action.Action;
        }

        private static string LeftStickLabel(AppConfig config)
        {
            if (!config.EnableLeftStickMapping) return "未使用";
            return string.Equals(config.KeyMode, "WASD", StringComparison.OrdinalIgnoreCase) ? "WASD" : "方向鍵";
        }

        internal static string KeyName(string button) => button switch
        {
            "LStickClick" => "L3",
            "RStickClick" => "R3",
            "DPadUp" => "↑",
            "DPadDown" => "↓",
            "DPadLeft" => "←",
            "DPadRight" => "→",
            "DPadLeftUp" => "↖",
            "DPadRightUp" => "↗",
            "DPadLeftDown" => "↙",
            "DPadRightDown" => "↘",
            _ => button,
        };

        private static string Arrow(Direction d) => d switch
        {
            Direction.Up => "↑",
            Direction.Down => "↓",
            Direction.Left => "←",
            Direction.Right => "→",
            _ => "·",
        };
    }
}
