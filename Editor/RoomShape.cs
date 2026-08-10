using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>The five door topologies the game's rotators support.</summary>
    public enum RoomShape
    {
        DeadEnd,
        Straight,
        Corner,
        TShape,
        FourWay,
    }

    /// <summary>
    /// Which doors a shape gets, and how to build one.
    ///
    /// EVERY NUMBER HERE WAS MEASURED, none derived on paper. The shape table comes from
    /// 103 stock room prefabs reached engine -> `Room Prefab`, with door nodes identified
    /// STRUCTURALLY - a node carrying a `Door Code` child - rather than by name. Matching
    /// on the string "Door" instead sweeps in `Door SLide`, `Door Frame`, handles and
    /// doorway colliders, which is exactly how a corner room first appeared to have a
    /// single west door. See games/blue-prince/room-anatomy.md, "Shape -> which doors to
    /// build".
    ///
    /// THE CORNER CASE IS THE ONE PEOPLE GET WRONG. A corner room is S+W, never S+E:
    /// 24 of 26, and the two exceptions are not corner-shaped at all (`Rotunda` has four
    /// doors, `Boiler Room` three). No corner room anywhere carries an E door without
    /// also carrying N.
    /// </summary>
    public static class RoomShapes
    {
        /// <summary>Sides, in the order the game's own tables list them.</summary>
        public static string[] DoorsFor(RoomShape shape)
        {
            switch (shape)
            {
                // 30 of 34 stock dead ends carry NO door object at all. The single
                // opening is served by the door of the room you drafted FROM, which is
                // why `Room.WallSouth` still reads Door while nothing is built here.
                case RoomShape.DeadEnd:  return new string[0];
                case RoomShape.Straight: return new[] { "N", "S" };          // 12/15
                case RoomShape.Corner:   return new[] { "S", "W" };          // 24/26
                case RoomShape.TShape:   return new[] { "S", "E", "W" };     // 19/21
                case RoomShape.FourWay:  return new[] { "N", "S", "E", "W" };//  7/8
            }
            return new string[0];
        }

        public static RoomRotator RotatorFor(RoomShape shape)
        {
            switch (shape)
            {
                case RoomShape.DeadEnd:  return RoomRotator.DeadEnd;
                case RoomShape.Straight: return RoomRotator.Straight;
                case RoomShape.Corner:   return RoomRotator.Corner;
                case RoomShape.TShape:   return RoomRotator.T;
                case RoomShape.FourWay:  return RoomRotator.FourWay;
            }
            return RoomRotator.DeadEnd;
        }

        public static string Describe(RoomShape shape)
        {
            var doors = DoorsFor(shape);
            if (doors.Length == 0)
                return "no door objects - the entrance belongs to the room you draft from";
            return string.Join(" + ", doors) + " door" + (doors.Length == 1 ? "" : "s");
        }

        /// <summary>
        /// World Y yaw for a side. THE GAME READS DIRECTION FROM THIS AND NOTHING ELSE -
        /// `GetRotation space=World` into an FsmFloat, then four `FloatCompare`s at
        /// tolerance 30. Not the name, not the position.
        /// </summary>
        public static float YawFor(string side)
        {
            switch (side)
            {
                case "N": return 180f;
                case "E": return 270f;
                case "S": return 0f;
                case "W": return 90f;
            }
            return 0f;
        }

        /// <summary>
        /// Offset from room centre to the door, perpendicular to its wall.
        ///
        /// 4.326 is the mode at ~64% over 185 stock doors. The stock rooms do NOT agree
        /// on one value - 4.140, 4.523, 4.828 and 4.902 all recur - so this is a
        /// starting point an author may move, not a constant to be matched.
        /// </summary>
        public const float StockInset = 4.326f;

        public static Vector3 PositionFor(string side, float inset)
        {
            switch (side)
            {
                case "N": return new Vector3(0f, 0f,  inset);
                case "S": return new Vector3(0f, 0f, -inset);
                case "E": return new Vector3( inset, 0f, 0f);
                case "W": return new Vector3(-inset, 0f, 0f);
            }
            return Vector3.zero;
        }

        // --- the door skeleton ------------------------------------------------
        //
        // Measured off LIVE STOCK DOORS in the running game (six sampled, all identical,
        // and identical again to the doors on example_room which are known to work in
        // play). These are the game's convention, not one room's choice.
        //
        // Only the STRUCTURAL nodes are built. `Door Frame Industrial`, `Panel Visual`,
        // `Handle` and `DOOR COLLIDER` are ART and belong to the author - a generator
        // that invented them would be making a look-and-feel decision on their behalf,
        // and this tool does not do that anywhere else either.
        private static readonly Vector3 DoorCodePos      = new Vector3(-0.682f, 0.345f, -0.645f);
        private static readonly Vector3 DoorQuadsPos     = new Vector3( 0.088f, 0.874f,  0.485f);
        private static readonly Vector3 DeadEndFinderPos = new Vector3( 0.010f, 0.000f, -0.691f);

        // AND THE SCALES, which are not 1 and are not decoration.
        //
        // Missed on the first pass because the earlier probe read positions only. The
        // generated doors looked right in the scene and were wrong in two ways that do
        // not show there: `Door Code` scales its TRIGGER VOLUME, so interaction range
        // was off, and `Door Quads` scales the swinging panel and therefore the arc the
        // door sweeps. Measured identical across stock live doors in the running game.
        private static readonly Vector3 DoorCodeScale      = new Vector3(1.260f, 1.020f, 1.000f);
        private static readonly Vector3 DoorQuadsScale     = new Vector3(0.780f, 0.980f, 0.600f);
        private static readonly Vector3 DeadEndFinderScale = new Vector3(1.110f, 1.000f, 1.000f);

        // The Door Code trigger volume, measured the same way. It is a TRIGGER, and the
        // door FSM needs it: this is the interaction volume, not decoration.
        private static readonly Vector3 TriggerCentre = new Vector3(0.576f, 0.889f, 0.448f);
        private static readonly Vector3 TriggerSize   = new Vector3(1.223f, 2.470f, 0.187f);

        /// <summary>
        /// Build one door under <paramref name="doorsRoot"/> and return the three nodes
        /// that need FSM documents, in install order.
        /// </summary>
        public static Transform Build(Transform doorsRoot, string side, float inset,
                                      out Transform doorCode, out Transform doorQuads,
                                      out Transform deadEndFinder)
        {
            var door = NewChild(doorsRoot, side + " Door");
            door.localPosition    = PositionFor(side, inset);
            door.localEulerAngles = new Vector3(0f, YawFor(side), 0f);

            doorCode = NewChild(door, "Door Code");
            doorCode.localPosition = DoorCodePos;
            doorCode.localScale    = DoorCodeScale;
            var trigger = doorCode.gameObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center    = TriggerCentre;
            trigger.size      = TriggerSize;

            doorQuads = NewChild(doorCode, "Door Quads");
            doorQuads.localPosition = DoorQuadsPos;
            doorQuads.localScale    = DoorQuadsScale;

            deadEndFinder = NewChild(door, "DeadEndFinder");
            deadEndFinder.localPosition = DeadEndFinderPos;
            deadEndFinder.localScale    = DeadEndFinderScale;

            return door;
        }

        private static Transform NewChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create Room");
            go.transform.SetParent(parent, false);
            return go.transform;
        }
    }
}
