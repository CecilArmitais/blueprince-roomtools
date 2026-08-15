using System;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// Choosing one of 354 action types.
    ///
    /// AN AdvancedDropdown RATHER THAN A GenericMenu, because 354 items in a context menu
    /// is a wall. This one has a search box, which is the only way anyone finds
    /// `SetFsmInt` among them, and it remembers its size between uses.
    ///
    /// ORDERED BY MEASURED USE, not alphabetically. The catalogue counts occurrences
    /// across the whole game, so `SendEvent` (20,483) and `SetFsmInt` (17,870) sit at the
    /// top where an author is most likely to want them, and the long tail of one-offs
    /// sinks. Alphabetical would put `ActivateGameObject` above both and `Wait` near the
    /// bottom.
    /// </summary>
    public sealed class BpFsmActionPicker : AdvancedDropdown
    {
        private readonly Action<string> _picked;

        public BpFsmActionPicker(AdvancedDropdownState state, Action<string> picked)
            : base(state)
        {
            _picked = picked;
            minimumSize = new Vector2(320, 380);
        }

        protected override AdvancedDropdownItem BuildRoot()
        {
            var root = new AdvancedDropdownItem("Action type");

            var all = BpFsmActions.All;
            for (var i = 0; i < all.Count; i++)
            {
                // The id is the index into the same list, so selection needs no lookup by
                // name - two actions can share a short name across namespaces.
                root.AddChild(new AdvancedDropdownItem(all[i].ShortName) { id = i });
            }
            return root;
        }

        protected override void ItemSelected(AdvancedDropdownItem item)
        {
            var all = BpFsmActions.All;
            if (item == null || item.id < 0 || item.id >= all.Count) return;
            if (_picked != null) _picked(all[item.id].FullName);
        }
    }
}
