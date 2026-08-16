using System.IO;
using UnityEditor;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>What happened when the catalogue was last loaded.</summary>
    internal enum BpCatalogueStatus
    {
        NotTried,
        Ok,
        /// <summary>Loaded, but generated from a different build of the game than the one installed.</summary>
        Stale,
        NoGameRoot,
        /// <summary>The install is known, but the plugin has not generated a catalogue there.</summary>
        NotGenerated,
        ParseFailed,
    }

    /// <summary>
    /// Assembles the action catalogue from the two places its halves live.
    ///
    /// ── THE SPLIT, AND WHY IT IS NOT AN INCONVENIENCE ────────────────────────────
    ///
    /// GAME-DERIVED FACT comes from the install: `fsm-catalogue.json` and `fsm-uses.json`,
    /// written by BluePrinceAPI into `BepInEx/plugins/BluePrinceAPI/`. It describes
    /// PlayMaker's 1749 action types, which is derived from a commercial asset, so it is
    /// generated on each author's machine from the game they own rather than shipped.
    ///
    /// The split between those two is not arbitrary: the catalogue is fixed for a game
    /// build, while the uses file holds what only becomes visible once scenes load —
    /// usage counts AND the FSM template names, which are assets and do not exist yet
    /// when the plugin harvests.
    ///
    /// OUR OWN CONTENT ships with this package: `catalogue-overrides.json` (category
    /// assignments and deprecation notes) and `fsm-tooltips.json` (paraphrased help). It is
    /// applied HERE, at load, rather than merged into the generated file.
    ///
    /// That is what makes the generated half disposable. Regenerating it after a game patch
    /// cannot destroy authoring work, because none of ours was ever in it — so there is no
    /// merge-forward step and nothing to refuse to overwrite.
    ///
    /// ── STALENESS IS ANSWERED WITHOUT LAUNCHING THE GAME ─────────────────────────
    ///
    /// The catalogue records the size and timestamp of the `GameAssembly.dll` it was built
    /// from. Comparing that against the file on disk answers "has the game changed since?"
    /// with two filesystem reads.
    ///
    /// Deliberately NOT the version string: a patch can ship without moving it, and the
    /// binary cannot change without changing. The recorded version is carried only so the
    /// warning can name a build a human recognises.
    ///
    /// A stale catalogue still LOADS. It describes the previous build, which is far more
    /// useful than nothing, and the author is told rather than blocked.
    /// </summary>
    internal static class BpCatalogueSource
    {
        internal static BpCatalogueStatus Status = BpCatalogueStatus.NotTried;

        /// <summary>One line naming what is wrong and what to do, or null when Ok.</summary>
        internal static string Detail;

        /// <summary>The build the loaded catalogue was generated from, for messages.</summary>
        internal static string GeneratedFrom;

        internal const string CatalogueFile = "fsm-catalogue.json";
        internal const string UsesFile = "fsm-uses.json";

        /// <summary>
        /// Load, or explain why not. Safe to call repeatedly; it only does work when it has
        /// not yet succeeded.
        /// </summary>
        internal static bool TryLoad(bool prompt)
        {
            if (BpFsmActions.Ready) return true;

            var root = BpGameRoot.Resolve(prompt);
            if (string.IsNullOrEmpty(root))
            {
                Status = BpCatalogueStatus.NoGameRoot;
                Detail = "The Blue Prince install folder has not been set.";
                return false;
            }

            var dir = BpGameRoot.PluginDataDir(root);
            var cataloguePath = Path.Combine(dir, CatalogueFile);
            if (!File.Exists(cataloguePath))
            {
                Status = BpCatalogueStatus.NotGenerated;
                Detail = "BluePrinceAPI has not generated an action catalogue yet. Install " +
                         "the plugin and launch the game once; it writes the catalogue on " +
                         "first run and never again for that build.";
                return false;
            }

            string catalogueJson, usesJson = null;
            try { catalogueJson = File.ReadAllText(cataloguePath); }
            catch (System.Exception ex)
            {
                Status = BpCatalogueStatus.ParseFailed;
                Detail = "Could not read " + cataloguePath + " - " + ex.Message;
                return false;
            }

            var usesPath = Path.Combine(dir, UsesFile);
            if (File.Exists(usesPath))
            {
                // Optional by design: without it every category sorts alphabetically,
                // which is a worse picker rather than a broken one.
                try { usesJson = File.ReadAllText(usesPath); }
                catch (System.Exception) { usesJson = null; }
            }

            string error;
            if (!BpFsmActions.Load(catalogueJson, usesJson,
                                   PackageText("catalogue-overrides"),
                                   PackageText("fsm-tooltips"),
                                   out error))
            {
                Status = BpCatalogueStatus.ParseFailed;
                Detail = cataloguePath + " could not be read as a catalogue - " + error;
                return false;
            }

            GeneratedFrom = BpFsmActions.GeneratedFromVersion;
            Status = Stale(root) ? BpCatalogueStatus.Stale : BpCatalogueStatus.Ok;
            if (Status == BpCatalogueStatus.Stale)
                Detail = "This catalogue was generated from game build " +
                         (GeneratedFrom ?? "(unknown)") + ", but GameAssembly.dll has changed " +
                         "since. Launch the game once to regenerate it.";
            else
                Detail = null;

            return true;
        }

        /// <summary>Forget what was loaded, so the next call re-reads from disk.</summary>
        internal static void Reset()
        {
            BpFsmActions.Unload();
            Status = BpCatalogueStatus.NotTried;
            Detail = null;
            GeneratedFrom = null;
        }

        /// <summary>
        /// Has the game's code changed since the catalogue was generated?
        ///
        /// Unknown counts as NOT stale. The recorded size is -1 when the plugin could not
        /// stat the binary, and claiming staleness on missing evidence would nag about a
        /// catalogue that is probably fine.
        /// </summary>
        private static bool Stale(string root)
        {
            var recordedBytes = BpFsmActions.GeneratedFromAssemblyBytes;
            var recordedUtc = BpFsmActions.GeneratedFromAssemblyUtc;
            if (recordedBytes < 0 || string.IsNullOrEmpty(recordedUtc)) return false;

            try
            {
                var ga = new FileInfo(Path.Combine(root, "GameAssembly.dll"));
                if (!ga.Exists) return false;
                if (ga.Length != recordedBytes) return true;
                return ga.LastWriteTimeUtc.ToString("O") != recordedUtc;
            }
            catch (System.Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// A JSON file that ships inside this package. Ours, unlike the generated halves.
        /// Returns null when absent, which every caller treats as "nothing to apply".
        /// </summary>
        private static string PackageText(string assetName)
        {
            foreach (var guid in AssetDatabase.FindAssets(assetName))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(assetName + ".json", System.StringComparison.OrdinalIgnoreCase)) continue;
                var text = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                if (text != null) return text.text;
            }
            return null;
        }
    }
}
