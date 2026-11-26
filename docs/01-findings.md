# 01 · Findings on FM27 (binary reconnaissance)

Everything below was verified against the local installation on **2025-11-14**; it is not
speculation. Every fact states where it comes from so it can be reproduced.

## 1. What FM27 is, technically

| Item | Value |
| --- | --- |
| Installation | `C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27` |
| User data | `%USERPROFILE%\Documents\Sports Interactive\Football Manager 27` |
| Engine | **Unity 6.3** (`6000.3.18f1`), **IL2CPP** backend |
| What is at the root | `fm.exe` (1 MB, launcher), `UnityPlayer.dll` (36 MB), **`GameAssembly.dll` (59 MB, all of the game's C# compiled AOT)**, `fm_Data\` (5.9 GB) |
| Native core | `fm_Data\Plugins\x86_64\game_plugin.dll` (**408 MB**, the game/simulation C++) |
| Game data | `shared\data\*.fmf` (1.9 GB), `data\game_simulation\*.fmf` (354 MB) |
| IL2CPP metadata | `fm_Data\il2cpp_data\Metadata\global-metadata.dat` (15.7 MB, **version 39**) |
| Symbols | `fm_Data\il2cpp_data\il2cpp.usym` (87 MB, including **internal source paths**) |
| DRM / online | `steam_api64.dll` (Steam), EOS SDK and PlayFab (online), Backtrace (crash reporting) |

Two distinct pieces of game code:

1. **`GameAssembly.dll`** → the C# layer (UI and presentation logic), compiled with IL2CPP.
2. **`game_plugin.dll`** → the native core (simulation, database, rules). It exports
   `i_game_plugin_get_instance` and hundreds of
   `simatchplayback__si__match__i_plugin_match_interface_*` symbols.

The Unity app talks to the native core through a marshalled bridge internally called
`IGamePlugin` (`FM.GamePlugin.dll`, `GameInteropSubsystem`, `EventToPlugin`, `EventFromPlugin`).

> ⚠️ Important correction: at first reading it looked like a third-party plugin system.
> **It is not.** `IGamePlugin` is the internal Unity↔core contract. Also,
> `GetPluginDirectoryPath` belongs to Backtrace/crashpad (crash handler names:
> `GetDefaultPathToCrashpadHandler`), not to the game. There is no evidence that the game loads
> mod DLLs.

## 2. Leaked internal source paths (full paths)

`il2cpp.usym` contains build paths for **6,184 `.cs` files**, e.g.:

```
/TeamCity/work/fm27-6000.3.18f1-custom-xcode-26.2/apps/game/packages/com.fm.gameplugin/Runtime/GamePlugin.cs
/TeamCity/work/fm27-6000.3.18f1-custom-xcode-26.2/shared/packages/com.si.lattice/...
/TeamCity/work/fm27-6000.3.18f1-custom-xcode-26.2/shared/packages/com.si.ui/...
Unity/Assets/Scripts/UI/GameModules/TacticTeamSelectionDropdownHandlerModule.cs
Unity/Assets/Scripts/UI/Events/TacticTeamSelectionDropdownEvent.cs
```

Internal packages by file count: `com.si.lattice` (372), `com.si.bindable` (313),
`com.si.core` (144), `com.si.ui` (143), `com.si.citygen` (68), `com.fm.gameplugin` (14).

The UI is organised under `Unity/Assets/Scripts/UI/{Events,GameModules,DataProviders,DataReferences}`,
and **uses Unity UI Toolkit** (real USS class names: `plugin-context-menu-entry-container`,
`plugin-context-menu-entry-text`, `plugin-context-menu-entry-bindings`).

## 3. Quick Pick as it exists today

`global-metadata.dat` contains the identifiers of the Quick Pick menu actions:

```
EventFmxQuickPick                  EventFmxQuickPickBestXI
EventFmxQuickPickEntireTeam        EventFmxQuickPickRolesIP
EventFmxQuickPickRolesOOP          EventFmxQuickPickRotatedSlight
EventFmxQuickPickRotatedMore       EventFmxQuickPickRotatedFull
EventFmxQuickPickUnpickedOnly      EventFmxQuickPickYoungsters
EventFmxCaptainQuickPick           EventFmxPenaltyTakerQuickPick
```

And the per-slot mechanism that assigns/clears each position:

```
EventFmxTeamSelectionPickPlayer               EventFmxTeamSelectionClearPlayer
EventFmxTeamSelectionClearOrPickPlayerAuto    EventFmxTeamSelectionCheckBoxClicked
TacticSelectPlayerForPositionDropdownEventContext
SelectPlayerEvent / SelectPlayerEventContext
ConfirmTeamSelectionEvent / TeamSelectionIndex / TeamSelectionIndiciesInFormation
```

Engineering conclusion: **Quick Pick is a UI action that produces named events, and assigning
each slot is a separate event.** In other words, the button can be intercepted and our own
assignments emitted without touching the simulation.

What does **not** exist: any Quick Pick configuration file under
`Documents\Sports Interactive\Football Manager 27\` (only `tactics`, `views`, search `filters`,
`graphics`, `editor data`, `games`, `matches`…).

## 4. Practical consequence

| Route | Feasibility | Notes |
| --- | --- | --- |
| Data (`.fmf`, `editor data`) | ❌ | allows editing the database, not the selection logic |
| UI Toolkit (UXML/USS) | ⚠️ partial | text/layout changes yes; the pick logic is not in declarative UI |
| **C# runtime hook (BepInEx 6 IL2CPP)** | ✅ recommended | intercept `EventFmxQuickPick*`/`PickPlayer` and emit our selection |
| Native hook in `game_plugin.dll` | ⚠️ possible but expensive | 408 MB of C++, no public symbols, high risk |
| External editor-style app (FMRTE) | ❌ for this | cannot reorder the line-up live |

## 5. Risks and limits to keep in mind

- **BepInEx 6 for Unity 6.3 IL2CPP** is the most fragile link: the IL2CPP interop has to
  recognise this build's v39 metadata.
- Steam + EOS + PlayFab: use the mod **only in offline saves**. A plugin injected into an online
  mode can be considered manipulation; let's not do it.
- Every SI patch (GameAssembly and metadata change per build) forces the hooks to be revalidated.
  That is why the decision engine must live **outside** the hooks, in its own testable layer
  (which is already done in `engine/`).
- No kernel anti-cheat was detected in the game folder, but that guarantees nothing for the
  future.

## 6. Tools used (in `tools/`)

| Script | Purpose |
| --- | --- |
| `meta_header.js` | reads the `global-metadata.dat` header (sanity, version, sections) |
| `extract_sources.js` | extracts the `.cs` paths from `il2cpp.usym` |
| `tree.js` | groups paths by directory to explore the architecture |
| `rea_signatures.js` | C#-like signatures (fields, methods, parameters, RVA) from the REA evidence |
| `dump_cs.js` | full `dump.cs`-style dump (20,024 types, 142,810 methods) |
| `install-bepinex.ps1` | installs BepInEx 6 into FM27 and prepares `plugin/lib` (dry-run by default) |
| `fm27_tokens.txt` / `si_sources.txt` | pre-generated dumps for quick grepping |

Example:

```bash
node tools/tokens.js "…/global-metadata.dat" "quickpick" 6
grep -i teamselection tools/si_sources.txt
```
