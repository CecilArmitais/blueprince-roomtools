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
        // Unity's own first three layers, present in every project ever made. Used as
        // the structural anchor below, so the search depends on nothing game-specific.
        private static readonly string[] BuiltinLayers = { "Default", "TransparentFX", "Ignore Raycast" };

        /// <summary>Stamp of the globalgamemanagers this project was last synced from.</summary>
        private const string SyncedFromKey = "BluePrince.RoomTools.TagsSyncedFrom";

        /// <summary>
        /// Sync if the game's tables have changed since this project last did.
        ///
        /// AUTOMATIC, AND THAT IS THE POINT. This was a menu item an author had to know to
        /// run, and the failure it prevents is invisible until it damages a NEIGHBOURING
        /// room. Anything that must be remembered is eventually forgotten by the person
        /// who most needed it, so it runs on load and again after a game update, with no
        /// step to skip and nothing to re-run by hand.
        ///
        /// Cheap enough to call on every domain reload: it stats one file and compares
        /// against a stored stamp.
        /// </summary>
        internal static void SyncIfStale(bool announce)
        {
            if (Application.isPlaying) return;

            // Never prompts for the folder - the first-run flow owns that conversation.
            var root = BpGameRoot.Resolve(false);
            if (string.IsNullOrEmpty(root)) return;

            string file;
            if (!BpGameRoot.TryGlobalGameManagers(root, out file)) return;

            string stamp;
            try
            {
                var fi = new FileInfo(file);
                stamp = fi.Length + "@" + fi.LastWriteTimeUtc.ToString("O");
            }
            catch (Exception) { return; }

            if (EditorPrefs.GetString(SyncedFromKey, "") == stamp) return;
            if (Apply(file, announce)) EditorPrefs.SetString(SyncedFromKey, stamp);
        }

        /// <summary>
        /// Read the game's tables and apply them.
        ///
        /// ── SILENT WHEN ADDITIVE, ASKS WHEN IT WOULD REMAP ───────────────────────
        ///
        /// A tag is stored as an INDEX. Appending tags the project did not have moves
        /// nothing, and is applied without a word. REORDERING or REMOVING one silently
        /// re-tags every object already placed at that index — the exact failure this file
        /// exists to prevent — so that case stops and asks.
        ///
        /// This is not a manual step in disguise. A project in sync, or behind only by
        /// additions, never sees anything.
        /// </summary>
        private static bool Apply(string file, bool announce)
        {
            List<string> tags, layers;
            string problem;
            if (!TryReadTables(file, out tags, out layers, out problem))
            {
                // Refuse rather than guess. A wrong tag table is worse than none: it
                // produces objects wearing plausible, wrong tags.
                Debug.LogWarning("[RoomTools] could not read the tag table from " + file +
                                 " - " + problem + ". Tags were NOT synced, so objects you " +
                                 "author may arrive in game wearing the wrong tag.");
                return false;
            }

            var report = new StringBuilder();
            report.AppendLine("Read " + tags.Count + " tags and " + layers.Count +
                              " layers from " + Path.GetFileName(file) + ".");
            report.AppendLine();

            var drift = DescribeTagDrift(tags);
            report.AppendLine(drift.Length == 0
                ? "Tags: already match. Nothing to change."
                : drift);

            // Additive means every tag the project already had keeps its index, so nothing
            // already placed can be affected. Only a remap needs a human.
            if (drift.Length > 0 && !IsPurelyAdditive(tags) &&
                !EditorUtility.DisplayDialog("Blue Prince Room Tools",
                    report + "\nThis is NOT a simple addition - tags have moved or been " +
                    "removed. Existing tagged objects keep their INDEX, so anything tagged " +
                    "before this sync may need re-tagging by hand, and bundles built " +
                    "earlier must be re-exported.\n\nApply?",
                    "Apply", "Cancel"))
                return false;

            ApplyTags(tags);
            var layerNote = ApplyLayerNames(layers);

            // Quiet when there was nothing to do. This runs on every domain reload, and a
            // log line per compile saying "already in sync" is noise that trains an author
            // to ignore the one that matters.
            if (announce || drift.Length > 0)
                Debug.Log("[RoomTools] tag/layer sync from " + file + "\n" +
                          "   tags: " + tags.Count + " applied\n" +
                          "   " + layerNote + "\n" +
                          (drift.Length == 0 ? "   tags were already in sync"
                                             : "   " + drift.Replace("\n", "\n   ")));
            return true;
        }

        /// <summary>
        /// Does the game's table merely APPEND to what this project already has?
        ///
        /// Index-for-index over the project's existing entries. If every tag it has is
        /// still in the same position, nothing already tagged can be affected, and the
        /// sync is safe to apply unattended.
        /// </summary>
        private static bool IsPurelyAdditive(List<string> want)
        {
            var so = OpenTagManager();
            if (so == null) return false;
            var p = so.FindProperty("tags");
            if (p.arraySize > want.Count) return false;          // something was removed
            for (var i = 0; i < p.arraySize; i++)
                if (p.GetArrayElementAtIndex(i).stringValue != want[i]) return false;
            return true;
        }

        // ── locating the file ────────────────────────────────────────────────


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
