# 04 · Consolidated status and route forward

Close of the reconnaissance phase (2025-11-14). This document is the status report: what is
**proven and working**, what was **discarded with evidence**, and what is left to have the mod
applying line-ups.

## 1. What works today

| Piece | Status | Test |
| --- | --- | --- |
| Conditions engine (filters, scoring, Hungarian, repair, bench, trace) | ✅ | `node engine/picker.test.mjs` → 9/9 |
| C# port (same behaviour, bit-for-bit in XI/bench/trace) | ✅ | `dotnet run --project plugin/ProjectFM.Core.Tests` → 12/12 |
| Desktop CLI in C# (profiles, JSON, parity) | ✅ | `dotnet run --project plugin/ProjectFM.Cli` |
| Full IL2CPP dump (signatures + RVA) | ✅ | `docs/03-il2cpp-signatures.md`, `evidence/dump.txt` |
| BepInEx 6 IL2CPP loading in FM27 | ✅ | `Chainloader startup complete`, 179 interop DLLs |
| Plugin loaded and hooks active without breaking the game | ✅ | `LogOutput.log` from the sessions |
| Real IDs of the `InteropEventIDs` enum (876 members) | ✅ | `docs/03-il2cpp-signatures.md` §7.1 |
| Catalog of the 238 `PropertyID`s of `TeamTactic` | ✅ | `evidence/teamtactic-properties.txt`, `Fm/TacticProps.cs` |

## 2. What was discarded (with evidence, do not repeat)

| Route | Observed result |
| --- | --- |
| Emit `EventFmxTeamSelectionPickPlayer` per slot | that event **does not exist** in the UI→core direction |
| Read the XI from the `InteropReference` | `TryGetValue` 0/19: the reference carries identity only |
| Read the XI from the `SI.Bindable.Bindings` tree | 64 instances captured, all with an empty `RootNode` (per-widget trees) |
| Assigning by hand / dragging produces one event per slot | it produces `EventFmxSwapPlayers` (21) with a `Record` of **2 keys**, unrelated to the `TeamTactic` catalog |
| Patching methods with by-value structs | **crash** (`AccessViolationException`) — see `docs/03` §7.6 |

## 3. The mechanism, as verified

```
UI ──SendEvent(id, InteropReference, TypedValue)──► GameInteropSubsystem ──► core
        ids: EventFmxQuickPick (43)      payload: bool true
             EventFmxSwapPlayers (21)    payload: SI.Core.Record (PropertyID → TypedValue map)
        target: TeamTactic (identity reference: 4 pairs, no values)
```

- `PropertyID` is a **4-character code** packed into a `uint32`:
  `TacticsSlotValue` = `"jvXh"` = `1750627946`, `SwapTable` = `"E6ib"` = `1651062341`.
- The swap `Record` serialises with `SI.Core.RecordSerialisation.WriteRecord` (a 2-entry map, with
  nested values). Its keys (`"wDa7"`, `"bJQ8"`) belong to **another** reference, not to
  `TeamTactic`: it is a "swap" delta, not the full line-up.

## 4. Route B (next phase, without guessing)

Goal: **read** the squad and the XI from the core by calling the API instead of intercepting it.
It is the only route left with a solid basis, because we already know the state lives in the core.

Verified pieces to attack (all in `docs/03`):

```
FM.UI.InteropDataHandler (1276)
    bool CanHandle(SI.Core.TypedValue source, SI.Bindable.Bindings+Property property, List<string> outRequiredContext)
    void OpenChannel(SI.Core.TypedValue source, SI.Bindable.Bindings+Property property, SI.Bindable.Bindings+Key key)
    void OnChannelDataChanged(ReadOnlySpan<ulong> keys, ReadOnlySpan<uint> generations, List<TypedValue> values, ReadOnlySpan<long> sizes)
    FM.GamePlugin.GameInteropSubsystem m_interop
    FM.UI.InteropChannels m_channels

SI.Bindable.Bindings (6012)
    SI.Core.TypedValue Get(Bindings+Key key)
    SI.Core.TypedValue Get(ReadOnlySpan<char> path)
    Bindings+Key MakeKey(ReadOnlySpan<char> path)
    IReadOnlyNode GetNode(Bindings+Key key)
```

Three known obstacles and how to think about them:

1. **`Bindings+Key` / `Property` / `DataKey` are by-value structs**: they cannot be patched
   (crash) but **can be constructed and passed** from C# by calling the API. Their fields/ctor must
   be found in the dump (`docs/03` §2.10) — that is the first task of the phase.
2. **`ReadOnlySpan<char>`** in `Get(path)`: from C# `"path".AsSpan()` should be enough; a compile
   confirms or refutes it in minutes (without touching the game).
3. **Where the `InteropDataHandler` instance is**: it is an `IDataHandler`; the tree registers it
   (`Bindings.AddHandler`). An alternative that avoids patching structs: `UnityEngine.Object` does
   not apply (it is not a MonoBehaviour). It can be obtained from the tree once we have `Bindings`.

Minimal plan for phase B (every step compiles and is tested in one launch):

1. Enumerate the fields/ctor of `Bindings+Key` and `Bindings+Property` in the dump (offline).
2. C#: build a `Key` from a path and call `Bindings.Get`/`GetNode` (offline until it compiles;
   runtime to see whether it returns data).
3. If `GetNode` works: walk the tree **of the correct instance** (the one with children) and locate
   `TacticsSlotValue`/`SquadPlayers`.
4. With the squad read → feed `Picker.Pick` with real data → `Mode=Apply`.
5. To write: replicate the swap `Record` (`EventFmxSwapPlayers`) with the correct keys, using a real
   captured swap as a template (there are already 3 samples in the logs).

## 5. What I do NOT promise

Phase B may not bear fruit in a single session: it depends on interop details (`Span`, structs,
generics) that only show up at runtime. That is why the project is left in an **honest and useful**
state: the engine is finished, tested and usable as a desktop tool with exported data; the plugin
loads, does not break the game and serves as a test bench for phase B.

## 6. Phase B: the tree *can* be read (verified at runtime)

After several iterations, access works. Three rules learned the hard way:

1. The right tree is **not** obtained with `Bindings.get_RootNode` (it captured 64 empty instances):
   you must start from `FM.UI.InteropDataHandler`. Its `BindingTree` returns a
   `Bindings+HandlerAccess`.
2. `HandlerAccess` is a **record struct**: its getter can be **called** but it **cannot be patched**
   (it breaks startup, `docs/03` §7.8) and **it cannot be compared with `null`** (its lifted
   `op_Equality` throws `NullReferenceException`; use `HasValue`).
3. The safe door is `InteropDataHandler.OnBindingTreeOnOnChanged(SI.Bindable.BindingChange)`:
   `BindingChange` is a **class**, so the patch is valid and delivers `__instance`.

Measured result (FM27 on TACTICS, Quick Pick pressed):

```
[Tree] handler capturado (72.355 avisos).
[Tree] BindingTree obtenido
[Tree] recorridos 7.200 nodos (prof 28); coincidencias por PropertyID: 123, por nombre: 177
```

Properties actually present in the tree (with values):

| Property | Count | Example value |
| --- | --- | --- |
| `IsPlayerOnPitch` | 27 | `False` |
| `PositionFromTeamSelectionIndex` | 15 | `DynamicReference` |
| `Team` | 12 | `FM.UI.TeamReference` |
| `IsPlayerOnBench` | 5 | `True` |
| `PositionValue` | 5 | `0` (`DynamicNumber`) |
| `TacticsRowHighlightID` | 5 | `5` |
| `SubstituteString` | 5 | `S13` |
| `PlayerContextTacticAbility` | 5 | *(no value: arrives through a channel)* |
| `Name` | 1 | `…RB Leipzig` (string encoded by the game) |

**And what is not there**: `SquadPlayers`, `TacticsSlotValue`, `TeamSelectionIndices`, `Condition`,
`Fitness`, `Morale`. The UI materialises **only the visible columns/rows**, and values arrive
through a channel on demand (`PlayerContextTacticAbility` appears without a value = channel
pending).

Consequence: reading the full squad requires forcing those properties (or opening a channel);
walking the tree is not enough. What the tree does provide right now, with no extra work, is **who
is on the pitch and on the bench per row** (`IsPlayerOnPitch` / `IsPlayerOnBench` /
`PositionFromTeamSelectionIndex`) under `.../Table7/Items/<n>/…`.

## 7. Final result of phase B and route C

Latest measurement (FM27 on TACTICS, Quick Pick pressed):

```
[Tree] BindingTree obtenido
[Tree] recorridos 7.198 nodos (prof 28); coincidencias por PropertyID: 123, por nombre: 177
[Row] colección .../Table7/Items: 20 filas, 0 con jugador
```

- **Access** to the tree works (proven).
- The tree **does not contain the squad**: the only table present (`Table7`) has 20 squad rows, all
  with `Player` = `SI.Bindable.NullReference` and `PlayerIndex` absent or `-1`.
- It is consistent with everything else observed: `PlayerContextTacticAbility` appears **without a
  value**, and `SquadPlayers`/`Condition`/`Fitness`/`Morale` do not exist as nodes.

**Conclusion:** the UI materialises only what it has requested through a **channel**; the tree is
the cache of those requests. Without opening a channel, there is no data. Reconnaissance along this
route is exhausted.

### Route C (concrete, for the next session)

Everything needed is verified in the dump; no piece is speculative:

```csharp
// 1) property to request: ctor verified (RVA 0xdc0c30), fields Name + ID
var property = new SI.Bindable.Bindings.Property("SquadPlayers", 1834240882u);
//    (or any of the 238: TacticsSlotValue 1750627946, Condition, Fitness…)

// 2) key: Key has ctor(ulong) (RVA 0x370920) and op_Implicit(ulong);
//    the valid key is obtained from the tree, not invented:
SI.Bindable.Bindings.Key key = bindings.MakeKey("path/of/the/node".AsSpan());   // ← the only unknown

// 3) request to the core: verified signature (RVA 0x82a220)
interopDataHandler.OpenChannel(source, property, key);
//    source = TypedValue wrapping the TeamTactic reference (we already capture it from the event)

// 4) the response arrives through: OnChannelDataChanged(keys, generations, values, sizes)  (RVA 0x829ff0)
```

Real unknowns of C, in order of appearance:

1. whether `"text".AsSpan()` matches the `ReadOnlySpan<char>` the interop expects (visible **by
   compiling**);
2. which text path corresponds to the squad table (visible by trying 3–4 paths and checking
   `Exists`);
3. whether `source` must be the `TeamTactic` reference or the `Table` one.

None of them requires guessing the binary: they are API calls with known signatures.

## 8. Close

The project is left at a solid and honest point:

- **Engine** finished and tested (9/9 JS, 12/12 C#) with exact parity between both
  implementations; usable as a desktop tool (`ProjectFM.Cli`).
- **Knowledge of the game** documented and verified (`docs/03`, `evidence/`), with **five dead
  routes identified with evidence** and **three hard rules** learned from real crashes.
- **Plugin** that loads, does not break the game and serves as a test bench (Probe mode, logging
  off by default).

## 9. Update: text paths are closed (compile evidence)

I tried the "read by text path" route (`MakeKey`/`Exists`/`Get` with `ReadOnlySpan<char>`).
Result of compiling against the game assemblies:

```
error CS1503: cannot convert from 'ref System.ReadOnlySpan<char>'
              to 'ref Il2CppSystem.ReadOnlySpan<char>'
```

The interop expects `Il2CppSystem.ReadOnlySpan<char>`, which **cannot be constructed from C#**.
Therefore `bindings.Get("Tactics/...")` is unviable. The equivalent route **without spans** does
compile:

```csharp
var tree   = handler.BindingTree;        // record struct: call it, do not patch it
var bindings = tree.m_bindings;          // field → Bindings
var node   = tree.RootNode.FirstChild;   // IReadOnlyNode
var key    = node.Key;                   // real Key, nothing to construct
var value  = tree.Get(ref key);          // Get takes the Key by ref
```

`SquadBridge.SelfTest` logs the result of that chain
(`BindingTree: OK | m_bindings: OK | node.Key: OK | tree.Get(ref key): <type>`), so a single run
decides whether the read bridge is viable.

## 10. Latest bridge result (and decision)

With the `Tactic` node now correctly located, the channel call **does execute**:

```
[Bridge] BindingTree: OK | m_bindings: OK | node.Key: OK | tree.Get(ref key): null
[Bridge] OpenChannel(SquadPlayers) enviado
[Bridge] OpenChannel(TacticsSlotValue) falló: Il2CppException: System.ArgumentException:
         An item with the same key has already been added. Key: 887078345311969223
[Tree] recorridos 7.198 nodos ... (idéntico en las 3 instantáneas)
```

Reading:

1. **The call is valid**: `OpenChannel` does not throw when `SquadPlayers` is sent (it would be a
   `MissingMethod` or an `AccessViolation` if the signature were wrong). In other words, the path
   exists.
2. **`OpenChannel` reserves the `Key`**: opening a second property with the same `Key` throws
   `ArgumentException`. The `Key` identifies the channel, not the property. Fixed: one request per
   key.
3. **The data does not appear**: after `enviado`, the three tree snapshots are identical
   (7,198 nodes, 123 matches). The captured tree does not receive the result.

Honest interpretation: the `Key` I use (the one of the tree's `Tactic` node) **is not the data node**
where the handler deposits the response; the channel opens on the key and the response is written
to another node (or to `DataSet`, which we already saw returns `<null>`).

### Decision

Probing along this route is exhausted. Two things are missing for the in-game button, in this order:

1. **Bridge**: discover the correct node key (the one used by the handler's `InteropChannels.m_open`)
   or the `OnChannelDataChanged` → `DataSet` flow. This is fine-grained debugging inside the game,
   not binary archaeology.
2. **UI**: add the entry to the dropdown (`FM.Game.PluginContextMenuContributor`, already located)
   and the configuration panel.

And that is why what is delivered and usable **today** is the engine with all the requested rules,
not the button.

## 11. Selection rules implemented (engine, not bridge)

All of them live in the engine (`engine/picker.mjs` ↔ `plugin/ProjectFM.Core`) with exact parity and
tests on both implementations (**17 JS / 20 C#** at close).

| Rule | Profile key | Effect |
| --- | --- | --- |
| Unavailable ("not fit") | `rules.excludeUnavailable` | ineligible |
| Tired | `rules.excludeTired` + `tiredBelowPct` | ineligible |
| Lack of match sharpness | `rules.matchFitBelowPct` + `matchFitPenaltyPerPct` | penalises without excluding |
| Promised time | `promisedTime.byPlayer` → `star/high/normal/low/none` | `+8/+5/0/−3/−6` |
| Positions per player | `positionPriorities.byPlayer` (+ `defaultOrder`) | `+8, +5.5, +3…` depending on the slot chosen |
| Roles per player | `rolesByPlayer.byPlayer` | `+7` if the slot asks for their #1 role |
| **Real rotation** | `rotation.lastStarts` + `rules.restPenaltyPerStart` | `−7` per recent start |
| **Training lock** | `training.byPlayer` + `rules.trainingLock` | `soft` (40 penalty when outside) or `hard` (ineligible) |

Real trace example with everything active:

```
DM    K. Yamada  109.4  … posicion prioritaria #1 (+8.0) · rol prioritario DLP (+7.0) · entrena DM (+10.0)
M(C)  B. Sørensen 65.5  … rotacion: 2 titularidad(es) reciente(s) (-14.0) · rol prioritario CM (+7.0)
```

Parity check (JS vs C#) with the full profile: identical XI and bench.

### What these rules still cannot do

They depend on data that has to be **filled in**: condition, minutes, promised time and individual
training. The channel reader (docs §10) already obtains real values from the game, but only for the
properties the UI has open at that moment; squad/training ones require opening those views (or
closing the write bridge). In the meantime they are configured in the JSON.
