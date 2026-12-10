# Deployment

A repository's deploy posture and its deploy targets: what `/superdev:ship` does with a feature's deploy
targets once its pull request has merged (ADR 0101). `/superdev:plan` reads the targets table to ask what
a feature deploys to; `/superdev:ship` reads the posture and runs (or prints) the targets a feature's
anchor lists.

## Posture

One of `none`, `manual`, or `auto`, for the whole repository — never one per target:

- **`none`** — nothing deploys. The default for a repository with no deploy target at all.
- **`manual`** — the operator deploys outside superdev. `/superdev:ship` prints each target's command and
  records it pending.
- **`auto`** — `/superdev:ship` runs each target's command itself, after the merge, in a tree checked out
  at the merge commit.

**Only `/superdev:ship` ever runs a target's command, and only under the `auto` posture**. No
other command deploys, and no unattended run deploys, except a ship that afk consent started where the document
carries the unattended-deploy opt-in below. A conducted ship, which starts only on the operator's yes to its ship
question, deploys under `auto` as an attended ship does. `/superdev:setup` proposes `manual` as the default and
never proposes `auto`: the operator picks `auto` themselves.

**A repository carrying no `docs/agents/deployment.md` reads as posture `none`.**

`/superdev:ship` reads the posture from the first line anywhere in this document that reads `Posture:` with a valid
value (`none`, `manual`, or `auto`). **A document carrying no such line reads as posture `none`**, the same as a repository carrying
no `docs/agents/deployment.md` at all.

Posture: `manual`

### Unattended deploy

An optional opt-in that matters only under posture `auto`, and only to a ship that afk consent started. Where the
document, read at the merge commit's first parent and at the merge-base of the tested head and the merge commit, carries a line reading `Unattended deploy:` followed by `allowed` at both reads, that ship runs the
targets as an attended `auto` ship does. Without the line, it merges, records each target pending, and runs none, and the
anchor and its dependents wait for the operator. Any other value reads as no opt-in. Ship reads the line at those two commits, never at the merge commit itself,
so a line the scope branch itself adds never counts for that branch's own ship. `/superdev:setup` offers this rule to a document that lacks it as a seed gap
(ADR 0107) and never writes the line itself: the operator adds it. The template line below carries a placeholder value, so
it is no opt-in until the operator replaces the placeholder with `allowed`:

Unattended deploy: `<allowed, or remove this line>`

## Targets

One row per deploy target: its name, the command that deploys it, and how to reach it **read-only** for
verification — never a command that changes anything. Empty under `manual` or `auto` is valid: the
repository deploys nothing yet.

| Name | Command | Read-only reach | Version |
|---|---|---|---|

The `Version` column is **optional** and **read-only**: a command that prints the version currently on the target's
feed and changes nothing. A target with no feed to read leaves its cell empty, and a table without the column is
valid. `/superdev:setup` offers the column to a document that lacks it as a seed gap (ADR 0107).

Under `auto`, a target's command runs in a tree detached at the merge commit that can still carry ignored
files from the run — installed dependencies, build output — so the command must not rely on their
presence or absence: it installs and builds what it needs itself.

`/superdev:verify-ship` reads the `Read-only reach` column to observe a deployed target, and runs no
target's command.

`/superdev:plan` offers this table's names on a feature's `**Deploy:**` line, in deploy order.
`/superdev:ship` reads that line from the anchor and runs (or prints) the listed targets' commands in
that order.
