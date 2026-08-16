using System.Collections.Generic;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>One action type, as the catalogue records it.</summary>
    public sealed class BpActionType
    {
        public string FullName;      // HutongGames.PlayMaker.Actions.SendEvent
        public string ShortName;     // SendEvent
        public int Uses;             // occurrences measured across the game; 0 is normal
        public string Category;      // PlayMaker's own, already a path: "ArrayMaker/ArrayList"
        public bool Obsolete;        // PlayMaker's [Obsolete] attribute, harvested
        public string Deprecated;    // OURS, with the reason; null when we make no claim
        public List<string> FieldNames = new List<string>();
        public List<string> FieldTypes = new List<string>();
        /// <summary>Ours, paraphrased, applied at load. Null where none is written yet.</summary>
        public List<string> FieldTooltips = new List<string>();
    }

    /// <summary>
    /// The action catalogue, and what a new action of a given type looks like.
    ///
    /// ── WHY A PICKER RATHER THAN A TEMPLATE ──────────────────────────────────────
    ///
    /// Every other array has one entry shape. An action's fields follow from its TYPE,
    /// and there are 1749 of them, so the type has to be chosen before anything can be
    /// built. `fsm-catalogue.json` carries the field list per type, PlayMaker's own
    /// `category`, an `obsolete` flag, and a `uses` count measured across the game.
    ///
    /// ── `uses` ORDERS THE LIST; IT DOES NOT DECIDE MEMBERSHIP ────────────────────
    ///
    /// It used to do both, and that was a bug worth remembering. The catalogue's type
    /// list was built by walking the game's FSMs, so its minimum `uses` was 1 and 1395
    /// of the 1749 types - 80% of the library - could not be picked at all. A SHIPPED
    /// GAME CONTAINS NO DEBUG ACTIONS BY CONSTRUCTION, so the actions an author most
    /// needs when something will not fire were exactly the ones measured at zero and
    /// therefore missing. `uses == 0` is now normal and meaningful.
    ///
    /// ── EVERY FIELD IS EMITTED, NOT JUST THE REQUIRED ONES ───────────────────────
    ///
    /// The tree cannot add a key to an object, so a field left out of a new action is a
    /// field the author cannot reach without the Raw text box. The median action carries
    /// six, so writing all of them costs little and strands nobody. 2215 of the 10342 are
    /// marked required; that flag is not used here for the same reason.
    ///
    /// ── DEGRADES HONESTLY ────────────────────────────────────────────────────────
    ///
    /// A field whose type this does not know is written `{"kind": ..., "absent": true}`,
    /// which the format already means: the wrapper object is missing, so the importer
    /// leaves whatever the action constructed itself. That covers FsmVar, FsmArray,
    /// FsmProperty and friends - about 5% of fields - where a guessed structure would be
    /// worse than none, since a wrong one imports cleanly and misbehaves.
    ///
    /// ── NO UnityEngine DEPENDENCY ────────────────────────────────────────────────
    ///
    /// Same reason as BpJson and BpFsmTemplates: testable outside the editor, and the
    /// failure mode is silent. FsmImport reports an unknown FIELD, but a field written
    /// with the wrong KIND or shape is read as best it can be and the action misbehaves
    /// in play.
    /// </summary>
    public static class BpFsmActions
    {
        private static readonly List<BpActionType> _types = new List<BpActionType>();
        private static readonly Dictionary<string, BpActionType> _byName =
            new Dictionary<string, BpActionType>();

        /// <summary>Whether <see cref="Load"/> has succeeded.</summary>
        public static bool Ready { get { return _types.Count > 0; } }

        /// <summary>Every known type, most-used first. Empty until loaded.</summary>
        public static List<BpActionType> All { get { return _types; } }

        /// <summary>
        /// The shortlist the picker opens on, in this order.
        ///
        /// CURATED, NOT COMPUTED, and the difference matters. Frequency describes what
        /// THIS GAME does, and a shipped game contains almost no debug actions by
        /// construction - DebugLog is used 6 times and ranks ~330th, while the rest of
        /// its family is at zero. Those are the first things an author reaches for when
        /// an FSM will not fire, so a purely frequency-ranked shortlist would omit
        /// precisely what a stuck author needs.
        ///
        /// Frequency is still the input. Measured across all 12,036 FSMs by BREADTH -
        /// how many distinct machines use a thing - rather than raw occurrences, because
        /// a few enormous FSMs dominate the raw count. SendEvent leads both (51.9% of
        /// FSMs); ArrayList* and PmtSpawn rank high on volume but are concentrated glue.
        ///
        /// RewiredPlayerGetButtonDown IS HERE AND GetKeyDown IS NOT, which inverts the
        /// raw counts (876 vs 2676). GetKeyDown is concentrated - 64 distinct owners,
        /// nearly all of them keyboard-literal screens like RESOLUTIONS and the password
        /// entry. The Rewired action spans 183 owners across actual gameplay, and it is
        /// the one that respects rebinding and gamepads. An author reaching for
        /// GetKeyDown to mean "the player pressed interact" is writing a bug.
        ///
        /// SetProperty and CallMethod are DELIBERATELY ABSENT despite ranking 8th and
        /// 11th on breadth: they are generic reflection escape hatches, and a beginner
        /// who picks one from a shortlist gets a silent no-op rather than an error.
        /// </summary>
        public static readonly string[] Common =
        {
            // events and flow
            "HutongGames.PlayMaker.Actions.SendEvent",
            "HutongGames.PlayMaker.Actions.Wait",
            "HutongGames.PlayMaker.Actions.NextFrameEvent",
            // interaction
            "HutongGames.PlayMaker.Actions.MousePickEvent",
            "Rewired.Integration.PlayMaker.RewiredPlayerGetButtonDown",
            "HutongGames.PlayMaker.Actions.TriggerEvent",
            // objects
            "HutongGames.PlayMaker.Actions.ActivateGameObject",
            "HutongGames.PlayMaker.Actions.GetOwner",
            "HutongGames.PlayMaker.Actions.SetParent",
            "HutongGames.PlayMaker.Actions.CreateObject",
            "HutongGames.PlayMaker.Actions.DestroyObject",
            // variables
            "HutongGames.PlayMaker.Actions.GetFsmBool",
            "HutongGames.PlayMaker.Actions.SetFsmBool",
            "HutongGames.PlayMaker.Actions.GetFsmInt",
            "HutongGames.PlayMaker.Actions.SetFsmInt",
            "HutongGames.PlayMaker.Actions.GetFsmGameObject",
            "HutongGames.PlayMaker.Actions.SetFsmGameObject",
            // branching
            "HutongGames.PlayMaker.Actions.BoolTest",
            "HutongGames.PlayMaker.Actions.IntCompare",
            "HutongGames.PlayMaker.Actions.StringCompare",
            // transform
            "HutongGames.PlayMaker.Actions.SetPosition",
            "HutongGames.PlayMaker.Actions.SetRotation",
            "HutongGames.PlayMaker.Actions.SetScale",
            // audio
            "HutongGames.PlayMaker.Actions.PlaySound",
            // debug
            "HutongGames.PlayMaker.Actions.DebugLog",
            "HutongGames.PlayMaker.Actions.DebugFsmVariable",
        };

        private static readonly List<string> _templates = new List<string>();

        /// <summary>
        /// FSM template names the game ships. Read by the template dropdown.
        ///
        /// FROM `fsm-uses.json`, not the catalogue - templates are ASSETS, so they are not
        /// resident when the plugin harvests at load, and the sampler that runs on scene
        /// loads is the first thing that can see them.
        ///
        /// Parsed here rather than by a separate loader because both files are already
        /// being read: the last time these had their own loading path, deleting the file
        /// they came from emptied the dropdown and nothing said so.
        /// </summary>
        public static List<string> Templates { get { return _templates; } }

        /// <summary>The game build the loaded catalogue was generated from.</summary>
        public static string GeneratedFromVersion { get; private set; }

        /// <summary>
        /// Size and timestamp of the GameAssembly.dll the catalogue was generated from.
        /// Bytes is -1 when the generator could not stat it. Used only for staleness.
        /// </summary>
        public static long GeneratedFromAssemblyBytes { get; private set; }
        public static string GeneratedFromAssemblyUtc { get; private set; }

        /// <summary>Drop everything, so the next load re-reads from disk.</summary>
        public static void Unload()
        {
            _types.Clear();
            _byName.Clear();
            _templates.Clear();
            GeneratedFromVersion = null;
            GeneratedFromAssemblyBytes = -1;
            GeneratedFromAssemblyUtc = null;
        }

        /// <summary>
        /// Assemble the catalogue from its generated and authored halves. Returns false and
        /// explains rather than throwing - a missing or malformed catalogue should degrade
        /// the picker, not the inspector.
        ///
        /// Only <paramref name="catalogueJson"/> is required. The other three are optional
        /// and each degrades in its own visible way: without uses every category sorts
        /// alphabetically, without overrides fifteen actions land in `Uncategorized`, and
        /// without tooltips fields simply have no help text.
        ///
        /// ── OURS IS APPLIED HERE, NOT BAKED IN ───────────────────────────────────
        ///
        /// The generated half holds nothing we wrote, which is what lets a game patch
        /// regenerate it wholesale without a merge step and without any risk to authoring
        /// work. The cost is this function; the alternative was a tool that had to refuse
        /// to overwrite its own output.
        /// </summary>
        public static bool Load(string catalogueJson, string usesJson,
                                string overridesJson, string tooltipsJson, out string error)
        {
            Unload();

            var root = BpJson.Parse(catalogueJson, out error);
            if (root == null) return false;

            ReadMeta(root, catalogueJson);

            var actions = root.Get("actions");
            if (actions == null || actions.Keys == null)
            { error = "no 'actions' object in the catalogue"; return false; }

            for (var i = 0; i < actions.Keys.Count; i++)
            {
                var full = actions.Keys[i];
                var entry = actions.Children[i];

                var t = new BpActionType { FullName = full };
                var dot = full.LastIndexOf('.');
                t.ShortName = dot >= 0 && dot < full.Length - 1 ? full.Substring(dot + 1) : full;

                var cat = entry.Get("category");
                if (cat != null) t.Category = BpJson.Unquote(cat.Raw(catalogueJson));

                t.Obsolete = entry.Get("obsolete") != null;

                var dep = entry.Get("deprecated");
                if (dep != null) t.Deprecated = BpJson.Unquote(dep.Raw(catalogueJson));

                var fields = entry.Get("fields");
                if (fields != null && fields.Children != null)
                    for (var f = 0; f < fields.Children.Count; f++)
                    {
                        var fld = fields.Children[f];
                        var n = fld.Get("name");
                        var ty = fld.Get("type");
                        if (n == null || ty == null) continue;
                        t.FieldNames.Add(BpJson.Unquote(n.Raw(catalogueJson)));
                        t.FieldTypes.Add(BpJson.Unquote(ty.Raw(catalogueJson)));
                        t.FieldTooltips.Add(null);
                    }

                _types.Add(t);
                _byName[full] = t;
            }

            ApplyUses(usesJson);
            ApplyOverrides(overridesJson);
            ApplyTooltips(tooltipsJson);

            _types.Sort((a, b) => b.Uses.CompareTo(a.Uses));
            error = null;
            return true;
        }

        // ── the authored halves, layered on top ──────────────────────────────────

        private static void ReadMeta(BpJsonNode root, string src)
        {
            GeneratedFromAssemblyBytes = -1;
            var meta = root.Get("_meta");
            if (meta == null) return;

            var v = meta.Get("gameVersion");
            if (v != null) GeneratedFromVersion = BpJson.Unquote(v.Raw(src));

            var b = meta.Get("gameAssemblyBytes");
            if (b != null)
            {
                long parsed;
                if (long.TryParse(b.Raw(src), out parsed)) GeneratedFromAssemblyBytes = parsed;
            }

            var u = meta.Get("gameAssemblyUtc");
            if (u != null) GeneratedFromAssemblyUtc = BpJson.Unquote(u.Raw(src));
        }

        /// <summary>
        /// Usage counts, from the plugin's separate observation file.
        ///
        /// A count for a type the catalogue does not contain is IGNORED rather than treated
        /// as an error: the two files are written at different moments, and a uses file
        /// left over from a previous game build can legitimately name actions that no
        /// longer exist.
        /// </summary>
        private static void ApplyUses(string usesJson)
        {
            if (string.IsNullOrEmpty(usesJson)) return;
            string err;
            var root = BpJson.Parse(usesJson, out err);
            if (root == null) return;

            // Template names ride with the counts, not with the catalogue: both are things
            // only observable once scenes have loaded, which is why this file exists.
            var templates = root.Get("templates");
            if (templates != null && templates.Children != null)
                for (var i = 0; i < templates.Children.Count; i++)
                    _templates.Add(BpJson.Unquote(templates.Children[i].Raw(usesJson)));

            var uses = root.Get("uses");
            if (uses == null || uses.Keys == null) return;

            for (var i = 0; i < uses.Keys.Count; i++)
            {
                BpActionType t;
                if (!_byName.TryGetValue(uses.Keys[i], out t)) continue;
                int n;
                if (int.TryParse(uses.Children[i].Raw(usesJson), out n)) t.Uses = n;
            }
        }

        /// <summary>
        /// Our category assignments and deprecation notes.
        ///
        /// `deprecated` is deliberately a DIFFERENT field from `obsolete`. That one is
        /// PlayMaker's own [Obsolete] attribute, harvested from the build; this is our
        /// judgement. Merging them would let our opinion be read as the vendor's - and
        /// since not one of the game's own actions carries the attribute, every note here
        /// would have been misattributed.
        /// </summary>
        private static void ApplyOverrides(string overridesJson)
        {
            if (string.IsNullOrEmpty(overridesJson)) return;
            string err;
            var root = BpJson.Parse(overridesJson, out err);
            if (root == null) return;

            Section(root.Get("categories"), overridesJson, (t, value) => t.Category = value);
            Section(root.Get("deprecated"), overridesJson, (t, value) => t.Deprecated = value);
        }

        private static void ApplyTooltips(string tooltipsJson)
        {
            if (string.IsNullOrEmpty(tooltipsJson)) return;
            string err;
            var root = BpJson.Parse(tooltipsJson, out err);
            if (root == null) return;

            var byAction = root.Get("tooltips");
            if (byAction == null || byAction.Keys == null) return;

            for (var i = 0; i < byAction.Keys.Count; i++)
            {
                BpActionType t;
                if (!_byName.TryGetValue(byAction.Keys[i], out t)) continue;

                var fields = byAction.Children[i];
                if (fields.Keys == null) continue;
                for (var f = 0; f < fields.Keys.Count; f++)
                {
                    var at = t.FieldNames.IndexOf(fields.Keys[f]);
                    if (at < 0) continue;
                    t.FieldTooltips[at] = BpJson.Unquote(fields.Children[f].Raw(tooltipsJson));
                }
            }
        }

        /// <summary>
        /// Walk one string-valued map of full action name to value, skipping the "_"-
        /// prefixed keys the overrides file uses to explain itself where the rows are.
        /// </summary>
        private static void Section(BpJsonNode section, string src, System.Action<BpActionType, string> set)
        {
            if (section == null || section.Keys == null) return;
            for (var i = 0; i < section.Keys.Count; i++)
            {
                var key = section.Keys[i];
                if (string.IsNullOrEmpty(key) || key[0] == '_') continue;
                BpActionType t;
                if (!_byName.TryGetValue(key, out t)) continue;
                set(t, BpJson.Unquote(section.Children[i].Raw(src)));
            }
        }

        /// <summary>
        /// One new action of <paramref name="fullName"/>, as raw JSON.
        ///
        /// Shape and per-kind bodies are transcribed from FsmExport's WriteAction and
        /// WriteWrapperBody, which define the format.
        /// </summary>
        public static string Build(string fullName)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("{ \"type\": ").Append(BpJson.Quote(fullName));
            sb.Append(", \"enabled\": true, \"params\": {");

            BpActionType t;
            if (_byName.TryGetValue(fullName, out t))
                for (var i = 0; i < t.FieldNames.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(' ').Append(BpJson.Quote(t.FieldNames[i])).Append(": ");
                    sb.Append(Param(t.FieldTypes[i]));
                }

            sb.Append(t != null && t.FieldNames.Count > 0 ? " } }" : "} }");
            return sb.ToString();
        }

        /// <summary>One parameter at its resting value, shaped by its declared type.</summary>
        private static string Param(string declaredType)
        {
            // An array field carries its elements rather than a value; an empty one is
            // legal and is what a new action should have.
            if (declaredType != null && declaredType.EndsWith("[]"))
            {
                var element = declaredType.Substring(0, declaredType.Length - 2);
                return "{ \"kind\": " + BpJson.Quote(Kind(element))
                     + ", \"array\": true, \"items\": [] }";
            }

            var kind = Kind(declaredType);
            var body = Body(kind);
            return body == null
                ? "{ \"kind\": " + BpJson.Quote(kind) + ", \"absent\": true }"
                : "{ \"kind\": " + BpJson.Quote(kind) + ", " + body + " }";
        }

        /// <summary>
        /// A declared type name mapped to its FsmParamKind, mirroring
        /// FsmReflect.Classify - which classifies by TYPE NAME for the same reason this
        /// does: field names are chosen per action and vary, the type decides the shape.
        ///
        /// Anything unrecognised becomes RawEnum when it looks like a bare enum, and
        /// Unknown otherwise. Both are written absent, so a miss costs the author a
        /// default rather than a broken action.
        /// </summary>
        private static string Kind(string declaredType)
        {
            switch (declaredType)
            {
                case "FsmInt":             return "FsmInt";
                case "FsmFloat":           return "FsmFloat";
                case "FsmBool":            return "FsmBool";
                case "FsmString":          return "FsmString";
                case "FsmVector2":         return "FsmVector2";
                case "FsmVector3":         return "FsmVector3";
                case "FsmColor":           return "FsmColor";
                case "FsmRect":            return "FsmRect";
                case "FsmQuaternion":      return "FsmQuaternion";
                case "FsmEnum":            return "FsmEnum";
                case "FsmGameObject":      return "FsmGameObject";
                case "FsmObject":          return "FsmObject";
                case "FsmMaterial":        return "FsmMaterial";
                case "FsmTexture":         return "FsmTexture";
                case "FsmOwnerDefault":    return "FsmOwnerDefault";
                case "FsmEvent":           return "FsmEvent";
                case "FsmEventTarget":     return "FsmEventTarget";
                case "FsmVar":             return "FsmVar";
                case "FsmArray":           return "FsmArray";
                case "FsmProperty":        return "FsmProperty";
                case "FsmTemplateControl": return "FsmTemplateControl";
                case "FunctionCall":       return "FunctionCall";
                case "LayoutOption":       return "LayoutOption";
                case "FsmAnimationCurve":
                case "AnimationCurve":     return "AnimationCurve";

                case "Boolean":            return "RawBool";
                case "Int32":              return "RawInt";
                case "Single":             return "RawFloat";
                case "String":             return "RawString";
                case "Vector2":            return "RawVector2";
                case "Vector3":            return "RawVector3";
                case "Color":              return "RawColor";
                case "Rect":               return "RawRect";
                case "Quaternion":         return "RawQuaternion";
            }

            // Everything left in the catalogue that is not an Fsm* wrapper or a bare
            // primitive is an enum declared on the action - Space, LoopType, EaseType,
            // KeyCode and 40-odd others. They are written absent either way, so the kind
            // is a label rather than a decision.
            return "RawEnum";
        }

        /// <summary>
        /// The body of a parameter at rest, or null when this kind has no shape worth
        /// guessing and should be written absent.
        /// </summary>
        private static string Body(string kind)
        {
            switch (kind)
            {
                case "FsmInt":
                case "FsmFloat":
                case "RawInt":
                case "RawFloat":        return "\"value\": 0";
                case "FsmBool":
                case "RawBool":         return "\"value\": false";
                case "FsmString":
                case "RawString":       return "\"value\": \"\"";

                case "FsmVector2":
                case "RawVector2":      return "\"x\": 0, \"y\": 0";
                case "FsmVector3":
                case "RawVector3":      return "\"x\": 0, \"y\": 0, \"z\": 0";
                case "FsmColor":
                case "RawColor":        return "\"r\": 0, \"g\": 0, \"b\": 0, \"a\": 1";
                case "FsmRect":
                case "RawRect":         return "\"x\": 0, \"y\": 0, \"w\": 0, \"h\": 0";
                case "FsmQuaternion":
                case "RawQuaternion":   return "\"x\": 0, \"y\": 0, \"z\": 0, \"w\": 1";

                // An empty event name is a real resting state - the author picks one from
                // the document's own events, which the tree already offers as a dropdown.
                case "FsmEvent":        return "\"event\": \"\"";

                // A null ref is a legitimately null value rather than a failure, and
                // copyTo is always emitted and always null from the exporter.
                case "FsmGameObject":
                case "FsmObject":
                case "FsmMaterial":
                case "FsmTexture":
                case "RawUnityObject":  return "\"ref\": null, \"copyTo\": null";

                // The commonest field in the catalogue, 165 of 1976. Defaulting to the
                // owner is both the usual authoring intent and the only option that needs
                // no second value.
                case "FsmOwnerDefault":
                    return "\"ownerOption\": \"UseOwner\", \"ref\": null, \"copyTo\": null";
            }

            // FsmEnum needs a type this cannot know; FsmVar, FsmArray, FsmProperty,
            // FsmEventTarget, FunctionCall, LayoutOption and AnimationCurve are nested
            // structures where a guess imports cleanly and misbehaves.
            return null;
        }
    }
}
