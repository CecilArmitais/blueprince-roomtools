# Blue Prince Room Tools

Unity editor tooling for authoring custom [Blue Prince](https://store.steampowered.com/app/1569580/Blue_Prince/)
rooms and exporting them as AssetBundles for
[BluePrinceAPI](https://github.com/cecilarmitais/blueprince-api) to load.

> **This is published to be read, not to be supported.** It is a working tool the
> author uses, shared so the approach is inspectable. There is no release, no
> versioning promise, and no commitment to answer issues. It will break when the game
> updates.

## What it does

Author a room as an ordinary Unity prefab. Doors and contents are real objects placed
in the scene, and the exporter derives the manifest from their transforms — a door's
side from its world Y rotation, its position from where you put it — so no coordinate
is ever typed twice.

It also carries an editor for the game's PlayMaker FSM documents: a tree view over the
exported JSON that edits values, adds and removes states, transitions, events,
variables and actions, and **preserves every byte it did not touch**.

## Requirements

- Unity 6000.0
- A copy of Blue Prince
- [BluePrinceAPI](https://github.com/cecilarmitais/blueprince-api) installed in the
  game, if you want the action picker (see below)

## Setting up

Install through the Package Manager as a git URL, then:

1. The first time it loads it asks for your Blue Prince install folder. You can set
   it later from **Blue Prince Dev → S1 - Set Game Install Folder…**
2. Run **Blue Prince → Sync Tags and Layers from Game**. This is not optional
   tidiness: a GameObject stores its tag as an *index* into whatever project
   serialised it. If your tag table does not match the game's, objects you author
   arrive wearing a different tag — and the symptom usually appears on a neighbouring
   room rather than yours. Re-run it after any game update.

## The action catalogue is generated, not shipped

The FSM action picker offers 1749 PlayMaker action types with their fields. That data
is derived from PlayMaker, a commercial asset, so **this package does not contain it**.
BluePrinceAPI writes it into your own game install the first time you launch with the
plugin present — once per game build, about 350 ms — and this package reads it from
there.

Without it, everything else works and the action picker is simply unavailable; you can
still add an action by typing its type name. The inspector says so, with a button to
fix it.

PlayMaker's own tooltip text is never read, written, or redistributed at any point.
The help text in `FsmCatalogue/fsm-tooltips.json` is written from scratch.

## Licence

MIT — see [LICENSE.md](LICENSE.md), which also sets out what the grant does *not*
cover: Blue Prince is © Dogubomb, PlayMaker is © HutongGames, and neither is
distributed here.
