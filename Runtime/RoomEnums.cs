namespace BluePrince.RoomTools
{
    /// <summary>
    /// `RoomTemplate.BaseRarity`. The names are the GAME'S OWN — the Conservatory's rarity
    /// selector has four states called exactly `CommonPlace`, `Standard`, `Unusual` and
    /// `Rare`, mapping to 1-4 in that order.
    ///
    /// This is a DRAW WEIGHT, not a pool filter. Rarity never adds or removes a room from
    /// a pool; it decides how often the room surfaces once a pool has been chosen, against
    /// a week x slot x rank probability table. Lower is drawn far more often — at Week 1
    /// rank 1 a Commonplace room is roughly 9,950x more likely than a Rare one, though by
    /// late Week 3 the bands are nearly flat.
    ///
    /// THE UNDERLYING VALUES ARE THE GAME'S 1-4, and that is load-bearing rather than
    /// tidy: `BpRoom.BaseRarity` was an int with these same values, so keeping the numbers
    /// AND the field name means Unity carries existing rooms across the type change
    /// instead of resetting them. Renaming the field would have silently defaulted every
    /// authored room back to Commonplace.
    ///
    /// THERE IS NO ZERO. The int field allowed 0, and the API warns that the only stock
    /// entries at 0 are two scene-authored starting rooms and a secret room — which
    /// suggests "not draftable" but has never been ablated. A room that should not be
    /// drawn is one with no pools; 0 additionally risks a directory that displays a rarity
    /// for a room nothing can draw.
    /// </summary>
    public enum RoomRarity
    {
        Commonplace = 1,
        Standard    = 2,
        Unusual     = 3,
        Rare        = 4,
    }

    /// <summary>
    /// Which rotator the room's engine points at. A wrong or empty value SOFTLOCKS the
    /// game when a draft is opened while standing in the room, which is why this is a
    /// closed set rather than a typed string.
    ///
    /// A rotator decides three things per approach direction: which of the room's four
    /// images goes on the draft card, which goes on the map tile, and the Y ANGLE the room
    /// is rotated to when placed. See `games/blue-prince/room-anatomy.md`.
    ///
    /// THE SET IS FIVE HERE AND SIX IN THE GAME. `__SYSTEM/the ROTATORS` also holds
    /// `Dead End Rotator (90 degree cheat)`, a real working rotator that ZERO engines
    /// point at. Its direction table is identical to the ordinary dead end's — same
    /// entries, same mapping, same order — and it rotates rooms identically. The only
    /// difference is that it draws the card from the room's EAST image instead of its
    /// NORTH one, a fix for art authored a quarter-turn off. Deliberately not offered:
    /// it solves a problem an author should fix in the art, and no shipped room uses it.
    /// </summary>
    public enum RoomRotator
    {
        DeadEnd,
        Straight,
        Corner,
        T,
        FourWay,
    }

    /// <summary>
    /// The exact object names the game uses. These are matched by name at load, so the
    /// spelling is not cosmetic — note `4way Rotator`, lowercase w and no space.
    /// </summary>
    public static class RoomRotators
    {
        public static string NameOf(RoomRotator r)
        {
            switch (r)
            {
                case RoomRotator.DeadEnd:  return "Dead End Rotator";
                case RoomRotator.Straight: return "Straight Rotator";
                case RoomRotator.Corner:   return "Corner Rotator";
                case RoomRotator.T:        return "T Rotator";
                case RoomRotator.FourWay:  return "4way Rotator";
            }
            return "Dead End Rotator";
        }
    }
}
