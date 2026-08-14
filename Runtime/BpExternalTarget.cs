using UnityEngine;

namespace BluePrince.RoomTools
{
    /// <summary>
    /// Makes this object STAND IN for something outside the room.
    ///
    /// Every other marker installs onto the room's own prefab. This one does not: FSMs and
    /// array lists on this object are installed onto the object the reference names, which
    /// belongs to the game.
    ///
    /// ── PUT THE FSM ON THIS OBJECT, NOT UNDER IT ─────────────────────────────────
    ///
    /// The exporter refuses a marker on a DESCENDANT of this one. A path below an object
    /// you do not own has no meaning we can express - the game decides that hierarchy, and
    /// it can change between versions - so the rule is one object, one external identity,
    /// and the components that belong there sit on it.
    ///
    /// ── THIS IS THE ONE PLACE A ROOM REACHES OUT OF ITSELF ───────────────────────
    ///
    /// An FSM on a room object can only break that room. An FSM on `__SYSTEM` can break the
    /// game, and it ships in someone's mod. That is a deliberate bargain: the alternative
    /// is that a competent author cannot reach outside the room at all. Nothing here will
    /// stop you pointing at something important.
    ///
    /// ── AND IT IS RE-APPLIED EVERY DAY ───────────────────────────────────────────
    ///
    /// A day transition reloads the scene and room registration runs again. The room's own
    /// objects come back fresh; the object you are pointing at may not. The loader removes
    /// any FSM of the same NAME before installing, so a target that survives the reload
    /// collects one copy rather than one per day - which means two FSMs on that object
    /// sharing a name is a mistake you cannot recover from here.
    /// </summary>
    [AddComponentMenu("Blue Prince/External Target")]
    [DisallowMultipleComponent]
    public sealed class BpExternalTarget : MonoBehaviour
    {
        [Tooltip("What this object stands in for, as a reference the game can resolve.\n\n" +
                 "'asset:A/B/C' is a full path - the usual choice, and how you name a " +
                 "scene object or a prefab.\n" +
                 "'pool:<pool>/<prefab>' is a prefab registered in a spawn pool.\n" +
                 "'uobj:<Type>:<name>' is an asset with no transform.\n\n" +
                 "Nothing here checks that it exists - this project has no way to know what " +
                 "the game contains. The loader checks against the real thing and refuses " +
                 "the room by name if it cannot find it.")]
        public string Reference = "";

        /// <summary>The reference schemes the loader accepts for an external target.</summary>
        public static readonly string[] Schemes = { "asset:", "pool:", "uobj:" };

        /// <summary>
        /// Is <paramref name="reference"/> spelled as something the loader will treat as
        /// external? Prefix only - whether it resolves is a runtime question.
        ///
        /// `owner` is not accepted: it means "the FSM's own GameObject", and choosing a
        /// HOST is exactly the step before there is an FSM to own anything.
        /// </summary>
        public static bool LooksExternal(string reference)
        {
            if (string.IsNullOrWhiteSpace(reference)) return false;
            var r = reference.Trim();
            for (var i = 0; i < Schemes.Length; i++) if (r.StartsWith(Schemes[i])) return true;
            return false;
        }
    }
}
