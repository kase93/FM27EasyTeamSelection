# ProjectFM — UI utilities for Football Manager 27

FM27 mod (BepInEx 6 / IL2CPP) that adds its own buttons to the **Tactics** bar plus a few small
UI conveniences. Everything happens **at runtime on top of UI Toolkit**: it does not modify
bundles, skin files or the simulation.

```
[ First 11 ] [ Second 11 ] [ Complete Squad ]        ← next to "Quick Pick"
```

| Button | What it does | How |
| --- | --- | --- |
| **First 11** | loads saved selection **A** | `EventFmxSelectTeamSelection` with the `Record` the game uses |
| **Second 11** | loads saved selection **B** | same, index 1 |
| **Complete Squad** | fills only the empty positions | `EventFmxQuickPickUnpickedOnly` |

- No menus, no mouse movement, no copying payloads from the game (the `Record` is built).
- Log: `[Tactics] selection A loaded (EventFmxSelectTeamSelection, target SpeakTo)`.
- Exact payload (6 properties / 49 bytes), destination `SpeakTo` and every discarded approach:
  **`docs/08-selection-handover.md`** (start there).

Also: the inbox (Messages) stays in the *Tasks* tab and the mark-as-read ✓ is pressed.

## Layout

```
plugin/ProjectFM.Plugin/          the mod (C# netstandard2.1, HarmonyX over Il2CppInterop)
  Fm/SelectionProbe.cs            loading selections A/B (payload + target + dispatch)
  Fm/TacticsBar.cs                buttons in the tactics bar
  Fm/Interop.cs                   UI→core event bridge (SendEvent observer)
  Fm/BindingProbe.cs, Cmd.cs, …   diagnostic probes (disabled in normal use)
plugin/lib/                       BepInEx 6 + game interop DLLs (not committed; see Building)
tools/                            deployment (deploy_plugin.mjs), IL2CPP signatures, reflect
tools/unity/                      bundle inspectors with UnityPy (Python + UnityPy)
work/                             test scripts (focus, clicks, captures) and utilities
dist/ProjectFM 1.0/               ready-to-install package (plugin + BepInEx + installer)
docs/                             findings, architecture, signatures and handovers (01…09)
```

## Building

The build needs the BepInEx 6 assemblies and the game interop DLLs in `plugin/lib/` and
`plugin/lib/interop/`. They are **not** in this repository (they are BepInEx's and the game's):

1. Download BepInEx 6 (IL2CPP, win-x64) from <https://builds.bepinex.dev/projects/bepinex_be>
   and install it in the game folder once, so `BepInEx/core/` and `BepInEx/interop/` exist.
2. Copy `BepInEx/core/*.dll` to `plugin/lib/` and `BepInEx/interop/*.dll` to
   `plugin/lib/interop/`.

Then:

```bash
~/.dotnet/dotnet.exe build plugin/ProjectFM.Plugin -c Release -v q --nologo
node tools/deploy_plugin.mjs          # refuses to run while FM27 is open
cmd /c start "" "steam://rungameid/4530370"
```

Game log: `<game>/BepInEx/LogOutput.log`. The game path can be overridden with `FM27_DIR=...`
when deploying.

## Distribution package

`dist/ProjectFM 1.0/` (generated): `plugin/ProjectFM.Plugin.dll` + `bepinex/` (BepInEx zip) +
`config/` + `install.ps1`/`uninstall.ps1` + `INSTALAR.cmd`/`DESINSTALAR.cmd` + `README.txt`.
The installer only adds BepInEx when it is missing, copies the plugin and creates the config.

## Documentation

| Doc | Contents |
| --- | --- |
| `docs/01-findings.md` | binary reconnaissance: engine, metadata, hooks, viable routes |
| `docs/02-architecture.md` | layers, selection engine, integration plan |
| `docs/03-il2cpp-signatures.md` | real binary signatures (metadata v39), event IDs, payloads |
| `docs/04-status-and-route-b.md` | consolidated status, discarded routes with evidence, route B/C |
| `docs/05-apply-feasibility.md` | why a button cannot apply the XI from the managed side |
| `docs/06-auto-read.md` | inbox: replaying the mark-all-as-read event |
| `docs/07-tactics-buttons.md` | how the buttons are injected and why |
| `docs/08-selection-handover.md` | **the path to loading A/B without menus** + match-day crash and fix |
| `docs/09-new-thread-prompt.md` | bootstrap prompt for a new thread |

## Legacy (unused, kept for reference)

`engine/` (JS condition engine), `plugin/ProjectFM.Core`, `ProjectFM.Cli`,
`plugin/ProjectFM.Core.Tests`, `spec/`, `examples/`, `data/`, `run-cli.cmd`, `deploy.cmd`:
they belong to the earlier "Quick Pick with conditions" approach, which **never worked**.
The plugin does **not** depend on any of it (`ProjectFM.Plugin.csproj` does not reference
`ProjectFM.Core`).

## Repository layout

Everything needed to build and run is in this repo (plugin source, tools, docs); the
distribution package is generated under `dist/`.
