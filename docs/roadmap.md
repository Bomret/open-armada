# Milestone roadmap

This roadmap orders the work of Open Armada toward the [skirmish release](../CONTEXT.md#roadmap). The
milestones M1 to M11 and the parallel track M3b lead to that release. The original's interface and the campaign
missions follow it.

## How the roadmap works

After the asset layer, the map sandbox, and combat, the game grows one playable loop at a time, and the
economy comes first ([ADR 0012](adr/0012-milestones-grow-by-playable-loop-economy-first.md)). Each
[milestone](../CONTEXT.md#roadmap) ends in a mode that a person can run and check by hand. A minimal stand-in
interface of Godot controls and mouse picks issues the orders of each loop, and play scripts drive it
([ADR 0006](adr/0006-play-runs-drive-the-sandbox-through-its-input.md)). The stand-in interface reads none of
the original's panels.

The project plans each milestone as its own feature, with its own `/superdev:plan` interview and its own
feature label. The roadmap has no dates. Its one record of progress is the list of finished milestones under
[Done milestones](#done-milestones), which holds M1 to M3 and carries no other status. The milestones M4 to
M11 form a sequence, and the next milestone is the first of them that is not done. The pull requests and the
issue tracker show the progress of each milestone.

M3b is a parallel track beside that sequence. Its family plans run beside M4 to M9, one family at a time, and a
family plan never runs ahead of the next milestone's plan.

Housekeeping plans, such as tests, code style, and hygiene, run between the milestones of M4 to M11. A
housekeeping plan never runs ahead of the next milestone's plan.

Every milestone covers the four playable stock races: Federation, Klingon, Romulan, and Borg. The other
races of `races.odf` follow with the campaign missions.

Emulator reference values
([open-settlers ADR 0008](https://github.com/Bomret/open-settlers/blob/main/docs/adr/0008-reference-values-come-from-emulating-the-original.md))
attach to the first milestone whose rule yields values that a misreading of the program could fake. The plan
of that milestone names the need.

Open Settlers is the sister project whose roadmap this one follows. Its decisions are cited as
"open-settlers ADR NNNN" with a link. Open Armada's own ADRs of the same numbers record other decisions, for
example [ADR 0008](adr/0008-ships-without-thrust-coast.md) and
[ADR 0011](adr/0011-ships-fly-by-the-games-flight-model.md).

The roadmap rests on these recorded decisions and invariants:

- Decisions: [ADR 0001](adr/0001-read-original-files-at-runtime.md),
  [ADR 0004](adr/0004-combat-follows-rules-recovered-from-the-game.md),
  [ADR 0006](adr/0006-play-runs-drive-the-sandbox-through-its-input.md), and
  [ADR 0012](adr/0012-milestones-grow-by-playable-loop-economy-first.md).
- Invariants: [INV-0001](invariants.md#inv-0001), [INV-0003](invariants.md#inv-0003),
  [INV-0008](invariants.md#inv-0008), and [INV-0013](invariants.md#inv-0013).

Each of M3b and M4 to M11 states its goal and these parts:

- **Runnable mode:** what a person can run at the end of the milestone.
- **Done when:** the observable outcome that ends the milestone, and whether checking it needs an install.
- **Depends on:** the earlier milestones it builds on.
- **Investigate:** the parts of `Armada.exe` where the milestone's investigation starts, cited by the
  ranges and anchors of the [program index](rules/program-index.md), "Unexplored". A milestone with a
  [scope file](milestones/AGENTS.md) links it here.

## Done milestones

### M1 Assets

M1 reads the files of an install through the engine's own readers.

- **Runnable mode:** the asset browser and the headless asset check (`README.md`,
  [Run the asset browser](../README.md#run-the-asset-browser) and
  [Check an install](../README.md#check-an-install)).

### M2 Map sandbox

M2 opens a map or a layout as a live 3D scene.

- **Runnable mode:** the map sandbox on a map or a layout (`README.md`,
  [Run the map sandbox](../README.md#run-the-map-sandbox) and [Open a layout](../README.md#open-a-layout)).

### M3 Combat

M3 runs the combat rules in the map sandbox: attack, damage, capture, assimilation, and forced motion
([combat rules](rules/combat-rules.md)). Of the special weapons it runs two Borg ones, the Holding Beam and the
Auto-Assimilator, with the forced motion of the Holding Beam's hold. The other special weapons are M3b's.

- **Runnable mode:** the map sandbox with combat, and play runs that drive it
  (`README.md`, [Run a play script](../README.md#run-a-play-script)).

## Milestones to the skirmish release

### M3b Special weapons

M3b runs the special weapons of the four playable races that M3 leaves out. It runs beside M4 to M9 as a parallel
track. Each special-weapon family is investigated in `Armada.exe` first and then planned as its own feature
([ADR 0004](adr/0004-combat-follows-rules-recovered-from-the-game.md)), one family at a time. Until its family
lands, the map sandbox leaves a special weapon out of its unit's weapons and reports it.

- **Runnable mode:** the map sandbox with combat, where a unit runs each special weapon of a built family.
- **Done when:** every special weapon in the scope file's list without an M3, M5, or M9 mark runs in the map
  sandbox by its recovered rule, and the sandbox reports none of them as left out. Checking the play runs needs an
  install.
- **Depends on:** M3.
- **Investigate:** the specials 0x4d9010–0x4e9350, the timed effects 0x55ef00–0x5648b0, and the firing routine
  0x509bd0. Scope: [M3b scope](milestones/m3b-special-weapons.md), which the next family's plan starts from.

### M4 Event store

M4 records every change that a combat rule makes to a unit in one store: damage, capture, assimilation,
forced motion, and debris. A play script reads a unit's history from that store.

The names "event store" and "thing identifier" are working names, after
[open-settlers ADR 0011](https://github.com/Bomret/open-settlers/blob/main/docs/adr/0011-the-engine-records-what-changed-and-why.md).
The plan of M4 settles them against the glossary, where "event" is an _Avoid_ word of
[Log entry](../CONTEXT.md#tools) and the unit term is [Unit](../CONTEXT.md#game-data).

A thing identifier addresses a unit that is created during a run. Such a unit has no layout label and no
map order to be named by (`README.md`, [Run a play script](../README.md#run-a-play-script)). `select <layout
name>` and every other step of the existing play scripts that names a unit by its layout name keep working.

- **Runnable mode:** the map sandbox with combat, and play runs that read a unit's history.
- **Done when:** a play script reads a unit's history in the combat sandbox. Every checked-in play script
  writes byte-identical state dumps before and after M4. A play run of each script before and after the
  change shows it, and [INV-0008](invariants.md#inv-0008) makes that comparison meaningful. Checking this
  outcome needs an install.
- **Depends on:** M3.
- **Investigate:** none. The store is owned by the engine. M4 lands on `main` before any economy rule.

### M5 Dilithium loop

M5 adds the smallest economy loop that reaches combat. A layout places a starbase, a mining station, a
shipyard, and a dilithium moon. A freighter mines the moon into the mining station. The shipyard spends the
team's dilithium and crew on a warship, and the existing combat runs that warship.

No stock starbase builds a warship. The `buildItem<N>` keys of `fbase`, `kbase`, `rbase`, and `bbase` list
only the race's construction ship, its freighter, and the officer upgrades. So the layout places the
shipyard, and construction is a later milestone.

- **Runnable mode:** the map sandbox on a layout with the loop's units, with stand-in controls that order a
  freighter to mine and a shipyard to build.
- **Done when:** a play script follows a freighter over several trips between the moon and the mining
  station through the store of M4. The team's dilithium grows from the freighter's deliveries. The shipyard
  builds a warship that costs the team its dilithium and crew, and the warship fights under the existing
  combat rules. The rule tests need no install. Checking the play run needs an install.
- **Depends on:** M4.
- **Investigate:** the buildings and support ships 0x454970–0x45fb80, the starbase process
  0x430710–0x436000, and the scrap of the map objects 0x44afc0–0x4548d0. Scope:
  [M5 scope](milestones/m5-dilithium-loop.md). The freighter's mining beam, a special weapon, is M5's; the
  [M3b scope](milestones/m3b-special-weapons.md) lists it and its lead.

### M6 Construction

M6 adds construction. Construction ships build mining stations and shipyards, and a game starts from a
race's stock starting units.

- **Runnable mode:** a game on a map that starts each team from its race's stock starting units, where a
  person orders a construction ship to build a mining station and a shipyard.
- **Done when:** a construction ship builds a mining station and a shipyard at points a person picked, and
  both then run the loop of M5. Checking the game needs an install.
- **Depends on:** M5.
- **Investigate:** the construction rigs of 0x454970–0x45fb80, the worker bees of 0x50c950–0x51e000, and
  the `StartLocations` reader 0x4c0a50.

### M7 Officers and crew

M7 adds officers. A build charges its officer cost, and a team gains officers and crew by the game's rules.

- **Runnable mode:** the game of M6, with the officers of each team in the state dump.
- **Done when:** a build charges its officer cost, and the team's officers and crew grow, each by the
  recovered rule. Checking the game needs an install.
- **Depends on:** M6.
- **Investigate:** the officers of the ship code 0x462d80–0x469a40, the `Starbase` reader 0x457010, and the
  `UpgradeClass` reader 0x46c370.

### M8 Tech tree and research

M8 enforces the tech tree that the install defines, and adds research.

- **Runnable mode:** the game of M7, where a person orders a research station to research.
- **Done when:** a build whose prerequisite is missing does not start, and a researched upgrade changes the
  units it applies to. Checking the game needs an install.
- **Depends on:** M7.
- **Investigate:** the tech tree of 0x446d70–0x44a7e0, the research of 0x454970–0x45fb80, and the readers
  0x4408b0 (`techlvl_odf`), 0x456580 (`ResearchPodClass`), and 0x456770 (`ResearchStationClass`).

### M9 Fog of war

M9 hides from each team what its units do not see.

- **Runnable mode:** the game of M8, shown as one team sees it.
- **Done when:** a unit outside the sight of every unit of the viewing team is hidden, and it shows once a
  unit of that team sees it. Checking the game needs an install.
- **Depends on:** M8.
- **Investigate:** the fog of war, shroud, cloak fog, and scan grid of 0x446d70–0x44a7e0, and the cloaking
  of 0x462d80–0x469a40. Cloaking and cloak detection, special weapons of the four races, are M9's; the
  [M3b scope](milestones/m3b-special-weapons.md) lists them and their leads.

### M10 AI team

M10 adds an [AI team](../CONTEXT.md#combat) that builds, expands, and attacks.

- **Runnable mode:** a game in which an AI team plays one team.
- **Done when:** the AI team builds mining stations and shipyards, mines dilithium, builds warships, and
  attacks the units of the person's team. Checking the game needs an install.
- **Depends on:** M9 and M3b.
- **Investigate:** the strategic AI 0x401570–0x4233b0 and the starbase AI 0x430710–0x436000.

### M11 Skirmish release

M11 completes the [skirmish release](../CONTEXT.md#roadmap).

- **Runnable mode:** a skirmish started from the command line, which names the map, the person's race, and
  the AI team's race, on the stand-in interface.
- **Done when:** a person starts a skirmish on a stock multiplayer map from the command line and plays it to
  a win or a loss. Checking the game needs an install.
- **Depends on:** M10.
- **Investigate:** the game events of 0x43d160–0x4434d0.

## After the release

The roadmap plans this work after the skirmish release:

- **The original's interface:** the original's panels and shell menus in place of the stand-in interface.
  Depends on M11.
- **The campaign missions:** the original's missions. Depends on M11 and the original's interface.

## Non-goals

The roadmap excludes these goals:

- **Deferred:** network multiplayer. No milestone plans it until the skirmish release and the campaign
  missions stand.
- **Deferred:** layered libraries with paired test projects
  ([open-settlers ADR 0017](https://github.com/Bomret/open-settlers/blob/main/docs/adr/0017-install-data-enters-through-import-ports.md),
  [open-settlers ADR 0019](https://github.com/Bomret/open-settlers/blob/main/docs/adr/0019-each-library-pairs-with-its-own-tests-and-publishes-its-api.md)),
  until the simulation outgrows the single project.
- **Deferred:** focused tests by mapping, repository guard tests, code style in the build, and the hygiene
  batch. Each is its own small plan between milestones.
- **Excluded:** dates.
