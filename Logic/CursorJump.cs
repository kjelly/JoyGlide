using System;
using System.Drawing;

namespace JoyGlide
{
    /// <summary>
    /// Actions that move the mouse pointer straight to a place on screen, so a
    /// long trip does not have to be steered the whole way with the stick: jump
    /// close, then fine-tune. The screen is split into a 3×3 grid and each zone
    /// action lands on the centre of its cell.
    /// </summary>
    internal static class CursorJump
    {
        internal const string WindowCenter = "CursorToWindowCenter";

        // Row-major: index = row * 3 + column.
        private static readonly string[] ZoneActions =
        {
            "CursorToTopLeft",    "CursorToTop",    "CursorToTopRight",
            "CursorToLeft",       "CursorToCenter", "CursorToRight",
            "CursorToBottomLeft", "CursorToBottom", "CursorToBottomRight",
        };

        /// <summary>Every cursor-jump action name, for the settings dropdowns.</summary>
        internal static readonly string[] Actions = BuildActions();

        private static string[] BuildActions()
        {
            var all = new string[ZoneActions.Length + 1];
            all[0] = WindowCenter;
            ZoneActions.CopyTo(all, 1);
            return all;
        }

        internal static bool IsCursorJump(string? action) =>
            action != null && Array.FindIndex(Actions, a => a.Equals(action, StringComparison.OrdinalIgnoreCase)) >= 0;

        /// <summary>
        /// Where <paramref name="action"/> puts the pointer.
        /// </summary>
        /// <param name="screen">Bounds of the monitor to jump within.</param>
        /// <param name="window">
        /// Bounds of the focused window, if there is one. Used by
        /// <see cref="WindowCenter"/>; when it is missing or lies off this screen
        /// (minimised windows report a far-away rectangle) the screen centre is used.
        /// </param>
        internal static bool TryResolve(string? action, Rectangle screen, Rectangle? window, out Point target)
        {
            target = Point.Empty;
            if (action == null || screen.Width <= 0 || screen.Height <= 0) return false;

            if (action.Equals(WindowCenter, StringComparison.OrdinalIgnoreCase))
            {
                var centre = new Point(screen.X + screen.Width / 2, screen.Y + screen.Height / 2);
                if (window is { Width: > 0, Height: > 0 } w)
                {
                    var visible = Rectangle.Intersect(w, screen);
                    if (visible.Width > 0 && visible.Height > 0)
                        centre = new Point(visible.X + visible.Width / 2, visible.Y + visible.Height / 2);
                }
                target = centre;
                return true;
            }

            int zone = Array.FindIndex(ZoneActions, a => a.Equals(action, StringComparison.OrdinalIgnoreCase));
            if (zone < 0) return false;

            int column = zone % 3, row = zone / 3;
            target = new Point(
                screen.X + screen.Width * (2 * column + 1) / 6,
                screen.Y + screen.Height * (2 * row + 1) / 6);
            return true;
        }
    }
}
