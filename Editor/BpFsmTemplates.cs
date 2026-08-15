using System.Collections.Generic;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// What a new entry looks like, for the arrays whose entries have a known shape.
    ///
    /// ── WHERE THE KEY SETS COME FROM ─────────────────────────────────────────────
    ///
    /// FsmExport's writers, which define the format. NOT from a shipped document: every
    /// fixture in this project is schema 1 and predates `maxLoopCount`, `colorIndex` and
    /// three of the variable fields, so copying one would bake a stale shape into every
    /// entry an author ever adds.
    ///
    /// ── A TEMPLATE IS A STARTING POINT, NEVER A GATE ─────────────────────────────
    ///
    /// The same rule the descriptor overlay carries, in its other direction: an author
    /// must stay able to add a key a template omitted and remove one it included. This
    /// format distinguishes absent from null from a value, and a template hardened into a
    /// required key set would erase that distinction at the point of authoring. The tree
    /// offers the raw JSON shapes alongside these for exactly that reason.
    ///
    /// ── NO UnityEngine DEPENDENCY, DELIBERATELY ──────────────────────────────────
    ///
    /// Same reason as BpJson: it makes this testable outside the editor, and a wrong key
    /// name here is invisible in play - FsmImport reads what it recognises and ignores
    /// the rest, so a typo produces an entry that imports cleanly and does nothing.
    /// tests/jsontest in the API repo exercises it.
    /// </summary>
    public static class BpFsmTemplates
    {
        /// <summary>
        /// Arrays with a known entry shape, and the variants offered for each. An empty
        /// variant means one shape and no submenu.
        ///
        /// `variables` needs several because a variable's `value` is shaped by its
        /// `type`, and BuildVariable returns early when either is missing - so a template
        /// naming a type it could not fill would import as nothing at all.
        ///
        /// `actions` is deliberately absent: an action's fields follow from its type, and
        /// choosing that type is the catalogue-backed picker in Phase 4.
        /// </summary>
        private static readonly Dictionary<string, string[]> Shapes =
            new Dictionary<string, string[]>
        {
            { "states",            new[] { "" } },
            { "transitions",       new[] { "" } },
            { "globalTransitions", new[] { "" } },
            { "events",            new[] { "" } },
            { "variables",         new[] { "FsmString", "FsmInt", "FsmFloat", "FsmBool",
                                           "FsmVector2", "FsmVector3", "FsmColor",
                                           "FsmRect", "FsmQuaternion" } },
        };

        /// <summary>The variants offered for this array, or null if it has no template.</summary>
        public static string[] Variants(string arrayKey)
        {
            string[] v;
            return Shapes.TryGetValue(arrayKey, out v) ? v : null;
        }

        /// <summary>What one entry of this array is called, for a menu label.</summary>
        public static string Noun(string arrayKey)
        {
            switch (arrayKey)
            {
                case "states":            return "state";
                case "transitions":       return "transition";
                case "globalTransitions": return "global transition";
                case "events":            return "event";
                case "variables":         return "variable";
            }
            return "entry";
        }

        /// <summary>
        /// One new entry, as raw JSON, unique against <paramref name="taken"/>.
        ///
        /// TWO STATE FIELDS ARE OMITTED ON PURPOSE. `maxLoopCount` and `colorIndex` are
        /// read with TryGetProperty, so leaving them out gives a new state PlayMaker's
        /// own defaults — which is what a new state should have. Writing a guessed number
        /// is the one way to get them wrong, and neither has a default this code can see.
        ///
        /// SINGLE-LINE BY DESIGN. The writer splices this between separators it already
        /// has, so a multi-line template would have to know the container's indentation.
        /// One line is correct at any depth, and a round trip through the game's exporter
        /// normalises it.
        /// </summary>
        public static string Build(string arrayKey, string variant, List<string> taken)
        {
            switch (arrayKey)
            {
                case "states":
                    return "{ \"name\": " + BpJson.Quote(Unique(taken, "New State"))
                         + ", \"description\": \"\", \"isSequence\": false"
                         + ", \"transitions\": [], \"actions\": [] }";

                case "transitions":
                case "globalTransitions":
                    return "{ \"event\": \"\", \"toState\": \"\" }";

                case "events":
                    return "{ \"name\": " + BpJson.Quote(Unique(taken, "NEW EVENT"))
                         + ", \"global\": false }";

                case "variables":
                    return "{ \"name\": " + BpJson.Quote(Unique(taken, "newVariable"))
                         + ", \"type\": " + BpJson.Quote(variant)
                         + ", \"showInInspector\": false, \"tooltip\": \"\""
                         + ", \"networkSync\": false"
                         + ", \"value\": " + DefaultValue(variant) + " }";
            }
            return "{}";
        }

        /// <summary>
        /// A variable's resting value, shaped for its type — the same shapes
        /// <c>FsmImport.BuildVariable</c> reads back.
        /// </summary>
        private static string DefaultValue(string type)
        {
            switch (type)
            {
                case "FsmInt":
                case "FsmFloat":      return "0";
                case "FsmBool":       return "false";
                case "FsmVector2":    return "{ \"x\": 0, \"y\": 0 }";
                case "FsmVector3":    return "{ \"x\": 0, \"y\": 0, \"z\": 0 }";
                case "FsmColor":      return "{ \"r\": 0, \"g\": 0, \"b\": 0, \"a\": 1 }";
                case "FsmRect":       return "{ \"x\": 0, \"y\": 0, \"w\": 0, \"h\": 0 }";
                case "FsmQuaternion": return "{ \"x\": 0, \"y\": 0, \"z\": 0, \"w\": 1 }";
                default:              return "\"\"";           // FsmString
            }
        }

        /// <summary>
        /// <paramref name="stem"/>, or the first numbered variant of it not already
        /// taken.
        ///
        /// Not cosmetic: the importer REFUSES a duplicate state name, and two same-named
        /// events or variables are ambiguous to every reference naming one. A template
        /// that collided every second use would be worse than no template.
        /// </summary>
        private static string Unique(List<string> taken, string stem)
        {
            if (taken == null || !taken.Contains(stem)) return stem;
            for (var n = 2; n < 500; n++)
                if (!taken.Contains(stem + " " + n)) return stem + " " + n;
            return stem;
        }
    }
}
