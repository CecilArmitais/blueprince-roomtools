using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// Inspector for <see cref="BpFsm"/>.
    ///
    /// TWO MODES, AND ONLY ONE IS EVER ON SCREEN. Template mode shows a dropdown and
    /// nothing else that matters; document mode shows the JSON. Drawing both at once
    /// would offer the author two answers to one question, only one of which is read.
    ///
    /// THE TEMPLATE LIST IS SAMPLED, NOT LIVE. Unity has no PlayMaker and no game, so the
    /// names come from `fsm-uses.json`, which BluePrinceAPI writes into the game install
    /// as scenes load. That makes it a convenience rather than a source of truth, so a
    /// name NOT in the list is allowed - a newer game, or a scene the sampler has not
    /// visited, may have templates it does not know. The loader checks against the real
    /// thing and refuses by name if it is missing, which is the check that actually counts.
    /// </summary>
    [CustomEditor(typeof(BpFsm))]
    public sealed class BpFsmEditor : UnityEditor.Editor
    {
        /// <summary>Cached template names. Null until first asked for.</summary>
        private static string[] _templates;

        /// <summary>True when the author is typing a template name the list does not have.</summary>
        private bool _custom;

        /// <summary>
        /// FSM template names to choose from.
        ///
        /// FROM THE GAME INSTALL, not from a file in this package. There used to be one
        /// here and deleting it broke this dropdown silently - it read that file with
        /// JsonUtility rather than through BpJson, so the search that concluded nothing
        /// used `templates` could not see the only thing that did.
        ///
        /// Still only a convenience: a name NOT in the list is allowed, because the loader
        /// checks against the real game and refuses by name, which is the check that counts.
        /// </summary>
        private static string[] Templates()
        {
            if (_templates != null) return _templates;

            BpCatalogueSource.TryLoad(false);
            _templates = BpFsmActions.Templates.ToArray();
            Array.Sort(_templates, StringComparer.OrdinalIgnoreCase);
            return _templates;
        }

        private void OnEnable()
        {
            var f = (BpFsm)target;
            _custom = !string.IsNullOrEmpty(f.TemplateName)
                      && Array.IndexOf(Templates(), f.TemplateName) < 0;
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            var useTemplate = serializedObject.FindProperty("UseTemplate");
            var templateName = serializedObject.FindProperty("TemplateName");
            var fsmName = serializedObject.FindProperty("FsmName");
            var json = serializedObject.FindProperty("Json");

            EditorGUILayout.HelpBox(
                "This FSM installs on the object it is attached to. There is no target to " +
                "set - move the object and the FSM moves with it.",
                MessageType.None);

            EditorGUILayout.PropertyField(useTemplate, new GUIContent("Use FSM Template"));
            EditorGUILayout.Space();

            if (useTemplate.boolValue) DrawTemplateMode(templateName, fsmName);
            else DrawDocumentMode(json);

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawTemplateMode(SerializedProperty templateName, SerializedProperty fsmName)
        {
            var names = Templates();

            if (names.Length == 0)
            {
                EditorGUILayout.HelpBox(
                    "No template catalogue found, so there is no list to choose from. Type " +
                    "the name exactly as the game spells it.\n\nThe list comes from the " +
                    "catalogue BluePrinceAPI writes into your game install - set the folder " +
                    "from Blue Prince Dev → S1, then launch the game once.",
                    MessageType.Warning);
                EditorGUILayout.PropertyField(templateName, new GUIContent("Template"));
            }
            else if (_custom)
            {
                EditorGUILayout.PropertyField(templateName, new GUIContent("Template"));
                EditorGUILayout.HelpBox(
                    "Typed by hand, so it is not checked against anything here. If the game " +
                    "has no template by this name the room is refused at load, and the " +
                    "message names it.",
                    MessageType.Info);
                if (GUILayout.Button("Choose from the list instead")) _custom = false;
            }
            else
            {
                var i = Array.IndexOf(names, templateName.stringValue);
                var labels = new List<string>(names) { "", "Type a name not in this list…" };

                // -1 renders as an empty popup, which is what an unset template should look
                // like. Anything already set but unlisted was routed to _custom in OnEnable.
                var picked = EditorGUILayout.Popup("Template", i, labels.ToArray());

                if (picked == labels.Count - 1) { _custom = true; }
                else if (picked >= 0 && picked < names.Length) templateName.stringValue = names[picked];
            }

            EditorGUILayout.Space();
            EditorGUILayout.PropertyField(fsmName, new GUIContent("FSM Name"));
        }

        // Parse cache. Re-parsed when the document string changes - by an edit here, by a
        // paste, or by anything else touching the component.
        private string _parsedFrom;
        private BpJsonNode _root;
        private string _parseError;
        private bool _rawView;
        private readonly HashSet<string> _expanded = new HashSet<string>();

        /// <summary>References the document does not declare, recomputed whenever it is
        /// parsed. Null until the first parse.</summary>
        private List<string> _dangling;

        private void DrawDocumentMode(SerializedProperty json)
        {
            // READ AND WRITE THROUGH THE SerializedProperty, never the field.
            //
            // OnInspectorGUI calls serializedObject.Update() first and ApplyModifiedProperties()
            // last. Assigning f.Json directly in between puts the change outside that cache,
            // and Apply then writes the STALE cached string back over it - the edit appears
            // to work, survives one repaint, and vanishes. Going through the property also
            // gets Undo for free, so the manual RecordObject/SetDirty is unnecessary.
            var src = json.stringValue ?? "";

            // ── A QUEUED INSERT IS FLUSHED HERE, BEFORE ANYTHING IS DRAWN ──────────
            //
            // A GenericMenu callback runs outside OnGUI, so it can only RECORD its insert
            // on the tree and raise a flag. Flushing that flag anywhere later splits the
            // frame: Layout walks the old tree, the splice below produces a bigger one,
            // and the Repaint that follows asks for controls Layout never created -
            //     "Getting control 1's position in a group with only 1 controls"
            //
            // GATED ON Layout because Layout always runs first and Repaint replays what
            // it recorded. Doing the splice here means both walk the same tree.
            //
            // Buttons need none of this: a click arrives on its own event, and the pass
            // that handles it is followed by a fresh Layout and Repaint over the result.
            // That is why removing, reordering and one-shape adds were never affected.
            if (_root != null && BpFsmTreeGUI.HasQueued && Event.current.type == EventType.Layout)
            {
                BpFsmTreeGUI.ConsumeQueued();
                src = BpJson.Write(src, _root);
                json.stringValue = src;
                _root = BpJson.Parse(src, out _parseError);
                _parsedFrom = src;
                _dangling = BpFsmTreeGUI.FindDangling(src, _root);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Document", src.Length.ToString("N0") + " characters");
                _rawView = GUILayout.Toggle(_rawView, "Raw text", EditorStyles.miniButton,
                                            GUILayout.Width(70));
            }

            if (_rawView)
            {
                // The escape hatch, and the only way to PASTE a document. The tree can edit
                // values but cannot add or remove keys, so raw text stays reachable.
                EditorGUILayout.HelpBox(
                    "Paste a document produced by BluePrinceAPI's FSM exporter. The text is " +
                    "carried into the bundle verbatim - nothing here reformats it.",
                    MessageType.None);
                EditorGUILayout.PropertyField(json, new GUIContent(" "));
                return;
            }

            if (string.IsNullOrWhiteSpace(src))
            {
                EditorGUILayout.HelpBox(
                    "No document yet. Switch to Raw text and paste one, or tick Use FSM Template.",
                    MessageType.Info);
                return;
            }

            if (!ReferenceEquals(_parsedFrom, src) && _parsedFrom != src)
            {
                _root = BpJson.Parse(src, out _parseError);
                _parsedFrom = src;
                _expanded.Clear();
                _dangling = BpFsmTreeGUI.FindDangling(src, _root);
            }

            if (_root == null)
            {
                EditorGUILayout.HelpBox(
                    "This document is not valid JSON, so it cannot be shown as a tree:\n\n" +
                    _parseError + "\n\nSwitch to Raw text to repair it.",
                    MessageType.Error);
                return;
            }

            // DRAWN, NOT LOGGED. A dangling reference is a property of the document as it
            // stands, so it appears while the document says so and goes when it does not -
            // including on undo. A console warning cannot do that: it records that
            // something once happened, and undoing the edit cannot unsay it.
            if (_dangling != null && _dangling.Count > 0)
            {
                EditorGUILayout.HelpBox(
                    _dangling.Count + " reference(s) name something this document does not " +
                    "declare:\n  " + string.Join("\n  ", _dangling.ToArray()) +
                    "\n\nThis is legal - the game itself ships transitions like it - and " +
                    "nothing was changed for you. Fix it only if it was not deliberate.",
                    MessageType.Warning);
            }

            // Above the tree, because it explains a control the tree is about to draw in a
            // degraded state - the "+ action" row falls back to a blank type when there is
            // no catalogue, and an author meeting that with no explanation concludes the
            // tool is broken.
            BpCatalogueStatusGUI.Draw();

            BpFsmTreeGUI.Draw(src, _root, _expanded);

            if (BpFsmTreeGUI.Changed && BpFsmTreeGUI.Result != null)
            {
                json.stringValue = BpFsmTreeGUI.Result;

                // Spans move once text is spliced, so the tree is rebuilt rather than
                // patched. Cheap enough at these sizes, and it cannot drift.
                _root = BpJson.Parse(BpFsmTreeGUI.Result, out _parseError);
                _parsedFrom = BpFsmTreeGUI.Result;
                _dangling = BpFsmTreeGUI.FindDangling(BpFsmTreeGUI.Result, _root);
            }
        }
    }
}
