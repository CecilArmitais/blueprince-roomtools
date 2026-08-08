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

            EditorGUILayout.Space();
            if (Section("shape", "Room Shape"))
            {
                _shape = (RoomShape)EditorGUILayout.EnumPopup("Shape", _shape);

                EditorGUILayout.HelpBox(
                    RoomShapes.RotatorFor(_shape) + "\n" + RoomShapes.Describe(_shape),
                    MessageType.None);

                using (new EditorGUI.DisabledScope(RoomShapes.DoorsFor(_shape).Length == 0))
                {
                    _inset = EditorGUILayout.FloatField(
                        new GUIContent("Door inset",
                            "Distance from room centre to each door. 4.326 is the stock mode, " +
                            "but stock rooms range 2.272 to 4.935 - move the doors afterwards " +
                            "if you like, the exporter reads their transforms."),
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
            if (Section("position", "Draft Position"))
            {
                using (new EditorGUI.DisabledScope(fourWay))
                {
                    _profile.AllowNorthSouth = EditorGUILayout.Toggle(
                        new GUIContent("North / South",
                            "One control, not two. NORTH PIERCE and SOUTH PIERCE are not two " +
                            "directional families - each names the other as its opposite deck, " +
                            "so they are the rare and common halves of one family. Also covers " +
                            "the FRONT and FRONTBACK rows."),
                        _profile.AllowNorthSouth);
                    _profile.AllowEast = EditorGUILayout.Toggle("East", _profile.AllowEast);
                    _profile.AllowWest = EditorGUILayout.Toggle("West", _profile.AllowWest);
                }
                _profile.AllowCentre = EditorGUILayout.Toggle("Centre", _profile.AllowCentre);

                if (fourWay)
                {
                    EditorGUILayout.HelpBox(
                        "A 4-way can only be drafted into CENTER. Every other family - CORNER, " +
                        "both PIERCE families, FRONT, FRONTBACK, EDGECREEP and EDGE ADVANCE/" +
                        "RETREAT - holds zero 4-ways.",
                        MessageType.Info);
                }
            }

            // ---- cost and rarity --------------------------------------------------
            EditorGUILayout.Space();
            if (Section("cost", "Cost and Rarity"))
            {
                _profile.GemCost = Mathf.Max(0, EditorGUILayout.IntField(
                    new GUIContent("Gem cost",
                        "0 draws from the plain pools; any higher value draws from the " +
                        "parallel 'G' set at that price. One field, because G membership and " +
                        "the price are the same decision - there is no G-pool-but-free."),
                    _profile.GemCost));

                _profile.Rare = EditorGUILayout.Toggle(
                    new GUIContent("Rare",
                        "Draws from the '- RARE' deck instead of the common one. Replaces a " +
                        "tier control: Tier 1 versus Tier 2/3 matches this flag on every stock " +
                        "room but BOUDOIR."),
                    _profile.Rare);

                using (new EditorGUI.DisabledScope(!outerOk))
                {
                    _profile.OuterRoom = EditorGUILayout.Toggle("Outer room", _profile.OuterRoom);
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
                EditorGUILayout.LabelField("Type line", EditorStyles.miniBoldLabel);
                EditorGUILayout.SelectableLabel(
                    string.IsNullOrEmpty(typeLine) ? "(empty)" : typeLine,
                    EditorStyles.textArea, GUILayout.Height(34f));

                if (deadEnd)
                {
                    EditorGUILayout.HelpBox(
                        "'Dead End' is added because the rotator is a dead end. It follows " +
                        "the rotator on 37 of 43 stock rooms and is not a rule - delete it " +
                        "from TypeText on BpRoom if this room is one of the exceptions.",
                        MessageType.None);
                }
            }

            // ---- what this will produce -------------------------------------------
            var pools = RoomPools.For(_shape, _profile);
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(
                "Pools (" + pools.Length + ")", EditorStyles.boldLabel);

            if (pools.Length == 0)
            {
                EditorGUILayout.HelpBox(
                    "No pool matches this combination, so the room would never be drafted. " +
                    "Some families have only one deck - FRONT has no rare list, FRONTBACK " +
                    "no common one, and EDGECREEP's common decks are free-only.",
                    MessageType.Warning);
            }
            else
            {
                EditorGUILayout.SelectableLabel(
                    string.Join("\n", pools),
                    EditorStyles.textArea,
                    GUILayout.Height(14f * pools.Length + 8f));
                EditorGUILayout.HelpBox(
                    "A deliberate superset - it rarely misses a pool the room belongs in, " +
                    "and offers about one extra per five correct. Edit Pools on BpRoom " +
                    "afterwards; membership within eligibility is authored, not computed.",
                    MessageType.None);
            }

            if (RoomShapes.DoorsFor(_shape).Length > 0 && _inset > 5f)
            {
                EditorGUILayout.HelpBox(
                    "An inset past 5 puts the doors outside the 10x10 footprint, in the " +
                    "neighbouring room. The export warns and proceeds.",
                    MessageType.Warning);
            }

            EditorGUILayout.Space();
            if (GUILayout.Button("Create Room", GUILayout.Height(30f)))
            {
                Create(_shape, _inset, _profile, deadEnd);
                Close();
            }
            EditorGUILayout.Space();
            EditorGUILayout.EndScrollView();
        }

        private void DrawCategories()
        {
            // Multi-select, because three stock engines carry two categories and AQUARIUM
            // carries all seven. Order is preserved - it is the order they appear in the
            // line - and repeats are allowed elsewhere but not offered here.
            if (_profile.Categories == null) _profile.Categories = new List<RoomCategory>();

            EditorGUILayout.LabelField("Categories", EditorStyles.miniBoldLabel);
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
                    "No category means the curse counters and the category lists will not " +
                    "see this room. Legal, but only two stock engines do it.",
                    MessageType.Info);
            }
        }

        private void DrawBehaviours()
        {
            if (_profile.Behaviours == null) _profile.Behaviours = new List<RoomBehaviour>();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Behaviour", EditorStyles.miniBoldLabel);
            EditorGUI.indentLevel++;
            foreach (RoomBehaviour b in System.Enum.GetValues(typeof(RoomBehaviour)))
            {
                var on = _profile.Behaviours.Contains(b);
                var now = EditorGUILayout.ToggleLeft(b.ToString(), on);
                if (now == on) continue;
                if (now) _profile.Behaviours.Add(b);
                else _profile.Behaviours.Remove(b);
            }
            EditorGUI.indentLevel--;

            if (_profile.Behaviours.Count > 1)
            {
                EditorGUILayout.HelpBox(
                    "No stock engine carries two behaviour tokens - all 112 have one or " +
                    "none. Each is read independently by StringContains, so a combination " +
                    "does behave as the union; it is simply untested territory.",
                    MessageType.Info);
            }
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

            // BaseRarity is deliberately NOT derived from the RARE flag. They are separate
            // mechanisms: RARE selects which DECK a pool draws the room from, BaseRarity is
            // the room's own authored rarity band. The correlation between them is real but
            // it is a consequence of how the stock rooms were authored, not a rule - and
            // wiring one to the other would stop an author expressing a combination the
            // game supports.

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
                    ", rotator '" + RoomShapes.RotatorFor(shape) + "', " + fsms.Count +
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
