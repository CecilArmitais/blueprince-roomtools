using System.Collections.Generic;
using System.Text;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// The seven card categories. Exactly one is normal - 106 of 112 stock engines carry
    /// one, three carry two, and AQUARIUM carries all seven because it counts as every
    /// type. Multi-select is therefore offered, not prevented.
    /// </summary>
    public enum RoomCategory
    {
        Blueprint,
        Bedroom,
        Hallway,
        GreenRoom,
        Shop,
        RedRoom,
        Blackprint,
    }

    /// <summary>
    /// Tokens that lead the type line. Uncoloured in stock data except Puzzle.
    /// These are draft BEHAVIOUR, not categories, and the curse counters ignore them.
    ///
    /// EXACTLY ONE, OR NONE. All 112 stock engines carry one or none, and a room carrying
    /// two was tested in game 2026-08-12: the line read
    /// `Mechanical, Drafting, Green Room, Hallway` and **only Mechanical drew an icon.
    /// Drafting drew none at all.**
    ///
    /// That result retires the reasoning this comment used to carry - that because every
    /// read is `StringContains` against the raw line, each token is found independently
    /// and a combination behaves as the union. The GAMEPLAY reads may well still behave
    /// that way; the CARD does not, and a keyword whose icon is silently missing is not a
    /// keyword an author should be offered.
    ///
    /// It also retires a prediction made here: that the leading pad would be the problem,
    /// since `Colourise` applies one pad to the first token only and the second would go
    /// unpadded. Padding turned out to be irrelevant - the second icon is not drawn, so
    /// there is nothing to overlap. See `games/blue-prince/drafting-pipeline.md`.
    /// </summary>
    public enum RoomBehaviour
    {
        Drafting,
        Mechanical,
        Tomorrow,
        Puzzle,
        Spread,
        Entry,
        Permanent,
    }

    // RoomRarity MOVED to Runtime/RoomEnums.cs. BpRoom needs it, BpRoom is in the
    // runtime assembly, and a runtime assembly cannot reference an editor one. The
    // profile below still uses it - editor code can see runtime types.


    /// <summary>
    /// Everything the Create Room form collects beyond shape, and the two strings it
    /// derives: the picker pool list and the card's type line.
    ///
    /// WHY THESE CONTROLS AND NOT OTHERS. The membership model has seven axes; this is the
    /// reduced set, and each reduction is evidenced in
    /// `games/blue-prince/drafting-pipeline.md`:
    ///
    /// - RARE vs COMMON is not a control, and neither is gem membership. Decompiling
    ///   `RoomDraftContext` settled it: the assembler hands C# all four of its lists at
    ///   once, and `CreateDeck` re-derives BOTH axes from the room itself - the band from
    ///   `BaseRarity`, the cost from `GemCost > 0`. Which list a room arrived in is
    ///   discarded. A pool name therefore decides WHERE the room can appear and nothing
    ///   else, so one entry per assembler is the whole of membership.
    /// - N/S PIERCE is ONE control, because a north-pierce tile and a south-pierce tile
    ///   load the SAME candidate lists: both assemblers set Array 1 = SOUTH PIERCE and
    ///   Array 2 = NORTH PIERCE, differing only in Array 1 G. A room in either list is
    ///   therefore a candidate in both directions, so two controls would imply a
    ///   distinction the game does not make.
    ///   East and west ARE separate assemblers and stay separate controls.
    /// - THE FRONT AND BACK ROWS SHARE A CONTROL, but NOT for the reason this file used
    ///   to give. The old claim was that the game treats them as an inseparable pair;
    ///   that was untested and it is false. `FRONT - Tier 1` is named only by rank-1
    ///   tiles and `FRONTBACK - RARE` only by rank 9/10, no tile names both, and neither
    ///   assembler reads the other's exclusive feed.
    ///   They share a control because the THIRD pool on it cannot be split: `SOUTH
    ///   PIERCE` serves both boundaries and sits at rank 2 and rank 8, so a front-only
    ///   room would still be offered at the back of the house. A control that separates
    ///   two of three pools is worse than one that separates none, because it reads as a
    ///   guarantee. The room component's checklist addresses each pool individually and
    ///   is where a room is actually confined.
    /// - TIER is dropped. All three CENTER tiers load the same four lists, so which one a
    ///   tile names cannot change what is drawn.
    /// - CORNER is dropped. Every `CORNER` pool member is a dead end or a corner by
    ///   rotator, so the shape already decides it.
    /// - GEM COST is the PRICE, and only the price. It no longer steers pool choice.
    ///
    /// The result is still a deliberate SUPERSET: it ticks every region the shape allows,
    /// and an author who wants the room confined unticks the rest. Trimming an over-broad
    /// list is the easy edit; noticing a room never appears because nothing was ticked is
    /// not.
    ///
    /// (An earlier version of this model split each region into common/rare and free/gem
    /// variants, and quoted a 94%-precision/99.7%-recall fit against stock membership.
    /// That figure measured agreement with how the SHIPPED rooms are filed, which is not
    /// what this now aims at - it targets assemblers directly - so the number is gone
    /// rather than restated.)
    /// </summary>
    public struct RoomProfile
    {
        // ONE CONTROL, COVERING THREE ASSEMBLERS: the front row, the back row, and
        // piercing out through the north/south boundary.
        //
        // The ROWS are separable and this used to claim otherwise - see the census on
        // `For` - so this was briefly split into AllowFrontRow/AllowBackRow. That split is
        // REVERTED, because the third pool defeats it: `SOUTH PIERCE` is the exclusive
        // feed for an assembler pair that serves BOTH boundaries, and its tiles sit at
        // rank 2 AND rank 8 (measured live 2026-08-10: tiles 7/9 south, 37/38/39 north).
        // So a "front row only" room built here would still be offered near the back of
        // the house through the pierce - confinement the checkbox implied and could not
        // deliver.
        //
        // The rows remain separable where separating them WORKS: the room component's
        // Room Pools checklist, which addresses each pool individually.
        public bool AllowNorthSouth;
        public bool AllowEast;
        public bool AllowWest;
        public bool AllowCentre;

        /// <summary>
        /// `RoomTemplate.BaseRarity`. A DRAW WEIGHT, applied once a pool has already been
        /// chosen - it never adds the room to a pool or removes it from one. This is the
        /// only rarity control there is; the form used to carry a second "rare pools"
        /// toggle beside it, which the assembler findings retired.
        /// </summary>
        public RoomRarity Rarity;

        public int GemCost;
        public bool OuterRoom;

        public List<RoomCategory> Categories;

        /// <summary>
        /// The room's ONE behaviour token, or null for none. Categories stay a list -
        /// AQUARIUM carries all seven - but behaviours cannot: a second one's icon is not
        /// drawn (measured in game 2026-08-12), so this was changed from a
        /// `List&lt;RoomBehaviour&gt;` to make the unsupported state unrepresentable rather
        /// than merely discouraged.
        /// </summary>
        public RoomBehaviour? Behaviour;

        public bool Addition;

        /// <summary>
        /// Every direction on, which is the widest set the shape allows rather than a
        /// claim that stock rooms are drafted everywhere. Trimming an over-broad list is
        /// the easy edit; noticing a room never appears because nothing was ticked is not.
        /// </summary>
        public static RoomProfile Default()
        {
            return new RoomProfile
            {
                AllowNorthSouth = true,
                AllowEast = true,
                AllowWest = true,
                AllowCentre = true,
                // Explicit: default(RoomRarity) is 0, which is not one of the four bands.
                Rarity = RoomRarity.Commonplace,
                Categories = new List<RoomCategory> { RoomCategory.Blueprint },
                // Behaviour stays null - most rooms carry none.
            };
        }

        /// <summary>
        /// The 1-4 the game stores. Kept for anything that wants the number; BpRoom now
        /// takes <see cref="Rarity"/> itself, so the enum survives the round trip rather
        /// than being flattened and re-widened.
        /// </summary>
        public int BaseRarity { get { return (int)Rarity; } }

        public bool Gem { get { return GemCost > 0; } }
    }

    /// <summary>
    /// Derives pool membership and the card type line from a shape plus a RoomProfile.
    ///
    /// EVERY POOL NAME HERE IS COPIED FROM THE LIVE GAME, not spelled from the family
    /// name, because three of them are misspelled in the shipped data and a "corrected"
    /// string silently names a pool that does not exist:
    ///
    ///     EDGE RETREAT EASTTWING -  G     double T, and TWO spaces before G
    ///     EDGE RETREAT WESTWING -  G      TWO spaces before G
    ///     FRONTBACK G - RARE              G before the dash, unlike every other pool
    ///
    /// Read from the 33 proxies under `UntouchedPickers` (2026-08-07, live); three of
    /// those - `MirrorExecute`, `TempArray1`, `TempArray2` - are scratch buffers and not
    /// membership pools, leaving the 30 below.
    /// </summary>
    public static class RoomPools
    {
        /// <summary>
        /// The outer-room pool. `OUTER ROOMS`, NOT `STANDALONE ARRAY` — the two proxies
        /// carry identical stock contents, which is exactly why this was wrong until
        /// 2026-08-13.
        ///
        /// `OuterDraftManager.InitialRoomList` is the `OUTER ROOMS` proxy, and
        /// `InitializeOutput` copies its entries into the draft. `STANDALONE ARRAY` has two
        /// PlayMaker readers in the whole game and neither is a draw — the Rustic Door
        /// indexes it POSITIONALLY to find yesterday's room, and `HOVER TILE` tests
        /// membership. A room registered there is never offered.
        ///
        /// This pool is also handled differently on the API side: the outer draft calls
        /// `Awake()` on the proxy every time, which discards the live list and refills it
        /// from the prefill, so a member has to be written to `preFillGameObjectList`.
        /// Interior pools are the reverse and must stay on the live list. See
        /// `games/blue-prince/drafting-pipeline.md`.
        /// </summary>
        public const string Standalone = "OUTER ROOMS";

        // THE ELEVEN ASSEMBLERS, and the one list each is reached through.
        //
        // 15 pools carry an assembler FSM, but three pairs/triples load an identical SET
        // of lists and are therefore the same assembler: CENTER Tier 1/2/3 collapse to
        // one, CORNER Tier 1 and CORNER RARE to one, NORTH and SOUTH PIERCE to one. That
        // leaves 11 real ones - the true room pools - and each has at least one EXCLUSIVE
        // feed, a list no other assembler reads. Those are the eleven below.
        //
        //   assembler                 exclusive feed used here      control
        //   CENTER                    CENTER - Tier 1               Centre
        //   CORNER                    CORNER - Tier 1               shape
        //   FRONT                     FRONT - Tier 1                N/S
        //   FRONTBACK                 FRONTBACK - RARE              N/S
        //   N/S PIERCE                SOUTH PIERCE                  N/S
        //   EDGEPIERCE EAST           EDGEPIERCE EAST               East
        //   EDGEPIERCE WEST           EDGEPIERCE WEST               West
        //   EDGE ADVANCE EASTWING     EDGE ADVANCE EASTWING - G     East
        //   EDGE RETREAT EASTTWING    EDGE RETREAT EASTTWING -  G   East
        //   EDGE ADVANCE WESTWING     EDGE ADVANCE WESTWING - G     West
        //   EDGE RETREAT WESTWING     EDGE RETREAT WESTWING -  G    West
        //
        // IGNORE THE `G` AND `RARE` IN THOSE NAMES. They describe the SLOT the list feeds,
        // not the rooms in it, and C# re-derives band and cost from the room. A free
        // Commonplace room in `EDGE ADVANCE EASTWING - G` lands in the free Commonplace
        // deck. This is not a workaround: the four wing assemblers have no non-`G`
        // exclusive feed at all, so without it they cannot be addressed SEPARATELY - only
        // as a pair per wing, through the shared `EDGECREEP EAST`/`WEST` lists that both
        // the advance and the retreat assembler read.
        //
        // The lists NOT used here are the shared ones - EDGECREEP EAST/WEST, EDGEPIERCE G,
        // the EDGECREEP and EDGEPIERCE RARE pairs, FRONT - Tier 1 G, FRONTBACK G - RARE,
        // FRONT - EMPTY. Each is read by 2-4 assemblers, so an entry leaks into regions
        // the author did not tick.
        //
        // The direction words name the tile a door leads FROM, which is why FRONT and
        // FRONTBACK sit under north/south despite being reached by `E/W Creep`: they are
        // the front and back ROWS. See the door-label table in drafting-pipeline.md.

        // ------------------------------------------------------------------
        // NAMING POOLS FOR AUTHORS
        //
        // The internal names are the designers' shorthand for a MOVE across the board -
        // "creep" is sliding along a row or column, "pierce" is drafting outward through
        // the boundary, "advance" and "retreat" are north and south along a wing - and
        // none of that is guessable from the string.
        //
        // Both the names and the descriptions below are stated as WHERE THE ROOM ENDS UP,
        // because that is the question an author is actually asking. That framing is only
        // safe because it was measured: a tile's `<Direction>PlanPick` names the pool for
        // the room placed on its NEIGHBOUR, so a pool's reach is its set of DESTINATIONS,
        // not the tiles that name it. Censused live 2026-08-10 over all 45 grid tiles,
        // with positions read off the transforms rather than derived:
        //
        //   Central      cols 2-4, ranks 2-8         (21 tiles)
        //   Corners      tiles 1, 5, 41, 45
        //   Front E/W    tiles 2, 4                  Back E/W   tiles 42, 44
        //   Front N/S    tiles 2, 4 from the north   Back N/S   tiles 42, 44 from the south
        //   East wing    col 5, ranks 2-8            West wing  col 1, ranks 2-8
        //
        // TILES 3 AND 43 ARE NEVER A DESTINATION - zero occurrences across all 15 pools,
        // every approach to them authored `ABORT`. They are the front and back centres,
        // and the two rooms that are engine-defined but sit in ZERO placement feeds are
        // ENTRANCE HALL and ANTECHAMBER. Hence "non-entrance hall" and "non-antechamber"
        // in the descriptions, and hence TWO central tiles per row rather than three.
        //
        // A room in a CENTER or CORNER list reaches more than the tiles naming that list,
        // which is why those two descriptions are the broadest here: every CENTER
        // assembler sets `Array 1 := CENTER - Tier 1` and `CORNER - RARE`'s sets
        // `Array 1 := CORNER - Tier 1`, so one entry serves the whole family.
        //
        // THERE IS NO "costs gems" OR "rare find" TAG. An earlier version read the `G` and
        // `RARE` out of the pool name and appended one. That was always a statement about
        // the LIST rather than the room, and it is plainly wrong now: this tool files free
        // Commonplace rooms into `EDGE ADVANCE EASTWING - G` and `FRONTBACK - RARE`
        // deliberately, because those are the only exclusive feeds those assemblers have.
        // "(rare find, costs gems)" on a free common room would contradict the Gem Cost
        // and Rarity fields sitting next to it.
        // ------------------------------------------------------------------

        /// <summary>
        /// Short author-facing NAME for a pool. Pair it with <see cref="Explain"/>, and
        /// keep the real pool string reachable too - the `Pools` list on the room
        /// component holds those strings, so an author hand-editing later has to
        /// recognise them.
        /// </summary>
        public static string Describe(string pool)
        {
            if (pool == Standalone)                          return "Outer Room";
            if (pool.StartsWith("CENTER"))                   return "Central";
            if (pool.StartsWith("CORNER"))                   return "Corners";
            // FRONTBACK IS TESTED FIRST because "FRONTBACK".StartsWith("FRONT") is true.
            // The two are the back and front rows respectively, and are DISJOINT despite
            // the first name reading as though it covered both.
            if (pool.StartsWith("FRONTBACK"))                return "Back drafted from the East/West";
            if (pool.StartsWith("FRONT"))                    return "Front drafted from the East/West";
            // Advance is northward travel, so the room is approached FROM the south.
            if (pool.StartsWith("EDGE ADVANCE EAST"))        return "East Wing drafted from the South";
            if (pool.StartsWith("EDGE ADVANCE WEST"))        return "West Wing drafted from the South";
            if (pool.StartsWith("EDGE RETREAT EAST"))        return "East Wing drafted from the North";
            if (pool.StartsWith("EDGE RETREAT WEST"))        return "West Wing drafted from the North";
            if (pool.StartsWith("EDGEPIERCE EAST"))          return "East Wing drafted from the West";
            if (pool.StartsWith("EDGEPIERCE WEST"))          return "West Wing drafted from the East";
            // Both N/S pierce lists name ONE place, because each assembler loads BOTH
            // lists - neither can promise a single wall. See the note on `For`.
            if (pool.StartsWith("NORTH PIERCE"))             return "Front & Back drafted from the North/South";
            if (pool.StartsWith("SOUTH PIERCE"))             return "Front & Back drafted from the North/South";
            // SHARED LISTS. Not offered in the checklist - each is read by 2-4 assemblers,
            // so an entry leaks into regions the author did not pick. Named only so a
            // hand-edited room shows something legible.
            if (pool.StartsWith("EDGECREEP EAST"))           return "East Wing (shared list)";
            if (pool.StartsWith("EDGECREEP WEST"))           return "West Wing (shared list)";
            if (pool.StartsWith("EDGECREEP"))                return "Both Wings (shared list)";
            if (pool.StartsWith("EDGEPIERCE"))               return "Both Wings (shared list)";
            return pool;
        }

        /// <summary>
        /// The sentence explaining what <see cref="Describe"/> names. Every claim here is
        /// measured; see the destination census in the block above.
        /// </summary>
        public static string Explain(string pool)
        {
            if (pool == Standalone)
                return "The Outer Room pool.";
            if (pool.StartsWith("CENTER"))
                return "The central three columns, excluding the front and back rows.";
            if (pool.StartsWith("CORNER"))
                return "The four corner tiles of the house.";
            if (pool.StartsWith("FRONTBACK"))
                return "The two non-antechamber tiles at the back of the house, when " +
                       "drafted from the east or west.";
            if (pool.StartsWith("FRONT"))
                return "The two non-entrance hall tiles at the front of the house, when " +
                       "drafted from the east or west.";
            if (pool.StartsWith("EDGE ADVANCE EAST"))
                return "The East Wing tiles, excluding the corners, when drafted from the south.";
            if (pool.StartsWith("EDGE ADVANCE WEST"))
                return "The West Wing tiles, excluding the corners, when drafted from the south.";
            if (pool.StartsWith("EDGE RETREAT EAST"))
                return "The East Wing tiles, excluding the corners, when drafted from the north.";
            if (pool.StartsWith("EDGE RETREAT WEST"))
                return "The West Wing tiles, excluding the corners, when drafted from the north.";
            if (pool.StartsWith("EDGEPIERCE EAST"))
                return "The East Wing tiles, excluding the corners, when drafted from the west.";
            if (pool.StartsWith("EDGEPIERCE WEST"))
                return "The West Wing tiles, excluding the corners, when drafted from the east.";
            if (pool.StartsWith("NORTH PIERCE") || pool.StartsWith("SOUTH PIERCE"))
                return "The two non-entrance hall tiles at the front of the house when " +
                       "drafted from the north and the two non-antechamber tiles at the " +
                       "back of the house when drafted from the south. This is a shared " +
                       "pool that cannot be split.";
            if (pool.StartsWith("EDGECREEP") || pool.StartsWith("EDGEPIERCE"))
                return "A shared list, read by several parts of the house at once. Not " +
                       "offered as a choice, because an entry here reaches places you " +
                       "did not pick.";
            return "Not a pool this tool recognises.";
        }

        /// <summary>
        /// Pools this room should be pre-ticked into - ONE per reachable assembler, never
        /// more. Never null; may be empty.
        ///
        /// Only shape and direction are read. `GemCost` and `Rarity` are deliberately NOT
        /// consulted: C# re-derives both from the room after the assembler has handed over
        /// its lists, so branching on them here can only change WHICH NAME reaches a given
        /// assembler - or miss one entirely.
        ///
        /// The previous version branched on both, and every setting of them missed a
        /// different assembler. Measured over a dead end with all directions ticked:
        ///
        ///     free  + common   8 pools   10/11   no FRONTBACK   <- the common case
        ///     free  + rare     6 pools   10/11   no FRONT
        ///     gem   + common   8 pools   10/11   no NS-PIERCE
        ///     gem   + rare    10 pools   11/11
        ///     this version    11 pools   11/11   for every room
        ///
        /// The free-and-common gap is the one that mattered, because it is what an author
        /// gets by default: `FRONTBACK`'s only unshared feed is `FRONTBACK - RARE`, which
        /// the old code emitted only when "rare pools" was ticked, so a free Commonplace
        /// room could never be drafted onto the back row.
        /// </summary>
        public static string[] For(RoomShape shape, RoomProfile p)
        {
            var pools = new List<string>();

            // A 4-way has exactly one positional home. CORNER, every PIERCE family,
            // FRONT, FRONTBACK, EDGECREEP and EDGE ADVANCE/RETREAT all carry zero 4-ways
            // in the baseline, so anything but CENTER is unreachable.
            var fourWay = shape == RoomShape.FourWay;
            // The PIERCE families carry zero straights as well as zero 4-ways.
            var straight = shape == RoomShape.Straight;
            var cornerShape = shape == RoomShape.DeadEnd || shape == RoomShape.Corner;

            // ---- CENTER: the middle of the board. All three of its tiers load the same
            // four lists, so Tier 1 is not a choice about rarity - it is just the one of
            // the six that is easiest to read back.
            //
            // ONE CENTER LIST, NEVER TWO. Whichever CENTER pool a tile names, its assembler
            // copies Tier 2 AND Tier 3 into the `Center Rare` buffer unconditionally. A
            // room in two of those lists is therefore enqueued TWICE and draws at roughly
            // double weight - silently, with nothing in the data looking wrong. Emitting
            // exactly one entry is what prevents it.
            if (p.AllowCentre) pools.Add("CENTER - Tier 1");

            if (!fourWay)
            {
                // ---- CORNER: the four corner tiles. It has no control of its own - every
                // `CORNER` member is a dead end or a corner by rotator, so the shape
                // decides eligibility - but it is still gated on the PERIMETER ticks.
                //
                // Not on Centre: a corner tile is on a row and on a wing, never in the
                // middle. Without this gate, unticking every area left the room in corners
                // and only corners, which is not what "leave them all on unless you want
                // the room confined" leads an author to expect. It also made the empty-list
                // warning unreachable for the two shapes most likely to hit it.
                if (cornerShape && (p.AllowNorthSouth || p.AllowEast || p.AllowWest))
                    pools.Add("CORNER - Tier 1");

                // ---- The front and back rows, plus piercing out through them.
                //
                // > CORRECTED - this said "the rows are a pair the game never separates"
                // > and gated all three pools on ONE control. That was wrong, and it was
                // > never measured; it was a rationalisation of there being one checkbox.
                // > FRONT and FRONTBACK are FULLY DISJOINT. Censused live 2026-08-10 over
                // > all 46 pool-carrying grid tiles:
                // >
                // >     FRONT - Tier 1      2 assignments   Tile 1, Tile 5      both rank 1
                // >     FRONTBACK - RARE    7 assignments   Tiles 41-46         rank 9/10
                // >
                // > No tile names both, and neither assembler loads the other's exclusive
                // > feed (read off both FSMs live: FRONT takes Array 1 from itself,
                // > FRONTBACK from itself, and they share only `FRONT - Tier 1 G`,
                // > `FRONT - EMPTY` and `FRONTBACK G - RARE`, none of which this tool
                // > writes into). So a room can sit on the back row and not the front, or
                // > the reverse, and being in both is one entry per tile rather than two.
                // ALL THREE UNDER ONE CONTROL, and it is the PIERCE that forces it.
                //
                // The rows would separate cleanly. `SOUTH PIERCE` does not: it is the
                // exclusive feed for an assembler PAIR that serves both boundaries. Read
                // off both FSMs live 2026-08-10 -
                //
                //     NORTH PIERCE -> {SOUTH PIERCE, NORTH PIERCE G, NORTH PIERCE, NORTH PIERCE G}
                //     SOUTH PIERCE -> {SOUTH PIERCE, SOUTH PIERCE,   NORTH PIERCE, NORTH PIERCE G}
                //
                // - both membership lists appear in BOTH sets, so neither addresses one
                // direction alone. That is the exact opposite of FRONT/FRONTBACK, where
                // neither assembler reads the other's feed.
                //
                // And it is not a technicality: the pierce tiles are at rank 2 (7, 9, via
                // `Edge Pierce S`) and rank 8 (37, 38, 39, via `Edge Pierce N`), which is
                // near the FRONT and near the BACK. A front-only room would still be
                // offered at the back through this pool. Splitting the control would have
                // promised a confinement it could not deliver, so the single control
                // stands and the Room Pools checklist is where a room is genuinely
                // confined.
                if (p.AllowNorthSouth)
                {
                    pools.Add("FRONT - Tier 1");
                    pools.Add("FRONTBACK - RARE");
                    if (!straight) pools.Add("SOUTH PIERCE");
                }

                // ---- Each wing: advancing north, retreating south, and piercing out
                // sideways. Advance and retreat are separate assemblers even though they
                // load an identical free list, because each also loads its own `- G` one.
                if (p.AllowEast)
                {
                    pools.Add("EDGE ADVANCE EASTWING - G");
                    pools.Add("EDGE RETREAT EASTTWING -  G");
                    if (!straight) pools.Add("EDGEPIERCE EAST");
                }
                if (p.AllowWest)
                {
                    pools.Add("EDGE ADVANCE WESTWING - G");
                    pools.Add("EDGE RETREAT WESTWING -  G");
                    if (!straight) pools.Add("EDGEPIERCE WEST");
                }
            }

            // ---- Outer rooms draft through the Rustic Door, which points all four picker
            // slots at STANDALONE ARRAY. Not a separate PICKER - measured live, the same
            // The Puller stage fills all four cost decks from it - just a flat feed.
            if (p.OuterRoom && CanBeOuter(shape, p.GemCost)) pools.Add(Standalone);

            return pools.ToArray();
        }

        /// <summary>
        /// Dead end, and no gem cost. Both gates, for reasons that are unrelated to each
        /// other.
        ///
        /// SHAPE: all eight stock outer rooms are dead ends.
        ///
        /// GEM COST: a priced outer room CRASHES THE GAME when it lands in draft slot 1.
        /// Reproduced in play, then traced - slot 1 is under-implemented in two independent
        /// ways and nothing constrains which slot a pool member lands in:
        ///
        ///   - `DRAFT PLAN 1`'s FSM has 7 states against 42 on plans 2 and 3, and no gem
        ///     handling anywhere in them. Plan 2 has a `2 Gem Pay` state; plan 1 has no
        ///     counterpart.
        ///   - `Gem Dare Check` reads `Plan 2 Gems Total` and `Plan 3 Gems Total`. There is
        ///     no `Plan 1 Gems Total` for it to read.
        ///   - The interior picker has `GEM ODDS - 2ND SLOT` and `GEM ODDS - 3RD SLOT` and
        ///     no first-slot equivalent.
        ///
        /// The game never trips this because its own route for putting a non-stock room in
        /// the outer draft - the Monk blessing - is gated on `$SLOT > 2` in `SLOT 2`, so it
        /// only ever reaches slot 3. Our pool registration has no such restriction.
        ///
        /// NOT the original reason, which was wrong. That said "the outer draft has no gem
        /// deck, so a priced outer room is unsatisfiable" - inferring a cost capability
        /// from deck wiring, the same step this project already retired for the interior.
        /// Gem costs on outer rooms DO work; they were watched being charged in slots 2 and
        /// 3. The gate is here because we cannot keep a room out of slot 1, not because the
        /// game cannot price it.
        ///
        /// Lifting this needs slot 1 handled - see ROADMAP, "Gem support for outer rooms".
        /// </summary>
        public static bool CanBeOuter(RoomShape shape, int gemCost)
        {
            return shape == RoomShape.DeadEnd && gemCost == 0;
        }

        // `RarityDeckWarning` lived here. It warned when the old "rare pools" toggle
        // disagreed with Rarity - rarity 1 in a `- RARE` pool, rarity 4 in a `Tier 1` one -
        // on the evidence that no shipped room is authored either way. Both warnings are
        // meaningless now: there is no second control to disagree with, and this tool
        // files every room into `FRONTBACK - RARE` and the `- G` wing lists regardless of
        // its band, because C# reads the band off the room rather than off the list.

        /// <summary>
        /// <summary>
        /// Why the outer checkbox is off, or null when it is available.
        ///
        /// The gem message says the room would CRASH, not that it would not appear. The
        /// wording it replaces - "the game does not support this" - reads as a missing
        /// feature, and an author who tried it anyway would find the room drafting fine
        /// most of the time and taking the game down on the draws that land in slot 1.
        /// </summary>
        public static string OuterBlockedReason(RoomShape shape, int gemCost)
        {
            if (shape != RoomShape.DeadEnd && gemCost != 0)
                return "Outer Rooms have to be dead ends, and cannot cost gems - a priced " +
                       "outer room crashes the game when it is offered in the first draft slot.";
            if (shape != RoomShape.DeadEnd)
                return "Outer Rooms have to be dead ends.";
            if (gemCost != 0)
                return "Outer Rooms cannot cost gems. The cost itself works, but the first " +
                       "draft slot has no way to charge it and the game crashes when a " +
                       "priced room lands there. Nothing can keep a room out of that slot.";
            return null;
        }
    }

    /// <summary>
    /// Builds the card's TYPE line.
    ///
    /// Gameplay reads this string with `StringContains` and `StringCompare`, never a
    /// parser, so a `&lt;color=...&gt;` wrapper is not a substring boundary and MARKUP DOES
    /// NOT MATTER - only spelling does. Colour is emitted anyway so a custom room's card
    /// does not read as plainly wrong next to the stock ones.
    ///
    /// Slot order is measured over 112 stock engines by mean position within the line:
    /// behaviour 0.00, category 0.06-0.43, `Dead End` 0.85, `Addition`/`Outer Room` 1.00.
    /// </summary>
    public static class RoomTypeLine
    {
        // There was a second colour table here, `ColourOf(RoomCategory)`, used when Build
        // emitted markup directly. It is gone: `ColourOfToken` below is now the single
        // source, keyed by the token TEXT rather than the enum, because it also has to
        // serve tokens with no enum - Dead End, Addition, Puzzle - and a line typed by
        // hand. Two tables of the same seven colours is how they drift apart.
        //
        // For a category's colour, go through the token: ColourOfToken(TokenOf(c)).

        /// <summary>
        /// Where a category sits in the order the game prints them.
        ///
        /// Surveyed over 110 stock rooms (2026-08-08). The slot order - behaviour,
        /// category, shape, placement - is STRICT: not one room breaks it. Within the
        /// category slot the order below is consistent with every room that carries more
        /// than one, with no pairwise conflicts.
        ///
        /// EVIDENCE IS THIN AND WORTH KNOWING. Only three rooms carry two or more distinct
        /// categories, and only AQUARIUM (which carries all seven) shows the full sequence;
        /// MAID'S CHAMBER and THE ARMORY each corroborate one pair of it. So this is one
        /// room's order with two confirmations, not a rule proven across the set. It is
        /// used because matching the observed order costs nothing and guessing differently
        /// would make custom cards read unlike every stock one.
        ///
        /// The UI deliberately lists the checkboxes in a friendlier order (Blueprint
        /// first, being 56 of 110 rooms). Display order and emitted order are separate.
        /// </summary>
        public static int CategoryRank(RoomCategory c)
        {
            switch (c)
            {
                case RoomCategory.RedRoom:    return 0;
                case RoomCategory.GreenRoom:  return 1;
                case RoomCategory.Hallway:    return 2;
                case RoomCategory.Bedroom:    return 3;
                case RoomCategory.Shop:       return 4;
                case RoomCategory.Blackprint: return 5;
                case RoomCategory.Blueprint:  return 6;
            }
            return 99;
        }

        public static string TokenOf(RoomCategory c)
        {
            // `Green Room` and `Red Room` contain a space. StringContains cares.
            switch (c)
            {
                case RoomCategory.GreenRoom: return "Green Room";
                case RoomCategory.RedRoom:   return "Red Room";
            }
            return c.ToString();
        }

        /// <summary>
        /// `Dead End` follows the rotator on 37 of 43 stock rooms, so this is a good
        /// default and a wrong rule - CHAMBER OF MIRRORS and SECRET PASSAGE carry it
        /// without a dead-end rotator, and ROOM 8, ROOM 46, THRONE ROOM and TUNNEL are
        /// dead ends that omit it. The form pre-fills from this and lets it be overridden.
        /// </summary>
        public static bool DeadEndDefault(RoomShape shape)
        {
            return shape == RoomShape.DeadEnd;
        }

        /// <summary>
        /// The type line as PLAIN, comma-separated tokens - `Drafting, Blueprint, Dead End`.
        ///
        /// Colour is NOT applied here. It is added by the exporter, so the value sitting on
        /// the room component stays readable and an author can add or remove a keyword by
        /// typing a word rather than by editing markup. Nothing is lost: gameplay reads this
        /// string with `StringContains`, which never sees the colour tags anyway.
        /// </summary>
        public static string Build(RoomProfile p, bool deadEnd)
        {
            var parts = new List<string>();

            // Slot 1 - the behaviour, if there is one. At most ONE: a second token's icon
            // is not drawn, so the form offers a single choice. See RoomBehaviour.
            if (p.Behaviour.HasValue) parts.Add(p.Behaviour.Value.ToString());

            // Slot 2 - categories, sorted into the order the game prints them rather than
            // the order the author happened to tick them. NOT deduplicated: BUNK ROOM
            // carries `Bedroom` twice and counts as two bedrooms under StringContains,
            // so a repeat is meaningful authoring, not a typo.
            if (p.Categories != null)
            {
                var ordered = new List<RoomCategory>(p.Categories);
                ordered.Sort((a, b) => CategoryRank(a).CompareTo(CategoryRank(b)));
                foreach (var c in ordered) parts.Add(TokenOf(c));
            }

            // Slot 3 - shape.
            if (deadEnd) parts.Add("Dead End");

            // Slot 4 - placement. Addition, Outer Room and Objective never co-occur in
            // stock data, so this holds at most one.
            if (p.OuterRoom) parts.Add("Outer Room");
            else if (p.Addition) parts.Add("Addition");

            return string.Join(", ", parts.ToArray());
        }

        /// <summary>
        /// The leading pad a behaviour token needs so the game's own icon for it does not
        /// overlap the text, or null for a token that has no icon.
        ///
        /// Measured on the live game 2026-08-09 across every stock room whose type line
        /// leads with one of these. The shape is always the same - three ordinary spaces
        /// then ONE space at a token-specific size - and only the size varies:
        ///
        ///     Drafting    size 4    12 of 12 leading cases
        ///     Mechanical  size 5     7 of 8
        ///     Tomorrow    size 5    10 of 12
        ///     Puzzle      size 5     5 of 7
        ///     Spread      size 3     6 of 6
        ///     Entry       size 4     6 of 8   (BALLROOM and BEDROOM use 3)
        ///     Permanent   NO PAD     2 of 2   (ENTRANCE HALL, THE FOUNDATION, both flush)
        ///
        /// The minorities are not a different convention. They move a space across the
        /// size tag (`__&lt;size=4&gt; &lt;/size&gt;_Drafting`) for the same total width, or shrink
        /// the whole line with an outer `&lt;size&gt;` and pad in plain spaces to match - which
        /// is what AQUARIUM (electric eel) does at size 3.3 with its nine tokens.
        ///
        /// Non-behaviour lines carry no pad at all: `&lt;color=#0093ec&gt;Blueprint,&lt;/color&gt;
        /// Objective` starts flush. So this is per-token, not a global indent.
        /// </summary>
        public static string PadFor(string token)
        {
            switch (token)
            {
                case "Drafting":   return "   <size=4> </size>";
                case "Entry":      return "   <size=4> </size>";
                case "Mechanical": return "   <size=5> </size>";
                case "Tomorrow":   return "   <size=5> </size>";
                case "Puzzle":     return "   <size=5> </size>";
                case "Spread":     return "   <size=3> </size>";
            }
            // Permanent has no icon and no pad, and neither does any category token.
            return null;
        }

        /// <summary>
        /// The directory headline for a room that did not author one, or null to leave it
        /// unset. Colour comes from the room's own type line.
        ///
        /// ── THE RULE, MEASURED OVER ALL 169 STOCK ENGINES (2026-08-13) ──────
        ///
        /// A room's headline is coloured in its CATEGORY's colour, with two exceptions
        /// that are exceptionless in the data:
        ///
        ///     Green Room   24 coloured   0 not      Blueprint    0 coloured   69 not
        ///     Bedroom      25 coloured   0 not      Blackprint   0 coloured    4 not
        ///     Shop          9 coloured   0 not
        ///     Hallway      17 coloured   1 not  (FOYER)
        ///     Red Room      9 coloured   2 not  (FUNERAL PARLOR, LOST &amp; FOUND)
        ///
        /// **Blueprint and Blackprint never colour a headline** - `#0093ec` and `#6A6E7B`
        /// do not appear on one anywhere - so those rooms get no headline from here and
        /// fall through to the plain name, which is what stock does.
        ///
        /// WHICH CATEGORY WINS when a room has several: the highest by
        /// <see cref="CategoryRank"/> - the same order the type line prints them in. Three
        /// stock rooms carry more than one category (excluding AQUARIUM, which carries all
        /// seven and whose four variants each use a different colour by hand):
        ///
        ///     THE ARMORY        Shop &gt; Blackprint      -> Shop
        ///     COURTYARD         Green Room &gt; Hallway   -> Green Room
        ///     MAID'S CHAMBER    Red Room &gt; Bedroom     -> Red Room
        ///
        /// Three of three. That ordering was NOT fitted to this - it came from the
        /// type-line survey over 110 rooms and predicted these before they were looked at -
        /// but three rooms is still a thin basis, so a future room that contradicts it
        /// should be taken as evidence against the rule rather than as an oddity.
        ///
        /// SIX STOCK ROOMS DO THEIR OWN THING and are not reproduced here: FOYER,
        /// FUNERAL PARLOR and LOST &amp; FOUND leave a coloured category plain; SPEAKEASY,
        /// CLOISTER OF DRAXUS and TOMB use colours outside the palette entirely
        /// (`#71c1c6`, `#393F4B`). Headline colour is authored per room, not derived at
        /// draw time, so an author who wants one of those simply types it - which is also
        /// why this only fills in a BLANK field and never overrides one.
        /// </summary>
        public static string AutoHeadline(string roomName, string typeLine)
        {
            if (string.IsNullOrWhiteSpace(roomName)) return null;

            var colour = HeadlineColourFor(typeLine);
            if (colour == null) return null;          // Blueprint, Blackprint, or no category

            return "<color=" + colour + ">" + roomName.Trim() + "</color>";
        }

        /// <summary>
        /// The headline colour a type line implies, or null when it implies none.
        /// Reads VISIBLE text, so a line the author has already styled still resolves.
        /// </summary>
        public static string HeadlineColourFor(string typeLine)
        {
            if (string.IsNullOrWhiteSpace(typeLine)) return null;

            var bare = StripTags(typeLine);
            var best = -1;
            string bestColour = null;

            foreach (RoomCategory c in System.Enum.GetValues(typeof(RoomCategory)))
            {
                // Blueprint and Blackprint are in the enum but never colour a headline.
                if (c == RoomCategory.Blueprint || c == RoomCategory.Blackprint) continue;

                var token = TokenOf(c);
                if (bare.IndexOf(token, System.StringComparison.Ordinal) < 0) continue;

                var rank = CategoryRank(c);
                if (best >= 0 && rank >= best) continue;   // lower rank number wins
                best = rank;
                bestColour = ColourOfToken(token);
            }
            return bestColour;
        }

        /// <summary>
        /// How long a type line is once markup is discounted - the length that decides
        /// whether it fits the room directory.
        ///
        /// TAGS ARE STRIPPED because the threshold is about what is DRAWN. A line the
        /// exporter has already colourised carries roughly 30 characters of markup per
        /// coloured token, so counting raw would fire on lines that render short, and a
        /// hand-authored `&lt;color=...&gt;` line would trip it immediately.
        ///
        /// THE RESULT IS ALSO TRIMMED, which matters more than it looks: the exporter
        /// prepends an icon pad of three spaces plus a size-tagged one. Without the trim,
        /// the SAME line measures 41 on the component and 45 once exported, and the
        /// threshold would mean two different things either side of the export. Trimmed,
        /// a line has one length wherever it is measured.
        /// </summary>
        public static int VisibleLength(string line)
        {
            return StripTags(line).Trim().Length;
        }

        /// <summary>
        /// Rich-text tags removed, leaving what the player actually sees.
        ///
        /// This is what token matching runs on, so a keyword keeps working however it is
        /// styled - `&lt;b&gt;Blueprint&lt;/b&gt;` is `Blueprint` here. Matching used to be exact
        /// string against the raw token, which meant any tag silently cost a keyword its
        /// colour, and a tag on the leading token cost the room its icon spacing.
        /// </summary>
        public static string StripTags(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? string.Empty;
            var sb = new StringBuilder(s.Length);
            var inTag = false;
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (c == '<') { inTag = true; continue; }
                if (c == '>') { inTag = false; continue; }
                if (!inTag) sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// The longest type line that fits the directory on one row. Rooms above this are
        /// WARNED ABOUT, never blocked - the room drafts and plays correctly, and only its
        /// directory entry is affected.
        ///
        /// MEASURED, not chosen: `Mechanical, Drafting, Green Room, Hallway` is 41 visible
        /// characters and is the line that broke in game 2026-08-12. The directory word-
        /// wrapped it and averaged the row height, and the wrapped line overlapped both the
        /// cost and the rarity fields. So the threshold sits just under the first length
        /// known to fail. Nothing establishes where the true limit is - the font is
        /// proportional, so a 41-character line of narrow glyphs may well fit - which is
        /// why this warns rather than refuses.
        /// </summary>
        public const int DirectoryLengthLimit = 40;

        /// <summary>Warning for a type line that may not fit the directory, or null.</summary>
        public static string LengthWarning(string line)
        {
            if (VisibleLength(line) <= DirectoryLengthLimit) return null;
            return "Rooms with too many types may not display properly in the room directory.";
        }

        /// <summary>Colour for any token, or null when the token is left uncoloured.</summary>
        public static string ColourOfToken(string token)
        {
            switch (token)
            {
                case "Blueprint":  return "#0093ec";
                case "Bedroom":    return "#9A6FCF";
                case "Hallway":    return "#E78F52";
                case "Green Room": return "#52B74F";
                case "Shop":       return "#D2BE60";
                case "Red Room":   return "#C20F00";
                case "Blackprint": return "#6A6E7B";
                case "Dead End":   return "#6A6E7B";
                case "Addition":   return "#FFEDA3";
                case "Puzzle":     return "#53A8A5";
            }
            // Uncoloured in stock data: Outer Room, Objective, and the remaining
            // behaviour words - Drafting, Mechanical, Tomorrow, Spread, Entry, Permanent.
            return null;
        }

        /// <summary>
        /// Wrap each known token of a plain line in the colour the game uses. Called by the
        /// exporter, so authors never handle markup.
        ///
        /// MARKUP NO LONGER DEFEATS MATCHING. Both passes match on the token's VISIBLE
        /// text, so `&lt;b&gt;Blueprint&lt;/b&gt;` is recognised as `Blueprint`, keeps its colour, and
        /// comes out `&lt;color=#0093ec&gt;&lt;b&gt;Blueprint&lt;/b&gt;&lt;/color&gt;` - the author's styling
        /// preserved and the colour added around it. The token is re-emitted RAW, so no
        /// tag the author wrote is lost or reordered.
        ///
        /// AUTHOR COLOUR IS SCOPED TO WHAT IT WRAPS. A `&lt;color=...&gt;` region suppresses the
        /// automatic colour for the tokens INSIDE it and nothing else, tracked by nesting
        /// depth across the whole line because a region may span commas. Two earlier
        /// versions were blunter and both lost information: the first passed the entire
        /// line through untouched on seeing any `&lt;color=`, which also dropped the icon pad;
        /// the second fixed the pad but still switched colour off line-wide, so colouring
        /// one keyword silently un-coloured every other.
        ///
        /// THE PAD AND THE COLOUR REMAIN INDEPENDENT. Author colour never affects the pad:
        /// one is styling the author owns, the other is spacing the game's own icon needs
        /// in order not to overlap the text. A missing pad is the overlapping `Mechanical`
        /// icon this project has already shipped once.
        ///
        /// IT DOES NOT COLOUR THE QUOTED `"Dead End"` FORM. That is a DIFFERENT token from
        /// `Dead End` - three stock rooms carry it and none of them is a dead end - so
        /// matching it here would merge two categories the game keeps apart. It exports
        /// uncoloured; hand-write the markup if a room needs it.
        ///
        /// NOT IDEMPOTENT, and now less so than before: stripping tags means the pad's own
        /// `&lt;size=4&gt;` no longer hides the leading token, so a second pass over this
        /// method's own output DOUBLE-PADS. Unreachable through the real path - the
        /// exporter is the only caller and reads the authored line, which is plain - and
        /// deliberately not guarded, because a guard would exist only to survive pasting
        /// exported text back into the field.
        /// </summary>
        public static string Colourise(string plain)
        {
            if (string.IsNullOrWhiteSpace(plain)) return plain;

            var raws = new List<string>();
            var bares = new List<string>();
            var inAuthorColour = new List<bool>();
            Tokenise(plain, raws, bares, inAuthorColour);

            var sb = new StringBuilder();
            var first = true;
            for (var i = 0; i < raws.Count; i++)
            {
                var raw = raws[i].Trim();
                if (raw.Length == 0) continue;
                var bare = bares[i].Trim();
                if (sb.Length > 0) sb.Append(", ");

                // The pad goes on the FIRST token only, and only if it is a behaviour with
                // an icon. Build() puts the behaviour in slot 1, so in practice this is it -
                // but the test is the token, not the position, because a hand-typed line
                // may start elsewhere.
                if (first)
                {
                    var pad = PadFor(bare);
                    if (pad != null) sb.Append(pad);
                    first = false;
                }

                var colour = inAuthorColour[i] ? null : ColourOfToken(bare);
                if (colour == null) { sb.Append(raw); continue; }

                // Wrap the token's VISIBLE SPAN, leaving any leading or trailing tags
                // outside the colour. Wrapping the whole raw token instead produced
                // overlapping tags on a keyword that carries one end of a longer wrap -
                // `<color=..>Bedroom</b></color>` for `<b>Mechanical, .., Bedroom</b>`.
                // TMP tolerates overlap because it keeps a separate stack per tag type,
                // so this is well-formedness rather than a fix for a visible bug.
                int vs, ve;
                VisibleSpan(raw, out vs, out ve);
                if (vs < 0) { sb.Append(raw); continue; }

                sb.Append(raw, 0, vs);
                sb.Append("<color=").Append(colour).Append('>');
                sb.Append(raw, vs, ve - vs + 1);
                sb.Append("</color>");
                sb.Append(raw, ve + 1, raw.Length - ve - 1);
            }
            return sb.ToString();
        }

        /// <summary>
        /// First and last index of a NON-TAG character in <paramref name="s"/>, or -1/-1
        /// when the token is nothing but markup.
        /// </summary>
        private static void VisibleSpan(string s, out int start, out int end)
        {
            start = -1;
            end = -1;
            var inTag = false;
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                if (c == '<') { inTag = true; continue; }
                if (c == '>') { inTag = false; continue; }
                if (inTag) continue;
                if (start < 0) start = i;
                end = i;
            }
        }

        /// <summary>
        /// Split a type line on its commas, and for each token report the RAW text, the
        /// VISIBLE text, and whether any of it sat inside an author `&lt;color=...&gt;`.
        ///
        /// Commas inside a tag do not split - a tag's attributes are not token boundaries.
        /// Colour depth is counted rather than flagged, so nested regions close correctly,
        /// and an unbalanced `&lt;/color&gt;` cannot drive it negative.
        /// </summary>
        private static void Tokenise(string line, List<string> raws, List<string> bares,
                                     List<bool> inAuthorColour)
        {
            var raw = new StringBuilder();
            var bare = new StringBuilder();
            var depth = 0;
            var touched = false;

            for (var i = 0; i < line.Length; i++)
            {
                var c = line[i];

                if (c == '<')
                {
                    var close = line.IndexOf('>', i);
                    if (close < 0)
                    {
                        // Unterminated '<'. Treat the remainder as literal text rather
                        // than swallowing it - dropping authored characters is worse than
                        // rendering a stray bracket.
                        raw.Append(line, i, line.Length - i);
                        bare.Append(line, i, line.Length - i);
                        break;
                    }

                    var tag = line.Substring(i + 1, close - i - 1);
                    raw.Append(line, i, close - i + 1);
                    if (tag.StartsWith("color=", System.StringComparison.OrdinalIgnoreCase))
                        depth++;
                    else if (tag.Trim().Equals("/color", System.StringComparison.OrdinalIgnoreCase))
                        depth = depth > 0 ? depth - 1 : 0;

                    if (depth > 0) touched = true;
                    i = close;
                    continue;
                }

                if (c == ',')
                {
                    raws.Add(raw.ToString());
                    bares.Add(bare.ToString());
                    inAuthorColour.Add(touched);
                    raw.Length = 0;
                    bare.Length = 0;
                    touched = depth > 0;      // a region spanning this comma continues
                    continue;
                }

                if (depth > 0) touched = true;
                raw.Append(c);
                bare.Append(c);
            }

            raws.Add(raw.ToString());
            bares.Add(bare.ToString());
            inAuthorColour.Add(touched);
        }
    }
}
