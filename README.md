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

Requires **BepInEx 6 (IL2CPP)** already installed in the game folder.

1. Copy `FM27EasyTeamSelection.dll` into `Football Manager 27\BepInEx\plugins\`.
2. Start the game.

Grab the DLL from the [latest release](../../releases/latest).

## License

MIT · unofficial, not affiliated with Sports Interactive or Sega.
