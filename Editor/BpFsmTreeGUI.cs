using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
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

        /// <summary>
        /// An insert queued by a menu callback since the last pass.
        ///
        /// GENERIC MENU CALLBACKS FIRE AFTER Draw HAS RETURNED. Removal works from a
        /// button because a button reports its click during the pass, while the caller
        /// is still reading <see cref="Changed"/>; a menu selection arrives on a later
        /// editor event, when nobody is. So the callback records the insert on the tree
        /// - which is still the same tree, since nothing re-parsed it - and leaves this
        /// flag for the next pass to notice.
        ///
        /// The first version set Changed directly in the callback and did nothing at
        /// all: the flag went up and back down between two reads of it.
        ///
        /// THE CALLER FLUSHES IT, NOT Draw. Consuming it here meant the insert landed
        /// mid-pass: Layout walked the tree at its old size, the caller re-parsed to the
        /// new one, and the Repaint that followed asked for controls Layout never made -
        ///     "Getting control 1's position in a group with only 1 controls"
        /// Draw cannot fix that from the inside, because by the time it runs the caller
        /// has already handed it a tree. So the caller flushes on Layout, BEFORE drawing,
        /// and both passes then walk the same tree.
        /// </summary>
        private static bool _queued;

        /// <summary>A menu callback has recorded an insert that is not written yet.</summary>
        public static bool HasQueued { get { return _queued; } }

        /// <summary>Clear the flag. The caller does the splice - see <see cref="_queued"/>.</summary>
        public static void ConsumeQueued() { _queued = false; }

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

            DrawNode(src, root, "$", "document", expanded, 0, null, -1);

            if (!Changed) return;

            Result = BpJson.Write(src, root);
        }

        /// <summary>
        /// Every reference in this document that names something it does not declare.
        ///
        /// REPORTS, NEVER REPAIRS. A dangling `toState` is legal — the game ships 1774 of
        /// them — so refusing an edit or silently rewriting the other end would both be
        /// wrong. The author is told and decides. Same position the value dropdowns take,
        /// where an unmatched name is shown and kept rather than replaced.
        ///
        /// A PROPERTY OF THE DOCUMENT, not an event. It is recomputed from whatever the
        /// document currently says, so undoing the edit that caused one clears it — which
        /// a console warning cannot do, having already been logged. That is why this
        /// returns a list for the inspector to draw rather than calling Debug.LogWarning.
        /// </summary>
        public static List<string> FindDangling(string json, BpJsonNode root)
        {
            var dangling = new List<string>();
            if (root == null) return dangling;

            foreach (var pair in Choices)
            {
                var declared = new List<string>(NamesIn(json, root.Get(pair.Value)));
                if (declared.Count == 0) continue;    // nothing declared, nothing to judge
                Scan(json, root, pair.Key, declared, dangling);
            }
            return dangling;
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
            var removed = RowControls(parent, index);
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
            //
            // `label` is the array's own key, which is what decides whether a template
            // applies — `states` gets one, `actions` does not, `[3]` cannot.
            if (!isObject) AddRow(src, n, label);

            EditorGUI.indentLevel--;
        }

        /// <summary>
        /// A "−" that queues <paramref name="index"/> for removal from
        /// <paramref name="parent"/>, or nothing at all when there is no parent to
        /// remove from. Returns true when it was clicked, so the caller can stop drawing
        /// a row that is on its way out.
        /// </summary>
        /// <summary>
        /// The per-row controls on an array element: move up, move down, remove.
        ///
        /// Returns true only when the row was REMOVED, because that is the one outcome
        /// the caller must react to - it stops drawing a row whose node is going away. A
        /// moved row is still perfectly valid and still drawn; only its index changed.
        ///
        /// ORDER IS NOT COSMETIC FOR ACTIONS. FsmState.ActivateActions walks the array by
        /// index and calls each action in turn, so the order here is the order the game
        /// runs them. It is presentational for states, events and variables, which is why
        /// the buttons are offered on every array rather than only on actions.
        ///
        /// The arrows are DRAWN DISABLED at the ends rather than omitted. Skipping them
        /// would make the control count differ between the first row and the rest, and
        /// this file has already produced one control-count exception today.
        /// </summary>
        private static bool RowControls(BpJsonNode parent, int index)
        {
            if (parent == null || index < 0) return false;

            // OBJECT MEMBERS ARE NOT REMOVABLE HERE, because they are not re-addable
            // here: adding one needs a key, and the tree cannot rename a key. Offering
            // a delete with no way back strands the author in the Raw text box - and at
            // the document root it strands them somewhere worse, because a freshly
            // exported FSM has exactly ten root keys, always, with no legitimate reason
            // to drop one. Removing `startState` does not even fail: the import
            // succeeds and the machine never runs.
            //
            // Arrays are the whole of Phase 2. Objects get add and remove together,
            // once keys are editable.
            if (parent.Kind == BpJsonKind.Object) return false;

            var count = parent.Children == null ? 0 : parent.Children.Count;

            using (new EditorGUI.DisabledScope(index <= 0))
                if (GUILayout.Button(new GUIContent("▲", "Move up"),
                                     EditorStyles.miniButton, GUILayout.Width(22)))
                {
                    parent.Move(index, index - 1);
                    Changed = true;
                }

            using (new EditorGUI.DisabledScope(index >= count - 1))
                if (GUILayout.Button(new GUIContent("▼", "Move down"),
                                     EditorStyles.miniButton, GUILayout.Width(22)))
                {
                    parent.Move(index, index + 1);
                    Changed = true;
                }

            var hit = GUILayout.Button(
                new GUIContent("−", "Remove this entry"),
                EditorStyles.miniButton, GUILayout.Width(22));
            if (!hit) return false;

            parent.RemoveAt(index);
            Changed = true;
            return true;
        }

        /// <summary>
        /// The "+" under an array.
        ///
        /// A RECOGNISED ARRAY OFFERS ONLY ITS OWN SHAPE. Every array this format defines
        /// holds exactly one kind of element - measured over 120 live FSMs: 1083 states,
        /// 802 events, 571 variables, 1402 transitions, 3353 actions and 999 array-param
        /// `items`, of which zero were anything but an object carrying its identifying
        /// key. That is not luck; every writer in FsmExport opens `j.Obj()` per element
        /// unconditionally.
        ///
        /// So the raw JSON shapes are offered ONLY for an array key we do not recognise -
        /// a hand-authored file, or a schema newer than this editor. On a known array they
        /// could not build anything valid, and on three of them they built something
        /// silently BROKEN: FsmImport guards `events` and `variables` (a malformed entry is
        /// dropped) but not `states` or either transition list, where a non-object becomes
        /// a real FsmState with a null Name, or a real FsmTransition with no event. Both
        /// are added to the array and both import without complaint.
        /// </summary>
        private static void AddRow(string src, BpJsonNode array, string arrayKey)
        {
            var variants = BpFsmTemplates.Variants(arrayKey);

            // ACTIONS GET A PICKER, not a template: their fields follow from a type, and
            // there are 354 of those. Drawn as its own row because it needs a Rect to
            // drop from, which a menu button does not.
            if (arrayKey == "actions") { ActionRow(array); return; }

            // ONE SHAPE MEANS NO MENU. Four of the five recognised keys have a single
            // variant, and a GenericMenu holding one item is a click that asks a question
            // with one answer. Only `variables` (nine value types) still needs to ask.
            var single = variants != null && variants.Length == 1;
            var noun    = BpFsmTemplates.Noun(arrayKey);
            var caption = variants != null ? "add a " + noun : "add an entry";

            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(EditorGUI.indentLevel * 15f);

            if (GUILayout.Button(new GUIContent("+", caption),
                                 EditorStyles.miniButton, GUILayout.Width(22)))
            {
                var target = array;                    // captured for the menu callbacks
                var at = array.Children == null ? 0 : array.Children.Count;

                if (single)
                {
                    // Direct, so it needs no Queue() - we are inside the Draw pass that
                    // reads Changed, unlike a menu callback, which fires after it returns.
                    target.Insert(at, BpFsmTemplates.Build(arrayKey, variants[0],
                                                           new List<string>(NamesIn(src, array))));
                    Changed = true;
                }
                else
                {
                    var menu = new GenericMenu();
                    if (variants != null)
                    {
                        var taken = new List<string>(NamesIn(src, array));
                        foreach (var variant in variants)
                        {
                            var v = variant;           // captured per iteration
                            menu.AddItem(new GUIContent(v), false, () =>
                            {
                                target.Insert(at, BpFsmTemplates.Build(arrayKey, v, taken));
                                Queue();
                            });
                        }
                    }
                    else
                    {
                        // Unrecognised key: no shape to offer, so offer all of them.
                        AddItem(menu, target, at, "object", "{}");
                        AddItem(menu, target, at, "array",  "[]");
                        AddItem(menu, target, at, "string", "\"\"");
                        AddItem(menu, target, at, "number", "0");
                        AddItem(menu, target, at, "true",   "true");
                        AddItem(menu, target, at, "false",  "false");
                        AddItem(menu, target, at, "null",   "null");
                    }
                    menu.ShowAsContext();
                }
            }

            GUILayout.Label(caption, EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        private static void AddItem(GenericMenu menu, BpJsonNode target, int at,
                                    string label, string raw)
        {
            menu.AddItem(new GUIContent(label), false, () =>
            {
                target.Insert(at, raw);
                Queue();
            });
        }

        /// <summary>
        /// The "+ action" row: a catalogue-backed picker rather than a shape menu.
        ///
        /// Degrades to a plain empty action when the catalogue cannot be read, because a
        /// missing catalogue should cost an author its convenience, not the ability to
        /// add an action at all.
        /// </summary>
        private static void ActionRow(BpJsonNode array)
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(EditorGUI.indentLevel * 15f);

            var rect = GUILayoutUtility.GetRect(new GUIContent("+"), EditorStyles.miniButton,
                                                GUILayout.Width(22));
            if (GUI.Button(rect, new GUIContent("+", "Add an action"), EditorStyles.miniButton))
            {
                var target = array;
                var at = array.Children == null ? 0 : array.Children.Count;

                if (EnsureCatalogue())
                {
                    if (_pickerState == null) _pickerState = new AdvancedDropdownState();
                    new BpFsmActionPicker(_pickerState, full =>
                    {
                        target.Insert(at, BpFsmActions.Build(full));
                        Queue();
                    }).Show(rect);
                }
                else
                {
                    // No catalogue: the type is the one field the importer insists on, so
                    // an empty one is left for the author to type rather than guessed.
                    target.Insert(at, "{ \"type\": \"\", \"enabled\": true, \"params\": {} }");
                    Queue();
                }
            }

            GUILayout.Label(BpFsmActions.Ready
                                ? "add an action  (" + BpFsmActions.All.Count + " types)"
                                : "add an action  (catalogue not loaded)",
                            EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }

        private static AdvancedDropdownState _pickerState;
        private static bool _catalogueTried;

        /// <summary>
        /// Try the catalogue again on the next draw.
        ///
        /// The load is attempted once per domain reload, because failing repeatedly costs
        /// a filesystem walk per repaint. That is the right default and the wrong one the
        /// moment an author fixes the cause, so the repair path clears it rather than
        /// making them reload the domain to see their own fix take effect.
        /// </summary>
        internal static void ForgetCatalogue()
        {
            _catalogueTried = false;
        }

        /// <summary>
        /// Load the catalogue once per domain. A failure is reported once and then
        /// remembered, so a missing file does not log on every repaint.
        /// </summary>
        /// <summary>
        /// The catalogue, loaded once per domain reload.
        ///
        /// NEVER PROMPTS. This runs from OnGUI, and opening a modal folder picker because
        /// someone expanded a foldout would be hostile - so an unset install folder simply
        /// leaves the picker unavailable and the reason is shown in the inspector, where
        /// there is a button to fix it.
        /// </summary>
        private static bool EnsureCatalogue()
        {
            if (BpFsmActions.Ready) return true;
            if (_catalogueTried) return false;
            _catalogueTried = true;

            if (BpCatalogueSource.TryLoad(false))
            {
                if (BpCatalogueSource.Status == BpCatalogueStatus.Stale)
                    Debug.LogWarning("[RoomTools] " + BpCatalogueSource.Detail);
                return true;
            }

            Debug.LogWarning("[RoomTools] action picker unavailable: " + BpCatalogueSource.Detail +
                             " Adding an action still works; you type the type name yourself.");
            return false;
        }

        /// <summary>
        /// Hand an insert made in a menu callback to the next pass.
        ///
        /// Runs LATER than the pass that opened the menu — see <see cref="_queued"/>.
        /// Setting <see cref="Changed"/> here would be setting it after it was last read
        /// and before it is next reset, which is to say never. The edit is already on the
        /// tree; this leaves the flag that gets it written, and asks for the repaint that
        /// will notice, rather than waiting for the next mouse move over the inspector.
        /// </summary>
        private static void Queue()
        {
            _queued = true;
            if (EditorWindow.focusedWindow != null) EditorWindow.focusedWindow.Repaint();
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
                var gone = RowControls(parent, index);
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
                RowControls(parent, index);
                EditorGUILayout.EndHorizontal();
                return;
            }

            if (n.Kind == BpJsonKind.Number)
            {
                // A TEXT field, not a FloatField: 7.2500 must stay 7.2500, and a float
                // control would reformat it on sight.
                EditorGUILayout.BeginHorizontal();
                var now = EditorGUILayout.DelayedTextField(label, raw);
                var gone = RowControls(parent, index);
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
                var gone = RowControls(parent, index);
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
            var removed = RowControls(parent, index);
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
