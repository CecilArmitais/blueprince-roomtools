using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// One build step: authored room in, loadable bundle out.
    ///
    /// The pass is CLONE -> DERIVE -> STRIP -> EMIT -> BUILD, and the order is
    /// the design:
    ///
    ///   CLONE   nothing is ever done to the author's own scene. An exporter that
    ///           eats someone's work on a failed export is unshippable, and the
    ///           strip step below is destructive by nature.
    ///   DERIVE  door placement is read OFF THE TRANSFORMS, never from typed
    ///           fields. This is the whole point: the alternative is positioning
    ///           a door, deleting it, and retyping its coordinates - two sources
    ///           of truth for one fact, which is exactly how a stale bundle
    ///           shipped once while the deploy reported success.
    ///   STRIP   marker components and their objects are removed. Verified to
    ///           leave NO trace in the built bundle: no MonoScript class, no type
    ///           name, not even serialised field values.
    ///   EMIT    manifest as a TextAsset beside the prefab, so a room ships as
    ///           one file with no sidecar.
    ///   BUILD   the prefab's dependency closure only - not "everything in a
    ///           folder", which sweeps in whatever else is lying around.
    /// </summary>
    public static class RoomExporter
    {
        private const string TempDir = "Assets/_RoomExportTemp";
        private const string OutDir  = "Bundles";

        [MenuItem("Blue Prince/Export Selected Room")]
        public static void ExportSelected()
        {
            var go = Selection.activeGameObject;
            var room = go == null ? null : go.GetComponent<BpRoom>();
            if (room == null)
            {
                EditorUtility.DisplayDialog("Blue Prince Room Tools",
                    "Select the root object of a room - the one carrying the BpRoom component.",
                    "OK");
                return;
            }
            Export(room);
        }

        [MenuItem("Blue Prince/Export Selected Room", true)]
        private static bool ExportSelectedValidate()
        {
            var go = Selection.activeGameObject;
            return go != null && go.GetComponent<BpRoom>() != null;
        }

        public static bool Export(BpRoom room)
        {
            // --- validate before touching anything --------------------------
            var project = ExportValidation.CheckProject();
            var roomCheck = ExportValidation.CheckRoom(room);
            project.LogAll();
            roomCheck.LogAll();

            if (!project.Ok || !roomCheck.Ok)
            {
                Debug.LogError($"[RoomTools] export refused: {project.Errors.Count + roomCheck.Errors.Count} " +
                               "error(s) above. Nothing was written.");
                return false;
            }

            var bundleName = SanitiseBundleName(room.Id);

            // --- CLONE ------------------------------------------------------
            var clone = Object.Instantiate(room.gameObject);
            clone.name = room.Id;
            clone.transform.localPosition = Vector3.zero;
            clone.transform.localRotation = Quaternion.identity;
            clone.transform.localScale    = Vector3.one;

            string bundlePath = null;
            try
            {
                // --- DERIVE + STRIP -----------------------------------------
                var cloneRoom = clone.GetComponent<BpRoom>();
                var doors = new List<DoorRecord>();

                // DOORS ARE THE AUTHORED OBJECTS, direct children of _GAMEPLAY/_DOORS.
                // Direction comes off their world Y rotation - the game's own rule -
                // rather than from a marker component declaring it separately. See
                // DoorRecord.FromAuthored.
                var doorsRoot = clone.transform.Find(DoorRecord.DoorsPath);
                if (doorsRoot != null)
                {
                    for (var i = 0; i < doorsRoot.childCount; i++)
                    {
                        var rec = DoorRecord.FromAuthored(doorsRoot.GetChild(i), clone.transform, out var err);
                        if (rec == null)
                        {
                            Debug.LogError("[RoomTools] " + err);
                            return false;
                        }
                        doors.Add(rec);
                    }
                }

                // FSM MARKERS, read off the hierarchy before anything is stripped. Their
                // documents are GENERATED here rather than referenced as project assets,
                // which is what retires DoorTemplates and the copy-into-Assets dance with
                // it: nothing has to live under Assets/ to be shippable if the exporter
                // writes it there itself.
                var fsmDocs   = CollectFsms(clone);
                var proxyDocs = CollectArrayLists(clone);

                var json = BuildManifest(cloneRoom, doors, fsmDocs, proxyDocs);

                // ASSETS REFERENCED ONLY BY MARKERS, captured BEFORE the strip.
                //
                // The bundle's contents come from the PREFAB's dependency
                // closure, and markers are destroyed before the prefab is saved -
                // so a mesh that only a marker pointed at leaves no trace and
                // never ships. The manifest would then name an asset the bundle
                // does not contain, and the door would quietly fall back to a
                // placeholder. Nothing errors; the room just looks wrong.
                //
                // This did not surface earlier only because the example room
                // assigns none of these fields.
                var markerAssets = new List<string>();
                // The eight facings. Named in the manifest but not REFERENCED by any
                // object in the prefab, so without this they fall outside its
                // dependency closure and never ship - and the room would name art the
                // bundle does not contain, resolving to the fallback with no error.
                CollectAsset(markerAssets, cloneRoom.CardNorth);
                CollectAsset(markerAssets, cloneRoom.CardSouth);
                CollectAsset(markerAssets, cloneRoom.CardEast);
                CollectAsset(markerAssets, cloneRoom.CardWest);


                // PlayMaker documents. Same reasoning as the icons: nothing in the
                // prefab references them - the API looks them up by name at load -
                // so without this they sit outside the dependency closure and never
                // ship, and the room would register with no FSM and no error.
                //
                // Read from the CLONE's marker before the strip, like everything
                // else here.
                //
                // NEITHER FSM NOR PROXY documents are collected here any more - both are
                // generated into the temp folder at EMIT and added to the build list
                // directly, so there is no project asset to rescue. What is left is the
                // card art, which is genuinely an authored asset the prefab never
                // references.
                // NO door-art harvesting any more. It existed because a marker's
                // Panel/Frame/Handle children were destroyed by the strip below, so
                // anything only they referenced fell out of the prefab's dependency
                // closure and never shipped. Authored doors are ordinary objects INSIDE
                // the prefab, so their meshes and materials are in the closure the same
                // way the floor's are - nothing to rescue.

                // BpRoom is the only authoring component left to strip. The door-marker
                // pass that used to run here is gone with the component itself:
                // doors are ordinary authored objects now and must SURVIVE into the
                // prefab, which is the whole point.
                Object.DestroyImmediate(cloneRoom);

                // The FSM markers go the same way, and their documents have already been
                // captured above. DestroyImmediate on each rather than on the objects: the
                // objects are the author's own geometry and must survive.
                foreach (var m in clone.GetComponentsInChildren<BpFsm>(true))
                    if (m != null) Object.DestroyImmediate(m);
                foreach (var m in clone.GetComponentsInChildren<BpArrayList>(true))
                    if (m != null) Object.DestroyImmediate(m);
                foreach (var m in clone.GetComponentsInChildren<BpExternalTarget>(true))
                    if (m != null) Object.DestroyImmediate(m);

                // THE STRIP IS NOW CHECKED, NOT TRUSTED.
                //
                // Today this cannot fail: one component, on the root, destroyed on the
                // line above. It is here BEFORE it is needed, deliberately - the FSM
                // authoring rework replaces that one component with markers scattered
                // at arbitrary depth, and a missed one is not a degraded room. An
                // authoring component is a MonoBehaviour type the GAME DOES NOT HAVE,
                // so a prefab still carrying one is unloadable: the room fails to
                // deserialize and nothing upstream reports why.
                //
                // Adding the check while it is a no-op means it can be seen passing
                // before anything depends on it. Added later, alongside the markers, a
                // bug in the check and a bug in the strip look identical from here.
                if (!VerifyStripped(clone, room.Id)) return false;

                // --- EMIT ---------------------------------------------------
                if (!AssetDatabase.IsValidFolder(TempDir))
                    AssetDatabase.CreateFolder("Assets", "_RoomExportTemp");

                var prefabPath   = TempDir + "/" + room.Id + ".prefab";

                // ".manifest.json", NOT ".json". Unity asset names drop only the
                // last extension, so "<id>.json" and "<id>.prefab" are BOTH named
                // "<id>" inside the bundle - the loader keeps the first and the
                // prefab is shadowed by its own manifest. That shipped once: the
                // room arrived with no geometry and no floor, and the only
                // symptom was a duplicate-name warning at bundle load. This name
                // makes the manifest "<id>.manifest", which cannot collide.
                var manifestPath = TempDir + "/" + room.Id + ".manifest.json";

                File.WriteAllText(manifestPath, json, new UTF8Encoding(false));
                PrefabUtility.SaveAsPrefabAsset(clone, prefabPath);
                AssetDatabase.ImportAsset(manifestPath);

                // FSM DOCUMENTS, written into the temp folder so they are real assets the
                // bundle can carry. UTF8 without a BOM and the content untouched: a
                // document-mode FSM ships exactly the bytes the author pasted.
                var fsmPaths = new List<string>();
                var generated = new List<FsmDoc>(fsmDocs);
                generated.AddRange(proxyDocs);
                for (var i = 0; i < generated.Count; i++)
                {
                    var p = TempDir + "/" + generated[i].Name + ".json";
                    File.WriteAllText(p, generated[i].Content, new UTF8Encoding(false));
                    AssetDatabase.ImportAsset(p);
                    fsmPaths.Add(p);
                }

                AssetDatabase.SaveAssets();

                // --- BUILD --------------------------------------------------
                // Dependency closure of the prefab, plus the manifest. Meshes,
                // textures and materials the prefab references come along
                // automatically; nothing else does.
                var assets = new List<string> { prefabPath, manifestPath };
                assets.AddRange(fsmPaths);

                // Roots for the closure: the prefab, plus everything the markers
                // referenced. A material dragged onto a door drags its textures
                // and shader along the same way a prefab reference would.
                var roots = new List<string> { prefabPath };
                roots.AddRange(markerAssets);

                foreach (var root in roots)
                {
                    if (!assets.Contains(root) && root != prefabPath) assets.Add(root);
                    foreach (var dep in AssetDatabase.GetDependencies(root, true))
                    {
                        if (dep == prefabPath) continue;
                        if (dep.EndsWith(".cs")) continue;          // scripts never ship
                        if (!dep.StartsWith("Assets/")) continue;   // builtin resources
                        if (!assets.Contains(dep)) assets.Add(dep);
                    }
                }

                var outDir = Path.Combine(Directory.GetCurrentDirectory(), OutDir);
                Directory.CreateDirectory(outDir);

                var build = new AssetBundleBuild[1];
                build[0].assetBundleName = bundleName;
                build[0].assetNames      = assets.ToArray();

                var built = BuildPipeline.BuildAssetBundles(
                    outDir, build,
                    BuildAssetBundleOptions.ChunkBasedCompression,
                    BuildTarget.StandaloneWindows64);

                if (built == null)
                {
                    Debug.LogError("[RoomTools] BuildAssetBundles returned null - see the console.");
                    return false;
                }

                bundlePath = Path.Combine(outDir, bundleName);

                // A readable copy of the manifest beside the bundle. The one the
                // game reads is sealed inside; this is what an author inspects
                // when a room does not behave, and what makes a diff meaningful
                // when only a transform moved.
                File.WriteAllText(Path.Combine(outDir, room.Id + ".manifest.json"),
                                  json, new UTF8Encoding(false));
                Debug.Log($"[RoomTools] exported '{room.Id}' -> {bundlePath}\n" +
                          $"   bundle name '{bundleName}' (this is the asset NAMESPACE)\n" +
                          $"   {doors.Count} door(s), {assets.Count} asset(s) in the dependency closure");

                foreach (var w in project.Warnings) { }   // already logged
                return true;
            }
            finally
            {
                Object.DestroyImmediate(clone);
                if (AssetDatabase.IsValidFolder(TempDir))
                    AssetDatabase.DeleteAsset(TempDir);
                AssetDatabase.Refresh();
            }
        }

        /// <summary>
        /// A door's placement.
        ///
        /// The SIDE is declared on the marker; only the DISTANCES come from the
        /// transform. That split is deliberate. Inferring the side from position
        /// meant two doors nudged toward the same wall both became that wall,
        /// producing a manifest that describes one side twice - detectable, but
        /// only after the fact. Declaring it makes the case unrepresentable.
        ///
        /// Given the side, position still supplies what it is good at:
        ///     N: inset = +z, offset = +x      S: inset = -z, offset = -x
        ///     E: inset = +x, offset = -z      W: inset = -x, offset = +z
        ///
        /// A NEGATIVE inset means the marker sits on the opposite side from the
        /// one it declares, which is a contradiction worth refusing rather than
        /// quietly flipping.
        /// </summary>
        private sealed class DoorRecord
        {
            public string Direction;
            public float Inset;
            public float Offset;
            public Transform Authored;

            /// <summary>Panel, frame and handle art, read off the marker's own
            /// children. Never null - an absent part is a Part with null
            /// members, so callers do not each have to nullcheck.</summary>
            public Part Panel  = new Part();
            public Part Frame  = new Part();
            public Part Handle = new Part();

            /// <summary>One art node: a mesh and the material on it.</summary>
            public sealed class Part
            {
                public Mesh Mesh;
                public Material Material;
                public bool Present => Mesh != null;
            }

            /// <summary>Container the authored doors live under. Direct children only.</summary>
            public const string DoorsPath = "_GAMEPLAY/_DOORS";

            /// <summary>
            /// Read a door off the AUTHORED object, using the game's own rule.
            ///
            /// Direction comes from WORLD Y ROTATION, because that is what the game
            /// reads: `Door Code`'s FSM does GetRotation(space: World).yAngle into a
            /// FloatCompare against 180 / 270 / 0 / 90 at tolerance 30, for
            /// North / East / South / West. Deriving it the same way means our manifest
            /// cannot disagree with what the door will actually do.
            ///
            /// This replaced a marker component that declared its own Wall and
            /// position. That was a SECOND SOURCE OF TRUTH: the marker said one thing,
            /// the authored door under _GAMEPLAY/_DOORS did another, and nothing checked
            /// they matched. It also fed a generated-door path that the hierarchy
            /// collapse deleted, so its Panel/Frame/Handle children and its four tuning
            /// traits described a build step that no longer existed - which is why every
            /// export warned about placeholder slabs for doors that had real art.
            ///
            /// The 30-degree band is the game's, not ours, and is deliberately generous:
            /// an author eyeballing a rotation lands inside it easily, and rejecting
            /// 89.4 degrees would invent a stricter contract than the game has. The GAPS
            /// are what matter - 30-60, 120-150, 210-240, 300-330 match none of the four
            /// compares, so the FSM falls through silently and the door is a door on no
            /// side at all. 45 degrees is squarely in a gap, and 45 is what someone
            /// reaches for putting a door in a corner.
            /// </summary>
            public static DoorRecord FromAuthored(Transform door, Transform root, out string error)
            {
                error = null;

                var y = door.eulerAngles.y;
                while (y <    0f) y += 360f;
                while (y >= 360f) y -= 360f;

                string dir;
                if      (y <  30f || y > 330f)      dir = "S";
                else if (y > 150f && y < 210f)      dir = "N";
                else if (y >  60f && y < 120f)      dir = "W";
                else if (y > 240f && y < 300f)      dir = "E";
                else
                {
                    error = $"door '{door.name}' has a world Y rotation of {y:F1}, which is " +
                            "not within 30 degrees of a cardinal. The game reads direction from " +
                            "this rotation alone, comparing against 180 / 270 / 0 / 90 at " +
                            "tolerance 30, so a value in the gaps (30-60, 120-150, 210-240, " +
                            "300-330) matches nothing and the door silently serves no side. " +
                            "Rotate it to face the wall it belongs to.";
                    return null;
                }

                var lp  = root.InverseTransformPoint(door.position);
                var rec = new DoorRecord { Authored = door, Direction = dir };

                switch (dir)
                {
                    case "N": rec.Inset =  lp.z; rec.Offset =  lp.x; break;
                    case "S": rec.Inset = -lp.z; rec.Offset = -lp.x; break;
                    case "E": rec.Inset =  lp.x; rec.Offset = -lp.z; break;
                    default:  rec.Inset = -lp.x; rec.Offset =  lp.z; break;
                }

                if (rec.Inset <= 0f)
                {
                    error = $"door '{door.name}' is rotated to face {dir} but sits at " +
                            $"({lp.x:F2}, {lp.z:F2}), which is on the opposite wall. The game " +
                            "will treat it as a {dir} door wherever it is, so move it to that " +
                            "wall or turn it to face the one it is on.";
                    return null;
                }

                return rec;
            }

        }

        // ------------------------------------------------------------------
        // Manifest writing.
        //
        // Hand-built rather than JsonUtility: that serialiser cannot omit a
        // field, and an emitted "icon": "" would be a validation ERROR in the
        // API rather than the "unset" the author meant.
        // ------------------------------------------------------------------

        private static string BuildManifest(BpRoom room, List<DoorRecord> doors,
                                            List<FsmDoc> fsmDocs, List<FsmDoc> proxyDocs)
        {
            var sb = new StringBuilder();
            sb.AppendLine("{");
            // 3 adds the eight per-facing texture fields and nothing else. The API
            // accepts 2-3, so bundles already shipped keep loading unchanged.
            sb.AppendLine("  \"schemaVersion\": 3,");

            // TWO names. engineName, prefabName, roomName and rarity were all
            // author-facing in schema 1 and are all derived now, so they are not
            // emitted - writing them would recreate exactly the disagreement
            // deriving them removed.
            Str(sb, "id", room.Id);
            Str(sb, "name", room.Name);
            // THE WIRE FORMAT IS UNCHANGED. Both of these are enums on the component now,
            // but the manifest still carries the game's exact rotator NAME and the 1-4
            // INT, so the API needs no change and no schema bump - the enums are an
            // authoring affordance, not a format.
            Str(sb, "rotatorTarget", RoomRotators.NameOf(room.RotatorTarget));
            Num(sb, "baseRarity", (int)room.BaseRarity);
            Num(sb, "roomCount", room.RoomCount);
            Num(sb, "gemCost", room.GemCost);
            Bool(sb, "isDeadEnd", room.IsDeadEnd);
            // A BLANK headline is filled in with the room's name in its category's colour,
            // because that is what stock rooms do and an uncoloured headline is otherwise
            // the silent wrong answer for five of the seven categories. Never overrides an
            // authored one, and returns null for Blueprint / Blackprint / no category - so
            // those still omit the key and fall back to the plain name, as before.
            // See RoomTypeLine.AutoHeadline for the survey behind it.
            StrIf(sb, "headline",
                  string.IsNullOrWhiteSpace(room.Headline)
                      ? RoomTypeLine.AutoHeadline(room.Name, room.TypeText)
                      : room.Headline);
            StrIf(sb, "description", room.Description);
            // Colour is applied HERE, not on the component. The author types plain words -
            // `Blueprint, Dead End` - and the manifest gets the rich text the card wants.
            // A line that already carries markup is passed through untouched, so rooms
            // authored before this moved still export byte-identically.
            StrIf(sb, "typeText", RoomTypeLine.Colourise(room.TypeText));

            // THE FOUR FACINGS, schema 3.
            StrIf(sb, "cardNorth", AssetName(room.CardNorth));
            StrIf(sb, "cardSouth", AssetName(room.CardSouth));
            StrIf(sb, "cardEast",  AssetName(room.CardEast));
            StrIf(sb, "cardWest",  AssetName(room.CardWest));

            // NOTHING IS EMITTED FOR THE HANDHELD OVERLAY. The API resolves an unnamed
            // overlay slot to the matching facing's card, which is what we want while
            // authoring for it is deferred: whether the overlay is reachable at all
            // outside a handheld build is unverified, and a field for an unproven
            // feature is how dead settings accumulate.

            sb.Append("  \"pools\": [");
            for (var i = 0; i < room.Pools.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(Quote(room.Pools[i]));
            }
            sb.AppendLine("],");

            // THE ROOM'S OWN CONTENTS. This was missing outright: the exporter
            // built the prefab, put it in the bundle, and never told the API to
            // instantiate it - so every exported room arrived as doors and
            // dead-end markers around an empty void, with the geometry sitting
            // unreferenced in its own bundle. Nothing logged, because from the
            // API's side a manifest with no shell is a legal doorway-only room.
            //
            // The name is the id because that is what the prefab is saved as.
            Str(sb, "shell", room.Id);
            // STILL EMITTED, though it is no longer authorable. The API defaults to this
            // exact string when the key is absent, so omitting it would behave the same -
            // but writing it keeps the manifest a complete statement of what the room
            // asked for, rather than one that depends on the API's default not drifting.
            Str(sb, "shellMaterial", BpRoom.FallbackMaterial);

            // NO FLOOR BLOCK. The API stopped synthesising floors; the room's own
            // colliders are the floor, and ExportValidation refuses a room the
            // player would fall through rather than papering over it with a slab.

            // Room component, with WALLS DERIVED from the door markers. A wall
            // carrying a door is a Door; everything else is Closed. The game's
            // own rooms disagree with themselves on this in 9 cases - deriving
            // makes that class of inconsistency unrepresentable.
            sb.AppendLine("  \"room\": {");
            sb.AppendLine($"    \"roomType\": {Quote(BpRoom.RoomType)},");
            sb.AppendLine($"    \"wallNorth\": {Quote(WallFor(doors, "N"))},");
            sb.AppendLine($"    \"wallSouth\": {Quote(WallFor(doors, "S"))},");
            sb.AppendLine($"    \"wallEast\": {Quote(WallFor(doors, "E"))},");
            sb.AppendLine($"    \"wallWest\": {Quote(WallFor(doors, "W"))},");
            sb.AppendLine($"    \"roomSize\": {room.RoomSize:F1},");
            sb.AppendLine("    \"cornerCase\": false,");
            sb.AppendLine("    \"randomRotation\": true,");
            sb.AppendLine("    \"entranceRadius\": 3.0");
            sb.AppendLine("  },");

            sb.AppendLine("  \"doors\": [");
            for (var i = 0; i < doors.Count; i++)
            {
                var d = doors[i];
                sb.Append("    { ");
                sb.Append($"\"direction\": {Quote(d.Direction)}, ");
                sb.Append($"\"inset\": {d.Inset:F3}, ");
                sb.Append($"\"offset\": {d.Offset:F3}");

                // NOTHING ELSE. The art fields (panelMesh, frameMesh, handleMesh and
                // their materials) and the four behaviour fields (handleRotation,
                // handleReturnRotation, openVolume, lockedVolume) are gone.
                //
                // They described the generated-door path, which the hierarchy collapse
                // deleted. Since then the API has READ NONE OF THEM - grep the reader:
                // only Direction is consumed, for wall derivation and the rotator
                // correspondence check. Inset and offset survive because they are read
                // straight off the transform and are worth having in the record, but
                // nothing acts on them either.
                //
                // The four behaviour fields had already been removed from the marker as
                // ineffective (a templated FSM rebuilds from its template on the next
                // Init, discarding per-instance writes) - yet the exporter kept emitting
                // them, so every manifest carried four values that could not reach play.
                // A field the writer emits and the reader ignores is worse than a
                // missing one: it reads as configuration.
                sb.Append(" }");
                if (i < doors.Count - 1) sb.Append(",");
                sb.AppendLine();
            }
            // The doors array closes here, but PlayMaker sections may follow, so
            // whether it takes a trailing comma depends on what comes next.
            var fsmSections = BuildFsmSections(fsmDocs, proxyDocs);
            sb.AppendLine(fsmSections.Length > 0 ? "  ]," : "  ]");
            if (fsmSections.Length > 0) sb.Append(fsmSections);
            sb.AppendLine("}");
            return sb.ToString();
        }

        /// <summary>
        /// The `fsms` and `arrayLists` blocks, or empty if the room declares none.
        ///
        /// Targets are written RELATIVE TO THE ROOM ROOT. Relative rather than
        /// absolute so a path survives the room being renamed and never depends on
        /// what the loader decides to call the prefab.
        ///
        /// An FSM's target is now WHERE ITS MARKER SITS, derived by `CollectFsms`, so a
        /// stale path is not merely unlikely - it cannot be expressed. Proxies still carry
        /// a dragged Transform and get theirs the old way until Phase 3.
        ///
        /// The two lists are independent. Nothing here pairs an FSM with a proxy:
        /// a proxy can serve several FSMs, an FSM can read proxies it does not own
        /// (the game's own item rig reads inventory lists off a global object), and
        /// either can appear alone.
        /// </summary>
        private static string BuildFsmSections(List<FsmDoc> fsmDocs, List<FsmDoc> proxyDocs)
        {
            var hasFsms   = fsmDocs != null && fsmDocs.Count > 0;
            var hasArrays = proxyDocs != null && proxyDocs.Count > 0;
            if (!hasFsms && !hasArrays) return string.Empty;

            var sb = new StringBuilder();

            if (hasFsms)
            {
                sb.AppendLine("  \"fsms\": [");
                for (var i = 0; i < fsmDocs.Count; i++)
                {
                    sb.Append("    { \"document\": ");
                    sb.Append(Quote(fsmDocs[i].Name));
                    sb.Append(", \"target\": ");
                    sb.Append(Quote(fsmDocs[i].Target));
                    sb.Append(" }");
                    sb.AppendLine(i < fsmDocs.Count - 1 ? "," : "");
                }
                sb.AppendLine(hasArrays ? "  ]," : "  ]");
            }

            if (hasArrays)
            {
                sb.AppendLine("  \"arrayLists\": [");
                for (var i = 0; i < proxyDocs.Count; i++)
                {
                    sb.Append("    { \"document\": ");
                    sb.Append(Quote(proxyDocs[i].Name));
                    sb.Append(", \"target\": ");
                    sb.Append(Quote(proxyDocs[i].Target));
                    sb.Append(" }");
                    sb.AppendLine(i < proxyDocs.Count - 1 ? "," : "");
                }
                sb.AppendLine("  ]");
            }

            return sb.ToString();
        }

        /// <summary>One FSM marker, resolved into what the manifest and the bundle each need.</summary>
        private struct FsmDoc
        {
            public string Name;      // asset name inside the bundle, unique by construction
            public string Target;    // path from the room root; "." is the root itself
            public string Content;   // the document text, written VERBATIM
        }

        /// <summary>
        /// Every `BpFsm` under the clone, in hierarchy order, resolved into documents.
        ///
        /// THE PARENT IS THE TARGET, so there is no path to validate and no way for one to
        /// go stale - the old array carried a document and a dragged Transform that could
        /// disagree. `includeInactive` is TRUE: an FSM on a disabled object is easy to
        /// author and would otherwise be dropped silently.
        ///
        /// Ordering is hierarchy order, and it does not matter. A PlayMaker reference
        /// encodes a name plus an ordinal among SAME-NAMED FSMs on one object, so distinct
        /// names make the ordinal 0. Two sharing a name on one object is the only case that
        /// could care, and ExportValidation refuses it.
        /// </summary>
        private static List<FsmDoc> CollectFsms(GameObject clone)
        {
            var docs = new List<FsmDoc>();
            var perObject = new Dictionary<Transform, int>();

            foreach (var m in clone.GetComponentsInChildren<BpFsm>(true))
            {
                if (m == null) continue;

                var target = TargetFor(clone.transform, m.transform);

                int nth;
                perObject.TryGetValue(m.transform, out nth);
                perObject[m.transform] = nth + 1;

                docs.Add(new FsmDoc
                {
                    Name    = MakeDocName(target, nth),
                    Target  = target,
                    Content = m.UseTemplate ? MakeTemplateStub(m.TemplateName, m.EffectiveName)
                                            : m.Json,
                });
            }
            return docs;
        }

        /// <summary>
        /// Every `BpArrayList` under the clone, resolved into documents. Same rules as
        /// <see cref="CollectFsms"/> - the parent is the target, inactive included.
        /// </summary>
        private static List<FsmDoc> CollectArrayLists(GameObject clone)
        {
            var docs = new List<FsmDoc>();
            var perObject = new Dictionary<Transform, int>();

            foreach (var m in clone.GetComponentsInChildren<BpArrayList>(true))
            {
                if (m == null) continue;

                var target = TargetFor(clone.transform, m.transform);

                int nth;
                perObject.TryGetValue(m.transform, out nth);
                perObject[m.transform] = nth + 1;

                docs.Add(new FsmDoc
                {
                    Name    = MakeDocName(target, nth, "proxy_"),
                    Target  = target,
                    Content = MakeProxyDoc(m),
                });
            }
            return docs;
        }

        /// <summary>
        /// The proxy document. Small enough that the component carries fields rather than
        /// JSON - unlike an FSM, whose format is open at the leaves and has to pass through
        /// untouched.
        ///
        /// The two item forms are decided by the LIST'S TYPE, not by inspecting the entry:
        /// a reference list writes `{"ref": "..."}`, a literal list writes the bare value.
        /// Bare because `["a","b"]` reads better than `[{"value":"a"},{"value":"b"}]` and
        /// cannot be ambiguous - a literal list never carries refs.
        /// </summary>
        private static string MakeProxyDoc(BpArrayList m)
        {
            // "\n" EXPLICITLY, never AppendLine - that emits Environment.NewLine, so the
            // same room would produce CRLF documents on Windows and LF elsewhere. Generated
            // output should not depend on who built it, and the FSM stubs are LF.
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"schema\": 2,\n");
            sb.Append("  \"kind\": \"ArrayListProxy\",\n");
            sb.Append("  \"referenceName\": " + Quote(m.ReferenceName) + ",\n");
            sb.Append("  \"preFillType\": " + Quote(m.Type.ToString()) + ",\n");

            var items = m.Items ?? new string[0];
            if (items.Length == 0) return sb.Append("  \"items\": []\n}\n").ToString();

            sb.Append("  \"items\": [\n");
            var reference = BpArrayList.IsReferenceType(m.Type);
            for (var i = 0; i < items.Length; i++)
            {
                var raw = (items[i] ?? "").Trim();
                sb.Append("    ");
                sb.Append(reference ? "{ \"ref\": " + Quote(raw) + " }" : Literal(m.Type, raw));
                sb.Append(i < items.Length - 1 ? ",\n" : "\n");
            }
            sb.Append("  ]\n}\n");
            return sb.ToString();
        }

        /// <summary>
        /// One literal entry as JSON. Validation has already refused anything unparseable,
        /// so this formats rather than checks - a malformed entry cannot reach here.
        /// </summary>
        private static string Literal(BpArrayListType t, string raw)
        {
            if (t == BpArrayListType.String) return Quote(raw);
            if (t == BpArrayListType.Bool)
                return raw.Trim().ToLowerInvariant() == "true" ? "true" : "false";

            var arity = BpArrayList.Arity(t);
            if (arity == 0) return raw.Trim();          // Int, Float, Byte - a bare number

            var parts = raw.Split(',');
            var sb = new StringBuilder("[");
            for (var i = 0; i < parts.Length; i++)
            {
                sb.Append(parts[i].Trim());
                if (i < parts.Length - 1) sb.Append(", ");
            }
            return sb.Append("]").ToString();
        }

        /// <summary>
        /// The manifest target for a marker: normally where it sits, but the reference of a
        /// <see cref="BpExternalTarget"/> when it is on one.
        ///
        /// The two forms cannot be confused because a relative path inside a room can never
        /// begin with `asset:`, `pool:` or `uobj:`. That is what let external targets be
        /// added without changing the meaning of a single existing document.
        ///
        /// ONLY the marker's OWN object is consulted, never an ancestor. A path below an
        /// object the room does not own has no meaning we can express - the game decides
        /// that hierarchy and can change it between versions - so ExportValidation refuses
        /// a marker under an external target rather than quietly guessing one.
        /// </summary>
        private static string TargetFor(Transform root, Transform marker)
        {
            var ext = marker.GetComponent<BpExternalTarget>();
            if (ext != null && BpExternalTarget.LooksExternal(ext.Reference))
                return ext.Reference.Trim();

            return RelativePath(root, marker);
        }

        /// <summary>
        /// A bundle-unique asset name for one FSM document, derived from where it sits.
        ///
        /// Uniqueness is by construction rather than by checking: two markers on the same
        /// object differ by <paramref name="nth"/>, and markers on different objects have
        /// different paths. The `fsm_` prefix keeps it clear of the prefab (`&lt;id&gt;`) and
        /// the manifest (`&lt;id&gt;.manifest`) - Unity drops only the LAST extension, so
        /// `&lt;id&gt;.json` and `&lt;id&gt;.prefab` would both be named `&lt;id&gt;` and shadow
        /// each other. That shipped once already.
        /// </summary>
        private static string MakeDocName(string target, int nth, string prefix = "fsm_")
        {
            var sb = new StringBuilder(prefix);
            if (string.IsNullOrEmpty(target) || target == ".") sb.Append("root");
            else
                foreach (var c in target)
                    sb.Append((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')
                              || (c >= '0' && c <= '9') || c == '-' ? c : '_');

            if (nth > 0) sb.Append("_").Append(nth + 1);
            return sb.ToString();
        }

        /// <summary>
        /// The ~220-byte document that links a template and carries no graph of its own.
        ///
        /// Byte-for-byte the shape the three hand-made door templates shipped as - LF, two
        /// spaces, trailing newline - because that is the acceptance test for this change,
        /// and because the format's own reader treats an absent graph as the deliberate
        /// "the template supplies it" case rather than as an empty FSM.
        /// </summary>
        private static string MakeTemplateStub(string template, string fsmName)
        {
            return "{\n"
                 + "  \"schema\": 2,\n"
                 + "  \"name\": " + Quote(fsmName) + ",\n"
                 + "  \"startState\": null,\n"
                 + "  \"description\": null,\n"
                 + "  \"component\": { \"enabled\": true, \"template\": " + Quote(template) + " },\n"
                 + "  \"events\": [],\n"
                 + "  \"variables\": [],\n"
                 + "  \"globalTransitions\": [],\n"
                 + "  \"states\": []\n"
                 + "}\n";
        }

        /// <summary>
        /// Refuse the export if any AUTHORING component survived the strip.
        ///
        /// The rule is the assembly, not a list of type names: everything shipped in
        /// `BluePrince.RoomTools.Runtime` is authoring-only, and a list would silently
        /// stop covering the next component someone adds. `BpRoom` is that assembly's
        /// only MonoBehaviour today; `BpFsm` and `BpArrayList` will land beside it and
        /// be caught by this without anyone remembering to come back here.
        ///
        /// Null entries are reported too. `GetComponentsInChildren` yields null for a
        /// MISSING SCRIPT, which is a different fault with the same ending - a prefab
        /// the game cannot deserialize - and it costs one branch to name it rather
        /// than crash on it.
        /// </summary>
        private static bool VerifyStripped(GameObject clone, string roomId)
        {
            var authoring = typeof(BpRoom).Assembly;
            var offenders = new List<string>();

            var all = clone.GetComponentsInChildren<Component>(true);
            for (var i = 0; i < all.Length; i++)
            {
                var c = all[i];
                if (c == null)
                {
                    offenders.Add("<missing script> - a component whose script could not be " +
                                  "resolved. Its object is somewhere under the room root.");
                    continue;
                }

                if (c.GetType().Assembly != authoring) continue;

                offenders.Add($"{c.GetType().Name} on '{RelativePath(clone.transform, c.transform)}'");
            }

            if (offenders.Count == 0) return true;

            Debug.LogError(
                $"[RoomTools] export of '{roomId}' REFUSED: {offenders.Count} authoring " +
                "component(s) survived the strip.\n   " + string.Join("\n   ", offenders) +
                "\n\n   These types do not exist in the game, so a prefab carrying one cannot " +
                "be loaded - the room would fail to deserialize with no useful error. This is " +
                "an exporter bug rather than anything you did; the strip missed something.");
            return false;
        }

        /// <summary>
        /// Slash-separated path from <paramref name="root"/> down to
        /// <paramref name="t"/>. Empty string means the root itself.
        ///
        /// Returns empty for a target outside the room too. That is not silent:
        /// ExportValidation refuses the export before this runs, so reaching here
        /// with a stray target is impossible by the time it matters.
        /// </summary>
        private static string RelativePath(Transform root, Transform t)
        {
            // NOTHING dragged means the room object the GAME addresses - the one it
            // sends Begin to. An FSM that must hear a game event goes there.
            if (t == null || root == null) return string.Empty;

            // The author's OWN root is a different place, and needs its own spelling
            // or it would be indistinguishable from the above.
            if (t == root) return ".";

            var parts = new List<string>();
            var cur = t;
            var guard = 0;
            while (cur != null && cur != root && guard < 32)
            {
                parts.Insert(0, cur.name);
                cur = cur.parent;
                guard++;
            }
            if (cur != root) return string.Empty;   // not under the room
            return string.Join("/", parts.ToArray());
        }

        /// <summary>
        /// Wall type for one side.
        ///
        /// Room.Wall* describes OPENINGS, not door objects, and conflating the two
        /// made DEAD-END ROOMS inexpressible. 47 of the game's 49 dead-end
        /// templates contain no door object at all - the entrance door belongs to
        /// the neighbouring room - while still declaring WallSouth = Door. So a
        /// room with zero door markers is not a sealed box, it is a room whose one
        /// opening someone else owns.
        ///
        /// Deriving walls purely from markers therefore exported a dead end as
        /// Closed/Closed/Closed/Closed: no entrance, unplaceable, and silent,
        /// because the "no south door" warning was itself gated behind having at
        /// least one door.
        ///
        /// Hence the doorless case below. South specifically, because rooms are
        /// authored facing south and rotated on placement - all 101 stock room
        /// templates declare WallSouth = Door, so there is no author choice here to
        /// take away.
        ///
        /// THIS IS UNCONDITIONAL NOW. `BpRoom.DeriveWallsFromDoors` used to gate it,
        /// and its false branch returned Closed for every side - skipping the doorless
        /// case above along with everything else, which is precisely the unplaceable
        /// silent failure this method exists to prevent. The toggle is gone rather
        /// than fixed. What should eventually replace it is four per-wall dropdowns -
        /// Door / Window / Wall - which needs window support first.
        /// </summary>
        private static string WallFor(List<DoorRecord> doors, string dir)
        {
            if (doors.Count == 0)
                return dir == "S" ? "Door" : "Closed";

            for (var i = 0; i < doors.Count; i++)
                if (doors[i].Direction == dir) return "Door";
            return "Closed";
        }

        /// <summary>
        /// Record an asset's project path so it can be forced into the bundle.
        ///
        /// Skips anything without a path - a builtin mesh like Unity's Cube has
        /// none and needs none, because the game already has it.
        /// </summary>
        private static void CollectAsset(List<string> into, Object asset)
        {
            if (asset == null) return;
            var path = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(path)) return;
            if (!path.StartsWith("Assets/")) return;
            if (!into.Contains(path)) into.Add(path);
        }

        private static string AssetName(Object o) => o == null ? null : o.name;

        private static void Str(StringBuilder sb, string k, string v)
            => sb.AppendLine($"  {Quote(k)}: {Quote(v)},");

        private static void StrIf(StringBuilder sb, string k, string v)
        {
            if (!string.IsNullOrWhiteSpace(v)) Str(sb, k, v);
        }

        private static void Num(StringBuilder sb, string k, int v)
            => sb.AppendLine($"  {Quote(k)}: {v},");

        private static void Bool(StringBuilder sb, string k, bool v)
            => sb.AppendLine($"  {Quote(k)}: {(v ? "true" : "false")},");

        private static void Inline(StringBuilder sb, string k, string v)
        {
            if (!string.IsNullOrWhiteSpace(v)) sb.Append($", {Quote(k)}: {Quote(v)}");
        }

        private static string Quote(string s)
        {
            if (s == null) return "null";
            return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        /// <summary>
        /// Bundle names are the ASSET NAMESPACE at runtime, so they must be
        /// stable and file-system safe. Two bundles sharing a name are rejected
        /// outright by the loader.
        /// </summary>
        private static string SanitiseBundleName(string id)
        {
            var sb = new StringBuilder();
            foreach (var c in id.ToLowerInvariant())
                sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '-');
            return sb.ToString();
        }
    }
}
