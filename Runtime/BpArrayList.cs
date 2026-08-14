using UnityEngine;

namespace BluePrince.RoomTools
{
    /// <summary>
    /// The fifteen list types ArrayMaker can select.
    ///
    /// NAMES MUST MATCH `PlayMakerArrayListProxy.VariableEnum` EXACTLY - the exporter
    /// writes the name and the loader parses it back with Enum.TryParse, so a rename here
    /// is a wire-format break. Order is irrelevant for the same reason.
    ///
    /// The component also carries `preFillObjectList` and `preFillKeyList` FIELDS, but the
    /// enum has no members for them, so neither can ever be selected. Measured on this
    /// build: 17 fields, 15 selectable.
    /// </summary>
    public enum BpArrayListType
    {
        GameObject, Int, Float, String, Bool, Vector3, Rect, Quaternion,
        Color, Material, Texture, Vector2, AudioClip, Byte, Sprite
    }

    /// <summary>
    /// One PlayMaker ArrayList proxy, on the object that should CARRY it.
    ///
    /// Same rule as <see cref="BpFsm"/>: the parent is the target, so there is no path to
    /// type or keep in sync, and this never ships - the exporter strips it and then
    /// verifies nothing survived.
    ///
    /// ── WHY THE CONTENTS ARE STRINGS, AND NOT OBJECT FIELDS ──────────────────────
    ///
    /// A proxy is the one thing in a room that CANNOT be authored as Unity data. The
    /// component type does not exist in this project, and the things a GameObject list
    /// points at - `pool:Pickup/BASEMENT KEY` - exist only once the game is running. There
    /// is no reference for Unity to hold. So the entries NAME what they mean and the loader
    /// resolves them live.
    ///
    /// That splits the fifteen types in two, and it decides what you type here:
    ///
    ///   REFERENCES   GameObject · Material · Texture · AudioClip · Sprite
    ///                An FsmRef encoding. `pool:&lt;pool&gt;/&lt;prefab&gt;` for a pooled prefab,
    ///                `asset:A/B/C` for a path, `uobj:&lt;Type&gt;:&lt;name&gt;` for an asset
    ///                with no transform, or `owner` for the object this sits on.
    ///
    ///   LITERALS     Int · Float · String · Bool · Vector3 · Vector2 · Rect ·
    ///                Quaternion · Color · Byte
    ///                The value itself. Composites are comma-separated in source order:
    ///                Vector3 `1,2,3`; Quaternion and Rect and Color take four.
    ///
    /// AN EMPTY LIST IS NORMAL, not an oversight - 199 of this game's 746 proxies carry no
    /// prefill at all and are filled entirely at runtime. What matters is the NAME, which
    /// is how FSMs address it.
    /// </summary>
    [AddComponentMenu("Blue Prince/Array List")]
    public sealed class BpArrayList : MonoBehaviour
    {
        [Tooltip("The name FSMs use to address this list.\n\n" +
                 "This is the whole point of the component - an action does not reach a " +
                 "proxy by position or by object, it asks for a reference name. Get it " +
                 "wrong and every action that reads the list quietly finds nothing.")]
        public string ReferenceName = "";

        [Tooltip("What the list holds.\n\n" +
                 "GameObject is the common case by a wide margin, and it is what a room's " +
                 "item rig uses. String, Int and Bool lists are the game's own way of " +
                 "storing puzzle answers, hints and lock state.")]
        public BpArrayListType Type = BpArrayListType.GameObject;

        [Tooltip("The entries, one per line.\n\n" +
                 "For GameObject, Material, Texture, AudioClip and Sprite these are " +
                 "REFERENCES the game resolves at load - usually 'pool:Pickup/ITEM NAME'.\n\n" +
                 "For everything else they are the values themselves. Vector3 is '1,2,3'; " +
                 "Rect, Quaternion and Color take four numbers.\n\n" +
                 "Leaving this empty is fine: plenty of lists exist only to be filled while " +
                 "the game runs.")]
        public string[] Items;

        /// <summary>
        /// Does <paramref name="t"/> hold references that must be resolved at load, rather
        /// than literal values? The exporter writes the two forms differently.
        /// </summary>
        public static bool IsReferenceType(BpArrayListType t)
        {
            return t == BpArrayListType.GameObject
                || t == BpArrayListType.Material
                || t == BpArrayListType.Texture
                || t == BpArrayListType.AudioClip
                || t == BpArrayListType.Sprite;
        }

        /// <summary>How many numbers a composite literal needs, or 0 if it is not one.</summary>
        public static int Arity(BpArrayListType t)
        {
            if (t == BpArrayListType.Vector2) return 2;
            if (t == BpArrayListType.Vector3) return 3;
            if (t == BpArrayListType.Rect) return 4;
            if (t == BpArrayListType.Quaternion) return 4;
            if (t == BpArrayListType.Color) return 4;
            return 0;
        }
    }
}
