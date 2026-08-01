using UnityEngine;

namespace BluePrince.RoomTools
{
    /// <summary>
    /// Put this on YOUR door object. Name its children `Panel`, `Frame` and
    /// `Handle`, and the exporter reads the meshes and materials off them.
    ///
    /// THIS INVERTS THE OLD ARRANGEMENT, and the reason is worth stating. It used
    /// to be an empty marker with six asset fields - three Mesh, three Material -
    /// that you dragged your door's parts into. So a door existed twice: once as
    /// objects you could see and arrange in the scene, and once as a list of
    /// references. Nothing kept those two in step. You could point PanelMesh at
    /// one mesh while looking at another, and the export would faithfully ship
    /// the one you were not looking at.
    ///
    /// Now the objects ARE the door. There is one representation, you can see it,
    /// and what you see is what ships.
    ///
    /// WHAT THE GAME NEEDS, AND WHY THE NAMES ARE FIXED. The runtime rebuilds the
    /// stock door skeleton - the frame, `Door Code`, `Door Quads`, `Handle`,
    /// `DOOR COLLIDER` - because PlayMaker resolves its targets by name and by
    /// position within that structure. Your objects supply the ART for three of
    /// those nodes, not the structure itself. Hence three fixed names rather than
    /// "whatever you built".
    ///
    /// Only `Panel` is required. 33 stock doors have no frame mesh at all, only
    /// jamb colliders, and the handle is likewise optional - the node is still
    /// created and still tweened, it is simply invisible.
    ///
    /// THIS COMPONENT NEVER SHIPS, and neither do the objects under it: the
    /// exporter destroys the whole marker after reading it, and the meshes and
    /// materials it referenced are forced into the bundle separately. Verified
    /// that a stripped MonoBehaviour leaves no trace in the built bundle - no
    /// MonoScript class, no type name, not even its serialised field values.
    ///
    /// WHY PLACEMENT IS NOT A FIELD. The point of authoring visually is that the
    /// doorway lines up with the hole in your wall. If you positioned the door
    /// and then typed its coordinates into a field, the two could disagree, and
    /// the field would win silently. The SIDE is still declared below, because
    /// that is the one case where inferring is worse: two doors nudged toward the
    /// same wall would both silently become that wall.
    /// </summary>
    [AddComponentMenu("Blue Prince/Door")]
    [DisallowMultipleComponent]
    public sealed class BpDoor : MonoBehaviour
    {
        public enum Side { North, South, East, West }

        /// <summary>Child names the exporter looks for. Matched case-insensitively
        /// and by PREFIX, so `Panel Visual` and `Handle_Brass` both work.</summary>
        public const string PanelChild  = "Panel";
        public const string FrameChild  = "Frame";
        public const string HandleChild = "Handle";

        [Header("Which wall")]
        [Tooltip("The side this door is on. DECLARED, not inferred. " +
                 "Inferring it from position was tried and is worse: two doors " +
                 "nudged toward the same wall both silently become that side, and " +
                 "the manifest then describes one wall twice. Declaring it makes " +
                 "that case impossible rather than merely detectable. " +
                 "Distance along and across the wall is STILL read from this " +
                 "object's position, so dragging it still does what you expect.")]
        public Side Wall = Side.South;

        [Header("Door behaviour")]
        [Tooltip("Degrees the handle turns when the door opens. Stock is 36 on " +
                 "every hinged door in the game.\n\n" +
                 "You are not picking a door TYPE any more. All eight stock door " +
                 "models were surveyed and six of the seven hinged ones are " +
                 "mechanically and audibly identical - same swing, same clips, " +
                 "same handle turn - so the names promised a choice they did not " +
                 "deliver. These four values are what actually varied.")]
        public float HandleRotation = 36f;

        [Tooltip("Degrees the handle returns to after opening. Stock is 0 - it " +
                 "springs back. Set it EQUAL to Handle Rotation for a handle " +
                 "that stays turned, which is what the Pump Room valve does.")]
        public float HandleReturnRotation = 0f;

        [Tooltip("Volume of the opening sound. Stock is 0.015, and that is not a " +
                 "typo: the clips are loud and the game scales them down hard. " +
                 "Copy a stock value rather than reasoning from the number.")]
        [Range(0f, 1f)] public float OpenVolume = 0.015f;

        [Tooltip("Volume of the rattle when the door is locked. Stock runs " +
                 "0.411 to 1.0 across door models, with 0.5 the most common.")]
        [Range(0f, 1f)] public float LockedVolume = 0.5f;

        [Header("Handle placement")]
        [Tooltip("Nudge from the measured stock handle position (1.129, -0.015, " +
                 "0.107). Placement is free: the door FSM finds the handle by " +
                 "child order and rotates it about its OWN origin, with no pivot " +
                 "constraint. Model the mesh around the axis it should twist on.")]
        public Vector3 HandleOffset = Vector3.zero;

        /// <summary>
        /// The rotation the runtime will actually give this door, derived from
        /// the declared wall. Doors face INWARD, so a south door is at 0 and a
        /// north door at 180.
        /// </summary>
        public Quaternion ShippedRotation
        {
            get
            {
                switch (Wall)
                {
                    case Side.North: return Quaternion.Euler(0f, 180f, 0f);
                    case Side.East:  return Quaternion.Euler(0f, 270f, 0f);
                    case Side.West:  return Quaternion.Euler(0f,  90f, 0f);
                    default:         return Quaternion.identity;
                }
            }
        }

        /// <summary>The letter the manifest will carry.</summary>
        public string DirectionCode
        {
            get
            {
                switch (Wall)
                {
                    case Side.North: return "N";
                    case Side.East:  return "E";
                    case Side.West:  return "W";
                    default:         return "S";
                }
            }
        }

        /// <summary>
        /// A named part of this door, or null.
        ///
        /// PREFIX matching, case-insensitive, direct children only. Prefix
        /// because `Panel Visual` and `Handle_Brass` are names people actually
        /// write; direct children only because a mesh nested three levels down is
        /// decoration, not the part.
        /// </summary>
        public Transform FindPart(string prefix)
        {
            var want = prefix.ToLowerInvariant();
            for (var i = 0; i < transform.childCount; i++)
            {
                var child = transform.GetChild(i);
                if (child != null && child.name.ToLowerInvariant().StartsWith(want))
                    return child;
            }
            return null;
        }

        /// <summary>
        /// Handle position in the door's own space, composed from the stock
        /// transforms the runtime builds: `Door Code` at (-0.682, 0.345, -0.645)
        /// scaled (1.26, 1.02, 1.00), then `Door Quads` at (0.088, 0.874, 0.485)
        /// scaled (0.78, 0.98, 0.60), then the handle's own (1.129, -0.015,
        /// 0.107).
        ///
        /// Here so the gizmo shows where the handle really lands rather than
        /// where the marker's own child happens to sit.
        /// </summary>
        public static readonly Vector3 StockHandlePosition = new Vector3(0.539f, 1.222f, -0.096f);

        /// <summary>
        /// Draw the doorway, which way it faces, and where the handle ends up.
        ///
        /// The handle marker is at the position the runtime actually builds, not
        /// at your Handle child's position - because the API rebuilds the stock
        /// skeleton and your objects supply art for it. Your child's placement in
        /// the scene is a preview; the sphere is what ships.
        /// </summary>
        private void OnDrawGizmos()
        {
            // ORIENTED FROM THE DECLARED WALL, not from this transform's
            // rotation - because the exporter reads only position, so the
            // transform's rotation is not a fact about the shipped door. Drawing
            // it from the rotation would make a marker turned the wrong way look
            // right in the scene and arrive facing elsewhere. The parent's
            // rotation still applies; only this object's own is replaced.
            var parentMatrix = transform.parent == null
                ? Matrix4x4.identity
                : transform.parent.localToWorldMatrix;

            Gizmos.matrix = parentMatrix * Matrix4x4.TRS(
                transform.localPosition, ShippedRotation, Vector3.one);

            // The opening.
            Gizmos.color = new Color(1f, 0.78f, 0.25f, 0.9f);
            Gizmos.DrawWireCube(new Vector3(0f, 1.25f, 0f), new Vector3(1.23f, 2.5f, 0.12f));

            // Doors face INWARD, toward the room centre.
            Gizmos.color = new Color(0.35f, 0.85f, 1f, 0.9f);
            Gizmos.DrawLine(new Vector3(0f, 1.25f, 0f), new Vector3(0f, 1.25f, -0.9f));

            Gizmos.color = new Color(0.9f, 0.5f, 1f, 0.9f);
            Gizmos.DrawWireSphere(StockHandlePosition + HandleOffset, 0.08f);
        }
    }
}
