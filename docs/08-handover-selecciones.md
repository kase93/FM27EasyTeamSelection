# 08 · Handover — cerrar `First 11` / `Second 11`

Estado al cierre de la sesión anterior: **todo funciona menos cargar selecciones guardadas.**

## Lo que ya está hecho y no hay que tocar
- Botones en la barra de táctica: `First 11`, `Second 11`, `Complete Squad`
  (pegados entre sí, 12 px a la izquierda, 14 px antes del escudo, esquinas rectas,
  `alignSelf = Center`). Se inyectan en la fila `justify-content-end` vía `Fm/UiLayout.cs`.
- `Complete Squad` funciona: `EventFmxQuickPickUnpickedOnly` con `TypedValue.Create(true)`.
- Proyecto limpio: sin training/praise (0 referencias). Paquete en `dist/ProjectFM Skin 1.0/`.
- DLL desplegado al cierre: `f08bb3cd3dbe…` (con el intento de clic físico).

## Por qué `First 11`/`Second 11` no funcionan aún
1. El evento real es `EventFmxSelectTeamSelection` con `data = SI.Core.Record` **opaco**.
2. Reenviarlo (capturado con `TypedValue.CreateCopyFrom`) **crashea el juego** por
   `AccessViolation` (payload pooled/liberado). Ya está desactivado.
3. Los clics sintéticos de UI Toolkit (`ClickEvent`/`PointerDown`) **no abren** los
   desplegables de FM27.
4. El clic físico (`SetCursorPos` + `mouse_event`, `Fm/Physical.cs`) mueve el ratón pero
   no abre el menú: sospecha = coordenadas de panel vs pantalla (DPI/escala) y que hay que
   pulsar el **chevron** (`worldBound.xMax - 12`) en vez del centro del texto.

## Búsqueda hecha (no repetir)
En `ui-tactics_assets_all.bundle` **no existe composición** para la barra “Selection Info”
ni su menú. Solo hay `TacticsNavBarTileDescription`, `TeamShapeSelectionTableTileDescription`,
`PlayerSelection*Composition-*`. La barra se genera en runtime desde datos del core
(`TacticsTeamSelectionTopBarData` → `SI.UI.MenuDescription`). La skin no sirve de referencia.

## Plan A (15 min) — clic físico correcto
En `Fm/TacticsBar.cs` → `ClickTextPhysical`:
1. Convertir a pantalla: `x * (Screen.width / panel.width)`, `y * (Screen.height / panel.height)`.
2. Pulsar el chevron: `rect.xMax - 12`, `rect.center.y` (para el desplegable).
3. Si sigue sin abrir: `PointerDownEvent` + `PointerUpEvent` **solo** en el chevron
   (nunca encadenados tras un `ClickEvent`: eso fue el AV del buzón).

## Plan B (sesión dedicada) — sin simular clics
Capturar el `MenuDescription` en runtime y ejecutar la entrada:
- Patch a `SI.UI.MenuDescription.AddItem(parentID, name, enabled, Action handleInteraction)`
  pasando `EntryID` como `IntPtr` (parchear structs por valor crashea).
- Guardar `name → handleInteraction` para “Use Selection A/B” y llamarlo desde el botón.
- El delegate ya lleva dentro la persona/selección correctas: no se construye ningún payload.
- Riesgo: el delegate puede quedar colgado si el menú se destruye; revalidar antes de invocar.

## Diagnóstico disponible
`BepInEx/LogOutput.log` + **F10** (volcado de textos, tipos y `name` de UXML).
Reglas aprendidas: `TryCast<T>()` (el tipo declarado siempre es `VisualElement`),
comprobar `panel != null` antes de tocar un elemento, y no despachar eventos de UI en cadena.

---

## Estado: vía A implementada — aprender la fila del menú (sin ratón)

**Plan A (clics físicos) descartado** por decisión de producto: `Fm/Physical.cs` ya no existe y el
mod nunca mueve el cursor.

### Hallazgos verificados (no repetir)
- El desplegable `Copy of Selection Info` de la barra **no** es el menú de selecciones: es el
  **selector de vistas** (Fitness, Stats, Custom Views…). Pista falsa.
- Menú real: **Quick Pick ▾ → Manage Team Line-up → {Save Team Selection, Manage Selection,
  Use Selection A, Use Selection B}**.
- Escala: panel `1680x945` con `Screen` `1920x1080` → factor **1.143** (los clics con coordenadas
  de panel sin escalar caían ~14 % cortos).
- Los submenús se abren al pasar por encima; un clic físico a veces los abre y cierra.
- **`SI.UI.MenuDescription.AddItem(…, Action)` NO se usa para este menú**: abriéndolo a mano no se
  capturó nada y el log nunca mostró la firma. Es decir, el Plan B del handover original
  (capturar `handleInteraction` en `AddItem`) **no sirve** para estas entradas.
- Las sobrecargas `AddItem(…, EntryConfig&)` **no se pueden parchear**: Harmony pasa el struct por
  referencia corrupto y el juego muere con *Application Error* (comprobado). Se omiten a propósito.
- Disparar por código el `SIClickable` del `SelectionField` de Quick Pick **no abre** ese menú
  (no provoca ni una llamada a `AddItem`).

### Implementación actual (`Fm/MenuEntries.cs` + `Fm/ClickableRegistry.cs`)
- `ClickableRegistry`: captura los `Clickable`/`SIClickable` del juego al registrarse y permite
dispararlos por código.
- `MenuEntries.Scan()` (cada 10 frames) busca textos con `selection`/`seleccion`, sube hasta 4
ancestros comparando el **texto agregado** de la fila (el rótulo viene partido: “Use Selection” +
“A”) y, si coincide con `use selection …`, guarda `texto → Clickable`.
- **F10** imprime: `[Menu] filas aprendidas`, `textos con 'selection' vistos` y
`filas vistas no-selección: <texto> @ <cadena> montaje="…"` (diagnóstico que sirvió para todo).

### Resultado final (probado, cierra la vía A)
Las filas **se encuentran** (`[Menu] fila "use selection a" sin Clickable capturado`) pero
**no tienen `Clickable`/`SIClickable`**: FM las hace clicables con callbacks de puntero registrados
directamente, y el handler solo existe mientras el menú está abierto. Por tanto **no se puede
guardar ni invocar después**: la vía A está descartada definitivamente.

Opciones de producto si no se sigue investigando: quitar `First 11`/`Second 11` y dejar solo
`Complete Squad` (probado y funciona).

---

# HANDOVER para hilo nuevo — vía de los *bindings*

## Objetivo
Cargar la selección guardada A/B **sin UI**: leer el `Record` de la selección desde el árbol de
bindings del panel de táctica y enviar `EventFmxSelectTeamSelection` con ese payload vivo (sin
copiarlo: copiar payloads ya crasheó en su día).

## Punto de partida (todo verificado en esta sesión)
- API de eventos UI→core: `FM.GamePlugin.GameInteropSubsystem.SendEvent(uint, InteropReference, TypedValue)`
  (ya está el patch `SendEventPatch` en `Fm/GamePatches.cs`, que observa todo).
- `Interop.Send(nombre, TypedValue)` envía con el último destino de táctica conocido.
- Enum de eventos: `evidence/dump.txt` línea **306803** (`EventFmxSelectTeamSelection`); hay también
`EventFmxManageTeamSelection`, `EventFmxSaveTeamSelection*`, `EventFmxDelete/Rename…` pero **no
hay** un “load by index” con payload simple.
- Eventos de UI relacionados: `FM.UI.TacticTeamSelectionDropdownEvent` (línea **35134**) lleva
`Target`, `Data`, `Team`, `Position`, `IsInPossession`, `TeamSelectionIndex` (TypedValue).
- Bindings (tipos en `evidence/dump.txt`):
  - `SI.Bindable.Bindings` línea **120384** — `Create`, `Bind`, `Set(Key&, TypedValue, SetFlags)`,
    `m_nodes`, `m_data`, `RootKey`, `RootNode`.
  - `SI.Bindable.BindingSubsystem` línea **119699** (casi sin API pública: constructor/Initialise).
  - `SI.Bindable.BindingRoot` **123766**, `BindingRootComponent` **120968**, `BindingRootCore` **120989**.
  - `SI.Bindable.StreamedTable` **131796** (docs/05 §4 habla de `m_rows` con pares
    `BindingRoot + VisualElement`).
  - `SI.Bindable.IReadOnlyNode` (Key/Name/Parent), `Bindings+Key`, `Bindings+HandlerAccess`.
- Menú/contributor que crea las filas: `FM.Game.PluginContextMenuContributor` (línea **2630**) con
  `PerformAction(ActionID, uint eventID, InteropReference action, TypedValue data, bool check)`,
  `RegisterItem(...)`, `CreateEntryElement(string, string)`, y el closure
  `__c__DisplayClass44_0` (tiene `text`, `actionID`, `data`, `entryID` y `_RegisterItem_b__4()`).
  **Ojo:** ese closure solo existe con el menú abierto.
- Layout/escala reales: panel **1680x945** vs `Screen` **1920x1080** (factor 1.143).

## Plan propuesto para el hilo nuevo
1. **Sonda (1 ciclo de juego):** al pulsar F10, recorrer el árbol visible y, para cada elemento
   que tenga binding root, volcar: `Key`/`Name`/`Path`, tipo del valor y, si es `SI.Core.Record`,
   su `ToString`/tamaño. Filtrar por rutas con `selection`/`TeamSelection`.
2. Con eso, localizar el nodo que contiene la selección guardada A y B (probablemente una lista de
   `Record` por índice, o nodos `…TeamSelection0/1`).
3. Enviar `EventFmxSelectTeamSelection(eventID, targetTáctica, TypedValue.delRecordVivo)` desde el
   botón, **reutilizando el `TypedValue` del binding** (no copiarlo) y revalidando que el nodo sigue
   vivo antes de enviar.
4. Si el envío necesita además un contexto (`TacticTeamSelectionDropdownEventContext`), rellenarlo
   con `TeamSelectionIndex` = 0/1.

## Cómo iterar rápido (comandos usados en esta sesión)
- Compilar: `~/.dotnet/dotnet.exe build plugin/ProjectFM.Plugin -c Release -v q --nologo`
- Desplegar (falla si el juego está abierto): `node tools/deploy_plugin.mjs`
- Lanzar: `cmd /c start "" "steam://rungameid/4530370"` (carga la última partida sola).
- Log: `C:/Program Files (x86)/Steam/steamapps/common/Football Manager 27/BepInEx/LogOutput.log`
- Cerrar: `taskkill /IM fm.exe` (si aparece el diálogo *Save Before You Quit*, Yes/No/Cancel están
  en ~(899/952/1006, 588) a 1920x1080; a veces hace falta `taskkill /F`).
- Volcado de UI: **F10** (y F11 en el otro plugin).
- Utilidades en `work/`: `act.ps1` (click/move/sleep/shot por pasos), `fmclick.ps1` (solo pulsa si
  FM está en primer plano), `focus2.ps1`, `shot.ps1`.
- **Cuidado con el foco:** el usuario juega a PoE en el mismo monitor; comprobar
  `GetForegroundWindow` antes de cualquier clic (por eso existe `fmclick.ps1`).

## Estado del código al cerrar (compila y está desplegado: `a3fbb14c20b8…`)
- `Fm/TacticsBar.cs`: botones A/B llaman a `MenuEntries.TryInvoke` (no puede funcionar: ver arriba);
  `Complete Squad` → `EventFmxQuickPickUnpickedOnly` (funciona).
- `Fm/MenuActions.cs` (patch a `AddItem` con `Action`): **no se usa para este menú**; se deja porque
  no hace daño y documenta el intento.
- `Fm/ClickableRegistry.cs`: registro de `Clickable` (útil para la sonda y para futuros clicks
  programáticos).
- `Fm/Physical.cs`: **eliminado** (nada de ratón).
- Reglas aprendidas: no parchear métodos con structs por referencia (`EntryConfig&`) → *Application
  Error*; no encadenar eventos sintéticos tras un `ClickEvent`; `TryCast<T>()` siempre.


---

# Iteración 2 — la vía de los *bindings*, abierta y medida

## Herramientas nuevas (esto es lo que hace que el hilo sea rápido)
- **Canal de comandos por fichero** (`Fm/Cmd.cs`): se escribe
  `work/cmd.txt` (una orden por línea) y el plugin la ejecuta en ~15 frames. Órdenes:
  - `dump` → snapshot del árbol de bindings a `work/bindings.txt`
  - `probe <nodo>` → busca el nodo por nombre, lo describe y **serializa su Record** (bytes)
  - `list` → describe las selecciones guardadas (`TeamSelections`)
  - `select 0|1` → envía `EventFmxSelectTeamSelection` con el `TypedValue` **vivo** del binding
  - `send <NombreEvento>` → envía el evento con payload nulo al último destino de táctica
- **Snapshots automáticos** (`Fm/BindingProbe.cs`, cada 300 frames, sólo si ya hay destino de
  táctica): escriben a `work/bindings.txt` (`depth \t ruta \t propID \t tipo/asString/...`).
- **`Interop.Configure(Log)` estaba sin llamar** en `Plugin.cs`: por eso las sesiones anteriores
  no veían *nada* de `[Evt]`. Ahora sí: cada `SendEvent` se registra.
- **F10 ya no sirve para probar**: el teclado inyectado (`SendKeys`/`keybd_event`) no llega a Unity
  (input por *raw input*). De ahí el canal por fichero.

## Cómo se lee el árbol de bindings (verificado)
- Captura de instancias: `[HarmonyPatch(typeof(SI.Bindable.Bindings), "Update")]` y
  `"get_RootNode"` (los dos sin parámetros; los structs no se tocan).
- Recorrido: campo público `Bindings.m_root` y, por nodo, `m_name`, `m_firstChild`,
  `m_nextSibling`, `m_propID.id` y la propiedad `Value` (`SI.Core.TypedValue`).
  No hace falta construir `Bindings+Key` ni usar `ReadOnlySpan<char>`.
- **Crash aprendido:** recorrer el árbol dos veces (contar y luego escribir) mata el juego por
  `AccessViolation` (nodos liberados entre pasadas). Regla: **una sola pasada**, buffer en memoria,
  y sólo instancias vistas en los últimos ~90 frames. Nunca tocar instancias "viejas".
- El árbol grande es uno solo (`m_root.m_name == "."`, ~6.900 nodos con Tácticas abierta); el
  resto de las ~678.000 instancias capturadas son árboles por widget con 1 nodo.

## Hallazgo grande: el panel de selecciones se abre por evento
`Interop.Send("EventFmxManageTeamSelection", TypedValue.Null)` con el último destino de táctica
**abre el diálogo real "Manage Team Selection"** (filas A y B, Delete/Rename/OK). No crashea y no
necesita ratón. Con ese diálogo abierto el árbol materializa:

```
./d6e9c3a5a8ab23b4c97175ee642600bb43/Tactic/TeamSelections      prop=2037073738
    type=List`1  items=2[ DynamicReference, DynamicReference ]
./d6e9.../1/1/items0/0/row   → DynamicReference props=[1903577654, 1886680684]
./d6e9.../1/1/items0/0/row/DisplayValue = "A"
./d6e9.../1/1/items0/1/row/DisplayValue = "B"
./d6e9.../1/listselection   = Null
./d6e9.../Tactic             = TeamTacticReference
```

- Prop `1903577654` = `DisplayValue`; prop `1886680684` = `PropertyValue` (el número de la
  selección: el nodo no está bindeado, así que su valor no se ve en el árbol).
- **El nodo desaparece al cerrar el diálogo**: no se puede guardar el `TypedValue` y usarlo después
  (además los pooled values se liberan). Hay que **reconstruir** el payload o volver a materializar
  el nodo.
- Enviar `EventFmxSelectTeamSelection` con un item vivo de `TeamSelections` **no crashea**
  (`target=TeamTactic`, `data=DynamicReference`), pero no se observó cambio visible del once;
  ⚠️ *sin verificar* si aplicó la selección o la ignoró (A y B podían coincidir con el once actual).
- El diálogo **no emite ningún evento**: pulsar una fila u `OK` no produce `SendEvent`, así que no
  sirve para capturar el payload real del menú `Use Selection A/B`.

## Lo que sigue abierto
- El payload real del menú (`Use Selection A/B`) viaja como `Record`; el candidato natural es
  `Record { 1903577654: "A"|"B", 1886680684: <n> }` (o la `DynamicReference` equivalente).
  Falta el valor de `PropertyValue` de cada selección: probar `SI.Bindable.VisualFunctionLibrary
  .GetPropertyValue(DynamicReference)` (existe, RVA 0x1798110) o serializar el item con
  `RecordSerialisation.WriteRecord` (ya implementado: `Interop.RecordBytes`, orden `probe`).
- Alternativa si el payload exige el `Record` completo: materializar `TeamSelections` con
  `EventFmxManageTeamSelection` (abre diálogo, no es aceptable en producto) o reconstruir el
  `DynamicReference` con `new SI.Bindable.DynamicReference(Record)`.
- Los botones `First 11`/`Second 11` siguen sin cargar nada: `First 11` está **temporalmente**
  cableado a la sonda (`ProbeManageSelections`).

---

# Iteración 3 — RESUELTO: los botones cargan A/B

## Qué manda el juego (payload real, capturado con el menú a mano)
`EventFmxSelectTeamSelection`, destino **`SpeakTo`** (NO la táctica) y `Record` de **6 propiedades**
(49 bytes). Claves y tipos (descifrados con `work/decode.js`):

| PropertyID | tipo | A | B |
| --- | --- | --- | --- |
| 541733224 | null | – | – |
| 2053337174 | int8 | -1 | -1 |
| 1936077680 | int32 | **0** | **1** | ← índice de la selección |
| 1114984816 | int32 | 0 | 0 |
| 1114984822 | null | – | – |
| 1633903732 | null | – | – |

Identidad del destino (misma estructura que la real, cambia el id de instancia):
`825307168:102,<teamId>,1398040932:11,1768169504:1731802697,1886742884:366`

## Cómo se construye en el plugin
- `SI.Core.Record` **deriva de `Dictionary<uint, TypedValue>`** → se rellena con el indexador
  (`record[key] = TypedValue.Create(...)`). Los genéricos `InsertOrAssign<T>` **no respetan el tipo
  valor** (todo se serializa como un solo tipo) → no usarlos.
- Destino: nodo `SpeakTo` del árbol de bindings (`/E/SpeakTo`, profundidad 2) convertido a
  `SI.Interop.InteropReference` con `TryCast`. Se cachea tras el primer acierto.
- Envío: `GameInteropSubsystem.SendEvent(1349539155, speakTo, payload)` (`Interop.SendTo`).

## Verificado en juego (capturas en `work/shots/`)
- `112-A.png`: tras `build 0`, once de la **selección A** (11 jugadores, banquillo vacío "None Selected").
- `113-B.png`: tras pulsar **Second 11**, once de la **selección B** (Chupe, M. Young, Y. Peterson,
  Cuenca, Wurmbrand, Sordolas…) — distinto, banquillo también vacío.
- El log muestra `[Sel] destino SpeakTo: 825307168:102,…` y `[Act] enviado EventFmxSelectTeamSelection`.

## Notas
- El payload que se serializa desde el plugin sale con tipo `0x11` (número "compacto") en vez de
  `0x02` de 4 bytes; **el core lo acepta igual**.
- Los tipos `0x00` = null, `0x11` = número 1 byte, `0x02` = int32, `0x1a` = string (len u32 + chars).
- Leer el árbol de bindings sigue siendo delicado (`AccessViolation` si se recorre mientras el core
  lo libera); por eso el destino se busca **superficialmente (profundidad 12)**, una sola vez, y se cachea.
- El canal `work/cmd.txt` queda detrás de `[Debug] Commands = false` por defecto.

---

# Estado final (definición de hecho cumplida)

Pulsar **First 11** / **Second 11** en Tácticas carga la selección guardada A/B sin menús ni ratón.
Log verificado en juego:

```
[Sel] destino SpeakTo: 825307168:102,<teamId>,1398040932:11,1768169504:1731802697,1886742884:366
[Act] enviado EventFmxSelectTeamSelection (1349539155) target=… data=type=Record asString="SI.Core.Record"
[Tactics] selección A cargada (EventFmxSelectTeamSelection, destino SpeakTo)
[Tactics] selección B cargada (EventFmxSelectTeamSelection, destino SpeakTo)
```

Capturas: `work/shots/121-A.png` (selección A) y `work/shots/122-B.png` (selección B); onces distintos y
banquillo a "None Selected" (la selección guardada no incluye suplentes, es lo esperado).

## Cómo queda el código
- `Fm/SelectionProbe.cs`: `BuildPayload(index)` (Record exacto), `FindSelectTarget` (busca y **cachea**
  el `SpeakTo` con búsqueda superficial ≤ 12 niveles), `SendBuilt(index)`.
- `Fm/TacticsBar.cs`: los botones de selección llaman a `ApplySavedSelection` → `SendBuilt` y escriben
  la línea `[Tactics] selección X cargada …`. `Complete Squad` sigue con `EventFmxQuickPickUnpickedOnly`.
- `Fm/BindingProbe.cs`: sonda de lectura del árbol (sólo para diagnóstico y para el destino).
- `Fm/Cmd.cs` + `Fm/GeometryProbe.cs`: herramientas de desarrollo, **desactivadas** salvo
  `[Debug] Commands = true` en `config/projectfm.inboxfilter.cfg`.
- Se dejó de llamar a `MenuEntries.Scan()` (era de la vía del menú, ya descartada) → sin avisos
  `[Menu] fila "use selection a" sin Clickable` en el log.
- `Fm/MenuEntries.cs` / `Fm/MenuActions.cs` / `Fm/ClickableRegistry.cs` quedan sin uso; se pueden borrar
  en una limpieza (no se tocan para no arriesgar `Complete Squad`).

## Riesgos conocidos (para el futuro)
- Leer el árbol de bindings puede dar `AccessViolation` si el core libera nodos durante el recorrido.
  Mitigado: búsqueda superficial, una vez, con caché del destino. Si el juego cambia de táctica o de
  equipo, `SelectionProbe.ResetTarget()` (hoy no se llama; el catálogo de selecciones no cambia).
- El payload se reconstruye con el *layout* de 6 propiedades observado en FM 27.0.1; si un parche del
  juego cambia ese Record, hay que volver a capturarlo (el observador `[Evt] selección: bytes=…` de
  `Interop` ya lo vuelca y `work/decode.js` lo descifra).

---

# Iteración 4 — CTD en día de partido y arreglo

## Síntoma
Tras usar A/B sin problema en el primer partido, días después en la pantalla **día de partido →
Team Selection** (`FullScreenTeamSelection`), al pulsar **First 11** apareció el diálogo
*Application Error* de FM y el juego murió.

## Evidencia recogida
- `BepInEx/ErrorLog.log`: **sin excepción gestionada** → fallo **nativo**.
- `LogOutput.log`: **cero líneas** de esa pulsación → murió dentro del handler antes del primer log
  (construcción del payload o la serialización que se usaba para el log).
- `backtrace/bt-breadcrumbs-*`: última miga = panel `FullScreenTeamSelection`.
- El destino `SpeakTo` estaba **cacheado** desde la pantalla de Tácticas anterior: al cambiar de
  panel pudo quedar liberado (y se usaba en `IdentityOf`/`SendEvent`).

## Arreglo (build `2e571946c722…`, verificado en 3 partidos)
1. **Nada de serializar** en el camino de la pulsación (`RecordBytes` sólo en sondas de debug).
2. **Destino resuelto en cada pulsación**, sin caché, con búsqueda **superficial (profundidad 4)**.
3. **Payload reconstruido en cada pulsación** (los `TypedValue` son *pooled*: reutilizar uno liberado
   sería un AV).
4. **Logs por pasos** (`paso 1: payload`, `paso 2: destino`, `paso 3: enviando`) + `catch` con
   `LogError`, para que el siguiente fallo se localice en una línea.

## Regla aprendida (importante para el futuro)
En el camino de una pulsación de UI **no** llamar a serialización del juego, ni describir payloads, ni
usar referencias cacheadas entre pantallas. El árbol de bindings sólo se toca de forma superficial y
justo antes de usar el dato.

## Estado
- Probado por el usuario: 1.º partido (A + Complete Squad), 2.º (First 11 + Complete Squad), 3.º
  (Second 11 → First 11 → Complete Squad) — **sin CTD y sin efectos raros**.
- Sigue pendiente (limpieza opcional): borrar `Fm/MenuEntries.cs`, `Fm/MenuActions.cs`,
  `Fm/ClickableRegistry.cs` y las sondas (`Cmd`, `GeometryProbe`, `BindingProbe.Dump`) cuando no se
  necesiten más capturas.

## Paquete de distribución (actualizado)

- Nuevo paquete **`dist/ProjectFM 1.0/`**: sólo el plugin de este proyecto
  (`plugin/ProjectFM.Plugin.dll`, build `2e571946c722…`), `config/`, `README.txt`, `INSTALAR.cmd`,
  `DESINSTALAR.cmd`, `install.ps1`, `uninstall.ps1`. **No copia bundles ni ficheros de skin**: el mod
  trabaja en runtime, así que no hay dependencia de Golden Boy.
- `dist/ProjectFM Skin 1.0/` queda como **legacy** (llevaba 9 bundles de Golden Boy 1.0.4 y un plugin
  antiguo). Se puede borrar; no forma parte del producto.
- `install.ps1` ya escribe en la config las secciones reales (`[Tactics]`, `[Debug]`) y avisa si falta
  `BepInEx\interop`.

## Paquete final (autosuficiente)

`dist/ProjectFM 1.0/` (33 MB) contiene **todo** lo necesario:

```
plugin/ProjectFM.Plugin.dll                                   build 2e571946c722…
bepinex/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793.zip         cargador (sólo si falta)
config/projectfm.inboxfilter.cfg                              [Tactics] + [Debug]
install.ps1 | uninstall.ps1 | INSTALAR.cmd | DESINSTALAR.cmd
README.txt
```

- `install.ps1`: comprueba juego cerrado y admin; instala BepInEx **sólo si no existe**
  (`BepInEx\core\BepInEx.Preloader.dll`), deja marcador en `Backup\bepinex-instalado-por-projectfm.txt`;
  copia el plugin (backup del anterior); crea/completa la config. No toca bundles ni skins.
- `uninstall.ps1`: quita/restaura el plugin y, si el marcador existe, **pregunta** antes de borrar
  BepInEx.
- Los `.ps1` se guardan con BOM UTF-8: sin BOM, PowerShell 5.1 los lee como ANSI y un guion largo
  rompe el parseo (nos pasó y se detectó con `Parser::ParseFile`).
- `dist/ProjectFM Skin 1.0/` queda como legacy (bundles de Golden Boy); no se usa.

## Autocontenido (nada fuera del proyecto)

- `tools/deploy_plugin.mjs`: descubre el repo por `import.meta.url`; el juego se puede cambiar con
  la variable de entorno `FM27_DIR`.
- `work/*.ps1`: usan `$PSScriptRoot` (capturas en `work/shots`), sin rutas absolutas.
- Sondas del plugin (`Cmd`, `BindingProbe`, `Interop.CapturePath`): escriben en
  `%TEMP%\projectfm\` (`ProbePaths`), así el DLL no depende de dónde esté el repo.
- Todo lo necesario está dentro: `plugin/lib` (BepInEx + interop), `tools/bepinex/*.zip`,
  `evidence/` (dump/metadata), `tools/`, `work/` y `dist/ProjectFM 1.0` (paquete completo).
- Único externo por diseño: el juego (`.../Football Manager 27`) y el `.NET SDK` para compilar.

## Fix: `Complete Squad` dejó de funcionar al arreglar A/B

**Síntoma:** tras cargar A/B sin abrir menús, `Complete Squad` no hacía nada.

**Causa:** `EventFmxQuickPickUnpickedOnly` se enviaba con `Interop.LastTacticTarget`, que sólo se
rellena al **observar** un evento de táctica del juego (p. ej. pulsar Quick Pick a mano). Al dejar de
usar el Quick Pick del juego, ese destino se quedó a `null`:
`[Act] EventFmxQuickPickUnpickedOnly: aún no hay destino de táctica observado`.

**Arreglo:** `SelectionProbe.ResolveTactic()` lee la referencia `TeamTactic` del propio árbol de
bindings (nodo `_remap0`, profundidad 2) y se envía con `Interop.SendTo(...)`; si el árbol no la da,
se mantiene el respaldo del destino observado.

Verificado en juego: `[Tactics] destino _remap0 = 825307168:126,…` →
`[Act] enviado EventFmxQuickPickUnpickedOnly (880307018)` y el banquillo pasa de *0 of 12
(None Selected)* a **12 of 12**.

**Regla:** ningún botón debe depender de haber usado antes el Quick Pick del juego; cada evento toma
su destino del árbol (`SpeakTo` para selecciones, `_remap0`/`Tactic` para la táctica).

## Fix definitivo de `Complete Squad` (destino SpeakTo)

`EventFmxQuickPickUnpickedOnly` se mandaba con `Interop.LastTacticTarget`, que sólo existe si el
juego ha emitido algún evento de táctica (p. ej. pulsar su Quick Pick a mano). Al dejar de necesitar
ese paso, el destino quedaba `null` y el botón no hacía nada (sin crashear):
`[Act] EventFmxQuickPickUnpickedOnly: aún no hay destino de táctica observado`.

Solución (la que funciona y **no toca el árbol en profundidad**): mandarlo al **mismo destino que las
selecciones**, la referencia `SpeakTo` que ya resuelve `SelectionProbe.ResolveTarget()`:

```csharp
var target = SelectionProbe.ResolveTarget(out var name);   // SpeakTo (búsqueda ≤ 4 niveles)
Interop.SendTo("EventFmxQuickPickUnpickedOnly", target, TypedValue.Create(true));
// respaldo: Interop.Send(...) con el último destino observado
```

Verificado: `[Tactics] completo los puestos vacíos (destino SpeakTo)` y el banquillo pasa a 12 de 12.

## Lo que NO hay que volver a hacer (crashes comprobados)

| Intento | Resultado |
| --- | --- |
| Recorrer el árbol en profundidad (`TryFindValue`) desde una pulsación, en pantalla de día de partido | `AccessViolation` en `Node.get_m_firstChild` (Application Error) |
| Recorrer el árbol "por ruta exacta" (`raíz→E→_remap0`) | mismo AV: la instancia capturada puede estar liberada |
| Leer nodos dentro del patch `Bindings.Update/get_RootNode` en cada frame | **crash al arrancar el juego** (revertido) |
| Serializar el payload (`RecordSerialisation`) en la pulsación | crash nativo sin excepción gestionada (quitado) |

Regla: en la pulsación sólo se resuelve `SpeakTo` con búsqueda **superficial ≤ 4 niveles** (lo que
lleva funcionando desde el principio) y se envía. Nada de cachés entre pantallas ni recorridos largos.

## Pendiente de probar (usuario)

- Día de partido → Team Selection → First 11 / Second 11 / Complete Squad (era donde salía el error).
- Tras jugar un partido y avanzar días, volver a usarlos.
- Alternar A → B → Complete Squad varias veces seguidas.

## Verificación en sesión larga (usuario, build `48847d0a0560…`)

Contadores del `LogOutput.log` de esa sesión:

| Línea | Veces |
| --- | --- |
| `[Tactics] selección A cargada` | 8 |
| `[Tactics] selección B cargada` | 9 |
| `[Tactics] completo los puestos vacíos` | 7 |
| fallos (`aún no hay destino` / `sin destino` / `no pude cargar`) | **0** |

- `BepInEx/ErrorLog.log`: sólo las 3 líneas de Steam → **ninguna excepción gestionada**.
- `backtrace/bt-breadcrumbs`: 10 aperturas de `FullScreenTeamSelection`, 12 `InstantResultPanel`,
  12 `TeamSelectionInfoDialog` → se usó en día de partido (donde estaba el CTD) sin incidencias.
- Caso extra probado por el usuario: **editar la selección B** (cambiar un jugador) y luego pulsar
  `Second 11` → carga la versión editada. Correcto por diseño: el payload sólo lleva el **índice**
  (0/1) y el core lee la selección actual.

## Limpieza final (build `2e2a592cdfeb…`)

Borrados los restos de la vía del menú y de las sondas de desarrollo:

```
Fm/MenuEntries.cs      (aprendizaje de filas "Use Selection A/B": descartado)
Fm/MenuActions.cs      (captura de delegados de AddItem: no se usa en este menú)
Fm/ClickableRegistry.cs(registro de Clickable: sin uso)
Fm/Cmd.cs              (canal de comandos por fichero)
Fm/GeometryProbe.cs    (geometría/puntero sintético)
```

`TacticsBar.cs` reescrito a lo esencial (inyección de botones + 3 acciones + volcado F10) y
`Plugin.cs`/`HotkeyPatch.cs` sin los patches y ticks de esas sondas. Queda:

```
Fm/Interop.cs        puente de eventos UI→core (SendEvent, SendTo, identidades)
Fm/SelectionProbe.cs payload de 6 propiedades + destino SpeakTo + envío
Fm/BindingProbe.cs   única lectura del árbol (resolver SpeakTo, ≤ 4 niveles) + volcados
Fm/ProbePaths.cs     rutas de diagnóstico en %TEMP%\projectfm
Fm/TacticsBar.cs     botones First 11 / Second 11 / Complete Squad
Fm/UiDump, UiLayout, UiTree, Texts   utilidades de UI Toolkit
```

Verificado con el build limpio: `2×A`, `4×B`, `2×Complete Squad`, **0 fallos**,
`ErrorLog.log` sin excepciones.
