# Simulation review and implementation handoff

Recorded: 2026-11-06. Findings originate from the project review in this chat on
2026-10-29. The relevant source was reread on 2026-11-06 and still contains the
behaviors described below. No fixes have been implemented as part of this document.

## Purpose and scope

Use this document to investigate and fix substantial correctness problems in the
orbital simulation and camera input. The owner requested meaningful problems,
not stylistic cleanup, speculative exception handling, or a broad redesign.

Before implementation, read [AGENTS.md](../AGENTS.md),
[C# style](agents/CSHARP_STYLE.md), and [Godot guidance](agents/GODOT.md).
Recheck the current code and working-tree changes; this is a historical handoff,
not a guarantee that every finding remains unfixed. Preserve unrelated local work.

## Project context worth preserving

- Godot.NET.Sdk/4.6.0; .NET 8 by default, .NET 9 for Android.
- `Universe` coordinates simulation in `_PhysicsProcess`; views render model state.
- Orbital models are ordinary C# objects, not physics bodies or scene nodes.
- Positions and velocities in an `Orbit` are relative to its `CenterBody`.
- SOI transitions use patched conics: add the current center body's state to exit
  into its parent's frame; subtract the target body's state to enter its frame.
- Calculations use `double` and `Vector3d`; Godot `Vector3` is a presentation boundary.
- `Constants.GravitationalConstant` is 1 in the configured simulation units.
  Do not substitute the SI gravitational constant without an intentional unit change.
- `UniverseTime` stores major units and seconds separately; prefer `SecondsUntil`
  and `PlusSeconds` over collapsing large times into `TotalSeconds`.
- `Period == -1` and `Apoapsis == -1` currently denote non-elliptical orbits.
- The integrated scene is `world/world.tscn`.

The model/view separation and analytical propagation are reasonable for a
time-warping orbital game. These findings do not justify replacing the simulation
with Godot rigid-body gravity, introducing generic managers, or reorganizing the
whole repository. No obvious security vulnerability was identified in the code
inspected; this was not an exhaustive security audit.

## 1. A finite encounter search produces an indefinitely trusted trajectory

Priority: high. Confirmed with a numerical reproduction.

Relevant code:

- [TrajectorySolver.cs](../world/orbit/TrajectorySolver.cs): `_SolveNextPatchStep`,
  `SolveTrajectory`.
- [Universe.cs](../world/Universe.cs): `_SimulateOrbitables`.
- [Trajectory.cs](../world/orbit/Trajectory.cs): `FilterActivePatches`.

When no SOI ejection is found, `_SolveNextPatchStep` searches for encounters only
through `startTime + orbit.Period`. If none is found, it creates a patch with
`EndTime == null`. `Universe` subsequently filters the existing trajectory instead
of extending the encounter search. A vessel can therefore miss a later encounter
forever. One orbit of the vessel does not repeat its phase relative to bodies with
different periods.

Reproduction setup, independent of the configured initial scene:

1. Create a root body of mass 100 with no orbit.
2. Create a circular vessel orbit around it with semi-major axis 10 at time zero.
   Call its period `T` and mean motion `nv = sqrt(100 / 10^3)`.
3. Create a target body with mass 0.001 and SOI radius 0.6. Give it a circular
   orbit around the same root with semi-major axis 10.5 and mean anomaly at zero
   `(nv - nt) * 2 * T`, where `nt = sqrt(100 / 10.5^3)`.
4. Explicitly add the target to `root.OrbitingCelestialBodies`; constructing the
   models alone does not populate this collection outside `Universe._Ready`.
5. Solve the vessel trajectory at zero: its first patch has no end time.
6. Independently solve the same original orbit starting at `1.5 * T`: an encounter
   is found at approximately 38.2879384351 seconds, or `1.9270017745 * T`.

Suggested direction:

- Represent the interval actually searched separately from an SOI transition time.
- Extend predictions before the simulation passes their known validity horizon.
- Account for large time jumps that cross the horizon in a single update.
- Keep prediction bounded; searching an arbitrary larger number of periods once
  does not establish perpetual validity.
- If future patches change while the current patch stays the same, notify the orbit
  renderer too. The current dirty check only compares the current patch.

Related failure: `SolveTrajectory` logs and stops after more than ten patches,
returning a normal `Trajectory` whose final patch can have a finite end time.
Filtering at or beyond all patch ends constructs an empty trajectory and throws
`ArgumentException`. This path is established by code inspection; the patch-limit
condition was not induced in the numerical harness. Treat truncation as an explicit
prediction limit, and extend or report it rather than presenting a complete chain.

Acceptance checks:

- The later encounter above is eventually applied without external manual solving.
- Large time warp across a prediction boundary remains correct.
- Reaching the patch limit has a deliberate outcome and cannot lead to an empty
  current trajectory being consumed.
- New or replaced future patches update the displayed trajectory.

## 2. Epoch shifting changes the physical state of escape orbits

Priority: high. Confirmed with a numerical reproduction.

Relevant code:

- [Orbit.cs](../world/orbit/Orbit.cs): `WithTargetEpoch`.
- [Trajectory.cs](../world/orbit/Trajectory.cs): `WithTargetEpoch`.
- [Universe.cs](../world/Universe.cs): `_ShiftEpoch`.

`WithTargetEpoch` shifts `_t0` by whole multiples of `Period`, while retaining
`_s0`. This preserves phase for an elliptical orbit, subject to floating-point
error. For a hyperbolic orbit, `Period` is the sentinel -1. The method effectively
assigns the original state to another instant and changes the physical trajectory.

Reproduction:

```csharp
var center = new CelestialBody { Mass = 100 };
var orbit = Orbit.FromInitialState(
    center,
    new StateVector(new Vector3d(10, 0, 0), new Vector3d(0, 0, 5)),
    UniverseTime.Zero);
var time = UniverseTime.FromSeconds(100);
var before = orbit.SolveStateAtTime(time);
var after = orbit.WithTargetEpoch(time).SolveStateAtTime(time);
double positionError = before.Position.DistanceTo(after.Position);
```

Observed `positionError`: approximately 270.1082460611 simulation units.
The velocities should also be compared in a regression check.

Suggested direction:

- For a nonperiodic orbit, propagate to the new epoch and initialize the new orbit
  from the state at that epoch. Establish solver reliability first (finding 3).
- Preserve the efficient whole-period approach for ellipses if it remains useful.
- Never use the negative period sentinel in periodic arithmetic.
- Preserve physical times of patch boundaries and SOI transitions during rebasing.

Acceptance checks: position and velocity continuity at the target epoch and nearby
times; forward and backward epoch changes; major-unit crossings; elliptical and
hyperbolic cases; near-parabolic cases to the extent explicitly supported.

Reference: [JPL CSPICE conic propagation](https://naif.jpl.nasa.gov/pub/naif/toolkit_docs/C/cspice/conics_c.html)
defines the epoch as the instant at which the supplied orbital state is specified.

## 3. Universal-variable propagation silently returns failed numerical solutions

Priority: high. Confirmed with a numerical reproduction.

Relevant code: [Orbit.cs](../world/orbit/Orbit.cs), especially
`_SolveUniversalAnomalyAtTime`, `_SolveUniversalAnomalyAtRadius`,
`_SolveStateAtUniversalAnomaly`, and the Stumpff functions.

The Newton iterations are bounded, but exhausting the limit still returns the
last estimate as though it converged. Non-finite intermediate values can also
propagate into an apparently ordinary state. The time solver uses a linear
initial guess for every negative `_alpha`, which warrants investigation for long
hyperbolic propagation. Improving the initial guess alone is not evidence that
all convergence and overflow issues are resolved.

Use the same center, initial position, initial velocity, and epoch as finding 2,
and call `SolveStateAtTime` directly without rebasing:

| Time in seconds | Observed position |
| --- | --- |
| 10 | approximately `(-7.15855408, 0, 35.01353563)` |
| 100 | approximately `(-159.30352536, 0, 210.46325307)` |
| 1,000 | approximately `(-4.80562843e54, 0, 5.37285593e54)` |
| 10,000 | `(NaN, NaN, NaN)` |

The first two rows are historical outputs, not an independently validated oracle.
The latter two demonstrate failure: with `mu = 100`, initial radius 10, and speed
5, the specific energy is 2.5 and this is an outward escape from periapsis. There
is no physical basis for a radius of order `10^54` after 1,000 seconds.

Suggested direction:

- Use an appropriate initial guess and a safeguarded solving strategy for the
  supported conic types and time ranges.
- Check a scaled residual and meaningful absolute/relative tolerances, as well as
  iteration progress. Detect non-finite values and unsuitable derivative values.
- Define explicit non-convergence behavior; do not return a partial solution,
  zero state, or another plausible-looking fallback.
- Apply equivalent convergence requirements to the radius solver. Its failure
  behavior was found by inspection; no separate failing radius case was executed.
- Validate radius root selection and future outgoing SOI crossings while touching
  this area; do not assume a converged root is the desired crossing.

There is also a precision loss inside `_SolveStateAtUniversalAnomaly`:

```csharp
Vector3d vNext = (float)fDot * _r0 + (float)gDot * _v0;
```

Keep both coefficients in double precision. Velocity is subsequently used to
initialize new orbits at SOI transitions. The casts were verified by inspection;
their accumulated effect across many transitions was not measured in this review.

Acceptance checks:

- State at the epoch reproduces the initial state.
- Elliptical propagation returns after a period within justified tolerances.
- Specific energy `|v|^2 / 2 - mu / |r|` and angular momentum `r.Cross(v)` remain
  conserved for ordinary non-collision two-body propagation.
- The escape case above remains finite and physically consistent through 10,000
  seconds, with an independently checked reference or invariant-based bounds.
- Circular, eccentric elliptical, hyperbolic, short/long time offsets, negative
  offsets, and near-parabolic inputs have explicit supported behavior.
- Deliberate non-convergence is reported rather than silently consumed.

## 4. Resetting time does not restore discarded trajectory history

Priority: high. Patch-selection behavior confirmed with a numerical reproduction;
the resulting scene-level reset behavior was established by code inspection.

Relevant code:

- [Universe.cs](../world/Universe.cs): `ResetTime`, `_PhysicsProcess`,
  `_SimulateOrbitables`.
- [Trajectory.cs](../world/orbit/Trajectory.cs): `FilterActivePatches`.

`FilterActivePatches` permanently drops expired patches, and `Universe` replaces
the vessel's orbit with the current patch's orbit. Resetting sets the clock to zero
without restoring the initial orbit or trajectory. After an SOI transition, the
simulation can evaluate a later, different-parent orbit at time zero.

Minimal patch-selection reproduction:

1. Construct any valid orbit and a trajectory containing patch A from time 0 to 5
   and patch B from time 5 with no end. They can use the same orbit for this check.
2. Filter at time 6, then filter that returned trajectory at time 0.
3. The current patch still starts at 5; patch A has been lost.

Suggested direction: retain the required initial state or reconstruct it from
configuration, then reset trajectory state and model state coherently. Recomputing
from the vessel's current orbit alone does not restore its original orbit. Ensure
pending warp requests, dirty-patch notifications, and displayed meshes remain
consistent with the chosen reset semantics. Avoid replacing entity identities
without updating their consumers.

Acceptance checks: compare a reset simulation with a fresh simulation at zero,
including vessel parent body, position, velocity, trajectory, and visuals. Exercise
reset before and after an SOI transition and after an epoch shift.

## 5. Camera rotation mixes displacement with frame time and angle units

Priority: medium. Confirmed by code inspection; no interactive scene check was run.

Relevant code: [CameraController.cs](../world/CameraController.cs), `_Process`
and the `_rotation` initializer.

`mousePosition - _lastMousePosition` already measures displacement since the last
frame. Multiplying this displacement by `delta` makes sensitivity frame-rate
dependent. For the same drag at steady frame rates, 120 FPS produces roughly half
the angular change of 60 FPS.

Apply sensitivity to displacement directly. Godot mouse-motion events expose
relative displacement; choose the event/property appropriate for the viewport and
mouse mode rather than assuming captured-mouse behavior. Retune the sensitivity
when removing `delta` so the existing intended feel is preserved.

The initial `_rotation.Y = 45` is also passed to `Node3D.Rotation`, whose units are
radians. If the intended initial angle is 45 degrees, convert it explicitly or use
a consistent degree-based boundary. Confirm the intended starting orientation.

Acceptance checks: compare equal drags at 30, 60, and 120 FPS; verify initial
orientation, camera focus, zoom, and rotation direction in `world/world.tscn`.

References: [Godot 4.6 mouse motion](https://docs.godotengine.org/en/4.6/classes/class_inputeventmousemotion.html)
and [Node3D rotation](https://docs.godotengine.org/en/4.6/classes/class_node3d.html#class-node3d-property-rotation).

## Recommended implementation order and verification

1. Make propagation reliable and retain double precision (finding 3).
2. Fix epoch continuity using reliable propagated states (finding 2).
3. Add prediction-horizon and truncation handling (finding 1).
4. Restore complete initial state on reset (finding 4).
5. Correct camera input and angle handling (finding 5; independently implementable).

Keep fixes small and coherent. There is currently no dedicated test project; add
meaningful regression checks using existing facilities or a narrowly scoped
harness without introducing a test framework solely for this review. Reproduction
snippets above describe model-level setups; they are not complete standalone
projects. Rebuild the current source before running checks against its assembly.

Historical verification from the original review:

- `dotnet build "Space Game.csproj" --no-restore` succeeded with zero warnings and
  zero errors. This does not establish simulation correctness or scene wiring.
- A temporary external console harness executed the model-level examples against
  the compiled project and GodotSharp assemblies. It used the installed .NET 10
  runtime for the harness; the game project retained its existing targets.
- The temporary harness was not added to the repository. Recreate the checks from
  this document rather than depending on its continued existence.
- No Godot scene was launched. The camera behavior and integrated reset/rendering
  behavior need runtime verification.
- On 2026-11-06, the relevant source was reread to prepare this handoff. The build
  and numerical harness were not rerun for this documentation-only change.

For implementation, follow the repository's required build command and run the
integrated scene when Godot .NET is available. Report measured results, remaining
limitations, and manual checks not run. Do not mark a finding resolved merely
because the project compiles.
