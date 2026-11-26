# 05 · Viabilidad de "pulsar un botón y aplicar el XI"

Pregunta: **¿puede el mod escribir la alineación en FM27 desde C#, sin tocar el nativo?**
Fecha del análisis: 2025-11-14. Todo lo que sigue sale del volcado (`evidence/`) o de pruebas
ejecutadas dentro del juego, no de suposiciones.

## 1. Las cuatro vías posibles

| Vía | Qué es | Evidencia | Veredicto |
| --- | --- | --- | --- |
| **A. Evento con `Record`** | replicar `SendEvent(EventFmxSwapPlayers=21, TeamTactic, Record)` | capturado al arrastrar: payload `SI.Core.Record` con 2 claves de 4 caracteres (`wDa7`, `bJQ8`), **ajenas** al catálogo de `TeamTactic`; semántica desconocida | ⚠️ posible pero **opaca**: obliga a ingeniería inversa del formato serializado (78–85 bytes por swap) |
| **B. Automatizar el `SIDropdown` de cada slot** | usar la API pública del propio control de la UI | `SI.Bindable.SIDropdown` (6217): `TrySetSelectedValue(TypedValue)` RVA 0x18138b0, `SetSelectedValue(TypedValue)` 0x1811a40, `SetChoicesAndSelectedIndex(List<TypedValue>, int)` 0x1810f80, `get_ChoicesCount()` 0x1815200, `.ctor()` 0x1814900 | ✅ **viable** |
| **C. Escribir en el árbol de bindings** | `Bindings.Set(ref Key, TypedValue, SetFlags)` | `node.Key` y `tree.Get(ref key)` ya funcionan en runtime; `Set` toma `Key` por `ref` (no se puede parchear, pero sí llamar) | ⚠️ posible, pero necesita localizar el nodo por slot y **forzar el envío al core**; más incógnitas que B |
| **D. Nativo (`game_plugin.dll`)** | hook en el core | 408 MB de C++ sin símbolos públicos | ❌ fuera de alcance |

## 2. Por qué B es la vía correcta

`SIDropdown` es **el mismo control que usa el jugador** para elegir quien ocupa cada slot. Su API
incluye, explícitamente, métodos para fijar la selección por código:

```csharp
// SI.Bindable.SIDropdown — RVAs verificadas
void  TrySetSelectedValue(SI.Core.TypedValue value);          // 0x18138b0
void  SetSelectedValue(SI.Core.TypedValue value);             // 0x1811a40
void  SetChoicesAndSelectedIndex(List<TypedValue> list, int index); // 0x1810f80
int   get_ChoicesCount();                                     // 0x1815200
void  SetChoices(List<SI.Core.TypedValue> choices);           // 0x1811090
void  .ctor();                                                // 0x1814900  (parcheable → captura)
```

Ventajas decisivas:

1. **No requiere el puente de datos ni el core.** Al fijar la selección, el propio widget hace lo
   que haría con un clic: actualiza sus bindings y el juego sigue su flujo normal (validaciones,
   reglas de competición, sincronización con el core).
2. **No hay que construir payloads opacos**: es la API del control, no un formato binario.
3. **`SetChoices`/`get_ChoicesCount` nos dan los candidatos por slot** (`List<TypedValue>`), que es
   justo lo que el motor necesita para decidir sin leer atributos del juego.

## 3. Qué datos hacen falta y cuáles no

| Necesidad del motor | ¿Disponible por esta vía? |
| --- | --- |
| Quién puede jugar en cada slot (candidatos) | ✅ `SIDropdown.SetChoices(List<TypedValue>)` + `get_ChoicesCount()` |
| Identidad de cada candidato (id estable) | ✅ `TypedValue` → `InteropReference.GetPersistentIdentity()` (ya usado y funcionando) |
| Orden de idoneidad | ✅ el propio orden de la lista de candidatos (la genera el juego) |
| Condición / forma / minutos | ❌ no expuestos (152 propiedades abiertas, ninguna de ellas) |
| Rotación, promesas, pin/veto, entrenamiento, prioridades | ✅ **de nuestro perfil** (`profile.json`), que es donde el usuario los define |

Consecuencia de producto: el mod **no re-rankea por calidad** (para eso usaría el orden del juego,
que ya la incorpora) y **aplica tus reglas** encima: rotación (memoria propia en `profile.json`),
tiempo prometido, vetos/pins, candado de entrenamiento y prioridad de posición/rol. Es exactamente
lo que pediste al principio: "que mis condiciones decidan, no las 12 variantes fijas".

## 4. Plan de implementación (4 incrementos, cada uno verificable)

| # | Incremento | Verificación |
| --- | --- | --- |
| 1 | `DropdownProbe`: parchear `SIDropdown..ctor()` y `SetChoices(List<TypedValue>)`; registrar cuántos dropdowns hay y cuántas opciones tiene cada uno | log: `[DD] dropdown #N choices=K` |
| 2 | Mapear **dropdown ↔ slot**: recorrer `StreamedTable.m_rows` (pares `BindingRoot + VisualElement`) y emparejar por puntero (`VisualElement.Pointer`) con los dropdowns capturados | log: `slot 3 (D (C)) → dropdown #7` |
| 3 | `Apply`: para cada slot, elegir candidato con el motor (reglas del perfil sobre la lista de candidatos) y llamar `TrySetSelectedValue` | el XI cambia en pantalla tras pulsar el botón |
| 4 | Persistir `rotation.lastStarts` al aplicar, para que la rotación funcione entre partidos | `profile.json` actualizado |

## 5. Riesgos y mitigaciones

| Riesgo | Probabilidad | Mitigación |
| --- | --- | --- |
| `m_rows`/punteros no casan con los dropdowns | media | alternativa: orden de creación de dropdowns vs orden de filas (S1..S9 van después de los 11) |
| `TrySetSelectedValue` no dispara el flujo de UI (solo cambia el texto) | baja-media | probar `SetSelectedValue`, y si no, `SetChoicesAndSelectedIndex` (que sí reasigna) |
| Los dropdowns de slot no tienen `choices` hasta abrirse | media | llamar a `LoadChoices()` (RVA 0x180f630) antes de leer |
| El juego revalida y rechaza (no inscrito, sancionado) | baja | es el comportamiento correcto: el juego manda; se registra el rechazo |
| Nuevo parche de SI cambia RVAs | segura a largo plazo | ya asumido: se revalida con el volcado (hito 3 repetible en 15 s) |

## 6. Veredicto

**El objetivo "pulsar un botón y que se aplique la alineación" es viable** por la vía B, con una
limitación conocida y aceptada: el ranking de calidad lo aporta el juego (orden de candidatos),
mientras las **condiciones del usuario** (estado, rotación, promesas, entrenamiento, prioridades)
las aporta el mod.

No hace falta cerrar el puente de lectura de atributos ni descifrar `SI.Core.Record`. Ese trabajo
queda como mejora futura (permitiría reordenar por condición/forma reales), no como bloqueo.

## 7. Resultado de la prueba de escritura (cierre del análisis)

Se implementó y se ejecutó dentro del juego:

1. Captura de los desplegables de slot por `SIDropdown..ctor()` y `SetChoices(List<TypedValue>)`:
   **14 dropdowns**, de los cuales **11 con `choices=26`** (los slots, con la plantilla completa).
2. `Apply`: para cada uno, `d.TrySetSelectedValue(d.m_choices[0])`:
   **`applied slots: 11`, sin excepciones**.
3. Resultado en pantalla: **la tabla seguía mostrando "None Selected"**. El campo no se rellenó.

Conclusión técnica: `TrySetSelectedValue` / `SetSelectedValue` son **invocables desde C# pero
inertes** cuando se llaman fuera del ciclo del propio control (no disparan el flujo que escribe en
los bindings de la fila y, por tanto, el juego no aplica nada). Requeriría replicar el flujo
interno del widget (eventos de la lista, `SelectionChanged`, contexto de fila), es decir, rehacer
su máquina de estados.

### Veredicto final

| Objetivo | Estado |
| --- | --- |
| Motor de condiciones con todas las reglas del usuario | ✅ terminado y probado (17 JS / 20 C#) |
| Panel de configuración dentro del juego (PickOptions) | ✅ funcionando y persistente |
| Leer la plantilla del juego | ⚠️ parcial: identificadores sí, atributos no |
| **Aplicar la alineación con un botón** | ❌ **no conseguido**: la API del control es inerte desde fuera |

El objetivo que pediste ("pulsar un botón y que se aplique") **no se ha alcanzado** con las vías
verificables desde BepInEx. Las opciones restantes (replicar la máquina de estados del widget, o
descifrar el `Record` que manda la UI al core) son proyectos de ingeniería inversa de varias
sesiones, sin garantía, y con riesgo de romper el juego en cada intento.
