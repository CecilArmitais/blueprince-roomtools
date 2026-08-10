using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// The room component's inspector.
    ///
    /// Three jobs: fold away the settings `Create Room` already decided, present pools as
    /// places rather than as an array of internal strings, and say when art is missing.
    ///
    /// NOTHING HERE BLOCKS ANYTHING - the export path and the API's validator are the
    /// places that refuse work, and neither looks at what this reports. An author wants to
    /// be told about missing art while building the room, not to have the export fail at
    /// the end over something the game tolerates.
    ///
    /// `UnityEditor.Editor` is written out in full because this namespace ends in
    /// `.Editor`, so the bare name resolves to the namespace instead of the type.
    /// </summary>
    [CustomEditor(typeof(BpRoom))]
    public sealed class BpRoomEditor : UnityEditor.Editor
    {
        // The advanced block is a RANGE in declaration order, not a lookup: BpRoom keeps
        // these six contiguous precisely so this stays two field names instead of six.
        // If a field is inserted between them it joins Advanced, which is the intended
        // default for anything in that part of the component.
        private const string AdvancedFirst = "RotatorTarget";
        private const string AdvancedLast  = "FallbackMaterial";

        private const string FoldoutKey = "BpRoomTools.Inspector.Advanced";

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            var props = new List<SerializedProperty>();
            var it = serializedObject.GetIterator();
            var enterChildren = true;
            while (it.NextVisible(enterChildren))
            {
                enterChildren = false;
                props.Add(it.Copy());
            }

            var first = props.FindIndex(p => p.propertyPath == AdvancedFirst);
            var last  = props.FindIndex(p => p.propertyPath == AdvancedLast);

            for (var i = 0; i < props.Count; i++)
            {
                // The foldout replaces the whole advanced run, drawn at its first member.
                if (i == first && first >= 0 && last >= first)
                {
                    EditorGUILayout.Space();
                    var open = SessionState.GetBool(FoldoutKey, false);
                    var now = EditorGUILayout.Foldout(open, "Advanced", true, EditorStyles.foldoutHeader);
                    if (now != open) SessionState.SetBool(FoldoutKey, now);

                    if (now)
                    {
                        EditorGUILayout.HelpBox(
                            "Create Room sets these together when the room is made. Changing " +
                            "one on its own can leave the room offered where its doors cannot " +
                            "connect, or never offered at all - and the game says nothing " +
                            "either way.",
                            MessageType.None);
                        EditorGUI.indentLevel++;
                        for (var j = first; j <= last; j++) DrawOne(props[j]);
                        EditorGUI.indentLevel--;
                    }
                    i = last;
                    continue;
                }
                DrawOne(props[i]);
            }

            serializedObject.ApplyModifiedProperties();

            var room = target as BpRoom;
            if (room == null) return;

            var art = ArtAdvisory(room);
            if (art != null)
            {
                EditorGUILayout.Space();
                EditorGUILayout.HelpBox(art, MessageType.Warning);
            }
        }

        private void DrawOne(SerializedProperty p)
        {
            if (p.propertyPath == "m_Script")
            {
                using (new EditorGUI.DisabledScope(true)) EditorGUILayout.PropertyField(p, true);
                return;
            }
            if (p.propertyPath == "Pools") { DrawPools(p); return; }
            EditorGUILayout.PropertyField(p, true);
        }

        // ------------------------------------------------------------------
        // Pools as a checklist
        // ------------------------------------------------------------------

        /// <summary>
        /// The eleven assemblers plus the outer draft, as one exclusive feed each.
        ///
        /// These are the strings the room actually ships, so the list is deliberately
        /// short: 15 pools carry an assembler FSM but several load an identical SET of
        /// lists and are therefore the same assembler, and every real one has a feed no
        /// other assembler reads. Picking anything else would either duplicate a place or
        /// leak the room into one the author did not choose. See
        /// `games/blue-prince/drafting-pipeline.md`.
        /// </summary>
        private static readonly string[] KnownPools =
        {
            "CENTER - Tier 1",
            "CORNER - Tier 1",
            "FRONT - Tier 1",
            "FRONTBACK - RARE",
            "SOUTH PIERCE",
            "EDGEPIERCE EAST",
            "EDGE ADVANCE EASTWING - G",
            "EDGE RETREAT EASTTWING -  G",
            "EDGEPIERCE WEST",
            "EDGE ADVANCE WESTWING - G",
            "EDGE RETREAT WESTWING -  G",
            RoomPools.Standalone,
        };

        private static void DrawPools(SerializedProperty pools)
        {
            var current = new List<string>();
            for (var i = 0; i < pools.arraySize; i++)
            {
                var v = pools.GetArrayElementAtIndex(i).stringValue;
                if (!string.IsNullOrEmpty(v)) current.Add(v);
            }

            EditorGUILayout.LabelField(
                new GUIContent("Where It Can Appear",
                    "Every place this room can be drawn from. At least one is required, or " +
                    "the room is registered and never offered."),
                EditorStyles.boldLabel);

            var changed = false;
            for (var i = 0; i < KnownPools.Length; i++)
            {
                var pool = KnownPools[i];
                var on = current.Contains(pool);

                // The REAL pool name is shown alongside the plain-English one, because the
                // Pools array holds these strings and an author hand-editing later has to
                // recognise them.
                var label = new GUIContent(RoomPools.Describe(pool), pool);
                var now = EditorGUILayout.ToggleLeft(label, on);
                if (now == on) continue;

                if (now) current.Add(pool); else current.Remove(pool);
                changed = true;
            }

            // Anything the checklist does not know about is SHOWN, not silently dropped.
            // A room hand-edited to a pool outside the eleven is unusual but legal, and
            // quietly deleting it on first inspector draw would be the worst way to find
            // out this list exists.
            var unknown = new List<string>();
            for (var i = 0; i < current.Count; i++)
                if (System.Array.IndexOf(KnownPools, current[i]) < 0) unknown.Add(current[i]);

            if (unknown.Count > 0)
            {
                EditorGUILayout.HelpBox(
                    "This room is also in " + unknown.Count + " pool(s) not offered above: " +
                    string.Join(", ", unknown.ToArray()) +
                    "\n\nThey are kept as they are. Ticking and unticking above will not " +
                    "remove them.",
                    MessageType.Info);
            }

            if (current.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "Nothing ticked, so this room would never be offered to the player.",
                    MessageType.Warning);
            }

            if (!changed) return;

            pools.arraySize = current.Count;
            for (var i = 0; i < current.Count; i++)
                pools.GetArrayElementAtIndex(i).stringValue = current[i];
        }

        // ------------------------------------------------------------------
        // Art advisory
        // ------------------------------------------------------------------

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
                     + "its directory entry and its map tile render blank.\n\n"
                     + "Rooms use four images, one for each direction the room can be turned.";
            }

            return "No art for: " + string.Join(", ", missing.ToArray())
                 + ".\n\nThose facings render blank in the directory and on the map. Nearly "
                 + "every room in the game fills all four.";
        }
    }
}
