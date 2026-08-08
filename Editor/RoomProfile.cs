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
    /// Everything the Create Room form collects beyond shape, and the two strings it
    /// derives: the picker pool list and the card's type line.
    ///
    /// WHY THESE CONTROLS AND NOT OTHERS. The full membership model has seven axes; this
    /// is the reduced set, and each reduction is evidenced in
    /// `games/blue-prince/drafting-pipeline.md`:
    ///
    /// - NORTH and SOUTH are ONE control. They are not two directional families -
    ///   `NORTH PIERCE` names `SOUTH PIERCE` as its common deck and `SOUTH PIERCE` names
    ///   `NORTH PIERCE` as its rare one. They are the two decks of a single family.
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

        public bool Rare;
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
                Categories = new List<RoomCategory> { RoomCategory.Blueprint },
                Behaviours = new List<RoomBehaviour>(),
            };
        }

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

            // ---- CENTER: the middle columns. Rare is Tier 2 + Tier 3 merged; CENTER is
            // the only family with no `- RARE` list of its own.
            if (p.AllowCentre)
            {
                var g = gem ? " G" : "";
                if (p.Rare)
                {
                    pools.Add("CENTER - Tier 2" + g);
                    pools.Add("CENTER - Tier 3" + g);
                }
                else pools.Add("CENTER - Tier 1" + g);
            }

            // ---- CORNER: the four corner tiles. Shape-gated, not direction-gated, so it
            // needs no control of its own.
            if (cornerShape)
            {
                if (p.Rare) pools.Add(gem ? "CORNER - RARE G" : "CORNER - RARE");
                else pools.Add(gem ? "CORNER - Tier 1 G" : "CORNER - Tier 1");
            }

            // ---- PIERCE: outward through a boundary. Excludes straights AND 4-ways.
            if (!fourWay && !straight)
            {
                // North/south is ONE family with two decks and no common-gem list.
                if (p.AllowNorthSouth)
                {
                    if (p.Rare) pools.Add(gem ? "NORTH PIERCE G" : "NORTH PIERCE");
                    else if (!gem) pools.Add("SOUTH PIERCE");
                }

                // East and west are genuinely separate common lists; their rare and
                // gem decks are shared and undirected, so either direction reaches them.
                if (p.AllowEast || p.AllowWest)
                {
                    if (p.Rare) pools.Add(gem ? "EDGEPIERCE - RARE G" : "EDGEPIERCE - RARE");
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
                    if (p.Rare) pools.Add(gem ? "EDGECREEP - RARE G" : "EDGECREEP - RARE");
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
                    if (p.Rare) pools.Add(gem ? "FRONTBACK G - RARE" : "FRONTBACK - RARE");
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

        /// <summary>Why the outer checkbox is off, or null when it is available.</summary>
        public static string OuterBlockedReason(RoomShape shape, int gemCost)
        {
            if (shape != RoomShape.DeadEnd && gemCost != 0)
                return "Outer rooms must be dead ends, and the outer draft has no gem deck.";
            if (shape != RoomShape.DeadEnd)
                return "All eight stock outer rooms are dead ends.";
            if (gemCost != 0)
                return "The outer draft has no gem deck - its gem slots point at the free "
                     + "list, and STANDALONE G is empty. A priced outer room never draws.";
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
        public static string ColourOf(RoomCategory c)
        {
            switch (c)
            {
                case RoomCategory.Blueprint:  return "#0093ec";
                case RoomCategory.Bedroom:    return "#9A6FCF";
                case RoomCategory.Hallway:    return "#E78F52";
                case RoomCategory.GreenRoom:  return "#52B74F";
                case RoomCategory.Shop:       return "#D2BE60";
                case RoomCategory.RedRoom:    return "#C20F00";
                case RoomCategory.Blackprint: return "#6A6E7B";
            }
            return null;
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

        public static string Build(RoomProfile p, bool deadEnd)
        {
            var parts = new List<string>();

            // Slot 1 - behaviour. Uncoloured except Puzzle. Emitted in selection order.
            if (p.Behaviours != null)
            {
                foreach (var b in p.Behaviours)
                {
                    parts.Add(b == RoomBehaviour.Puzzle
                        ? "<color=#53A8A5>" + b + "</color>"
                        : b.ToString());
                }
            }

            // Slot 2 - categories, in the declared order. NOT deduplicated: BUNK ROOM
            // carries `Bedroom` twice and counts as two bedrooms under StringContains,
            // so a repeat is meaningful authoring, not a typo.
            if (p.Categories != null)
            {
                foreach (var c in p.Categories)
                    parts.Add("<color=" + ColourOf(c) + ">" + TokenOf(c) + "</color>");
            }

            // Slot 3 - shape.
            if (deadEnd) parts.Add("<color=#6A6E7B>Dead End</color>");

            // Slot 4 - placement. Addition, Outer Room and Objective never co-occur in
            // stock data, so this holds at most one.
            if (p.OuterRoom) parts.Add("Outer Room");
            else if (p.Addition) parts.Add("<color=#FFEDA3>Addition</color>");

            var sb = new StringBuilder();
            for (var i = 0; i < parts.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(parts[i]);
            }
            return sb.ToString();
        }
    }
}
