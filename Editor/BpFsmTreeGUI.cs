using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// Draws a <see cref="BpJsonNode"/> tree as nested foldouts, and reports edits back as
    /// replacement text for the node's span.
    ///
    /// ── EVERYTHING IS COLLAPSED BY DEFAULT, AND THAT IS LOAD-BEARING ─────────────
    ///
    /// The item rig is 41 KB and a few thousand nodes. IMGUI draws every control in an
    /// open block whether or not it is on screen, so expanding the whole document would
    /// build thousands of controls per repaint. Only expanded paths recurse.
    ///
    /// ── EDITS COMMIT ON ENTER OR FOCUS LOSS, NOT PER KEYSTROKE ───────────────────
    ///
    /// Every edit rewrites the document string and re-parses it, because a splice moves
    /// every span after it. Delayed fields make that once per edit rather than once per
    /// character.
    ///
    /// ── WHAT IT KNOWS ABOUT THE FSM SCHEMA: ALMOST NOTHING ───────────────────────
    ///
    /// Keys are drawn in source order with their own names, and a node it has never seen
    /// renders like one it has. The two exceptions are deliberate, small, and additive -
    /// neither hides a key or changes what is written:
    ///
    ///   * a string field whose name is in <see cref="Choices"/> gets a DROPDOWN of the
    ///     names declared elsewhere in the same document (states, events);
    ///   * an array item that is an object gets a LABEL PREVIEW from an identifying
    ///     field, so a list of actions does not read as [0] [1] [2].
    ///
    /// The larger descriptor overlay - ordering, grouping, Advanced sections, tooltips
    /// from the catalogue - sits on top of this and may never hide a key.
    /// </summary>
    public static class BpFsmTreeGUI
    {
        /// <summary>Set when the caller should write <see cref="Result"/> back and re-parse.</summary>
        public static bool Changed;

        /// <summary>The whole document, edits applied. Only meaningful when Changed.</summary>
        public static string Result;

        private const int MaxDepth = 40;

        /// <summary>
        /// String fields that name something declared elsewhere in the document, and which
        /// array holds the declarations. Both sides are FSM knowledge, which is why they
        /// live in one table rather than in the drawing code.
        ///
        /// A value NOT in the list is still allowed and still shown - the game itself ships
        /// transitions whose `toState` matches nothing, 1774 of them, and refusing to
        /// display one would make a real document uneditable.
        /// </summary>
        private static readonly Dictionary<string, string> Choices = new Dictionary<string, string>
        {
            { "startState", "states" },
            { "toState",    "states" },
            { "event",      "events" },
        };

        /// <summary>Fields that identify an object in a list, best first.</summary>
        private static readonly string[] IdentifyingKeys = { "name", "type", "event", "id" };

        private static readonly Dictionary<string, string[]> _choiceCache =
            new Dictionary<string, string[]>();

        private static GUIStyle _wrapped;
        private static GUIStyle Wrapped
        {
            get
            {
                // EditorStyles is null outside OnGUI, so this cannot be a static initialiser.
                if (_wrapped == null)
                    _wrapped = new GUIStyle(EditorStyles.textArea) { wordWrap = true };
                return _wrapped;
            }
        }

        public static void Draw(string src, BpJsonNode root, HashSet<string> expanded)
        {
            Changed = false;
            Result = null;
            if (root == null) return;

            // Built once per pass: a transition list would otherwise rebuild the state
            // names for every row.
            _choiceCache.Clear();
            foreach (var pair in Choices)
                if (!_choiceCache.ContainsKey(pair.Value))
                    _choiceCache[pair.Value] = NamesIn(src, root.Get(pair.Value));

            DrawNode(src, root, "$", "document", expanded, 0);

            if (Changed) Result = BpJson.Write(src, root);
        }

        /// <summary>The `name` of every object in an array, for a dropdown.</summary>
        private static string[] NamesIn(string src, BpJsonNode array)
        {
            if (array == null || array.Kind != BpJsonKind.Array || array.Children == null)
                return new string[0];

            var names = new List<string>();
            for (var i = 0; i < array.Children.Count; i++)
            {
                var nameNode = array.Children[i].Get("name");
                if (nameNode == null || nameNode.Kind != BpJsonKind.String) continue;
                var n = BpJson.Unquote(nameNode.Edit ?? nameNode.Raw(src));
                if (!names.Contains(n)) names.Add(n);
            }
            return names.ToArray();
        }

        private static void DrawNode(string src, BpJsonNode n, string path, string label,
                                     HashSet<string> expanded, int depth)
        {
            if (n == null) return;
            if (depth > MaxDepth) { EditorGUILayout.LabelField(label, "… too deep to draw"); return; }

            if (n.IsLeaf) { DrawLeaf(src, n, label); return; }

            var isObject = n.Kind == BpJsonKind.Object;
            var count = n.Children == null ? 0 : n.Children.Count;
            var summary = isObject
                ? (count == 1 ? "1 field" : count + " fields")
                : (count == 1 ? "1 item" : count + " items");

            var open = expanded.Contains(path);
            var nowOpen = EditorGUILayout.Foldout(open, label + "   (" + summary + ")", true);
            if (nowOpen != open)
            {
                if (nowOpen) expanded.Add(path); else expanded.Remove(path);
            }
            if (!nowOpen || count == 0) return;

            EditorGUI.indentLevel++;
            for (var i = 0; i < count; i++)
            {
                var child = n.Children[i];
                var childLabel = isObject ? n.Keys[i] : "[" + i + "]" + Preview(src, child);
                var childPath = path + "/" + (isObject ? n.Keys[i] : i.ToString());
                DrawNode(src, child, childPath, childLabel, expanded, depth + 1);
            }
            EditorGUI.indentLevel--;
        }

        /// <summary>
        /// A short identifier for an array item, so a list of states or actions reads as
        /// itself rather than as [0] [1] [2].
        ///
        /// A HEURISTIC, not schema knowledge: it takes the first identifying string field
        /// the object happens to have. An object with none is simply left as its index.
        /// </summary>
        private static string Preview(string src, BpJsonNode item)
        {
            if (item == null || item.Kind != BpJsonKind.Object) return "";

            for (var k = 0; k < IdentifyingKeys.Length; k++)
            {
                var v = item.Get(IdentifyingKeys[k]);
                if (v == null || v.Kind != BpJsonKind.String) continue;

                var text = BpJson.Unquote(v.Edit ?? v.Raw(src));
                if (string.IsNullOrEmpty(text)) continue;

                // A fully qualified action type is mostly namespace; the leaf is the part
                // anyone reads.
                var dot = text.LastIndexOf('.');
                if (dot >= 0 && dot < text.Length - 1) text = text.Substring(dot + 1);

                if (text.Length > 40) text = text.Substring(0, 39) + "…";
                return "   " + text;
            }
            return "";
        }

        private static void DrawLeaf(string src, BpJsonNode n, string label)
        {
            var raw = n.Edit ?? n.Raw(src);

            if (n.Kind == BpJsonKind.Bool)
            {
                var was = raw == "true";
                var now = EditorGUILayout.Toggle(label, was);
                if (now != was) { n.Edit = now ? "true" : "false"; Changed = true; }
                return;
            }

            if (n.Kind == BpJsonKind.Null)
            {
                // Shown, never silently filled in. `null` and ABSENT are different states in
                // this format and an editor that quietly turned one into the other would
                // destroy the distinction the format exists to carry.
                EditorGUILayout.LabelField(label, "null");
                return;
            }

            if (n.Kind == BpJsonKind.Number)
            {
                // A TEXT field, not a FloatField: 7.2500 must stay 7.2500, and a float
                // control would reformat it on sight.
                var now = EditorGUILayout.DelayedTextField(label, raw);
                if (now != raw)
                {
                    double parsed;
                    if (double.TryParse(now, System.Globalization.NumberStyles.Float,
                                        System.Globalization.CultureInfo.InvariantCulture, out parsed))
                    { n.Edit = now.Trim(); Changed = true; }
                    else
                        Debug.LogWarning($"[RoomTools] '{now}' is not a number; '{label}' left unchanged.");
                }
                return;
            }

            // ── String ───────────────────────────────────────────────────────
            var text = BpJson.Unquote(raw);

            string declaringArray;
            if (Choices.TryGetValue(label, out declaringArray) && DrawChoice(n, label, text, declaringArray))
                return;

            // WRAPPED, always. These hold state names, event names, full action type names
            // and prose descriptions, and a single-line field turns anything long into a
            // horizontal scroll the author has to drag through to read.
            EditorGUILayout.LabelField(label);
            EditorGUI.indentLevel++;
            var height = Mathf.Clamp(Wrapped.CalcHeight(new GUIContent(text),
                                     EditorGUIUtility.currentViewWidth - 60f), 18f, 220f);
            var edited = EditorGUILayout.TextArea(text, Wrapped, GUILayout.Height(height));
            EditorGUI.indentLevel--;
            if (edited != text) { n.Edit = BpJson.Quote(edited); Changed = true; }
        }

        /// <summary>
        /// A dropdown of the names declared elsewhere in the document. Returns false if
        /// there is nothing to choose from, so the caller falls back to a text field.
        /// </summary>
        private static bool DrawChoice(BpJsonNode n, string label, string text, string declaringArray)
        {
            string[] names;
            if (!_choiceCache.TryGetValue(declaringArray, out names) || names.Length == 0)
                return false;

            var options = new List<string>(names);
            var index = options.IndexOf(text);
            if (index < 0)
            {
                // The current value is kept and SELECTED, not discarded. A dangling name is
                // legal - the game ships 1774 transitions that match no state - so the
                // editor must be able to show one without quietly rewriting it.
                options.Add(text + "   (not in this document)");
                index = options.Count - 1;
            }

            var picked = EditorGUILayout.Popup(label, index, options.ToArray());
            if (picked != index && picked < names.Length)
            {
                n.Edit = BpJson.Quote(names[picked]);
                Changed = true;
            }
            return true;
        }
    }
}
