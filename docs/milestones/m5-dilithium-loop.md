# M5 Dilithium loop: scope

Goal and done condition: [roadmap, M5](../roadmap.md#m5-dilithium-loop). Marks: [Leads](AGENTS.md#leads).

## The loop

The loop of each of the four playable stock races, by definition name. Each name is checked against the
definitions of the reference install. The scope names definitions, keys, and the class labels and definition
names that a key holds. It holds no numeric value or text of the install other than those names: the engine
reads the values from the install at run time ([ADR 0001](../adr/0001-read-original-files-at-runtime.md)).

| Role | Federation | Klingon | Romulan | Borg | Keys |
|---|---|---|---|---|---|
| Starbase | `fbase` | `kbase` | `rbase` | `bbase` | `buildItem<N>` (no warship among them) |
| Mining station | `fmining` | `kmining` | `rmining` | `bmining` | `dilithiumTransferRate`, `freighterName` |
| Shipyard | `fyard` | `kyard` | `ryard` | `byard` | `buildItem<N>` (the Warship row's definition among them) |
| Freighter | `ffreight` | `kfreight` | `rfreight` | `bfreight` | `maxScrap`, through `freight.odf` |
| Warship | `fdestroy` | `kdestroy` | `rdestroy` | `bdestroy` | `dilithiumCost`, `crewCost`, `officerCost`, `buildTime` |

The dilithium moon is `mdmoon`, whose `classLabel` is `scrap`. `mmooninf` is the moon that never runs out: it
includes `mdmoon.odf` and sets `infinite`.

## Costs

M5 charges a build's dilithium and crew. These are the boundary of M5, not a recovered rule. Which store holds
a team's dilithium, and how a build draws its crew, are open questions that the investigation of M5 settles.

A build draws its crew from the crew pool of its team ([combat rules, "Crew pool"](../rules/combat-rules.md#crew-pool)).

The loop relies on these start values:

- **The crew pool's start.** The pool's stand-in start is 0, so the crew of a build comes from the starbase fill. Which milestone ends this stand-in is open.
- **A team's starting dilithium and its cap.** These are `cfgStartingDilithium` and `cfgMaxDilithium` of
  `RTS_CFG.h`, which `0x4453f0` reads. Both are tunables of the install, so the engine reads them from the
  install ([INV-0003](../invariants.md#inv-0003)). How the start value reaches a team, and which milestone
  settles it, is open.

## Stand-ins

The loop relies on these stand-ins. Each is stand-in behavior, never a stand-in value: the engine reads
`officerCost` and the tech tree from the install ([INV-0003](../invariants.md#inv-0003)), and M5 does not act
on them.

- **Officer cost not charged.** A build does not charge its `officerCost`. M7 ends this stand-in.
- **Tech prerequisites not enforced.** A build starts whatever the tech tree requires. M8 ends this stand-in.
- **The shipyard placed by the layout.** The layout places the shipyard instead of a construction ship
  building it. M6 ends this stand-in.
- **The stand-in interface.** Godot controls and mouse picks order the loop instead of the original's panels.
  The original's interface ends this stand-in, after the skirmish release.

## Leads

### Crew and dilithium

- `0x45f830`, the starbase fill of the crew pool, and the team record of `0x448f30`: known
  ([combat rules, "Crew pool"](../rules/combat-rules.md#crew-pool)).
- `0x4396a0`, `0x4396d0`, `0x439700`, and `0x439720`: the exported accessors that add to, set, read, and cap a
  team's dilithium. Each goes through the team record of `0x448f30`, and `0x4396a0` adds through `0x449340`. So
  the team record likely holds a team's dilithium. likely
- `0x439c60`: the exported accessor of the dilithium a freighter carries. It reads a field of the freighter's
  own object. likely
- `0x4453f0` reads the `RTS_CFG.h` keys `cfgStartingDilithium`, `cfgMaxDilithium`, and `cfgStartingCrew`
  beside the keys the index names for it. Where the start values reach the team record (`0x448d50` builds it)
  is open. guess

### Buildings and support ships (0x454970–0x45fb80)

- The ODF-keys readers `0x455080` and `0x4553a0` (`Freighter`), `0x455ec0` (`MiningStation`), `0x4561c0`
  (`ProducerClass`), `0x456cd0` (`Shipyard`), and `0x457010` (`Starbase`): the class anchors of the loop's
  units ([program index, "ODF keys"](../rules/program-index.md#odf-keys)). likely
- `0x4561c0` also reads a producer's numbered build items and its recrew rate, and the readers of the
  construction rig, the mining station, the research station, and the shipyard call it. It is likely the
  shared base of every unit that builds. likely
- `0x45c0c0`: reads or writes a producer's build queue, with the class in production, its finish time, and a
  recrew flag. Its callers include `0x45ef90`, which handles a ship docked at a shipyard and its rally point.
  guess
- `0x45acb0` names a mining input queue and `0x45ac60` an output queue. They are likely the freighters waiting
  to unload at a mining station and the units leaving a producer. guess
- `0x4581a0`: refers to a dilithium target and a station, has no direct caller, and is likely a virtual method
  of a freighter. It may be where a freighter picks the moon it mines and the station it unloads at. guess

### Starbase process (0x430710–0x436000)

- `0x431380` names the starbase process class. Its methods are the starbase's own process. guess
- `0x433b30`, the AI update, and `0x4353b0`, the swept-sphere test: known
  ([program index, "Unit AI: alert stance, targets, orders"](../rules/program-index.md#unit-ai-alert-stance-targets-orders)).

### Build control

- `0x4811c0`: the `ControlPanel` reader of `buildName` and `forceToNeutral`, inside the unexplored interface
  range 0x47ea90–0x4b0280. It also reads the build list definitions of the panel and their numbered build
  items. It is likely the build control of the original's interface. likely

### Open questions

- Where a team's dilithium is held, and whether the team record of `0x448f30` holds it.
- How a build draws its crew: at the start of the build, at its end, or over its time.
- How a freighter finds a moon and a station, and when it returns to unload.

## Guards on existing combat

An economy unit is a mining station, a shipyard, or a freighter. A dilithium moon or a construction ship that a
map places is not an economy unit. So `play/map-black-hole.play`, which runs on the stock map `borg4` with its
moons and construction ships ([maps, "borg4"](../maps.md#borg4)), has no economy unit.

M5 leaves existing combat as it is:

- Economy rules draw from the shared random source
  ([ADR 0010](../adr/0010-debris-draws-from-the-combat-worlds-random-source.md)) only where economy units exist.
  So the state dumps of every play script without an economy unit stay byte-identical. A play run of those
  scripts before and after M5 shows it, and checking it needs an install.
  [INV-0008](../invariants.md#inv-0008) makes that comparison meaningful.
- A build's crew cost applies only where a build happens. A combat-only map keeps its crew pool.
- New state-dump fields and new `expect` fields appear only where an economy unit exists
  (`README.md`, [Run a play script](../../README.md#run-a-play-script)).
- Each new stand-in control and pick is listed against `src/Viewer/UnitOrders.cs` and names its play-script
  step ([INV-0013](../invariants.md#inv-0013)): the order that sends a freighter to mine a moon, and the order
  that makes a shipyard build a warship.

## Uses

M5 uses the event store of M4 (a working name;
[open-settlers ADR 0011](https://github.com/Bomret/open-settlers/blob/main/docs/adr/0011-the-engine-records-what-changed-and-why.md)).
Its play scripts read the store's history to follow a freighter over several trips.
