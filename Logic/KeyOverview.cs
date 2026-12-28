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
    /// been applied by the same resolver used during input processing.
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

        private static readonly Direction[] Directions =
            { Direction.Up, Direction.Down, Direction.Left, Direction.Right };

        internal static List<KeyOverviewSection> Build(AppConfig config, string? process)
        {
            var resolver = new MappingResolver(config, process);
            var sections = new List<KeyOverviewSection>();

            var buttons = new KeyOverviewSection("按鍵");
            buttons.Items.Add(new("左搖桿", LeftStickLabel(config), false));
            buttons.Items.Add(new("右搖桿", "滑鼠游標", false));
            foreach (string b in Buttons)
                Add(buttons, KeyName(b), resolver.Button(b));
            sections.Add(buttons);

            var dpad = new KeyOverviewSection("十字鍵");
            foreach (string b in MappingResolver.DPad)
                Add(dpad, KeyName(b), resolver.Button(b));
            AddIfAny(sections, dpad);

            var layer2 = new KeyOverviewSection("按住 LB");
            foreach (string b in MappingResolver.Layer2Buttons)
                Add(layer2, KeyName(b), resolver.Button(b, layer2: true, fallback: false));
            AddIfAny(sections, layer2);

            if (config.EnableLetterWheel)
            {
                var wheel = new KeyOverviewSection("按住 LB＋左搖桿");
                wheel.Items.Add(new("推向 8 方向", "字母輪：Y/X/B/A 輸入該方向的字", false));
                wheel.Items.Add(new("RB", "數字與符號", false));
                wheel.Items.Add(new("RT", "大寫", false));
                wheel.Items.Add(new("置中", "Y 空白 · X 退格 · B Esc · A Enter", false));
                sections.Add(wheel);
            }
            if (config.EnableShortcutWheel)
            {
                var wheel = new KeyOverviewSection("按住 LB＋右搖桿，再按十字鍵");
                // One row per direction keeps the sheet within the overlay.
                for (int page = 0; page < ShortcutWheel.PageCount; page++)
                for (int s = -1; s < ShortcutWheel.Sectors.Length; s++)
                {
                    bool rb = page == 1;
                    var cells = new List<string>();
                    bool fromApp = false;
                    for (int p = 0; p < ShortcutWheel.PadCount; p++)
                    {
                        var found = resolver.Wheel(s, p, rb);
                        string label = ShortcutWheel.ShortLabel(found.action);
                        if (label.Length == 0) continue;
                        cells.Add(PadArrows[p] + label);
                        fromApp |= found.appSpecific;
                    }
                    if (cells.Count > 0)
                        wheel.Items.Add(new((rb ? "RB " : "") + (s < 0 ? "置中" : "推 " + SectorArrows[s]) +
                                            (resolver.WheelTitle(s, rb) is { Length: > 0 } title ? " " + title : ""),
                            string.Join("　", cells), fromApp));
                }
                AddIfAny(sections, wheel);
            }
            if (config.EnableStickGestures)
            {
                if (!config.EnableLetterWheel)
                    AddIfAny(sections, Gestures("按住 LB＋左搖桿", resolver, left: true));
                if (!config.EnableShortcutWheel)
                    AddIfAny(sections, Gestures("按住 LB＋右搖桿", resolver, left: false));
            }
            return sections;
        }

        private static readonly string[] SectorArrows = { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖" };
        private static readonly string[] PadArrows = { "↑", "←", "→", "↓", "↖", "↗", "↙", "↘" };

        private static KeyOverviewSection Gestures(string title, MappingResolver resolver, bool left)
        {
            var section = new KeyOverviewSection(title);
            foreach (Direction d in Directions)
                Add(section, Arrow(d), resolver.Gesture(d, left));

            foreach (var (seq, fromApp) in resolver.Sequences(left))
            {
                var arrows = new StringBuilder();
                foreach (Direction d in seq.Sequence) arrows.Append(Arrow(d));
                Add(section, arrows.ToString(), (seq.Action, fromApp));
            }
            return section;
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
