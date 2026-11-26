# 03 · Firmas IL2CPP de FM27 (hito 3)

Volcado real del binario con **REA 6.9.0** (`inspect-il2cpp-metadata`, parser puro de
`global-metadata.dat` v39 + enlazado de direcciones contra `GameAssembly.dll`).

Todo lo que aparece aquí es **contenido observado del fichero**, no comportamiento en
runtime. Donde no hay evidencia, se dice explícitamente (`⚠️ sin verificar`).

## 0. Cómo se reprodujo

```bash
GAME="/c/Program Files (x86)/Steam/steamapps/common/Football Manager 27"
node ~/.pi/agent/git/github.com/morluto/rea/scripts/rea.mjs inspect-il2cpp-metadata \
  "$GAME/fm_Data/il2cpp_data/Metadata/global-metadata.dat" \
  --binary "$GAME/GameAssembly.dll" \
  --detail summary --evidence_output evidence/il2cpp-metadata.json \
  --ghidra-seeds evidence/ghidra_seeds.txt --format json
```

| Artefacto | Valor |
| --- | --- |
| metadata | `global-metadata.dat` sha256 `774da150861300aa49ffc462f40b7798a82da1aa664b647babf32faab649d0ed` (15 699 808 B, versión **39**) |
| binario | `GameAssembly.dll` sha256 `1152df80de0ae35bff4945cb9196c58e5ec5b53de2138a006c0597522b558303` (59 530 712 B, PE amd64, `image_base 0x180000000`) |

Cifras del volcado (14 s de ejecución):

| Métrica | Valor |
| --- | --- |
| secciones / imágenes | 31 / 143 |
| tipos | 20 024 (6 961 anidados) |
| métodos | 142 810 → **130 132 con código** (`RVA`), 12 678 `no-body`, 0 `unknown` |
| campos | 91 254 |
| parámetros | 136 859 |
| propiedades / eventos | 28 982 / 373 |
| literales de cadena | 32 057 |
| code-gen modules | 143 (methodPointers enlazados 1:1) |

Los RVAs permiten saltar de un método a su código en `GameAssembly.dll` sin Il2CppDumper.
Herramientas añadidas en `tools/`:

```bash
node tools/rea_signatures.js evidence/il2cpp-metadata.json "<regex de tipos>"   # firmas legibles
node tools/dump_cs.js evidence/il2cpp-metadata.json evidence/dump.txt --rva     # volcado completo (20 MB)
```

`evidence/` no se versiona (son artefactos grandes); se regeneran con los dos comandos de arriba.

## 1. Corrección importante al diseño de `docs/02`

`docs/02` suponía "eventos con nombre" (`EventFmxQuickPick*` como clases de evento). **No lo son.**
El volcado demuestra que:

```
FM.GamePlugin.InteropEventIDs      // enum (uint value__) con ~750 miembros
  EventFmxQuickPick, EventFmxQuickPickRotatedSlight, EventFmxQuickPickRotatedMore,
  EventFmxQuickPickRotatedFull, EventFmxQuickPickYoungsters, EventFmxQuickPickEntireTeam,
  EventFmxQuickPickUnpickedOnly, EventFmxQuickPickBestXI, EventFmxQuickPickRolesIP,
  EventFmxQuickPickRolesOOP,
  EventFmxTeamSelectionPickPlayer, EventFmxTeamSelectionClearPlayer,
  EventFmxTeamSelectionClearOrPickPlayerAuto,
  EventFmxTeamSelectionCheckBoxClicked, EventFmxTeamSelectionCheckBoxUnclicked,
  EventFmxCaptainQuickPick, EventFmxPenaltyTakerQuickPick
```

Son **IDs de un enum** que viajan por el puente Unity↔core. La API real de envío:

```csharp
// FM.GamePlugin.GameInteropSubsystem (índice de metadata 15662)
void SendEvent(uint eventID, SI.Interop.InteropReference objectTo, SI.Core.TypedValue data);   // RVA 0x337450
void SendSicoreEvent(uint eventID);                                                            // RVA 0x337470

// FM.GamePlugin.GamePlugin (15671)
void SendEvent(uint eventID, SI.Interop.InteropReference objectTo, SI.Core.TypedValue data);   // RVA 0x338330

// SI.Interop.EventFromPlugin (19902)  ← eventos que llegan del core
uint m_id; SI.Core.TypedValue <Value>k__BackingField;

// FM.GamePlugin.GameReceiver (15668)  ← lado nativo
void SendEvent(uint eventID, System.Span<byte> valueBytes);                                    // RVA 0x3391b0
```

`InteropEventIDs` es un enum, así que **el valor numérico de cada ID no está en el volcado** de
metadata (los valores por defecto de campo no los proyecta REA). **Ya están resueltos y verificados
en runtime** por el plugin (`EventIds.Initialise` → `Enum.GetNames/GetValues`), leídos del juego en
ejecución el 2025-11-14 (`BepInEx/LogOutput.log`, 876 miembros):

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

> No son secuenciales: son valores tipo hash. Cualquier código que asuma
> `EventFmxQuickPick + n` está mal; hay que usar el enum por nombre.

## 2. Firmas de los tipos pedidos

### 2.1 `FM.UI.TacticTeamSelectionDropdownHandlerModule` (metadata 2074)

```csharp
System.Action<FM.UI.TacticTeamSelectionDropdownEvent> m_dropdownCallback;
SI.Bindable.PanelID m_playerSelectionPanel;
SI.Bindable.PanelID m_playerInstructionsPanel;

void Awake();                                   // RVA 0x2a52c0
void Init();                                    // RVA 0x8fa510  ← registra m_dropdownCallback
void Destroy();                                 // RVA 0x8fa4c0
void .ctor();                                   // RVA 0x3705d0
```

Es el módulo que **abre** el panel de selección por slot (`m_playerSelectionPanel`). No decide
quién juega: solo enruta la opción elegida en el dropdown.

### 2.2 `FM.UI.ModifyTacticHandlerModule` (metadata 1993)

```csharp
System.Action<FM.UI.ModifyTacticEvent> m_modifyTacticCallback;
System.Action<FM.UI.DeleteTacticEvent> m_deleteTacticCallback;
System.Action<FM.UI.QuickChangeTacticInstructionEvent> m_quickChangeInstructionCallback;
System.Action<FM.UI.RevertPlayerInstructionsEvent> m_revertPlayerInstructionsCallback;
System.Action<FM.UI.AdviceOptionsSelectionEvent> m_adviceOptionsSelectionCallback;
FM.UI.PersonReference m_currentManagerReference;
// + AssetReferenceT<SI.Bindable.PanelID> de diálogos/paneles (m_saveTacticDialog, m_tacticsEvaluationCard, …)

void Init();                                                              // RVA 0x8d6cf0
void Destroy();                                                           // RVA 0x8d68f0
void GetCurrentManagerCallback(SI.Bindable.Bindings+Key key, SI.Core.TypedValue value); // RVA 0x8d6ac0
void HandleManageTeamSelectionsFromPlugin(SI.Interop.EventFromPlugin interopEvent);     // RVA 0x8d6b40
void OpenDeleteConfirmationDialog(SI.Interop.InteropReference target);    // RVA 0x8d7050
```

`HandleManageTeamSelectionsFromPlugin` es el único punto C# que reacciona a un `EventFromPlugin`
de la familia "manage team selections": **es el precedente exacto** de cómo el juego consume
eventos del core con esta forma (útil como plantilla para nuestros propios receptores).

### 2.3 `FM.UI.TacticTeamSelectionDropdownEvent` + `…EventContext` (1702 / 1703)

```csharp
// evento (payload que consume la UI)
SI.Interop.InteropReference Target;
SI.Core.TypedValue Data;
FM.UI.TeamReference Team;
SI.Core.TypedValue Position;             // índice/ID de posición
SI.Core.TypedValue IsInPossession;
SI.Core.TypedValue TeamSelectionIndex;   // ← slot 1..11
void Reset();

// contexto que lo rellena desde el árbol de bindings
SI.Bindable.BindingPath m_targetHandler, m_teamBinding, m_positionBinding,
                        m_isInPossessionBinding, m_teamSelectionIndexBinding, m_dataToSendBinding;
SI.Interop.InteropReference m_targetReference;  FM.UI.TeamReference m_teamReference;
SI.Core.TypedValue m_positionReference, m_isInPossession, m_teamSelectionIndex;
void FillEvent(FM.UI.TacticTeamSelectionDropdownEvent evt);   // RVA 0x84c5c0
SI.Bindable.Events.EventContextBase Copy();                   // RVA 0x84c4f0
void Serialize(SI.Core.SerializationStream stream);           // RVA 0x84c860
```

### 2.4 `FM.UI.TacticTeamSelectionDropdownOption` (2072) — enum de opciones

```csharp
enum TacticTeamSelectionDropdownOption { Invalid, GoToPlayerSelection, PickPlayer, ClearPlayer, GoToPlayerInstructions }
```

⚠️ Orden de declaración observado; valores numéricos ⚠️ sin verificar (misma limitación que §1:
se leen en runtime con `Enum.GetNames`).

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

Confirma el contrato de "asignar jugador a slot": **par** `(selectedPlayerIndex, teamSelectionIndex)`.

### 2.6 `FM.UI.SelectPlayerEvent` + `…Context` (1673 / 1674)

```csharp
FM.UI.PersonReference NewPlayerReference;
uint Position;                        // ID de posición de la formación
FM.UI.TacticReference EditSessionReference;

void FillEvent(FM.UI.SelectPlayerEvent evt);   // RVA 0x848420
```

### 2.7 Referencias de la tabla de selección (`SI.Bindable.Reference`)

Todas generadas con el mismo contrato; el **inventario de propiedades se obtiene en runtime**:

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

`AcceptsPropertyInternal` es un `switch` sobre IDs de propiedad: los IDs están en el código
(RVA arriba) y ⚠️ no se han leído (no hay decompilador instalado, ver §6). En runtime se
enumeran con `GetProperties(...)` (ver §5).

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

`RolesData` da el **nombre/etiquetas del rol** por `roleID` + fase (IP/OOP), que es lo que
necesita el motor para `roleFit` y para explicar "rol preferido".

### 2.9 `TacticsTeamSelectionTable`, `TacticsSlot`, `TacticsSlotValue`

**No son tipos C#.** El volcado confirma que son **claves de binding** (literales de cadena que
usa el árbol `SI.Bindable.Bindings`). El bloque completo de claves de tácticas/team selection
(57 literales observados), los relevantes:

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

`(*)` `TeamSelectionIndicesInFormation` aparece como **campo de `UxmlSerializedData`**, no como
literal: la lista de slots 1..11 llega serializada desde el UXML.

Claves de atributos de jugador útiles para el motor (también literales, subconjunto observado):
`Condition`, `ConditionString`, `Fitness`, `Fatigue`, `Morale`, `MoraleString`, `Form`,
`AverageRating`, `Minutes`, `Appearances`, `Goals`, `InjuredPlayer(s)`, `InjuryAvailability`,
`Ability*` (por demarcación: `AbilityGoalkeeper`, `AbilityCentreBack`, …), `AbilityProgression`,
`Formation`, `FormationOption`, … (~779 literales en el bloque de jugador/equipo).

> `TacticAbility` **no** existe como clave; la columna "Tactic Ability" de la UI se compone de
> `Ability<Demarcación>`. No inventar esa clave.

### 2.10 Cómo se leen/escriben esos datos: `SI.Bindable.Bindings` (6012)

```csharp
static string BindingsRootCategory, CallbackPartitionCategory;   static char Separator;
SI.Core.TypedValue Get(Bindings+Key key);                        // RVA 0x1731740
SI.Core.TypedValue Get(ReadOnlySpan<char> path);                 // RVA 0x17316b0  ← por ruta de texto
Bindings+Key Set(ReadOnlySpan<char> path, TypedValue value, NodeFlags, SetFlags);   // RVA 0x1735960
Bindings+Key MakeKey(ReadOnlySpan<char> path);                   // RVA 0x1732030
bool Exists(ReadOnlySpan<char> path);                            // RVA 0x172faf0
Bindings+Key Bind(ReadOnlySpan<char> path, object owner, ValueChangedCallback cb);  // RVA 0x172ecb0
void Unbind(...); bool TryGetNode(...); IReadOnlyNode GetNode(...);
```

Es decir: **API de rutas de texto** (`"TacticsTeamSelectionTable/…"`) con `Separator` como
separador, más un `TypedValue` opaco. Esto es lo que hay que usar para leer plantilla y para
escribir el XI si se prefiere el camino de bindings al de eventos.

## 3. Consecuencia para el diseño (hito 4/5)

El punto de enganche pasa a ser **una sola función con instancia disponible**:

```csharp
// patch Harmony IL2CPP
[HarmonyPatch(typeof(FM.GamePlugin.GameInteropSubsystem), nameof(FM.GamePlugin.GameInteropSubsystem.SendEvent))]
static bool Prefix(uint eventID, /* InteropReference */ IntPtr objectTo, /* TypedValue */ IntPtr data, GameInteropSubsystem __instance)
```

- detectar `eventID == (uint)InteropEventIDs.EventFmxQuickPick*` → **no** reenviar: ejecutar motor
  y emitir N `EventFmxTeamSelectionPickPlayer` (con guarda anti-recursión);
- alternativa B (más simple, sin sustituir): dejar pasar el Quick Pick nativo y reescribir después.

Ya no hace falta "detectar el VisualElement del botón": el botón del menú Quick Pick está en FMX
(UXML/USS + contexto `EventToPluginContext` con `m_id` enum) y todo desemboca en `SendEvent`.

## 4. Lo que ya se puede afirmar sobre el contrato de datos

| Necesidad del motor | Fuente observada | Estado |
| --- | --- | --- |
| slot ↔ jugador (XI actual) | `TacticsTeamSelectionTable` / `TacticsSlotValue` | clave confirmada; **layout `TypedValue` sin verificar** |
| asignar jugador a slot | `EventFmxTeamSelectionPickPlayer` + (`selectedPlayerIndex`, `teamSelectionIndex`) | firmas confirmadas |
| limpiar slot / auto | `EventFmxTeamSelectionClearPlayer` / `…ClearOrPickPlayerAuto` | IDs confirmados |
| atributos/forma/condición | claves `Condition`, `Fitness`, `Form`, `AverageRating`, `Minutes`, `Ability*`… | claves confirmadas; **alcance por jugador sin verificar** |
| rol por slot (IP/OOP) | `TacticsRoleID`, `TacticsRoleIpProficiency|OopProficiency`, `RolesData.GetEntry` | firmas confirmadas |
| quitar/poner jugador de la lista | `TeamSelectionFilteredPlayers`, `TeamSelectionIndices` | claves confirmadas |

## 5. Siguiente paso verificable (runtime, no especulación)

Un plugin "probe" mínimo (hito 4) que, sin modificar nada, haga:

1. ~~`InteropEventIDs` → volcar `Enum.GetNames/GetValues`~~ ✅ **hecho** (§1): los 13 IDs reales.
   Verificado en runtime: BepInEx `6.0.0-be.793`, plugin `ProjectFM.Plugin` 0.1.0 cargado,
   `[Interop] GameInteropSubsystem.Initialise capturado.`
2. `TacticsTeamSelectionTableReference.GetProperties(...)` y las demás `*Reference` del bloque
   tácticas → inventario real de propiedades/IDs (cierra §2.7).
3. log de cada `GameInteropSubsystem.SendEvent(eventID, …)` durante un Quick Pick manual y
   durante una asignación manual de jugador a slot (`EventProbe` ya está en el plugin) →
   payload real (`TypedValue` + `InteropReference`) que el core espera (cierra §4).
4. `Bindings.Get("TacticsTeamSelectionTable")` → forma del dato (cierra el layout).

Con eso el motor ya se puede alimentar con datos reales y el `SendEvent` de picks deja de ser
una suposición.

## 6. Limitación de esta fase (honesta)

`rea doctor` confirma que **no hay decompilador** disponible: `ghidra` (`GHIDRA_INSTALL_DIR`
sin definir), `ida` (sin registro), `hopper` (no instalado), `kuna` (no configurado) y los
controles nativos de Windows de REA no están (falta `native/windows/build/rea-windows-x64.node`).
Por eso este hito entrega **firmas, tipos, nombres y RVAs** (todo observado) pero **no
pseudocódigo**. Levantar Ghidra 12.x (`GHIDRA_INSTALL_DIR`) desbloquearía `procedure_pseudo_code`
sobre los RVAs de §2 y permitiría leer los IDs de propiedad y el layout de `TypedValue`
estáticamente.

## 7. Evidencia de runtime (2025-11-14, plugin 0.1.0 en FM27 27.0.1)

Primera ejecución del probe dentro del juego. BepInEx `6.0.0-be.793`, `Chainloader startup
complete`, plugin cargado y los tres hooks activos.

### 7.1 El Quick Pick es un booleano sobre la táctica

`SendEvent` capturado al pulsar **Quick Pick**:

```
eventName = EventFmxQuickPick   id = 43
target.id       = TeamTactic:2003981123
target.identity = 825307168:126,1198877028:4264293,1651271022:1,1685218662:402654583
data.isNull     = False
data.type       = Il2CppSystem.Type
data.asString   = True                              ← el payload es bool true
data.asInt      → Il2CppException (no es un int)
```

Conclusión: la UI **no manda una orden por slot**. Manda un flag (`true`) sobre el objeto
`TeamTactic`, y el core hace el picking dentro. Por eso `EventFmxTeamSelectionPickPlayer`
**no aparece nunca** en `SendEvent`: es un evento *core → UI*, no UI → core.

### 7.2 La asignación manual tampoco viaja por `SendEvent`

Se asignó un jugador a un slot a mano (desplegable del slot) y **no se registró ningún evento
`EventFmxTeamSelection*`**. La alineación se edita en el **árbol `SI.Bindable.Bindings`** y el
resto lo sincroniza el propio juego (`InteropDataHandler` ↔ canales del core).

Consecuencia de diseño (sustituye al plan de "emitir PickPlayer por slot" de `docs/02`):

> El XI se escribe en el mismo árbol de bindings que usa la UI. `EventFmxTeamSelectionPickPlayer`
> solo sirve para *observar*, no para imponer.

### 7.3 Catálogo de propiedades de `TeamTactic` (238 propiedades con ID)

Volcado completo en `evidence/teamtactic-properties.txt`. Las relevantes para el mod:

| Propiedad | PropertyID | Para qué |
| --- | --- | --- |
| `TacticsSlotValue` | 1750627946 | valor/ocupante de un slot |
| `TeamSelectionIndices` | 1093823088 | índices de los 11 titulares |
| `TeamSelectionIndiciesInFormation` | 896823922 | (sic, typo del juego) slots en formación |
| `PlayerFromTeamSelectionIndex` | 1129141072 | slot → jugador |
| `PositionFromTeamSelectionIndex` | 2001486437 | slot → posición |
| `PersonByIndex` | 1736074346 | índice → persona |
| `SquadPlayers` | 1834240882 | plantilla |
| `FirstTeamPlayers` / `FirstTeamPlayerSlots` | 2020953905 / 1181758796 | once y sus slots |
| `IsPlayerOnPitch` / `IsPlayerOnBench` | 1785558633 / 2036814659 | estado por jugador |
| `SwapTable` | 1651062341 | intercambios pendientes |
| `TacticIndexForPlayer` | 2050057042 | jugador → slot |
| `Team` / `Name` / `Formation` | 1415930221 / 1851878757 / 942940192 | contexto |
| `PositionValue` / `RoleValue` | 1330991441 / 1902275159 | posición y rol del slot |
| `TacticsSlotDropdown` / `TacticsSlotForRadioGroup` | 1850636904 / 1181641587 | UI del slot |

Esto cierra §2.7 (inventario de `PropertyID`) para la referencia de táctica.

### 7.4 Lo que queda (una sola pieza)

La instancia de `SI.Bindable.Bindings` y la ruta de texto de los nodos de táctica. El probe ya
parchea `Bindings.get_RootNode()` y puede recorrer el árbol con
`IReadOnlyNode.FirstChild/NextSibling` + `Name`/`PropID`/`Value` (todo verificado en el volcado:
`docs/03-firmas-il2cpp.md` §2.10). Con ese volcado salen a la vez:
lectura de plantilla, XI actual y la ruta exacta para escribir.

### 7.5 Vías descartadas con evidencia (no repetirlas)

Estas tres hipótesis se probaron dentro del juego y **fallaron**:

| Hipótesis | Prueba | Resultado |
| --- | --- | --- |
| La alineación viaja en el `InteropReference` del evento | `TryGetValue(id, out int)` sobre las 19 propiedades tácticas de `TeamTactic` | **0/19**: la referencia solo lleva identidad (pares tipo:id), no valores |
| El XI vive en `SI.Bindable.Bindings` | capturar todas las instancias vía `get_RootNode` (64 candidatas) y contar nodos | **todas vacías**: `RootNode` con 0 hijos y 1 nodo; son árboles por widget, se pueblan bajo demanda |
| Asignar a mano emite un evento de la familia `TeamSelection` | log de todo `SendEvent` con volcado de target | **no emite nada**: ni PickPlayer ni ClearPlayer |

Consecuencia: el estado de la alineación está en el **core** y la UI lo consume por los canales de
datos. La siguiente sonda (`ChannelProbe`) instrumenta exactamente eso:

```
GameInteropSubsystem.SetData(DataKey, TypedValue)              RVA 0x337520
GameInteropSubsystem.UpdateChannelData(Key, TypedValue)         RVA 0x3378d0
GamePlugin.PerformChannelActions(List<ChannelAction>, …)        RVA 0x338010
GamePlugin.UpdateChannelData(ChannelAction, TypedValue)         RVA 0x3387e0
```

Si al asignar un jugador a mano se dispara alguno, ese es el camino de escritura que hay que
replicar (y el mod no necesitará eventos nuevos).

### 7.6 Regla de oro al parchear IL2CPP (aprendida con un crash real)

El intento de parchear `GameInteropSubsystem.SetData(Bindings+DataKey, TypedValue)` **tumbó el
juego** (`ErrorLog.log`):

```
Fatal error. System.AccessViolationException: Attempted to read or write protected memory.
   at DynamicClass.DMD<FM.GamePlugin.GameInteropSubsystem::SetData>(… DataKey, SI.Core.TypedValue)
   at Il2CppInterop.Runtime.IL2CPP.il2cpp_runtime_invoke(…)
```

Causa: `SI.Bindable.Bindings+Key`, `+DataKey` y `+SetFlags` son **structs que se pasan por
valor**. Harmony genera un dynamic method que no puede marshalling-earlos en IL2CPP y corrompe
la pila.

| Firma | ¿Parcheable con Harmony? |
| --- | --- |
| `SendEvent(uint, InteropReference, TypedValue)` (clases) | ✅ probado |
| `Initialise()` | ✅ probado |
| `get_RootNode()` | ✅ probado |
| `PerformChannelActions(List<ChannelAction>, …)` (clases) | ✅ compila y carga (probe) |
| `SetData(DataKey, TypedValue)` | ❌ **crash** |
| `UpdateChannelData(Key, TypedValue)` | ❌ **crash** (misma causa) |
| Cualquier método con `ReadOnlySpan<char>` / `Key&` / `DataKey&` | ❌ no parchear |

Para esos casos hay que usar la API pública del tipo (llamarla) en vez de interceptarla.

### 7.7 El camino real: actualizaciones parciales (`Record`) sobre `TeamTactic`

Con la sonda de eventos activa y tras asignar a mano + arrastrar + Quick Pick, el log dio la
pieza que faltaba:

```
EventFmxSwapPlayers  id = 21   target = TeamTactic   data = SI.Bindable.DynamicReference  (una vez)
EventFmxSwapPlayers  id = 21   target = TeamTactic   data = SI.Core.Record               (otra vez)
EventFmxQuickPick    id = 43   target = TeamTactic   data = True (bool)
```

Y las firmas del volcado:

```csharp
// SI.Core.Record (14692): mapa PropertyID → TypedValue
void .ctor();  void .ctor(int capacity);  void .ctor(IDictionary<uint, TypedValue>);
void InsertOrAssign<T>(uint key, T value);

// SI.Bindable.DynamicReference (6069): referencia construida desde un Record
void .ctor(SI.Core.Record properties);
```

Conclusión: **la UI no manda el XI; manda deltas por PropertyID** dentro de un `Record`
(por eso `TryGetValue` sobre la referencia devolvía 0/19: la referencia lleva solo identidad, y
los valores van en el `Record` del payload). `EventFmxSwapPlayers` (21) es el evento de
intercambio/asignación.

Siguiente sonda (`RecordProbe`): leer el `Record` real del evento con `TryGetValue` sobre las
**238 PropertyID** conocidas (`Fm/TacticProps.cs`, generado de `evidence/teamtactic-properties.txt`)
y registrar qué propiedades lleva y con qué valores. Eso da la receta exacta para escribir el XI.

Nota de rendimiento: `PerformChannelActions` se dispara **91 veces** en una sesión corta (es un
flush por tick), así que no sirve como discriminador de la acción del usuario.

### 7.7 Segunda regla: los `record struct` también rompen el arranque (sin crash)

Al parchear `FM.UI.InteropDataHandler.get_BindingTree()` / `set_BindingTree(HandlerAccess)` el
juego **no crashea pero deja de arrancar** (se queda en `BootToInit`). `Player.log`:

```
MethodAccessException: Attempt to access method
'UnityEngine.ResourceManagement.ResourceLocations.IResourceLocation.get_ResourceType'
on type 'SI.Bindable.Bindings.HandlerAccess' failed.
  at UnityEngine.AddressableAssets.ResourceLocators.ResourceLocationMap.Locate (...)
  at BootToInit+<Start>d__6.MoveNext ()
```

Causa: `SI.Bindable.Bindings+HandlerAccess` es un **record struct** (tiene `PrintMembers` y
`Equals`, pero se pasa **por valor**). El dynamic method de Harmony devuelve el struct mal y
corrompe el área de retorno: un objeto de otro tipo aparece donde Addressables espera un
`IResourceLocation`.

| Miembro | Tipo real | ¿Parcheable? |
| --- | --- | --- |
| `SI.Bindable.Bindings+HandlerAccess` | record **struct** | ❌ (rompe el arranque) |
| `SI.Bindable.Bindings+Key` | struct (`ulong m_key`) | ❌ |
| `SI.Bindable.Bindings+Property` | tiene `Name` + `ID`, ctor | ✅ **construible** (para llamar, no para parchear) |
| `SI.Bindable.IReadOnlyNode` | interfaz | se usa, no se parchea |

Regla: para los structs, **llamar** a la API (construyéndolos desde C#) en vez de interceptarla.
El árbol de la UI hay que obtenerlo desde `Bindings.m_handlers` o desde un handler ya existente,
no interceptando su propiedad.
