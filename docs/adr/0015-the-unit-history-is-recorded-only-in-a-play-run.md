# 15. The unit history is recorded only in a play run

**Status:** Accepted
**Amends:** ADR 0013

Only a play run reads the unit history, and a play run ends with its script, so its history is bounded. A combat world
records its history only when its creator asks for it, and the viewer asks only in a play run. In free play the
combat world keeps no history, and every combat rule runs as it would with one.

## Considered options

- **Always on** (ADR 0013 as written): free play grows the history without bound, about 7 million changes an hour for
  40 ships in sustained combat, and nothing reads it.
- **A bounded history that drops its oldest changes**: a unit's entry change and its early changes go, so a past state
  no longer rebuilds from the history, and a script can no longer trust a missing change as "no change".
