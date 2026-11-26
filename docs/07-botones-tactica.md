# 07 · Buttons in the tactics bar (saved selections + empty positions)

Product goal: on the **Tactics** screen, next to *Quick Pick*, have separate buttons for what is
currently buried in menus:

```
[ A ] [ B ] [ C ] [ D ] [ E ]   [ Unpicked ]
```

- **A…E** — load the game's saved selection (*Use Selection A/B/…* from the
  *Manage Selection* menu).
- **Unpicked** — fill only the positions that are still empty (*Pick Unpicked*).

## Why it is not done in the "skin"

The FM27 skin (folder `Ejemplo/Golden Boy Skin 1.0.4`) is **not** editable text: it is 9 Unity
AssetBundles (`ui-styles_*`, `ui-visualtreeassets_*`, `ui-tileslayouts_*`…) with the UI compiled
in (UI Toolkit). The buttons and their actions are not in XML: the compositions only declare
*grids* of elements, and the actions live in IL2CPP code (`GameAssembly.dll`) and in the native
core. That is why this is done in the plugin, not in the bundles.

## How the plugin does it (`Fm/TacticsBar.cs`, `Fm/EventProbe.cs`)

1. **Anchor**: every 45 frames the UI Toolkit tree (`UIDocument.rootVisualElement`) is walked
   looking for a `Button` whose text is *Quick Pick* (or *Elección rápida* / *Selección rápida* /
   *Acción rápida* / *PickOptions*; configurable in `[Tactics] QuickPickLabels`).
2. **Injection**: UI Toolkit `Button`s are created and inserted **before** the anchor, in the
   same row (`parent.Insert(IndexOf(anchor), …)`). No bundle or USS is touched: each button
   copies the USS classes of the *Quick Pick* button itself (`GetClassesForIteration()`), so it
   inherits the skin's look (Golden Boy included).
3. **Action**: on click, the game event is sent through the API its own UI uses:

   ```csharp
   // FM.GamePlugin.GameInteropSubsystem (docs/03 §1)
   void SendEvent(uint eventID, SI.Interop.InteropReference objectTo, SI.Core.TypedValue data);
   ```

   | Button | Event | Payload |
   | --- | --- | --- |
   | A…E | `EventFmxSelectTeamSelection` | `TypedValue.Create(index)` (0 = A) |
   | Unpicked | `EventFmxQuickPickUnpickedOnly` | `TypedValue.Create(true)` |

   `objectTo` is the tactic reference (**TeamTactic**). The mod does not invent it: it learns it
   from the first tactic `SendEvent` the game itself performs (Quick Pick, instruction changes,
   etc.), which is exactly what `Fm/EventProbe.cs` records.

4. **Lifecycle**: if the user changes screen, the element is detached from the tree and the next
   pass injects the buttons again.

## Diagnostics

| Log | Meaning |
| --- | --- |
| `[Evt] EventFmxQuickPick = 43` | enum IDs resolved at runtime |
| `[Evt] #12 EventFmxQuickPick (43) target=… data=type=Boolean asString="True"` | event observed (reference + payload) |
| `[Tactics] 6 buttons added next to "Quick Pick"` | injection done |
| `[Tactics] could not find the Quick Pick button…` | not on the Tactics screen, or the label differs in your language → add it to `[Tactics] QuickPickLabels` |
| `[Tactics] no tactic target yet…` | click the game's Quick Pick once so the mod learns the reference |
| `[Act] sent EventFmxSelectTeamSelection (…)` | event dispatched |
| `[Act] … failed: …` | the core rejected the payload (the exception type is shown) |

**F10** dumps the visible tree's buttons (text, USS classes and parent) plus the latest events.
With that you can adjust labels or position without restarting blind.

## Configuration (`config/projectfm.inboxfilter.cfg`)

| Key | Default | Meaning |
| --- | --- | --- |
| `Tactics/Enabled` | `true` | add the buttons |
| `Tactics/SelectionCount` | `5` | how many saved selections (A–E) |
| `Tactics/QuickPickLabels` | empty | comma-separated anchor labels |
| `Tactics/UnpickedLabel` | `Sin usar` | text of the empty-positions button |

## Still to verify at runtime

- Exact payload shape of `EventFmxSelectTeamSelection` (the probe records it if you click
  *Use Selection A* in the game menu: that confirms whether it is an index, a selection id or a
  reference).
- That the core accepts `EventFmxQuickPickUnpickedOnly` with no target other than the TeamTactic.

---

## Status (closed): First 11 / Second 11 work

The exact payload shape of `EventFmxSelectTeamSelection` is confirmed (a 6-property Record, the
selection index under key `1936077680`) and the target is the panel's `SpeakTo` reference, not
the tactic. Full detail in `docs/08-handover-selecciones.md` (iteration 3).
