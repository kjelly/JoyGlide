using System;

namespace JoyGlide
{
    /// <summary>What the controller is currently doing, as far as the user can tell.</summary>
    internal enum ToastKind
    {
        /// <summary>Buttons and sticks are translated to keyboard and mouse.</summary>
        Active,
        /// <summary>Only the pointer and clicks are translated (e.g. over Game Bar).</summary>
        PointerOnly,
        /// <summary>Nothing is translated; the controller behaves as a plain gamepad.</summary>
        Paused,
    }

    /// <summary>The part of the state that decides whether a new toast is worth showing.</summary>
    internal readonly record struct StatusToastKey(ToastKind Kind, bool ManualPause);

    internal readonly record struct StatusToastMessage(ToastKind Kind, string Title, string Detail);

    /// <summary>
    /// Wording for the on-screen status toast. Mapping pauses itself when a game
    /// or the Xbox app takes focus, and until now the only sign was the tray icon
    /// turning grey, which is easy to miss on a handheld.
    /// </summary>
    internal static class StatusToast
    {
        internal static ToastKind KindOf(bool mappingActive, bool pointerOnly) =>
            !mappingActive ? ToastKind.Paused : pointerOnly ? ToastKind.PointerOnly : ToastKind.Active;

        /// <param name="process">Foreground process name (lower case, no extension); may be empty.</param>
        /// <param name="startBackToggle">Whether holding Start+Back toggles the manual pause.</param>
        internal static StatusToastMessage Describe(StatusToastKey key, string? process, bool startBackToggle)
        {
            process ??= "";
            switch (key.Kind)
            {
                case ToastKind.Active:
                    return new(key.Kind, "映射已啟用", "手把正在控制鍵盤與滑鼠");

                case ToastKind.PointerOnly:
                    return new(key.Kind, "僅游標模式", "只有游標移動與滑鼠點擊有效");

                default:
                    if (key.ManualPause)
                        return new(key.Kind, "映射已暫停",
                            startBackToggle ? "手動暫停 · 按住 Start+Back 恢復" : "手動暫停 · 從系統匣圖示恢復");
                    if (ForegroundPolicy.IsXboxApp(process))
                        return new(key.Kind, "映射已暫停", "Xbox 應用程式使用原生手把");
                    return new(key.Kind, "映射已暫停",
                        process.Length > 0 ? $"{process} 使用原生手把" : "目前程式使用原生手把");
            }
        }
    }

    /// <summary>
    /// Decides when a state change deserves a toast. Fed the current state on
    /// every poll; pure logic with the clock passed in.
    ///
    ///  - Nothing is shown for the state JoyGlide starts in.
    ///  - An automatic change must last <see cref="SettleMs"/> first, so the
    ///    brief "unknown window" moments during focus changes do not flash a
    ///    pause/resume pair.
    ///  - Pausing or resuming by hand is shown at once: it is feedback for
    ///    something the user just did.
    /// </summary>
    internal sealed class StatusToastTracker
    {
        internal const long SettleMs = 350;

        private StatusToastKey? _shown;
        private StatusToastKey? _pending;
        private long _pendingSinceMs;

        /// <summary>Returns true when a toast for <paramref name="key"/> should be shown now.</summary>
        internal bool Update(StatusToastKey key, long nowMs)
        {
            if (_shown is not { } shown)
            {
                _shown = key;
                return false;
            }
            if (key == shown)
            {
                _pending = null;
                return false;
            }
            if (_pending != key)
            {
                _pending = key;
                _pendingSinceMs = nowMs;
            }

            bool byHand = key.ManualPause != shown.ManualPause;
            if (!byHand && nowMs - _pendingSinceMs < SettleMs) return false;

            _shown = key;
            _pending = null;
            return true;
        }
    }
}
