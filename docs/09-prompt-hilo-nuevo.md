# 09 · Prompt for a new thread (the *bindings* approach)

Copy and paste the block below as the first message of a new thread, with the cwd at the
repository root.

---

You are working on the FM27 BepInEx plugin (`plugin/ProjectFM.Plugin`, C# netstandard2.1,
HarmonyX over Il2CppInterop). Before touching anything, read `docs/08-handover-selecciones.md`
in full: it contains everything already verified and discarded in previous sessions (do not
repeat it).

## Goal for this thread
Make the `First 11` and `Second 11` buttons in the Tactics bar load the game's **saved selections
A and B** **without using the mouse and without opening menus**. `Complete Squad` already works
(event `EventFmxQuickPickUnpickedOnly`); do not touch it.

## Verified facts (do not repeat)
- The real menu is `Quick Pick ▾ → Manage Team Line-up → {Save Team Selection, Manage Selection,
  Use Selection A, Use Selection B}`. The `Copy of Selection Info` dropdown is **not** that: it is
  the view selector.
- Physical clicks (moving the cursor) are **forbidden** by product decision. `Fm/Physical.cs` is
  deleted; the mod does not move the mouse.
- `SI.UI.MenuDescription.AddItem(…, Action)` is **not used** for this menu (verified: it is never
  called). The `AddItem(…, EntryConfig&)` overloads **crash the process** when patched.
- The `Use Selection A/B` rows **are locatable** by aggregated text (the label is split into
  “Use Selection” + “A”), but they have **no `Clickable`/`SIClickable`**: FM makes them clickable
  with pointer callbacks and the handler only lives while the menu is open. That is why they
  cannot be captured or invoked later.
- The payload of `EventFmxSelectTeamSelection` is an opaque `SI.Core.Record`. Copying it
  (`TypedValue.CreateCopyFrom`) **crashed** the game back then. Forwarding the event's original
  payload does too (pooled object, already released).

## Approach to explore (the "face")
Read the `Record` of each saved selection from the tactics panel's **binding tree** and send
`EventFmxSelectTeamSelection` with that **live** `TypedValue` (without copying it), revalidating
that the node is still alive before sending.

Starting points (lines of `evidence/dump.txt`):
- `SI.Bindable.Bindings` 120384 (`Create`, `Bind`, `Set(Key&, TypedValue, SetFlags)`, `m_nodes`,
  `m_data`, `RootKey`, `RootNode`), `Bindings+Key`, `Bindings+HandlerAccess`, `IReadOnlyNode`.
- `SI.Bindable.BindingSubsystem` 119699, `BindingRoot` 123766, `BindingRootComponent` 120968,
  `StreamedTable` 131796 (`m_rows` holding `BindingRoot + VisualElement` pairs per docs/05 §4).
- `FM.UI.TacticTeamSelectionDropdownEvent` 35134 (`Target`, `Data`, `Team`, `Position`,
  `IsInPossession`, `TeamSelectionIndex`), `FM.UI.PluginContextMenuContributor` 2630
  (`PerformAction`, `RegisterItem`, closure `__c__DisplayClass44_0` with `text`/`actionID`/`data`).
- Event enum: 306803 (`EventFmxSelectTeamSelection`, `EventFmxManageTeamSelection`, …).
  There is **no** "load by index" event with a simple payload.

Suggested plan:
1. **Probe**: on F10, walk the visible tree and dump, for every element with a binding root, its
   `Key`/`Name`/path, value type and, for `Record`s, size/`ToString`. Filter by paths containing
   `selection`/`TeamSelection`. Goal: locate the node holding selection A and the one holding B.
2. Confirm whether the binding `Record` is **the same** one the event expects (compare with what
   `SendEventPatch`/`Interop.OnSend` captures when the user clicks the entry by hand once).
3. Send the event from the button with the binding's `TypedValue` and `Interop.LastTacticTarget`
   as the target.
4. If context is needed, fill `TacticTeamSelectionDropdownEventContext` with `TeamSelectionIndex`
   = 0/1.

## How to work in this repo
- Build: `~/.dotnet/dotnet.exe build plugin/ProjectFM.Plugin -c Release -v q --nologo`
- Deploy (refuses while the game is open): `node tools/deploy_plugin.mjs`
- Launch FM27: `cmd /c start "" "steam://rungameid/4530370"` (it loads the latest save by itself).
- Log: `<game>/BepInEx/LogOutput.log` (default Steam path:
  `C:/Program Files (x86)/Steam/steamapps/common/Football Manager 27/`).
- Close: `taskkill /IM fm.exe`; if a *Save Before You Quit* prompt appears or the game hangs,
  `taskkill /F`.
- UI dump: **F10**. Utilities in `work/`: `act.ps1`, `fmclick.ps1`, `focus2.ps1`, `shot.ps1`.
- Check `GetForegroundWindow` before any click (see `work/fmclick.ps1`); if FM is not in front,
  do not press anything.
- The user prefers to load the save and press buttons themselves; the agent builds, deploys,
  starts/stops the game and reads the log.

## Rules that cannot be broken
- Never move the mouse or synthesise clicks on game menus.
- Do not patch methods with by-reference structs (`EntryConfig&`): it kills the process.
- Do not copy opaque payloads (`Record`); reuse the live object or do not send.
- Every change: build → deploy → one concrete test → read the log. No blind loops.
- At the end of each iteration, update `docs/08-handover-selecciones.md` with what was verified.

## Definition of done
Clicking `First 11` (or `Second 11`) in Tactics switches the eleven to the saved selection, with
no menus opened and no cursor movement, and it is logged
(`[Tactics] selection A loaded …`). If the probe shows the binding `Record` cannot feed the event,
say so clearly and propose the alternative (or abandoning it) instead of iterating on.
