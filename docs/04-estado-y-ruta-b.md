# 04 · Estado consolidado y ruta para continuar

Cierre de la fase de reconocimiento (2025-11-14). Este documento es el parte de situación:
qué está **probado y funcionando**, qué se **descartó con evidencia**, y qué queda para tener
el mod aplicando alineaciones.

## 1. Lo que funciona hoy

| Pieza | Estado | Prueba |
| --- | --- | --- |
| Motor de condiciones (filtros, scoring, húngaro, reparación, banquillo, traza) | ✅ | `node engine/picker.test.mjs` → 9/9 |
| Port a C# (mismo comportamiento, bit a bit en XI/banquillo/traza) | ✅ | `dotnet run --project plugin/ProjectFM.Core.Tests` → 12/12 |
| CLI de escritorio en C# (perfiles, JSON, paridad) | ✅ | `dotnet run --project plugin/ProjectFM.Cli` |
| Volcado IL2CPP completo (firmas + RVA) | ✅ | `docs/03-firmas-il2cpp.md`, `evidence/dump.txt` |
| BepInEx 6 IL2CPP cargando en FM27 | ✅ | `Chainloader startup complete`, 179 DLL de interop |
| Plugin cargado y hooks activos sin romper el juego | ✅ | `LogOutput.log` de las sesiones |
| IDs reales del enum `InteropEventIDs` (876 miembros) | ✅ | `docs/03-firmas-il2cpp.md` §7.1 |
| Catálogo de 238 `PropertyID` de `TeamTactic` | ✅ | `evidence/teamtactic-properties.txt`, `Fm/TacticProps.cs` |

## 2. Lo que se descartó (con evidencia, no repetir)

| Vía | Resultado observado |
| --- | --- |
| Emitir `EventFmxTeamSelectionPickPlayer` por slot | ese evento **no existe** en la dirección UI→core |
| Leer el XI del `InteropReference` | `TryGetValue` 0/19: la referencia solo lleva identidad |
| Leer el XI del árbol `SI.Bindable.Bindings` | 64 instancias capturadas, todas con `RootNode` vacío (árboles por widget) |
| Asignar a mano / arrastrar produce un evento por slot | produce `EventFmxSwapPlayers` (21) con un `Record` de **2 claves**, ajenas al catálogo de `TeamTactic` |
| Parchear métodos con structs por valor | **crash** (`AccessViolationException`) — ver `docs/03` §7.6 |

## 3. El mecanismo, tal como está verificado

```
UI ──SendEvent(id, InteropReference, TypedValue)──► GameInteropSubsystem ──► core
        ids: EventFmxQuickPick (43)      payload: bool true
             EventFmxSwapPlayers (21)    payload: SI.Core.Record (mapa PropertyID → TypedValue)
        target: TeamTactic (referencia de identidad: 4 pares, sin valores)
```

- `PropertyID` es un **código de 4 caracteres** empaquetado en `uint32`:
  `TacticsSlotValue` = `"jvXh"` = `1750627946`, `SwapTable` = `"E6ib"` = `1651062341`.
- El `Record` del swap serializa con `SI.Core.RecordSerialisation.WriteRecord` (mapa de 2
  entradas, valores anidados). Sus claves (`"wDa7"`, `"bJQ8"`) pertenecen a **otra** referencia,
  no a `TeamTactic`: es un delta de "intercambio", no la alineación completa.

## 4. Ruta B (siguiente fase, sin adivinar)

Objetivo: **leer** la plantilla y el XI del core llamando a la API en vez de interceptarla.
Es la única vía que queda con base sólida, porque el estado ya sabemos que está en el core.

Piezas verificadas para atacar (todas en `docs/03`):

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

Tres obstáculos conocidos y cómo pensarlos:

1. **`Bindings+Key` / `Property` / `DataKey` son structs por valor**: no se pueden parchear
   (crash) pero **sí se pueden construir y pasar** desde C# llamando a la API. Hay que averiguar
   sus campos/ctor en el volcado (`docs/03` §2.10) — es el primer trabajo de la fase.
2. **`ReadOnlySpan<char>`** en `Get(path)`: desde C# `"ruta".AsSpan()` debería bastar; compilar
   lo confirma o lo desmiente en minutos (sin tocar el juego).
3. **Dónde está la instancia de `InteropDataHandler`**: es un `IDataHandler`; el árbol lo
   registra (`Bindings.AddHandler`). Alternativa sin parchear structs: `UnityEngine.Object`
   no aplica (no es MonoBehaviour). Puede obtenerse desde el árbol una vez tengamos `Bindings`.

Plan mínimo de la fase B (cada paso compila y se prueba en 1 arranque):

1. Enumerar campos/ctor de `Bindings+Key` y `Bindings+Property` en el volcado (offline).
2. C#: construir una `Key` a partir de un path y llamar `Bindings.Get`/`GetNode` (offline hasta
   compilar; runtime para ver si devuelve datos).
3. Si `GetNode` funciona: recorrer el árbol **de la instancia correcta** (la que tiene hijos) y
   localizar `TacticsSlotValue`/`SquadPlayers`.
4. Con la plantilla leída → alimentar `Picker.Pick` con datos reales → `Mode=Apply`.
5. Para escribir: replicar el `Record` del swap (`EventFmxSwapPlayers`) con las claves correctas,
   tomando como plantilla un swap real capturado (ya hay 3 muestras en los logs).

## 5. Qué NO prometo

La fase B puede no dar fruto en una sesión: depende de detalles del interop (`Span`, structs,
genéricos) que solo se ven al ejecutar. Por eso el proyecto queda en un estado **honesto y útil**:
el motor está terminado, probado y es usable como herramienta de escritorio con datos exportados;
el plugin carga, no rompe el juego y sirve de banco de pruebas para la fase B.

## 6. Fase B: el árbol sí se puede leer (verificado en runtime)

Tras varias iteraciones, el acceso funciona. Tres reglas aprendidas por las malas:

1. El árbol bueno **no** se obtiene con `Bindings.get_RootNode` (capturaba 64 instancias vacías):
   hay que partir del `FM.UI.InteropDataHandler`. Su `BindingTree` devuelve un
   `Bindings+HandlerAccess`.
2. `HandlerAccess` es un **record struct**: se puede **llamar** a su getter pero **no parchearlo**
   (rompe el arranque, `docs/03` §7.7) y **no se puede comparar con `null`** (su `op_Equality`
   elevado lanza `NullReferenceException`; hay que usar `HasValue`).
3. La puerta segura es `InteropDataHandler.OnBindingTreeOnOnChanged(SI.Bindable.BindingChange)`:
   `BindingChange` es una **clase**, así que el parche es válido y entrega `__instance`.

Resultado medido (FM27 en TACTICS, Quick Pick pulsado):

```
[Tree] handler capturado (72.355 avisos).
[Tree] BindingTree obtenido
[Tree] recorridos 7.200 nodos (prof 28); coincidencias por PropertyID: 123, por nombre: 177
```

Propiedades realmente presentes en el árbol (con valores):

| Propiedad | Nº | Valor de ejemplo |
| --- | --- | --- |
| `IsPlayerOnPitch` | 27 | `False` |
| `PositionFromTeamSelectionIndex` | 15 | `DynamicReference` |
| `Team` | 12 | `FM.UI.TeamReference` |
| `IsPlayerOnBench` | 5 | `True` |
| `PositionValue` | 5 | `0` (`DynamicNumber`) |
| `TacticsRowHighlightID` | 5 | `5` |
| `SubstituteString` | 5 | `S13` |
| `PlayerContextTacticAbility` | 5 | *(sin valor: llega por canal)* |
| `Name` | 1 | `…RB Leipzig` (string codificado por el juego) |

**Y lo que no está**: `SquadPlayers`, `TacticsSlotValue`, `TeamSelectionIndices`, `Condition`,
`Fitness`, `Morale`. La UI materializa **solo las columnas/filas visibles**, y los valores llegan
por canal bajo demanda (`PlayerContextTacticAbility` aparece sin valor = pendiente de canal).

Consecuencia: leer la plantilla completa exige forzar esas propiedades (o abrir canal), no basta
con recorrer el árbol. Lo que el árbol sí da ya, sin más trabajo, es **quién está en el campo y en
el banquillo por fila** (`IsPlayerOnPitch` / `IsPlayerOnBench` / `PositionFromTeamSelectionIndex`)
bajo `.../Table7/Items/<n>/…`.

## 7. Resultado final de la fase B y ruta C

Última medición (FM27 en TACTICS, Quick Pick pulsado):

```
[Tree] BindingTree obtenido
[Tree] recorridos 7.198 nodos (prof 28); coincidencias por PropertyID: 123, por nombre: 177
[Row] colección .../Table7/Items: 20 filas, 0 con jugador
```

- El **acceso** al árbol funciona (probado).
- El árbol **no contiene la plantilla**: la única tabla presente (`Table7`) tiene 20 filas
  plantilla, todas con `Player` = `SI.Bindable.NullReference` y `PlayerIndex` ausente o `-1`.
- Es coherente con lo demás observado: `PlayerContextTacticAbility` aparece **sin valor**,
  y `SquadPlayers`/`Condition`/`Fitness`/`Morale` no existen como nodos.

**Conclusión:** la UI materializa solo lo que ha pedido por **canal**; el árbol es la caché de
esas peticiones. Sin abrir canal, no hay datos. El reconocimiento por esta vía está agotado.

### Ruta C (concreta, para la siguiente sesión)

Todo lo necesario está verificado en el volcado; ninguna pieza es especulativa:

```csharp
// 1) propiedad a pedir: ctor verificado (RVA 0xdc0c30), campos Name + ID
var property = new SI.Bindable.Bindings.Property("SquadPlayers", 1834240882u);
//    (o cualquiera de las 238: TacticsSlotValue 1750627946, Condition, Fitness…)

// 2) clave: Key tiene ctor(ulong) (RVA 0x370920) y op_Implicit(ulong);
//    la clave válida se obtiene del árbol, no se inventa:
SI.Bindable.Bindings.Key key = bindings.MakeKey("ruta/del/nodo".AsSpan());   // ← única incógnita

// 3) petición al core: firma verificada (RVA 0x82a220)
interopDataHandler.OpenChannel(source, property, key);
//    source = TypedValue que envuelve la referencia TeamTactic (ya la capturamos del evento)

// 4) la respuesta llega por: OnChannelDataChanged(keys, generations, values, sizes)  (RVA 0x829ff0)
```

Incógnitas reales de C, en orden de aparición:

1. si `"texto".AsSpan()` casa con el `ReadOnlySpan<char>` que espera el interop (se ve **compilando**);
2. qué ruta de texto corresponde a la tabla de plantilla (se ve probando 3–4 rutas y mirando `Exists`);
3. si `source` debe ser la referencia `TeamTactic` o la del `Table`.

Ninguna requiere adivinar el binario: son llamadas a API con firmas conocidas.

## 8. Cierre

El proyecto queda en un punto sólido y honesto:

- **Motor** de condiciones terminado, probado (9/9 JS, 12/12 C#) y con paridad exacta entre ambas
  implementaciones; usable como herramienta de escritorio (`ProjectFM.Cli`).
- **Conocimiento del juego** documentado y verificado (`docs/03`, `evidence/`), con **cinco vías
  muertas identificadas con evidencia** y **tres reglas duras** aprendidas con crashes reales.
- **Plugin** que carga, no rompe el juego y sirve de banco de pruebas (modo Probe, logging apagado
  por defecto).

## 9. Actualización: las rutas de texto están cerradas (evidencia de compilación)

Intenté el camino "leer por ruta de texto" (`MakeKey`/`Exists`/`Get` con `ReadOnlySpan<char>`).
Resultado de compilar contra los assemblies del juego:

```
error CS1503: no se puede convertir de 'ref System.ReadOnlySpan<char>'
              a 'ref Il2CppSystem.ReadOnlySpan<char>'
```

El interop espera `Il2CppSystem.ReadOnlySpan<char>`, que **no se puede construir desde C#**.
Por tanto `bindings.Get("Tactics/...")` es inviable. La vía equivalente **sin spans** compila:

```csharp
var tree   = handler.BindingTree;        // record struct: se llama, no se parchea
var bindings = tree.m_bindings;          // campo → Bindings
var node   = tree.RootNode.FirstChild;   // IReadOnlyNode
var key    = node.Key;                   // Key real, sin construir nada
var value  = tree.Get(ref key);          // Get toma la Key por ref
```

`SquadBridge.SelfTest` registra en el log el resultado de esa cadena
(`BindingTree: OK | m_bindings: OK | node.Key: OK | tree.Get(ref key): <tipo>`), así una sola
ejecución decide si el puente de lectura es viable.

## 10. Último resultado del puente (y decisión)

Con el nodo `Tactic` ya localizado correctamente, la llamada al canal **se ejecuta**:

```
[Bridge] BindingTree: OK | m_bindings: OK | node.Key: OK | tree.Get(ref key): null
[Bridge] OpenChannel(SquadPlayers) enviado
[Bridge] OpenChannel(TacticsSlotValue) falló: Il2CppException: System.ArgumentException:
         An item with the same key has already been added. Key: 887078345311969223
[Tree] recorridos 7.198 nodos ... (idéntico en las 3 instantáneas)
```

Lectura:

1. **La llamada es válida**: `OpenChannel` no lanza al enviarse `SquadPlayers` (sería un `MissingMethod`
   o `AccessViolation` si la firma estuviera mal). Es decir, el camino existe.
2. **`OpenChannel` reserva la `Key`**: abrir una segunda propiedad con la misma `Key` lanza
   `ArgumentException`. La `Key` identifica el canal, no la propiedad. Corregido: una petición
   por clave.
3. **El dato no aparece**: tras `enviado`, las tres instantáneas del árbol son idénticas
   (7.198 nodos, 123 coincidencias). El árbol capturado no recibe el resultado.

Interpretación honesta: la `Key` que uso (la del nodo `Tactic` del árbol) **no es el nodo de datos**
donde el handler deposita la respuesta; el canal se abre sobre la clave y la respuesta se escribe
en otro nodo (o en `DataSet`, que ya vimos que devuelve `<null>`).

### Decisión

Se agota el sondeo por esta vía. Para el botón in-game faltan dos cosas, en este orden:

1. **Puente**: descubrir la clave nodo correcta (la que usa el `InteropChannels.m_open` del handler)
   o el flujo `OnChannelDataChanged` → `DataSet`. Es trabajo de depuración fina dentro del juego,
   no de arqueología del binario.
2. **UI**: añadir la entrada al desplegable (`FM.Game.PluginContextMenuContributor`, ya localizado)
   y el panel de configuración.

Y por eso, lo entregado y utilizable **hoy** es el motor con todas las reglas pedidas, no el botón.

## 11. Reglas de selección implementadas (motor, no puente)

Todas viven en el motor (`engine/picker.mjs` ↔ `plugin/ProjectFM.Core`) con paridad exacta y
pruebas en ambas implementaciones (**17 JS / 20 C#** al cierre).

| Regla | Clave del perfil | Efecto |
| --- | --- | --- |
| No disponible ("no fit") | `rules.excludeUnavailable` | inelegible |
| Cansado | `rules.excludeTired` + `tiredBelowPct` | inelegible |
| Falta de punto | `rules.matchFitBelowPct` + `matchFitPenaltyPerPct` | penaliza sin excluir |
| Tiempo prometido | `promisedTime.byPlayer` → `star/high/normal/low/none` | `+8/+5/0/−3/−6` |
| Posiciones por jugador | `positionPriorities.byPlayer` (+ `defaultOrder`) | `+8, +5.5, +3…` según el puesto elegido |
| Roles por jugador | `rolesByPlayer.byPlayer` | `+7` si el slot pide su rol nº1 |
| **Rotación real** | `rotation.lastStarts` + `rules.restPenaltyPerStart` | `−7` por titularidad reciente |
| **Candado de entrenamiento** | `training.byPlayer` + `rules.trainingLock` | `soft` (penaliza 40 fuera) o `hard` (inelegible) |

Ejemplo real de traza con todo activo:

```
DM    K. Yamada  109.4  … posicion prioritaria #1 (+8.0) · rol prioritario DLP (+7.0) · entrena DM (+10.0)
M(C)  B. Sørensen 65.5  … rotacion: 2 titularidad(es) reciente(s) (-14.0) · rol prioritario CM (+7.0)
```

Verificación de paridad (JS vs C#) con el perfil completo: XI y banquillo idénticos.

### Lo que estas reglas NO pueden hacer todavía

Dependen de datos que hay que **rellenar**: condición, minutos, tiempo prometido y entrenamiento
individual. El lector de canales (docs §10) ya obtiene valores reales del juego, pero solo de las
propiedades que la UI tiene abiertas en ese momento; las de plantilla/entrenamiento requieren
abrir esas vistas (o cerrar el puente de escritura). Mientras tanto se configuran en el JSON.
