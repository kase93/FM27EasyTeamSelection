> **Note:** the code for this feature now lives in its own project:
> <https://github.com/kase93/FM27AutoReadMessages> (plugin `Fm27AutoReadMessages.dll`).
> This document stays here as technical reference (discarded approaches, interop scars).

# 06 · Inbox: mark everything as read automatically

Goal: informational messages must not block the Continue button. Messages that need a reply
stay available (marking as read does not delete them).

## 1. Final solution (verified at runtime)

The plugin **replays the event the ✓ button itself emits**, without touching the UI:

```
EventFmxMarkAllHumanMessagesAsRead (99)
    objectTo = InteropReference "person:<human>"
    data     = TypedValue holding FM.UI.TeamReference (manager context)
```

Implementation: `Fm/InboxMarkAll.cs`.

- It captures the human reference from events the game already emits
  (`EventFmxStoreLastOpenedMessage`) and a `TeamReference` from any event carrying one.
- If the native ✓ happens to fire (manual click), it stores the target plus a copy of the
  payload (`TypedValue.CreateCopyFrom`) and replays that exact payload from then on.
- It re-emits the event every `AutoRead/IntervalSeconds` (default **1 s**).

Evidence that it works (`BepInEx/LogOutput.log`, session of 2026-11-16):

```
[AutoRead] native ✓ payload captured
[AutoRead] EventFmxMarkAllHumanMessagesAsRead sent (1) target=person:1145176065 data=master
[AutoRead] ... sent (150) ...              ← 150+ sends, no crash
```

## 2. Discarded approaches (with evidence, in the order they were tried)

| Approach | Result |
| --- | --- |
| Game message options / subscriptions | they only subscribe **entities** (`Person/Team/Competition/Award/…`), not news categories |
| Editing data (`.fmf`/`.xml`) | `.fmf` files are **zstd** frames; there is no editable news-weight file |
| `EventFmxMarkAllHumanMessagesAsRead` with `objectTo=null` | `NullReferenceException` in `GamePlugin.SendEvent`; marks nothing |
| `EventFmxMarkPortalMessageAsRead` (75) per newsitem | correct payload (`newsitem:…` identity, null `data`) but the UI does not expose those references: the binding tree had 1 newsitem and `m_unreadMessages` came back empty |
| Forcing the **Tasks** tab | it works (`TabGroup.m_buttons.Select`), but it drags the user to Tasks in a loop; left as an option (`Filter/ForceTasksTab=false`) |
| Pressing the ✓ button from code (`Clickable.SimulateSingleClick`) | fires nothing: FM does not use `Clickable` |
| Dispatching `ClickEvent`/`PointerDown`/`PointerUp` to the button | **crashes**: `AccessViolationException` in `VisualElement.SendEvent` (FM rebuilds the bar during the dispatch and the element ends up freed) |

## 3. Technical scars

- **Il2CppInterop returns the declared type**: `ElementAt()` gives `VisualElement`, so
  `element is Button` / `is TabGroup` / `is TextElement` is **always false**. You must use
  `TryCast<T>()`. This cost several attempts (0 buttons, 0 texts, 0 tabs).
- A Harmony `null` is not a C# `null`: it is a proxy with `Pointer == 0`. Dereferencing it
  throws an **uncatchable** `AccessViolationException`: always check `Pointer != IntPtr.Zero`.
- The ✓ tooltip is not in `VisualElement.tooltip` (another component paints it); the button
  is identified by `name` (`MarkAllReadButton`).

## 4. Configuration

| Key | Default | Meaning |
| --- | --- | --- |
| `AutoRead/Enabled` | `true` | replay the "mark all as read" event |
| `AutoRead/IntervalSeconds` | `1` | seconds between sends; `0` = F10 only |
| `Filter/ForceTasksTab` | `false` | keep the panel on the Tasks tab (disabled: it gets in the way) |
| `Filter/MarkAllAsRead` | `false` | obsolete: the UI click was removed because of the AV |

## 5. Limits

- It does not reduce news generation (that lives in `game_plugin.dll`, native).
- The event is sent even when nothing is unread (harmless, but it is traffic every second).
  Possible improvement: read the `Unread (N)` chip as text and only send when `N > 0`.
- If no human reference is captured in a new save, the log says so
  (`[AutoRead] no human reference yet`) and opening Messages once is enough.
