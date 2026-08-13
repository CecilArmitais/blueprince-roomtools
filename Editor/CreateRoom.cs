using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// A new room: the root, the container skeleton, and the doors its SHAPE implies.
    ///
    /// Deliberately bare beyond that. This is not a worked example and not a demo - it is
    /// the starting point a real author begins from, so it ships no meshes and no art.
    /// Everything it creates is either structure the conventions expect, the one thing
    /// without which a room cannot export at all, or a door skeleton that would otherwise
    /// have to be assembled by hand from four nested nodes and three FSM documents.
    ///
    /// (The room that DOES carry a worked example is a test fixture and lives with the
    /// dev tools, not in this package. Shipping a fixture as onboarding meant every change
    /// to our test room was a change to what users were handed.)
    ///
    /// WHY SHAPE DRIVES DOORS. Rotator, walls and doors are one decision, not three: the
    /// rotator decides where the game may legally place the room, the walls decide which
    /// sides it advertises, and the doors decide where you can actually walk. Picking them
    /// separately is how a room gets offered in a position its doors cannot connect from.
    /// Choosing a shape sets all three at once and they cannot disagree - the exporter
    /// derives the walls from the door objects, so there is only one source of truth left.
    ///
    /// WHY THERE IS A FLOOR COLLIDER. The exporter measures walkability rather than
    /// synthesising a floor - 49 downward rays against the room's own colliders - and
    /// REFUSES an export with no collision at all. A room you fall through drops the
    /// player into the next day, silently, so that refusal is right. "Minimum needed to
    /// export" therefore includes collision. It is a bare BoxCollider: no mesh, no
    /// renderer, no art decision made on the author's behalf.
    /// </summary>
    public sealed class CreateRoomWindow : EditorWindow
    {
        private RoomShape _shape = RoomShape.DeadEnd;
        private float _inset = RoomShapes.StockInset;

        private RoomProfile _profile = RoomProfile.Default();
        private Vector2 _scroll;

        // The label column has to fit the longest label, or Unity clips it under the
        // control - the default width is derived from the window size and knows nothing
        // about our text, and a label once lost its final character to it.
        //
        // Measured rather than hardcoded so it cannot silently re-break: add a longer
        // label and this widens to suit. The measurement is cached because CalcSize is
        // not free and OnGUI runs on every repaint.
        //
        // Keep this list to labels that EXIST. "Use High Rank Room Pools?" was the longest
        // and was removed with the control; leaving it here would pad the column for text
        // nothing draws.
        private static readonly string[] LongestLabels =
        {
            "Middle of the House",
            "Front and Back Rows",
        };
        private static float _labelWidth;

        private static float LabelColumnWidth()
        {
            if (_labelWidth > 0f) return _labelWidth;
            var widest = 0f;
            foreach (var s in LongestLabels)
            {
                var w = EditorStyles.label.CalcSize(new GUIContent(s)).x;
                if (w > widest) widest = w;
            }
            _labelWidth = widest + 12f;      // breathing room before the control
            return _labelWidth;
        }

        // Section state outlives a domain reload but not an editor restart, which is the
        // right lifetime for "I collapsed this while working".
        private static bool Section(string key, string label)
        {
            var id = "BpRoomTools.CreateRoom." + key;
            var open = SessionState.GetBool(id, true);
            var now = EditorGUILayout.Foldout(open, label, true, EditorStyles.foldoutHeader);
            if (now != open) SessionState.SetBool(id, now);
            return now;
        }

        [MenuItem("Blue Prince/Create Room", false, 10)]
        public static void Open()
        {
            var w = GetWindow<CreateRoomWindow>(true, "Create Room", true);
            w.minSize = new Vector2(460f, 520f);
            w.ShowUtility();
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            // labelWidth is global editor state, so it is restored before returning -
            // leaving it set would widen the label column of every other inspector drawn
            // afterwards in the same pass.
            var priorLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = LabelColumnWidth();

            EditorGUILayout.Space();
            if (Section("shape", "Room Shape"))
            {
                _shape = (RoomShape)EditorGUILayout.EnumPopup(
                    new GUIContent("Shape",
                        "How many doors the room has and where they sit. This decides where " +
                        "the room can be placed, so it is the most important choice here."),
                    _shape);

                EditorGUILayout.HelpBox(RoomShapes.Describe(_shape), MessageType.None);

                using (new EditorGUI.DisabledScope(RoomShapes.DoorsFor(_shape).Length == 0))
                {
                    _inset = EditorGUILayout.FloatField(
                        new GUIContent("Door distance",
                            "How far each door sits from the middle of the room. 4.326 is the " +
                            "usual value; rooms in the game range from 2.272 to 4.935. You can " +
                            "also just drag the doors afterwards."),
                        _inset);
                }
            }

            // A 4-way has exactly one positional home: every family but CENTER carries
            // zero 4-ways in the baseline. Forced outside the foldout - it is state
            // normalisation, and must hold whether or not the section is on screen.
            var fourWay = _shape == RoomShape.FourWay;
            if (fourWay)
            {
                _profile.AllowCentre = true;
                _profile.AllowNorthSouth = _profile.AllowEast = _profile.AllowWest = false;
            }
            var outerOk = RoomPools.CanBeOuter(_shape, _profile.GemCost);
            if (!outerOk) _profile.OuterRoom = false;

            // ---- where it can be drafted -----------------------------------------
            EditorGUILayout.Space();
            if (Section("position", "Where It Can Appear"))
            {
                EditorGUILayout.HelpBox(
                    "Which parts of the house this room can be drafted into. Leave them all " +
                    "on unless you want the room confined to one area.",
                    MessageType.None);

                using (new EditorGUI.DisabledScope(fourWay))
                {
                    // ONE CONTROL, and the tooltip no longer claims the game cannot
                    // separate the rows - it can. What it cannot separate is the PIERCE
                    // that rides along with them: `SOUTH PIERCE` serves both boundaries
                    // and sits at rank 2 and rank 8, so ticking only one row here would
                    // still offer the room at the other end. See RoomPools.For.
                    _profile.AllowNorthSouth = EditorGUILayout.Toggle(
                        new GUIContent("Front and Back Rows",
                            "This room can appear in the front row, the back row, and " +
                            "piercing out through the north or south wall.\n\n" +
                            "The two rows can be separated afterwards on the room's Room " +
                            "Pools list. The piercing cannot - the game offers it in both " +
                            "directions from a single list."),
                        _profile.AllowNorthSouth);
                    _profile.AllowEast = EditorGUILayout.Toggle(
                        new GUIContent("East Wing",
                            "This room can appear in the East Wing."),
                        _profile.AllowEast);
                    _profile.AllowWest = EditorGUILayout.Toggle(
                        new GUIContent("West Wing",
                            "This room can appear in the West Wing."),
                        _profile.AllowWest);
                }
                _profile.AllowCentre = EditorGUILayout.Toggle(
                    new GUIContent("Middle of the House",
                        "This room can appear in tiles not on the map edge."),
                    _profile.AllowCentre);

                if (fourWay)
                {
                    EditorGUILayout.HelpBox(
                        "A room with four doors can only be placed in the middle of the " +
                        "house. The game never puts one along an edge or in a corner, so the " +
                        "other choices are switched off.",
                        MessageType.Info);
                }
            }

            // ---- cost and rarity --------------------------------------------------
            EditorGUILayout.Space();
            if (Section("cost", "Cost and Rarity"))
            {
                _profile.GemCost = Mathf.Max(0, EditorGUILayout.IntField(
                    new GUIContent("Gem Cost",
                        "How many gems the room costs to draft."),
                    _profile.GemCost));

                _profile.Rarity = (RoomRarity)EditorGUILayout.EnumPopup(
                    new GUIContent("Rarity",
                        "Room default rarity setting. This controls the weight of that room " +
                        "getting drafted from a given pool, and is adjusted by the current " +
                        "day; later on, it matters less."),
                    _profile.Rarity);

                // A "Use High Rank Room Pools?" toggle sat here, with a warning when it
                // disagreed with Rarity. Both are gone. It claimed to put the room in
                // pools that show up less at low ranks, and that is not a thing the pools
                // do - the assembler hands C# all four of its lists at once and the band
                // is read off the room. Rarity below is now the only rarity control, and
                // it is sufficient: it is what the draw is actually weighted by.

                using (new EditorGUI.DisabledScope(!outerOk))
                {
                    _profile.OuterRoom = EditorGUILayout.Toggle(
                        new GUIContent("Outer Room",
                            "This is an outer room, drafted through the door outside the " +
                            "house rather than from the grid. Outer rooms are always dead " +
                            "ends and cannot cost gems.\n\nThe cost itself works - it is " +
                            "charged correctly in the second and third draft slots - but " +
                            "the first slot has no way to take payment and the game " +
                            "crashes when a priced room is offered there. Nothing can keep " +
                            "a room out of that slot."),
                        _profile.OuterRoom);
                }
                if (!outerOk)
                {
                    EditorGUILayout.HelpBox(
                        RoomPools.OuterBlockedReason(_shape, _profile.GemCost), MessageType.Info);
                }
            }

            // ---- type line --------------------------------------------------------
            var deadEnd = RoomTypeLine.DeadEndDefault(_shape);
            EditorGUILayout.Space();
            if (Section("type", "Room Type"))
            {
                DrawCategories();
                DrawBehaviours();

                using (new EditorGUI.DisabledScope(_profile.OuterRoom))
                {
                    _profile.Addition = EditorGUILayout.Toggle("Addition", _profile.Addition);
                }

                var typeLine = RoomTypeLine.Build(_profile, deadEnd);
                EditorGUILayout.LabelField(
                    new GUIContent("Keywords in the Room Directory",
                        "You can edit these on the room afterwards by typing words - the " +
                        "colours are added for you when the room is exported."),
                    EditorStyles.miniBoldLabel);
                EditorGUILayout.SelectableLabel(
                    string.IsNullOrEmpty(typeLine) ? "(empty)" : typeLine,
                    EditorStyles.textArea, GUILayout.Height(20f));

                // Warned HERE as well as on the component, because this is where the
                // tokens are chosen - the component is where an over-long line has to be
                // shortened, but this is where it stops being created.
                var tooLong = RoomTypeLine.LengthWarning(typeLine);
                if (tooLong != null) EditorGUILayout.HelpBox(tooLong, MessageType.Warning);

                if (deadEnd)
                {
                    EditorGUILayout.HelpBox(
                        "'Dead End' was added because the room has one door. Nearly every " +
                        "one-door room in the game says this, but a few do not - remove it " +
                        "from the room's keywords afterwards if you would rather it did not.",
                        MessageType.None);
                }
            }

            // ---- what this will produce -------------------------------------------
            var pools = RoomPools.For(_shape, _profile);

            // AUTHOR-FACING NAMES, matching the room component's Room Pools checklist
            // exactly - same `Describe` for the row, same `Explain` plus the real pool
            // name in the tooltip. Two spellings of the same list, one at creation and one
            // on the component, was a needless thing to have to translate between.
            //
            // This block used to print the RAW strings, justified as "the preview shows
            // exactly what will be stored". That reasoning does not survive the rename:
            // what is stored is a set of PLACES, and the strings are the game's internal
            // handle for them. They are still one hover away, and still shown in full on
            // the component and in the exported manifest.
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(
                pools.Length == 1 ? "This room can turn up in 1 place"
                                  : "This room can turn up in " + pools.Length + " places",
                EditorStyles.boldLabel);

            if (pools.Length == 0)
            {
                // The only way to reach this now is unticking every area and not marking
                // the room outer. Gem cost and rarity cannot empty the list - neither is
                // read when choosing pools - so the advice is simply to tick something.
                EditorGUILayout.HelpBox(
                    "Nothing is ticked above, so the room would never be offered to the " +
                    "player. Tick at least one area for it to appear in.",
                    MessageType.Warning);
            }
            else
            {
                // One row per pool rather than one text block, so each carries its own
                // tooltip - the description, then the real pool name.
                EditorGUI.indentLevel++;
                for (var i = 0; i < pools.Length; i++)
                {
                    EditorGUILayout.LabelField(
                        new GUIContent(
                            RoomPools.Describe(pools[i]),
                            RoomPools.Explain(pools[i]) + "\n\nPool name: " + pools[i]),
                        EditorStyles.label);
                }
                EditorGUI.indentLevel--;
                EditorGUILayout.HelpBox(
                    "This is a generous starting list - it covers everywhere the room could " +
                    "reasonably appear, and may include a spot or two you would rather it " +
                    "did not. Trim it on the room afterwards if you like.",
                    MessageType.None);
            }

            if (RoomShapes.DoorsFor(_shape).Length > 0 && _inset > 5f)
            {
                EditorGUILayout.HelpBox(
                    "A door distance above 5 puts the doors outside the room itself, sitting " +
                    "in whatever room is next door. You can still export it, but it will " +
                    "almost certainly look wrong in game.",
                    MessageType.Warning);
            }

            EditorGUILayout.Space();
            if (GUILayout.Button("Create Room", GUILayout.Height(30f)))
            {
                Create(_shape, _inset, _profile, deadEnd);
                Close();
            }
            EditorGUILayout.Space();

            EditorGUIUtility.labelWidth = priorLabelWidth;
            EditorGUILayout.EndScrollView();
        }

        private void DrawCategories()
        {
            // Multi-select, because three stock engines carry two categories and AQUARIUM
            // carries all seven. Order is preserved - it is the order they appear in the
            // line - and repeats are allowed elsewhere but not offered here.
            if (_profile.Categories == null) _profile.Categories = new List<RoomCategory>();

            EditorGUILayout.LabelField(
                new GUIContent("Room Type",
                    "What type(s) of room is this?"),
                EditorStyles.miniBoldLabel);
            EditorGUI.indentLevel++;
            foreach (RoomCategory c in System.Enum.GetValues(typeof(RoomCategory)))
            {
                var on = _profile.Categories.Contains(c);
                var now = EditorGUILayout.ToggleLeft(RoomTypeLine.TokenOf(c), on);
                if (now == on) continue;
                if (now) _profile.Categories.Add(c);
                else _profile.Categories.Remove(c);
            }
            EditorGUI.indentLevel--;

            if (_profile.Categories.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "You have no selected room type. It is recommended to select a room type " +
                    "unless you have an explicit reason not to.",
                    MessageType.Info);
            }
        }

        // "None" plus the seven, built once. A dropdown needs an explicit no-choice entry
        // because RoomBehaviour has no zero member - and it should not gain one, or
        // `b.ToString()` would emit "None" as a type-line token.
        private static string[] _behaviourOptions;

        private static string[] BehaviourOptions()
        {
            if (_behaviourOptions != null) return _behaviourOptions;
            var vals = System.Enum.GetValues(typeof(RoomBehaviour));
            _behaviourOptions = new string[vals.Length + 1];
            _behaviourOptions[0] = "None";
            for (var i = 0; i < vals.Length; i++)
                _behaviourOptions[i + 1] = ((RoomBehaviour)vals.GetValue(i)).ToString();
            return _behaviourOptions;
        }

        /// <summary>
        /// ONE behaviour, chosen from a dropdown. This was seven checkboxes until a room
        /// carrying two was tested in game 2026-08-12: only the first drew an icon, so the
        /// second keyword was silently decorative. A control that lets an author pick a
        /// combination the card cannot render is a control that lies.
        /// </summary>
        private void DrawBehaviours()
        {
            EditorGUILayout.Space();
            var options = BehaviourOptions();
            var current = _profile.Behaviour.HasValue
                ? System.Array.IndexOf(options, _profile.Behaviour.Value.ToString())
                : 0;
            if (current < 0) current = 0;

            var picked = EditorGUILayout.Popup(
                new GUIContent("Behavior Keyword",
                    "Additional room keyword, based on what the function of the room is. " +
                    "The game only supports one of these at a time."),
                current, options);

            if (picked <= 0) _profile.Behaviour = null;
            else _profile.Behaviour = (RoomBehaviour)System.Enum.Parse(
                     typeof(RoomBehaviour), options[picked]);
        }

        // Read off the documented stock layout, and only the parts this pipeline
        // actually uses. Coverage across 101 stock room templates: _GAMEPLAY 98%,
        // _COLLIDERS 95%, DeadEnds 91%, _DOORS 69%.
        //
        // `_Pickup Items` is NOT created here even though it is equally standard. It
        // is meaningless without the `Go Items Random` rig and the `Room Pickups`
        // proxy that must sit on the same object, and an empty one invites an author
        // to fill it by hand and get the silent failure that co-location causes. The
        // item tooling creates it complete, or not at all.
        private static readonly string[] Containers =
        {
            "_CULLABLE",            // renderers
            "_COLLIDERS",           // colliders
            "_GAMEPLAY",
            "_GAMEPLAY/_DOORS",
            "_GAMEPLAY/DeadEnds",
        };

        /// <summary>Shape only - the profile defaults to a free, common, centre Blueprint.</summary>
        public static GameObject Create(RoomShape shape, float inset)
        {
            var p = RoomProfile.Default();
            return Create(shape, inset, p, RoomTypeLine.DeadEndDefault(shape));
        }

        public static GameObject Create(RoomShape shape, float inset, RoomProfile profile,
                                        bool deadEndToken)
        {
            var root = new GameObject("My Room");
            Undo.RegisterCreatedObjectUndo(root, "Create Room");

            var room = root.AddComponent<BpRoom>();
            room.RotatorTarget = RoomShapes.RotatorFor(shape);

            // Derived, then editable. Pools in particular are a superset offered for
            // trimming, not a computed answer - see RoomPools.For.
            room.Pools    = RoomPools.For(shape, profile);
            room.GemCost  = profile.GemCost;
            room.IsDeadEnd = deadEndToken;
            room.TypeText = RoomTypeLine.Build(profile, deadEndToken);

            // The one rarity value there is. It weights how often the room surfaces once
            // a pool has been chosen, and has no bearing on Pools above - which is why
            // that line reads shape and direction only.
            room.BaseRarity = profile.Rarity;

            foreach (var path in Containers) MakePath(root.transform, path);

            // Floor collision, sized to the room's own footprint so it stays correct
            // if RoomSize is edited before anything else is built. Top surface at y=0:
            // authored content sits on the floor plane, not inside it.
            var floor = MakePath(root.transform, "_COLLIDERS/Floor Collider");
            var box   = floor.gameObject.AddComponent<BoxCollider>();
            var size  = room.RoomSize;
            box.size   = new Vector3(size, 0.1f, size);
            box.center = new Vector3(0f, -0.05f, 0f);

            // --- doors, and the FSM documents that make them doors ---------------
            var doorsRoot = root.transform.Find("_GAMEPLAY/_DOORS");
            var sides = RoomShapes.DoorsFor(shape);
            var fsms = new List<BpRoom.FsmEntry>();

            var codeDoc    = DoorTemplates.Load("door_code_fsm");
            var panelDoc   = DoorTemplates.Load("door_panel_fsm");
            var deadEndDoc = DoorTemplates.Load("door_deadend_fsm");

            foreach (var side in sides)
            {
                Transform code, quads, finder;
                RoomShapes.Build(doorsRoot, side, inset, out code, out quads, out finder);

                // Order matters when two FSMs share a target - a PlayMaker reference
                // encodes a name AND an ordinal, and the ordinal is attach order. These
                // three have distinct targets, so the order here is only readability.
                if (codeDoc    != null) fsms.Add(new BpRoom.FsmEntry { Document = codeDoc,    Target = code });
                if (panelDoc   != null) fsms.Add(new BpRoom.FsmEntry { Document = panelDoc,   Target = quads });
                if (deadEndDoc != null) fsms.Add(new BpRoom.FsmEntry { Document = deadEndDoc, Target = finder });
            }
            room.Fsms = fsms.ToArray();

            Selection.activeGameObject = root;
            EditorGUIUtility.PingObject(root);

            if (sides.Length == 0)
            {
                Debug.Log(
                    "[RoomTools] created an empty DEAD END. Next: rename it, set Id and Name " +
                    "on BpRoom, build your geometry under _CULLABLE with collision under " +
                    "_COLLIDERS, then 'Blue Prince > Export Selected Room'.\n" +
                    "   No door objects, deliberately - 30 of 34 stock dead ends have none. " +
                    "The single opening is served by the door of the room you draft FROM, and " +
                    "the exporter still emits wallSouth = Door for it.");
            }
            else
            {
                Debug.Log(
                    "[RoomTools] created a " + shape + " room: " + RoomShapes.Describe(shape) +
                    ", rotator '" + RoomRotators.NameOf(RoomShapes.RotatorFor(shape)) + "', " + fsms.Count +
                    " FSM document(s) wired.\n" +
                    "   The doors are STRUCTURE ONLY - Door Code, Door Quads and DeadEndFinder, " +
                    "with the trigger volume. Add your own art under each door; the stock rooms " +
                    "put 'Door Frame Industrial' beside 'Door Code', and 'Panel Visual' plus " +
                    "'Handle' under 'Door Quads'.\n" +
                    "   Walls are DERIVED from these doors at export, so moving or deleting one " +
                    "changes the manifest with it. Keep RotatorTarget in step - the validator " +
                    "checks that they agree.");
            }
            return root;
        }

        /// <summary>Create a nested path under <paramref name="root"/>, reusing whatever
        /// already exists so the command is safe to run twice.</summary>
        private static Transform MakePath(Transform root, string path)
        {
            var current = root;
            foreach (var part in path.Split('/'))
            {
                var next = current.Find(part);
                if (next == null)
                {
                    var go = new GameObject(part);
                    Undo.RegisterCreatedObjectUndo(go, "Create Room");
                    go.transform.SetParent(current, false);
                    next = go.transform;
                }
                current = next;
            }
            return current;
        }
    }

    /// <summary>
    /// The three door FSM stubs: shipped in this package, COPIED into the project.
    ///
    /// The package carries the masters because a door is not a door without them - a
    /// `Create Room` that produced doors and left the author to find documents for them
    /// would be handing over a broken room. But the copy is not tidiness, it is required:
    /// `RoomExporter.CollectAsset` drops every asset outside `Assets/` before the build
    /// list is assembled, so a room referencing them in `Packages/` exports "successfully"
    /// with a manifest naming three documents the bundle does not contain. Measured, not
    /// assumed - the first build did exactly that, and only reading the bundle manifest
    /// showed it.
    ///
    /// Copying also gives the author something they can edit. A door that should behave
    /// differently needs an UNTEMPLATED document, and that starts by editing this one.
    ///
    /// Each stub is ~220 bytes and carries no graph: it names a stock template
    /// (`doorfsm-new`, `Basic Door B`, `deadendfinder`) and lets the game supply the
    /// states. That is the intended way to ship a templated FSM - a templated component
    /// rebuilds from its template on the next Init anyway, so carrying a copy of the graph
    /// would be ~247 KB that gets discarded.
    /// </summary>
    internal static class DoorTemplates
    {
        private const string PackageDir =
            "Packages/com.cecilarmitais.blueprince-roomtools/DoorTemplates/";

        /// <summary>Where the project's own copies live. Not configurable: the exporter
        /// finds them through the BpRoom reference, so the path only has to be stable.</summary>
        public const string ProjectDir = "Assets/RoomTools/DoorTemplates/";

        public static TextAsset Load(string stem)
        {
            var projectPath = ProjectDir + stem + ".json";

            var existing = AssetDatabase.LoadAssetAtPath<TextAsset>(projectPath);
            if (existing != null) return existing;   // never overwrite an edited copy

            var source = PackageDir + stem + ".json";
            if (AssetDatabase.LoadAssetAtPath<TextAsset>(source) == null)
            {
                Debug.LogError(
                    "[RoomTools] door FSM template '" + stem + "' is missing from the package " +
                    "(expected " + source + "). The doors will be built but will carry NO FSM, " +
                    "which makes them inert scenery: they will not open, and the export will " +
                    "not object because a door with no document is structurally fine.");
                return null;
            }

            EnsureFolder(ProjectDir);
            if (!AssetDatabase.CopyAsset(source, projectPath))
            {
                Debug.LogError("[RoomTools] could not copy " + source + " to " + projectPath +
                               ". The doors will be built without FSM documents.");
                return null;
            }
            AssetDatabase.ImportAsset(projectPath);
            Debug.Log("[RoomTools] copied door FSM template to " + projectPath +
                      " - it must live under Assets/ to reach the bundle, and it is yours to edit.");
            return AssetDatabase.LoadAssetAtPath<TextAsset>(projectPath);
        }

        private static void EnsureFolder(string dir)
        {
            var parts = dir.TrimEnd('/').Split('/');
            var built = parts[0];                      // "Assets"
            for (var i = 1; i < parts.Length; i++)
            {
                var next = built + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(built, parts[i]);
                built = next;
            }
        }
    }
}
