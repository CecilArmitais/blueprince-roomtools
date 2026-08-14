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
            //
            // The "RotatorTarget is empty" error is GONE, not relaxed. It guarded a typed
            // string, where empty and misspelt were both reachable and both softlock the
            // game on the next draft. RotatorTarget is an enum now, so neither state can
            // be authored - the check has no failing input left to catch. The API's
            // validator still checks the manifest's string, which is where a hand-written
            // definition could still get it wrong.
            if (room.Pools == null || room.Pools.Length == 0)
                r.Error("No pools. The room would be registered but never drawn.");

            if (room.RoomCount > 1)
                r.Warn($"RoomCount is {room.RoomCount}, so this room takes that many slots in " +
                       "every pool it joins. Fine while testing, wrong for release - and it " +
                       "will skew any measurement you take of the draft pools.");

            // Shape vs rotator, counted from the AUTHORED doors under
            // _GAMEPLAY/_DOORS. This used to count marker components, which
            // were a separate declaration of the same fact - so a marker could say
            // three doors while the room had two, and nothing noticed until placement.
            var doorsRoot = room.transform.Find("_GAMEPLAY/_DOORS");
            var doors = new List<Transform>();
            if (doorsRoot != null)
                for (var i = 0; i < doorsRoot.childCount; i++) doors.Add(doorsRoot.GetChild(i));

            CheckWalkable(r, room);
            CheckMaterials(r, room);
            CheckPlayMaker(r, room);

            var doorDirs = new HashSet<string>();
            foreach (var d in doors)
            {
                var dir = DirectionOf(d, out var why);
                if (dir == null) { r.Error(why); continue; }
                if (!doorDirs.Add(dir))
                    r.Error($"Two doors both face {dir}. Each wall takes one door - the " +
                            "manifest would describe that side twice.");
            }

            // AFTER the direction loop, because the expectation now depends on WHICH
            // sides carry doors, not merely how many.
            var expected = ExpectedRotator(doorDirs);
            if (expected.HasValue && expected.Value != room.RotatorTarget)
            {
                var sideList = string.Join("+", new List<string>(doorDirs).ToArray());
                r.Warn($"doors on {sideList} normally use '{RoomRotators.NameOf(expected.Value)}', " +
                       $"but the rotator is '{RoomRotators.NameOf(room.RotatorTarget)}'. " +
                       "The room may be offered where its doors cannot " +
                       "all connect - the rotator decides which grid positions it is legal in, " +
                       "and the doors decide where you can actually walk.");
            }

            if (doors.Count == 0)
            {
                // NOT a warning. A doorless room is the DEAD-END shape, which 47
                // of the game's 49 dead-end templates use: the entrance door
                // belongs to the neighbouring room, so this room owns an opening
                // and no door object. Said out loud because it is also what a
                // half-finished room looks like, and the author should be able to
                // tell which one they just exported.
                Debug.Log("[RoomTools] no doors under _GAMEPLAY/_DOORS, so this exports as a DEAD END: " +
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
            CheckShippable(r, room.CardNorth, "North art");
            CheckShippable(r, room.CardSouth, "South art");
            CheckShippable(r, room.CardEast,  "East art");
            CheckShippable(r, room.CardWest,  "West art");

            for (var i = 0; i < doors.Count; i++)
                CheckDoor(r, doors[i], room);

            return r;
        }

        /// <summary>
        /// Which cardinal a door faces, by the GAME's rule.
        ///
        /// `Door Code`'s FSM reads GetRotation(space: World).yAngle and FloatCompares it
        /// against 180 / 270 / 0 / 90 at tolerance 30 for North / East / South / West.
        /// Deriving direction the same way means the manifest cannot disagree with what
        /// the door actually does once placed.
        ///
        /// Returns null and fills <paramref name="why"/> when the rotation is in one of
        /// the GAPS - 30-60, 120-150, 210-240, 300-330 - which match none of the four
        /// compares. That case is the reason this is an ERROR rather than a warning: the
        /// FSM falls through with nothing logged and the door serves no side at all,
        /// while looking perfectly normal in the scene. 45 degrees sits squarely in a
        /// gap, and 45 is what someone reaches for putting a door in a corner.
        /// </summary>
        private static string DirectionOf(Transform door, out string why)
        {
            why = null;
            var y = door.eulerAngles.y;
            while (y <    0f) y += 360f;
            while (y >= 360f) y -= 360f;

            if (y <  30f || y > 330f) return "S";
            if (y > 150f && y < 210f) return "N";
            if (y >  60f && y < 120f) return "W";
            if (y > 240f && y < 300f) return "E";

            why = $"Door '{door.name}' has a world Y rotation of {y:F1}, which is not within " +
                  "30 degrees of a cardinal. The game reads a door's side from this rotation " +
                  "alone - FloatCompare against 180 / 270 / 0 / 90, tolerance 30 - so a value " +
                  "in the gaps (30-60, 120-150, 210-240, 300-330) matches nothing and the door " +
                  "silently serves no side. Nothing is logged in game and it looks correct in " +
                  "the scene. Rotate it to face its wall: N=180, E=270, S=0, W=90.";
            return null;
        }

        /// <summary>
        /// One authored door: where it sits, and that it is level.
        ///
        /// The art checks that used to be here are gone with the door marker. They
        /// looked for children named Panel / Frame / Handle and warned that a door
        /// "ships as a placeholder slab" without them - describing the generated-door
        /// path the hierarchy collapse deleted. The result was three warnings on every
        /// export of a room whose doors had real meshes, art the exporter had already
        /// shipped correctly, because the check was looking one level up from where the
        /// art now lives. A warning that fires on correct rooms trains authors to ignore
        /// warnings, which costs more than the check ever gained.
        ///
        /// Nothing replaces them: an authored door's meshes are ordinary objects in the
        /// prefab, so the material check covers them like any other geometry, and their
        /// shippability is guaranteed by being in the dependency closure.
        /// </summary>
        private static void CheckDoor(Result r, Transform d, BpRoom room)
        {
            var lp = room.transform.InverseTransformPoint(d.position);

            if (Mathf.Abs(lp.y) > 0.6f)
                r.Warn($"Door '{d.name}' sits at y={lp.y:F2}. Every stock door is at y=0.");

            var inset = Mathf.Max(Mathf.Abs(lp.x), Mathf.Abs(lp.z));
            if (inset > room.RoomSize * 0.5f)
                r.Warn($"Door '{d.name}' is {inset:F2} from centre, outside the " +
                       $"{room.RoomSize:F0}x{room.RoomSize:F0} footprint - it lands in the " +
                       "neighbouring room.");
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
                   $"fallback '{BpRoom.FallbackMaterial}': {string.Join(", ", bare.ToArray())}. " +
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
            CheckFsmMarkers(r, room);
            CheckArrayListMarkers(r, room);
            CheckExternalTargets(r, room);

            // THE OLD ARRAY IS A TRIPWIRE, not a supported path.
            //
            // The field is kept ONLY so that a room authored before the rework fails loudly.
            // Deleting it would be worse: Unity matches serialised data by NAME, so the
            // entries would be dropped on load and the room would export with no FSMs at
            // all, no warning, and doors that silently do nothing.
            if (room.Fsms != null && room.Fsms.Length > 0)
                r.Error($"This room still carries {room.Fsms.Length} entr(ies) in the old " +
                        "`Fsms` array. FSMs are now components: add a `Blue Prince/FSM` to " +
                        "the object that should carry each one, and the parent becomes the " +
                        "target. Nothing migrates them automatically, and the old array is " +
                        "no longer exported - shipping half-converted would give you a room " +
                        "whose doors do nothing.");

            // The second tripwire, for the same reason as the first: the field is kept so
            // a room authored before the rework fails loudly rather than exporting without
            // its proxies and leaving every FSM that reads one to find nothing.
            if (room.ArrayLists != null && room.ArrayLists.Length > 0)
                r.Error($"This room still carries {room.ArrayLists.Length} entr(ies) in the " +
                        "old `ArrayLists` array. Array lists are now components: add a " +
                        "`Blue Prince/Array List` to the object that should carry each one. " +
                        "The document's contents move onto the component - a reference name, " +
                        "a type, and the entries - so there is no JSON file to keep.");
        }

        /// <summary>
        /// A target must be the room root or something under it.
        ///
        /// Left unchecked, a stray target exports as an EMPTY path, which the
        /// loader reads as "the room root" - so the FSM would install, on the wrong
        /// object, with no error anywhere. Silently wrong beats loudly broken only
        /// in the wrong direction.
        /// </summary>
        /// <summary>
        /// Every `BpFsm` under the room.
        ///
        /// There is no target to check - the parent IS the target, so the whole class of
        /// "points at something outside the room" cannot be expressed any more. What is
        /// left is the two ways a marker can be empty, and the one collision the design
        /// can produce.
        /// </summary>
        private static void CheckFsmMarkers(Result r, BpRoom room)
        {
            var markers = room.GetComponentsInChildren<BpFsm>(true);
            var namesPerObject = new Dictionary<Transform, List<string>>();

            foreach (var m in markers)
            {
                if (m == null) continue;
                var where = PathIn(room, m.transform);

                if (m.UseTemplate)
                {
                    if (string.IsNullOrWhiteSpace(m.TemplateName))
                        r.Error($"FSM on '{where}' uses a template but names none. It would " +
                                "export as a stub linking nothing, and the room is refused " +
                                "at load.");

                    // Same-named FSMs on ONE object are told apart only by attach order,
                    // which an author cannot see. Distinct names make the ordinal 0 and the
                    // question disappears - so this is an error with a one-word fix rather
                    // than a warning about something subtle.
                    List<string> seen;
                    if (!namesPerObject.TryGetValue(m.transform, out seen))
                        namesPerObject[m.transform] = seen = new List<string>();

                    var name = m.EffectiveName;
                    if (seen.Contains(name))
                        r.Error($"'{where}' has two FSMs both named '{name}'. References " +
                                "between FSMs resolve by name plus attach order, and attach " +
                                "order is not something you can see or set. Rename one.");
                    seen.Add(name);
                }
                else if (string.IsNullOrWhiteSpace(m.Json))
                {
                    r.Error($"FSM on '{where}' is set to supply a document but its JSON is " +
                            "empty. Either paste one, or tick Use Template.");
                }
            }
        }

        /// <summary>
        /// Every `BpArrayList` under the room.
        ///
        /// The name is the whole point of a proxy - an FSM addresses it by reference name
        /// and nothing else - so an empty one is refused. Entries are checked here rather
        /// than at load because a literal that will not parse is an authoring mistake with
        /// an obvious fix, and finding out at load costs a deploy.
        ///
        /// AN EMPTY LIST IS NOT AN ERROR. 199 of this game's 746 proxies carry no prefill
        /// at all; they exist to be filled while the game runs.
        /// </summary>
        private static void CheckArrayListMarkers(Result r, BpRoom room)
        {
            var markers = room.GetComponentsInChildren<BpArrayList>(true);
            var namesPerObject = new Dictionary<Transform, List<string>>();

            foreach (var m in markers)
            {
                if (m == null) continue;
                var where = PathIn(room, m.transform);

                if (string.IsNullOrWhiteSpace(m.ReferenceName))
                {
                    r.Error($"Array list on '{where}' has no reference name. FSMs address a " +
                            "proxy by that name and by nothing else, so one without it can " +
                            "never be found - and nothing reports it at runtime.");
                    continue;
                }

                // Two proxies sharing a name on one object is ambiguous in exactly the way
                // the loader cannot resolve: it destroys a same-named proxy before adding,
                // so the second would silently replace the first.
                List<string> seen;
                if (!namesPerObject.TryGetValue(m.transform, out seen))
                    namesPerObject[m.transform] = seen = new List<string>();
                if (seen.Contains(m.ReferenceName))
                    r.Error($"'{where}' has two array lists both named '{m.ReferenceName}'. " +
                            "The loader replaces a same-named proxy rather than adding a " +
                            "second, so one of them would silently vanish.");
                seen.Add(m.ReferenceName);

                if (m.Items == null) continue;
                var reference = BpArrayList.IsReferenceType(m.Type);
                var arity = BpArrayList.Arity(m.Type);

                for (var i = 0; i < m.Items.Length; i++)
                {
                    var raw = (m.Items[i] ?? "").Trim();
                    if (raw.Length == 0)
                    {
                        r.Error($"'{where}' ({m.ReferenceName}) entry {i} is empty.");
                        continue;
                    }
                    if (reference) { CheckRefEncoding(r, where, m, i, raw); continue; }

                    if (m.Type == BpArrayListType.String) continue;      // anything goes
                    if (m.Type == BpArrayListType.Bool)
                    {
                        var t = raw.ToLowerInvariant();
                        if (t != "true" && t != "false")
                            r.Error($"'{where}' ({m.ReferenceName}) entry {i} is '{raw}'; a Bool " +
                                    "list takes true or false.");
                        continue;
                    }

                    var parts = arity == 0 ? new[] { raw } : raw.Split(',');
                    if (arity > 0 && parts.Length != arity)
                    {
                        r.Error($"'{where}' ({m.ReferenceName}) entry {i} has {parts.Length} " +
                                $"number(s); {m.Type} needs {arity}, comma separated.");
                        continue;
                    }
                    foreach (var part in parts)
                    {
                        float f;
                        if (!float.TryParse(part.Trim(), System.Globalization.NumberStyles.Float,
                                            System.Globalization.CultureInfo.InvariantCulture, out f))
                            r.Error($"'{where}' ({m.ReferenceName}) entry {i} contains " +
                                    $"'{part.Trim()}', which is not a number.");
                    }
                }
            }
        }

        /// <summary>
        /// A reference entry has to carry a scheme the loader knows. This checks the PREFIX
        /// only - whether the thing exists is a runtime question, and the loader answers it
        /// by name rather than guessing.
        /// </summary>
        private static void CheckRefEncoding(Result r, string where, BpArrayList m, int i, string raw)
        {
            if (raw == "owner") return;
            var schemes = new[] { "pool:", "asset:", "uobj:" };
            foreach (var s in schemes) if (raw.StartsWith(s)) return;

            r.Error($"'{where}' ({m.ReferenceName}) entry {i} is '{raw}', which names no " +
                    $"scheme. A {m.Type} list holds references, so each entry must be " +
                    "'owner', or start with 'pool:', 'asset:' or 'uobj:'. A pooled " +
                    "item looks like 'pool:Pickup/BASEMENT KEY'.");
        }

        /// <summary>
        /// Every `BpExternalTarget`.
        ///
        /// This is the one marker that points OUT of the room, so its mistakes are the ones
        /// worth catching hardest - a bad reference here does not break a room, it either
        /// refuses the whole load or installs an FSM onto the wrong game object.
        ///
        /// What CANNOT be checked here, and deliberately: whether the reference resolves.
        /// This project has no idea what the game contains, and a check against a stale
        /// catalogue would be worse than none. The loader checks the real thing and refuses
        /// by name.
        /// </summary>
        private static void CheckExternalTargets(Result r, BpRoom room)
        {
            var markers = room.GetComponentsInChildren<BpExternalTarget>(true);

            foreach (var m in markers)
            {
                if (m == null) continue;
                var where = PathIn(room, m.transform);

                if (string.IsNullOrWhiteSpace(m.Reference))
                {
                    r.Error($"External target on '{where}' names nothing. Give it a reference, " +
                            "or remove the component - as it stands the objects on it would " +
                            "install into the room itself, which is not what it says.");
                    continue;
                }

                if (!BpExternalTarget.LooksExternal(m.Reference))
                {
                    r.Error($"External target on '{where}' is '{m.Reference.Trim()}', which names " +
                            "no scheme. It must start with 'asset:', 'pool:' or 'uobj:' - a bare " +
                            "path would be read as somewhere INSIDE this room, which is exactly " +
                            "the confusion the prefixes prevent.");
                    continue;
                }

                // A marker with nothing on it does nothing. Not an error - an author may be
                // part way through - but silence here is how you ship a room that quietly
                // does none of what you meant.
                var fsms = m.GetComponents<BpFsm>();
                var lists = m.GetComponents<BpArrayList>();
                if (fsms.Length == 0 && lists.Length == 0)
                    r.Warn($"External target on '{where}' points at '{m.Reference.Trim()}' but " +
                           "carries no FSM and no array list, so it does nothing.");

                // BELOW an external target is refused rather than guessed at. The game owns
                // that object's children and can change them between versions, so a path
                // under it is not something this format can honestly express.
                var below = m.GetComponentsInChildren<BpFsm>(true);
                var belowLists = m.GetComponentsInChildren<BpArrayList>(true);
                var strays = 0;
                foreach (var f in below) if (f != null && f.transform != m.transform) strays++;
                foreach (var l in belowLists) if (l != null && l.transform != m.transform) strays++;

                if (strays > 0)
                    r.Error($"'{where}' is an external target, and {strays} marker(s) sit BELOW " +
                            "it rather than on it. A path underneath an object the room does not " +
                            "own cannot be expressed - the game decides that hierarchy. Move them " +
                            "onto this object, or give the child its own external target.");
            }
        }

        /// <summary>Slash path from the room root, for a message an author can act on.</summary>
        private static string PathIn(BpRoom room, Transform t)
        {
            if (t == null) return "<null>";
            if (t == room.transform) return "the room root";
            var path = t.name;
            var p = t.parent;
            var guard = 0;
            while (p != null && p != room.transform && guard < 32) { path = p.name + "/" + path; p = p.parent; guard++; }
            return path;
        }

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

            // Assets/ ONLY, and `Packages/` is the case worth naming.
            //
            // Relaxing this to accept package assets was tried and REVERTED after
            // measuring: a room whose door FSM documents came from this package exported
            // "successfully" and the built bundle contained only the temp prefab and its
            // manifest. RoomExporter.CollectAsset drops anything outside Assets/ before
            // the build list is assembled, so the manifest named three documents the
            // bundle did not carry - exactly the silent failure this check exists to
            // stop, and it took reading the bundle manifest to see it.
            //
            // That is why `Create Room` COPIES its door templates into the project rather
            // than referencing them in place. A room's content belongs to the project
            // that ships it.
            if (!string.IsNullOrEmpty(path) && path.StartsWith("Assets/")) return;

            r.Error($"{field} references '{asset.name}' at '{path}', which is not under " +
                    "Assets/ and so is dropped before the bundle is built. The manifest " +
                    "would name it and the game would not find it - no error at runtime, the " +
                    "door simply never opens. Copy it into this project and reference the copy.");
        }

        /// <summary>
        /// Rotator implied by the doors' SIDES, not just their count.
        ///
        /// This used to take a count alone and return null for two doors, because
        /// straight-vs-corner is genuinely ambiguous from a count. It is not ambiguous
        /// from the sides: two OPPOSITE doors are a straight, two ADJACENT doors are a
        /// corner. Measured over 103 stock prefabs - straight is N+S 12/15, corner is
        /// S+W 24/26 - so the two-door case now gets a real answer instead of silence,
        /// and the case an author is most likely to get wrong is the one that was
        /// unchecked.
        /// </summary>
        private static RoomRotator? ExpectedRotator(ICollection<string> sides)
        {
            switch (sides.Count)
            {
                case 0: return RoomRotator.DeadEnd;
                case 3: return RoomRotator.T;
                case 4: return RoomRotator.FourWay;
                case 2:
                    var opposite = (sides.Contains("N") && sides.Contains("S"))
                                || (sides.Contains("E") && sides.Contains("W"));
                    return opposite ? RoomRotator.Straight : RoomRotator.Corner;
            }
            // One door is a shape the game does not use: 1-door rooms exist only as
            // one-off exceptions. No expectation worth asserting.
            return null;
        }
    }
}
