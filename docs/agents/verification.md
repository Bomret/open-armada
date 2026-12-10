# Verification

```sh
mise run check
```

The full command restores the local tools, then checks formatting (`docs/agents/toolchain.md` has the formatter
commands); a failed check names each unformatted file. It then runs the unit tests and builds the project.
`mise.toml` holds the steps. It needs neither the install nor Godot, and CI runs it on every pull request (`## CI`).

The asset check is no part of the full command: `mise run assets` starts the engine headless and loads every asset of
the user's own Armada install; images and sounds are also decoded by Godot's own loaders. It exits non-zero when any
asset fails; unsupported assets and `NOTE` lines (such as a texture whose mip chain ends at a level of the wrong size)
are listed and do not fail it. It needs `ARMADA_DIR` to point at that install. Run it before a pull request that
changes how an asset kind reads or decodes a file.

The focused command runs the unit tests the changed paths need. They build their fixtures in code and
need neither an install nor Godot. A changed test file runs the test classes it holds, through
`dotnet test --filter`. Any other changed path except Markdown runs every unit test, since nothing maps a
source file to the tests that cover it. Markdown alone runs no test. A red-green step therefore passes only
the test files it works on; the run over a slice's whole changed-path set runs the whole suite. A changed test
file that holds only integration tests selects no test, and the command passes.

The command finds a test file's classes. Each class runs from its `[TestClass]` line to its class declaration, across any attribute
lines between. The command selects the classes with `--filter "FullyQualifiedName~OpenArmada.Tests.<Class>."`. Keep the trailing
dot: without it `PlayRun` also selects `PlayRunInputTests`. `dotnet test` exits 8 when the filter selects no test.
The focused command ignores that exit, so a class holding only integration tests passes. A fail-to-pass command
must not ignore it. A filter that selects nothing passes both runs.

Both commands run the unit tests only. They skip the integration tests: the tests with the MSTest category
`Install` or `Godot`, through the filter `TestCategory!=Install&TestCategory!=Godot`. The category names are the
constants of `tests/OpenArmada.Tests/Needs.cs`. Put `[TestCategory(Needs.Install)]` and `[TestCategory(Needs.Godot)]`
on every test that needs the install or Godot, on the class where every test in it does. `NeedsTests` pins the
filters of `mise.toml` and `tools/focused-tests.sh` to `Needs`.

## Integration command

```sh
mise run test:integration
```

It runs only the tests of the categories `Install` and `Godot`. `CheckedInPlayRunTests` runs every checked-in play
script through the play-run wrapper and fails on an exit status other than 0: a failed `expect`, a step that cannot
run, a failed build. Its table holds each script's wrapper arguments (layout or map, frame rate), and
`CheckedInPlayTests` fails where that table misses a script in `play/`. The wrapper reuses a stored result whose
inputs hash the same, so a run on unchanged code starts no Godot. A test whose `ARMADA_DIR` is unset, or whose Godot
(`PLAY_RUN_GODOT`, which `mise` sets) does not run, reports inconclusive.

Neither the full command nor the focused one runs these tests. Run the integration command before a pull request that
changes the sandbox, a play script, or a layout. A new play script gets its row in that table and in README's.

## Sandbox Definition-of-Done lines

Verify a Definition-of-Done line about what a player sees or hears in the map sandbox with a play
run, and judge the result yourself. Do not ask the operator to play. Real input never reaches a play
run: only the script's steps act, so a mouse, keyboard, or joypad in use beside a run changes none of
its output. Write a play script in `play/` that sets up the situation and takes named screenshots, then
run it on a layout under Movie Maker through the play-run wrapper, from the repository root:

```sh
sh tools/play-run.sh <stem> --layout layouts/<layout>.jsonc --fps <fps>
```

The wrapper clears `play-out/<stem>/`, builds `OpenArmada.csproj` with `dotnet build`, and runs the
Godot command `README.md`'s "Run a play script" gives, with `ARMADA_DIR` as `--game` (`--map <map>` in
place of `--layout` for a stock map). It stores the result under a hash of the run's inputs in
`play-out/.cache/<hash>/` and reuses it on the next call whose inputs hash the same: no Godot run, the
stored dumps, named screenshots and WAV copied back into `play-out/<stem>/`, the stored `WARN`/`ERROR`
lines printed under a `reused` line, and the stored exit status. Only a run that exits 0 or 1 is stored.
`--fresh` always builds, runs Godot, and replaces the stored result. A failed build prints the build
output, starts no Godot, stores nothing, and exits 3. A run whose window is closed before its last step
exits 4 and is not stored. Godot does not build C# itself, so without the build step it runs stale code,
or none.

A play run renders at the play-run size, 1152 × 648 (ADR 0014). Its frames, whole-frame shots, and the screen
points its mouse steps aim at are that size whatever the window's size, the display, or its scale. A crop takes
the same pixels on any machine. A hidden run, started with `--minimized`, has its window minimized from its first
frame and still draws every frame, so its frames, shots, state dumps, and WAV match a visible run's (INV-0017). A
play run writes its dumps and shots beside its frames and WAV, in the folder of its `--write-movie` path.

The repro check proves that a run's output does not depend on its window. Add `--repro` to a call:

```sh
sh tools/play-run.sh <stem> --layout layouts/<layout>.jsonc --fps <fps> --repro
```

It builds once, then runs the script as a visible run into `play-out/<stem>/`, as a normal call does, and as a
hidden run into `play-out/.repro/<stem>/hidden/`, which it empties first. The two Godot command lines differ only
in `--minimized` and the movie path, and both run under the stem's one lock, so another call for the stem waits for
the whole check. It reads and writes no stored result, and `--fresh` beside it changes nothing. It prints both
runs' exit statuses, then compares them, then the two output folders with `diff -rq`, nested folders included.
Read its exit status:

- 0, `repro-match`: both runs exited 0, and every file matches.
- 8, `repro-match-failing`: both runs exited 1, and every file matches. The failure is stable, and no run passed.
- 5, `repro-differ`: no match. It names the first difference: both exit statuses, or the first line of `diff -rq`,
  a file that differs or that only one run wrote. A `diff -rq` that fails (an unreadable file) is no match too,
  named by its exit status and its first message.
- 6, `repro-never-hidden`: the hidden run's window was never hidden, so nothing was compared.
- 7, `repro-run`: a run exited other than 0 or 1 (a closed window, a crash), so nothing was compared. A Godot status
  is never the check's own.
- 3, `repro-build`: the build failed, and no Godot ran.

Use the repro check for a Definition-of-Done line that needs a stable outcome, and after a change to the
sandbox's drawing, the play driver, or the input executor.

- The hash covers every tracked or untracked, not ignored file under `src/` and `scenes/` (content and
  path), `project.godot`, `OpenArmada.csproj`, `global.json`, `Directory.Build.props`,
  `Directory.Packages.props`, the play script, the layout's content, the map name, the frame rate, the Godot
  version, and the `ARMADA_DIR` path.
- It leaves out the install's content, `.godot/`, and the display. After a change to the install, run
  with `--fresh`.
- A fix cycle runs only the play scripts its findings map to. The scope review runs every script the
  scope's Definition of Done needs once, at the tip.
- Each call appends one tab-separated line to `play-out/runs.log`: UTC time, input hash, `HEAD`,
  `clean` or `dirty` (an untracked file counts), stem, `layout=<file>` or `map=<map>`, `fps=<n>`,
  `exit=<status>`, and `run`, `reused`, or `build` (a failed build). A repro check's line has the same
  fields, with the wrapper's own exit status and its outcome, `repro-match`, `repro-match-failing`,
  `repro-differ`, `repro-never-hidden`, `repro-run`, or `repro-build`, as the last field. A `run` or `repro-match` line
  proves a run at a tip when its `HEAD` equals the tip and it reads `clean`. A `repro-match` line always reads
  `exit=0`; a `repro-match-failing` line proves only that a failure is stable.
- Bad arguments exit 2 with a message, and run, store, and log nothing. A stem starting with a dot is a bad
  argument, and so is `--repro` given twice.
- Calls for one stem run one at a time. A second call waits on the lock directory
  `play-out/.lock-<stem>` and says so once on stderr. It then hashes its inputs and reuses what the first
  stored.
- The lock holds its owner's pid. A call takes over the lock of a dead owner. It also takes over a lock
  still without a pid after 5 checks of the waiting call, one second apart. `PLAY_RUN_POLL` sets the seconds
  between checks, as the tests do. The count restarts when a pid appears or the lock is replaced.
- Remove a lock by hand only when no run is live.
- Only the call holding the takeover mutex `play-out/.lock-<stem>.takeover` removes a lock. It first
  reads the pid again. For a pid-less lock it also checks that the lock is still the one it counted.
  That lock holds the file `waiter-<pid>` the counting call put in it. A replacement lacks the file, even
  on a reused inode.
- A mutex left by a killed call is removed by hand too.
- An unwritable `play-out/` exits 2 with a message.

Movie Maker decouples simulated time from the wall clock. Each frame advances the game by exactly
`1 / <fps>` seconds, and the next frame starts as soon as the last one is written. A run's wall-clock
time is therefore its frame count times the cost of one frame: a cheap scene runs faster than real
time, and an expensive one slower. The recorded frames and audio play at real speed either way. Most of a
frame's cost is Movie Maker's PNG encoding, which grows with what the frame shows: a frame of a small layout
encodes in about 20 ms, one of a stock map or a screen-filling planet in 150 to 700 ms.

Verify each line with the smallest layout that shows it. A play run on a stock map is slow under
Movie Maker, and a long fight there can take hours.

- Place only the units the line needs, close together, so the opening camera shows them and no
  camera step is needed.
- Keep the script short, with few frames: wait only as long as the event needs.
- Reach a later state with `fast-forward until <unit> <field> <op> <value> max <seconds>` instead of a long `wait`:
  it runs the combat world without drawing, so its time costs no frames. It shows and plays nothing of the skipped
  time, so keep a `wait` across what the line is about.
- Leave to the unit tests a line about unit state that a unit test reaches, such as a rule of the flight model, a
  push, or an arrival. A play run on unit state alone is for what only the player's input decides, such as the orders
  a click or a box selection gives (`group-move.play`, `path-field.play`, `borg-move.play`, `nebula.play`); a play run
  otherwise checks what a player sees or hears.
- Use a stock map (`--map <map>`) only when the line is about that map.
- Look through the checked-in layouts in `layouts/` first, and reuse one that fits.
- Write a new layout whenever one serves the check better. Put it in `layouts/` and commit it with the
  play script that uses it.
- A layout for one very specific situation only may be a scratch file outside the repository. Never
  commit it.
- A layout object can start damaged: `crew`, `shields`, and `destroyedSystems` set its starting state, and
  `velocity` sets the velocity it starts with. `README.md`, "Open a layout", has the keys.
- Pick the lowest fixed frame rate the line allows: 30 where the line needs the frames around a short
  visual event, lower, such as 10, for a line about unit state or a long fight.
- Take a shot of a unit as a crop around it, `shot <name> <unit> [scale]`, whenever the line is about that unit:
  a crop costs a fraction of a whole frame's image tokens. Enlarge it with a `scale` of 2 or more when the thing is a
  few pixels wide, such as a spark. Take a whole frame only when the line is about the whole view or several units
  apart.
- Read the named screenshots and the frames around them, and report which files show the thing.
- Measure a sound with the WAV level tool over its window and over a quiet window:
  `dotnet run --project tools/WavLevel -- play-out/<stem>/frame.wav --from <s> --to <s>`. A level clearly above the
  quiet window is the sound.
- Run the repro check (`--repro`) when the line needs a stable outcome: it runs the script twice, visible
  and hidden, and compares every file. State dumps compare only between runs at one frame rate.
- `play/destroy.play` on `layouts/destroy.jsonc` is the worked example: a unit destroyed, its explosion
  drawn, its sound heard. The layout's header comment has its command.

A play run shows the selection display through its play pointer, which a `hover` step puts on a unit.
`README.md`, "Run a play script", gives how long a script waits after a hover before a shot shows the
team's bars and the crew dots.

`README.md`, "Run a play script", has the one table of the checked-in play scripts, the layout or map each runs on,
and the mechanics each shows.

`README.md`, "Run a play script", holds the step syntax and the dump fields. Never commit `play-out/`.
The integration command runs every script in the table of `CheckedInPlayRunTests` and checks its exit status.
It does not judge the frames, the shots, or the WAV.

No timing command: the test runner's per-test durations are not wired in.

## Complete selector

The focused command selects every test a changed path can affect.

```sh
sh tools/focused-tests.sh {paths}
```

- `tools/focused-tests.sh`

## Test runners

- `mise run check`
- `dotnet test`
- `sh tools/focused-tests.sh`

## Test paths

- `tests/`
- `test/`
- `*.Tests/`
- `*.Test/`
- `*.test.*`
- `*_test.*`

## Prepare command

`dotnet tool restore`

## CI

- `check (ubuntu-latest)`
- `check (macos-latest)`
- `check (windows-latest)`

## Verify skill

`none`
