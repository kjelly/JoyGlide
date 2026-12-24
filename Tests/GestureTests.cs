using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using JoyGlide;
using Xunit;

public class GestureTests : IDisposable
{
    private readonly AppConfig _originalConfig;
    private readonly Type _stateType;
    private readonly MethodInfo _updateMethod;
    private readonly TextWriter _originalConsoleOut;

    public GestureTests()
    {
        // Save original configuration and console out
        _originalConfig = Program._config;
        _originalConsoleOut = Console.Out;

        // Get private types and methods via reflection
        _stateType = typeof(Program).GetNestedType("StickGestureState", BindingFlags.NonPublic)
            ?? throw new Exception("StickGestureState nested type not found");
        
        _updateMethod = typeof(Program).GetMethod("UpdateOneGesture", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new Exception("UpdateOneGesture method not found");

        // Initialize a clean configuration for tests
        Program._config = new AppConfig
        {
            EnableStickGestures = true,
            GestureStartThreshold = 20000,
            GestureReleaseThreshold = 12000
        };
    }

    public void Dispose()
    {
        // Restore original configuration and console out
        Program._config = _originalConfig;
        Console.SetOut(_originalConsoleOut);
    }

    private object CreateGestureState()
    {
        return Activator.CreateInstance(_stateType)
            ?? throw new Exception("Failed to instantiate StickGestureState");
    }

    private void InvokeUpdate(object state, short rawX, short rawY)
    {
        // UpdateOneGesture(StickGestureState st, short rawX, short rawY, int driftX, int driftY, Stick.Left)
        _updateMethod.Invoke(null, new object[] { state, rawX, rawY, 0, 0, 0 /* Stick.Left */ });
    }

    [Fact]
    public void TestDiagonalPush_UpLeft_TriggersDiagonalAction()
    {
        // Configure diagonal gesture Up-Left (represented as Up then Left sequence)
        var upLeftAction = new ButtonAction { Action = "KeyPress", VirtualKey = "A", Label = "UpLeftAction" };
        var leftAction = new ButtonAction { Action = "KeyPress", VirtualKey = "B", Label = "LeftAction" };
        var upAction = new ButtonAction { Action = "KeyPress", VirtualKey = "C", Label = "UpAction" };

        Program._config.LeftStickGestureSequences.Add(new StickGestureSequence
        {
            Sequence = new List<Direction> { Direction.Up, Direction.Left },
            Action = upLeftAction
        });
        Program._config.LeftStickGestures[Direction.Left] = leftAction;
        Program._config.LeftStickGestures[Direction.Up] = upAction;

        var state = CreateGestureState();

        // 1. Simulate pushing the stick to Up-Left diagonal
        // raw values range from -32768 to 32767
        // Let's push to rawX = -25000 (left) and rawY = 25000 (up)
        InvokeUpdate(state, -25000, 25000);

        // Verify state is Active and peak is recorded correctly
        var phaseField = _stateType.GetField("Phase", BindingFlags.Public | BindingFlags.Instance);
        var peakNxField = _stateType.GetField("PeakNx", BindingFlags.Public | BindingFlags.Instance);
        var peakNyField = _stateType.GetField("PeakNy", BindingFlags.Public | BindingFlags.Instance);

        Assert.NotNull(phaseField);
        Assert.NotNull(peakNxField);
        Assert.NotNull(peakNyField);

        Assert.Equal(1 /* GesturePhase.Active */, (int)phaseField.GetValue(state)!);
        float peakNx = (float)peakNxField.GetValue(state)!;
        float peakNy = (float)peakNyField.GetValue(state)!;

        Assert.True(peakNx < -0.30f, $"Expected PeakNx < -0.30, got {peakNx}");
        Assert.True(peakNy > 0.30f, $"Expected PeakNy > 0.30, got {peakNy}");

        // 2. Capture log during release to verify correct action is committed
        using var sw = new StringWriter();
        Console.SetOut(sw);

        InvokeUpdate(state, 0, 0); // Release to center

        string logOutput = sw.ToString();
        Assert.Contains("committed seq=[↑ ←] -> KeyPress (UpLeftAction)", logOutput);
    }

    [Fact]
    public void TestCardinalPush_Left_TriggersLeftAction()
    {
        var leftAction = new ButtonAction { Action = "KeyPress", VirtualKey = "B", Label = "LeftAction" };
        Program._config.LeftStickGestures[Direction.Left] = leftAction;

        var state = CreateGestureState();

        // Push straight Left
        InvokeUpdate(state, -30000, 0);

        // Release to center
        using var sw = new StringWriter();
        Console.SetOut(sw);

        InvokeUpdate(state, 0, 0);

        string logOutput = sw.ToString();
        Assert.Contains("committed seq=[←] -> KeyPress (LeftAction)", logOutput);
    }

    [Fact]
    public void TestDiagonalPush_NoDiagonalConfig_FallsBackToCardinal()
    {
        var leftAction = new ButtonAction { Action = "KeyPress", VirtualKey = "B", Label = "LeftAction" };
        var upAction = new ButtonAction { Action = "KeyPress", VirtualKey = "C", Label = "UpAction" };
        
        Program._config.LeftStickGestures[Direction.Left] = leftAction;
        Program._config.LeftStickGestures[Direction.Up] = upAction;

        var state = CreateGestureState();

        // Push diagonally Up-Left (but slightly more Left so Left is dominant)
        InvokeUpdate(state, -28000, 24000);

        // Release to center
        using var sw = new StringWriter();
        Console.SetOut(sw);

        InvokeUpdate(state, 0, 0);

        string logOutput = sw.ToString();
        Assert.Contains("committed seq=[←] -> KeyPress (LeftAction)", logOutput);
    }

    [Fact]
    public void TestGesturePreview_UpLeft_ResolvesPreviewAction()
    {
        var upLeftAction = new ButtonAction { Action = "KeyPress", VirtualKey = "A", Label = "UpLeftAction" };
        Program._config.LeftStickGestureSequences.Add(new StickGestureSequence
        {
            Sequence = new List<Direction> { Direction.Up, Direction.Left },
            Action = upLeftAction
        });

        var state = CreateGestureState();

        // Push diagonally Up-Left
        InvokeUpdate(state, -25000, 25000);

        // Call ResolveActionForStroke via reflection
        var resolveMethod = typeof(Program).GetMethod("ResolveActionForStroke", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(resolveMethod);

        var args = new object[] { state, 0 /* Stick.Left */, "" };
        var resolvedAction = (ButtonAction?)resolveMethod.Invoke(null, args);
        string seqLabel = (string)args[2]!;

        Assert.NotNull(resolvedAction);
        Assert.Equal("UpLeftAction", resolvedAction.Label);
        Assert.Equal("↑ ←", seqLabel);
    }

    [Fact]
    public void TestSequenceGesture_LeftThenUp_TriggersLeftUpAction()
    {
        var upLeftAction = new ButtonAction { Action = "KeyPress", VirtualKey = "A", Label = "UpLeftAction" };
        var leftUpAction = new ButtonAction { Action = "KeyPress", VirtualKey = "B", Label = "LeftUpAction" };

        Program._config.LeftStickGestureSequences.Add(new StickGestureSequence
        {
            Sequence = new List<Direction> { Direction.Up, Direction.Left },
            Action = upLeftAction
        });
        Program._config.LeftStickGestureSequences.Add(new StickGestureSequence
        {
            Sequence = new List<Direction> { Direction.Left, Direction.Up },
            Action = leftUpAction
        });

        var state = CreateGestureState();

        // 1. Move Left first
        InvokeUpdate(state, -25000, 0);

        // 2. Move Up second
        InvokeUpdate(state, 0, 25000);

        // 3. Release to center
        using var sw = new StringWriter();
        Console.SetOut(sw);

        InvokeUpdate(state, 0, 0);

        string logOutput = sw.ToString();
        Assert.Contains("committed seq=[← ↑] -> KeyPress (LeftUpAction)", logOutput);
    }

    private void InvokeRight(object state, short rawX, short rawY)
    {
        _updateMethod.Invoke(null, new object[] { state, rawX, rawY, 0, 0, 1 /* Stick.Right */ });
    }

    private string CommitRight(object state)
    {
        using var sw = new StringWriter();
        Console.SetOut(sw);
        InvokeRight(state, 0, 0);
        return sw.ToString();
    }

    private static void BindRight(string label, params Direction[] sequence)
    {
        Program._config.RightStickGestureSequences.Add(new StickGestureSequence
        {
            Sequence = new List<Direction>(sequence),
            Action = new ButtonAction { Action = "KeyPress", VirtualKey = "A", Label = label }
        });
    }

    [Fact]
    public void TestSequenceGesture_RollThroughCorner_KeepsDrawingOrder()
    {
        BindRight("DownRightAction", Direction.Down, Direction.Right);
        BindRight("RightDownAction", Direction.Right, Direction.Down);

        var state = CreateGestureState();

        // Roll Right -> Down along the rim; the corner is the point of peak deflection.
        InvokeRight(state, 30000, 0);
        InvokeRight(state, 30000, -30000);
        InvokeRight(state, 0, -30000);

        Assert.Contains("committed seq=[→ ↓] -> KeyPress (RightDownAction)", CommitRight(state));
    }

    [Fact]
    public void TestDiagonalPush_BoundaryJitter_StaysDiagonal()
    {
        BindRight("DownRightAction", Direction.Down, Direction.Right);
        BindRight("RightDownAction", Direction.Right, Direction.Down);

        var state = CreateGestureState();

        // A straight push to the bottom-right that wobbles around 45°.
        InvokeRight(state, 26000, -25000);
        InvokeRight(state, 25000, -26000);
        InvokeRight(state, 26000, -25000);

        Assert.Contains("-> KeyPress (DownRightAction)", CommitRight(state));
    }

    [Fact]
    public void TestSequenceGesture_Reversal_CrossesCentreWithoutCommitting()
    {
        BindRight("UpDownAction", Direction.Up, Direction.Down);
        Program._config.RightStickGestures[Direction.Up] =
            new ButtonAction { Action = "KeyPress", VirtualKey = "B", Label = "UpAction" };

        var state = CreateGestureState();

        InvokeRight(state, 0, 30000);
        InvokeRight(state, 0, 0);       // passing through the centre
        InvokeRight(state, 0, -30000);

        Assert.Contains("committed seq=[↑ ↓] -> KeyPress (UpDownAction)", CommitRight(state));
    }

    [Fact]
    public void TestSingleStroke_ReversalBound_StillCommitsAfterDwell()
    {
        BindRight("UpDownAction", Direction.Up, Direction.Down);
        Program._config.RightStickGestures[Direction.Up] =
            new ButtonAction { Action = "KeyPress", VirtualKey = "B", Label = "UpAction" };

        var state = CreateGestureState();

        InvokeRight(state, 0, 30000);
        InvokeRight(state, 0, 0);
        Program._config.GestureReversalDwellMs = 60;
        System.Threading.Thread.Sleep(100);

        Assert.Contains("committed seq=[↑] -> KeyPress (UpAction)", CommitRight(state));
    }

    [Fact]
    public void TestSpringBackOvershoot_DoesNotAddSegment()
    {
        Program._config.RightStickGestures[Direction.Right] =
            new ButtonAction { Action = "KeyPress", VirtualKey = "B", Label = "RightAction" };

        var state = CreateGestureState();

        InvokeRight(state, 30000, 0);
        InvokeRight(state, -13000, 0);  // released: the stick overshoots past the centre

        Assert.Contains("committed seq=[→] -> KeyPress (RightAction)", CommitRight(state));
    }

    [Fact]
    public void TestSequenceGesture_Hysteresis_TransitionWithoutPrematureCommit()
    {
        var rightDownAction = new ButtonAction { Action = "KeyPress", VirtualKey = "S", Label = "RightDownAction" };
        Program._config.RightStickGestureSequences.Add(new StickGestureSequence
        {
            Sequence = new List<Direction> { Direction.Right, Direction.Down },
            Action = rightDownAction
        });

        var state = CreateGestureState();

        // 1. Push Right (RightStick = 1)
        _updateMethod.Invoke(null, new object[] { state, (short)25000, (short)0, 0, 0, 1 /* Stick.Right */ });

        // 2. Dip into low magnitude for 2 ticks (e.g. mag = 9000 < releaseTh 12000) during turn
        _updateMethod.Invoke(null, new object[] { state, (short)9000, (short)0, 0, 0, 1 /* Stick.Right */ });
        _updateMethod.Invoke(null, new object[] { state, (short)9000, (short)0, 0, 0, 1 /* Stick.Right */ });

        // 3. Complete turn to Down (mag = 25000)
        _updateMethod.Invoke(null, new object[] { state, (short)0, (short)-25000, 0, 0, 1 /* Stick.Right */ });

        // 4. Release to center
        using var sw = new StringWriter();
        Console.SetOut(sw);

        _updateMethod.Invoke(null, new object[] { state, (short)0, (short)0, 0, 0, 1 /* Stick.Right */ });

        string logOutput = sw.ToString();
        Assert.Contains("committed seq=[→ ↓] -> KeyPress (RightDownAction)", logOutput);
    }
}
