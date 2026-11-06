# Godot and simulation guidance

These conventions apply to gameplay code, scenes, resources, and rendering. For C# syntax, also read
[C# formatting and style](CSHARP_STYLE.md).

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
- Prefer `System.Math` and ordinary .NET collections in numerical code. Keep Godot vectors, resources, signals, and
  logging at integration points when practical. Existing `Vector3d` conversions and Godot calls in solvers are
  compatibility points to consider when relevant, not a requirement to spread engine dependencies further.
- Extend the type that already owns a behavior when its responsibility remains coherent. Extract a helper or type
  when it owns a distinct invariant, isolates engine interaction, or has independent reuse. File length alone is
  not a reason to add a new abstraction.
- Use interfaces for a real shared capability, as with `IOrbitable`, or an actual replaceable boundary. Do not add
  one implementation interface per class, generic managers, or dependency containers without a concrete need.
- Pass dependencies into ordinary C# constructors or methods. For scene scripts, prefer typed exported references
  or a documented initialization method. Introduce an autoload only for behavior that genuinely needs that lifetime
  and scope; do not use one merely to avoid passing a dependency.

## Scene initialization and lifetime

- Keep Godot-derived scripts `partial` and match the script filename to its class. Let Godot instantiate scene nodes;
  use `PackedScene.Instantiate<T>()` when creating a scene instance with a known script type.
- Use private `[Export]` fields for Inspector wiring unless callers also need a public API. Export only engine-supported
  types; plain simulation models do not need to become resources solely to cross this boundary.
- Keep scene-dependent work out of constructors and field initializers. Resolve child references and validate required
  exports once they are available, normally in `_Ready`. Missing required wiring should fail with useful context.
- Distinguish model initialization from scene readiness. An `Init(...)` method called before `AddChild` must not assume
  that `_Ready` has run or that the node has a parent or active tree. Store inputs and defer tree-dependent work when
  needed; document any different call-order contract.
- Account for Godot's child-before-parent readiness when subscribing to initialization signals. A consumer that can
  attach after initialization must also be able to obtain the current state; a one-time signal is not persistent state.
- Release dynamically created nodes with `QueueFree()` when their role ends, and remove stale references from caches.
  A managed reference can outlive its native Godot object; when that lifetime is possible, use
  `GodotObject.IsInstanceValid` rather than relying only on a null check.
- Treat loaded materials and other resources as potentially shared. Duplicate a resource before per-instance
  modification when the change must not affect other instances.
- Preserve exported names and scene connections when editing scripts. Renaming `_universe`, for example, can require
  updating serialized references in `world/world.tscn`.

## Signals and state changes

- Use direct method calls for commands to a known dependency. Use signals/events to notify interested consumers of
  completed state changes; subscribers should observe a consistent updated state.
- Use Godot `[Signal]` delegates with the `EventHandler` suffix for scene/editor-facing notifications, and use ordinary
  C# events or return values for engine-independent contracts. Keep Godot signal payloads Variant-compatible; translate
  values at the boundary rather than making a domain model inherit `GodotObject` just to emit it.
- Prefer typed C# event subscriptions over string-based connections. Emit Godot signals through the generated emit
  helpers already used here or `EmitSignal` with generated `SignalName` members.
- Give subscriptions a deliberate lifetime. Explicitly unsubscribe from longer-lived publishers, especially custom
  signals and captured lambdas; do not assume every C# signal connection disconnects automatically. Retain a delegate
  if it will need to be removed.
- Match connection and disconnection points: if a subscription ends in `_ExitTree`, restore it on re-entry when nodes
  can be re-added. `_Ready` normally runs only once, so pairing it with cleanup alone does not cover that case.
- Keep state reads separate from consumption. A method that clears a dirty set or dequeues work must say so in its
  name and contract, as `PopVesselsWithDirtyPatches` does. Avoid multiple consumers silently draining the same work.

## Time, precision, and numerical contracts

- Advance simulation state through `_PhysicsProcess` and pass the chosen simulation time into orbital calculations.
  Use `_Process` for frame-dependent presentation such as camera motion or display refresh. Keep time warp and reset
  policy in the simulation coordinator rather than applying a second time multiplier in views or solvers.
- Preserve the split representation in `UniverseTime`. Prefer `SecondsUntil` and `PlusSeconds` for relative operations;
  collapsing large times into `TotalSeconds` can lose precision. Treat epoch changes as changes of representation
  that should preserve the physical state.
- Keep orbital calculations in `double` and `Vector3d`. Convert to Godot's `Vector3` or `float` where rendering or an
  engine API requires it; avoid early casts that discard precision inside a solver.
- State units, angle conventions, and coordinate frames at API boundaries when they are not obvious. Preserve the
  configured simulation scale; do not assume SI units merely because a formula is gravitational. Keep radians in
  calculations and perform degree conversion where values are authored or displayed.
- Distinguish center-relative positions from absolute simulation positions and node-local/global coordinates. Use
  the existing parent-chain conversion in `OrbitUtils` when appropriate, and explain any orbital-axis conversion.
- Bound iterative work and make convergence thresholds meaningful for the quantity being compared. Define what a
  solver returns or throws when it cannot converge; do not silently present a partial prediction as a complete one.
- Preserve established sentinel meanings, such as a negative `Period` for a non-elliptical orbit, until intentionally
  changing that API. Do not use those values in periodic calculations without checking the supported orbit type.
- Use nullable results or a `Try...` contract for ordinary absence, such as no intercept in a search interval. Use
  exceptions for invalid inputs or violated invariants. Do not catch a numerical failure simply to substitute zero
  position, empty history, or another plausible-looking result. Translate diagnostics into Godot logging at the caller.

## Rendering, input, and cost

- Keep mesh generation and drawing in presentation code such as `OrbitLineDrawer`. Cache geometry until its inputs
  change, then update transforms as needed; do not regenerate an unchanged trajectory merely because another frame
  is drawn. Keep authoritative simulation changes out of `_Draw`.
- In repeated callbacks, avoid unnecessary collection copies, repeated node lookup, and repeated expensive predictions.
  Use existing dirty-state notifications where useful. Add caches, pooling, or lower-level optimizations only for a
  demonstrated cost, with clear invalidation and ownership.
- Use input actions defined in `project.godot` rather than hard-coded physical keys. Prefer `_UnhandledInput` for
  gameplay actions that UI controls should be able to consume; use `_Input` when earlier interception is intentional.
- Keep input translation in scene scripts and expose gameplay commands to the simulation. UI formatting belongs in
  `UserInterface`; drawing details do not belong in the orbital models.

## Checking behavior

- For numerical changes, choose checks relevant to the algorithm: state at the epoch, periodic return, conserved
  quantities within tolerance, parent-frame transitions, epoch-shift continuity, and non-convergence behavior.
- Include boundary cases when affected: circular or near-parabolic orbits, missing parent orbits, open-ended patches,
  time reset, large time warp, and major-unit crossings. Check precision using justified tolerances rather than
  requiring exact floating-point equality.
- For scene changes, check required exports, initialization order, subscriptions, and behavior after rebuilding or
  removing dynamic views. For rendering changes, inspect the affected scene as well as building C#.

## Engine references

Use documentation matching the project's Godot version when engine behavior is uncertain:

- [C# exported properties](https://docs.godotengine.org/en/4.6/tutorials/scripting/c_sharp/c_sharp_exports.html).
- [C# signals and disconnection behavior](https://docs.godotengine.org/en/4.6/tutorials/scripting/c_sharp/c_sharp_signals.html).
- [Lifecycle and processing callbacks](https://docs.godotengine.org/en/4.6/tutorials/scripting/overridable_functions.html).
