# FM27EasyTeamSelection

Three extra buttons on the Football Manager 27 Tactics screen bar, next to "Quick Pick":

| Button           | What it does                                             |
| ---------------- | -------------------------------------------------------- |
| `First 11`       | Loads saved selection A (`EventFmxSelectTeamSelection`)  |
| `Second 11`      | Loads saved selection B                                  |
| `Complete Squad` | Fills only the empty slots (`EventFmxQuickPickUnpickedOnly`) |

![The three buttons in the Tactics action bar](docs/tactics-bar.png)

The buttons copy the USS classes of a real game button, so they follow whatever skin is
installed. The source is picked by scoring (the segmented tab buttons win over the table
cells), pinned on the first screen that has one, and reused everywhere: the bar looks the
same on the Tactics screen and on Review Team Selection. Label widths are measured and
forced as `min-width`, so a fixed segment width from the skin can never clip them.

The simulation is never touched: the plugin only sends the same events the game itself sends.

## Requirements

- Football Manager 27 on Steam (Windows).
- BepInEx 6 IL2CPP installed in the game folder, and the game launched once afterwards: that
  run generates `BepInEx/core` and `BepInEx/interop`, which this project references. Without it
  the build stops with `BepInEx not found in <GameDir>`.
- .NET SDK 8 to build.

## Build

```powershell
dotnet build plugin/FM27EasyTeamSelection -c Release
```

That is the whole workflow. The project references `BepInEx/core` and `BepInEx/interop`
straight from the game install (nothing vendored in this repo) and copies the DLL into
`BepInEx/plugins` as part of the build. Close FM27 first or the copy fails.

Game not in the default Steam path:

```powershell
dotnet build plugin/FM27EasyTeamSelection -c Release -p:GameDir="D:\Games\Football Manager 27"
```

## Configuration

`<game>/BepInEx/config/fm27easyteamselection.tactics.cfg`

- `Enabled` — turn the bar on/off (default `true`).
- `QuickPickLabels` — comma-separated anchor labels for when the bar cannot be found. Empty
  means the built-in list: `Quick Pick`, `Eleccion rapida`, `Seleccion rapida`, `Accion rapida`,
  `PickOptions`.

## Verifying

Open the Tactics screen and look for this line in `<game>/BepInEx/LogOutput.log`:

```
[Tactics] 3 buttons inserted (index N, style from ...)
```

Press a button; the log then shows `[Sel]` (selection) or `[Act]` (event sent) lines.

## Layout

```
plugin/FM27EasyTeamSelection/
  Plugin.cs            BepInEx entry point
  PluginConfig.cs      cfg file binding
  Fm/GamePatches.cs    the game hooks (Tick, Initialise, SendEvent, bindings tree)
  Fm/TacticsBar.cs     the three buttons
  Fm/Selection.cs      selection A/B payload + SpeakTo target
  Fm/Interop.cs        event ids and SendEvent bridge
  Fm/BindingTree.cs    bindings tree walk (SpeakTo lookup)
  Fm/Ui.cs             UI Toolkit helpers
```
