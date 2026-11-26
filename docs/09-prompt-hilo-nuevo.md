# 09 · Prompt para el hilo nuevo (vía de los *bindings*)

Copia y pega el bloque siguiente como primer mensaje de un hilo nuevo, con cwd en la raíz
del repositorio.

---

Trabajas en el plugin BepInEx de FM27 (`plugin/ProjectFM.Plugin`, C# netstandard2.1, HarmonyX
sobre Il2CppInterop). Antes de tocar nada, lee `docs/08-handover-selecciones.md` completo: contiene
todo lo ya verificado y descartado en sesiones anteriores (no lo repitas).

## Objetivo de este hilo
Que los botones `First 11` y `Second 11` de la barra de Tácticas carguen las **selecciones
guardadas A y B** del juego **sin usar el ratón y sin abrir menús**. `Complete Squad` ya funciona
(evento `EventFmxQuickPickUnpickedOnly`); no lo toques.

## Hechos ya verificados (no repetir)
- El menú real está en `Quick Pick ▾ → Manage Team Line-up → {Save Team Selection, Manage Selection,
  Use Selection A, Use Selection B}`. El desplegable `Copy of Selection Info` **no** es eso: es el
  selector de vistas.
- Clics físicos (mover cursor) → **prohibido** por decisión de producto. `Fm/Physical.cs` está
  borrado; el mod no mueve el ratón.
- `SI.UI.MenuDescription.AddItem(…, Action)` **no se usa** para este menú (verificado: nunca se
  llama). Las sobrecargas `AddItem(…, EntryConfig&)` **crashean el proceso** al parchearlas.
- Las filas `Use Selection A/B` **sí se localizan** por texto agregado (el rótulo viene partido en
  “Use Selection” + “A”), pero **no tienen `Clickable`/`SIClickable`**: FM las hace clicables con
  callbacks de puntero y el handler solo vive mientras el menú está abierto. Por eso no se pueden
  capturar ni invocar después.
- El payload de `EventFmxSelectTeamSelection` es un `SI.Core.Record` opaco. Copiarlo
  (`TypedValue.CreateCopyFrom`) **crasheó** el juego en su día. Reenviar el payload original del
  evento también (objeto pooled liberado).

## Vía a explorar (la "cara")
Leer el `Record` de cada selección guardada desde el **árbol de bindings** del panel de táctica y
enviar `EventFmxSelectTeamSelection` con ese `TypedValue` **vivo** (sin copiarlo), revalidando que el
nodo sigue vivo antes de enviar.

Puntos de partida (líneas de `evidence/dump.txt`):
- `SI.Bindable.Bindings` 120384 (`Create`, `Bind`, `Set(Key&, TypedValue, SetFlags)`, `m_nodes`,
  `m_data`, `RootKey`, `RootNode`), `Bindings+Key`, `Bindings+HandlerAccess`, `IReadOnlyNode`.
- `SI.Bindable.BindingSubsystem` 119699, `BindingRoot` 123766, `BindingRootComponent` 120968,
  `StreamedTable` 131796 (`m_rows` con pares `BindingRoot + VisualElement` según docs/05 §4).
- `FM.UI.TacticTeamSelectionDropdownEvent` 35134 (`Target`, `Data`, `Team`, `Position`,
  `IsInPossession`, `TeamSelectionIndex`), `FM.UI.PluginContextMenuContributor` 2630
  (`PerformAction`, `RegisterItem`, closure `__c__DisplayClass44_0` con `text`/`actionID`/`data`).
- Enum de eventos: 306803 (`EventFmxSelectTeamSelection`, `EventFmxManageTeamSelection`, …).
  **No existe** un evento "load by index" con payload simple.

Plan sugerido:
1. **Sonda**: al pulsar F10, recorrer el árbol visible y volcar, para cada elemento con binding root,
   su `Key`/`Name`/path, tipo del valor y, si es `Record`, tamaño/`ToString`. Filtrar por rutas con
   `selection`/`TeamSelection`. Objetivo: localizar el nodo con la selección A y la B.
2. Confirmar si el `Record` del binding es **el mismo** que espera el evento (comparar con lo que
   captura `SendEventPatch`/`Interop.OnSend` cuando el usuario pulsa la entrada a mano una vez).
3. Enviar el evento desde el botón con el `TypedValue` del binding y `Interop.LastTacticTarget`
   como destino.
4. Si hace falta contexto, rellenar `TacticTeamSelectionDropdownEventContext` con
   `TeamSelectionIndex` = 0/1.

## Cómo trabajar en este repo
- Compilar: `~/.dotnet/dotnet.exe build plugin/ProjectFM.Plugin -c Release -v q --nologo`
- Desplegar (se niega si el juego está abierto): `node tools/deploy_plugin.mjs`
- Lanzar FM27: `cmd /c start "" "steam://rungameid/4530370"` (carga la última partida sola).
- Log: `C:/Program Files (x86)/Steam/steamapps/common/Football Manager 27/BepInEx/LogOutput.log`
- Cerrar: `taskkill /IM fm.exe`; si sale *Save Before You Quit* (Yes/No/Cancel en ~899/952/1006,588 a
  1920x1080) o no responde, `taskkill /F`.
- Volcado de UI: **F10**. Utilidades en `work/`: `act.ps1`, `fmclick.ps1`, `focus2.ps1`, `shot.ps1`.
- **El usuario tiene PoE en el mismo monitor**: comprueba `GetForegroundWindow` antes de cualquier
  clic (usa `work/fmclick.ps1`); si FM no está delante, no pulses.
- El usuario prefiere cargar partida y pulsar botones él; tú compilas, despliegas, abres/cierras el
  juego y lees el log.

## Reglas que no se pueden romper
- Nada de mover el ratón ni sintetizar clics sobre menús del juego.
- No parchear métodos con structs por referencia (`EntryConfig&`): tumba el proceso.
- No copiar payloads opacos (`Record`); reutilizar el objeto vivo o no enviar.
- Cada cambio: compilar → desplegar → 1 prueba concreta → leer el log. Nada de ciclos a ciegas.
- Al terminar cada iteración, actualizar `docs/08-handover-selecciones.md` con lo verificado.

## Definición de "hecho"
Pulsar `First 11` (o `Second 11`) en Tácticas cambia el once al de la selección guardada, sin
abrir menús ni mover el cursor, y queda registrado en el log
(`[Tactics] selección A cargada …`). Si tras la sonda se concluye que el `Record` del binding no
sirve para el evento, dilo claramente y propón la alternativa (o el abandono) en vez de seguir
iterando.
