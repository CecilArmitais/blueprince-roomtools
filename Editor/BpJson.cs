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

        /// <summary>Object keys, in source order. Null unless Kind is Object.</summary>
        public List<string> Keys;

        /// <summary>Object values or array items, parallel to Keys for an object.</summary>
        public List<BpJsonNode> Children;

        /// <summary>
        /// Replacement text, or null if untouched. Set this to edit; the writer splices
        /// it over the span. It is raw JSON, so a string value must arrive quoted.
        /// </summary>
        public string Edit;

        public bool IsLeaf { get { return Kind != BpJsonKind.Object && Kind != BpJsonKind.Array; } }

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
            var edits = new List<BpJsonNode>();
            Collect(root, edits);
            if (edits.Count == 0) return src;

            edits.Sort((a, b) => a.Start.CompareTo(b.Start));

            var sb = new StringBuilder(src.Length + 64);
            var at = 0;
            for (var k = 0; k < edits.Count; k++)
            {
                var n = edits[k];
                if (n.Start < at) continue;          // nested inside an edited parent
                sb.Append(src, at, n.Start - at);
                sb.Append(n.Edit);
                at = n.End;
            }
            sb.Append(src, at, src.Length - at);
            return sb.ToString();
        }

        /// <summary>Drop every pending edit, so a tree can be reused after a revert.</summary>
        public static void ClearEdits(BpJsonNode n)
        {
            if (n == null) return;
            n.Edit = null;
            if (n.Children != null) for (var i = 0; i < n.Children.Count; i++) ClearEdits(n.Children[i]);
        }

        private static void Collect(BpJsonNode n, List<BpJsonNode> into)
        {
            if (n == null) return;
            if (n.Edit != null) { into.Add(n); return; }   // an edited container owns its subtree
            if (n.Children != null) for (var i = 0; i < n.Children.Count; i++) Collect(n.Children[i], into);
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
                n.Children.Add(ParseValue(s, ref i));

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
                n.Children.Add(ParseValue(s, ref i));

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
