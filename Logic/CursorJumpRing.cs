using System;
using System.Drawing;

namespace JoyGlide
{
    /// <summary>
    /// Timing and geometry of the ring that closes in on the cursor after a
    /// cursor jump, so the eye finds the pointer at once: it starts wide and
    /// shrinks onto the pointer, slowing as it arrives.
    /// </summary>
    internal static class CursorJumpRing
    {
        internal const int DurationMs = 450;
        internal const int StartRadius = 60;
        internal const int EndRadius = 12;
        internal const int Thickness = 4;

        /// <summary>Side of the square window that holds the largest ring.</summary>
        internal const int WindowSize = (StartRadius + Thickness) * 2;

        internal static bool IsFinished(long elapsedMs) => elapsedMs >= DurationMs;

        /// <summary>Outer radius of the ring, <paramref name="elapsedMs"/> after the jump.</summary>
        internal static int RadiusAt(long elapsedMs)
        {
            double t = Math.Clamp(elapsedMs / (double)DurationMs, 0.0, 1.0);
            double eased = 1.0 - (1.0 - t) * (1.0 - t); // fast at first, settling at the end
            return (int)Math.Round(StartRadius + (EndRadius - StartRadius) * eased);
        }

        /// <summary>Screen rectangle of the window when the ring is centred on <paramref name="cursor"/>.</summary>
        internal static Rectangle WindowBounds(Point cursor) =>
            new(cursor.X - WindowSize / 2, cursor.Y - WindowSize / 2, WindowSize, WindowSize);
    }
}
