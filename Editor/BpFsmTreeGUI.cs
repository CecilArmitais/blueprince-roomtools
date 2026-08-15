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

        /// <summary>Whether this pass changed MEMBERSHIP rather than only values, which
        /// is what makes a reference check worth running.</summary>
        private static bool _structural;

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
            _structural = false;
            if (root == null) return;

            // Built once per pass: a transition list would otherwise rebuild the state
            // names for every row.
            _choiceCache.Clear();
            foreach (var pair in Choices)
                if (!_choiceCache.ContainsKey(pair.Value))
                    _choiceCache[pair.Value] = NamesIn(src, root.Get(pair.Value));

            DrawNode(src, root, "$", "document", expanded, 0, null, -1);

            if (!Changed) return;

            Result = BpJson.Write(src, root);
            if (_structural) ReportDangling(Result);
        }

        /// <summary>
        /// Name every reference that now resolves to nothing, after a removal.
        ///
        /// REPORTS, NEVER REPAIRS. A dangling `toState` is legal — the game ships 1774 of
        /// them — so refusing the delete or silently rewriting the other end would both
        /// be wrong. The author is told and decides. This is the same position the value
        /// dropdowns already take, where an unmatched name is shown and kept rather than
        /// replaced.
        /// </summary>
        private static void ReportDangling(string json)
        {
            string err;
            var root = BpJson.Parse(json, out err);
            if (root == null) return;                 // the caller reports the parse error

            var dangling = new List<string>();
            foreach (var pair in Choices)
            {
                var declared = new List<string>(NamesIn(json, root.Get(pair.Value)));
                Scan(json, root, pair.Key, declared, dangling);
            }

            if (dangling.Count == 0) return;
            Debug.LogWarning(
                "[RoomTools] after that edit, " + dangling.Count +
                " reference(s) name something this document no longer declares: " +
                string.Join(", ", dangling.ToArray()) +
                ". That is legal and was not changed for you — the game itself ships " +
                "transitions like it — but if it was not deliberate, fix it now.");
        }

        /// <summary>Collect every value of <paramref name="key"/> not in <paramref name="declared"/>.</summary>
        private static void Scan(string src, BpJsonNode n, string key,
                                 List<string> declared, List<string> into)
        {
            if (n == null || n.Children == null) return;

            for (var i = 0; i < n.Children.Count; i++)
            {
                var c = n.Children[i];
                if (n.Keys != null && n.Keys[i] == key && c.Kind == BpJsonKind.String)
                {
                    var v = BpJson.Unquote(c.Raw(src));
                    if (v.Length > 0 && !declared.Contains(v) && !into.Contains(key + " '" + v + "'"))
                        into.Add(key + " '" + v + "'");
                }
                Scan(src, c, key, declared, into);
            }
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
                                     HashSet<string> expanded, int depth,
                                     BpJsonNode parent, int index)
        {
            if (n == null) return;
            if (depth > MaxDepth) { EditorGUILayout.LabelField(label, "… too deep to draw"); return; }

            if (n.IsLeaf) { DrawLeaf(src, n, label, parent, index); return; }

            var isObject = n.Kind == BpJsonKind.Object;
            var count = n.Children == null ? 0 : n.Children.Count;
            var summary = isObject
                ? (count == 1 ? "1 field" : count + " fields")
                : (count == 1 ? "1 item" : count + " items");

            var open = expanded.Contains(path);

            EditorGUILayout.BeginHorizontal();
            var nowOpen = EditorGUILayout.Foldout(open, label + "   (" + summary + ")", true);
            var removed = RemoveButton(parent, index);
            EditorGUILayout.EndHorizontal();

            if (removed) return;
            if (nowOpen != open)
            {
                if (nowOpen) expanded.Add(path); else expanded.Remove(path);
            }
            if (!nowOpen) return;

            EditorGUI.indentLevel++;
            for (var i = 0; i < count; i++)
            {
                var child = n.Children[i];
                var childLabel = isObject ? n.Keys[i] : "[" + i + "]" + Preview(src, child);
                var childPath = path + "/" + (isObject ? n.Keys[i] : i.ToString());
                DrawNode(src, child, childPath, childLabel, expanded, depth + 1, n, i);
            }

            // ADDING IS ARRAYS ONLY, and the button is at the bottom because that is
            // where an append lands. An object member would need a key the tree cannot
            // then rename, which is a worse thing to offer than nothing.
            if (!isObject) AddRow(n);

            EditorGUI.indentLevel--;
        }

        /// <summary>
        /// A "−" that queues <paramref name="index"/> for removal from
        /// <paramref name="parent"/>, or nothing at all when there is no parent to
        /// remove from. Returns true when it was clicked, so the caller can stop drawing
        /// a row that is on its way out.
        /// </summary>
        private static bool RemoveButton(BpJsonNode parent, int index)
        {
            if (parent == null || index < 0) return false;

            var hit = GUILayout.Button(
                new GUIContent("−", "Remove this entry"),
                EditorStyles.miniButton, GUILayout.Width(22));
            if (!hit) return false;

            parent.RemoveAt(index);
            Changed = true;
            _structural = true;
            return true;
        }

        /// <summary>
        /// The "+" under an array, offering the JSON shapes rather than anything schema-
        /// aware. What a `states` entry should look like is Phase 3's job; this only has
        /// to make the array growable at all.
        /// </summary>
        private static void AddRow(BpJsonNode array)
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(EditorGUI.indentLevel * 15f);

            if (GUILayout.Button(new GUIContent("+", "Add an entry"),
                                 EditorStyles.miniButton, GUILayout.Width(22)))
            {
                var target = array;                    // captured for the menu callbacks
                var at = array.Children == null ? 0 : array.Children.Count;
                var menu = new GenericMenu();
                AddItem(menu, target, at, "object", "{}");
                AddItem(menu, target, at, "array",  "[]");
                AddItem(menu, target, at, "string", "\"\"");
                AddItem(menu, target, at, "number", "0");
                AddItem(menu, target, at, "true",   "true");
                AddItem(menu, target, at, "false",  "false");
                AddItem(menu, target, at, "null",   "null");
                menu.ShowAsContext();
            }

            GUILayout.Label("add an entry", EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        private static void AddItem(GenericMenu menu, BpJsonNode target, int at,
                                    string label, string raw)
        {
            menu.AddItem(new GUIContent(label), false, () =>
            {
                target.Insert(at, raw);
                Changed = true;
                _structural = true;
            });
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

        private static void DrawLeaf(string src, BpJsonNode n, string label,
                                     BpJsonNode parent, int index)
        {
            var raw = n.Edit ?? n.Raw(src);

            if (n.Kind == BpJsonKind.Bool)
            {
                EditorGUILayout.BeginHorizontal();
                var was = raw == "true";
                var now = EditorGUILayout.Toggle(label, was);
                var gone = RemoveButton(parent, index);
                EditorGUILayout.EndHorizontal();
                if (!gone && now != was) { n.Edit = now ? "true" : "false"; Changed = true; }
                return;
            }

            if (n.Kind == BpJsonKind.Null)
            {
                // Shown, never silently filled in. `null` and ABSENT are different states in
                // this format and an editor that quietly turned one into the other would
                // destroy the distinction the format exists to carry.
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField(label, "null");
                RemoveButton(parent, index);
                EditorGUILayout.EndHorizontal();
                return;
            }

            if (n.Kind == BpJsonKind.Number)
            {
                // A TEXT field, not a FloatField: 7.2500 must stay 7.2500, and a float
                // control would reformat it on sight.
                EditorGUILayout.BeginHorizontal();
                var now = EditorGUILayout.DelayedTextField(label, raw);
                var gone = RemoveButton(parent, index);
                EditorGUILayout.EndHorizontal();
                if (gone) return;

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
            if (Choices.TryGetValue(label, out declaringArray))
            {
                EditorGUILayout.BeginHorizontal();
                var drew = DrawChoice(n, label, text, declaringArray);
                var gone = RemoveButton(parent, index);
                EditorGUILayout.EndHorizontal();
                if (drew || gone) return;
            }

            // WRAPPED, always. These hold state names, event names, full action type names
            // and prose descriptions, and a single-line field turns anything long into a
            // horizontal scroll the author has to drag through to read.
            //
            // The remove button rides the LABEL row rather than the field: the field is
            // as tall as its content, and a button stretched down the side of a
            // paragraph reads as belonging to the paragraph rather than the entry.
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(label);
            var removed = RemoveButton(parent, index);
            EditorGUILayout.EndHorizontal();
            if (removed) return;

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
