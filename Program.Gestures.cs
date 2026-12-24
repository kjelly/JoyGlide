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
        /// <summary>
        /// Returns the dominant 4-way direction for a normalised (X, Y) stick
        /// vector, or Direction.None if the vector is inside the deadzone.
        /// Uses 45簞-based sectors (4 cardinals).
        /// </summary>
        private static Direction GetDominantGestureDirection(double nx, double ny)
        {
            if (Math.Abs(nx) >= Math.Abs(ny))
            {
                if (nx > 0.30) return Direction.Right;
                if (nx < -0.30) return Direction.Left;
                return Direction.None;
            }
            else
            {
                if (ny > 0.30) return Direction.Up;
                if (ny < -0.30) return Direction.Down;
                return Direction.None;
            }
        }

        /// <summary>
        /// Look up the ButtonAction bound to <paramref name="dir"/> for
        /// <paramref name="stick"/> in the active app, falling back to the
        /// global gesture map when no app-specific override exists.
        /// </summary>
        private static ButtonAction? LookupGestureAction(
            StickGestureOverlay.Stick stick, Direction dir)
        {
            if (dir == Direction.None) return null;

            string activeProcess = GetActiveProcessName().ToLower();
            Dictionary<Direction, ButtonAction> map;
            Dictionary<string, Dictionary<Direction, ButtonAction>>? appMaps;

            if (stick == StickGestureOverlay.Stick.Left)
            {
                map = _config.LeftStickGestures;
                appMaps = _config.AppSpecificLeftStickGestures;
            }
            else
            {
                map = _config.RightStickGestures;
                appMaps = _config.AppSpecificRightStickGestures;
            }

            if (appMaps != null)
                foreach (var key in GetScopeKeys(activeProcess))
                    if (appMaps.TryGetValue(key, out var appMap) &&
                        appMap.TryGetValue(dir, out var appAction))
                        return appAction;

            if (map != null && map.TryGetValue(dir, out var action))
                return action;

            return null;
        }

        /// <summary>
        /// Look up the ButtonAction bound to an ordered direction <paramref name="seq"/>
        /// for <paramref name="stick"/>, preferring an app-specific binding over the
        /// global one.  Returns null if no sequence matches exactly.
        /// </summary>
        private static ButtonAction? LookupGestureSequenceAction(
            StickGestureOverlay.Stick stick, List<Direction> seq)
        {
            if (seq == null || seq.Count == 0) return null;

            string activeProcess = GetActiveProcessName().ToLower();
            List<StickGestureSequence> list;
            Dictionary<string, List<StickGestureSequence>>? appLists;

            if (stick == StickGestureOverlay.Stick.Left)
            {
                list = _config.LeftStickGestureSequences;
                appLists = _config.AppSpecificLeftStickGestureSequences;
            }
            else
            {
                list = _config.RightStickGestureSequences;
                appLists = _config.AppSpecificRightStickGestureSequences;
            }

            if (appLists != null)
                foreach (var key in GetScopeKeys(activeProcess))
                    if (appLists.TryGetValue(key, out var appList))
                    {
                        var appAction = MatchSequence(appList, seq);
                        if (appAction != null) return appAction;
                    }

            return MatchSequence(list, seq);
        }

        /// <summary>Return the action whose Sequence equals <paramref name="seq"/> exactly, or null.</summary>
        private static ButtonAction? MatchSequence(List<StickGestureSequence>? list, List<Direction> seq)
        {
            if (list == null) return null;
            foreach (var binding in list)
            {
                if (binding?.Sequence == null || binding.Action == null) continue;
                if (binding.Sequence.Count != seq.Count) continue;
                bool same = true;
                for (int i = 0; i < seq.Count; i++)
                {
                    if (binding.Sequence[i] != seq[i]) { same = false; break; }
                }
                if (same) return binding.Action;
            }
            return null;
        }

        /// <summary>Single-glyph arrow for a cardinal direction (used in logs / labels).</summary>
        private static string GestureArrow(Direction d) => d switch
        {
            Direction.Up => "↑",
            Direction.Down => "↓",
            Direction.Left => "←",
            Direction.Right => "→",
            _ => "·",
        };

        /// <summary>
        /// Per-tick update for one stick's gesture state machine.
        /// </summary>
        private static void UpdateOneGesture(
            StickGestureState st,
            short rawX, short rawY,
            int driftX, int driftY,
            StickGestureOverlay.Stick which)
        {
            double dx = Math.Clamp(rawX - driftX, -32767, 32767);
            double dy = Math.Clamp(rawY - driftY, -32767, 32767);
            double mag = Math.Sqrt(dx * dx + dy * dy);
            const int baseDeadzone = 8000;
            if (mag < baseDeadzone)
            {
                st.ReleaseGate.Reset();
                if (st.Phase == GesturePhase.Active)
                {
                    CommitGestureStroke(st, which);
                }
                st.Phase = GesturePhase.Idle;
                st.CurrentDir = Direction.None;
                st.PrevDir = Direction.None;
                st.LastNx = 0f;
                st.LastNy = 0f;
                PushOverlayStrokeUpdate(which, 0f, 0f, Direction.None);
                return;
            }

            double scale = mag > 0 ? Math.Min(1.0, mag / 32767.0) : 0.0;
            double nx = dx / mag * scale;
            double ny = dy / mag * scale;
            st.LastNx = (float)nx;
            st.LastNy = (float)ny;

            Direction dir = GetDominantGestureDirection(nx, ny);
            st.CurrentDir = dir;

            double startTh = _config.GestureStartThreshold;
            double releaseTh = _config.GestureReleaseThreshold;

            switch (st.Phase)
            {
                case GesturePhase.Idle:
                    st.ReleaseGate.Reset();
                    if (mag >= startTh && dir != Direction.None)
                    {
                        st.Phase = GesturePhase.Active;
                        st.PrevDir = dir;
                        st.Sequence.Clear();
                        st.Sequence.Add(dir);
                        if (_config.HapticGestureStroke)
                        {
                            TriggerHapticRumble(25000, 25000, 30);
                        }
                        st.PeakMag = mag;
                        st.PeakNx = (float)nx;
                        st.PeakNy = (float)ny;
                        _uiSyncContext?.Post(_ =>
                        {
                            try { _stickGestureOverlay?.AppendSegment(which, dir); }
                            catch (Exception ex) { Log($"[Gesture] AppendSegment error: {ex.Message}"); }
                        }, null);
                    }
                    break;

                case GesturePhase.Active:
                    if (st.ReleaseGate.ShouldCommit(mag, baseDeadzone, releaseTh, Environment.TickCount64))
                    {
                        CommitGestureStroke(st, which);
                        st.Phase = GesturePhase.Idle;
                        st.CurrentDir = Direction.None;
                        st.PrevDir = Direction.None;
                        PushOverlayStrokeUpdate(which, 0f, 0f, Direction.None);
                        return;
                    }

                    if (mag > st.PeakMag)
                    {
                        st.PeakMag = mag;
                        st.PeakNx = (float)nx;
                        st.PeakNy = (float)ny;
                    }

                    if (dir != Direction.None && dir != st.PrevDir)
                    {
                        st.PrevDir = dir;
                        st.Sequence.Add(dir);
                        if (_config.HapticGestureStroke)
                        {
                            TriggerHapticRumble(25000, 25000, 30);
                        }
                        _uiSyncContext?.Post(_ =>
                        {
                            try { _stickGestureOverlay?.AppendSegment(which, dir); }
                            catch (Exception ex) { Log($"[Gesture] AppendSegment error: {ex.Message}"); }
                        }, null);
                    }
                    break;
            }

            string previewLabel = "";
            if (st.Phase == GesturePhase.Active)
            {
                var previewAction = ResolveActionForStroke(st, which, out _);
                if (previewAction != null)
                {
                    previewLabel = string.IsNullOrEmpty(previewAction.Label) ? previewAction.Action : previewAction.Label;
                }
            }

            PushOverlayStrokeUpdate(which, st.LastNx, st.LastNy, st.CurrentDir, previewLabel);
        }

        /// <summary>
        /// Resolves the action associated with the current gesture stroke state.
        /// </summary>
        private static ButtonAction? ResolveActionForStroke(StickGestureState st, StickGestureOverlay.Stick which, out string seqLabel)
        {
            var seq = new List<Direction>(st.Sequence);

            // Some legacy paths may reach here with an empty sequence but a live
            // direction; synthesise a single-segment stroke in that case.
            if (seq.Count == 0)
            {
                Direction live = st.CurrentDir != Direction.None ? st.CurrentDir : st.PrevDir;
                if (live != Direction.None) seq.Add(live);
            }

            seqLabel = "";
            if (seq.Count == 0) return null;

            // 1. Try diagonal match using peak deflection first.
            var action = (ButtonAction?)null;

            bool isDiagonal = Math.Abs(st.PeakNx) >= 0.30f && Math.Abs(st.PeakNy) >= 0.30f;
            if (isDiagonal)
            {
                List<Direction>? diagSeq1 = null;
                List<Direction>? diagSeq2 = null;
                if (st.PeakNx < 0 && st.PeakNy > 0)
                {
                    diagSeq1 = new List<Direction> { Direction.Up, Direction.Left };
                    diagSeq2 = new List<Direction> { Direction.Left, Direction.Up };
                }
                else if (st.PeakNx > 0 && st.PeakNy > 0)
                {
                    diagSeq1 = new List<Direction> { Direction.Up, Direction.Right };
                    diagSeq2 = new List<Direction> { Direction.Right, Direction.Up };
                }
                else if (st.PeakNx < 0 && st.PeakNy < 0)
                {
                    diagSeq1 = new List<Direction> { Direction.Down, Direction.Left };
                    diagSeq2 = new List<Direction> { Direction.Left, Direction.Down };
                }
                else if (st.PeakNx > 0 && st.PeakNy < 0)
                {
                    diagSeq1 = new List<Direction> { Direction.Down, Direction.Right };
                    diagSeq2 = new List<Direction> { Direction.Right, Direction.Down };
                }

                if (diagSeq1 != null && diagSeq2 != null)
                {
                    action = LookupGestureSequenceAction(which, diagSeq1)
                             ?? LookupGestureSequenceAction(which, diagSeq2);
                    if (action != null)
                    {
                        seqLabel = string.Join(" ", diagSeq1.ConvertAll(GestureArrow));
                    }
                }
            }

            // 2. Fallback to normal exact sequence or single direction matching.
            if (action == null)
            {
                Direction matched = seq[seq.Count - 1];
                action = LookupGestureSequenceAction(which, seq)
                             ?? LookupGestureAction(which, matched);
                seqLabel = string.Join(" ", seq.ConvertAll(GestureArrow));
            }

            return action;
        }

        /// <summary>
        /// Commit the current stroke: pick the last direction as the matched
        /// gesture, look it up in the gesture map, and execute the action.
        /// The overlay shows a commit flash with the action's label.
        /// </summary>
        private static void CommitGestureStroke(StickGestureState st, StickGestureOverlay.Stick which)
        {
            var action = ResolveActionForStroke(st, which, out string seqLabel);

            // Snapshot and clear the accumulated sequence so the next stroke starts fresh.
            st.Sequence.Clear();

            if (action == null)
            {
                Log($"[Gesture] {which} committed but no mapping found (skip)");
                ResetGestureOverlay(which);
                return;
            }
            string label = "(未綁定)";
            if (action != null)
            {
                if (action.Action.Equals("None", StringComparison.OrdinalIgnoreCase))
                {
                    Log($"[Gesture] {which} committed seq=[{seqLabel}] but action is None (skip)");
                }
                else
                {
                    ParseButtonAction(action);
                    Log($"[Gesture] {which} executing: Action={action.Action} VKs=[{string.Join(",", action.ParsedVirtualKeys)}] _layer2Active={_layer2Active}");
                    if (_config.HapticGestureCommit)
                    {
                        TriggerHapticRumble(45000, 45000, 80);
                    }
                    ExecuteButtonAction(action, true);
                    ExecuteButtonAction(action, false);
                    label = string.IsNullOrEmpty(action.Label) ? action.Action : action.Label;
                    Log($"[Gesture] {which} committed seq=[{seqLabel}] -> {action.Action} ({label})");
                }
            }
            else
            {
                Log($"[Gesture] {which} committed seq=[{seqLabel}] but no mapping found (skip)");
                ResetGestureOverlay(which);
                return;
            }

            _uiSyncContext?.Post(_ =>
            {
                try { _stickGestureOverlay?.ShowCommit(which, label); }
                catch (Exception ex) { Log($"[Gesture] ShowCommit error: {ex.Message}"); }
            }, null);
        }

        private static void PushOverlayStrokeUpdate(StickGestureOverlay.Stick which, float nx, float ny, Direction dir, string previewLabel = "")
        {
            _uiSyncContext?.Post(_ =>
            {
                try { _stickGestureOverlay?.UpdateStroke(which, nx, ny, dir, previewLabel); }
                catch (Exception ex) { Log($"[Gesture] UpdateStroke error: {ex.Message}"); }
            }, null);
        }

        private static void ResetGestureOverlay(StickGestureOverlay.Stick which)
        {
            _uiSyncContext?.Post(_ =>
            {
                try { _stickGestureOverlay?.ResetStick(which); }
                catch (Exception ex) { Log($"[Gesture] ResetStick error: {ex.Message}"); }
            }, null);
        }

        /// <summary>
        /// Main entry point called from the polling loop.  When Layer 2 is
        /// active AND EnableStickGestures is on, this REPLACES the normal
        /// ProcessLeftStickInput / ProcessRightStickInput pipeline (no arrow
        /// keys, no mouse movement ??sticks are dedicated to gestures).
        /// </summary>
        private static void ProcessStickGestures(short sThumbLX, short sThumbLY, short sThumbRX, short sThumbRY)
        {
            if (!_config.EnableStickGestures) return;
            if (!_layer2Active) return;

            EnsureStickGestureOverlay();

            UpdateOneGesture(_lStickGesture, sThumbLX, sThumbLY,
                _learned.LStickDriftOffsetX, _learned.LStickDriftOffsetY,
                StickGestureOverlay.Stick.Left);
            UpdateOneGesture(_rStickGesture, sThumbRX, sThumbRY,
                _learned.RStickDriftOffsetX, _learned.RStickDriftOffsetY,
                StickGestureOverlay.Stick.Right);
        }

        private static void EnsureStickGestureOverlay()
        {
            if (!_config.ShowStickGestureOverlay) return;
            if (_stickGestureOverlay != null) return;
            if (_uiSyncContext == null) return;

            _uiSyncContext.Post(_ =>
            {
                try
                {
                    if (_stickGestureOverlay != null) return;
                    _stickGestureOverlay = new StickGestureOverlay();
                    _stickGestureOverlay.Show();
                    TrayApplicationContext.HideFromAltTab(_stickGestureOverlay.Handle);
                    Log("[UI] Stick Gesture Overlay shown.");
                }
                catch (Exception ex) { Log($"[UI] Error showing Stick Gesture Overlay: {ex.Message}"); }
            }, null);
        }

        /// <summary>Hide + dispose the gesture overlay (called when Layer 2 ends).</summary>
        internal static void HideStickGestureOverlay()
        {
            if (_uiSyncContext == null)
            {
                try { _stickGestureOverlay?.Close(); _stickGestureOverlay?.Dispose(); } catch { }
                _stickGestureOverlay = null;
                return;
            }
            _uiSyncContext.Post(_ =>
            {
                try
                {
                    if (_stickGestureOverlay != null)
                    {
                        _stickGestureOverlay.Close();
                        _stickGestureOverlay.Dispose();
                        _stickGestureOverlay = null;
                        Log("[UI] Stick Gesture Overlay hidden.");
                    }
                }
                catch (Exception ex) { Log($"[UI] Error hiding Stick Gesture Overlay: {ex.Message}"); }
            }, null);
        }

        /// <summary>Cancel any in-flight strokes (called on LB release / mode change).</summary>
        internal static void CancelStickGestures()
        {
            _lStickGesture.Phase = GesturePhase.Idle;
            _rStickGesture.Phase = GesturePhase.Idle;
            _lStickGesture.CurrentDir = Direction.None;
            _rStickGesture.CurrentDir = Direction.None;
            _lStickGesture.PrevDir = Direction.None;
            _rStickGesture.PrevDir = Direction.None;
            _lStickGesture.LastNx = 0f;
            _lStickGesture.LastNy = 0f;
            _rStickGesture.LastNx = 0f;
            _rStickGesture.LastNy = 0f;
            _lStickGesture.Sequence.Clear();
            _rStickGesture.Sequence.Clear();
            _lStickGesture.PeakNx = 0f;
            _lStickGesture.PeakNy = 0f;
            _lStickGesture.PeakMag = 0.0;
            _rStickGesture.PeakNx = 0f;
            _rStickGesture.PeakNy = 0f;
            _rStickGesture.PeakMag = 0.0;
            if (_uiSyncContext != null)
            {
                _uiSyncContext.Post(_ =>
                {
                    try { _stickGestureOverlay?.ResetAll(); }
                    catch (Exception ex) { Log($"[Gesture] ResetAll error: {ex.Message}"); }
                }, null);
            }
        }
    }
}
