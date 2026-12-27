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
        internal static ushort ParseKeyName(string keyName)
        {
            if (string.IsNullOrWhiteSpace(keyName)) return 0;

            // Normalize key name strings
            string normalized = keyName.Trim().ToLowerInvariant();

            switch (normalized)
            {
                case "ctrl":
                case "control":
                    return (ushort)Keys.ControlKey;
                case "lctrl":
                case "leftctrl":
                    return (ushort)Keys.LControlKey;
                case "rctrl":
                case "rightctrl":
                    return (ushort)Keys.RControlKey;
                case "esc":
                case "escape":
                    return (ushort)Keys.Escape;
                case "enter":
                case "return":
                    return (ushort)Keys.Enter;
                case "space":
                case "空格":
                    return (ushort)Keys.Space;
                case "backspace":
                case "back":
                    return (ushort)Keys.Back;
                case "left":
                case "leftarrow":
                    return (ushort)Keys.Left;
                case "right":
                case "rightarrow":
                    return (ushort)Keys.Right;
                case "up":
                case "uparrow":
                    return (ushort)Keys.Up;
                case "down":
                case "downarrow":
                    return (ushort)Keys.Down;
                case "alt":
                case "menu":
                    return (ushort)Keys.Menu;
                case "lalt":
                    return (ushort)Keys.LMenu;
                case "ralt":
                    return (ushort)Keys.RMenu;
                case "shift":
                    return (ushort)Keys.ShiftKey;
                case "lshift":
                    return (ushort)Keys.LShiftKey;
                case "rshift":
                    return (ushort)Keys.RShiftKey;
                case "win":
                case "lwin":
                    return (ushort)Keys.LWin;
                case "rwin":
                    return (ushort)Keys.RWin;
                case "tab":
                    return (ushort)Keys.Tab;
                case "caps":
                case "capslock":
                    return (ushort)Keys.Capital;
                case "delete":
                case "del":
                    return (ushort)Keys.Delete;
                case "insert":
                case "ins":
                    return (ushort)Keys.Insert;
                case "home":
                    return (ushort)Keys.Home;
                case "end":
                    return (ushort)Keys.End;
                case "pageup":
                case "pgup":
                    return (ushort)Keys.PageUp;
                case "pagedown":
                case "pgdn":
                    return (ushort)Keys.PageDown;
            }

            // Fallback directly to the WinForms Keys Enum
            if (Enum.TryParse<Keys>(keyName, true, out var parsedKey))
            {
                return (ushort)parsedKey;
            }

            return 0;
        }

        internal static void ParseConfigurationKeys(AppConfig config)
        {
            // 1. Parse global button mappings
            foreach (var kvp in config.ButtonMappings)
            {
                ParseButtonAction(kvp.Value);
            }

            // 2. Parse app-specific profile mappings
            foreach (var appKvp in config.AppSpecificMappings)
            {
                foreach (var buttonKvp in appKvp.Value)
                {
                    ParseButtonAction(buttonKvp.Value);
                }
            }

            // 3. Parse Layer 2 mappings
            foreach (var kvp in config.Layer2Mappings)
                ParseButtonAction(kvp.Value);
            foreach (var appKvp in config.AppSpecificLayer2Mappings)
                foreach (var btnKvp in appKvp.Value)
                    ParseButtonAction(btnKvp.Value);

            // 4. Parse custom physical button actions
            if (config.LongPressLibraryAction != null)
                ParseButtonAction(config.LongPressLibraryAction);
            if (config.LongPressControlCenterAction != null)
                ParseButtonAction(config.LongPressControlCenterAction);

            // 4. Parse quick action lists
            foreach (var qa in config.QuickActions)
                ParseButtonAction(qa);
            foreach (var appList in config.AppSpecificQuickActions.Values)
                foreach (var qa in appList)
                    ParseButtonAction(qa);

            // 5. Parse Game Mode combination mappings
            if (config.GameModeMappings != null)
            {
                foreach (var mapping in config.GameModeMappings)
                {
                    ushort mask = 0;
                    if (mapping.TriggerButtons != null)
                    {
                        foreach (var btn in mapping.TriggerButtons)
                        {
                            if (XInputButtons.TryGetValue(btn, out var val))
                            {
                                mask |= val;
                            }
                        }
                    }
                    mapping.ParsedTriggerMask = mask;
                    if (mapping.Action != null)
                    {
                        ParseButtonAction(mapping.Action);
                    }
                }
            }

            // 6. Parse stick gesture actions (single-direction)
            foreach (var kvp in config.LeftStickGestures)
                ParseButtonAction(kvp.Value);
            foreach (var kvp in config.RightStickGestures)
                ParseButtonAction(kvp.Value);
            foreach (var appKvp in config.AppSpecificLeftStickGestures)
                foreach (var dirKvp in appKvp.Value)
                    ParseButtonAction(dirKvp.Value);
            foreach (var appKvp in config.AppSpecificRightStickGestures)
                foreach (var dirKvp in appKvp.Value)
                    ParseButtonAction(dirKvp.Value);

            foreach (var cell in config.ShortcutWheel.Values) ParseButtonAction(cell);
            foreach (var app in config.AppSpecificShortcutWheel.Values)
                foreach (var cell in app.Values) ParseButtonAction(cell);

            // 7. Parse stick gesture sequence actions (multi-segment)
            foreach (var seq in config.LeftStickGestureSequences)
                if (seq.Action != null) ParseButtonAction(seq.Action);
            foreach (var seq in config.RightStickGestureSequences)
                if (seq.Action != null) ParseButtonAction(seq.Action);
            foreach (var appKvp in config.AppSpecificLeftStickGestureSequences)
                foreach (var seq in appKvp.Value)
                    if (seq.Action != null) ParseButtonAction(seq.Action);
            foreach (var appKvp in config.AppSpecificRightStickGestureSequences)
                foreach (var seq in appKvp.Value)
                    if (seq.Action != null) ParseButtonAction(seq.Action);
        }

        internal static void ParseButtonAction(ButtonAction action)
        {
            // Parse Key string to VirtualKey
            if (!string.IsNullOrEmpty(action.VirtualKey))
            {
                action.ParsedVirtualKey = ParseKeyName(action.VirtualKey);
            }

            // Parse Keys array to list of VirtualKeys
            action.ParsedVirtualKeys.Clear();
            if (action.VirtualKeys != null)
            {
                foreach (var keyName in action.VirtualKeys)
                {
                    ushort vk = ParseKeyName(keyName);
                    if (vk != 0)
                    {
                        action.ParsedVirtualKeys.Add(vk);
                    }
                }
            }

            // Recursively parse nested double-tap action
            if (action.DoubleTapAction != null)
                ParseButtonAction(action.DoubleTapAction);

            // Quick-action submenus hold further actions.
            if (action.Items != null)
                foreach (var item in action.Items)
                    ParseButtonAction(item);
        }
    }
}
