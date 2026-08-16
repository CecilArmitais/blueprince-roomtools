#!/usr/bin/env python3
"""
Derive the shipped fsm-catalogue.json from the local reference dump.

    python derive-catalogue.py C:/Temp/fsm-catalogue-reference.json

WHY THIS IS A SCRIPT AND NOT A MANUAL STEP
------------------------------------------
The reference dump carries `sourceTooltip` — PlayMaker's own tooltip prose, which
is HutongGames' content and must never be committed or shipped. The shipped
catalogue carries `tooltip`, which is OURS, paraphrased, hand-written, and
expensive. A re-harvest regenerates the first and would destroy the second if it
simply overwrote.

So this script MERGES: every non-empty `tooltip` in the existing shipped file is
carried forward by (actionType, fieldName), and the script REFUSES TO WRITE if
even one of them has nowhere to land. A field that vanished from the library is a
real event worth a human looking at it, not something to absorb silently.

Category names ARE kept. They are metadata on HutongGames' types describing
HutongGames' actions — the same footing as the type names, which we cannot avoid
using either. That is a different thing from their tooltip prose.
"""

import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SHIPPED = os.path.join(HERE, "fsm-catalogue.json")
OVERRIDES = os.path.join(HERE, "catalogue-overrides.json")

NOTE = ("Editor-only authoring data. NEVER shipped in a bundle: the game already owns "
        "these templates and action types, so this exists only to drive the inspector. "
        "The type list is enumerated from the loaded assemblies, NOT from usage - `uses` "
        "is an ordering signal and 0 is normal and meaningful. Tooltips are OURS and "
        "hand-written; regenerate only through derive-catalogue.py, which merges them "
        "forward and refuses to write if any would be lost.")


def load(path):
    with open(path, encoding="utf-8") as fh:
        return json.load(fh)


def tooltips_of(catalogue):
    """(actionType, fieldName) -> tooltip, for every non-empty one."""
    out = {}
    for action, body in catalogue.get("actions", {}).items():
        for field in body.get("fields", []):
            tip = field.get("tooltip") or ""
            if tip:
                out[(action, field["name"])] = tip
    return out


def main():
    if len(sys.argv) != 2:
        print(__doc__)
        return 2

    dump = load(sys.argv[1])
    old = load(SHIPPED) if os.path.exists(SHIPPED) else {"actions": {}}

    # Hand-authored category assignments. Keys starting with "_" are commentary,
    # so the file can explain each group where the rows are rather than elsewhere.
    overrides, deprecated = {}, {}
    if os.path.exists(OVERRIDES):
        raw = load(OVERRIDES)
        overrides = {k: v for k, v in raw.get("categories", {}).items()
                     if not k.startswith("_")}
        deprecated = {k: v for k, v in raw.get("deprecated", {}).items()
                      if not k.startswith("_")}

    carried = tooltips_of(old)
    landed, lost = 0, []
    applied, replaced, stale = 0, [], []
    contradicted = []

    actions = {}
    for name, body in dump.get("actions", {}).items():
        entry = {"uses": body.get("uses", 0)}
        if "category" in body:
            entry["category"] = body["category"]
        if name in overrides:
            # Replacing a harvested category is allowed but is worth seeing: it
            # means we disagreed with PlayMaker rather than merely filled a gap.
            if "category" in entry and entry["category"] != overrides[name]:
                replaced.append((name, entry["category"], overrides[name]))
            entry["category"] = overrides[name]
            applied += 1

        # OURS, and deliberately a different key from `obsolete`. That one is
        # PlayMaker's [Obsolete] attribute, harvested; this is our judgement, and
        # conflating them would let our opinion masquerade as the vendor's.
        if name in deprecated:
            entry["deprecated"] = deprecated[name]
            if body.get("uses", 0) > 0:
                contradicted.append((name, body["uses"]))
        if body.get("obsolete"):
            entry["obsolete"] = True

        fields = []
        for f in body.get("fields", []):
            g = {k: v for k, v in f.items() if k != "sourceTooltip"}
            tip = carried.get((name, f["name"]))
            if tip:
                g["tooltip"] = tip
                landed += 1
            else:
                g["tooltip"] = g.get("tooltip", "") or ""
            fields.append(g)
        entry["fields"] = fields
        actions[name] = entry

    # An override naming an action that no longer exists is a row someone has to
    # delete. Reported, not fatal: unlike a tooltip it costs nothing but clutter,
    # and refusing to write over it would block every later harvest.
    stale = sorted(set(k for k in overrides if k not in actions)
                   | set(k for k in deprecated if k not in actions))

    # Refuse rather than lose. A tooltip with nowhere to land means the field or
    # the action disappeared from the library, which a human should see.
    have = {(a, f["name"]) for a, b in actions.items() for f in b["fields"]}
    lost = sorted(k for k in carried if k not in have)
    if lost:
        print("REFUSING TO WRITE - %d hand-written tooltip(s) have nowhere to land:"
              % len(lost))
        for a, f in lost[:20]:
            print("    %s . %s" % (a, f))
        if len(lost) > 20:
            print("    ... and %d more" % (len(lost) - 20))
        print("\nThe action or field left the library. Resolve by hand, then re-run.")
        return 1

    out = {"_note": NOTE,
           "templates": dump.get("templates", []),
           "actions": actions}

    old_actions = set(old.get("actions", {}))
    new_actions = set(actions)
    added = new_actions - old_actions
    removed = old_actions - new_actions

    with open(SHIPPED, "w", encoding="utf-8") as fh:
        json.dump(out, fh, indent=1, ensure_ascii=False)
        fh.write("\n")

    used = sum(1 for b in actions.values() if b["uses"] > 0)
    cats = {b["category"].split("/")[0] for b in actions.values() if "category" in b}
    print("wrote %s" % SHIPPED)
    print("  actions      %d  (was %d: +%d, -%d)"
          % (len(actions), len(old_actions), len(added), len(removed)))
    print("  used in-game %d,  never used %d" % (used, len(actions) - used))
    print("  fields       %d" % sum(len(b["fields"]) for b in actions.values()))
    print("  categories   %d top-level, %d uncategorised action(s)"
          % (len(cats), sum(1 for b in actions.values() if "category" not in b)))
    print("  overrides    %d of %d applied" % (applied, len(overrides)))
    print("  deprecated   %d marked (ours; %d carry PlayMaker's [Obsolete])"
          % (sum(1 for b in actions.values() if "deprecated" in b),
             sum(1 for b in actions.values() if b.get("obsolete"))))
    for name, was, now in replaced:
        print("      REPLACED %s: %s -> %s" % (name, was, now))
    for name in stale:
        print("      STALE ROW - no such action, override ignored: %s" % name)
    # Every deprecation here rests on "no call sites". A harvest that finds one is
    # the evidence against, and it must not pass silently.
    for name, uses in contradicted:
        print("      CONTRADICTED - marked deprecated but used %d time(s): %s"
              % (uses, name))
    print("  obsolete     %d (%d of them used in-game, so still pickable)"
          % (sum(1 for b in actions.values() if b.get("obsolete")),
             sum(1 for b in actions.values() if b.get("obsolete") and b["uses"] > 0)))
    print("  tooltips     %d carried forward, 0 lost" % landed)
    if removed:
        print("  REMOVED: %s" % ", ".join(sorted(removed)[:8]))
    return 0


if __name__ == "__main__":
    sys.exit(main())
