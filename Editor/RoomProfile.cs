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
    /// Selectable in combination, though NO STOCK ENGINE CARRIES TWO - all 112 have either
    /// one or none. Every read of these is `StringContains` against the raw line, so each
    /// token is found independently and a combination behaves as the union; but it is an
    /// extension past the shipped data, not a pattern copied from it.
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

    /// <summary>
    /// `RoomTemplate.BaseRarity`, 1-4. The names are the GAME'S OWN - the Conservatory's
    /// rarity selector has four states called exactly `CommonPlace`, `Standard`, `Unusual`
    /// and `Rare`, mapping to 1-4 in that order.
    ///
    /// This is a DRAW WEIGHT, not a pool filter. Rarity never adds or removes a room from
    /// a pool; it decides how often the room surfaces once a pool has been chosen, against
    /// a week x slot x rank probability table. Lower is drawn far more often - at Week 1
    /// rank 1 a Commonplace room is roughly 9,950x more likely than a Rare one, though by
    /// late Week 3 the bands are nearly flat.
    /// </summary>
    public enum RoomRarity
    {
        Commonplace = 1,
        Standard    = 2,
        Unusual     = 3,
        Rare        = 4,
    }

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
    /// - NORTH and SOUTH are ONE control, because a north-pierce tile and a south-pierce
    ///   tile load the SAME candidate lists: both assemblers set Array 1 = SOUTH PIERCE
    ///   and Array 2 = NORTH PIERCE, differing only in Array 1 G. A room in either list is
    ///   therefore a candidate in both directions, so two controls would imply a
    ///   distinction the game does not make.
    ///   East and west ARE separate assemblers and stay separate controls.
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
        public List<RoomBehaviour> Behaviours;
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
                Behaviours = new List<RoomBehaviour>(),
            };
        }

        /// <summary>`RoomTemplate.BaseRarity`, as the 1-4 the game stores.</summary>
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
        public const string Standalone = "STANDALONE ARRAY";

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

        /// <summary>
        /// Plain-English name for a pool, for display only. The internal names are the
        /// designers' shorthand for a MOVE across the board - "creep" is sliding along a
        /// row or column, "pierce" is drafting outward through the boundary, "advance" and
        /// "retreat" are north and south along a wing - and none of that is guessable from
        /// the string. The meanings come from the door labels authored on the grid tiles.
        ///
        /// The real name is still shown after it: the `Pools` list on the room component
        /// holds these strings, so an author who wants to hand-edit later needs to
        /// recognise them.
        ///
        /// THERE IS NO LONGER A "costs gems" OR "rare find" TAG. An earlier version read
        /// the `G` and `RARE` out of the pool name and appended one. That was always a
        /// statement about the LIST rather than the room, and it is now plainly wrong:
        /// this tool files free Commonplace rooms into `EDGE ADVANCE EASTWING - G` and
        /// `FRONTBACK - RARE` deliberately, because those are the only exclusive feeds
        /// those assemblers have. A tag reading "(rare find, costs gems)" on a free common
        /// room would contradict the Gem Cost and Rarity fields sitting next to it.
        /// </summary>
        public static string Describe(string pool)
        {
            string where;
            if (pool == Standalone)                          where = "Outer Rooms";
            else if (pool.StartsWith("CENTER"))              where = "The middle of the house";
            else if (pool.StartsWith("CORNER"))              where = "The four corner spaces";
            else if (pool.StartsWith("FRONTBACK"))           where = "Along the back row";
            else if (pool.StartsWith("FRONT"))               where = "Along the front row";
            else if (pool.StartsWith("EDGE ADVANCE EAST"))   where = "Heading north up the east wing";
            else if (pool.StartsWith("EDGE ADVANCE WEST"))   where = "Heading north up the west wing";
            else if (pool.StartsWith("EDGE RETREAT EAST"))   where = "Heading south down the east wing";
            else if (pool.StartsWith("EDGE RETREAT WEST"))   where = "Heading south down the west wing";
            else if (pool.StartsWith("EDGECREEP EAST"))      where = "Along the east edge";
            else if (pool.StartsWith("EDGECREEP WEST"))      where = "Along the west edge";
            else if (pool.StartsWith("EDGECREEP"))           where = "Along either side edge";
            else if (pool.StartsWith("EDGEPIERCE EAST"))     where = "Out through the east wall";
            else if (pool.StartsWith("EDGEPIERCE WEST"))     where = "Out through the west wall";
            else if (pool.StartsWith("EDGEPIERCE"))          where = "Out through either side wall";
            else if (pool.StartsWith("NORTH PIERCE"))        where = "Out through the north wall";
            else if (pool.StartsWith("SOUTH PIERCE"))        where = "Out through the south wall";
            else                                            where = pool;

            return where;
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

                // ---- The front and back rows, plus piercing out through them. Three
                // separate assemblers, one control - the rows are a pair the game never
                // separates, and N/S pierce loads the same lists in both directions.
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

            // ---- Outer rooms draft through a separate path with a single flat deck.
            if (p.OuterRoom && CanBeOuter(shape, p.GemCost)) pools.Add(Standalone);

            return pools.ToArray();
        }

        /// <summary>
        /// All eight stock outer rooms are dead ends, and the outer draft has no gem deck
        /// at all: the Rustic Door points MASTER PICKER's `Array 1 G` and `Array 2 G` at
        /// the same free `STANDALONE ARRAY`, and `STANDALONE G` holds four null entries
        /// that nothing assigns or reads. A priced outer room is unsatisfiable.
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

        /// <summary>Why the outer checkbox is off, or null when it is available.</summary>
        public static string OuterBlockedReason(RoomShape shape, int gemCost)
        {
            if (shape != RoomShape.DeadEnd && gemCost != 0)
                return "Outer rooms have to be dead ends and do not support gem costs.";
            if (shape != RoomShape.DeadEnd)
                return "Outer Rooms have to be dead ends.";
            if (gemCost != 0)
                return "Outer Rooms cannot cost gems. The game does not support this.";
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

            // Slot 1 - behaviour, in selection order.
            if (p.Behaviours != null)
                foreach (var b in p.Behaviours) parts.Add(b.ToString());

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
        /// TWO THINGS THIS DELIBERATELY DOES NOT DO.
        ///
        /// It does not touch a line that ALREADY contains markup - if the author wrote
        /// `&lt;color=...&gt;` themselves, the string is passed through untouched. Rooms authored
        /// before colour moved to the exporter hold rich text in `TypeText`, and they must
        /// keep exporting exactly as before.
        ///
        /// It does not colour the quoted `"Dead End"` form. That is a DIFFERENT token from
        /// `Dead End` - three stock rooms carry it and none of them is a dead end - so
        /// matching it here would merge two categories the game keeps apart. It exports
        /// uncoloured; hand-write the markup if a room needs it.
        /// </summary>
        public static string Colourise(string plain)
        {
            if (string.IsNullOrWhiteSpace(plain)) return plain;
            if (plain.IndexOf("<color=", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return plain;

            var tokens = plain.Split(',');
            var sb = new StringBuilder();
            var first = true;
            for (var i = 0; i < tokens.Length; i++)
            {
                var t = tokens[i].Trim();
                if (t.Length == 0) continue;
                if (sb.Length > 0) sb.Append(", ");

                // The pad goes on the FIRST token only, and only if that token is a
                // behaviour with an icon. Build() puts behaviours in slot 1, so in
                // practice this is the behaviour if there is one - but the test is the
                // token, not the position, because a hand-typed line may start elsewhere.
                // A stock line never carries two behaviours, so one pad is all there is.
                if (first)
                {
                    var pad = PadFor(t);
                    if (pad != null) sb.Append(pad);
                    first = false;
                }

                var colour = ColourOfToken(t);
                if (colour == null) sb.Append(t);
                else sb.Append("<color=").Append(colour).Append('>').Append(t).Append("</color>");
            }
            return sb.ToString();
        }
    }
}
