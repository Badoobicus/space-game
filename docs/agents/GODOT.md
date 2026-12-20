# Godot engine guidance

These conventions apply to gameplay code, scenes, resources, and rendering. For C# syntax, also read
[C# formatting and style](CSHARP_STYLE.md).

## Responsibilities and dependencies

- Keep engine-independent gameplay models and calculations usable without a scene tree. Use node inheritance when
  a type needs node behavior or scene integration.
- Prefer ordinary .NET collections in numerical code. Keep Godot vectors, resources, signals, and logging at
  integration points when practical. `Mathf` is appropriate when double precision is unnecessary.
- Extend the type that already owns a behavior when its responsibility remains coherent. Extract a helper or type
  when it owns a distinct invariant, isolates engine interaction, or has independent reuse. File length alone is
  not a reason to add a new abstraction.
- Use interfaces for a real shared capability or an actual replaceable boundary. Do not add
  one implementation interface per class, generic managers, or dependency containers without a concrete need.
- Pass dependencies into ordinary C# constructors or methods. For scene scripts, prefer typed exported references
  or a documented initialization method. Introduce an autoload only for behavior that genuinely needs that lifetime
  and scope; do not use one merely to avoid passing a dependency.

## Scene initialization and lifetime

- Keep Godot-derived scripts `partial` and match the script filename to its class. Let Godot instantiate scene nodes;
  use `PackedScene.Instantiate<T>()` when creating a scene instance with a known script type.
- Use private `[Export]` fields for Inspector wiring unless callers also need a public API. Export only engine-supported
  types; plain C# models do not need to become resources solely to cross this boundary.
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
- Preserve exported names and scene connections when editing scripts. Update serialized scene references when
  exported members or connected handlers are renamed.

## Signals and state changes

- Use direct method calls for commands to a known dependency. Use signals/events to notify interested consumers of
  completed state changes; subscribers should observe a consistent updated state.
- Use Godot `[Signal]` delegates with the `EventHandler` suffix for scene/editor-facing notifications, and use ordinary
  C# events or return values for engine-independent contracts. Keep Godot signal payloads Variant-compatible; translate
  values at the boundary rather than making a domain model inherit `GodotObject` just to emit it.
- Prefer typed C# event subscriptions over string-based connections. Emit Godot signals through the generated emit
  helpers or `EmitSignal` with generated `SignalName` members.
- Give subscriptions a deliberate lifetime. Explicitly unsubscribe from longer-lived publishers, especially custom
  signals and captured lambdas; do not assume every C# signal connection disconnects automatically. Retain a delegate
  if it will need to be removed.
- Match connection and disconnection points: if a subscription ends in `_ExitTree`, restore it on re-entry when nodes
  can be re-added. `_Ready` normally runs only once, so pairing it with cleanup alone does not cover that case.

## Processing callbacks

- Use `_PhysicsProcess` for updates that require a fixed physics timestep and `_Process` for frame-dependent
  presentation such as camera motion or display refresh.

## Rendering, input, and cost

- Keep mesh generation and drawing in presentation code. Cache geometry until its inputs change, then update
  transforms as needed. Keep authoritative gameplay state changes out of `_Draw`.
- In repeated callbacks, avoid unnecessary collection copies, repeated node lookup, and repeated expensive calculations.
  Use existing dirty-state notifications where useful. Add caches, pooling, or lower-level optimizations only for a
  demonstrated cost, with clear invalidation and ownership.
- Use input actions defined in `project.godot` rather than hard-coded physical keys. Prefer `_UnhandledInput` for
  gameplay actions that UI controls should be able to consume; use `_Input` when earlier interception is intentional.
- Keep input translation and UI formatting in the corresponding scene scripts. Expose gameplay commands to the
  code that owns gameplay state.

## Checking behavior

- For scene changes, check required exports, initialization order, subscriptions, and behavior after rebuilding or
  removing dynamic views. For rendering changes, inspect the affected scene as well as building C#.

## Engine references

Use documentation matching the version of Godot in use when engine behavior is uncertain. The following references
are for Godot 4.6.

- [C# exported properties](https://docs.godotengine.org/en/4.6/tutorials/scripting/c_sharp/c_sharp_exports.html).
- [C# signals and disconnection behavior](https://docs.godotengine.org/en/4.6/tutorials/scripting/c_sharp/c_sharp_signals.html).
- [Lifecycle and processing callbacks](https://docs.godotengine.org/en/4.6/tutorials/scripting/overridable_functions.html).
