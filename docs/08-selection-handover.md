# 08 · Handover — closing `First 11` / `Second 11`

Status at the end of the previous session: **everything works except loading saved selections.**

## What is already done and must not be touched
- Buttons in the tactics bar: `First 11`, `Second 11`, `Complete Squad`
  (glued together, 12 px to the left, 14 px before the crest, square corners,
  `alignSelf = Center`). They are injected into the `justify-content-end` row via `Fm/UiLayout.cs`.
- `Complete Squad` works: `EventFmxQuickPickUnpickedOnly` with `TypedValue.Create(true)`.
- Clean project: no training/praise (0 references). Package in `dist/ProjectFM Skin 1.0/`.
- DLL deployed at close: `f08bb3cd3dbe…` (with the physical-click attempt).

## Why `First 11`/`Second 11` still do not work
1. The real event is `EventFmxSelectTeamSelection` with an **opaque** `data = SI.Core.Record`.
2. Forwarding it (captured with `TypedValue.CreateCopyFrom`) **crashes the game** with
   `AccessViolation` (pooled/released payload). It is already disabled.
3. Synthetic UI Toolkit clicks (`ClickEvent`/`PointerDown`) **do not open** FM27's dropdowns.
4. The physical click (`SetCursorPos` + `mouse_event`, `Fm/Physical.cs`) moves the mouse but does
   not open the menu: suspicion = panel vs screen coordinates (DPI/scale) and that you have to
   press the **chevron** (`worldBound.xMax - 12`) instead of the centre of the text.

## Search already done (do not repeat)
In `ui-tactics_assets_all.bundle` there **is no composition** for the "Selection Info" bar or its
menu. There are only `TacticsNavBarTileDescription`, `TeamShapeSelectionTableTileDescription`,
`PlayerSelection*Composition-*`. The bar is generated at runtime from core data
(`TacticsTeamSelectionTopBarData` → `SI.UI.MenuDescription`). The skin is no reference.

## Plan A (15 min) — correct physical click
In `Fm/TacticsBar.cs` → `ClickTextPhysical`:
1. Convert to screen: `x * (Screen.width / panel.width)`, `y * (Screen.height / panel.height)`.
2. Press the chevron: `rect.xMax - 12`, `rect.center.y` (for the dropdown).
3. If it still does not open: `PointerDownEvent` + `PointerUpEvent` **only** on the chevron
   (never chained after a `ClickEvent`: that was the inbox AV).

## Plan B (dedicated session) — without simulating clicks
Capture the `MenuDescription` at runtime and execute the entry:
- Patch `SI.UI.MenuDescription.AddItem(parentID, name, enabled, Action handleInteraction)`
  passing `EntryID` as an `IntPtr` (patching by-value structs crashes).
- Store `name → handleInteraction` for "Use Selection A/B" and call it from the button.
- The delegate already carries the right person/selection inside: no payload is built.
- Risk: the delegate may become stale if the menu is destroyed; revalidate before invoking.

## Available diagnostics
`BepInEx/LogOutput.log` + **F10** (dump of texts, types and UXML `name`s).
Rules learned: `TryCast<T>()` (the declared type is always `VisualElement`), check `panel != null`
before touching an element, and do not dispatch chained UI events.

---

## Status: route A implemented — learning the menu row (no mouse)

**Plan A (physical clicks) discarded** by product decision: `Fm/Physical.cs` no longer exists and
the mod never moves the cursor.

### Verified findings (do not repeat)
- The `Copy of Selection Info` dropdown in the bar is **not** the selections menu: it is the
  **view selector** (Fitness, Stats, Custom Views…). False lead.
- Real menu: **Quick Pick ▾ → Manage Team Line-up → {Save Team Selection, Manage Selection,
  Use Selection A, Use Selection B}**.
- Scale: panel `1680x945` with `Screen` `1920x1080` → factor **1.143** (clicks with unscaled panel
  coordinates fell ~14 % short).
- Submenus open on hover; a physical click sometimes opens and closes them.
- **`SI.UI.MenuDescription.AddItem(…, Action)` is NOT used for this menu**: opening it by hand
  captured nothing and the log never showed the signature. In other words, the original handover's
  Plan B (capturing `handleInteraction` in `AddItem`) **does not work** for these entries.
- The `AddItem(…, EntryConfig&)` overloads **cannot be patched**: Harmony passes the struct by a
  corrupted reference and the game dies with *Application Error* (verified). They are deliberately
  skipped.
- Triggering the `SIClickable` of the Quick Pick `SelectionField` from code **does not open** that
  menu (it does not cause a single call to `AddItem`).

### Current implementation (`Fm/MenuEntries.cs` + `Fm/ClickableRegistry.cs`)
- `ClickableRegistry`: captures the game's `Clickable`/`SIClickable` as they register and allows
  triggering them from code.
- `MenuEntries.Scan()` (every 10 frames) looks for texts containing `selection`/`seleccion`, walks
  up to 4 ancestors comparing the row's **aggregated text** (the label is split: "Use Selection" +
  "A") and, if it matches `use selection …`, stores `text → Clickable`.
- **F10** prints: `[Menu] filas aprendidas`, `textos con 'selection' vistos` and
  `filas vistas no-selección: <texto> @ <cadena> montaje="…"` (the diagnostic that settled
  everything).

### Final result (proven, closes route A)
The rows **are found** (`[Menu] fila "use selection a" sin Clickable capturado`) but **have no
`Clickable`/`SIClickable`**: FM makes them clickable with pointer callbacks registered directly, and
the handler only exists while the menu is open. Therefore they **cannot be stored or invoked
later**: route A is definitively discarded.

Product options if the investigation is not continued: remove `First 11`/`Second 11` and keep only
`Complete Squad` (proven and working).

---

# HANDOVER for a new thread — the *bindings* route

## Goal
Load the saved selection A/B **without UI**: read the selection's `Record` from the tactics panel's
binding tree and send `EventFmxSelectTeamSelection` with that live payload (without copying it:
copying payloads crashed back then).

## Starting point (everything verified in this session)
- UI→core event API: `FM.GamePlugin.GameInteropSubsystem.SendEvent(uint, InteropReference, TypedValue)`
  (the `SendEventPatch` in `Fm/GamePatches.cs` already observes everything).
- `Interop.Send(name, TypedValue)` sends to the last known tactics target.
- Event enum: `evidence/dump.txt` line **306803** (`EventFmxSelectTeamSelection`); there are also
  `EventFmxManageTeamSelection`, `EventFmxSaveTeamSelection*`, `EventFmxDelete/Rename…` but there
  **is no** "load by index" with a simple payload.
- Related UI events: `FM.UI.TacticTeamSelectionDropdownEvent` (line **35134**) carries
  `Target`, `Data`, `Team`, `Position`, `IsInPossession`, `TeamSelectionIndex` (TypedValue).
- Bindings (types in `evidence/dump.txt`):
  - `SI.Bindable.Bindings` line **120384** — `Create`, `Bind`, `Set(Key&, TypedValue, SetFlags)`,
    `m_nodes`, `m_data`, `RootKey`, `RootNode`.
  - `SI.Bindable.BindingSubsystem` line **119699** (almost no public API: constructor/Initialise).
  - `SI.Bindable.BindingRoot` **123766**, `BindingRootComponent` **120968**, `BindingRootCore` **120989**.
  - `SI.Bindable.StreamedTable` **131796** (docs/05 §4 talks about `m_rows` with
    `BindingRoot + VisualElement` pairs).
  - `SI.Bindable.IReadOnlyNode` (Key/Name/Parent), `Bindings+Key`, `Bindings+HandlerAccess`.
- Menu/contributor that creates the rows: `FM.Game.PluginContextMenuContributor` (line **2630**)
  with `PerformAction(ActionID, uint eventID, InteropReference action, TypedValue data, bool check)`,
  `RegisterItem(...)`, `CreateEntryElement(string, string)`, and the closure
  `__c__DisplayClass44_0` (it has `text`, `actionID`, `data`, `entryID` and `_RegisterItem_b__4()`).
  **Careful:** that closure only exists while the menu is open.
- Real layout/scale: panel **1680x945** vs `Screen` **1920x1080** (factor 1.143).

## Proposed plan for the new thread
1. **Probe (1 game cycle):** on F10, walk the visible tree and, for every element with a binding
   root, dump: `Key`/`Name`/path, value type and, for `SI.Core.Record`, its `ToString`/size. Filter
   by paths containing `selection`/`TeamSelection`.
2. With that, locate the node holding saved selections A and B (probably a list of `Record`s by
   index, or `…TeamSelection0/1` nodes).
3. Send `EventFmxSelectTeamSelection(eventID, tacticsTarget, TypedValue.ofTheLiveRecord)` from the
   button, **reusing the binding's `TypedValue`** (not copying it) and revalidating that the node is
   still alive before sending.
4. If the send also needs a context (`TacticTeamSelectionDropdownEventContext`), fill it with
   `TeamSelectionIndex` = 0/1.

## How to iterate fast (commands used in this session)
- Build: `~/.dotnet/dotnet.exe build plugin/ProjectFM.Plugin -c Release -v q --nologo`
- Deploy (fails if the game is open): `node tools/deploy_plugin.mjs`
- Launch: `cmd /c start "" "steam://rungameid/4530370"` (it loads the latest save by itself).
- Log: `C:/Program Files (x86)/Steam/steamapps/common/Football Manager 27/BepInEx/LogOutput.log`
- Close: `taskkill /IM fm.exe` (if the *Save Before You Quit* dialog appears, Yes/No/Cancel are at
  ~(899/952/1006, 588) at 1920x1080; sometimes `taskkill /F` is needed).
- UI dump: **F10** (and F11 in the other plugin).
- Utilities in `work/`: `act.ps1` (click/move/sleep/shot step by step), `fmclick.ps1` (only presses
  if FM is in the foreground), `focus2.ps1`, `shot.ps1`.
- **Watch the focus:** the user plays PoE on the same monitor; check `GetForegroundWindow` before
  any click (that is why `fmclick.ps1` exists).

## Code status at close (compiles and is deployed: `a3fbb14c20b8…`)
- `Fm/TacticsBar.cs`: A/B buttons call `MenuEntries.TryInvoke` (cannot work: see above);
  `Complete Squad` → `EventFmxQuickPickUnpickedOnly` (works).
- `Fm/MenuActions.cs` (patch to `AddItem` with `Action`): **not used for this menu**; it is kept
  because it does no harm and documents the attempt.
- `Fm/ClickableRegistry.cs`: registry of `Clickable` (useful for the probe and for future
  programmatic clicks).
- `Fm/Physical.cs`: **removed** (no mouse).
- Rules learned: do not patch methods with by-reference structs (`EntryConfig&`) → *Application
  Error*; do not chain synthetic events after a `ClickEvent`; `TryCast<T>()` always.


---

# Iteration 2 — the *bindings* route, opened and measured

## New tools (this is what makes the thread fast)
- **File-based command channel** (`Fm/Cmd.cs`): write `work/cmd.txt` (one command per line) and the
  plugin executes it in ~15 frames. Commands:
  - `dump` → snapshot of the bindings tree to `work/bindings.txt`
  - `probe <node>` → find the node by name, describe it and **serialise its Record** (bytes)
  - `list` → describe the saved selections (`TeamSelections`)
  - `select 0|1` → send `EventFmxSelectTeamSelection` with the **live** `TypedValue` from the binding
  - `send <EventName>` → send the event with a null payload to the last tactics target
- **Automatic snapshots** (`Fm/BindingProbe.cs`, every 300 frames, only if a tactics target already
  exists): they write to `work/bindings.txt` (`depth \t path \t propID \t type/asString/...`).
- **`Interop.Configure(Log)` was never called** in `Plugin.cs`: that is why previous sessions saw
  *nothing* from `[Evt]`. Now every `SendEvent` is logged.
- **F10 is no longer useful for testing**: the injected keyboard (`SendKeys`/`keybd_event`) does not
  reach Unity (raw input). Hence the file channel.

## How the bindings tree is read (verified)
- Instance capture: `[HarmonyPatch(typeof(SI.Bindable.Bindings), "Update")]` and
  `"get_RootNode"` (both parameterless; structs are not touched).
- Walk: public field `Bindings.m_root` and, per node, `m_name`, `m_firstChild`, `m_nextSibling`,
  `m_propID.id` and the `Value` property (`SI.Core.TypedValue`). There is no need to construct
  `Bindings+Key` or to use `ReadOnlySpan<char>`.
- **Crash learned:** walking the tree twice (count, then write) kills the game with
  `AccessViolation` (nodes released between passes). Rule: **a single pass**, in-memory buffer, and
  only instances seen in the last ~90 frames. Never touch "old" instances.
- The big tree is a single one (`m_root.m_name == "."`, ~6,900 nodes with Tactics open); the rest of
  the ~678,000 captured instances are per-widget trees with 1 node.

## Big finding: the selections panel opens by event
`Interop.Send("EventFmxManageTeamSelection", TypedValue.Null)` with the last tactics target **opens
the real "Manage Team Selection" dialog** (rows A and B, Delete/Rename/OK). It does not crash and
needs no mouse. With that dialog open the tree materialises:

```
./d6e9c3a5a8ab23b4c97175ee642600bb43/Tactic/TeamSelections      prop=2037073738
    type=List`1  items=2[ DynamicReference, DynamicReference ]
./d6e9.../1/1/items0/0/row   → DynamicReference props=[1903577654, 1886680684]
./d6e9.../1/1/items0/0/row/DisplayValue = "A"
./d6e9.../1/1/items0/1/row/DisplayValue = "B"
./d6e9.../1/listselection   = Null
./d6e9.../Tactic             = TeamTacticReference
```

- Prop `1903577654` = `DisplayValue`; prop `1886680684` = `PropertyValue` (the selection number: the
  node is not bound, so its value is not visible in the tree).
- **The node disappears when the dialog closes**: the `TypedValue` cannot be stored and used later
  (besides, pooled values are released). The payload must be **rebuilt** or the node materialised
  again.
- Sending `EventFmxSelectTeamSelection` with a live item from `TeamSelections` **does not crash**
  (`target=TeamTactic`, `data=DynamicReference`), but no visible change to the eleven was observed;
  ⚠️ *unverified* whether it applied the selection or ignored it (A and B might have matched the
  current eleven).
- The dialog **emits no event**: pressing a row or `OK` produces no `SendEvent`, so it is useless
  for capturing the real payload of the `Use Selection A/B` menu.

## What remains open
- The menu's real payload (`Use Selection A/B`) travels as a `Record`; the natural candidate is
  `Record { 1903577654: "A"|"B", 1886680684: <n> }` (or the equivalent `DynamicReference`).
  The `PropertyValue` of each selection is still missing: try
  `SI.Bindable.VisualFunctionLibrary.GetPropertyValue(DynamicReference)` (it exists, RVA 0x1798110)
  or serialise the item with `RecordSerialisation.WriteRecord` (already implemented:
  `Interop.RecordBytes`, command `probe`).
- Alternative if the payload requires the full `Record`: materialise `TeamSelections` with
  `EventFmxManageTeamSelection` (opens the dialog, not acceptable for the product) or rebuild the
  `DynamicReference` with `new SI.Bindable.DynamicReference(Record)`.
- The `First 11`/`Second 11` buttons still load nothing: `First 11` is **temporarily** wired to the
  probe (`ProbeManageSelections`).

---

# Iteration 3 — RESOLVED: the buttons load A/B

## What the game sends (real payload, captured with the menu by hand)
`EventFmxSelectTeamSelection`, destination **`SpeakTo`** (NOT the tactic) and a `Record` of
**6 properties** (49 bytes). Keys and types (decoded with `work/decode.js`):

| PropertyID | type | A | B |
| --- | --- | --- | --- |
| 541733224 | null | – | – |
| 2053337174 | int8 | -1 | -1 |
| 1936077680 | int32 | **0** | **1** | ← selection index |
| 1114984816 | int32 | 0 | 0 |
| 1114984822 | null | – | – |
| 1633903732 | null | – | – |

Destination identity (same structure as the real one, only the instance id changes):
`825307168:102,<teamId>,1398040932:11,1768169504:1731802697,1886742884:366`

## How it is built in the plugin
- `SI.Core.Record` **derives from `Dictionary<uint, TypedValue>`** → fill it with the indexer
  (`record[key] = TypedValue.Create(...)`). The generic `InsertOrAssign<T>` methods **do not respect
  the value type** (everything is serialised as a single type) → do not use them.
- Destination: the `SpeakTo` node of the bindings tree (`/E/SpeakTo`, depth 2) converted to
  `SI.Interop.InteropReference` with `TryCast`. It is cached after the first hit.
- Send: `GameInteropSubsystem.SendEvent(1349539155, speakTo, payload)` (`Interop.SendTo`).

## Verified in game (captures in `work/shots/`)
- `112-A.png`: after `build 0`, eleven from **selection A** (11 players, empty bench "None
  Selected").
- `113-B.png`: after pressing **Second 11**, eleven from **selection B** (Chupe, M. Young,
  Y. Peterson, Cuenca, Wurmbrand, Sordolas…) — different, bench also empty.
- The log shows `[Sel] destino SpeakTo: 825307168:102,…` and `[Act] enviado EventFmxSelectTeamSelection`.

## Notes
- The payload serialised from the plugin comes out with type `0x11` (a "compact" number) instead of
  the 4-byte `0x02`; **the core accepts it anyway**.
- Types `0x00` = null, `0x11` = 1-byte number, `0x02` = int32, `0x1a` = string (u32 len + chars).
- Reading the bindings tree is still delicate (`AccessViolation` if it is walked while the core is
  releasing it); that is why the destination is looked up **shallowly (depth 12)**, once, and
  cached.
- The `work/cmd.txt` channel is behind `[Debug] Commands = false` by default.

---

# Final status (definition of done met)

Pressing **First 11** / **Second 11** in Tactics loads the saved selection A/B with no menus and no
mouse. Log verified in game:

```
[Sel] destino SpeakTo: 825307168:102,<teamId>,1398040932:11,1768169504:1731802697,1886742884:366
[Act] enviado EventFmxSelectTeamSelection (1349539155) target=… data=type=Record asString="SI.Core.Record"
[Tactics] selección A cargada (EventFmxSelectTeamSelection, destino SpeakTo)
[Tactics] selección B cargada (EventFmxSelectTeamSelection, destino SpeakTo)
```

Captures: `work/shots/121-A.png` (selection A) and `work/shots/122-B.png` (selection B); different
elevens and the bench at "None Selected" (the saved selection does not include substitutes, which is
expected).

## How the code is left
- `Fm/SelectionProbe.cs`: `BuildPayload(index)` (exact Record), `FindSelectTarget` (finds and
  **caches** the `SpeakTo` with a shallow search ≤ 12 levels), `SendBuilt(index)`.
- `Fm/TacticsBar.cs`: the selection buttons call `ApplySavedSelection` → `SendBuilt` and write the
  line `[Tactics] selección X cargada …`. `Complete Squad` still uses
  `EventFmxQuickPickUnpickedOnly`.
- `Fm/BindingProbe.cs`: tree-reading probe (diagnostics and destination only).
- `Fm/Cmd.cs` + `Fm/GeometryProbe.cs`: development tools, **disabled** unless
  `[Debug] Commands = true` in `config/projectfm.inboxfilter.cfg`.
- `MenuEntries.Scan()` is no longer called (it belonged to the discarded menu route) → no more
  `[Menu] fila "use selection a" sin Clickable` warnings in the log.
- `Fm/MenuEntries.cs` / `Fm/MenuActions.cs` / `Fm/ClickableRegistry.cs` are unused and can be deleted
  in a cleanup (they are left untouched so as not to risk `Complete Squad`).


## Known risks (for the future)
- Reading the bindings tree can produce `AccessViolation` if the core releases nodes during the
  walk. Mitigated: shallow search, once, with the destination cached. If the game changes tactic or
  team, `SelectionProbe.ResetTarget()` (not called today; the selections catalog does not change).
- The payload is rebuilt with the 6-property *layout* observed in FM 27.0.1; if a game patch changes
  that Record, it must be captured again (the `[Evt] selección: bytes=…` observer in `Interop`
  already dumps it and `work/decode.js` decodes it).

---

# Iteration 4 — match-day CTD and fix

## Symptom
After using A/B without problems in the first match, days later on the **match day → Team Selection**
screen (`FullScreenTeamSelection`), pressing **First 11** brought up FM's *Application Error* dialog
and the game died.

## Evidence collected
- `BepInEx/ErrorLog.log`: **no managed exception** → **native** failure.
- `LogOutput.log`: **zero lines** for that press → it died inside the handler before the first log
  (payload construction or the serialisation that was used for logging).
- `backtrace/bt-breadcrumbs-*`: last crumb = `FullScreenTeamSelection` panel.
- The `SpeakTo` destination was **cached** from the previous Tactics screen: after switching panels it
  may have been released (and it was used in `IdentityOf`/`SendEvent`).

## Fix (build `2e571946c722…`, verified in 3 matches)
1. **No serialising** on the press path (`RecordBytes` only in debug probes).
2. **Destination resolved on every press**, no cache, with a **shallow search (depth 4)**.
3. **Payload rebuilt on every press** (`TypedValue`s are *pooled*: reusing a released one would be an
   AV).
4. **Step-by-step logs** (`paso 1: payload`, `paso 2: destino`, `paso 3: enviando`) + `catch` with
   `LogError`, so the next failure is located on a single line.

## Rule learned (important for the future)
On a UI press path do **not** call the game's serialisation, do not describe payloads and do not use
references cached across screens. The bindings tree is touched only shallowly and right before the
data is used.

## Status
- Tested by the user: 1st match (A + Complete Squad), 2nd (First 11 + Complete Squad), 3rd
  (Second 11 → First 11 → Complete Squad) — **no CTD and no odd effects**.
- Still pending (optional cleanup): delete `Fm/MenuEntries.cs`, `Fm/MenuActions.cs`,
  `Fm/ClickableRegistry.cs` and the probes (`Cmd`, `GeometryProbe`, `BindingProbe.Dump`) once no more
  captures are needed.

## Distribution package (updated)

- New package **`dist/ProjectFM 1.0/`**: only this project's plugin
  (`plugin/ProjectFM.Plugin.dll`, build `2e571946c722…`), `config/`, `README.txt`, `INSTALAR.cmd`,
  `DESINSTALAR.cmd`, `install.ps1`, `uninstall.ps1`. **It does not copy bundles or skin files**: the
  mod works at runtime, so there is no dependency on Golden Boy.
- `dist/ProjectFM Skin 1.0/` is left as **legacy** (it carried 9 Golden Boy 1.0.4 bundles and an old
  plugin). It can be deleted; it is not part of the product.
- `install.ps1` now writes the real sections into the config (`[Tactics]`, `[Debug]`) and warns if
  `BepInEx\interop` is missing.

## Final package (self-contained)

`dist/ProjectFM 1.0/` (33 MB) contains **everything** needed:

```
plugin/ProjectFM.Plugin.dll                                   build 2e571946c722…
bepinex/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793.zip         loader (only if missing)
config/projectfm.inboxfilter.cfg                              [Tactics] + [Debug]
install.ps1 | uninstall.ps1 | INSTALAR.cmd | DESINSTALAR.cmd
README.txt
```

- `install.ps1`: checks that the game is closed and for admin; installs BepInEx **only if it does not
  exist** (`BepInEx\core\BepInEx.Preloader.dll`), leaves a marker in
  `Backup\bepinex-instalado-por-projectfm.txt`; copies the plugin (backing up the previous one);
  creates/completes the config. It does not touch bundles or skins.
- `uninstall.ps1`: removes/restores the plugin and, if the marker exists, **asks** before deleting
  BepInEx.
- The `.ps1` files are saved with a UTF-8 BOM: without a BOM, PowerShell 5.1 reads them as ANSI and
  an em dash breaks parsing (it happened to us and was detected with `Parser::ParseFile`).
- `dist/ProjectFM Skin 1.0/` is left as legacy (Golden Boy bundles); it is not used.

## Self-contained (nothing outside the project)

- `tools/deploy_plugin.mjs`: discovers the repo via `import.meta.url`; the game can be changed with
  the `FM27_DIR` environment variable.
- `work/*.ps1`: use `$PSScriptRoot` (captures in `work/shots`), no absolute paths.
- Plugin probes (`Cmd`, `BindingProbe`, `Interop.CapturePath`): write to `%TEMP%\projectfm\`
  (`ProbePaths`), so the DLL does not depend on where the repo lives.
- Everything needed is inside: `plugin/lib` (BepInEx + interop), `tools/bepinex/*.zip`, `evidence/`
  (dump/metadata), `tools/`, `work/` and `dist/ProjectFM 1.0` (complete package).
- The only external things by design: the game (`.../Football Manager 27`) and the .NET SDK to build.

## Fix: `Complete Squad` stopped working when A/B was fixed

**Symptom:** after loading A/B without opening menus, `Complete Squad` did nothing.

**Cause:** `EventFmxQuickPickUnpickedOnly` was sent with `Interop.LastTacticTarget`, which is only
filled by **observing** a tactic event from the game (e.g. pressing Quick Pick by hand). Once the
game's Quick Pick was no longer used, that target stayed `null`:
`[Act] EventFmxQuickPickUnpickedOnly: aún no hay destino de táctica observado`.

**Fix:** `SelectionProbe.ResolveTactic()` reads the `TeamTactic` reference from the bindings tree
itself (`_remap0` node, depth 2) and sends with `Interop.SendTo(...)`; if the tree does not provide
it, the observed-target fallback is kept.

Verified in game: `[Tactics] destino _remap0 = 825307168:126,…` →
`[Act] enviado EventFmxQuickPickUnpickedOnly (880307018)` and the bench goes from *0 of 12
(None Selected)* to **12 of 12**.

**Rule:** no button should depend on having used the game's Quick Pick before; every event takes its
target from the tree (`SpeakTo` for selections, `_remap0`/`Tactic` for the tactic).

## Definitive `Complete Squad` fix (SpeakTo target)

`EventFmxQuickPickUnpickedOnly` was sent with `Interop.LastTacticTarget`, which only exists if the
game has emitted a tactic event (e.g. pressing its Quick Pick by hand). Once that step was no longer
needed, the target stayed `null` and the button did nothing (without crashing):
`[Act] EventFmxQuickPickUnpickedOnly: aún no hay destino de táctica observado`.

Solution (the one that works and **does not walk the tree in depth**): send it to **the same target
as the selections**, the `SpeakTo` reference already resolved by `SelectionProbe.ResolveTarget()`:

```csharp
var target = SelectionProbe.ResolveTarget(out var name);   // SpeakTo (search ≤ 4 levels)
Interop.SendTo("EventFmxQuickPickUnpickedOnly", target, TypedValue.Create(true));
// fallback: Interop.Send(...) with the last observed target
```

Verified: `[Tactics] completo los puestos vacíos (destino SpeakTo)` and the bench goes to 12 of 12.

## What must not be done again (verified crashes)

| Attempt | Result |
| --- | --- |
| Walk the tree in depth (`TryFindValue`) from a press, on the match-day screen | `AccessViolation` in `Node.get_m_firstChild` (Application Error) |
| Walk the tree "by exact path" (`root→E→_remap0`) | same AV: the captured instance may be released |
| Read nodes inside the `Bindings.Update/get_RootNode` patch on every frame | **crash on game startup** (reverted) |
| Serialise the payload (`RecordSerialisation`) on the press | native crash with no managed exception (removed) |

Rule: on a press only `SpeakTo` is resolved with a **shallow search ≤ 4 levels** (what has worked
from the start) and the event is sent. No caches across screens and no long walks.

## Pending test (user)

- Match day → Team Selection → First 11 / Second 11 / Complete Squad (where the error appeared).
- After playing a match and advancing days, use them again.
- Alternate A → B → Complete Squad several times in a row.

## Verification in a long session (user, build `48847d0a0560…`)

Counters from that session's `LogOutput.log`:

| Line | Times |
| --- | --- |
| `[Tactics] selección A cargada` | 8 |
| `[Tactics] selección B cargada` | 9 |
| `[Tactics] completo los puestos vacíos` | 7 |
| failures (`aún no hay destino` / `sin destino` / `no pude cargar`) | **0** |

- `BepInEx/ErrorLog.log`: only Steam's 3 lines → **no managed exception**.
- `backtrace/bt-breadcrumbs`: 10 openings of `FullScreenTeamSelection`, 12 `InstantResultPanel`,
  12 `TeamSelectionInfoDialog` → it was used on match day (where the CTD was) without incidents.
- Extra case tested by the user: **edit selection B** (change a player) and then press `Second 11` →
  it loads the edited version. Correct by design: the payload only carries the **index** (0/1) and
  the core reads the current selection.

## Final cleanup (build `2e2a592cdfeb…`)

Deleted the remains of the menu route and of the development probes:

```
Fm/MenuEntries.cs      (learning "Use Selection A/B" rows: discarded)
Fm/MenuActions.cs      (capturing AddItem delegates: not used in this menu)
Fm/ClickableRegistry.cs(Clickable registry: unused)
Fm/Cmd.cs              (file-based command channel)
Fm/GeometryProbe.cs    (geometry/synthetic pointer)
```

`TacticsBar.cs` rewritten down to the essentials (button injection + 3 actions + F10 dump) and
`Plugin.cs`/`HotkeyPatch.cs` without those probes' patches and ticks. What remains:

```
Fm/Interop.cs        UI→core event bridge (SendEvent, SendTo, identities)
Fm/SelectionProbe.cs 6-property payload + SpeakTo target + send
Fm/BindingProbe.cs   the only tree read (resolve SpeakTo, ≤ 4 levels) + dumps
Fm/ProbePaths.cs     diagnostic paths in %TEMP%\projectfm
Fm/TacticsBar.cs     First 11 / Second 11 / Complete Squad buttons
Fm/UiDump, UiLayout, UiTree, Texts   UI Toolkit utilities
```

Verified with the clean build: `2×A`, `4×B`, `2×Complete Squad`, **0 failures**,
`ErrorLog.log` with no exceptions.
