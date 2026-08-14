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
    /// THE TEMPLATE LIST IS HARVESTED, NOT LIVE. Unity has no PlayMaker and no game, so
    /// the names come from `FsmCatalogue/fsm-catalogue.json`, captured from a build.
    /// That makes it a convenience rather than a source of truth, so a name NOT in the
    /// list is allowed - a newer game may have templates the catalogue predates. The
    /// loader checks against the real thing and refuses by name if it is missing, which
    /// is the check that actually counts.
    /// </summary>
    [CustomEditor(typeof(BpFsm))]
    public sealed class BpFsmEditor : UnityEditor.Editor
    {
        private const string CataloguePath =
            "Packages/com.cecilarmitais.blueprince-roomtools/Editor/FsmCatalogue/fsm-catalogue.json";

        [Serializable] private class Catalogue { public string[] templates; }

        private static string[] _templates;
        private bool _custom;

        private static string[] Templates()
        {
            if (_templates != null) return _templates;

            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(CataloguePath);
            if (asset == null) { _templates = new string[0]; return _templates; }

            try
            {
                // JsonUtility ignores the keys it has no field for, so the whole `actions`
                // block costs nothing here.
                var cat = JsonUtility.FromJson<Catalogue>(asset.text);
                _templates = cat != null && cat.templates != null ? cat.templates : new string[0];
            }
            catch (Exception) { _templates = new string[0]; }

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
                    "the name exactly as the game spells it.\n\nExpected at " + CataloguePath,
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

        private void DrawDocumentMode(SerializedProperty json)
        {
            EditorGUILayout.HelpBox(
                "Paste a document produced by BluePrinceAPI's FSM exporter. The text is " +
                "carried into the bundle verbatim - nothing here reformats it.",
                MessageType.None);

            EditorGUILayout.PropertyField(json, new GUIContent("Document (JSON)"));

            // The FSM's name lives in the document in this mode, so showing the component's
            // would be a second answer to the same question - and the one that loses.
            var f = (BpFsm)target;
            if (!string.IsNullOrEmpty(f.Json))
                EditorGUILayout.LabelField(
                    " ", f.Json.Length.ToString("N0") + " characters", EditorStyles.miniLabel);
        }
    }
}
