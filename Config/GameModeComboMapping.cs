using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace JoyGlide
{
    public class GameModeComboMapping
    {
        public List<string> TriggerButtons { get; set; } = new();
        public ButtonAction Action { get; set; } = new ButtonAction();

        [JsonIgnore]
        public ushort ParsedTriggerMask { get; set; }
    }
}
