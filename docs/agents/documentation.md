<!--
  Attribution: the AGENTS.md-hierarchy documentation approach below is inspired by
  DOX, by agent0ai — https://github.com/agent0ai/dox. Credit to its author.
  superdev distills the convention in its own words; DOX is not required to be installed.
-->

# Documentation: in-repo technical docs

How this repo keeps durable **in-repo** technical documentation. (The optional external/local
knowledge base is a separate concern — see `docs/agents/knowledge-base.md`.)

Technical docs live in the repo as a hierarchy of `AGENTS.md` files:

- **Hierarchy.** The root `AGENTS.md` holds project-wide instructions + the top-level index. A child
  `AGENTS.md` holds local rules for a subtree, created when a folder becomes a **durable boundary**
  with its own purpose, rules, workflow, or verification.
- **Read before editing.** Walk the `AGENTS.md` tree from the root down to the area you'll touch; follow
  the local rules — don't edit blindly.
- **Update after meaningful changes.** When structure, ownership, workflow, or a child index changes →
  update the parent `AGENTS.md`. When a change alters local rules → update the child.
- **Keep it operational.** Concise, current, stable contracts — not diary entries. Broad rules in
  parent docs, concrete details in child docs. **Delete stale or contradictory text immediately**;
  don't narrate history. Present-tense state-of-the-world prose.
- **Single-source.** A derivable or shared fact (a name-list, a described behavior) lives in
  exactly one owning place. Every other doc that needs it links to the owning place instead of
  restating it — a restated fact drifts the moment the owning place changes.

## Rejected requests

Optional. `.out-of-scope/<concept>.md` records ideas deliberately rejected — one file per **concept**,
never per request, each stating the request shape and why it stays out of scope. `/superdev:plan` reads
the directory before an interview commits to building, and `/superdev:brainstorm` before it explores
directions, both matching by concept rather than keyword. Two
rules keep it useful: the reason must be durable ("too busy right now" is a deferral, not a rejection —
don't record it), and an idea closed because it is **already implemented** never goes here — that is a
built feature, and recording it would poison the check with false rejections. The doc pass maintains the
entries like any other doc. No rejections yet → no directory; never scaffold an empty one.

## Writing standard

**Standard:** `controlled`

The prose style the doc agents apply (superdev ADR 0012). One of:

- `controlled`: the language-neutral rule set shipped with the plugin. The agents read
  `${CLAUDE_PLUGIN_ROOT}/references/controlled-prose.md`.
- a repo-relative path (for example, `docs/style-guide.md`): the agents read the project's own guide.
- `none`: no standard. The agents write as they otherwise would.

It binds only the prose an agent writes or rewrites in a dispatch. Untouched text is never reformatted,
so docs converge on the standard as they are touched.

### Declare per language

- **Spelling convention:** American English.
- **Compound formation:** follow Merriam-Webster. Hyphenate a compound modifier before its noun
  ("left-handed coordinates").
- **Case and possessive forms:** sentence case for headings. Proper names keep their original form
  ("Star Trek: Armada", "Storm3D").
- **Number and date format:** digits, a period as the decimal separator, ISO 8601 dates.
- **Quotation marks:** straight double quotes. Interface text, file names, and identifiers go in
  backticks.
- **Terms left in another language:** none. All prose is English.

## Audit set

`/superdev:document audit` reads a default tree — the `AGENTS.md` hierarchy, `README.md`,
`CONTEXT.md`, and the local knowledge-base pages when the knowledge base is a local `docs/kb/` — plus
every glob listed here:

- `docs/rules/*.md`
- `docs/milestones/*.md`
- `docs/*.md`
- `docs/agents/CODING*.md`
- `tools/GhidraDump/README.md`

superdev usage:

- `/superdev:plan` records the glossary (`CONTEXT.md`), ADRs (`docs/adr/`), any invariants (the
  register, `docs/invariants.md`), and the target architecture (`docs/architecture.md`) in their
  conventional locations; the `AGENTS.md` tree indexes and points to them.
- `/superdev:document` runs the **documentation pass**: it brings the affected `AGENTS.md` (and other
  in-repo docs) up to the current state and removes stale text. It is the third command of the implement
  chain (`/superdev:implement` → `/superdev:review` → `/superdev:document` → `/superdev:submit-pr`), and
  it also runs on demand at any time.
