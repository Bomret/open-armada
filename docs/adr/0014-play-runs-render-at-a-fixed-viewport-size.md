# 14. Play runs render at a fixed viewport size

**Status:** Accepted

Under Movie Maker, the project sets Godot's stretch mode to `viewport` with the aspect `keep`, at the base size
1152 × 648, through `.movie` feature-tag overrides in `project.godot`. The root viewport, the 3D view included,
then renders at exactly that size, and Godot scales it to whatever window the run gets. Every frame, every shot,
and every screen point a play script aims at is in that size, on any display and at any display scale. The
interactive modes and `--screenshot` runs keep the window-sized viewport, since the overrides apply only under
Movie Maker. 1152 × 648 is Godot's default base size, and the size every play run's frames and shots had on the
reference machine before the pin, so pixel-fixed steps and crops keep their picks.

## Considered options

- Fix the window size and refuse a play run whose window starts at another size, as open-settlers does for its
  2D view: frames are still fixed, but a display that clamps or scales the window cannot run play scripts, and the
  refusal needs an exit code of its own beside 4 (window closed early).
- Leave the size to the display: the projected click points, the pick and occlusion checks, and the crops then
  follow the machine, and two machines can pick different units for one step.

## Consequences

The window shows the run scaled, so an operator who watches a run sees a scaled image. Code that measures the
screen reads the viewport's visible rect, which is the play-run size in a play run. A future change of the base
size moves every pixel-fixed step and every crop, and needs a re-baseline of the checked-in play scripts.
