using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// Copy the game's TAG table into this project, in order.
    ///
    /// This is a correctness requirement, not tidiness. A GameObject does not store
    /// its tag as a string — it stores an INDEX into the TagManager of whatever
    /// project serialised it, and resolves that index against the TagManager of
    /// whatever project loads it. So a marker tagged `deadend` in a project whose tag
    /// list does not match the game's arrives wearing whatever tag occupies that index
    /// in the game.
    ///
    /// Measured, and the reason this file exists: a dead-end marker authored as this
    /// project's FIRST custom tag arrived in Blue Prince as `SYSTEM` — the game's
    /// custom tag at index 0. Not untagged, which would merely have been invisible to
    /// the neighbouring door's FindClosest, but wearing a real game tag it had no
    /// business having. Nothing logged it, and the symptom appears on the NEIGHBOURING
    /// room rather than on yours.
    ///
    /// LAYERS are a different case and are synced only for legibility. A layer is
    /// stored as an index and USED as an index, so the number carries the meaning and
    /// the names are cosmetic — an unnamed layer 10 behaves exactly like `Clickable`.
    /// Naming them means an author picks "Clickable" from a dropdown instead of
    /// remembering that 10 is the one doors use.
    ///
    /// Re-run this after a game update. If tags are inserted or reordered, every
    /// bundle built against the old table remaps silently.
    /// </summary>
    public static class GameSettingsSync
    {
        private const string GamePathKey = "BluePrince.RoomTools.GameRoot";

        // Unity's own first three layers, present in every project ever made. Used as
        // the structural anchor below, so the search depends on nothing game-specific.
        private static readonly string[] BuiltinLayers = { "Default", "TransparentFX", "Ignore Raycast" };

        [MenuItem("Blue Prince/Sync Tags and Layers from Game")]
        public static void Sync()
        {
            var root = EditorPrefs.GetString(GamePathKey, "");
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                root = EditorUtility.OpenFolderPanel(
                    "Select the Blue Prince install folder (the one containing the .exe)", root, "");
                if (string.IsNullOrEmpty(root)) return;
                EditorPrefs.SetString(GamePathKey, root);
            }

            string file;
            if (!TryFindGlobalGameManagers(root, out file))
            {
                EditorUtility.DisplayDialog("Blue Prince Room Tools",
                    "No '<game>_Data/globalgamemanagers' under:\n\n" + root +
                    "\n\nPick the folder containing the game executable.",
                    "OK");
                EditorPrefs.DeleteKey(GamePathKey);
                return;
            }

            List<string> tags, layers;
            string problem;
            if (!TryReadTables(file, out tags, out layers, out problem))
            {
                // Refuse rather than guess. A wrong tag table is worse than none: it
                // produces objects wearing plausible, wrong tags.
                EditorUtility.DisplayDialog("Blue Prince Room Tools",
                    "Could not read the tag table from:\n\n" + file + "\n\n" + problem,
                    "OK");
                return;
            }

            var report = new StringBuilder();
            report.AppendLine("Read " + tags.Count + " tags and " + layers.Count +
                              " layers from " + Path.GetFileName(file) + ".");
            report.AppendLine();

            var drift = DescribeTagDrift(tags);
            report.AppendLine(drift.Length == 0
                ? "Tags: already match. Nothing to change."
                : drift);

            if (drift.Length > 0 &&
                !EditorUtility.DisplayDialog("Blue Prince Room Tools",
                    report + "\nApply? Existing tagged objects keep their INDEX, so any " +
                    "object tagged before this sync may need re-tagging by hand.",
                    "Apply", "Cancel"))
                return;

            ApplyTags(tags);
            var layerNote = ApplyLayerNames(layers);

            Debug.Log("[RoomTools] tag/layer sync from " + file + "\n" +
                      "   tags: " + tags.Count + " applied\n" +
                      "   " + layerNote + "\n" +
                      (drift.Length == 0 ? "   tags were already in sync" : "   " + drift.Replace("\n", "\n   ")));
        }

        [MenuItem("Blue Prince/Sync Tags and Layers from Game", true)]
        private static bool SyncValidate() => !Application.isPlaying;

        // ── locating the file ────────────────────────────────────────────────

        private static bool TryFindGlobalGameManagers(string root, out string file)
        {
            file = null;
            foreach (var dir in Directory.GetDirectories(root, "*_Data"))
            {
                var candidate = Path.Combine(dir, "globalgamemanagers");
                if (File.Exists(candidate)) { file = candidate; return true; }
            }
            return false;
        }

        // ── parsing ──────────────────────────────────────────────────────────

        /// <summary>
        /// Find the TagManager's two string vectors inside globalgamemanagers.
        ///
        /// The file is an uncompressed SerializedFile. Rather than parse the whole
        /// container format — header, type tree, object table, all of which shift
        /// between Unity versions — this looks for the TagManager's SHAPE:
        ///
        ///     tags   : int32 count, then that many length-prefixed, 4-byte-aligned strings
        ///     layers : int32 count == 32, first three being Unity's own built-ins
        ///
        /// The layer array is what makes it safe. A stray integer that happens to look
        /// like a plausible string-vector count will not be followed by exactly 32
        /// strings beginning "Default", "TransparentFX", "Ignore Raycast". Measured on
        /// Blue Prince: exactly ONE match in a 354 KB file.
        ///
        /// If the shape ever matches more than once, this refuses rather than picking
        /// the first — see the class comment for why a wrong table is worse than none.
        /// </summary>
        private static bool TryReadTables(string path, out List<string> tags,
                                          out List<string> layers, out string problem)
        {
            tags = null; layers = null; problem = null;

            byte[] d;
            try { d = File.ReadAllBytes(path); }
            catch (Exception e) { problem = e.GetType().Name + ": " + e.Message; return false; }

            var hits = new List<KeyValuePair<List<string>, List<string>>>();

            for (var off = 0; off + 4 <= d.Length; off += 4)
            {
                List<string> t; int after;
                if (!TryReadStringVector(d, off, 1, 512, out t, out after)) continue;

                List<string> l; int ignored;
                if (!TryReadStringVector(d, after, 32, 32, out l, out ignored)) continue;

                var ok = true;
                for (var i = 0; i < BuiltinLayers.Length; i++)
                    if (l[i] != BuiltinLayers[i]) { ok = false; break; }
                if (!ok) continue;

                hits.Add(new KeyValuePair<List<string>, List<string>>(t, l));
            }

            if (hits.Count == 0)
            {
                problem = "No tag/layer table found. The file may be from a Unity version " +
                          "that serialises TagManager differently.";
                return false;
            }
            if (hits.Count > 1)
            {
                problem = hits.Count + " candidate tables matched; refusing to guess. " +
                          "A wrong tag table silently mis-tags every authored object.";
                return false;
            }

            tags = hits[0].Key;
            layers = hits[0].Value;
            return true;
        }

        private static bool TryReadStringVector(byte[] d, int off, int minCount, int maxCount,
                                                out List<string> result, out int after)
        {
            result = null; after = off;
            if (off + 4 > d.Length) return false;

            var count = BitConverter.ToInt32(d, off);
            if (count < minCount || count > maxCount) return false;

            var p = off + 4;
            var list = new List<string>(count);
            for (var i = 0; i < count; i++)
            {
                if (p + 4 > d.Length) return false;
                var len = BitConverter.ToInt32(d, p);
                if (len < 0 || len > 256 || p + 4 + len > d.Length) return false;

                for (var k = 0; k < len; k++)
                {
                    var b = d[p + 4 + k];
                    if (b < 0x20 || b > 0x7E) return false;   // printable ASCII only
                }

                list.Add(Encoding.UTF8.GetString(d, p + 4, len));
                p += 4 + len;
                p = (p + 3) & ~3;                              // 4-byte alignment
            }

            result = list;
            after = p;
            return true;
        }

        // ── applying ─────────────────────────────────────────────────────────

        private static SerializedObject OpenTagManager()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            return assets == null || assets.Length == 0 ? null : new SerializedObject(assets[0]);
        }

        private static string DescribeTagDrift(List<string> want)
        {
            var so = OpenTagManager();
            if (so == null) return "";
            var p = so.FindProperty("tags");

            var have = new List<string>();
            for (var i = 0; i < p.arraySize; i++) have.Add(p.GetArrayElementAtIndex(i).stringValue);

            if (have.Count == want.Count)
            {
                var same = true;
                for (var i = 0; i < want.Count; i++) if (have[i] != want[i]) { same = false; break; }
                if (same) return "";
            }

            var sb = new StringBuilder();
            sb.AppendLine("Tags differ: this project has " + have.Count + ", the game has " + want.Count + ".");
            var max = Math.Max(have.Count, want.Count);
            var shown = 0;
            for (var i = 0; i < max && shown < 12; i++)
            {
                var a = i < have.Count ? have[i] : "<none>";
                var b = i < want.Count ? want[i] : "<none>";
                if (a == b) continue;
                sb.AppendLine("   [" + i + "] " + a + "  ->  " + b);
                shown++;
            }
            if (shown == 12) sb.AppendLine("   ...");
            sb.AppendLine();
            sb.AppendLine("Any bundle built before this sync carries the OLD indices and " +
                          "must be re-exported.");
            return sb.ToString();
        }

        private static void ApplyTags(List<string> want)
        {
            var so = OpenTagManager();
            if (so == null) return;
            var p = so.FindProperty("tags");

            p.ClearArray();
            for (var i = 0; i < want.Count; i++)
            {
                p.InsertArrayElementAtIndex(i);
                p.GetArrayElementAtIndex(i).stringValue = want[i];
            }
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Names only, and best-effort. Unity reserves the first eight layer slots and
        /// may refuse writes there; that is not a failure worth aborting a sync over,
        /// because layer NAMES carry no behaviour — the index does.
        /// </summary>
        private static string ApplyLayerNames(List<string> want)
        {
            var so = OpenTagManager();
            if (so == null) return "layers: TagManager unavailable";
            var p = so.FindProperty("layers");
            if (p == null) return "layers: no 'layers' property";

            var written = 0;
            var refused = 0;
            for (var i = 0; i < want.Count && i < p.arraySize; i++)
            {
                var e = p.GetArrayElementAtIndex(i);
                if (e.stringValue == want[i]) continue;
                e.stringValue = want[i];
                if (e.stringValue == want[i]) written++; else refused++;
            }
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();

            return "layers: " + written + " renamed" +
                   (refused > 0 ? ", " + refused + " refused (reserved slots - harmless, names are cosmetic)" : "");
        }
    }
}
