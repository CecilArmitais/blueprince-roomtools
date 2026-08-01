using UnityEditor;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// Builds a working authored room in the open scene, ready to export.
    ///
    /// This is the onboarding path: a new author gets something that already
    /// obeys the conventions - correct rotator for its door count, doors at the
    /// stock inset, a 10x10 footprint - and edits from there, rather than
    /// assembling one from documentation and getting a silent failure.
    ///
    /// A T-shape deliberately: it exercises E and W placement, which are the
    /// directions a straight room never tests.
    /// </summary>
    public static class ExampleRoom
    {
        private const float StockInset = 4.326f;

        [MenuItem("Blue Prince/Create Example Room in Scene")]
        public static void Create()
        {
            var root = new GameObject("ExampleRoom");
            var room = root.AddComponent<BpRoom>();

            // Two names, and that is the whole set. The engine object's name,
            // ROOM NAME and the prefab all come from these.
            room.Id            = "example_room";
            room.Name          = "Example Room";
            room.BaseRarity    = 1;
            room.RoomCount     = 1;
            room.Headline      = "<color=#E78F52>Example Room</color>";
            room.Description   = "A room authored in Unity and exported as one bundle.";
            room.TypeText      = "<color=#E78F52>Hallway</color>";

            // T-shape: three doors, so T Rotator, walls Closed/Door/Door/Door.
            // Rotator, walls and doors are one decision - copying only part of a
            // row offers the room in positions it cannot occupy.
            room.RotatorTarget = "T Rotator";
            room.Pools         = new[] { "CENTER - Tier 1", "FRONT - Tier 1", "HALLWAYS LIST" };

            // A FLOOR, because nothing generates one any more. The API stopped
            // synthesising floors, so the room must bring its own - and the
            // export refuses a room with no collision over its footprint, which
            // is the check that replaced the generated slab.
            AddBlock(root.transform, "Floor", new Vector3(0f, -0.25f, 0f), new Vector3(10f, 0.5f, 10f));

            // Contents, so the room is not an empty box. Ordinary child objects:
            // whatever is under the root ships as geometry.
            AddBlock(root.transform, "PillarNE",   new Vector3( 3.5f, 1f,  3.5f), new Vector3(0.5f, 2f, 0.5f));
            AddBlock(root.transform, "PillarNW",   new Vector3(-3.5f, 1f,  3.5f), new Vector3(0.5f, 2f, 0.5f));
            AddBlock(root.transform, "BenchSouth", new Vector3( 0f, 0.3f, -3.0f), new Vector3(3f, 0.6f, 0.8f));

            // Doors, placed where they actually go. The exporter reads inset and
            // offset off these transforms - they are never typed.
            //
            // NO ROTATION on the markers. They used to be turned to face their
            // walls, which read as meaningful and was not: the exporter takes
            // only position, and the runtime faces the door from the declared
            // Wall. The gizmo now draws each door at the orientation it will
            // actually ship with, so an unrotated marker still looks right.
            AddDoor(root.transform, "Door S", BpDoor.Side.South, new Vector3(0f, 0f, -StockInset));
            AddDoor(root.transform, "Door E", BpDoor.Side.East,  new Vector3(StockInset, 0f, 0f));
            AddDoor(root.transform, "Door W", BpDoor.Side.West,  new Vector3(-StockInset, 0f, 0f));

            Selection.activeGameObject = root;
            SceneView.FrameLastActiveSceneView();

            Debug.Log("[RoomTools] example room created and selected. " +
                      "Blue Prince > Export Selected Room to build it.\n" +
                      "   Move a door along its wall and re-export - the manifest follows the " +
                      "transform, which is the point.\n" +
                      "   The doors have no art yet, so they ship as placeholder slabs. Add " +
                      "children named Panel / Frame / Handle under a door marker to give it " +
                      "your own meshes.");
        }

        /// <summary>
        /// A door marker with no art children.
        ///
        /// Deliberately bare: the API ships a correctly-hinged placeholder slab
        /// when no panel mesh resolves, and blocking a room out before its art
        /// exists is a real stage of the work. The export warns and proceeds.
        ///
        /// To give it art, add children named `Panel`, `Frame` and `Handle` under
        /// the marker and put your meshes on them - the exporter reads mesh and
        /// material off those objects, so what you see in the scene is what
        /// ships. Primitives are no use here: their built-in meshes live outside
        /// Assets/ and cannot go into a bundle, which the export will say.
        /// </summary>
        private static void AddDoor(Transform parent, string name, BpDoor.Side side, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.AddComponent<BpDoor>().Wall = side;
        }

        private static void AddBlock(Transform parent, string name, Vector3 pos, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale    = scale;

            // Bare, so the room's FallbackMaterial applies at runtime. A default
            // material here would drag its shader in as a bundle dependency.
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterials = new Material[0];
        }
    }
}
