# Milestone scopes

Each file in this folder lists where in `Armada.exe` one milestone of the [roadmap](../roadmap.md) starts its
investigation. A scope file is the input to that milestone's `/superdev:plan` interview. The roadmap owns each
milestone's goal, runnable mode, and done condition.

- [M3b Special weapons](m3b-special-weapons.md)
- [M5 Dilithium loop](m5-dilithium-loop.md)

A scope file is written when its milestone is next, so its leads are fresh. The parallel track M3b is the exception:
its scope file is written when the track opens, and each family plan refreshes the leads it uses.

## Leads

A scope file holds leads: routines, data, fields, and keys that a survey of the local dump
(`tools/GhidraDump/README.md`) ties to the milestone. Each lead has one of these marks:

- **known:** a topic table of the [program index](../rules/program-index.md) or a note in `docs/rules/` names
  its role. The scope file links that place and does not restate it.
- **likely:** callers, callees, fields, or a row of the program index's "ODF keys" table tie it to a class or
  a role.
- **guess:** the role is a first reading and can be wrong.

A mark is never stronger than the program index supports. A lead is not a rule. When an investigation
settles a lead, record it in the program index and the matching file of `docs/rules/` (root `AGENTS.md`,
"Game install"), and remove it from the scope file.

A scope file holds addresses, the project's own words, definition names, key names, and the class labels and
definition names that a key holds ([INV-0001](../invariants.md#inv-0001)). It holds no dump text and no numeric
value or text of the install other than those names.
