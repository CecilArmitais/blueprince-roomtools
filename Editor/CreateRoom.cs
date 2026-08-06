using UnityEditor;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// A new, empty room: the root, the container skeleton, and nothing else.
    ///
    /// Deliberately bare. This is not a worked example and not a demo - it is the
    /// starting point a real author begins from, so it ships no meshes, no doors and
    /// no art. Everything it creates is either structure the conventions expect or the
    /// one thing without which a room cannot export at all.
    ///
    /// (The room that DOES carry a worked example is a test fixture and lives with the
    /// dev tools, not in this package. Shipping a fixture as onboarding meant every
    /// change to our test room was a change to what users were handed.)
    ///
    /// WHY THERE IS A FLOOR COLLIDER. The exporter measures walkability rather than
    /// synthesising a floor - 49 downward rays against the room's own colliders - and
    /// REFUSES an export with no collision at all. A room you fall through drops the
    /// player into the next day, silently, so that refusal is right. "Minimum needed to
    /// export" therefore includes collision. It is a bare BoxCollider: no mesh, no
    /// renderer, no art decision made on the author's behalf.
    ///
    /// WHY IT IS A DEAD END. With no door objects the exporter derives
    /// Closed/Door/Closed/Closed - a single south doorway - which is exactly what
    /// BpRoom's default `Dead End Rotator` expects. So the room is internally
    /// consistent the moment it is created. Adding doors changes both together; the
    /// validator checks the correspondence and says so if they disagree.
    /// </summary>
    public static class CreateRoom
    {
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

        [MenuItem("Blue Prince/Create Room", false, 10)]
        public static void Create()
        {
            var root = new GameObject("My Room");
            Undo.RegisterCreatedObjectUndo(root, "Create Room");

            var room = root.AddComponent<BpRoom>();

            foreach (var path in Containers) MakePath(root.transform, path);

            // Floor collision, sized to the room's own footprint so it stays correct
            // if RoomSize is edited before anything else is built. Top surface at y=0:
            // authored content sits on the floor plane, not inside it.
            var floor = MakePath(root.transform, "_COLLIDERS/Floor Collider");
            var box   = floor.gameObject.AddComponent<BoxCollider>();
            var size  = room.RoomSize;
            box.size   = new Vector3(size, 0.1f, size);
            box.center = new Vector3(0f, -0.05f, 0f);

            Selection.activeGameObject = root;
            EditorGUIUtility.PingObject(root);

            Debug.Log(
                "[RoomTools] created an empty room. Next: rename it, set Id and Name on " +
                "BpRoom, build your geometry under _CULLABLE with collision under " +
                "_COLLIDERS, then 'Blue Prince > Export Selected Room'.\n" +
                "   It exports as-is: a dead end with a south doorway. Add door objects " +
                "under _GAMEPLAY/_DOORS and set RotatorTarget to match - the validator " +
                "checks that they agree.");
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
}
