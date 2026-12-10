# Slice store plan writes: GitHub Issues

The calls `/superdev:plan` makes on GitHub Issues and no other command makes: creating a plan's issues,
writing the anchor lines, and extending a feature. `/superdev:setup` writes this seed to
`docs/agents/issue-tracker-plan.md`, filled in with the values of `docs/agents/issue-tracker.md`, whose
calls (**Edit an issue's body**, **Read a slice**, **Create a missing label**) this document uses.

## Plan-only fields

- **Parked questions**, **Non-goals**, and **Epic visuals** (all optional) ↔ `## Parked questions`,
  `## Non-goals`, and `## Slice graph`/`## Touch map` sections in the epic issue body, the same body-text
  pattern as `acceptance`. They are epic-only and advisory: `/implement` never reads them, and a
  single-slice feature's lone issue has no equivalent. GitHub renders mermaid in issue bodies.
  `plan-authoring.md` owns their shape and when each is written.

## Creating issues

- **Labels exist first.** Before the first issue that carries a label, run **Create a missing label** for
  the feature label, the release label (`released`), the status labels (`ready`, `in-progress`,
  `in-review`, `blocked`), the `behavior`/`mechanical`/`docs` set, and `epic`. Labels are addressed by
  name, so nothing else catches a missing one.
- **Two identifiers per issue.** An issue carries a **`number`** (the repo-scoped `#<n>`, the slice's `id`,
  what `#<epic>` references) and an **`id`** (the global database id). Capture both from the create
  response. The relation calls mix them:

  | Call | Path takes | Body takes |
  |---|---|---|
  | `POST .../issues/<epic-number>/sub_issues` | the epic's **`number`** | `sub_issue_id` = the slice's **`id`** |
  | `POST .../issues/<blocked-number>/dependencies/blocked_by` | the blocked slice's **`number`** | `issue_id` = the blocker's **`id`** |

  A `number` passed where an `id` is expected 404s or links the wrong issue.
- **Create an issue:** `POST /repos/Bomret/open-armada/issues` with
  `{ "title": "...", "body": "<specification + acceptance checklist>", "labels": ["<label>", …],
  "assignees": ["<assignee>"] }`, labels and assignees at creation, `assignees` omitted when the assignee
  resolves to `none`. With `gh`, `gh issue create` prints the issue URL: parse the `number` off it and
  fetch the `id` with **Read a slice**.
- **Link a slice to its epic (sub-issue):** `POST /repos/Bomret/open-armada/issues/<epic-number>/sub_issues`
  with `{ "sub_issue_id": <the slice's global id> }`. Skip it for a single-slice feature. **Not
  best-effort:** the anchor rule reads the parent relation, so a slice left without a parent reads as a second
  root (INV-0028). Whatever the link call returned, read the parent back with
  `GET /repos/Bomret/open-armada/issues/<n>/parent`, and let the read-back alone decide: a `200` whose `number` is
  the epic's is a linked slice. Anything else, a `404`, another parent, or a failed read, is a failed write.
  Name every unlinked slice as `#<n>` with the exact link call that repairs it, and end `/plan` reporting
  failure. Nothing is deleted, rolled back, or created again: the plan is repaired by writing the missing
  links.
- **Record a dependency (`depends-on`):**
  `POST /repos/Bomret/open-armada/issues/<blocked-number>/dependencies/blocked_by` with
  `{ "issue_id": <the blocker's global id> }` → `201`. **Not best-effort:** `/implement` reads blockers
  from this API and cannot detect a lost edge. On any non-`201`, name every failed edge as a slice-id pair
  and end `/plan` reporting failure. Nothing is deleted or rolled back: the plan is repaired by writing the
  missing edges. A token lacking Issues write fails every edge at once; report that as the single cause.
- **Parallel-safe creation order:** create the epic first, then all slice creates in parallel, then the
  sub-issue links and the dependency writes in parallel once every slice's `number` and `id` are known,
  then the parent read-backs in parallel once every link call has returned.

## Anchor lines

Each is a body edit of the **anchor issue's own** body through **Edit an issue's body**, never a native
relation, so the slice-level and feature-level relations never collide on one issue. Each write's read-back
looks for the line it appended or revised.

- **Record an anchor dependency:** append `**Blocked by feature:** #<blocker-anchor>`.
- **Record the deploy line:** append `**Deploy:** <target>[, <target>]` (in the operator's answer order)
  or `**Deploy:** none`, revising the line in place on an append that re-answers the deploy question.
- **Record the Repairs line:** append `**Repairs:** #<original-anchor>` when `/superdev:plan` creates a
  repair, and never edit it afterwards. Then run **Create a missing label** for `repair` (color `d93f0b`)
  and add it to the repair's anchor with `POST /repos/Bomret/open-armada/issues/<anchor-number>/labels` and
  `{ "labels": ["repair"] }`, and read the anchor's `labels` back: one that lacks `repair` is reported,
  because **List the repair anchors** cannot find that repair once its feature label is gone. Nothing is
  written to the original anchor.
- **Record the Absorbs line:** append `**Absorbs:** #<n>[, #<n>]` (every absorbed record's reference),
  revising the line in place on an append that absorbs more.
- **Record the Intent line:** append `**Intent:** #<n>[, #<n>]` (every seeding intent record's
  reference), revising the line in place on an append seeded from another one.

## Absorbed records

**Connect an absorbed record:** post a comment on the record through the store document's triage record
**Comment on it** call, its text from a quoted heredoc (`<<'SUPERDEV_TEXT_EOF'`). The text names the scope
anchor as `#<anchor>` and the feature label, and names no pull-request URL. No native link is written: the anchor's Absorbs line already
creates a timeline cross-reference on the record.

## Assignee

Operator configuration, not a slice field (`assignee.md` → *Assignee*). The identifier is a GitHub
**login**, read from `.superdev/info.json` under `issue-tracker.assignee`, and applied to the **epic and
every slice** in the create call. The claim `/superdev:implement` writes later is the one follow-up write
(`assignee.md` → *Claim*).

```json
{
  "issue-tracker": { "assignee": "<login>" }
}
```

- `assignees` is an **array**: send the login as `["<assignee>"]`. Never the singular `assignee` field.
- **No file, no `issue-tracker` key, or no `assignee`** → use the login `docs/agents/issue-tracker.md` →
  *Claim* **Resolve the operator** returns.
- **`"assignee": "none"`** → omit `assignees` entirely. No warning, no error.
- **A token without push access silently drops the assignment**, and `labels` and `milestone` with it: the
  create returns `201` with `assignees` empty. Read the response's `assignees`: when it is empty while an
  assignee was configured, report it once per run. Nothing is retried or rolled back.
- **A login GitHub cannot assign rejects the whole create** with `422` (`field: assignees`, `code:
  invalid`), and no issue exists. Retry that one create with `assignees` omitted, and report it once per
  run.
- **Check the returned `labels`.** An empty `labels` array on the response means the labels did not stick,
  and those issues are unfindable by label. Report it once per run, whatever the assignee is set to.

## Definition of Done tags

`/superdev:plan` §6 writes each criterion's tag in `plan-contract.md`'s own notation (a slice `id`,
`scope`, or `docs`) when it creates the epic. Once every slice issue exists, the controller rewrites each
slice-id tag into `#<number>`, in the same parallel step as **Record a dependency**, each rewrite a body
edit through **Edit an issue's body** whose producer is
`node "${CLAUDE_PLUGIN_ROOT}/scripts/scope.js" dod-tags --map-file <path>`, the map file holding one
`<id> #<number>` pair per slice. A tag naming several slices becomes `#<number>, #<number>`, never
bracketed. The controller types no store tag itself. `dod-tags` refuses, printing nothing, on any unjudged
line whose tag `dod-line` cannot read or whose slice id the map lacks, so the gate stops the edit. The
edit's read-back looks for every rewritten tag, and a body still holding a slice-id tag is a failed write.

## Append mode

`/superdev:plan` can extend a feature that already has issues (`plan-authoring.md` → *Append mode*).

- **Create only new records; never edit, close, or delete a merged slice.** Append creates issues for the
  new slices alone. It never `PATCH`es or closes an issue a prior run merged, and never rewrites its
  labels, sub-issue link, or `blocked_by` dependency. The one link it adds is the former lone slice's
  parent link under a new epic (next rule). A merged issue's `number` is a satisfied `depends-on` root for a
  new one.
- **Create the epic first when none exists.** A feature whose lone issue has no sub-issue parent has no
  epic yet. Append creates the epic issue first, its body holding the lone slice's `acceptance` checklist
  as the global DoD, then links every new slice as its sub-issue. It also links the former lone slice, open
  or closed, under the new epic: `POST /repos/Bomret/open-armada/issues/<epic-number>/sub_issues` with
  `{ "sub_issue_id": <the lone slice's global id> }`, so the epic stays the feature's one root. That link is
  checked like every sub-issue link, by the parent read-back **Link a slice to its epic** states, and a miss
  ends `/plan` the same way. The lone issue is never edited, with three
  exceptions: its `**Blocked by feature:**`, `**Deploy:**`, `**Repairs:**`, `**Absorbs:**`, and
  `**Intent:**` lines **migrate to the new epic's own body** and are removed from the lone issue, it
  gains the epic as its sub-issue parent, since the epic is the anchor now, and where a Repairs line
  migrates, its `repair` label moves too. The epic's read-back looks for each migrated line, and the lone
  issue's for each line's absence. The new epic gains `repair` as **Record the Repairs line** adds it, read
  back, and the lone issue loses it through
  `DELETE /repos/Bomret/open-armada/issues/<lone-number>/labels/repair`, its `labels` read back: a `repair`
  left on the lone issue is reported. Every criterion copied from the lone slice's `acceptance` takes the
  lone slice's `#<number>` as its tag (`plan-authoring.md` → *Extending a single-slice feature creates the
  epic first*).
- **Amend the epic's own body, the one sanctioned edit.** One edit through **Edit an issue's body** folds
  the interview's new criteria into the epic's Definition of Done in place, and deletes a resolved parked
  question's line from its `## Parked questions` section. Its read-back looks for each folded criterion and
  for each deleted question's absence.

The `number` is server-assigned, unique, and stable, so append names no continuation rule for `id`.

## When a skill says "write slices to the store"

**≥2 slices**: create the epic first (global DoD), then one issue per slice, then link each slice as a
sub-issue of the epic and write the `blocked_by` dependencies. **Exactly one slice**: skip the epic, create
only the slice issue with the global DoD folded into its `acceptance` checklist, and skip both relation
calls. Either way, when the interview named a prerequisite feature, write the anchor dependency on the
anchor: the epic, or the lone slice issue.
