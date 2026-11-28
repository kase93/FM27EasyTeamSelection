# FM27 · Easy Team Selection

BepInEx 6 (IL2CPP) mod for **Football Manager 27** that adds three buttons to the Tactics
action bar, next to `Quick Pick`:

| Button           | What it does                                             |
| ---------------- | -------------------------------------------------------- |
| `First 11`       | Loads saved selection A (`EventFmxSelectTeamSelection`)  |
| `Second 11`      | Loads saved selection B                                  |
| `Complete Squad` | Fills only the empty slots (`EventFmxQuickPickUnpickedOnly`) |

No screen to open: the buttons sit in the bar and send the same events the game sends. The
simulation is never touched.

![The three buttons in the Tactics action bar](docs/tactics-bar.png)

## Install

1. Install [BepInEx 6 IL2CPP](https://github.com/BepInEx/BepInEx/releases) in the game folder
   and launch FM27 once, so `BepInEx/core` and `BepInEx/interop` get generated.
2. Copy `FM27EasyTeamSelection.dll` into `Football Manager 27\BepInEx\plugins\`.
3. Start.

Grab the DLL from the [latest release](../../releases/latest).

## Same look on every screen

The buttons copy the USS classes of a real game button, so they follow whatever skin is
installed, and they look the same on the Tactics screen and on Review Team Selection.

- The source button is scored (the segmented tabs win over table cells) and pinned once.
- Label widths are measured and forced as `min-width`, so a fixed segment width from the
  skin can never clip them.
- Only the outer corners are rounded: the three read as one segmented group.

## Configuration

`<game>/BepInEx/config/fm27easyteamselection.tactics.cfg`

- `Enabled` — turn the bar on/off (default `true`).
- `QuickPickLabels` — anchor labels to look for, comma-separated. Empty means the built-in
  list: `Quick Pick`, `Eleccion rapida`, `Seleccion rapida`, `Accion rapida`, `PickOptions`.

## Build

```bash
~/.dotnet/dotnet.exe build plugin/FM27EasyTeamSelection -c Release
```

It references `BepInEx/core` and `BepInEx/interop` straight from the game install (nothing
vendored) and copies the DLL into `BepInEx\plugins` by itself (if the game is running it warns
and does not break the build). Close FM27 first or the copy fails.

Game not in the default Steam path:

```bash
~/.dotnet/dotnet.exe build plugin/FM27EasyTeamSelection -c Release -p:GameDir="D:\Games\Football Manager 27"
```

## License

MIT · unofficial, not affiliated with Sports Interactive or Sega.
