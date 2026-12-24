using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace JoyGlide
{
    public class ButtonAction
    {
        public string Action { get; set; } = "None"; // KeyPress, ComboPress, MouseLeftClick, MouseRightClick, MouseMiddleClick, MouseScrollDown, MouseScrollUp, ShowOSK, RunProcess, None
        
        // Human-readable key names in JSON config
        [JsonConverter(typeof(StringOrIntConverter))]
        public string VirtualKey { get; set; } = "";

        [JsonConverter(typeof(StringOrIntListConverter))]
        public List<string> VirtualKeys { get; set; } = new();
        
        public bool IsExtended { get; set; }
        public bool Turbo { get; set; } = false; // Key repeat enabled
        public string Label { get; set; } = "";
        
        // Executable running support
        public string Path { get; set; } = "";
        public string Arguments { get; set; } = "";

        // TypeText: the text to type into the focused window. Left out of the
        // JSON for every other action.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Text { get; set; } = null;

        // Optional action triggered when this button is double-tapped (< 400 ms between presses).
        // If null, double-tap behaves the same as single press.
        public ButtonAction? DoubleTapAction { get; set; } = null;

        // Quick-action menu only: when Action is "Submenu", the items shown after
        // choosing this entry. Left out of the JSON for every other action.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<ButtonAction>? Items { get; set; } = null;

        // Runtime parsed values (ignored during JSON serialization)
        [JsonIgnore]
        public ushort ParsedVirtualKey { get; set; }

        [JsonIgnore]
        public List<ushort> ParsedVirtualKeys { get; set; } = new();
    }
}
