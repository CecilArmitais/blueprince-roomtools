using UnityEngine;

namespace BluePrince.RoomTools
{
    /// <summary>
    /// One PlayMaker FSM, on the object that should CARRY it.
    ///
    /// THE PARENT IS THE TARGET. There is no path to type and none to keep in sync: the
    /// exporter reads this component's position in the hierarchy and writes that as the
    /// manifest's `target`. Move the object and the target moves with it; delete the
    /// object and the FSM goes with it. The array this replaced held a document and a
    /// dragged Transform, which could disagree with each other and drift apart.
    ///
    /// THIS NEVER SHIPS. The exporter strips every one of these before building, and
    /// verifies afterwards that none survived - see `RoomExporter.VerifyStripped`. A
    /// survivor is not a cosmetic fault: `BpFsm` is a MonoBehaviour type the GAME DOES
    /// NOT HAVE, so a prefab still carrying one cannot be deserialised at all.
    ///
    /// SEVERAL ARE ALLOWED ON ONE OBJECT, which is why this is not
    /// [DisallowMultipleComponent]. Stock content does it on 48 of 11999 objects.
    ///
    /// ── THE TWO MODES ARE THE FORMAT'S OWN TWO MODES ─────────────────────────────
    ///
    /// A PlayMaker FSM either runs a graph of its own or is linked to a TEMPLATE that
    /// supplies one, and the document format expresses both. So does this:
    ///
    ///   USE TEMPLATE   the game's own behaviour, by name. The exporter writes a ~220
    ///                  byte stub naming it, the game rebuilds the whole graph on Init,
    ///                  and it stays current with the game rather than freezing a copy.
    ///                  All three door FSMs work this way.
    ///
    ///   DOCUMENT       a self-contained graph, exported from the running game and edited.
    ///                  Immune to any later Init, and the only option for behaviour the
    ///                  game does not already have.
    ///
    /// A template that the target build lacks is REFUSED at load, by name, with the fix
    /// in the message - never silently unlinked.
    /// </summary>
    [AddComponentMenu("Blue Prince/FSM")]
    public sealed class BpFsm : MonoBehaviour
    {
        [Tooltip("Use one of the game's own FSM templates instead of writing a graph.\n\n" +
                 "This is the common case and the cheap one: the exported document is a " +
                 "stub naming the template, and the game rebuilds the behaviour itself. " +
                 "It also stays current - a full copy freezes whatever the template said " +
                 "on the day it was exported.\n\n" +
                 "Turn it off to supply your own FSM as JSON.")]
        public bool UseTemplate = true;

        [Tooltip("Which of the game's templates to link.\n\n" +
                 "The list comes from a catalogue harvested from the game, so it is what " +
                 "that build actually had. You can type a name that is not listed - a " +
                 "newer game version may have templates the catalogue predates - and the " +
                 "loader will tell you by name if it cannot find it.")]
        public string TemplateName = "";

        // WHY THE NAME IS VISIBLE IN TEMPLATE MODE, when nothing else is.
        //
        // It is identity rather than configuration, and it is the ONLY fix for the one
        // collision this design can produce. A PlayMaker reference to another FSM encodes
        // a name plus an ordinal among SAME-NAMED FSMs on that object - so distinct names
        // make the ordinal 0 and emission order stops mattering entirely. Every stub ships
        // as "FSM", so two template FSMs on one object would collide by default with no
        // way to separate them if this were hidden.
        [Tooltip("The FSM's name, as PlayMaker sees it.\n\n" +
                 "Leave it alone unless you put TWO FSMs on the same object - then give " +
                 "them different names. References between FSMs are resolved by name, and " +
                 "two sharing one on the same object are told apart only by the order they " +
                 "were attached, which is not something you can see or control.")]
        public string FsmName = "FSM";

        [Tooltip("The FSM document, as JSON.\n\n" +
                 "Produced by BluePrinceAPI's FSM exporter against the running game: export " +
                 "a stock room's FSM and edit it. The text is carried into the bundle " +
                 "VERBATIM - the exporter does not reformat it, so what you paste is what " +
                 "the game loads.")]
        [TextArea(6, 40)]
        public string Json = "";

        /// <summary>
        /// The FSM name this component will produce, which is the JSON's own in document
        /// mode. Returns null there rather than guessing: reading it would mean parsing the
        /// document, and keeping Unity ignorant of the format is what makes the text pass
        /// through untouched.
        /// </summary>
        public string EffectiveName
        {
            get { return UseTemplate ? (string.IsNullOrEmpty(FsmName) ? "FSM" : FsmName) : null; }
        }
    }
}
