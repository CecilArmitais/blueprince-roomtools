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

        [MenuItem("Blue Prince/Create Room", false, 10)]
        public static void Open()
        {
            var w = GetWindow<CreateRoomWindow>(true, "Create Room", true);
            w.minSize = new Vector2(420f, 280f);
            w.ShowUtility();
        }

        private void OnGUI()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Room Shape", EditorStyles.boldLabel);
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

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Room Type", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Not built yet. Type will drive automatic pool selection together with " +
                "shape; until then, set Pools by hand on the BpRoom component.",
                MessageType.Info);

            GUILayout.FlexibleSpace();

            if (RoomShapes.DoorsFor(_shape).Length > 0 && _inset > 5f)
            {
                EditorGUILayout.HelpBox(
                    "An inset past 5 puts the doors outside the 10x10 footprint, in the " +
                    "neighbouring room. The export warns and proceeds.",
                    MessageType.Warning);
            }

            if (GUILayout.Button("Create Room", GUILayout.Height(30f)))
            {
                Create(_shape, _inset);
                Close();
            }
            EditorGUILayout.Space();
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

        public static GameObject Create(RoomShape shape, float inset)
        {
            var root = new GameObject("My Room");
            Undo.RegisterCreatedObjectUndo(root, "Create Room");

            var room = root.AddComponent<BpRoom>();
            room.RotatorTarget = RoomShapes.RotatorFor(shape);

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
