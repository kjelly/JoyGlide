using System;
using System.Collections.Generic;

namespace JoyGlide
{
    /// <summary>
    /// Navigation state of the quick-action menu: the items on screen, which
    /// one is selected, and the trail of submenus that led here. An item whose
    /// action is "Submenu" holds further items instead of doing something.
    /// </summary>
    internal sealed class QuickActionMenu
    {
        internal const string SubmenuAction = "Submenu";

        private readonly List<(List<ButtonAction> Items, int Selected, string Label)> _trail = new();

        internal QuickActionMenu(List<ButtonAction> root)
        {
            Items = root;
        }

        internal List<ButtonAction> Items { get; private set; }
        internal int Selected { get; private set; }
        internal int Depth => _trail.Count;

        /// <summary>Labels of the submenus entered so far, outermost first.</summary>
        internal IEnumerable<string> Path
        {
            get { foreach (var level in _trail) yield return level.Label; }
        }

        internal static bool IsSubmenu(ButtonAction action) =>
            string.Equals(action.Action, SubmenuAction, StringComparison.OrdinalIgnoreCase);

        /// <summary>Grid width for a level with <paramref name="count"/> items: near-square, 2 to 5 wide.</summary>
        internal static int ColumnsFor(int count) =>
            Math.Clamp((int)Math.Ceiling(Math.Sqrt(count)), 2, 5);

        internal void Move(int delta)
        {
            if (Items.Count == 0) return;
            Selected = ((Selected + delta) % Items.Count + Items.Count) % Items.Count;
        }

        internal void SelectIndex(int index)
        {
            if (index >= 0 && index < Items.Count) Selected = index;
        }

        /// <summary>
        /// Act on the selected item. Returns the action to run, or null when
        /// the item was a submenu (now entered, unless it is empty).
        /// </summary>
        internal ButtonAction? Choose()
        {
            if (Selected < 0 || Selected >= Items.Count) return null;
            var action = Items[Selected];
            if (!IsSubmenu(action)) return action;
            if (action.Items is { Count: > 0 } children)
            {
                _trail.Add((Items, Selected, action.Label));
                Items = children;
                Selected = 0;
            }
            return null;
        }

        /// <summary>Step out of the current submenu. False at the top level: the menu should close.</summary>
        internal bool Back()
        {
            if (_trail.Count == 0) return false;
            var level = _trail[^1];
            _trail.RemoveAt(_trail.Count - 1);
            Items = level.Items;
            Selected = level.Selected;
            return true;
        }
    }
}
