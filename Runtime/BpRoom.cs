using UnityEngine;

namespace BluePrince.RoomTools
{
    /// <summary>
    /// Put this on the ROOT of your room. Everything under it is the room; this
    /// component is the manifest the exporter writes out.
    ///
    /// This never ships - the exporter removes it before building, so the bundle carries
    /// only geometry the game can load.
    ///
    /// FIELD ORDER IS SIMPLICITY AND FREQUENCY, in that order: what an author names first,
    /// then what they see on the card, then the two draft numbers, then the settings a room
    /// is born with and rarely revisits, then PlayMaker.
    ///
    /// FIELD NAMES DO NOT FOLLOW LABELS. Several fields are labelled something else in the
    /// inspector - CardNorth is "0 Map Tile", RoomCount is "Duplicate Copy Count" - and the
    /// names stay put deliberately: Unity matches serialised data BY NAME, so renaming a
    /// field silently resets it to its default on every room already authored. Relabelling
    /// is free, renaming is not. Same reason `BaseRarity` kept its name through the change
    /// from int to enum.
    ///
    /// It used to be ORDERED BY RISK - the fields whose mistakes fail silently came first,
    /// grouped and annotated so they were hard to get wrong by accident. That is retired.
    /// It predates `Create Room`, which now sets the rotator and the pools together and
    /// raises every warning at the point of authoring, so the only way to reach a bad value
    /// is to hand-edit this component afterwards. That is an advanced act, and those fields
    /// live under Advanced accordingly.
    /// </summary>
    [AddComponentMenu("Blue Prince/Room")]
    [DisallowMultipleComponent]
    public sealed class BpRoom : MonoBehaviour
    {
        // WHY ONE NAME FIELD. The engine object's name (uppercased), the engine's
        // ROOM NAME variable and the room directory all come from this. The game keeps
        // the name in four places and maintains an invariant between two of them that
        // nothing enforces, so every one of those used to be a field here: four chances
        // to write four different names, each pair failing silently. One field makes
        // them agree by construction.
        [Header("Identity")]
        [Tooltip("The Room's name. This is used both internally for the Room's engine " +
                 "and for player-facing display.")]
        public string Name = "My Room";

        // WHY IT IS SEPARATE FROM THE NAME. This is the key mods and the loader use, so
        // renaming the room must not change it. It is also the synthesised prefab's
        // object name, which must not collide with anything in the scene - PlayMaker
        // resolves by name and takes an arbitrary first match.
        [Tooltip("The internal ID used for the modloader and internal file reference. " +
                 "Pick a name that will not overlap with any other mod, as conflicts " +
                 "will cause the wrong room to load.")]
        public string Id = "my_room";

        // Headline exists separately from Name only because the directory accepts rich
        // text, so a room can style its title without that styling leaking into the
        // engine object's name.
        [Header("Room Directory")]
        [Tooltip("The name displayed in the Room Directory. If left empty, it will " +
                 "default to the Room's Name, coloured to match the room's type. This " +
                 "field accepts rich text formatting.\n\n" +
                 "Blueprints and Blackprints are left uncoloured, matching the base game. " +
                 "Set this yourself to choose any other colour.")]
        public string Headline = "";

        [Tooltip("The Room's description in the Room Directory. This field accepts " +
                 "rich text formatting.")]
        [TextArea(2, 4)] public string Description = "";

        // RICH TEXT HERE IS DIFFERENT FROM Headline AND Description, which are yours to
        // style freely. This line is READ BY GAMEPLAY and WRITTEN INTO by the exporter, so
        // markup has consequences the other two do not. The tooltip states the two an
        // author will actually hit; these are the exact behaviours, measured 2026-08-12 by
        // running `Colourise` over each case:
        //
        //   plain                    pad added, every known keyword coloured
        //   <color=..>..</color>     auto-colour suppressed for the keywords INSIDE that
        //                            region only - anything outside it is still coloured,
        //                            and the icon pad is never affected either way
        //   any other tag            no effect on either pass: both match on the token's
        //                            VISIBLE text, and the author's tags are re-emitted
        //                            raw, so <b>Mechanical</b> still pads and
        //                            <b>Blueprint</b> still colours
        //
        // One case is left alone as too niche to design around: a tag INSIDE a keyword
        // (`Blue<b>print`). Stripping tags means WE read it as `Blueprint` and colour it,
        // while the game's StringContains over the raw line does not find `Blueprint` at
        // all - so the colour is a false positive. Nobody splits a keyword; not guarded.
        //
        // BEHAVIOUR TOKENS: the card draws ONE icon. Tested in game with `Mechanical,
        // Drafting, ...` - Mechanical drew, Drafting drew nothing. Create Room now offers
        // a single behaviour for that reason; this field is free text and cannot enforce
        // it, hence the tooltip saying so.
        [Tooltip("The keywords printed in the Types field of the Room Directory. Colour " +
                 "and icon support are added automatically by default.\n\n" +
                 "Rooms with two or more behavior tags will not render their icons " +
                 "correctly, as only the first one gets used. Rooms with too many tags " +
                 "will often cause display errors in the room directory.\n\n" +
                 "You can add your own <color=...> tags to choose colors yourself, but " +
                 "doing so will disable the automatic coloring of any keywords inside " +
                 "those tags. All other forms of rich text are supported normally.")]
        public string TypeText = "";

        // FOUR IMAGES, one per facing. The game picks by the room's drafted orientation,
        // so a single picture shows the same thing whichever way the room is turned.
        //
        // There is no separate "icon". Measured across all 172 stock engines with texture
        // variables, RoomTemplate.Icon is one of these in 172 of 172 - always the north
        // one - so a ninth field could only ever disagree with the art.
        //
        // NOR IS THERE A SECOND SET. The engine has eight texture slots, not four: each
        // facing also has a `_textless` one, which the game puts on a `Textless overlay`
        // child of the map tile and shows only on handheld platforms (an `isHandheld`
        // bool set from `FurySdkCheckPlatformId`). Both layers are applied every time;
        // on desktop the overlay is inactive, which is why the map shows this art.
        //
        // Authoring for it is DEFERRED - see ROADMAP.md. Whether it is reachable at all
        // outside a handheld build is unverified, and a field for an unproven feature is
        // how dead settings accumulate. Each facing's art is used for both slots.

        // DECLARED IN ROTATION ORDER - N, E, S, W - because that is 0/90/180/270, which
        // is how BpRoomEditor labels them. The FIELD NAMES stay compass words: Unity
        // matches serialised data by name, so renaming them would blank the art on every
        // room already authored, while reordering costs nothing.
        //
        // The degrees are not a convention we chose. Measured off the rotators' own
        // `Direction Sort` tables (live, 2026-08-09): a door label beginning N routes to
        // the branch setting `PLAN4 - ROTATION AMOUNT` = 0 and the N map texture, E to
        // 90, S to 180, W to 270. Same table on all six rotators.
        public Texture2D CardNorth;
        public Texture2D CardEast;
        public Texture2D CardSouth;
        public Texture2D CardWest;

        // THIS IS THE ONLY RARITY SETTING. The engine's separate RARITY string is the
        // room's CURRENT rarity, which the game shifts at runtime, and the exporter
        // derives it from this so the card can never display a tier the room does not
        // actually draw from. Rarity is a DRAW WEIGHT: it never adds the room to a pool
        // or removes it from one.
        [Header("Drafting")]
        [Tooltip("The rarity of the room, before any modifications from Conservatory or " +
                 "other things. This is weighted to be far more impactful in early days.")]
        public RoomRarity BaseRarity = RoomRarity.Commonplace;

        [Tooltip("How many gems the room costs to draft. 0 is free.")]
        public int GemCost;

        // ------------------------------------------------------------------------
        // ADVANCED. RotatorTarget through IsDeadEnd is drawn inside a collapsed foldout
        // by BpRoomEditor, and those four fields are CONTIGUOUS so that grouping is a
        // range rather than a lookup. Adding a field here puts it in Advanced; adding one
        // above does not. (The two consts that follow IsDeadEnd are not serialised, so
        // they are invisible to that range and to the inspector alike.)
        //
        // These are what `Create Room` decides for you. Changing one by hand can produce
        // a room that is offered where its doors cannot connect, or one that is never
        // offered at all - and neither says anything at runtime.
        // ------------------------------------------------------------------------

        // WHAT MAKES A WRONG VALUE DANGEROUS. Rotator, walls and doors are one decision -
        // Create Room sets all three together, and changing this alone will disagree with
        // the doors actually built:
        //
        //   Dead End   walls C/D/C/C   no doors
        //   Straight   walls D/D/C/C   N,S
        //   Corner     walls C/D/C/D   S,W
        //   T          walls C/D/D/D   S,E,W
        //   FourWay    walls D/D/D/D   N,S,E,W
        //
        // THE TWO EXAMPLES IN THE TOOLTIP ARE MEASURED, live 2026-08-10, against the
        // authored prefill of the eighteen placement lists. Both rooms sit in exactly two
        // of them, a matched advance/retreat pair on opposite wings, where an ordinary
        // room like CLOSET is in nine:
        //
        //   PATIO         T rotator       N Creep West Wing -> WW,  S Creep East Wing -> WE
        //   BOILER ROOM   Corner rotator  N Creep East Wing -> NN,  S Creep West Wing -> NS
        //
        // In each pair the two labels share the FIRST letter - the image the draft card is
        // drawn from, so the card always shows the room the same way up - while the SECOND
        // letter is the map image and the rotation, and there the pair MIRRORS:
        //
        //   PATIO on the west wing -> W map, 270    on the east wing -> E map,  90
        //
        // which is "the open side faces outwards" exactly. Both wings, opposite quarter-
        // turns, same relative direction. An earlier draft of this tooltip said "facing
        // west", reading the locked DRAFT letter and missing that the map letter is what
        // turns the room.
        //
        // The wings were confirmed positionally rather than by name, since `EASTTWING` is
        // misspelled and could have been a typo: the west lists sit on tiles 1/6/.../41 and
        // the east ones on 5/10/.../45, two distinct columns of a five-wide board.
        [Tooltip("The room's expected shape. Modifying this can leave the player staring " +
                 "at a wall instead of a doorway after draft. The only reason to modify " +
                 "this is either if you added additional doors, or if you want an " +
                 "unexpected draft pattern.\n\n" +
                 "For base game examples of unusual draft patterns: the Patio uses a T " +
                 "rotator despite having only two doors but can only be drafted along " +
                 "the East and West Wings from specific directions, functionally locking " +
                 "the open side into facing outwards; the Boiler Room uses a Corner " +
                 "rotator with only valid placements that ensure that players do not " +
                 "enter from the power-locked door.")]
        public RoomRotator RotatorTarget = RoomRotator.DeadEnd;

        // Pools also constrain SHAPE - nothing outside the middle of the house carries a
        // four-way room. Presented as a checklist by BpRoomEditor; the strings are the
        // game's own pool names, misspellings included.
        [Tooltip("The various positions and orientations in which this room can be " +
                 "drafted. At least one is required, or it is never offered.")]
        public string[] Pools = { "CENTER - Tier 1" };

        // A pool is a list, so this is literally a count of entries in it. Higher
        // multiplies draw odds - useful as a testing aid, and it will contaminate any
        // measurement taken of the pools while it is above 1.
        [Tooltip("How many total copies of this room are able to be drafted in a single " +
                 "day. All existing rooms use 1.")]
        [Min(1)]
        public int RoomCount = 1;

        // Normally implied by the rotator, and Create Room sets it from the shape - but
        // only as a default. `Dead End` follows the rotator on 37 of 43 stock rooms and
        // the other six are real: CHAMBER OF MIRRORS and SECRET PASSAGE carry the token
        // without a dead-end rotator, while ROOM 8, ROOM 46, THRONE ROOM and TUNNEL are
        // dead ends that omit it.
        [Tooltip("Whether the game adds this to the Dead End list and gives it the Dead " +
                 "End type line in the Room Directory. This normally aligns with the " +
                 "rotator, except in rare situations where a room is treated as a 'dead " +
                 "end' by the rotator but has additional doors, such as the Hall of " +
                 "Mirrors.")]
        public bool IsDeadEnd;

        // ROOM TYPE IS NOT AUTHORABLE, and it is a const rather than a hidden field so a
        // scene saved when it WAS editable cannot carry a stale value - the same reasoning
        // as GridFootprint below.
        //
        // Generic covers 147 of the game's 158 rooms. The other eleven are special cases
        // (Entrance, Garage, Border_buster and so on) and we have not established what any
        // of them actually changes - `Border_buster` is the only one whose effect is even
        // guessed at, and that guess came from disproving a different theory about
        // RoomSize. Offering a dropdown of values whose consequences we cannot describe is
        // how dead settings accumulate.
        //
        // The exporter still WRITES this, so the manifest is unchanged and the API keeps
        // receiving an explicit value. See ROADMAP.md, "What RoomType selects".
        public const string RoomType = "Generic";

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

        // THE FALLBACK MATERIAL IS NOT AUTHORABLE EITHER, and for the same reason as
        // RoomType: a const, so no scene can carry a stale value from when it was a field.
        //
        // The SAFETY NET IS UNTOUCHED - only the choice of material went away. The API
        // paints any renderer whose slot 0 is empty, and defaults to exactly this string
        // when the manifest omits it, so behaviour is identical for every room that never
        // changed the default. Export-time validation is the stronger of the two nets and
        // does not depend on this at all: it walks EVERY material slot, where the runtime
        // fallback only inspects slot 0.
        //
        // Removed because it is complexity on an already complex component with no
        // demonstrated use. A room that wants a different look assigns materials to its
        // meshes; the fallback exists to make an UNASSIGNED mesh obviously wrong, which is
        // a job with one right answer. The default is a game material and an ATLAS, so on
        // meshes whose UVs were not made for it, it looks like a jumble of symbols - that
        // is the point.
        public const string FallbackMaterial = "Bequest__MasterMaterial";

        [Header("PlayMaker")]

        // RETIRED, AND KEPT ONLY AS A TRIPWIRE.
        //
        // FSMs are components now - `Blue Prince/FSM` on the object that should carry one,
        // so the parent is the target and there is no path to keep in step. This array is
        // no longer read by the exporter.
        //
        // It is not DELETED because Unity matches serialised data by NAME: removing the
        // field would drop the entries from every room already authored, and those rooms
        // would then export cleanly with no FSMs at all and no warning. Keeping it means
        // ExportValidation can see the leftovers and refuse, which is the loud failure.
        //
        // It stays VISIBLE for the same reason - an author who hits that error has to be
        // able to find these and clear them.
        [Tooltip("RETIRED - do not use. FSMs are components now: add a 'Blue Prince/FSM' " +
                 "to the object that should carry one.\n\n" +
                 "This array is no longer exported. It is still here so a room authored " +
                 "before the change fails loudly instead of silently shipping without its " +
                 "FSMs. If anything is listed here, move each entry to a component on its " +
                 "target object and then empty this list.")]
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
