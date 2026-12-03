# 13. The unit history records what each combat rule changed

**Status:** Accepted
**Amended by:** ADR 0015

Play scripts need to follow a unit over a run and see why it changed, and the economy milestones build on that. The
engine keeps one unit history per run, after
[open-settlers ADR 0011](https://github.com/Bomret/open-settlers/blob/main/docs/adr/0011-the-engine-records-what-changed-and-why.md),
with three differences of shape. Every combat rule and every player order that changes a unit records a change. A
ship's own flight under its orders records none.

A change holds only the fields it changed, each with its old and new value. A unit's history opens with an entry
change that holds every field. Its cause names the root of its chain and the unit that acted, where one did. The root
is a player order or a rule acting on its own.

So the fields that only rules and orders change rebuild from the history at any tick. Position, velocity, and
orientation show only at each forced motion.

## Considered options

- **The whole state after the change** (open-settlers ADR 0011): a past state is one lookup, but every change copies
  every field. Here a change names what moved and nothing else, and a past state is rebuilt from the changes.
- **Only the roadmap's categories** (damage, capture, assimilation, forced motion, debris): regain, repair, and
  special energy would change units without a change, and a script could not trust a missing change as "no change".
- **A cause naming only the immediate trigger**: scripts would rebuild the chain from shooter to order themselves.
