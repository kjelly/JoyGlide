using System;
using System.Windows.Forms;
using JoyGlide;
using Xunit;

public class KeyCaptureTests
{
    [Fact]
    public void Format_PutsModifiersFirstInFixedOrder()
    {
        Assert.Equal("Ctrl+Alt+Shift+Win+T",
            KeyCapture.Format(Keys.T | Keys.Shift | Keys.Alt | Keys.Control, win: true));
        Assert.Equal("Ctrl+C", KeyCapture.Format(Keys.C | Keys.Control));
        Assert.Equal("A", KeyCapture.Format(Keys.A));
    }

    [Fact]
    public void Format_UsesFriendlyNames()
    {
        Assert.Equal("Enter", KeyCapture.Format(Keys.Return));
        Assert.Equal("Esc", KeyCapture.Format(Keys.Escape));
        Assert.Equal("Backspace", KeyCapture.Format(Keys.Back));
        Assert.Equal("Alt+F4", KeyCapture.Format(Keys.F4 | Keys.Alt));
        Assert.Equal("Ctrl+PageDown", KeyCapture.Format(Keys.Next | Keys.Control));
        Assert.Equal("D1", KeyCapture.Format(Keys.D1));
    }

    [Fact]
    public void Format_ModifierHeldAlone_ListsOnlyTheModifier()
    {
        Assert.Equal("Ctrl", KeyCapture.Format(Keys.ControlKey | Keys.Control));
        Assert.Equal("Alt", KeyCapture.Format(Keys.Menu | Keys.Alt));
        Assert.Equal("Ctrl+Shift", KeyCapture.Format(Keys.ShiftKey | Keys.Shift | Keys.Control));
        Assert.Equal("", KeyCapture.Format(Keys.None));
    }

    [Fact]
    public void SuggestedAction_DependsOnKeyCount()
    {
        Assert.Equal("KeyPress", KeyCapture.SuggestedAction("F5"));
        Assert.Equal("ComboPress", KeyCapture.SuggestedAction("Ctrl+F5"));
        Assert.Equal("KeyPress", KeyCapture.SuggestedAction(KeyCapture.Format(Keys.Add)));
        Assert.Equal("KeyPress", KeyCapture.SuggestedAction(KeyCapture.Format(Keys.Oemplus)));
    }

    [Fact]
    public void EveryCapturedKeyName_ParsesBackToTheSameKey()
    {
        foreach (Keys key in Enum.GetValues<Keys>())
        {
            int code = (int)key;
            if (code < 8 || code > 0xFE) continue;       // mouse buttons, flags
            string name = KeyCapture.KeyName(key);
            if (name.Length == 0) continue;              // modifiers
            Assert.Equal((ushort)code, Program.ParseKeyName(name));
        }
    }

    [Fact]
    public void CapturedCombo_BuildsAUsableAction()
    {
        var action = new ButtonAction { Action = "ComboPress" };
        action.VirtualKeys = new System.Collections.Generic.List<string>(
            KeyCapture.Format(Keys.D1 | Keys.Control | Keys.Shift, win: true).Split('+'));
        Program.ParseButtonAction(action);
        Assert.Equal(new ushort[] { 0x11, 0x10, 0x5B, 0x31 }, action.ParsedVirtualKeys);
    }
}
