# 12. Milestones grow by playable loop, economy first

**Status:** Accepted

The roadmap (`docs/roadmap.md`) orders the game work in milestones toward the skirmish release. After the asset
layer, the map sandbox, and combat, the game grows one playable loop at a time, and the economy comes first. An event
store milestone precedes the first economy loop, so that play scripts can follow a freighter over several trips. The
first economy loop is the smallest one that reaches combat: a freighter mines a dilithium moon into a mining
station, and a shipyard spends the team's dilithium on a warship that the existing combat runs. No stock starbase
builds a warship, so the loop's layout places the shipyard; construction is a later milestone. Each milestone ends
in a mode a person can run and check by hand, through a minimal stand-in interface that play scripts drive
(ADR 0006), and housekeeping plans run between milestones, never ahead of the next milestone's plan.

The approach follows [open-settlers ADR 0002](https://github.com/Bomret/open-settlers/blob/main/docs/adr/0002-milestones-grow-by-playable-loop.md),
whose milestones grow the same way from the same scaffold.

## Considered options

- Infrastructure first: port every open-settlers tool before the next game feature. It is the drift into
  hardening that the roadmap exists to stop.
- An AI team first, with set fleets on the combat sandbox: a strategic AI without an economy has nothing to decide.
  The AI team is a later milestone.
- The original's own interface piece in every milestone, recovered from `Armada.exe` and the install's interface
  data: it adds an interface investigation to every milestone. The stand-in interface carries the loops, and the
  original's panels follow the skirmish release.
