using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace BluePrince.RoomTools.Editor
{
    /// <summary>
    /// Checks run BEFORE a bundle is built.
    ///
    /// The runtime validator in BluePrinceAPI is thorough, but it can only speak
    /// once the game is running - which costs a launch, a save load and often an
    /// in-game day per mistake. Everything checkable from project state belongs
    /// here instead, where the author is still in Unity with the room open.
    ///
    /// The render-pipeline check is the one that earns this class on its own: a
    /// URP-authored material arrives MAGENTA in Blue Prince and NOTHING at
    /// runtime can recover it, because the shader simply is not in the game.
    /// That is an error, not a warning.
    /// </summary>
    public static class ExportValidation
    {
        /// <summary>The game's exact Unity version. AssetBundles are
        /// version-sensitive; a mismatch is not a "probably fine".</summary>
        public const string GameUnityVersion = "6000.0.58f2";

        public sealed class Result
        {
            public readonly List<string> Errors   = new List<string>();
            public readonly List<string> Warnings = new List<string>();
            public bool Ok => Errors.Count == 0;

            public void Error(string m)   { Errors.Add(m); }
            public void Warn(string m)    { Warnings.Add(m); }

            public void LogAll()
            {
                foreach (var w in Warnings) Debug.LogWarning("[RoomTools] " + w);
                foreach (var e in Errors)   Debug.LogError("[RoomTools] " + e);
            }
        }

        /// <summary>Project-wide preconditions, independent of any one room.</summary>
        public static Result CheckProject()
        {
            var r = new Result();

            // Built-In vs SRP. Blue Prince is Built-In: 166 Standard materials,
            // zero URP shaders. A URP project's materials cannot render there.
            if (GraphicsSettings.defaultRenderPipeline != null ||
                QualitySettings.renderPipeline != null)
            {
                r.Error("This project uses a Scriptable Render Pipeline (URP/HDRP). " +
                        "Blue Prince is BUILT-IN. Materials built here would arrive magenta " +
                        "in game and no runtime fix can recover them - the shader is not " +
                        "present. Author in a Built-In project.");
            }

            if (Application.unityVersion != GameUnityVersion)
            {
                r.Error($"Unity {Application.unityVersion} does not match the game's " +
                        $"{GameUnityVersion}. AssetBundles are version-sensitive; a bundle " +
                        "built here may fail to load or load incorrectly.");
            }

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64)
            {
                r.Warn($"Active build target is {EditorUserBuildSettings.activeBuildTarget}. " +
                       "Bundles are built for StandaloneWindows64 regardless, but switching " +
                       "the target avoids re-importing every asset twice.");
            }

            return r;
        }

        /// <summary>Everything checkable about one authored room.</summary>
        public static Result CheckRoom(BpRoom room)
        {
            var r = new Result();
            if (room == null) { r.Error("No BpRoom given."); return r; }

            if (string.IsNullOrWhiteSpace(room.Id))   r.Error("Id is empty.");
            if (string.IsNullOrWhiteSpace(room.Name)) r.Error("Name is empty. It becomes the " +
                    "engine object's name, and the game's room lookup matches on that.");

            // The silent killers, checked here so they never reach the game.
            if (string.IsNullOrWhiteSpace(room.RotatorTarget))
                r.Error("RotatorTarget is empty. Opening a draft while standing in this room " +
                        "would softlock the game.");
            if (room.Pools == null || room.Pools.Length == 0)
                r.Error("No pools. The room would be registered but never drawn.");

            if (room.RoomCount > 1)
                r.Warn($"RoomCount is {room.RoomCount}, so this room takes that many slots in " +
                       "every pool it joins. Fine while testing, wrong for release - and it " +
                       "will skew any measurement you take of the draft pools.");

            // Shape vs rotator. Doors are counted from the markers, so this
            // catches a mismatch that is otherwise invisible until placement.
            var doors = room.GetComponentsInChildren<BpDoor>(true);
            var expected = ExpectedRotator(doors.Length);
            if (expected != null &&
                !string.Equals(expected, room.RotatorTarget, System.StringComparison.OrdinalIgnoreCase))
            {
                r.Warn($"{doors.Length} door(s) normally use '{expected}', but RotatorTarget is " +
                       $"'{room.RotatorTarget}'. The room may be offered where its doors cannot " +
                       "all connect. Two-door rooms are the ambiguous case: opposite doors are a " +
                       "Straight, adjacent doors a Corner.");
            }

            CheckWalkable(r, room);
            CheckMaterials(r, room);
            CheckPlayMaker(r, room);

            var doorDirs = new HashSet<string>();
            foreach (var d in doors)
            {
                if (!doorDirs.Add(d.DirectionCode))
                    r.Error($"Two doors both declare {d.Wall}. Each wall takes one door - the " +
                            "manifest would describe that side twice.");
            }

            if (doors.Length == 0)
            {
                // NOT a warning. A doorless room is the DEAD-END shape, which 47
                // of the game's 49 dead-end templates use: the entrance door
                // belongs to the neighbouring room, so this room owns an opening
                // and no door object. Said out loud because it is also what a
                // half-finished room looks like, and the author should be able to
                // tell which one they just exported.
                Debug.Log("[RoomTools] no door markers, so this exports as a DEAD END: " +
                          "wallSouth = Door (the opening), the other three Closed, and no " +
                          "door objects - the entrance door belongs to the neighbouring " +
                          "room, exactly as 47 of the game's 49 dead-end templates do. " +
                          "Pair it with 'Dead End Rotator' and DEADEND LIST.");
            }
            else if (!doorDirs.Contains("S"))
            {
                r.Warn("No south door. Every one of the game's 101 room templates has " +
                       "WallSouth = Door - rooms are authored facing south and rotated on " +
                       "placement. This may still work, but nothing in the game does it.");
            }

            // An asset that lives outside Assets/ cannot be put in the bundle, so
            // the manifest would name something that never ships. Silent at
            // runtime: the door just uses a placeholder.
            CheckShippable(r, room.Icon, "Icon");

            for (var i = 0; i < doors.Length; i++)
                CheckDoor(r, doors[i]);

            return r;
        }

        /// <summary>
        /// One door: its art children, its placement, and the rotation we ignore.
        /// </summary>
        private static void CheckDoor(Result r, BpDoor d)
        {
            // ART. The panel is the only required part - 33 stock doors have no
            // frame mesh at all, and a missing handle node is still created and
            // still tweened, just invisible.
            var panel = d.FindPart(BpDoor.PanelChild);
            if (panel == null)
            {
                // A WARNING, not an error. The API has a real placeholder path -
                // a correctly-hinged primitive slab - and blocking a room out
                // before its art exists is a legitimate stage. Erroring here
                // would make the onboarding room fail to export.
                r.Warn($"Door '{d.name}' has no child whose name starts with " +
                       $"'{BpDoor.PanelChild}', so it ships as a placeholder slab. Add a " +
                       "child with that name carrying your door mesh when you have one.");
            }
            else
            {
                CheckPart(r, d, panel, required: true);
            }

            var frame = d.FindPart(BpDoor.FrameChild);
            if (frame != null) CheckPart(r, d, frame, required: false);

            var handle = d.FindPart(BpDoor.HandleChild);
            if (handle != null) CheckPart(r, d, handle, required: false);

            // ROTATION IS DISCARDED, so say so. The side is declared on the
            // component and the runtime faces the door from that, so a marker
            // turned to point somewhere else looks meaningful in the scene and
            // changes nothing in the bundle. That is exactly the kind of silent
            // no-op this validation pass exists to prevent.
            if (Quaternion.Angle(d.transform.localRotation, Quaternion.identity) > 1f)
            {
                var euler = d.transform.localRotation.eulerAngles;
                r.Warn($"Door '{d.name}' is rotated ({euler.x:F0}, {euler.y:F0}, {euler.z:F0}) " +
                       "and that rotation is IGNORED. The wall is declared on the component - " +
                       $"{d.Wall} here - and the runtime faces the door from that. Only the " +
                       "marker's POSITION is read. Zero the rotation so the scene shows what " +
                       "ships.");
            }

            var lp = d.transform.localPosition;
            if (Mathf.Abs(lp.y) > 0.6f)
                r.Warn($"Door '{d.name}' sits at y={lp.y:F2}. Every stock door is at y=0.");

            var inset = Mathf.Max(Mathf.Abs(lp.x), Mathf.Abs(lp.z));
            if (inset > 5f)
                r.Warn($"Door '{d.name}' is {inset:F2} from centre, outside the 10x10 " +
                       "footprint - it lands in the neighbouring room.");
        }

        /// <summary>
        /// One art child: it needs a mesh, and that mesh and its material must be
        /// shippable project assets.
        /// </summary>
        private static void CheckPart(Result r, BpDoor d, Transform part, bool required)
        {
            var mf = part.GetComponent<MeshFilter>();
            var mr = part.GetComponent<MeshRenderer>();

            if (mf == null || mf.sharedMesh == null)
            {
                var msg = $"Door '{d.name}' child '{part.name}' has no mesh. The exporter reads " +
                          "the mesh off this object's MeshFilter.";
                if (required) r.Error(msg); else r.Warn(msg + " The node ships empty.");
                return;
            }

            CheckShippable(r, mf.sharedMesh, $"{d.name}/{part.name} mesh");

            if (mr != null && mr.sharedMaterial != null)
                CheckShippable(r, mr.sharedMaterial, $"{d.name}/{part.name} material");
        }

        /// <summary>
        /// CAN THE PLAYER STAND IN THIS ROOM?
        ///
        /// This replaced a generated floor. The API used to synthesise a slab
        /// from three manifest fields, which only ever helped a room with no
        /// contents and fought one that had its own - so the question was never
        /// "did we make a floor", it was "is there collision". This measures that
        /// directly.
        ///
        /// A grid of downward raycasts over the footprint, counting samples that
        /// land on a collider belonging to this room. Deliberately NOT a bounds
        /// union: two small colliders in opposite corners produce a union
        /// covering the whole room, which would pass a room that is almost
        /// entirely a hole.
        ///
        /// Door markers are excluded because they are stripped before the build.
        ///
        /// This queries the SCENE, so it needs the room to be a scene object -
        /// which it is, since export starts from the selection.
        /// </summary>
        private static void CheckWalkable(Result r, BpRoom room)
        {
            const int steps = 7;            // 49 samples over the footprint
            const float startHeight = 6f;   // above anything sane
            const float castLength = 12f;

            // PUSH TRANSFORMS INTO THE PHYSICS SCENE FIRST. Without this the
            // raycasts see colliders at whatever pose they were last synced at,
            // which for objects created this frame is their unscaled default.
            // Measured: a 10x10 floor built moments earlier reported 1 hit out of
            // 49 - exactly the one sample that falls inside an unscaled 1x1 box -
            // which reads as "this room has almost no floor" rather than as a
            // stale query. A check whose failure mode looks like a real finding
            // is worse than no check.
            Physics.SyncTransforms();

            var half = room.RoomSize * 0.5f;
            var stride = room.RoomSize / steps;
            var hits = 0;
            var total = 0;

            // Sample at cell CENTRES, so a point never lands exactly on the wall
            // line where a floor legitimately ends.
            for (var i = 0; i < steps; i++)
            {
                for (var j = 0; j < steps; j++)
                {
                    var x = -half + stride * (i + 0.5f);
                    var z = -half + stride * (j + 0.5f);
                    total++;

                    var origin = room.transform.TransformPoint(new Vector3(x, startHeight, z));
                    var all = Physics.RaycastAll(origin, -room.transform.up, castLength);

                    for (var k = 0; k < all.Length; k++)
                    {
                        var t = all[k].collider == null ? null : all[k].collider.transform;
                        if (t == null || !t.IsChildOf(room.transform)) continue;
                        if (t.GetComponentInParent<BpDoor>() != null) continue;  // stripped at export
                        hits++;
                        break;
                    }
                }
            }

            var pct = total == 0 ? 0f : 100f * hits / total;

            if (hits == 0)
            {
                r.Error("NOTHING TO STAND ON. No collider was found under any of the " +
                        $"{total} points sampled across the room's {room.RoomSize:F0}x" +
                        $"{room.RoomSize:F0} footprint, so the player falls straight through - " +
                        "and in this game that drops them into the next day, with nothing " +
                        "logged. Give your floor a collider (a MeshCollider on the floor mesh, " +
                        "or a box) and export again.");
            }
            else if (pct < 90f)
            {
                r.Warn($"Only {pct:F0}% of the footprint has collision ({hits}/{total} sample " +
                       "points). Holes may be deliberate - a pit, a stairwell - but a player " +
                       "who falls into one leaves the room entirely.");
            }
            else
            {
                Debug.Log($"[RoomTools] walkable: {pct:F0}% of the footprint has collision " +
                          $"({hits}/{total} samples).");
            }
        }

        /// <summary>
        /// Renderers with no material.
        ///
        /// A MeshRenderer exists to draw something; one with an empty slot cannot. There
        /// is no legitimate finished state for it - invisible geometry ships as a
        /// Collider with no renderer at all - so this is either work in progress or a
        /// mistake, and either way the author should hear it here rather than in game.
        ///
        /// It is a WARNING, not an error, because blocking a room out before its art
        /// exists is a real stage of the work - the same reasoning as the missing door
        /// panel above.
        ///
        /// Two things make it worth having rather than leaning on the runtime fallback:
        ///
        ///   - A bare renderer is INVISIBLE IN THE EDITOR. Unity draws nothing for an
        ///     empty material array, so an author can lose a floor or a bench from the
        ///     scene view and not know why. That is not hypothetical: this room's floor,
        ///     two pillars and bench were invisible for some time and read as the editor
        ///     wiping objects on reload.
        ///   - The runtime fallback only inspects slot 0, so a multi-material mesh with
        ///     a filled slot 0 and an empty slot 1 is skipped entirely and ships broken.
        ///     This walks EVERY slot, which makes it strictly stronger than the safety
        ///     net it backs up.
        /// </summary>
        private static void CheckMaterials(Result r, BpRoom room)
        {
            var bare = new List<string>();

            foreach (var mr in room.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = mr.sharedMaterials;
                if (mats == null || mats.Length == 0) { bare.Add(mr.name); continue; }

                for (var i = 0; i < mats.Length; i++)
                {
                    if (mats[i] != null) continue;
                    bare.Add(mats.Length == 1 ? mr.name : $"{mr.name} (slot {i})");
                    break;
                }
            }

            if (bare.Count == 0) return;

            r.Warn($"{bare.Count} renderer(s) have no material and will ship with the " +
                   $"fallback '{room.FallbackMaterial}': {string.Join(", ", bare.ToArray())}. " +
                   "They are also INVISIBLE in the editor - Unity draws nothing for an empty " +
                   "material slot - so a room can look emptier here than it is. The fallback " +
                   "is a game atlas chosen to look obviously wrong on unauthored UVs, which is " +
                   "what a fallback should do; assign a material if you meant these to be seen.");
        }

        /// <summary>
        /// The FSM and ArrayList entries.
        ///
        /// Every rule here catches something that would otherwise ship and fail
        /// SILENTLY or confusingly at load, which is the bar for a validation rule
        /// in this project - a mistake you can see in the editor does not need one.
        /// </summary>
        private static void CheckPlayMaker(Result r, BpRoom room)
        {
            if (room.Fsms != null)
                for (var i = 0; i < room.Fsms.Length; i++)
                {
                    var e = room.Fsms[i];
                    if (e.Document == null)
                    {
                        r.Error($"Fsms[{i}] has no document. An empty slot exports as a " +
                                "manifest entry naming nothing, and the room is refused at load.");
                        continue;
                    }
                    CheckShippable(r, e.Document, $"Fsms[{i}] document");
                    CheckTargetInRoom(r, room, e.Target, $"Fsms[{i}] ('{e.Document.name}')");
                }

            if (room.ArrayLists != null)
                for (var i = 0; i < room.ArrayLists.Length; i++)
                {
                    var e = room.ArrayLists[i];
                    if (e.Document == null)
                    {
                        r.Error($"ArrayLists[{i}] has no document.");
                        continue;
                    }
                    CheckShippable(r, e.Document, $"ArrayLists[{i}] document");
                    CheckTargetInRoom(r, room, e.Target, $"ArrayLists[{i}] ('{e.Document.name}')");
                }
        }

        /// <summary>
        /// A target must be the room root or something under it.
        ///
        /// Left unchecked, a stray target exports as an EMPTY path, which the
        /// loader reads as "the room root" - so the FSM would install, on the wrong
        /// object, with no error anywhere. Silently wrong beats loudly broken only
        /// in the wrong direction.
        /// </summary>
        private static void CheckTargetInRoom(Result r, BpRoom room, Transform target, string what)
        {
            if (target == null) return;                 // empty means the root, and that is legal

            var cur = target;
            var guard = 0;
            while (cur != null && cur != room.transform && guard < 64) { cur = cur.parent; guard++; }
            if (cur == room.transform) return;

            r.Error($"{what} targets '{target.name}', which is not inside this room. It would " +
                    "export as an empty path, which the loader reads as the room ROOT - so the " +
                    "FSM would install on the wrong object and nothing would report it.");
        }

        /// <summary>
        /// An assigned asset must live under Assets/ to be bundled. A scene
        /// object, or something from a read-only package, cannot ship.
        /// </summary>
        private static void CheckShippable(Result r, Object asset, string field)
        {
            if (asset == null) return;
            var path = UnityEditor.AssetDatabase.GetAssetPath(asset);
            if (!string.IsNullOrEmpty(path) && path.StartsWith("Assets/")) return;

            r.Error($"{field} references '{asset.name}', which is not a project asset under " +
                    "Assets/ and cannot be put in the bundle. The manifest would name it and " +
                    "the game would not find it - the door falls back to a placeholder with no " +
                    "error. Save it as an asset in this project first.");
        }

        /// <summary>
        /// Rotator implied by door COUNT. Two doors are genuinely ambiguous
        /// (straight vs corner), so this returns null there rather than guessing -
        /// a confident wrong answer would be worse than none.
        /// </summary>
        private static string ExpectedRotator(int doorCount)
        {
            switch (doorCount)
            {
                case 0: return "Dead End Rotator";
                case 3: return "T Rotator";
                case 4: return "4way Rotator";
            }
            return null;
        }
    }
}
