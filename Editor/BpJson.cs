using System.Collections.Generic;
using System.Text;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>What a node is. Deliberately mirrors JSON, not the FSM schema.</summary>
    public enum BpJsonKind { Object, Array, String, Number, Bool, Null }

    /// <summary>
    /// One node, and WHERE IT CAME FROM.
    ///
    /// The span is the point of this type. Editing a document by re-serialising a parsed
    /// tree loses every formatting choice the source made - indentation, key order,
    /// how a float was spelled - and this format's acceptance test is byte-identity.
    /// So a node remembers its exact extent in the source text, and anything untouched
    /// is copied back verbatim rather than regenerated.
    /// </summary>
    public sealed class BpJsonNode
    {
        public BpJsonKind Kind;

        /// <summary>Half-open span in the source: [Start, End).</summary>
        public int Start, End;

        /// <summary>
        /// Where this child's SLOT begins - the key's opening quote for an object
        /// member, and <see cref="Start"/> for an array element or the root.
        ///
        /// The distinction is what lets one emitter serve both. An object's text
        /// between two values is <c>, "nextKey": </c>, so treating it as a separator
        /// would duplicate a key; measuring from the slot instead makes the separator
        /// just the comma and whitespace in both shapes.
        /// </summary>
        public int SlotStart;

        /// <summary>Object keys, in source order. Null unless Kind is Object.</summary>
        public List<string> Keys;

        /// <summary>Object values or array items, parallel to Keys for an object.</summary>
        public List<BpJsonNode> Children;

        /// <summary>
        /// Replacement text, or null if untouched. Set this to edit; the writer splices
        /// it over the span. It is raw JSON, so a string value must arrive quoted.
        /// </summary>
        public string Edit;

        // Pending structural edits. Both are indices into Children AS IT WAS PARSED,
        // so a caller can queue several without tracking how earlier ones shifted it.
        private List<int> _insertAt;
        private List<string> _insertText;
        private List<int> _removed;

        /// <summary>
        /// A permutation of the original child indices, or null for natural order.
        ///
        /// Reordering is expressed here rather than by moving anything in Children,
        /// because every child still has to point at its own ORIGINAL span - that is what
        /// lets a moved element carry its exact source text across unchanged.
        /// </summary>
        private List<int> _order;

        public bool IsLeaf { get { return Kind != BpJsonKind.Object && Kind != BpJsonKind.Array; } }

        /// <summary>Whether anything has been inserted into or removed from this container.</summary>
        public bool HasStructuralEdits
        {
            get { return (_insertAt != null && _insertAt.Count > 0)
                      || (_removed  != null && _removed.Count  > 0)
                      || IsReordered; }
        }

        /// <summary>
        /// Queue a child to be inserted BEFORE the existing child at
        /// <paramref name="index"/>; an index equal to the child count appends.
        ///
        /// <paramref name="rawJson"/> is emitted verbatim, so it must be well-formed
        /// JSON - and for an OBJECT it must carry its own key, as
        /// <c>"name": "value"</c>. Nothing here parses or validates it; the caller is
        /// building text it already understands, and a template that produced junk
        /// would fail the caller's own re-parse immediately.
        /// </summary>
        public void Insert(int index, string rawJson)
        {
            if (IsLeaf) throw new System.InvalidOperationException("cannot insert into a leaf");
            var count = Children == null ? 0 : Children.Count;
            if (index < 0 || index > count)
                throw new System.ArgumentOutOfRangeException("index", index, "outside 0.." + count);

            if (_insertAt == null) { _insertAt = new List<int>(); _insertText = new List<string>(); }
            _insertAt.Add(index);
            _insertText.Add(rawJson);
        }

        /// <summary>Queue the child at <paramref name="index"/> for removal. Removing
        /// the same index twice is a no-op rather than an error.</summary>
        public void RemoveAt(int index)
        {
            if (IsLeaf) throw new System.InvalidOperationException("cannot remove from a leaf");
            var count = Children == null ? 0 : Children.Count;
            if (index < 0 || index >= count)
                throw new System.ArgumentOutOfRangeException("index", index, "outside 0.." + (count - 1));

            if (_removed == null) _removed = new List<int>();
            if (!_removed.Contains(index)) _removed.Add(index);
        }

        /// <summary>
        /// Move the child at <paramref name="from"/> so it sits at <paramref name="to"/>,
        /// the other children closing up around it.
        ///
        /// ── WHY THIS EXISTS ──────────────────────────────────────────────────────
        ///
        /// For `actions`, ARRAY ORDER IS EXECUTION ORDER - FsmState.ActivateActions walks
        /// the array by index and calls each one in turn. Without a move, changing what
        /// happens midway through a state means deleting and re-adding everything below it.
        ///
        /// ── AND WHAT IT DOES NOT DISTURB ─────────────────────────────────────────
        ///
        /// Nothing is rewritten. Each child keeps its original span, so every moved
        /// element carries its exact source text - only the order and the punctuation
        /// between them changes.
        ///
        /// A move that lands where it started is a NO-OP, not an edit: it leaves the
        /// container untouched so Write has nothing to rebuild, which matters because a
        /// rebuild is what reflows an irregularly laid-out container.
        /// </summary>
        public void Move(int from, int to)
        {
            if (IsLeaf) throw new System.InvalidOperationException("cannot reorder a leaf");
            var count = Children == null ? 0 : Children.Count;
            if (from < 0 || from >= count)
                throw new System.ArgumentOutOfRangeException("from", from, "outside 0.." + (count - 1));
            if (to < 0 || to >= count)
                throw new System.ArgumentOutOfRangeException("to", to, "outside 0.." + (count - 1));
            if (from == to) return;

            if (_order == null)
            {
                _order = new List<int>(count);
                for (var i = 0; i < count; i++) _order.Add(i);
            }

            var moved = _order[from];
            _order.RemoveAt(from);
            _order.Insert(to, moved);
        }

        /// <summary>
        /// Is the order actually different from the source's?
        ///
        /// Checked rather than inferred from _order being non-null, because moves compose
        /// and can cancel: moving an element away and back leaves a list that is once
        /// again the identity, and treating that as an edit would rebuild - and reflow -
        /// a container nobody changed.
        /// </summary>
        internal bool IsReordered
        {
            get
            {
                if (_order == null) return false;
                for (var i = 0; i < _order.Count; i++) if (_order[i] != i) return true;
                return false;
            }
        }

        /// <summary>The order children are emitted in: the permutation, or natural.</summary>
        internal List<int> EmitOrder()
        {
            if (_order != null) return _order;
            var natural = new List<int>();
            var count = Children == null ? 0 : Children.Count;
            for (var i = 0; i < count; i++) natural.Add(i);
            return natural;
        }

        internal bool IsRemoved(int index)
        {
            return _removed != null && _removed.Contains(index);
        }

        /// <summary>Text queued to appear before child <paramref name="index"/>, in the
        /// order it was queued. Empty when there is none.</summary>
        internal List<string> InsertsBefore(int index)
        {
            var found = new List<string>();
            if (_insertAt == null) return found;
            for (var i = 0; i < _insertAt.Count; i++)
                if (_insertAt[i] == index) found.Add(_insertText[i]);
            return found;
        }

        internal void ClearStructural()
        {
            _insertAt = null; _insertText = null; _removed = null; _order = null;
        }

        /// <summary>The value exactly as the source spelled it.</summary>
        public string Raw(string src) { return src.Substring(Start, End - Start); }

        /// <summary>An object's value for <paramref name="key"/>, or null.</summary>
        public BpJsonNode Get(string key)
        {
            if (Keys == null) return null;
            for (var i = 0; i < Keys.Count; i++) if (Keys[i] == key) return Children[i];
            return null;
        }
    }

    /// <summary>
    /// A JSON reader that keeps the source.
    ///
    /// ── WHY THIS EXISTS RATHER THAN JsonUtility ──────────────────────────────────
    ///
    /// Unity's serialiser maps JSON onto typed fields, and the FSM format cannot be
    /// expressed that way: it is open at the leaves - thirty-odd parameter kinds, a
    /// nested FsmProperty with fifteen slots, arrays whose element type is data - and
    /// it distinguishes an ABSENT key from one holding null. A typed model flattens
    /// exactly the distinctions the format exists to carry.
    ///
    /// So this parses to a generic tree. Unity learns JSON, not the FSM schema, which
    /// keeps the schema single-implementation on the C# side where it belongs.
    ///
    /// ── AND WHY IT KEEPS SPANS ───────────────────────────────────────────────────
    ///
    /// `Write` SPLICES: it copies the source and substitutes only the spans an author
    /// actually edited. A document that is opened and closed is returned byte for byte,
    /// including whitespace, key order and number spelling - not because the writer is
    /// careful, but because it never rewrote anything.
    /// </summary>
    public static class BpJson
    {
        /// <summary>Parse, or return null with a reason.</summary>
        public static BpJsonNode Parse(string src, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(src)) { error = "empty document"; return null; }

            var i = 0;
            BpJsonNode root;
            try
            {
                SkipWs(src, ref i);
                root = ParseValue(src, ref i);
                SkipWs(src, ref i);
                if (i < src.Length)
                {
                    error = $"unexpected text after the document at offset {i}";
                    return null;
                }
            }
            catch (BpJsonError e) { error = e.Message; return null; }

            return root;
        }

        /// <summary>
        /// The source with every edit spliced in. With no edits this returns
        /// <paramref name="src"/> unchanged, which is the acceptance criterion for the
        /// whole editor and the reason spans exist.
        /// </summary>
        public static string Write(string src, BpJsonNode root)
        {
            if (!Touched(root)) return src;          // the byte-identity guarantee

            var sb = new StringBuilder(src.Length + 64);

            // ANYTHING OUTSIDE THE ROOT NODE IS STILL PART OF THE FILE. Every document
            // here ends `}\n`, and the root's span stops at the brace - so emitting only
            // the root drops the trailing newline on any edit, silently, in a format
            // whose acceptance criterion is byte-identity. Caught by the harness on a
            // value edit, where the length was one short of exact.
            sb.Append(src, 0, root.Start);
            Emit(src, root, sb);
            sb.Append(src, root.End, src.Length - root.End);

            return sb.ToString();
        }

        /// <summary>Drop every pending edit, so a tree can be reused after a revert.</summary>
        public static void ClearEdits(BpJsonNode n)
        {
            if (n == null) return;
            n.Edit = null;
            n.ClearStructural();
            if (n.Children != null) for (var i = 0; i < n.Children.Count; i++) ClearEdits(n.Children[i]);
        }

        /// <summary>Has anything in this subtree been edited, structurally or otherwise?</summary>
        private static bool Touched(BpJsonNode n)
        {
            if (n == null) return false;
            if (n.Edit != null || n.HasStructuralEdits) return true;
            if (n.Children != null)
                for (var i = 0; i < n.Children.Count; i++)
                    if (Touched(n.Children[i])) return true;
            return false;
        }

        /// <summary>
        /// Write one node, recursing only where something changed.
        ///
        /// AN UNTOUCHED SUBTREE IS COPIED, NEVER REGENERATED. That is the whole reason
        /// the spans exist: whitespace, key order and number spelling survive because
        /// nothing rewrote them, not because the writer reproduced them correctly.
        /// </summary>
        private static void Emit(string src, BpJsonNode n, StringBuilder sb)
        {
            if (n.Edit != null) { sb.Append(n.Edit); return; }         // owns its subtree
            if (!Touched(n)) { sb.Append(src, n.Start, n.End - n.Start); return; }
            if (n.IsLeaf) { sb.Append(src, n.Start, n.End - n.Start); return; }

            // MEMBERSHIP UNCHANGED: copy this container's own text and recurse only
            // into the children that changed. Rebuilding it instead would re-emit every
            // separator from one representative gap, which reflows any container whose
            // whitespace is not uniform - and a container holding a multi-line child has
            // gaps of different lengths by construction.
            if (!n.HasStructuralEdits)
            {
                var at = n.Start;
                for (var i = 0; n.Children != null && i < n.Children.Count; i++)
                {
                    var c = n.Children[i];
                    sb.Append(src, at, c.Start - at);
                    Emit(src, c, sb);
                    at = c.End;
                }
                sb.Append(src, at, n.End - at);
                return;
            }

            EmitContainer(src, n, sb);
        }

        /// <summary>
        /// Rebuild a container whose membership changed, reusing the source's own
        /// punctuation so inserted entries inherit its layout.
        ///
        /// THE SEPARATOR IS COPIED, NOT COMPOSED. The text between two existing
        /// children is already this document's comma-plus-indentation, so reusing it
        /// makes a new entry match without the writer knowing what indentation is.
        /// Only a container too small to have one - empty, or down to a single child -
        /// needs anything synthesised, and then it is derived from the container's own
        /// line rather than assumed.
        /// </summary>
        private static void EmitContainer(string src, BpJsonNode n, StringBuilder sb)
        {
            var isArray = n.Kind == BpJsonKind.Array;
            var count = n.Children == null ? 0 : n.Children.Count;

            // The surviving sequence: -1 marks inserted text, >=0 an original child.
            var slotIndex = new List<int>();
            var slotText = new List<string>();
            // IN EMIT ORDER, which is natural unless something was moved. An insert stays
            // attached to the child it was queued before, wherever that child now sits.
            var order = n.EmitOrder();
            for (var o = 0; o < order.Count; o++)
            {
                var i = order[o];
                foreach (var t in n.InsertsBefore(i)) { slotIndex.Add(-1); slotText.Add(t); }
                if (!n.IsRemoved(i)) { slotIndex.Add(i); slotText.Add(null); }
            }
            foreach (var t in n.InsertsBefore(count)) { slotIndex.Add(-1); slotText.Add(t); }

            sb.Append(isArray ? '[' : '{');

            // Everything removed, or an empty container left empty: collapse rather
            // than leave the brackets holding stranded whitespace.
            if (slotIndex.Count == 0) { sb.Append(isArray ? ']' : '}'); return; }

            string open, sep, close;
            Layout(src, n, count, out open, out sep, out close);

            for (var k = 0; k < slotIndex.Count; k++)
            {
                // A KEPT CHILD BRINGS ITS OWN SEPARATOR. Reusing the gap that
                // originally preceded it means an irregularly laid-out container keeps
                // its irregularities everywhere except around the entries that
                // actually changed. Only an inserted entry, or one promoted to first by
                // a removal, needs the representative.
                if (k == 0) sb.Append(open);
                else
                {
                    var i = slotIndex[k];
                    sb.Append(i > 0
                        ? src.Substring(n.Children[i - 1].End,
                                        n.Children[i].SlotStart - n.Children[i - 1].End)
                        : sep);
                }

                if (slotIndex[k] < 0) { sb.Append(slotText[k]); continue; }

                var child = n.Children[slotIndex[k]];
                // The key and colon for an object; nothing for an array.
                sb.Append(src, child.SlotStart, child.Start - child.SlotStart);
                Emit(src, child, sb);
            }
            sb.Append(close);
            sb.Append(isArray ? ']' : '}');
        }

        /// <summary>
        /// The three pieces of punctuation a container is laid out with: after the
        /// opening bracket, between entries, and before the closing bracket.
        /// </summary>
        private static void Layout(string src, BpJsonNode n, int count,
                                   out string open, out string sep, out string close)
        {
            if (count > 0)
            {
                open  = src.Substring(n.Start + 1, n.Children[0].SlotStart - n.Start - 1);
                close = src.Substring(n.Children[count - 1].End,
                                      n.End - 1 - n.Children[count - 1].End);
            }
            else
            {
                // An empty container has no interior to copy, so its layout comes from
                // its own line. Two spaces is this format's step - every document here
                // is written by Json.cs, which indents by two.
                var indent = IndentOf(src, n.Start);
                open  = "\n" + indent + "  ";
                close = "\n" + indent;
            }

            if (count > 1)
                sep = src.Substring(n.Children[0].End,
                                    n.Children[1].SlotStart - n.Children[0].End);
            else
                // Nothing to copy. A separator is a comma plus whatever `open` used, so
                // a one-child container grows in its own shape; a single-line one stays
                // single-line.
                sep = open.IndexOf('\n') >= 0 ? "," + open : ", ";
        }

        /// <summary>The leading whitespace of the line <paramref name="at"/> sits on.</summary>
        private static string IndentOf(string src, int at)
        {
            var lineStart = at;
            while (lineStart > 0 && src[lineStart - 1] != '\n') lineStart--;

            var end = lineStart;
            while (end < src.Length && (src[end] == ' ' || src[end] == '\t')) end++;
            return src.Substring(lineStart, end - lineStart);
        }

        // ── the parser ───────────────────────────────────────────────────────

        private sealed class BpJsonError : System.Exception
        {
            public BpJsonError(string m) : base(m) { }
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length)
            {
                var c = s[i];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') i++;
                else break;
            }
        }

        private static BpJsonNode ParseValue(string s, ref int i)
        {
            if (i >= s.Length) throw new BpJsonError("document ended early");

            var c = s[i];
            if (c == '{') return ParseObject(s, ref i);
            if (c == '[') return ParseArray(s, ref i);
            if (c == '"') return ParseString(s, ref i);
            if (c == 't' || c == 'f') return ParseWord(s, ref i, BpJsonKind.Bool);
            if (c == 'n') return ParseWord(s, ref i, BpJsonKind.Null);
            return ParseNumber(s, ref i);
        }

        private static BpJsonNode ParseObject(string s, ref int i)
        {
            var n = new BpJsonNode
            {
                Kind = BpJsonKind.Object, Start = i,
                Keys = new List<string>(), Children = new List<BpJsonNode>()
            };
            i++;                                        // {
            SkipWs(s, ref i);

            if (i < s.Length && s[i] == '}') { i++; n.End = i; return n; }

            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != '"') throw new BpJsonError($"expected a key at offset {i}");

                var keyNode = ParseString(s, ref i);
                n.Keys.Add(Unquote(keyNode.Raw(s)));

                SkipWs(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new BpJsonError($"expected ':' at offset {i}");
                i++;

                SkipWs(s, ref i);
                var value = ParseValue(s, ref i);
                // The slot starts at the KEY, not the value - see BpJsonNode.SlotStart.
                value.SlotStart = keyNode.Start;
                n.Children.Add(value);

                SkipWs(s, ref i);
                if (i >= s.Length) throw new BpJsonError("object not closed");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == '}') { i++; n.End = i; return n; }
                throw new BpJsonError($"expected ',' or '}}' at offset {i}");
            }
        }

        private static BpJsonNode ParseArray(string s, ref int i)
        {
            var n = new BpJsonNode
            {
                Kind = BpJsonKind.Array, Start = i, Children = new List<BpJsonNode>()
            };
            i++;                                        // [
            SkipWs(s, ref i);

            if (i < s.Length && s[i] == ']') { i++; n.End = i; return n; }

            while (true)
            {
                SkipWs(s, ref i);
                var item = ParseValue(s, ref i);
                item.SlotStart = item.Start;      // no key, so the slot is the value
                n.Children.Add(item);

                SkipWs(s, ref i);
                if (i >= s.Length) throw new BpJsonError("array not closed");
                if (s[i] == ',') { i++; continue; }
                if (s[i] == ']') { i++; n.End = i; return n; }
                throw new BpJsonError($"expected ',' or ']' at offset {i}");
            }
        }

        private static BpJsonNode ParseString(string s, ref int i)
        {
            var start = i;
            i++;                                        // opening quote
            while (i < s.Length)
            {
                var c = s[i];
                if (c == '\\') { i += 2; continue; }     // skip the escape AND what it escapes
                if (c == '"') { i++; return new BpJsonNode { Kind = BpJsonKind.String, Start = start, End = i }; }
                i++;
            }
            throw new BpJsonError($"string starting at offset {start} is not closed");
        }

        private static BpJsonNode ParseWord(string s, ref int i, BpJsonKind kind)
        {
            var start = i;
            while (i < s.Length && s[i] >= 'a' && s[i] <= 'z') i++;
            var word = s.Substring(start, i - start);
            if (word != "true" && word != "false" && word != "null")
                throw new BpJsonError($"'{word}' at offset {start} is not a JSON literal");
            return new BpJsonNode { Kind = kind, Start = start, End = i };
        }

        private static BpJsonNode ParseNumber(string s, ref int i)
        {
            var start = i;
            if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
            while (i < s.Length)
            {
                var c = s[i];
                if ((c >= '0' && c <= '9') || c == '.' || c == 'e' || c == 'E' || c == '-' || c == '+') i++;
                else break;
            }
            if (i == start) throw new BpJsonError($"expected a value at offset {start}");
            return new BpJsonNode { Kind = BpJsonKind.Number, Start = start, End = i };
        }

        /// <summary>A quoted JSON string as its text, escapes resolved.</summary>
        public static string Unquote(string quoted)
        {
            if (string.IsNullOrEmpty(quoted) || quoted[0] != '"') return quoted;

            var sb = new StringBuilder(quoted.Length);
            for (var i = 1; i < quoted.Length - 1; i++)
            {
                var c = quoted[i];
                if (c != '\\') { sb.Append(c); continue; }

                i++;
                if (i >= quoted.Length - 1) break;
                var e = quoted[i];
                if (e == 'n') sb.Append('\n');
                else if (e == 't') sb.Append('\t');
                else if (e == 'r') sb.Append('\r');
                else if (e == 'b') sb.Append('\b');
                else if (e == 'f') sb.Append('\f');
                else if (e == 'u' && i + 4 < quoted.Length - 1)
                {
                    var hex = quoted.Substring(i + 1, 4);
                    int code;
                    if (int.TryParse(hex, System.Globalization.NumberStyles.HexNumber,
                                     System.Globalization.CultureInfo.InvariantCulture, out code))
                    { sb.Append((char)code); i += 4; }
                    else sb.Append(e);
                }
                else sb.Append(e);                       // \" \\ \/ and anything else
            }
            return sb.ToString();
        }

        /// <summary>Text as a quoted JSON string, for writing an edit back.</summary>
        public static string Quote(string text)
        {
            if (text == null) return "null";
            var sb = new StringBuilder(text.Length + 2);
            sb.Append('"');
            foreach (var c in text)
            {
                if (c == '"') sb.Append("\\\"");
                else if (c == '\\') sb.Append("\\\\");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
