# FM27EasyTeamSelection

BepInEx 6 IL2CPP plugin (`fm.exe`) that adds three buttons to the Tactics screen bar:
`First 11`, `Second 11`, `Complete Squad`.

## Files

| File                | Responsibility                                                        |
| ------------------- | --------------------------------------------------------------------- |
| `Plugin.cs`         | Entry point: config, log sources, registers each patch class.         |
| `PluginConfig.cs`   | `fm27easyteamselection.tactics.cfg`: `Enabled`, `QuickPickLabels`.           |
| `Fm/GamePatches.cs` | Postfixes on `Tick`, `Initialise`, `SendEvent`, bindings tree updates. |
| `Fm/TacticsBar.cs`  | Finds the `Quick Pick` row and builds/rebuilds the three buttons.      |
| `Fm/Selection.cs`   | Selection A/B record and the `SpeakTo` target.                        |
| `Fm/Interop.cs`     | `InteropEventIDs` lookup and `SendEvent` forwarding.                   |
| `Fm/BindingTree.cs` | Single-pass, budgeted walk of the bindings tree.                      |
| `Fm/Ui.cs`          | UI Toolkit helpers (roots, insertion point, style source, text).       |

## Patch safety rules (this build)

- Only patch methods with **no parameters** or **reference parameters**. A patch on a method
  taking a struct by value crashes the game with an Application Error.
- Never walk a `Bindings` tree twice or touch an instance older than ~90 frames: it can
  already be freed by the core and reading it causes an `AccessViolation`.
- `SI.Core.TypedValue` instances are pooled. Build a fresh payload per send.

## Behaviour

- The bar is checked every 45 frames; the buttons are rebuilt when they are missing or when
  the panel is replaced (screen change).
- `First 11` / `Second 11` send `EventFmxSelectTeamSelection` to the panel `SpeakTo` target
  with the same 49-byte record the game sends (index 0 = A, 1 = B).
- `Complete Squad` sends `EventFmxQuickPickUnpickedOnly` with `true`.

## Build

```powershell
dotnet build plugin/FM27EasyTeamSelection -c Release
```

References and deploy target come from `$(GameDir)` (default: the Steam FM27 path), so no
DLLs are vendored in this repo. The build copies `FM27EasyTeamSelection.dll` into
`<GameDir>\BepInEx\plugins` — close the game first.
