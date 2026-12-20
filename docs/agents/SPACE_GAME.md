# Space game guidance

These conventions apply to the game's simulation, orbital calculations, and presentation of simulation state.
Also read [Godot engine guidance](GODOT.md) and [C# formatting and style](CSHARP_STYLE.md) when applicable.

## Responsibilities and dependencies

- Keep orbital entities and calculations usable without a scene tree. Models such as `CelestialBody`, `Vessel`,
  `Orbit`, `Trajectory`, and `Patch` describe simulation state and relationships; they do not need node inheritance
  merely to participate in gameplay.
- Pass time, state, and calculation inputs explicitly into solvers. Return calculated values rather than changing
  the supplied entities, consulting input devices, or looking up nodes during a calculation. Temporary mutable
  variables and private working collections are appropriate inside an algorithm.
- Use `Universe` to coordinate time advancement and applying calculated state. Keep mesh creation, camera behavior,
  labels, and input handling in the corresponding scene scripts. Views consume simulation state rather than using
  their transforms as the authoritative orbital state.
- `IOrbitable` represents a shared capability of orbitable entities.
- Keep state reads separate from consumption. A method that clears a dirty set or dequeues work must say so in its
  name and contract, as `PopVesselsWithDirtyPatches` does. Avoid multiple consumers silently draining the same work.

## Time, precision, and numerical contracts

- Advance simulation state through `_PhysicsProcess` and pass the chosen simulation time into orbital calculations.
  Keep time warp and reset policy in the simulation coordinator rather than applying a second time multiplier in
  views or solvers.
- Preserve the split representation in `UniverseTime`. Prefer `SecondsUntil` and `PlusSeconds` for relative operations;
  collapsing large times into `TotalSeconds` can lose precision. Treat epoch changes as changes of representation
  that should preserve the physical state.
- Keep orbital calculations in `double` and `Vector3d`, and prefer `System.Math` for double-precision orbital
  calculations. Convert to Godot's `Vector3` or `float` where rendering or an engine API requires it; avoid early casts
  that discard precision inside a solver.
- State units, angle conventions, and coordinate frames at API boundaries when they are not obvious. Preserve the
  configured simulation scale; do not assume SI units merely because a formula is gravitational. Keep radians in
  calculations and perform degree conversion where values are authored or displayed.
- Distinguish center-relative positions from absolute simulation positions and node-local/global coordinates. Use
  the existing parent-chain conversion in `OrbitUtils` when appropriate, and explain any orbital-axis conversion
  whose convention is unclear from the code.
- Bound iterative work and make convergence thresholds meaningful for the quantity being compared. Define what a
  solver returns or throws when it cannot converge; do not silently present a partial prediction as a complete one.
- Preserve established sentinel meanings, such as a negative `Period` for a non-elliptical orbit, until intentionally
  changing that API. Do not use those values in periodic calculations without checking the supported orbit type.
- Use nullable results or a `Try...` contract for ordinary absence, such as no intercept in a search interval. Use
  exceptions for invalid inputs or violated invariants. Do not catch a numerical failure simply to substitute zero
  position, empty history, or another plausible-looking result. Translate diagnostics into Godot logging at the caller.

## Rendering and input

- Keep mesh generation and drawing in presentation code such as `OrbitLineDrawer`. Cache trajectory geometry until
  its inputs change, then update transforms as needed.
- Keep input translation in scene scripts and expose gameplay commands to the simulation. UI formatting belongs in
  `UserInterface`.

## Checking behavior

- For numerical changes, choose checks relevant to the algorithm: state at the epoch, periodic return, conserved
  quantities within tolerance, parent-frame transitions, epoch-shift continuity, and non-convergence behavior.
- Include boundary cases when affected: circular or near-parabolic orbits, missing parent orbits, open-ended patches,
  time reset, large time warp, and major-unit crossings. Check precision using justified tolerances rather than
  requiring exact floating-point equality.
