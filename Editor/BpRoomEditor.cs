using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// The room component's inspector: default drawing plus one advisory.
    ///
    /// NOTHING HERE BLOCKS ANYTHING - the export path and the API's validator are the
    /// places that refuse work, and neither looks at what this reports. An author wants
    /// to be told about missing art while building the room, not to have the export fail
    /// at the end over something the game tolerates.
    ///
    /// `UnityEditor.Editor` is written out in full because this namespace ends in
    /// `.Editor`, so the bare name resolves to the namespace instead of the type.
    /// </summary>
    [CustomEditor(typeof(BpRoom))]
    public sealed class BpRoomEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var room = target as BpRoom;
            if (room == null) return;

            var art = ArtAdvisory(room);
            if (art != null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.HelpBox(art, MessageType.Warning);
            }
        }

        /// <summary>
        /// What to say about this room's art, or null when all four facings are set.
        ///
        /// WHY THIS WARNS AT ALL. Measured over the game's own rooms: 169 of 172 fill
        /// every facing, and the three that do not - GREENHOUSE and VERANDA on east/west,
        /// SECRET GARDEN on south - are niche room types, not a pattern to copy.
        ///
        /// WHY IT DOES NOT BLOCK. A facing with no art renders blank, and the room still
        /// drafts and places correctly. Refusing an export over it would invent a rule the
        /// game does not have.
        /// </summary>
        public static string ArtAdvisory(BpRoom room)
        {
            var missing = new List<string>();
            if (room.CardNorth == null) missing.Add("North");
            if (room.CardSouth == null) missing.Add("South");
            if (room.CardEast  == null) missing.Add("East");
            if (room.CardWest  == null) missing.Add("West");

            if (missing.Count == 0) return null;

            // Nothing set at all - a room not yet given art, rather than one with a gap.
            if (missing.Count == 4)
            {
                return "This room has no art yet. It will draft and place correctly, but "
                     + "its card and its map tile render blank.\n\n"
                     + "Rooms use four images, one for each direction the room can be turned.";
            }

            return "No art for: " + string.Join(", ", missing.ToArray())
                 + ".\n\nThose facings render blank on both the card and the map. Nearly "
                 + "every room in the game fills all four.";
        }
    }
}
