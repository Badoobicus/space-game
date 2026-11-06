# C# formatting and style

These conventions apply to C# code throughout the repository. Engine integration and gameplay architecture belong
in [Godot and simulation guidance](GODOT.md).

Apply these conventions to new or changed code. Do not rename existing members or rewrite surrounding code solely
to make a file conform.

## Formatting and files

- Use four-space indentation and opening braces on their own lines for declarations and control flow.
- Use braces for `if`, `else`, and loop bodies, including single statements.
- Separate logical steps with blank lines. Wrap long signatures, calls, initializers, and expressions for readability;
  do not introduce a new formatter or reformat whole files as part of a behavioral change.
- Put `using` directives at the top of the file: `System` namespaces first, then external namespaces,
  then project namespaces. Avoid `using static` for project utilities and constants.
- Declare at most one top-level type per file and match its filename to its type name. Keep small private supporting
  types nested in their owning class when they have no independent use.
- Follow the surrounding namespace convention. Do not introduce a namespace migration as part of a style change;
  `RootNamespace` in a project file does not put existing types into a namespace.
- Put attributes such as `[Obsolete]` on lines above their declarations.

## Naming

- Use `PascalCase` for types, methods, properties, events, constants, and enum members; use `camelCase` for parameters
  and local variables. Prefix interface names with `I`.
- Use `_camelCase` for private fields, including static fields. Constants retain `PascalCase`.
- Treat abbreviations as words: `RecordId`, `CallbackUri`, and `recordsById`.
- Use descriptive names, plural collection names, and value/key names for lookup maps when helpful, such as
  `itemsById` or `itemIdsByCategoryId`.
- Name methods with a strong, descriptive verb that communicates their behavior. Examples include `Calculate`,
  `Solve`, `Create`, `Generate`, `Load`, and `Retrieve`; choose other verbs when they describe the action more precisely.
  These examples are not a required set of prefixes. Reserve `Get` for reading existing values without I/O or
  substantial calculation. Factories may use the `From...` pattern, such as `TimeSpan.FromSeconds`.
- Name event handlers `On...`, describing the event, such as `OnSelectionChanged`. Ordinary methods use
  `PascalCase` without a leading underscore. Preserve names required by a framework, such as Godot's `_Ready`
  and `_PhysicsProcess` overrides.
- Short mathematical symbols are appropriate inside a formula when their meaning is established nearby. Use
  descriptive names at API boundaries, and explain non-obvious symbols or cite the relevant derivation.

## Member access and organization

- Omit `this.` from instance member access unless it is needed to resolve a name collision, such as a parameter
  shadowing a property. Use `base.` when intentionally calling a base implementation.
- Qualify static utility calls and constants with their declaring type, such as `TextUtils.NormalizeWhitespace`
  and `Constants.MaxRetryCount`.
- Specify access modifiers explicitly. Keep implementation details private and expose only what callers need.
- Preserve member order in existing files unless moving a member is necessary for the change. Place new helpers
  near related methods or overloads, following the file's local organization rather than automatically appending
  or prepending them. In new files, group declarations and methods by responsibility in a readable order.
- Keep supporting helpers with their owner. Use a named `static class` for stateless utilities or all-static
  factories; prefer `Utils` for general utilities unless a responsibility name such as `ExpressionParser`
  or `ImageEncoder` is clearer. Keep factories specific to a model on that model when appropriate.

## Methods and control flow

- Prefer straightforward code that is easy to follow. Use only the indirection and abstraction needed for the
  behavior; neither fewer lines nor shorter methods alone justify a more complicated implementation.
- Reuse existing methods when their contracts fit. Add a helper for a distinct operation or useful shared behavior,
  rather than duplicating an implementation or splitting a clear sequence into trivial forwarding methods.
- Use block bodies and explicit `return` statements for ordinary methods and local functions that return values.
  Concise expression bodies are appropriate for simple properties, operators, and conversion operators.
- Short callbacks may use expression lambdas. Use block lambdas for multiple steps and explicit `return` when
  returning a value from that block. Give multiline or nested lambda parameters descriptive names.
- Use guard clauses to reduce nesting. Keep ternaries simple; use branches or named intermediate values when a
  nested expression hides the decision.
- Prefer readable loops for iterative algorithms, state changes, and complex collection processing. Use LINQ for
  simple transformations when it remains clear and allocation costs are appropriate for the call site.
- Use named arguments when several arguments of the same type could be confused, or when units or meaning are
  otherwise unclear. Object initializers already name their values; do not introduce parameter objects just to
  replace a straightforward call.

## Variables and models

- Use `var` when the initializer makes the type clear; use an explicit type when it communicates useful information,
  particularly for numeric precision. Use target-typed `new(...)` and collection expressions when the target type
  is unambiguous.
- Give intermediate results descriptive local variables instead of reusing an input or local for unrelated meanings.
  Use reassignment where it makes the algorithm clearer, such as iterative calculations and accumulators.
- Mark fields `readonly` when their references or values should not be reassigned. This does not make a referenced
  collection or object immutable. Use `const` only for compile-time constants and `static readonly` for fixed values
  initialized at runtime.
- Construct models with their required values using constructors, factories, or complete object initializers.
  Prefer get-only or `init` properties for values fixed at creation; use `required` when callers must supply an
  initializer value. Editor-assigned dependencies follow the lifecycle rules in the Godot guide.
- Use mutable properties for state that actually changes, such as an item's current quantity. Keep mutation with
  the code responsible for updating that state.
- Choose classes for entities with identity and structs for small values copied by value, such as a range or color.
  Prefer `readonly struct` for new value types whose contents do not change. Records are useful when value equality
  is part of the contract; do not convert identity-based classes to records solely to reduce boilerplate.
- Keep properties cheap and free of observable state changes. Use methods for substantial calculation or mutation.

## Collections and absence

- Expose collection interfaces such as `IReadOnlyList<T>` or `IReadOnlyDictionary<TKey, TValue>` when callers only
  need to inspect data. Keep mutable collections private unless mutation is an intentional part of the model's API.
- Read-only interfaces do not prevent the owner from changing the underlying collection. Use an immutable collection
  such as `ImmutableArray<T>` when a stable snapshot is required, such as an undo entry; avoid copying collections
  on every read without a reason.
- Use empty collections when empty and absent mean the same thing. Use `null` for meaningful absence, such as a
  missing selection or an optional expiration time.
- Check meaningful absence explicitly. Avoid null-conditional access (`?.` or `?[]`) on values required to exist;
  do not hide invalid setup behind no-op behavior or fabricated defaults.
- Express absence honestly in API contracts and checks. Use nullable reference annotations in an enabled nullable
  context; do not change project-wide nullable settings as an incidental style change. Use `!` only when a justified
  invariant guarantees the value is present.

## Comments

- Prefer clear names and structure to inline comments. Add implementation comments sparingly, only when an unusual
  decision, essential assumption, or subtle constraint would otherwise be difficult to understand. Do not narrate
  routine steps or restate the code.
- When changing behavior, update or remove affected comments and documentation so they describe the current contract.
  Do not retain obsolete explanations, commented-out implementations, or historical notes about replaced behavior
  unless they explain a constraint that still applies.
- Document non-obvious public contracts and algorithm limitations when needed. Keep essential formula references
  near the implementation so later changes can be checked against their assumptions.
