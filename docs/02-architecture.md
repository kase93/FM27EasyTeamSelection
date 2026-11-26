# 02 · Architecture of the "Quick Pick with conditions" mod

## Idea

We do not reimplement the game: **we replace the decision** made by Quick Pick and let the game
perform the assignment with its own events (`EventFmxTeamSelectionPickPlayer`).

```
                      ┌──────────────────────────────────────────┐
   user profile       │  Selection engine (rules + scoring)      │  ← testable, no game
   (JSON)  ──────────►│  engine/picker.mjs  →  port to C#         │
                      └───────────────┬──────────────────────────┘
                                      │  XI + bench + explanation
                                      ▼
   ┌───────────────────────────────────────────────────────────────┐
   │ BepInEx plugin (C#) inside FM27                               │
   │  · hook to the Quick Pick button/menu                         │
   │  · reads the squad (attributes, form, condition, minutes, …)  │
   │  · calls the engine                                           │
   │  · emits PickPlayer for every slot (1..11) and the bench      │
   │  · UI Toolkit panel with the breakdown of each decision        │
   └───────────────────────────────────────────────────────────────┘
```

## Layers

### 1. Data layer (`SquadSnapshot`)

A stable contract, independent of the game. One player:

```jsonc
{
  "id": "p17", "name": "C. Duarte", "age": 29,
  "positions": { "ST (C)": 20, "AM (C)": 15 },   // familiarity 0..20 per position
  "ability": 82, "potential": 85,
  "form": 66, "conditionPct": 91, "sharpness": 88, "morale": 0,
  "minutesLast14d": 660, "minutesLast7d": 180,
  "injured": false, "banned": false, "registered": true,
  "clubTrained": false, "homeGrown": false,
  "preferredRole": "AF", "traits": ["Plays With Back To Goal"]
}
```

In the game this is filled from the existing C# API. The signatures are already dumped
(`TacticsTeamSelectionTableReference`, `TacticsTeamSelectionIndexReference`, `RolesData.GetEntry`,
`RoleDataEntry`, and the `TacticsSlot`/`TacticsSlotValue`/`TacticsPositionID`/`TacticsRoleID` keys);
see `docs/03-il2cpp-signatures.md` §2.7–§2.10. The exact per-player path inside the
`SI.Bindable.Bindings` tree still has to be confirmed at runtime; meanwhile the engine is fed from
a JSON snapshot with this same contract (`plugin/README.md`).

### 2. Decision engine (`engine/picker.mjs` → C#)

1. **Hard filters** — injured, suspended, unregistered, familiarity < minimum, condition <
   minimum, user veto.
2. **Score per slot** — weighted average of quality, form, condition, pace, morale and role fit +
   a fine adjustment by familiarity − a penalty for accumulated load.
3. **Optimal global assignment** — Hungarian algorithm (Kuhn-Munkres) over the players×slots
   matrix: it avoids the classic mistake of "best player for each position" when two positions
   compete for the same footballer.
4. **Squad-rule repair** — minimum under-21 and club-trained players, with minimum-cost 1×1 swaps
   (penalising touching the goalkeeper and the striker).
5. **Bench** — backup goalkeeper + cover for each line + best available.
6. **Explainable trace** — why each player is in, alternatives, and the adjustments applied.

All of this is already implemented and tested (`node engine/picker.test.mjs`).

### 3. Game integration (pending runtime verification)

Two hook points, in order of preference:

**A. Hook on the UI action (preferred, and already located)**

- The Quick Pick button/menu lives in FMX (UXML/USS) and its action always ends up in
  `FM.GamePlugin.GameInteropSubsystem.SendEvent(uint eventID, InteropReference objectTo, TypedValue data)`,
  with `eventID` taken from the `FM.GamePlugin.InteropEventIDs` enum (`EventFmxQuickPick*`).
  See `docs/03-il2cpp-signatures.md` §1–§3.
- The plugin patches that function: if the ID is a Quick Pick, it runs its engine and emits
  `EventFmxTeamSelectionPickPlayer` per slot; the game still validates everything (registrations,
  competition rules) when applying the picks.
- Advantage: the original algorithm and the native core are untouched.

**B. Replace the result (fallback)**

- Let the game do its own Quick Pick and rewrite the line-up immediately afterwards, slot by slot,
  with our picks. Uglier visually but much simpler to hook if A is not located quickly.

## User configuration format

`spec/profile.schema.json` + example `examples/profile.liga-esports.json`.

```jsonc
{
  "version": 1,
  "name": "Liga — load-based rotation with academy",
  "weights": { "ability": 0.40, "form": 0.24, "condition": 0.16, "sharpness": 0.08, "morale": 0.04, "roleFit": 0.08 },
  "rules": {
    "minFamiliarity": 15, "minConditionPct": 70,
    "maxMinutesLast14d": 540, "rotationPenaltyPer10Min": 0.8,
    "minYoungstersInXI": 1, "maxAgeYoungster": 21, "minClubTrainedInXI": 4
  },
  "pins": { "st": "p17" },          // "this one, no matter what"
  "vetos": ["p10"]                  // "this one not even in the squad"
}
```

Natural extensions (next iteration, already anticipated in the schema):

- `presets`: "important match", "full rotation", "cup with backups", "derby".
- opponent conditions: `if the opponent plays with fast wingers → defensive full-backs`.
- market conditions: `do not start anyone in transfer negotiations`.
- career conditions: `minutes for young prospects` (a quota per prospect).

## Milestones

| # | Milestone | Status |
| --- | --- | --- |
| 1 | Binary reconnaissance, architecture and hook points | ✅ done (`docs/01-findings.md`) |
| 2 | Conditions engine + schema + tests (+ C# port with exact parity) | ✅ done (`engine/`, `plugin/ProjectFM.Core`) |
| 3 | IL2CPP dump with signatures (REA 6.9.0, metadata v39) | ✅ done (`docs/03-il2cpp-signatures.md`) |
| 4 | Mod environment: BepInEx 6 IL2CPP loading in FM27 | ⏳ BepInEx still has to be installed and `plugin/ProjectFM.Plugin` built |
| 5 | MVP plugin: read squad → engine → apply picks | ⏳ source done; payload and runtime data reading still missing |
| 6 | UI Toolkit panel explaining the XI | pending |
| 7 | Per-competition profiles and presets | pending |

### What changed with milestone 3

The hook point is no longer "find the button's VisualElement": **the whole UI talks to the core
through `FM.GamePlugin.GameInteropSubsystem.SendEvent(uint eventID, InteropReference, TypedValue)`**
and the `EventFmxQuickPick*` members are entries of the `FM.GamePlugin.InteropEventIDs` enum, not
event classes. The plugin patches that function, detects the ID and replaces the decision. See
`docs/03-il2cpp-signatures.md` §1–§3.

### What still has to be confirmed at runtime (not invented)

1. Numeric value of each `EventFmx*` (resolved with `Enum.GetNames/GetValues` inside the plugin).
2. Shape of the `TypedValue` for `EventFmxTeamSelectionPickPlayer` and which `InteropReference` it
   carries.
3. Read path for the squad inside the `SI.Bindable.Bindings` tree.

That is precisely why the plugin starts in `Mode=Probe` with `EmitPicks=false`: it records evidence
in `BepInEx/LogOutput.log` without touching the line-up.
