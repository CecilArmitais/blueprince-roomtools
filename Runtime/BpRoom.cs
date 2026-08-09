using UnityEngine;

namespace BluePrince.RoomTools
{
    /// <summary>
    /// Put this on the ROOT of your room. Everything under it is the room; this
    /// component is the manifest the exporter writes out.
    ///
    /// This never ships - the exporter removes it
    /// before building, so the bundle carries only geometry the game can load.
    ///
    /// FIELD ORDER MIRRORS RISK, not importance. The first block is the set whose
    /// mistakes are SILENT in game: no error, no log line, just a room that never
    /// appears or a softlock on the next draft. They are grouped and annotated so
    /// they are hard to get wrong by accident.
    /// </summary>
    [AddComponentMenu("Blue Prince/Room")]
    [DisallowMultipleComponent]
    public sealed class BpRoom : MonoBehaviour
    {
        [Header("Identity - two fields, and that is all of them")]
        [Tooltip("Stable id for this room. Never shown to the player.\n\n" +
                 "It is also the synthesised prefab's object name, which must not " +
                 "collide with anything in the scene - PlayMaker resolves by name " +
                 "and takes an arbitrary first match. Treat it like a package " +
                 "name: lowercase, no spaces, distinctive enough that another " +
                 "mod will not pick the same one.")]
        public string Id = "my_room";

        [Tooltip("The room's name - what the player sees.\n\n" +
                 "The engine object's name (uppercased), the engine's ROOM NAME " +
                 "variable and the draft card all come from this. The game keeps " +
                 "that name in four places and maintains an invariant between two " +
                 "of them that nothing enforces, so every one of those used to be " +
                 "a field here: four chances to write four different names, each " +
                 "pair failing silently. One field makes them agree by " +
                 "construction.")]
        public string Name = "My Room";

        [Header("Draftability - mistakes here fail SILENTLY")]
        [Tooltip("Rotator object name. A wrong or empty value SOFTLOCKS the game " +
                 "when a draft is opened while standing in this room.\n\n" +
                 "Copy the whole row - rotator, walls and doors are one decision:\n" +
                 "  dead end  Dead End Rotator   walls C/D/C/C   no doors\n" +
                 "  straight  Straight Rotator   walls D/D/C/C   N,S\n" +
                 "  corner    Corner Rotator     walls C/D/C/D   S,W\n" +
                 "  T         T Rotator          walls C/D/D/D   S,E,W\n" +
                 "  4-way     4way Rotator       walls D/D/D/D   N,S,E,W")]
        public string RotatorTarget = "Dead End Rotator";

        [Tooltip("Picker lists this room can be drawn from. At least one is " +
                 "required or it is never offered. Positional pools also " +
                 "constrain SHAPE - no pool outside CENTER carries a 4-way.")]
        public string[] Pools = { "CENTER - Tier 1" };

        [Tooltip("How many COPIES of this room go into each pool it joins. A " +
                 "pool is a list, so this is literally a count of entries.\n\n" +
                 "Ship at 1. Higher multiplies draw odds - a testing aid only, " +
                 "and it will contaminate any measurement you take of the pools.")]
        [Min(1)]
        public int RoomCount = 1;

        [Header("Database record")]
        [Range(0, 4)]
        [Tooltip("1-4 are the draftable tiers. 0 appears to mean 'not draftable'. " +
                 "This is the ONLY rarity setting. The engine's separate RARITY " +
                 "string is the room's CURRENT rarity, which the game shifts at " +
                 "runtime, and the exporter derives it from this so the card can " +
                 "never display a tier the room does not actually draw from.")]
        public int BaseRarity = 1;

        public int GemCost;
        public bool IsDeadEnd;

        [Header("Draft card")]
        [Tooltip("Optional. Leave EMPTY and the card shows the room's Name. It " +
                 "exists separately only because the card accepts rich text, so " +
                 "a room can style its title without that styling leaking into " +
                 "the engine object's name.")]
        public string Headline = "";
        [TextArea(2, 4)] public string Description = "";
        [Tooltip("The keywords printed on the draft card, separated by commas - " +
                 "for example 'Blueprint, Dead End'.\n\n" +
                 "Just type the words. Colour is added automatically when the room " +
                 "is exported, so there is no markup to write or maintain here. If " +
                 "you do write your own colour tags they are kept as-is.\n\n" +
                 "Keep this in step with the room's pools: a room in the hallway " +
                 "list that does not say 'Hallway' will not be counted as one.")]
        public string TypeText = "";
        [Tooltip("Texture used as the draft card art.")]
        public Texture2D Icon;

        // PER-ORIENTATION CARD ART.
        //
        // The engine carries eight card Texture variables - NORTH/SOUTH/EAST/WEST
        // plus a _textless variant of each - and picks one by the room's drafted
        // orientation. A single Icon therefore shows the same picture whichever way
        // the room is turned, which is wrong for any room that is not symmetric.
        //
        // The API resolves the other seven BY NAME from Icon's, using the game's own
        // convention: an Icon called 'foo-n' implies 'foo-e', 'foo-s', 'foo-w' and
        // 'foo-<dir>-textless'. Anything missing falls back to Icon, so a room that
        // sets only Icon behaves exactly as before.
        //
        // They still have to be LISTED here, because the bundle ships the prefab's
        // dependency closure and nothing references these - name resolution at load
        // time cannot find a texture that was never packed.
        [Tooltip("Extra card textures to ship in the bundle: the -e/-s/-w and " +
                 "-textless variants of Icon. Resolved by name at load time.")]
        public Texture2D[] ExtraIcons;

        // ROOM SIZE IS NOT AUTHORABLE, and it is a property rather than a hidden
        // field so a scene saved when it WAS editable cannot carry a stale value.
        //
        // It was an editable float defaulting to 10. Nobody knows what the game does
        // with it, which makes it a setting an author cannot predict the result of.
        // Measured across all 117 live Room components: 116 read 10.0, and the sole
        // outlier is the Conservatory at 15.
        //
        // The obvious guess - that it is how a room breaks through the mansion wall -
        // is WRONG. That is a RoomType: `Border_buster`, carried by Morning Room,
        // Tunnel, Greenhouse and Antechamber, all four of which sit at 10.0. The
        // Conservatory is Generic, so its 15 is something else again. It also cannot
        // be tile occupancy, or a 15-wide room would not fit the grid the other 116
        // share.
        //
        // So one room disagrees and we cannot say why. Fixed at 10 until that is
        // answered - see ROADMAP.md, "What Room.RoomSize actually controls".
        public const float GridFootprint = 10f;

        /// <summary>
        /// Grid footprint. Fixed - see the note above. Kept as an instance property so
        /// call sites read as they always did.
        /// </summary>
        public float RoomSize { get { return GridFootprint; } }

        // NO FLOOR FIELDS. There used to be three - a mesh, a toggle and a slab
        // size - and the API would synthesise a floor from them.
        //
        // That only ever helped a room with NO contents, which is a scaffolding
        // stage rather than something anyone ships. The moment a room has its own
        // floor the generated slab is redundant or fighting it, and an author
        // whose floor is part of one room-shell mesh should not have to carve out
        // a piece of it and call that piece "floor" to satisfy us.
        //
        // What actually mattered was never the slab; it was COLLISION. A room you
        // fall through drops you straight into the next day. So the exporter
        // measures walkability instead - it grid-samples the footprint and casts
        // downward against your own colliders - and refuses to export a room the
        // player would fall through. Build a floor however you like; just give it
        // a collider.

        [Header("Room component")]
        [Tooltip("Room type. Generic covers 147 of the game's 158 rooms; the rest " +
                 "are special cases like Entrance and Garage.")]
        public string RoomType = "Generic";

        // WALLS ARE ALWAYS DERIVED from the door markers - a side with a door is a
        // Door, everything else is Closed. The game's own rooms disagree with
        // themselves in 9 cases; deriving removes the possibility.
        //
        // There used to be a `DeriveWallsFromDoors` toggle here. Turning it OFF made
        // the exporter return Closed for all four sides AND skip the doorless-dead-end
        // net that otherwise forces WallSouth = Door - producing a room with no
        // entrance, unplaceable, with nothing logged. There was no configuration in
        // which false was the right answer, so it was a footgun with no upside.
        //
        // What should eventually replace it is four per-wall dropdowns, Door / Window /
        // Wall. That needs window support first, which is its own research task -
        // see ROADMAP.md, "Wall configuration should be four dropdowns".

        [Tooltip("Fallback material for anything that has none. The default is a " +
                 "GAME material and an ATLAS - on meshes whose UVs were not made " +
                 "for it, it looks like a jumble of symbols. That is deliberate: " +
                 "obviously wrong beats quietly untextured.")]
        public string FallbackMaterial = "Bequest__MasterMaterial";

        [Header("PlayMaker")]

        [Tooltip("PlayMaker FSMs to install on this room at load.\n\n" +
                 "The document is a TextAsset holding JSON that BluePrinceAPI's FSM " +
                 "exporter produced - export a stock room's FSM from the running " +
                 "game and edit it. The target is the object in THIS room that " +
                 "should carry it; leave it empty for the room root.\n\n" +
                 "ORDER MATTERS when two FSMs share a target. A PlayMaker reference " +
                 "to another FSM encodes a name AND an ordinal, and the ordinal is " +
                 "attach order - so two same-named FSMs on one object resolve by the " +
                 "order they appear here.")]
        public FsmEntry[] Fsms;

        [Tooltip("PlayMaker ArrayList proxies to build on this room at load.\n\n" +
                 "These cannot ship inside the bundle: the component is a game type " +
                 "this project does not have, and a GameObject list points at " +
                 "objects that do not exist until the game runs. So the document " +
                 "NAMES its contents and the API resolves them live.\n\n" +
                 "Nothing pairs these with the FSM list. A proxy can serve several " +
                 "FSMs, an FSM can use proxies it does not own, and either can " +
                 "appear alone - the target is what places them.")]
        public ArrayListEntry[] ArrayLists;

        /// <summary>One FSM document and the object in this room that should carry it.</summary>
        [System.Serializable]
        public struct FsmEntry
        {
            [Tooltip("TextAsset holding the FSM JSON.")]
            public TextAsset Document;

            [Tooltip("Object in this room to install it on. EMPTY means the room root.\n\n" +
                     "Dragged, not typed - the exporter converts it to a path, so a " +
                     "renamed object can never leave a stale string behind.")]
            public Transform Target;
        }

        /// <summary>One proxy document and the object in this room that should carry it.</summary>
        [System.Serializable]
        public struct ArrayListEntry
        {
            [Tooltip("TextAsset holding the proxy JSON: a referenceName, a " +
                     "preFillType, and the item references.")]
            public TextAsset Document;

            [Tooltip("Object in this room to build it on. EMPTY means the room root.\n\n" +
                     "An FSM reading a proxy with 'UseOwner' needs it on the SAME " +
                     "object as the FSM.")]
            public Transform Target;
        }

        /// <summary>Room footprint, so contents can be placed against the same
        /// 10x10 the game uses.</summary>
        private void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color  = new Color(0.4f, 0.9f, 0.6f, 0.7f);
            Gizmos.DrawWireCube(new Vector3(0f, 1.5f, 0f), new Vector3(RoomSize, 3f, RoomSize));
        }
    }
}
