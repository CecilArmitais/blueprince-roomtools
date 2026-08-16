using UnityEditor;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// Tells an author why the action picker is unavailable, and gives them the button
    /// that fixes it.
    ///
    /// ── WHY THIS IS DRAWN RATHER THAN LOGGED ─────────────────────────────────────
    ///
    /// The same reason the dangling-reference box is drawn: a console warning records that
    /// something was once true. This is a condition that holds until it is fixed and then
    /// stops, and the box has to disappear the moment it does — including immediately
    /// after the button is pressed, without a domain reload.
    ///
    /// ── SILENT WHEN THERE IS NOTHING TO SAY ──────────────────────────────────────
    ///
    /// `Ok` draws nothing at all. A banner reporting that things are fine is a banner
    /// authors learn to look past, and this one has to be noticed on the day it matters.
    ///
    /// ── THE TWO FAILURES ARE NOT THE SAME FAILURE ────────────────────────────────
    ///
    /// A missing install folder stops everything, including the tag sync. A missing
    /// CATALOGUE costs only the action picker, because tags and layers are read straight
    /// out of `globalgamemanagers` and never needed the plugin. Presenting the second as
    /// though the toolchain were broken would send authors hunting for a problem that is
    /// one launch away from fixing itself.
    /// </summary>
    internal static class BpCatalogueStatusGUI
    {
        // WHAT THE LAST LAYOUT PASS DECIDED TO DRAW, not what is true right now.
        //
        // IMGUI runs Layout and Repaint over the same code and requires both to emit the
        // SAME controls. Calling TryLoad() from Draw() broke that the instant it mattered:
        // set the install folder, the status flips from NoGameRoot to Ok between the two
        // passes, the help box and its button vanish, and Unity throws
        //     "Getting control 36's position in a group with only 36 controls"
        // Reading a snapshot taken during Layout makes both passes agree by construction.
        private static BpCatalogueStatus _shown = BpCatalogueStatus.NotTried;
        private static string _shownDetail;
        private static bool _dirty = true;

        /// <summary>Re-read on the next Layout pass. Safe to call from a button handler.</summary>
        internal static void Invalidate()
        {
            _dirty = true;
        }

        internal static void Draw()
        {
            if (Event.current.type == EventType.Layout)
            {
                // Ask without prompting: a modal folder picker opened because a foldout was
                // expanded would be hostile. The button below is the prompt.
                if (_dirty) { BpCatalogueSource.TryLoad(false); _dirty = false; }
                _shown = BpCatalogueSource.Status;
                _shownDetail = BpCatalogueSource.Detail;
            }

            switch (_shown)
            {
                case BpCatalogueStatus.Ok:
                    return;

                case BpCatalogueStatus.NoGameRoot:
                    Box(MessageType.Info,
                        "The action picker needs to know where Blue Prince is installed.\n\n" +
                        "The same setting is used to sync tags and layers, which is a " +
                        "correctness requirement for any room you export.",
                        "Set install folder…", PickFolder);
                    return;

                case BpCatalogueStatus.NotGenerated:
                    Box(MessageType.Info,
                        "No action catalogue in that install yet.\n\n" +
                        "BluePrinceAPI writes one the first time you launch the game with it " +
                        "installed — once per game build, then never again. Everything else " +
                        "here works without it; only the action picker is unavailable, and " +
                        "you can still add an action by typing its type name.",
                        "Check again", Recheck);
                    return;

                case BpCatalogueStatus.Stale:
                    Box(MessageType.Warning,
                        _shownDetail +
                        "\n\nThe picker still works and describes the previous build.",
                        "Check again", Recheck);
                    return;

                case BpCatalogueStatus.ParseFailed:
                    Box(MessageType.Error,
                        "The action catalogue could not be read.\n\n" + _shownDetail +
                        "\n\nDeleting it and relaunching the game regenerates it.",
                        "Check again", Recheck);
                    return;
            }
        }

        private static void Box(MessageType kind, string message, string button, System.Action onClick)
        {
            EditorGUILayout.HelpBox(message, kind);
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(button, GUILayout.Width(150))) onClick();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space();
        }

        private static void PickFolder()
        {
            // Resolve(true) both prompts and validates - a folder without
            // *_Data/globalgamemanagers is rejected with a reason rather than remembered.
            if (string.IsNullOrEmpty(BpGameRoot.Resolve(true))) return;
            Recheck();
        }

        /// <summary>
        /// Queue a re-read. Deliberately does NOT load here: this runs inside a button's
        /// event, and loading would change what the following Repaint has to draw. The
        /// next Layout picks it up, which is one frame later and imperceptible.
        /// </summary>
        private static void Recheck()
        {
            BpCatalogueSource.Reset();
            BpFsmTreeGUI.ForgetCatalogue();
            Invalidate();
        }

        /// <summary>
        /// The same repair, reachable when no FSM is selected.
        ///
        /// UNDER "Blue Prince Dev", not the authoring menu. The first-run prompt and the
        /// inspector's own button cover the normal path; this is the way back when someone
        /// dismissed the prompt permanently or the install moved. Nobody authoring a room
        /// should need to go looking for it.
        /// </summary>
        [MenuItem("Blue Prince Dev/S1 - Set Game Install Folder…")]
        private static void SetFolderMenu()
        {
            if (string.IsNullOrEmpty(BpGameRoot.Resolve(true))) return;
            BpCatalogueSource.Reset();
            BpFsmTreeGUI.ForgetCatalogue();
            Invalidate();     // so any open inspector redraws from the new state

            // Safe to load here, unlike in Draw(): a menu command runs outside OnGUI.
            var ok = BpCatalogueSource.TryLoad(false);
            EditorUtility.DisplayDialog("Blue Prince Room Tools",
                ok
                    ? "Install folder set.\n\nAction catalogue loaded: " +
                      BpFsmActions.All.Count + " action types" +
                      (BpCatalogueSource.Status == BpCatalogueStatus.Stale
                          ? "\n\n" + BpCatalogueSource.Detail
                          : " from game build " + (BpCatalogueSource.GeneratedFrom ?? "unknown") + ".")
                    : "Install folder set.\n\n" + BpCatalogueSource.Detail,
                "OK");
        }
    }
}
