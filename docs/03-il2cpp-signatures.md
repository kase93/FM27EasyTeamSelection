# 03 · IL2CPP signatures of FM27 (milestone 3)

Real dump of the binary with **REA 6.9.0** (`inspect-il2cpp-metadata`, a pure parser for
`global-metadata.dat` v39 plus address binding against `GameAssembly.dll`).

Everything shown here is **observed file content**, not runtime behaviour. Where there is no
evidence, it is stated explicitly (`⚠️ unverified`).

## 0. How it was reproduced

```bash
GAME="/c/Program Files (x86)/Steam/steamapps/common/Football Manager 27"
node ~/.pi/agent/git/github.com/morluto/rea/scripts/rea.mjs inspect-il2cpp-metadata \
  "$GAME/fm_Data/il2cpp_data/Metadata/global-metadata.dat" \
  --binary "$GAME/GameAssembly.dll" \
  --detail summary --evidence_output evidence/il2cpp-metadata.json \
  --ghidra-seeds evidence/ghidra_seeds.txt --format json
```

| Artifact | Value |
| --- | --- |
| metadata | `global-metadata.dat` sha256 `774da150861300aa49ffc462f40b7798a82da1aa664b647babf32faab649d0ed` (15,699,808 B, version **39**) |
| binary | `GameAssembly.dll` sha256 `1152df80de0ae35bff4945cb9196c58e5ec5b53de2138a006c0597522b558303` (59,530,712 B, PE amd64, `image_base 0x180000000`) |

Dump figures (14 s run):

| Metric | Value |
| --- | --- |
| sections / images | 31 / 143 |
| types | 20,024 (6,961 nested) |
| methods | 142,810 → **130,132 with code** (`RVA`), 12,678 `no-body`, 0 `unknown` |
| fields | 91,254 |
| parameters | 136,859 |
| properties / events | 28,982 / 373 |
| string literals | 32,057 |
| code-gen modules | 143 (methodPointers bound 1:1) |

The RVAs let you jump from a method to its code in `GameAssembly.dll` without Il2CppDumper.
Tools added under `tools/`:

```bash
node tools/rea_signatures.js evidence/il2cpp-metadata.json "<type regex>"   # readable signatures
node tools/dump_cs.js evidence/il2cpp-metadata.json evidence/dump.txt --rva # full dump (20 MB)
```

`evidence/` is not versioned (these are large artifacts); regenerate it with the two commands
above.

## 1. Important correction to the `docs/02` design

`docs/02` assumed "named events" (`EventFmxQuickPick*` as event classes). **They are not.**
The dump shows that:

```
FM.GamePlugin.InteropEventIDs      // enum (uint value__) with ~750 members
  EventFmxQuickPick, EventFmxQuickPickRotatedSlight, EventFmxQuickPickRotatedMore,
  EventFmxQuickPickRotatedFull, EventFmxQuickPickYoungsters, EventFmxQuickPickEntireTeam,
  EventFmxQuickPickUnpickedOnly, EventFmxQuickPickBestXI, EventFmxQuickPickRolesIP,
  EventFmxQuickPickRolesOOP,
  EventFmxTeamSelectionPickPlayer, EventFmxTeamSelectionClearPlayer,
  EventFmxTeamSelectionClearOrPickPlayerAuto,
  EventFmxTeamSelectionCheckBoxClicked, EventFmxTeamSelectionCheckBoxUnclicked,
  EventFmxCaptainQuickPick, EventFmxPenaltyTakerQuickPick
```

They are **enum IDs** that travel over the Unity↔core bridge. The real send API:

```csharp
// FM.GamePlugin.GameInteropSubsystem (metadata index 15662)
void SendEvent(uint eventID, SI.Interop.InteropReference objectTo, SI.Core.TypedValue data);   // RVA 0x337450
void SendSicoreEvent(uint eventID);                                                            // RVA 0x337470

// FM.GamePlugin.GamePlugin (15671)
void SendEvent(uint eventID, SI.Interop.InteropReference objectTo, SI.Core.TypedValue data);   // RVA 0x338330

// SI.Interop.EventFromPlugin (19902)  ← events arriving from the core
uint m_id; SI.Core.TypedValue <Value>k__BackingField;

// FM.GamePlugin.GameReceiver (15668)  ← native side
void SendEvent(uint eventID, System.Span<byte> valueBytes);                                    // RVA 0x3391b0
```

`InteropEventIDs` is an enum, so **the numeric value of each ID is not in the metadata dump**
(REA does not project field default values). **They are already resolved and verified at runtime**
by the plugin (`EventIds.Initialise` → `Enum.GetNames/GetValues`), read from the running game on
2025-11-14 (`BepInEx/LogOutput.log`, 876 members):

```
EventFmxQuickPick                  = 43
EventFmxQuickPickBestXI            = 1870228054
EventFmxQuickPickRotatedSlight     = 1415728501
EventFmxQuickPickRotatedMore       = 1248947232
EventFmxQuickPickRotatedFull       = 1985102927
EventFmxQuickPickYoungsters        = 1348630123
EventFmxQuickPickEntireTeam        = 1970829420
EventFmxQuickPickUnpickedOnly      = 880307018
EventFmxQuickPickRolesIP           = 1984196201
EventFmxQuickPickRolesOOP          = 1517700984
EventFmxTeamSelectionPickPlayer    = 826434931
EventFmxTeamSelectionClearPlayer   = 843400759
EventFmxTeamSelectionClearOrPickPlayerAuto = 1817072928
```

> They are not sequential: they are hash-like values. Any code that assumes
> `EventFmxQuickPick + n` is wrong; use the enum by name.

## 2. Signatures of the requested types

### 2.1 `FM.UI.TacticTeamSelectionDropdownHandlerModule` (metadata 2074)

```csharp
System.Action<FM.UI.TacticTeamSelectionDropdownEvent> m_dropdownCallback;
SI.Bindable.PanelID m_playerSelectionPanel;
SI.Bindable.PanelID m_playerInstructionsPanel;

void Awake();                                   // RVA 0x2a52c0
void Init();                                    // RVA 0x8fa510  ← registers m_dropdownCallback
void Destroy();                                 // RVA 0x8fa4c0
void .ctor();                                   // RVA 0x3705d0
```

This is the module that **opens** the per-slot selection panel (`m_playerSelectionPanel`). It does
not decide who plays: it only routes the option chosen in the dropdown.

### 2.2 `FM.UI.ModifyTacticHandlerModule` (metadata 1993)

```csharp
System.Action<FM.UI.ModifyTacticEvent> m_modifyTacticCallback;
System.Action<FM.UI.DeleteTacticEvent> m_deleteTacticCallback;
System.Action<FM.UI.QuickChangeTacticInstructionEvent> m_quickChangeInstructionCallback;
System.Action<FM.UI.RevertPlayerInstructionsEvent> m_revertPlayerInstructionsCallback;
System.Action<FM.UI.AdviceOptionsSelectionEvent> m_adviceOptionsSelectionCallback;
FM.UI.PersonReference m_currentManagerReference;
// + AssetReferenceT<SI.Bindable.PanelID> for dialogs/panels (m_saveTacticDialog, m_tacticsEvaluationCard, …)

void Init();                                                              // RVA 0x8d6cf0
void Destroy();                                                           // RVA 0x8d68f0
void GetCurrentManagerCallback(SI.Bindable.Bindings+Key key, SI.Core.TypedValue value); // RVA 0x8d6ac0
void HandleManageTeamSelectionsFromPlugin(SI.Interop.EventFromPlugin interopEvent);     // RVA 0x8d6b40
void OpenDeleteConfirmationDialog(SI.Interop.InteropReference target);    // RVA 0x8d7050
```

`HandleManageTeamSelectionsFromPlugin` is the only C# point that reacts to an `EventFromPlugin`
from the "manage team selections" family: **it is the exact precedent** for how the game consumes
core events with this shape (useful as a template for our own receivers).

### 2.3 `FM.UI.TacticTeamSelectionDropdownEvent` + `…EventContext` (1702 / 1703)

```csharp
// event (payload consumed by the UI)
SI.Interop.InteropReference Target;
SI.Core.TypedValue Data;
FM.UI.TeamReference Team;
SI.Core.TypedValue Position;             // position index/ID
SI.Core.TypedValue IsInPossession;
SI.Core.TypedValue TeamSelectionIndex;   // ← slot 1..11
void Reset();

// context that fills it from the binding tree
SI.Bindable.BindingPath m_targetHandler, m_teamBinding, m_positionBinding,
                        m_isInPossessionBinding, m_teamSelectionIndexBinding, m_dataToSendBinding;
SI.Interop.InteropReference m_targetReference;  FM.UI.TeamReference m_teamReference;
SI.Core.TypedValue m_positionReference, m_isInPossession, m_teamSelectionIndex;
void FillEvent(FM.UI.TacticTeamSelectionDropdownEvent evt);   // RVA 0x84c5c0
SI.Bindable.Events.EventContextBase Copy();                   // RVA 0x84c4f0
void Serialize(SI.Core.SerializationStream stream);           // RVA 0x84c860
```

### 2.4 `FM.UI.TacticTeamSelectionDropdownOption` (2072) — options enum

```csharp
enum TacticTeamSelectionDropdownOption { Invalid, GoToPlayerSelection, PickPlayer, ClearPlayer, GoToPlayerInstructions }
```

⚠️ Declaration order as observed; numeric values ⚠️ unverified (same limitation as §1: they are
read at runtime with `Enum.GetNames`).

### 2.5 `FM.UI.TacticSelectPlayerForPositionDropdownEventContext` (1704)

```csharp
SI.Bindable.BindingPath m_targetHandler, m_selectedPlayerIndex, m_teamSelectionIndex;
SI.Interop.InteropReference m_targetReference;
SI.Core.TypedValue m_playerIndexValueReference, m_teamSelectionIndexValueReference;

void FillEvent(FM.UI.TacticTeamSelectionDropdownEvent evt);   // RVA 0x84c270
SI.Bindable.Events.EventContextBase Copy();                   // RVA 0x84c1f0
void OnSetup();                                               // RVA 0x84c3b0
void Serialize(SI.Core.SerializationStream stream);           // RVA 0x832d80
```

This confirms the "assign a player to a slot" contract: the **pair**
`(selectedPlayerIndex, teamSelectionIndex)`.

### 2.6 `FM.UI.SelectPlayerEvent` + `…Context` (1673 / 1674)

```csharp
FM.UI.PersonReference NewPlayerReference;
uint Position;                        // formation position ID
FM.UI.TacticReference EditSessionReference;

void FillEvent(FM.UI.SelectPlayerEvent evt);   // RVA 0x848420
```

### 2.7 Selection-table references (`SI.Bindable.Reference`)

All generated with the same contract; the **property inventory is obtained at runtime**:

```csharp
// FM.UI.ITacticsTeamSelectionReference (704) / TacticsTeamSelectionReference (2301)
// TacticsTeamSelectionTableReference (2302) / TacticsTeamSelectionIndexReference (2300)
// TacticsPlayerSelectionReference (2294) / TeamSelectionAdviceEntryReference (1150)
SI.Bindable.Reference.Core.ReferenceID get_Identifier();
bool AcceptsPropertyInternal(uint property);
SI.Bindable.Reference.Core.BindingKind GetPropertyTypeInternal(uint property);
void GetPropertiesInternal(List<SI.Bindable.Reference.Core.PropertyID> properties);
int  GetPropertyCountInternal();
void GetContextsInternal(uint property, List<SI.Bindable.Reference.Core.ContextID> contexts);
bool DerivesFromInternal(uint reference);
XxxReference GetInstance();
```

`AcceptsPropertyInternal` is a `switch` over property IDs: the IDs are in the code (RVA above) and
⚠️ have not been read (no decompiler installed, see §6). At runtime they are enumerated with
`GetProperties(...)` (see §5).

### 2.8 `FM.UI.RolesData` + `FM.UI.RoleDataEntry` (286 / 253)

```csharp
// RolesData
FM.UI.RoleDataEntry[] m_storedInPossessionDataEntryList;
FM.UI.RoleDataEntry[] m_storedOutOfPossessionEntryList;
Dictionary<FM.UI.InPossessionRole, FM.UI.RoleDataEntry>  m_inPossessionRoleLookup;
Dictionary<FM.UI.OutOfPossessionRole, FM.UI.RoleDataEntry> m_outOfPossessionRoleLookup;
FM.UI.RoleDataEntry GetEntry(ulong roleID, bool inPossession);   // RVA 0x9e2a40
void Setup();  void OnEnable();                                  // RVA 0x9e2af0

// RoleDataEntry
uint UID; string m_roleID; string m_pitchGIF; string m_roleMovementIconStyleClass;
SI.Translation.TranslationID m_roleDescriptionTranslation;
FM.UI.RoleLabel[] m_roleLabelsArray;
SI.Translation.TranslationID[] m_rolePlayerInstructions;
FM.UI.InPossessionRole  get_InPossessionRoleID();   // RVA 0x943f70
FM.UI.OutOfPossessionRole get_OutOfPossessionRoleID(); // RVA 0x943fb0
SI.Core.TypedValue GetRoleLabelData();              // RVA 0x943d90
```

`RolesData` provides the rol **name/labels** by `roleID` + phase (IP/OOP), which is what the engine
needs for `roleFit` and to explain the "preferred role".

### 2.9 `TacticsTeamSelectionTable`, `TacticsSlot`, `TacticsSlotValue`

**They are not C# types.** The dump confirms they are **binding keys** (string literals used by the
`SI.Bindable.Bindings` tree). The full block of tactics/team-selection keys (57 literals observed),
the relevant ones:

```
TacticsTeamSelectionTable      TacticsTeamSelectionIndex    TacticsTeamSelectionData
TacticsTeamSelectionForIndex   TacticsTeamSelectionTopBarData
TacticsSlot                    TacticsSlotValue             TacticsSlotDropdown
TacticsSlotForRadioGroup       TacticsGrid                  TacticsGridSquare
TacticsPositionID              TacticsPositionName          TacticsPositionCombined
TacticsPositionReference       TacticsPositionColour        TacticsRoleID
TacticsRoleName                TacticsRoleNameWithIpOop     TacticsRoleIpProficiency
TacticsRoleOopProficiency      TacticsOOPPositionID         TacticsOOPRoleID
TacticsPlayerSelection         TacticsUnavailabilityStatus  TacticsRowHighlightID
TacticsAdviceData              TacticsOopRoleWithFlag       TacticsPanelForcedOpen
TeamSelection                  TeamSelectionIndex           TeamSelections
TeamSelectionIndices           TeamSelectionIndicesInFormation(*)
TeamSelectionFilteredPlayers   TeamSelectionIndexFromPlayer TeamSelectionIndexDropdown
TeamSelectionAdvice            TeamSelectionReason          TeamSelectionCoaches
TeamSelectionMessage           TeamSelectionCancelled       TeamSelectionPrimarySuggestionCoach
```

`(*)` `TeamSelectionIndicesInFormation` appears as a **field of `UxmlSerializedData`**, not as a
literal: the list of slots 1..11 arrives serialised from the UXML.

Player-attribute keys useful for the engine (also literals, observed subset):
`Condition`, `ConditionString`, `Fitness`, `Fatigue`, `Morale`, `MoraleString`, `Form`,
`AverageRating`, `Minutes`, `Appearances`, `Goals`, `InjuredPlayer(s)`, `InjuryAvailability`,
`Ability*` (per area: `AbilityGoalkeeper`, `AbilityCentreBack`, …), `AbilityProgression`,
`Formation`, `FormationOption`, … (~779 literals in the player/team block).

> `TacticAbility` does **not** exist as a key; the UI's "Tactic Ability" column is composed from
> `Ability<Area>`. Do not invent that key.

### 2.10 How those data are read/written: `SI.Bindable.Bindings` (6012)

```csharp
static string BindingsRootCategory, CallbackPartitionCategory;   static char Separator;
SI.Core.TypedValue Get(Bindings+Key key);                        // RVA 0x1731740
SI.Core.TypedValue Get(ReadOnlySpan<char> path);                 // RVA 0x17316b0  ← by text path
Bindings+Key Set(ReadOnlySpan<char> path, TypedValue value, NodeFlags, SetFlags);   // RVA 0x1735960
Bindings+Key MakeKey(ReadOnlySpan<char> path);                   // RVA 0x1732030
bool Exists(ReadOnlySpan<char> path);                            // RVA 0x172faf0
Bindings+Key Bind(ReadOnlySpan<char> path, object owner, ValueChangedCallback cb);  // RVA 0x172ecb0
void Unbind(...); bool TryGetNode(...); IReadOnlyNode GetNode(...);
```

In other words: a **text-path API** (`"TacticsTeamSelectionTable/…"`) with `Separator` as the
separator, plus an opaque `TypedValue`. This is what must be used to read the squad and to write
the XI if the bindings route is preferred over events.

## 3. Consequence for the design (milestone 4/5)

The hook point becomes **a single function with an available instance**:

```csharp
// Harmony IL2CPP patch
[HarmonyPatch(typeof(FM.GamePlugin.GameInteropSubsystem), nameof(FM.GamePlugin.GameInteropSubsystem.SendEvent))]
static bool Prefix(uint eventID, /* InteropReference */ IntPtr objectTo, /* TypedValue */ IntPtr data, GameInteropSubsystem __instance)
```

- detect `eventID == (uint)InteropEventIDs.EventFmxQuickPick*` → do **not** forward: run the engine
  and emit N `EventFmxTeamSelectionPickPlayer` (with a recursion guard);
- alternative B (simpler, without replacing): let the native Quick Pick through and rewrite
  afterwards.

There is no longer any need to "detect the button's VisualElement": the Quick Pick menu button
lives in FMX (UXML/USS + `EventToPluginContext` with an enum `m_id`) and everything ends up in
`SendEvent`.

## 4. What can already be stated about the data contract

| Engine need | Observed source | Status |
| --- | --- | --- |
| slot ↔ player (current XI) | `TacticsTeamSelectionTable` / `TacticsSlotValue` | key confirmed; **`TypedValue` layout unverified** |
| assign player to slot | `EventFmxTeamSelectionPickPlayer` + (`selectedPlayerIndex`, `teamSelectionIndex`) | signatures confirmed |
| clear slot / auto | `EventFmxTeamSelectionClearPlayer` / `…ClearOrPickPlayerAuto` | IDs confirmed |
| attributes/form/condition | `Condition`, `Fitness`, `Form`, `AverageRating`, `Minutes`, `Ability*` keys | keys confirmed; **per-player scope unverified** |
| role per slot (IP/OOP) | `TacticsRoleID`, `TacticsRoleIpProficiency|OopProficiency`, `RolesData.GetEntry` | signatures confirmed |
| add/remove player from the list | `TeamSelectionFilteredPlayers`, `TeamSelectionIndices` | keys confirmed |

## 5. Next verifiable step (runtime, not speculation)

A minimal "probe" plugin (milestone 4) that, without modifying anything, does:

1. ~~`InteropEventIDs` → dump `Enum.GetNames/GetValues`~~ ✅ **done** (§1): the 13 real IDs.
   Verified at runtime: BepInEx `6.0.0-be.793`, plugin `ProjectFM.Plugin` 0.1.0 loaded,
   `[Interop] GameInteropSubsystem.Initialise capturado.`
2. `TacticsTeamSelectionTableReference.GetProperties(...)` and the other `*Reference` types of the
   tactics block → real property/ID inventory (closes §2.7).
3. log of every `GameInteropSubsystem.SendEvent(eventID, …)` during a manual Quick Pick and during
   a manual player-to-slot assignment (`EventProbe` is already in the plugin) → the real payload
   (`TypedValue` + `InteropReference`) the core expects (closes §4).
4. `Bindings.Get("TacticsTeamSelectionTable")` → shape of the data (closes the layout).

With that, the engine can be fed real data and the picks' `SendEvent` stops being an assumption.

## 6. Limitation of this phase (honest)

`rea doctor` confirms that **no decompiler** is available: `ghidra` (`GHIDRA_INSTALL_DIR`
undefined), `ida` (not registered), `hopper` (not installed), `kuna` (not configured) and REA's
native Windows controls are missing (`native/windows/build/rea-windows-x64.node` absent).
That is why this milestone delivers **signatures, types, names and RVAs** (all observed) but **no
pseudocode**. Bringing up Ghidra 12.x (`GHIDRA_INSTALL_DIR`) would unlock
`procedure_pseudo_code` on the RVAs from §2 and allow reading the property IDs and the
`TypedValue` layout statically.

## 7. Runtime evidence (2025-11-14, plugin 0.1.0 on FM27 27.0.1)

First run of the probe inside the game. BepInEx `6.0.0-be.793`, `Chainloader startup complete`,
plugin loaded and the three hooks active.

### 7.1 Quick Pick is a boolean on the tactic

`SendEvent` captured when pressing **Quick Pick**:

```
eventName = EventFmxQuickPick   id = 43
target.id       = TeamTactic:2003981123
target.identity = 825307168:126,1198877028:4264293,1651271022:1,1685218662:402654583
data.isNull     = False
data.type       = Il2CppSystem.Type
data.asString   = True                              ← the payload is bool true
data.asInt      → Il2CppException (not an int)
```

Conclusion: the UI **does not send one command per slot**. It sends a flag (`true`) on the
`TeamTactic` object, and the core does the picking inside. That is why
`EventFmxTeamSelectionPickPlayer` **never appears** in `SendEvent`: it is a *core → UI* event, not
UI → core.

### 7.2 Manual assignment does not travel through `SendEvent` either

A player was assigned to a slot by hand (slot dropdown) and **no `EventFmxTeamSelection*` event was
recorded**. The line-up is edited in the **`SI.Bindable.Bindings` tree** and the rest is
synchronised by the game itself (`InteropDataHandler` ↔ core channels).

Design consequence (it replaces the "emit PickPlayer per slot" plan from `docs/02`):

> The XI is written into the same bindings tree the UI uses. `EventFmxTeamSelectionPickPlayer`
> only serves to *observe*, not to impose.

### 7.3 `TeamTactic` property catalog (238 properties with an ID)

Full dump in `evidence/teamtactic-properties.txt`. The ones relevant to the mod:

| Property | PropertyID | Purpose |
| --- | --- | --- |
| `TacticsSlotValue` | 1750627946 | value/occupant of a slot |
| `TeamSelectionIndices` | 1093823088 | indices of the 11 starters |
| `TeamSelectionIndiciesInFormation` | 896823922 | (sic, game typo) slots in formation |
| `PlayerFromTeamSelectionIndex` | 1129141072 | slot → player |
| `PositionFromTeamSelectionIndex` | 2001486437 | slot → position |
| `PersonByIndex` | 1736074346 | index → person |
| `SquadPlayers` | 1834240882 | squad |
| `FirstTeamPlayers` / `FirstTeamPlayerSlots` | 2020953905 / 1181758796 | eleven and its slots |
| `IsPlayerOnPitch` / `IsPlayerOnBench` | 1785558633 / 2036814659 | per-player state |
| `SwapTable` | 1651062341 | pending swaps |
| `TacticIndexForPlayer` | 2050057042 | player → slot |
| `Team` / `Name` / `Formation` | 1415930221 / 1851878757 / 942940192 | context |
| `PositionValue` / `RoleValue` | 1330991441 / 1902275159 | slot position and role |
| `TacticsSlotDropdown` / `TacticsSlotForRadioGroup` | 1850636904 / 1181641587 | slot UI |

This closes §2.7 (the `PropertyID` inventory) for the tactic reference.

### 7.4 What is left (a single piece)

The `SI.Bindable.Bindings` instance and the text path of the tactic nodes. The probe already patches
`Bindings.get_RootNode()` and can walk the tree with `IReadOnlyNode.FirstChild/NextSibling` +
`Name`/`PropID`/`Value` (all verified in the dump: `docs/03-il2cpp-signatures.md` §2.10). That same
dump yields at once: squad reading, current XI and the exact path to write to.

### 7.5 Routes discarded with evidence (do not repeat them)

These three hypotheses were tried inside the game and **failed**:

| Hypothesis | Test | Result |
| --- | --- | --- |
| The line-up travels in the event's `InteropReference` | `TryGetValue(id, out int)` over the 19 tactic properties of `TeamTactic` | **0/19**: the reference only carries identity (type:id pairs), no values |
| The XI lives in `SI.Bindable.Bindings` | capture every instance via `get_RootNode` (64 candidates) and count nodes | **all empty**: `RootNode` with 0 children and 1 node; they are per-widget trees, populated on demand |
| Manual assignment emits an event of the `TeamSelection` family | log of every `SendEvent` with a target dump | **emits nothing**: neither PickPlayer nor ClearPlayer |

Consequence: the line-up state lives in the **core** and the UI consumes it through the data
channels. The next probe (`ChannelProbe`) instruments exactly that:

```
GameInteropSubsystem.SetData(DataKey, TypedValue)              RVA 0x337520
GameInteropSubsystem.UpdateChannelData(Key, TypedValue)         RVA 0x3378d0
GamePlugin.PerformChannelActions(List<ChannelAction>, …)        RVA 0x338010
GamePlugin.UpdateChannelData(ChannelAction, TypedValue)         RVA 0x3387e0
```

If assigning a player by hand triggers any of them, that is the write path to replicate (and the
mod will not need new events).

### 7.6 Golden rule when patching IL2CPP (learned from a real crash)

The attempt to patch `GameInteropSubsystem.SetData(Bindings+DataKey, TypedValue)` **took the game
down** (`ErrorLog.log`):

```
Fatal error. System.AccessViolationException: Attempted to read or write protected memory.
   at DynamicClass.DMD<FM.GamePlugin.GameInteropSubsystem::SetData>(… DataKey, SI.Core.TypedValue)
   at Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(…)
```

Cause: `SI.Bindable.Bindings+Key`, `+DataKey` and `+SetFlags` are **structs passed by value**.
Harmony generates a dynamic method that cannot marshal them in IL2CPP and corrupts the stack.

| Signature | Patchable with Harmony? |
| --- | --- |
| `SendEvent(uint, InteropReference, TypedValue)` (classes) | ✅ proven |
| `Initialise()` | ✅ proven |
| `get_RootNode()` | ✅ proven |
| `PerformChannelActions(List<ChannelAction>, …)` (classes) | ✅ compiles and loads (probe) |
| `SetData(DataKey, TypedValue)` | ❌ **crash** |
| `UpdateChannelData(Key, TypedValue)` | ❌ **crash** (same cause) |
| Any method with `ReadOnlySpan<char>` / `Key&` / `DataKey&` | ❌ do not patch |

In those cases the type's public API must be **called** instead of intercepted.

### 7.7 The real route: partial updates (`Record`) on `TeamTactic`

With the event probe active, and after a manual assignment + drag + Quick Pick, the log produced
the missing piece:

```
EventFmxSwapPlayers  id = 21   target = TeamTactic   data = SI.Bindable.DynamicReference  (once)
EventFmxSwapPlayers  id = 21   target = TeamTactic   data = SI.Core.Record               (another time)
EventFmxQuickPick    id = 43   target = TeamTactic   data = True (bool)
```

And the signatures from the dump:

```csharp
// SI.Core.Record (14692): PropertyID → TypedValue map
void .ctor();  void .ctor(int capacity);  void .ctor(IDictionary<uint, TypedValue>);
void InsertOrAssign<T>(uint key, T value);

// SI.Bindable.DynamicReference (6069): reference built from a Record
void .ctor(SI.Core.Record properties);
```

Conclusion: **the UI does not send the XI; it sends deltas by PropertyID** inside a `Record`
(which is why `TryGetValue` over the reference returned 0/19: the reference carries only identity,
and the values travel in the payload's `Record`). `EventFmxSwapPlayers` (21) is the
swap/assignment event.

Next probe (`RecordProbe`): read the event's real `Record` with `TryGetValue` over the **238 known
PropertyIDs** (`Fm/TacticProps.cs`, generated from `evidence/teamtactic-properties.txt`) and log
which properties it carries and with what values. That gives the exact recipe to write the XI.

Performance note: `PerformChannelActions` fires **91 times** in a short session (it is a flush per
tick), so it is useless as a discriminator of user action.

### 7.8 Second rule: `record struct`s also break startup (without crashing)

When patching `FM.UI.InteropDataHandler.get_BindingTree()` / `set_BindingTree(HandlerAccess)` the
game **does not crash but stops booting** (it stays in `BootToInit`). `Player.log`:

```
MethodAccessException: Attempt to access method
'UnityEngine.ResourceManagement.ResourceLocations.IResourceLocation.get_ResourceType'
on type 'SI.Bindable.Bindings.HandlerAccess' failed.
  at UnityEngine.AddressableAssets.ResourceLocators.ResourceLocationMap.Locate (...)
  at BootToInit+<Start>d__6.MoveNext ()
```

Cause: `SI.Bindable.Bindings+HandlerAccess` is a **record struct** (it has `PrintMembers` and
`Equals`, but is passed **by value**). Harmony's dynamic method returns the struct incorrectly and
corrupts the return area: an object of another type shows up where Addressables expects an
`IResourceLocation`.

| Member | Real type | Patchable? |
| --- | --- | --- |
| `SI.Bindable.Bindings+HandlerAccess` | record **struct** | ❌ (breaks startup) |
| `SI.Bindable.Bindings+Key` | struct (`ulong m_key`) | ❌ |
| `SI.Bindable.Bindings+Property` | has `Name` + `ID`, ctor | ✅ **constructible** (to call, not to patch) |
| `SI.Bindable.IReadOnlyNode` | interface | used, not patched |

Rule: for structs, **call** the API (constructing them from C#) instead of intercepting it.
The UI tree must be obtained from `Bindings.m_handlers` or from an existing handler, not by
intercepting its property.
