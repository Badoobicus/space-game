# Repository guidance

This is a Godot C# space simulation. These instructions apply throughout the repository.

Before creating or editing C# code, read:

- [C# formatting and style](docs/agents/CSHARP_STYLE.md).
- [Godot engine guidance](docs/agents/GODOT.md).
- [Space game guidance](docs/agents/SPACE_GAME.md).

For scenes, resources, shaders, and other gameplay changes, read the Godot and space game guides as well.
Apply the guides to new or changed code and avoid unrelated style refactoring.

## Project map

- `world/Universe.cs` coordinates simulation time and state updates through Godot callbacks.
- `world/orbit/` contains orbital models, calculations, and trajectory prediction. `OrbitLineDrawer.cs` is a
  presentation script colocated with this feature.
- `world/celestial_body/` and `world/vessel/` contain simulation entities, their views, and their scenes.
- `world/config/` creates the initial simulation models.
- `world/util/` contains shared numerical types and constants.
- `UniverseView`, `CameraController`, and `UserInterface` connect simulation state to the scene and player input.

Keep related models, views, and scenes near their feature. Follow the existing folder layout rather than creating
parallel architecture layers merely to sort files by type.

## Working practices

- Make the smallest coherent change that fully addresses the request, and preserve unrelated local changes.
  Refactor only where needed to implement the requested behavior or when refactoring is explicitly requested;
  avoid incidental cleanup, file or member shuffling, and new abstractions.
- Make behavior clear through names and structure. Add a comment only when the code still leaves an important
  assumption, constraint, or decision unclear.
- Keep comments and docs focused on current behavior and leave the history of replaced behavior to version control.
  If an older pattern is still in use and readers need to know about it, say where it can be maintained and which
  approach to follow for new work.
- Look for existing functions that already perform the needed work before adding another implementation. Reuse or
  narrowly extend them when their contracts fit, without broadening the task into a general redesign.
- Check the project files for the actual SDK and target frameworks before introducing language or engine features.
  The current project uses `Godot.NET.Sdk/4.6.0`, targets .NET 8 by default, and targets .NET 9 for Android.
- Preserve scene/resource paths, script identities, and `.uid` files when moving or renaming assets. Exported
  member names and signal connections may also require corresponding scene changes.
- Do not edit generated build/import output under `.godot/`, `bin/`, or `obj/`.
- Do not add packages, test frameworks, formatting tools, or broad project-setting changes solely to enforce style.

## Verification

- For C# changes, run `dotnet build "Space Game.csproj"` when the required SDK is available. Report failures or
  unavailable tools accurately; a successful build does not verify scene wiring or runtime behavior.
- For simulation changes, check relevant numerical invariants and edge cases using existing test facilities when
  available. There is currently no dedicated test project. Add automated tests when they provide meaningful
  coverage for the change, without introducing a test framework as an unrelated task.
- For changes involving lifecycle, input, exports, signals, or rendering, run the affected scene in the Godot .NET
  editor when available. Use `world/world.tscn` for the integrated simulation. Describe any manual checks not run.
- For documentation-only changes, check links and consistency; building or launching the game is unnecessary.
