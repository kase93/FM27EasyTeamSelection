# 05 · Feasibility of "press a button and apply the XI"

Question: **can the mod write the line-up in FM27 from C#, without touching the native side?**
Analysis date: 2025-11-14. Everything below comes from the dump (`evidence/`) or from tests run
inside the game, not from assumptions.

## 1. The four possible routes

| Route | What it is | Evidence | Verdict |
| --- | --- | --- | --- |
| **A. Event with a `Record`** | replicate `SendEvent(EventFmxSwapPlayers=21, TeamTactic, Record)` | captured while dragging: payload `SI.Core.Record` with 2 four-character keys (`wDa7`, `bJQ8`), **foreign** to the `TeamTactic` catalog; semantics unknown | ⚠️ possible but **opaque**: it forces reverse engineering of the serialised format (78–85 bytes per swap) |
| **B. Automate each slot's `SIDropdown`** | use the public API of the UI control itself | `SI.Bindable.SIDropdown` (6217): `TrySetSelectedValue(TypedValue)` RVA 0x18138b0, `SetSelectedValue(TypedValue)` 0x1811a40, `SetChoicesAndSelectedIndex(List<TypedValue>, int)` 0x1810f80, `get_ChoicesCount()` 0x1815200, `.ctor()` 0x1814900 | ✅ **viable** |
| **C. Write into the bindings tree** | `Bindings.Set(ref Key, TypedValue, SetFlags)` | `node.Key` and `tree.Get(ref key)` already work at runtime; `Set` takes the `Key` by `ref` (it cannot be patched, but it can be called) | ⚠️ possible, but it needs locating the node per slot and **forcing the send to the core**; more unknowns than B |
| **D. Native (`game_plugin.dll`)** | hook into the core | 408 MB of C++ with no public symbols | ❌ out of scope |

## 2. Why B is the right route

`SIDropdown` is **the same control the player uses** to choose who occupies each slot. Its API
explicitly includes methods to set the selection from code:

```csharp
// SI.Bindable.SIDropdown — verified RVAs
void  TrySetSelectedValue(SI.Core.TypedValue value);          // 0x18138b0
void  SetSelectedValue(SI.Core.TypedValue value);             // 0x1811a40
void  SetChoicesAndSelectedIndex(List<TypedValue> list, int index); // 0x1810f80
int   get_ChoicesCount();                                     // 0x1815200
void  SetChoices(List<SI.Core.TypedValue> choices);           // 0x1811090
void  .ctor();                                                // 0x1814900  (patchable → capture)
```

Decisive advantages:

1. **It does not need the data bridge or the core.** When the selection is set, the widget itself
   does what it would do on a click: it updates its bindings and the game follows its normal flow
   (validations, competition rules, synchronisation with the core).
2. **No opaque payloads to build**: it is the control's API, not a binary format.
3. **`SetChoices`/`get_ChoicesCount` give us the candidates per slot** (`List<TypedValue>`), which is
   exactly what the engine needs to decide without reading game attributes.

## 3. Which data are needed and which are not

| Engine need | Available through this route? |
| --- | --- |
| Who can play in each slot (candidates) | ✅ `SIDropdown.SetChoices(List<TypedValue>)` + `get_ChoicesCount()` |
| Identity of each candidate (stable id) | ✅ `TypedValue` → `InteropReference.GetPersistentIdentity()` (already used and working) |
| Suitability order | ✅ the candidate list's own order (the game generates it) |
| Condition / form / minutes | ❌ not exposed (152 open properties, none of them) |
| Rotation, promises, pin/veto, training, priorities | ✅ **from our profile** (`profile.json`), which is where the user defines them |

Product consequence: the mod **does not re-rank by quality** (it would use the game's order, which
already incorporates it) and **applies your rules** on top: rotation (its own memory in
`profile.json`), promised time, vetoes/pins, training lock and position/role priority. It is exactly
what you asked for at the start: "let my conditions decide, not the 12 fixed variants".

## 4. Implementation plan (4 increments, each verifiable)

| # | Increment | Verification |
| --- | --- | --- |
| 1 | `DropdownProbe`: patch `SIDropdown..ctor()` and `SetChoices(List<TypedValue>)`; log how many dropdowns exist and how many options each has | log: `[DD] dropdown #N choices=K` |
| 2 | Map **dropdown ↔ slot**: walk `StreamedTable.m_rows` (`BindingRoot + VisualElement` pairs) and match by pointer (`VisualElement.Pointer`) with the captured dropdowns | log: `slot 3 (D (C)) → dropdown #7` |
| 3 | `Apply`: for each slot, choose a candidate with the engine (profile rules over the candidate list) and call `TrySetSelectedValue` | the XI changes on screen after pressing the button |
| 4 | Persist `rotation.lastStarts` on apply, so rotation works across matches | `profile.json` updated |

## 5. Risks and mitigations

| Risk | Probability | Mitigation |
| --- | --- | --- |
| `m_rows`/pointers do not match the dropdowns | medium | alternative: order of dropdown creation vs row order (S1..S9 come after the 11) |
| `TrySetSelectedValue` does not trigger the UI flow (it only changes the text) | low-medium | try `SetSelectedValue`, and if that fails `SetChoicesAndSelectedIndex` (which does reassign) |
| The slot dropdowns have no `choices` until opened | medium | call `LoadChoices()` (RVA 0x180f630) before reading |
| The game revalidates and rejects (unregistered, suspended) | low | that is the correct behaviour: the game decides; the rejection is logged |
| A new SI patch changes RVAs | certain in the long term | already assumed: revalidated with the dump (milestone 3 repeatable in 15 s) |

## 6. Verdict

**The goal "press a button and have the line-up applied" is viable** through route B, with a known
and accepted limitation: the quality ranking comes from the game (candidate order), while the
**user's conditions** (state, rotation, promises, training, priorities) come from the mod.

There is no need to close the attribute-reading bridge or to decipher `SI.Core.Record`. That work
remains a future improvement (it would allow reordering by real condition/form), not a blocker.

## 7. Result of the write test (closing the analysis)

It was implemented and run inside the game:

1. Capture of the slot dropdowns via `SIDropdown..ctor()` and `SetChoices(List<TypedValue>)`:
   **14 dropdowns**, of which **11 with `choices=26`** (the slots, with the full squad).
2. `Apply`: for each one, `d.TrySetSelectedValue(d.m_choices[0])`:
   **`applied slots: 11`, no exceptions**.
3. Result on screen: **the table still showed "None Selected"**. The field was not filled.

Technical conclusion: `TrySetSelectedValue` / `SetSelectedValue` are **invocable from C# but inert**
when called outside the control's own cycle (they do not trigger the flow that writes to the row's
bindings and, therefore, the game applies nothing). It would require replicating the widget's
internal flow (list events, `SelectionChanged`, row context), that is, rebuilding its state machine.

### Final verdict

| Goal | Status |
| --- | --- |
| Conditions engine with all the user's rules | ✅ finished and tested (17 JS / 20 C#) |
| In-game configuration panel (PickOptions) | ✅ working and persistent |
| Read the game's squad | ⚠️ partial: identifiers yes, attributes no |
| **Apply the line-up with a button** | ❌ **not achieved**: the control's API is inert from outside |

The goal you asked for ("press a button and have it applied") **was not reached** through the routes
verifiable from BepInEx. The remaining options (replicating the widget's state machine, or
deciphering the `Record` the UI sends to the core) are reverse-engineering projects spanning several
sessions, with no guarantee and with a risk of breaking the game on every attempt.
