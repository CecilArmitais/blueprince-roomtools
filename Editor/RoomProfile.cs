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
    /// WHY THESE CONTROLS AND NOT OTHERS. The full membership model has seven axes; this
    /// is the reduced set, and each reduction is evidenced in
    /// `games/blue-prince/drafting-pipeline.md`:
    ///
    /// - NORTH and SOUTH are ONE control, because a north-pierce tile and a south-pierce
    ///   tile load the SAME candidate lists: both assemblers set Array 1 = SOUTH PIERCE
    ///   and Array 2 = NORTH PIERCE, differing only in Array 1 G. A room in either list is
    ///   therefore a candidate in both directions, so two controls would imply a
    ///   distinction the game does not make.
    ///   (Not, as an earlier version of this comment said, because the two pools "name
    ///   each other" as opposite decks - the roles are fixed, not swapped.)
    ///   East and west ARE separate lists and stay separate controls.
    /// - TIER is dropped. Tier 1 vs Tier 2/3 matches the RARE flag on every room but
    ///   BOUDOIR, so a tier control buys one room of accuracy for a concept an author
    ///   would have to learn.
    /// - CORNER is dropped. Every `CORNER` pool member is a dead end or a corner by
    ///   rotator, so the shape already decides it.
    /// - GEM COST is a value, not a flag. `G` membership and the price are one decision;
    ///   splitting them lets an author express "G pool but free", which does not exist.
    ///
    /// The result is a deliberate SUPERSET. Measured against baseline membership the full
    /// model ran 94% precision at 99.7% recall - it essentially never omits a pool the
    /// room belongs in, and offers roughly one extra per five correct. Pre-tick it; do not
    /// present it as computed truth. Membership within eligibility is authored, and the
    /// PIERCE families in particular are author judgement.
    /// </summary>
    public struct RoomProfile
    {
        public bool AllowNorthSouth;
        public bool AllowEast;
        public bool AllowWest;
        public bool AllowCentre;

        /// <summary>
        /// Which DECK of a family the room joins - its `- RARE` lists instead of its
        /// common ones. Entirely separate from <see cref="Rarity"/>: this is authored
        /// membership, that is a draw weight. They correlate in the stock data because of
        /// how the game was authored, not because either derives from the other.
        /// </summary>
        public bool RarePools;

        /// <summary>`RoomTemplate.BaseRarity`. Independent of <see cref="RarePools"/>.</summary>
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

        // Which board region each control owns. This partitions all 30 pools exactly
        // once - verified by construction: 6 + 4 + 4 + 5 + 3 + 2 + 2 + 4 = 30.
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
        /// </summary>
        public static string Describe(string pool)
        {
            var gem  = pool.EndsWith(" G") || pool.Contains(" G - ") || pool == "EDGEPIERCE G";
            var rare = pool.Contains("RARE") || pool.Contains("Tier 2") || pool.Contains("Tier 3")
                    || pool == "NORTH PIERCE" || pool == "NORTH PIERCE G";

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

            var tag = rare && gem ? "  (rare find, costs gems)"
                    : rare       ? "  (rare find)"
                    : gem        ? "  (costs gems)"
                                 : "";
            return where + tag;
        }

        /// <summary>Pools this room should be pre-ticked into. Never null; may be empty.</summary>
        public static string[] For(RoomShape shape, RoomProfile p)
        {
            var pools = new List<string>();
            var gem = p.Gem;

            // A 4-way has exactly one positional home. CORNER, every PIERCE family,
            // FRONT, FRONTBACK, EDGECREEP and EDGE ADVANCE/RETREAT all carry zero 4-ways
            // in the baseline, so anything but CENTER is unreachable.
            var fourWay = shape == RoomShape.FourWay;
            var straight = shape == RoomShape.Straight;
            var cornerShape = shape == RoomShape.DeadEnd || shape == RoomShape.Corner;

            // ---- CENTER: the middle columns. It has no `- RARE` list of its own; its rare
            // deck is built by merging Tier 2 and Tier 3.
            //
            // JOIN ONE TIER, NEVER BOTH. The merge is what makes this matter: whichever
            // CENTER pool a tile names, that pool's assembler copies Tier 2 AND Tier 3 into
            // the `Center Rare` buffer unconditionally. A room in both lists therefore
            // lands in the rare deck TWICE and draws at roughly double the weight of any
            // stock room there - silently, with nothing in the data looking wrong. Measured:
            // zero of the six CENTER pools share a single member, in baseline or live.
            //
            // Tier 3 rather than Tier 2, because the game's own rarity-shift table treats
            // Tier 2 as the UNCOMMON band and Tier 3 as the RARE one - `Rare` band states
            // add Tier 3, `Uncommon` states add Tier 2, and no state adds both. Drafting
            // cannot tell the two apart once merged, so this is an authoring convention
            // rather than a mechanical difference; it is the game's convention.
            if (p.AllowCentre)
            {
                var g = gem ? " G" : "";
                pools.Add((p.RarePools ? "CENTER - Tier 3" : "CENTER - Tier 1") + g);
            }

            // ---- CORNER: the four corner tiles. Shape-gated, not direction-gated, so it
            // needs no control of its own.
            if (cornerShape)
            {
                if (p.RarePools) pools.Add(gem ? "CORNER - RARE G" : "CORNER - RARE");
                else pools.Add(gem ? "CORNER - Tier 1 G" : "CORNER - Tier 1");
            }

            // ---- PIERCE: outward through a boundary. Excludes straights AND 4-ways.
            if (!fourWay && !straight)
            {
                // North/south is ONE family with two decks and no common-gem list.
                if (p.AllowNorthSouth)
                {
                    if (p.RarePools) pools.Add(gem ? "NORTH PIERCE G" : "NORTH PIERCE");
                    else if (!gem) pools.Add("SOUTH PIERCE");
                }

                // East and west are genuinely separate common lists; their rare and
                // gem decks are shared and undirected, so either direction reaches them.
                if (p.AllowEast || p.AllowWest)
                {
                    if (p.RarePools) pools.Add(gem ? "EDGEPIERCE - RARE G" : "EDGEPIERCE - RARE");
                    else if (gem) pools.Add("EDGEPIERCE G");
                    else
                    {
                        if (p.AllowEast) pools.Add("EDGEPIERCE EAST");
                        if (p.AllowWest) pools.Add("EDGEPIERCE WEST");
                    }
                }
            }

            // ---- Everything below excludes 4-ways only.
            if (!fourWay)
            {
                // EDGECREEP: along an east/west edge. Common deck is plain-only.
                if (p.AllowEast || p.AllowWest)
                {
                    if (p.RarePools) pools.Add(gem ? "EDGECREEP - RARE G" : "EDGECREEP - RARE");
                    else if (!gem)
                    {
                        if (p.AllowEast) pools.Add("EDGECREEP EAST");
                        if (p.AllowWest) pools.Add("EDGECREEP WEST");
                    }
                }

                // FRONT is the front row and has NO rare deck.
                // FRONTBACK is the back row and has NO common deck.
                if (p.AllowNorthSouth)
                {
                    if (p.RarePools) pools.Add(gem ? "FRONTBACK G - RARE" : "FRONTBACK - RARE");
                    else pools.Add(gem ? "FRONT - Tier 1 G" : "FRONT - Tier 1");
                }

                // EDGE ADVANCE / RETREAT: north and south along an edge column. All four
                // are `G`-only - there is no plain equivalent - so they need a gem cost
                // and carry no rare distinction.
                if (gem)
                {
                    if (p.AllowEast)
                    {
                        pools.Add("EDGE ADVANCE EASTWING - G");
                        pools.Add("EDGE RETREAT EASTTWING -  G");
                    }
                    if (p.AllowWest)
                    {
                        pools.Add("EDGE ADVANCE WESTWING - G");
                        pools.Add("EDGE RETREAT WESTWING -  G");
                    }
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

        /// <summary>
        /// A warning when rarity and deck choice sit outside the range the stock data
        /// covers, or null when they agree. NOT a block: the two are independent
        /// mechanisms and every combination is representable and will work. This only
        /// reports that no shipped room is authored the way this one is.
        ///
        /// The two thresholds are the game's own hard edges, measured across the baseline
        /// pools rather than chosen:
        ///
        ///     no rarity-1 room appears in ANY `- RARE` pool     (8 pools)
        ///     no rarity-4 room appears in ANY `Tier 1` pool     (6 pools)
        ///
        /// Everything between those is a skew, not a rule, so nothing else warns. Rarity 2
        /// in a RARE pool is attested but sits at the bottom of that band, which is
        /// mentioned rather than flagged.
        /// </summary>
        public static string RarityDeckWarning(RoomProfile p)
        {
            if (p.RarePools && p.Rarity == RoomRarity.Commonplace)
            {
                return "You have marked this room as rare to see at early ranks but "
                     + "commonplace overall. While technically allowed, no room in the game "
                     + "does this, and it will result in it being incredibly common at high "
                     + "ranks, especially on earlier days. Consider adjusting one of the two "
                     + "options.";
            }
            if (!p.RarePools && p.Rarity == RoomRarity.Rare)
            {
                return "You have marked this room as rare to see at late ranks despite a "
                     + "Rare rarity (which normally is accompanied by showing up in higher "
                     + "ranked room pools). While technically allowed, no room in the game "
                     + "does this. Consider adjusting one of the two options.";
            }
            return null;
        }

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
            for (var i = 0; i < tokens.Length; i++)
            {
                var t = tokens[i].Trim();
                if (t.Length == 0) continue;
                if (sb.Length > 0) sb.Append(", ");
                var colour = ColourOfToken(t);
                if (colour == null) sb.Append(t);
                else sb.Append("<color=").Append(colour).Append('>').Append(t).Append("</color>");
            }
            return sb.ToString();
        }
    }
}
