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
        internal static void Draw()
        {
            // Ask without prompting: a modal folder picker opened from OnGUI because a
            // foldout was expanded would be hostile. The button below is the prompt.
            BpCatalogueSource.TryLoad(false);

            switch (BpCatalogueSource.Status)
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
                        BpCatalogueSource.Detail +
                        "\n\nThe picker still works and describes the previous build.",
                        "Check again", Recheck);
                    return;

                case BpCatalogueStatus.ParseFailed:
                    Box(MessageType.Error,
                        "The action catalogue could not be read.\n\n" + BpCatalogueSource.Detail +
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

        private static void Recheck()
        {
            BpCatalogueSource.Reset();
            BpFsmTreeGUI.ForgetCatalogue();
            BpCatalogueSource.TryLoad(false);
            GUIUtility.ExitGUI();     // the layout below this box is about to change
        }

        /// <summary>
        /// The same repair, reachable when no FSM is selected — which is exactly the state
        /// a new author is in before they have anything to select.
        /// </summary>
        [MenuItem("Blue Prince/Set Game Install Folder…")]
        private static void SetFolderMenu()
        {
            if (string.IsNullOrEmpty(BpGameRoot.Resolve(true))) return;
            BpCatalogueSource.Reset();
            BpFsmTreeGUI.ForgetCatalogue();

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
