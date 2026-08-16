using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// Choosing one of 1749 action types.
    ///
    /// AN AdvancedDropdown RATHER THAN A GenericMenu, because a context menu cannot
    /// search and 1749 items without search is not a menu, it is a wall.
    ///
    /// ── WHY CATEGORIES AND NOT THE ALPHABET ──────────────────────────────────────
    ///
    /// The alphabet looks like the obvious axis and is a bad one. PlayMaker names
    /// verb-first, so the buckets come out at G=256 and S=212 - 36% of the library in
    /// two entries - while J, X, Y and Z are empty. Worse, "move an object" lives under
    /// S (SetPosition), T (Translate) and M (MoveTowards), so picking the right letter
    /// requires already knowing the name. Anyone who knows the name uses the search box.
    /// The alphabet helps only the author who does not need help.
    ///
    /// PlayMaker ships the right axis itself: [ActionCategory], present on 1734 of 1749
    /// and already a path ("ArrayMaker/ArrayList"), which maps straight onto this
    /// control's nesting. The remaining 15 are filled by category-overrides.json.
    /// PlayMaker's own Action Reference confirms the scheme is ONE LEVEL DEEP; the only
    /// nesting in the data is three third-party packs namespacing their own contents.
    ///
    /// ── ORDER WITHIN A CATEGORY: USED FIRST, THEN ALPHABETICAL ───────────────────
    ///
    /// Categories are wildly uneven in how much of them this game touches. Rewired holds
    /// 359 actions and Blue Prince calls 12; Easy Save 3 holds 50 and it calls 8. Sorting
    /// by `uses` first floats the ones this game demonstrably uses to the top of their
    /// own category and sinks the rest, without hiding anything. Alphabetical breaks the
    /// tie so the unused tail is still browsable rather than arbitrary.
    ///
    /// Obsolete types sort last wherever they land. Two of them (BroadcastEvent,
    /// SendEventToFsm) are used in-game and stay pickable: a document already containing
    /// one must not become uneditable.
    /// </summary>
    public sealed class BpFsmActionPicker : AdvancedDropdown
    {
        private readonly Action<string> _picked;

        public BpFsmActionPicker(AdvancedDropdownState state, Action<string> picked)
            : base(state)
        {
            _picked = picked;
            minimumSize = new Vector2(340, 420);
        }

        protected override AdvancedDropdownItem BuildRoot()
        {
            var root = new AdvancedDropdownItem("Action type");
            var all = BpFsmActions.All;

            // The id is the index into All, so selection needs no lookup by name - two
            // actions can share a short name across namespaces, and 1749 of them do it
            // more than 354 did.
            var indexOf = new Dictionary<string, int>(all.Count);
            for (var i = 0; i < all.Count; i++) indexOf[all[i].FullName] = i;

            // ── the shortlist, in its curated order ──────────────────────────────
            //
            // id = -1 on every folder. The default is 0, which is a VALID INDEX into
            // All, so a folder left at the default would silently pick whichever action
            // sorted first the moment someone clicked the folder itself.
            var common = new AdvancedDropdownItem("Common actions") { id = -1 };
            var inCommon = 0;
            for (var i = 0; i < BpFsmActions.Common.Length; i++)
            {
                int idx;
                if (!indexOf.TryGetValue(BpFsmActions.Common[i], out idx)) continue;
                // Label() here too, so a shortlist entry that later acquires a mark says
                // so rather than hiding behind its promotion.
                common.AddChild(new AdvancedDropdownItem(Label(all[idx])) { id = idx });
                inCommon++;
            }
            if (inCommon > 0) root.AddChild(common);

            // ── everything, by category ──────────────────────────────────────────
            var byCategory = new Dictionary<string, List<int>>();
            for (var i = 0; i < all.Count; i++)
            {
                var c = all[i].Category;
                if (string.IsNullOrEmpty(c)) c = "Uncategorized";
                List<int> bucket;
                if (!byCategory.TryGetValue(c, out bucket))
                { bucket = new List<int>(); byCategory[c] = bucket; }
                bucket.Add(i);
            }

            var paths = new List<string>(byCategory.Keys);
            paths.Sort(StringComparer.OrdinalIgnoreCase);

            // Blue Prince's own actions lead, ahead of the alphabetical run: on this
            // project they are wanted far more often than their initial letter implies.
            paths.Remove("BluePrince");
            paths.Insert(0, "BluePrince");

            var made = new Dictionary<string, AdvancedDropdownItem>();
            for (var p = 0; p < paths.Count; p++)
            {
                var path = paths[p];
                var bucket = byCategory[path];
                bucket.Sort((x, y) =>
                {
                    var a = all[x]; var b = all[y];
                    var ad = a.Obsolete || a.Deprecated != null;
                    var bd = b.Obsolete || b.Deprecated != null;
                    if (ad != bd) return ad ? 1 : -1;
                    if (a.Uses != b.Uses) return b.Uses.CompareTo(a.Uses);
                    return string.Compare(a.ShortName, b.ShortName,
                                          StringComparison.OrdinalIgnoreCase);
                });

                var parent = Folder(root, made, path);
                for (var i = 0; i < bucket.Count; i++)
                {
                    var t = all[bucket[i]];
                    parent.AddChild(new AdvancedDropdownItem(Label(t)) { id = bucket[i] });
                }
            }
            return root;
        }

        /// <summary>
        /// How an entry reads in the menu.
        ///
        /// TWO DIFFERENT CLAIMS, MARKED DIFFERENTLY. `obsolete` is PlayMaker's own
        /// [Obsolete] attribute, harvested from the build - all 23 are stock legacy
        /// (Movie*, Substance*, GUITexture*). `deprecated` is OURS, from
        /// catalogue-overrides.json, and today covers nine Blue Prince actions with no
        /// call sites anywhere in 12,036 FSMs or 36 templates.
        ///
        /// "(unused)" rather than "(deprecated)" on purpose. The evidence is that nothing
        /// in this game calls them, not that anyone retired them - the helper types they
        /// need all still exist, and content streamed in later is not visible to the
        /// harvest. The label should claim what was measured.
        /// </summary>
        private static string Label(BpActionType t)
        {
            if (t.Obsolete) return t.ShortName + "  (obsolete)";
            if (t.Deprecated != null) return t.ShortName + "  (unused)";
            return t.ShortName;
        }

        /// <summary>
        /// The submenu a category path names, creating each level once. "BluePrince"
        /// reads as two words in the menu; the catalogue keeps PlayMaker's spelling
        /// because that is what the attribute says.
        /// </summary>
        private static AdvancedDropdownItem Folder(AdvancedDropdownItem root,
                                                   Dictionary<string, AdvancedDropdownItem> made,
                                                   string path)
        {
            var parts = path.Split('/');
            var parent = root;
            var so_far = "";
            for (var i = 0; i < parts.Length; i++)
            {
                var name = parts[i].Trim();
                so_far = i == 0 ? name : so_far + "/" + name;
                AdvancedDropdownItem node;
                if (!made.TryGetValue(so_far, out node))
                {
                    node = new AdvancedDropdownItem(name == "BluePrince" ? "Blue Prince" : name)
                           { id = -1 };
                    made[so_far] = node;
                    parent.AddChild(node);
                }
                parent = node;
            }
            return parent;
        }

        protected override void ItemSelected(AdvancedDropdownItem item)
        {
            var all = BpFsmActions.All;
            // Folders carry id = -1 deliberately, so this rejects them along with any
            // index the catalogue no longer covers.
            if (item == null || item.id < 0 || item.id >= all.Count) return;
            if (_picked != null) _picked(all[item.id].FullName);
        }
    }
}
