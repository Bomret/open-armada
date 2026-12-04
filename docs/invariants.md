# Invariant register

### INV-0001

Class: legal
Concepts: Install, Asset, Combat rules, Layout
Statement: The repository contains no bytes taken from an install and no code transcribed from the game's program; tests build their fixtures in code, layouts hold only authored values, and rules recovered from the program are described in our own words.
Breaks: silently
Check: none — no cheap test can tell a copied byte sequence or a transcribed routine from an original one; reviewers check that fixtures are built in code and that recovered rules are restated, not transcribed.

### INV-0002

Class: behavior
Concepts: Asset, Game file system, Install, Log entry, Layout
Statement: An asset or a layout that is missing or fails to parse is reported with its name and reason and skipped; it never stops the engine. Each problem the engine reports reaches the log exactly once, as one log entry written by the component that turns findings into a report; parsers return their findings as data and never log.
Breaks: loudly

### INV-0003

Class: behavior
Concepts: Install, Object definition, Game constants, Stand-in
Statement: A tunable that the install defines is read from the install at run time; a value the engine supplies itself is a stand-in, named as one in a comment where it is used.
Breaks: silently
Check: none — no cheap test tells a hard-coded copy of an install value from a deliberate stand-in; reviewers check that every engine-supplied tunable carries a `stand-in:` comment.

### INV-0004

Class: architecture
Concepts: Log, Log entry, Run
Statement: Every line the engine writes about a run goes through `Log`, which has no Godot dependency; no other engine code writes to the console or calls Godot's print functions, and no parser or asset kind calls `Log`.
Breaks: silently
Check: a unit test that scans the engine sources for direct console writes, Godot print calls outside the sink, and `Log` calls in the parsers and asset kinds.
Paths: src/**

### INV-0005

Class: behavior
Concepts: Log entry, Asset check, Stand-in
Statement: A log entry's level states what happened, the same for one cause in every mode: `ERROR` when something broke — an asset failed to load, the engine caught a fault, or a mode failed to open — whether or not the run goes on; `WARN` when the engine went on by design with a stand-in, absent data, a skip, or an unsupported asset; `INFO` for context.
Breaks: silently
Check: none — the level of each call site is a judgment; the asset check's marker-to-level mapping has its own test, and reviewers check every other call site against this rule.

### INV-0006

Class: behavior
Concepts: Selection display, Hovered unit, Display fade
Statement: The selection display shows only through the hovered unit: no unit shows a shield bar or a crew dot because it is selected unless it is the hovered unit or of the hovered unit's team.
Breaks: silently
Check: a unit test that selects units with no hovered unit, and with a hovered unit of another team, and finds no shield bar and no crew dot.
Paths: src/Sandbox/SelectionDisplay.cs, src/Viewer/SelectionDisplayView.cs

### INV-0007

Class: behavior
Concepts: Play script, Play run, Log entry
Statement: A play script that cannot be read, a step that cannot run, or an expectation that does not hold is reported as a log entry naming the script, the line, and, for an expectation, the expected and actual values; the play run then quits with a non-zero exit code and never throws out of the sandbox.
Breaks: loudly

### INV-0008

Class: behavior
Concepts: Play run, Play script, State dump, Unit history
Statement: A play run fixes its frame rate and every random source it reads, so two play runs of one map or layout and one play script write identical state dumps and identical unit histories.
Breaks: silently
Check: `PlayRunDeterminismTests` runs one play script twice against the same sandbox plan, in a fight that draws from the seeded random source. It compares the state dumps and the unit histories byte for byte. The viewer alone reaches its seed wiring and the asteroids' frame-time animation. The twice-run `cmp` of the state dumps covers them. `docs/agents/verification.md` describes it under the play-run lines.

### INV-0009

Class: architecture
Concepts: Layout, Map, Map sandbox
Statement: The map sandbox plans a layout and a map through the same plan; no plan or view code branches on whether the objects came from a layout or a map.
Breaks: silently
Check: none — no cheap test tells a source-specific branch from a general one; reviewers check that the layout reader ends at the parsed map and that the plan and view take no layout type.

### INV-0010

Class: behavior
Concepts: Asset browser, Preview, Log entry
Statement: A preview returns the notes of the asset it shows beside the view it builds and never writes them to the log; the asset browser writes each note as one log entry, once per preview shown.
Breaks: silently
Check: a unit test that scans the preview sources for log calls on notes and for direct `Log.Warn`, `Log.Info`, `Log.Error`, and `Log.At` calls, and a unit test that shows one asset through the asset browser and finds each of its notes logged once.
Paths: src/Viewer/*Preview.cs, src/Assets/AssetBrowser.cs

### INV-0011

Class: architecture
Concepts: Map sandbox, Combat rules, Dying unit, Coasting, Forced motion, Debris piece, Damage node
Statement: The map sandbox's combat state and rules live in code without a Godot dependency; which effects a unit shows, its dying phase, its coasting, its forced motion, and its debris pieces are decided there, and the Godot view only draws what that state and its events say.
Breaks: loudly
Check: the test project compiles `src/Sandbox` without Godot, so a Godot reference there fails the build of the tests.
Paths: src/Sandbox/**

### INV-0012

Class: behavior
Concepts: Team, Hostile, Selection display, State dump
Statement: Hostility, targeting, orders, the selection display, and the state dump read a unit's current team; once the map sandbox runs, none of them reads the team the map placed the unit on.
Breaks: silently
Check: a unit test that scans the sandbox and viewer sources for reads of the placed object's team outside the map plan, the map summary, and the map previews, and a unit test that captures a unit and finds its former teammates hostile to it.
Paths: src/Sandbox/**, src/Viewer/**

### INV-0013

Class: behavior
Concepts: Play script, Play run, Map sandbox
Statement: Every order, selection, or key action a player gives in the map sandbox has a play-script step that sends the same input event through the same handler.
Breaks: silently
Check: none — no cheap test pairs each input handler with a step; reviewers check that a change adding a player action adds its play-script step.
Paths: src/Viewer/**, src/Sandbox/PlayScript.cs

### INV-0014

Class: behavior
Concepts: Race, Capture, Assimilation, State dump
Statement: Race-dependent combat rules, the `borg` overlay, and the state dump read a unit's current race; once the map sandbox runs, none of them reads the race the unit's definition names.
Breaks: silently
Check: a unit test that captures a unit by a party of another race and finds the captor's race in its race-dependent values, its overlay, and the state dump.
Paths: src/Sandbox/**, src/Viewer/**

### INV-0015

Class: behavior
Concepts: Play script, Play run, State dump, Unit history
Statement: Every file a play-script step writes, a state dump, a unit history, or a shot, lands inside the play run's output folder on every platform; a step name that could leave it — `.`, `..`, a name holding `/`, `\` or `:`, or a Windows reserved device name (`CON`, `PRN`, `AUX`, `NUL`, `CONIN$`, `CONOUT$`, `COM1` to `COM9`, `LPT1` to `LPT9`, and `COM` or `LPT` with a superscript `¹`, `²` or `³`, in any case, also before an extension such as `nul.txt`) — is no file name, and the script does not parse.
Breaks: silently
Check: a `PlayScriptTests` case that parses `dump`, `history`, and `shot` steps naming `.`, `..`, `a/b`, `a\b`, `C:x`, `NUL`, `con`, `com1.x`, `COM¹`, `lpt².png`, `CONIN$` and `conout$.x` and finds each rejected as no file name.
Symbols: PlayScript.NoFileName
Paths: src/Sandbox/PlayScript.cs

### INV-0016

Class: behavior
Concepts: Unit history, Change, Combat rules, State dump, Play run
Statement: Recording the unit history never changes what a combat rule decides. The history draws from no random source, and no combat rule, order, or view reads it. A play run writes the same state dumps as it would without it.
Breaks: silently
Check: a unit test that scans the sandbox and viewer sources for reads of the unit history outside the play state and the history's own type.
Paths: src/Sandbox/**, src/Viewer/**

### INV-0017

Class: behavior
Concepts: Play run, Play-run size, Hidden run, Repro check
Statement: A play run renders at the play-run size and draws every frame whatever its window's size, the display's scale, or whether the window is visible, covered, or minimized. A visible run and a hidden run of one play script with the same inputs write identical frames, shots, state dumps, and WAV.
Breaks: silently
Check: the repro check (`tools/play-run.sh <stem> --layout <file> --fps <n> --repro`) on the checked-in play scripts that run on a layout; `docs/agents/verification.md` describes it.
Paths: project.godot, src/Sandbox/HiddenRun.cs, src/Viewer/PlayDriver.cs, tools/play-run.sh

### INV-0018

Class: behavior
Concepts: Play run, Play script, Play pointer
Statement: During a play run only the play script's steps reach the map sandbox's input: a real mouse event or key press in the play run's window changes no selection, order, camera, or play pointer, and the polled keys the sandbox reads are the keys the play script holds.
Breaks: silently
Check: unit tests of the play run's input gate rule, which compares instance ids only, whatever an event's kind. It passes an event whose id the run recorded as created and drops every other. Further unit tests cover the play run's polled sources, which give the camera the keys the run holds and the transport hover the play pointer.
Paths: src/Sandbox/PlayGate.cs, src/Sandbox/PlaySources.cs, src/Viewer/MapSandboxView.cs, src/Viewer/PlayInput.cs, src/Viewer/PlayInputGate.cs, src/Viewer/PlayKeys.cs, src/Viewer/TransportInput.cs

### INV-0019

Class: behavior
Concepts: Unit history, Change, Combat rules
Statement: A combat rule whose application compares only some of a unit's recorded fields records exactly the changes, with the same fields and values, that comparing every recorded field would record. The flight is outside this rule: a flight change holds only the orders the flight ended, and never the motion the flight writes.
Breaks: silently
Check: unit tests that make each rule with a narrowed comparison act on a unit (regain, sustain to derelict, repair restoring a system, pull, push-out ending a move, separation with a collision turn, the unit's think, and an order end) once with its narrowed comparison and once with every field compared through the test-only `CombatWorld.CompareEveryField`, and find that rule's history lines the same. A source scan finds no source file that sets `CompareEveryField`.
Paths: src/Sandbox/UnitHistory.cs, src/Sandbox/RecordedFields.cs, src/Sandbox/CombatWorld.cs
