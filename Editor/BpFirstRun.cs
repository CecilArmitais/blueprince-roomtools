using UnityEditor;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// Asks for the Blue Prince install folder once, shortly after the package first
    /// loads into a project that has not been told where the game is.
    ///
    /// ── THE HARD PART IS NOT ASKING, IT IS NOT NAGGING ───────────────────────────
    ///
    /// `[InitializeOnLoadMethod]` runs on editor start AND on every domain reload, which
    /// is to say after every script compile. A prompt with no memory would appear dozens
    /// of times an afternoon, and the second appearance is the one that makes an author
    /// resent the tool. Four guards, each for a distinct way that goes wrong:
    ///
    /// - **Already answered "no".** An EditorPref, so it survives restarts. Permanent
    ///   until the author uses the menu item, which is always available.
    /// - **Answered "not now".** `SessionState`, which survives domain reloads but not an
    ///   editor restart. Deferring should last the working session, not five seconds.
    /// - **Already set.** Nothing to ask.
    /// - **Batch mode.** A modal dialog in CI hangs the build until it is killed.
    ///
    /// ── AND IT ASKS BEFORE IT OPENS A FOLDER PICKER ──────────────────────────────
    ///
    /// A bare OS folder browser appearing unannounced is worse than no prompt: it does not
    /// say who wants a folder or which one. The dialog explains first, and the picker only
    /// opens if the author says yes.
    ///
    /// ── WHY THIS IS WORTH A PROMPT AT ALL ────────────────────────────────────────
    ///
    /// It is not only the action picker. The tag table has to match the game's or every
    /// authored object arrives wearing a different tag - see <see cref="GameSettingsSync"/>,
    /// where a dead-end marker shipped as `SYSTEM`. That is a silent, correctness-level
    /// failure that shows up on a NEIGHBOURING room, and knowing the install folder is the
    /// first step to catching it.
    /// </summary>
    internal static class BpFirstRun
    {
        private const string AskedKey = "BluePrince.RoomTools.FirstRunAsked";
        private const string DeferKey = "BluePrince.RoomTools.FirstRunDeferred";

        [InitializeOnLoadMethod]
        private static void Schedule()
        {
            // delayCall, not immediately: this runs during asset import and domain reload,
            // where opening a modal dialog is unsafe and the AssetDatabase is not
            // guaranteed usable yet.
            EditorApplication.delayCall += OnLoad;
        }

        private static void OnLoad()
        {
            // TAGS FIRST, AND UNCONDITIONALLY. It is a no-op unless the game's tables have
            // actually changed, and it is the thing an author must never be relied upon to
            // remember - a stale tag table mis-tags authored objects and the symptom lands
            // on a neighbouring room. Ask() only fires when the install folder is unknown;
            // this has to run on every load, including the ones where nothing is asked.
            GameSettingsSync.SyncIfStale(false);
            Ask();
        }

        private static void Ask()
        {
            if (Application.isBatchMode) return;
            if (EditorPrefs.GetBool(AskedKey, false)) return;
            if (SessionState.GetBool(DeferKey, false)) return;
            if (BpGameRoot.Valid(BpGameRoot.Remembered)) return;

            var choice = EditorUtility.DisplayDialogComplex(
                "Blue Prince Room Tools",
                "Room Tools does not know where Blue Prince is installed yet.\n\n" +
                "It needs the install folder for two things:\n\n" +
                "  •  Syncing the game's tag table into this project. This is a " +
                "correctness requirement - if the tables differ, objects you author " +
                "arrive in game wearing the wrong tag, and the symptom usually shows up " +
                "on a neighbouring room.\n\n" +
                "  •  Loading the FSM action catalogue, which BluePrinceAPI writes " +
                "into the install the first time you launch the game with it.\n\n" +
                "You can set this later from Blue Prince Dev → S1.",
                "Choose folder…", "Not now", "Don't ask again");

            if (choice == 1) { SessionState.SetBool(DeferKey, true); return; }
            if (choice == 2) { EditorPrefs.SetBool(AskedKey, true); return; }

            var root = BpGameRoot.Resolve(true);
            if (string.IsNullOrEmpty(root))
            {
                // Cancelled the picker, or picked something that did not validate. Treat
                // it as "not now" rather than as an answer - they engaged, so a permanent
                // refusal would be putting words in their mouth.
                SessionState.SetBool(DeferKey, true);
                return;
            }

            EditorPrefs.SetBool(AskedKey, true);

            // Now that the folder is known, do the thing the author would otherwise have
            // been told to go and do themselves.
            GameSettingsSync.SyncIfStale(true);

            BpCatalogueSource.Reset();
            BpFsmTreeGUI.ForgetCatalogue();
            var loaded = BpCatalogueSource.TryLoad(false);

            EditorUtility.DisplayDialog("Blue Prince Room Tools",
                (loaded
                    ? "Action catalogue loaded: " + BpFsmActions.All.Count + " action types" +
                      (BpCatalogueSource.Status == BpCatalogueStatus.Stale
                          ? ".\n\n" + BpCatalogueSource.Detail
                          : " from game build " + (BpCatalogueSource.GeneratedFrom ?? "unknown") + ".")
                    : BpCatalogueSource.Detail) +
                "\n\nTags and layers have been synced from the game, and will re-sync " +
                "automatically after any game update. There is nothing else to run.",
                "OK");
        }

        /// <summary>
        /// Undo "don't ask again" — offered because a permanent choice made in a hurry
        /// should not need an EditorPrefs editor to reverse.
        ///
        /// UNDER "Blue Prince Dev": it exists to undo a decision, which is not part of
        /// authoring a room and does not belong beside the things that are.
        /// </summary>
        [MenuItem("Blue Prince Dev/S2 - Reset First-Run Prompt")]
        private static void ResetPrompt()
        {
            EditorPrefs.DeleteKey(AskedKey);
            SessionState.SetBool(DeferKey, false);
            EditorUtility.DisplayDialog("Blue Prince Room Tools",
                "The install-folder prompt will appear again on the next script reload.", "OK");
        }
    }
}
