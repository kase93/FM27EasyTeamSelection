# 07 · Botones en la barra de táctica (selecciones guardadas + puestos vacíos)

Objetivo de producto: en la pantalla de **Táctica**, junto al botón *Quick Pick*, tener botones
separados para lo que hoy está escondido en menús:

```
[ A ] [ B ] [ C ] [ D ] [ E ]   [ Sin usar ]
```

- **A…E** — cargan la selección guardada del juego (*Use Selection A/B/…* del menú
  *Manage Selection*).
- **Sin usar** — completa solo los puestos que siguen vacíos (*Pick Unpicked*).

## Por qué no se hace en la "skin"

La skin de FM27 (carpeta `Ejemplo/Golden Boy Skin 1.0.4`) **no** es texto editable: son 9
AssetBundles de Unity (`ui-styles_*`, `ui-visualtreeassets_*`, `ui-tileslayouts_*`…) con la UI
compilada (UI Toolkit). Los botones y sus acciones no están en XML: las composiciones solo
declaran *grids* de elementos, y las acciones viven en el código IL2CPP (`GameAssembly.dll`) y en
el core nativo. Por eso este cambio se hace en el plugin, no en los bundles.

## Cómo lo hace el plugin (`Fm/TacticsBar.cs`, `Fm/EventProbe.cs`)

1. **Ancla**: cada 45 frames se recorre el árbol de UI Toolkit (`UIDocument.rootVisualElement`) y
   se busca un `Button` cuyo texto sea *Quick Pick* (o *Elección rápida* / *Selección rápida* /
   *Acción rápida* / *PickOptions*; configurable en `[Tactics] QuickPickLabels`).
2. **Inyección**: se crean `Button` de UI Toolkit y se insertan **antes** del ancla, en la misma
   fila (`parent.Insert(IndexOf(anchor), …)`). No se toca ningún bundle ni el USS: cada botón
   copia las clases USS del propio botón *Quick Pick* (`GetClassesForIteration()`), así hereda el
   aspecto de la skin (incluida Golden Boy).
3. **Acción**: al pulsar, se envía el evento del juego con la API que usa su propia UI:

   ```csharp
   // FM.GamePlugin.GameInteropSubsystem (docs/03 §1)
   void SendEvent(uint eventID, SI.Interop.InteropReference objectTo, SI.Core.TypedValue data);
   ```

   | Botón | Evento | Payload |
   | --- | --- | --- |
   | A…E | `EventFmxSelectTeamSelection` | `TypedValue.Create(index)` (0 = A) |
   | Sin usar | `EventFmxQuickPickUnpickedOnly` | `TypedValue.Create(true)` |

   `objectTo` es la referencia de táctica (**TeamTactic**). El mod no la inventa: la aprende del
   primer `SendEvent` de táctica que hace el propio juego (Quick Pick, cambios de instrucciones,
   etc.), que es justo lo que registra `Fm/EventProbe.cs`.

4. **Estilo de vida**: si el usuario cambia de pantalla, el elemento se desprende del árbol y la
   siguiente pasada vuelve a inyectar los botones.

## Diagnóstico

| Log | Significado |
| --- | --- |
| `[Evt] EventFmxQuickPick = 43` | IDs del enum resueltos en runtime |
| `[Evt] #12 EventFmxQuickPick (43) target=… data=type=Boolean asString="True"` | evento observado (referencia + payload) |
| `[Tactics] 6 botones añadidos junto a "Quick Pick"` | inyección hecha |
| `[Tactics] no encontré el botón Quick Pick…` | fuera de Táctica, o la etiqueta cambia en tu idioma → añádela en `[Tactics] QuickPickLabels` |
| `[Tactics] aún no hay destino de táctica…` | pulsa una vez el Quick Pick del juego para que el mod aprenda la referencia |
| `[Act] enviado EventFmxSelectTeamSelection (…)` | evento lanzado |
| `[Act] … falló: …` | el core rechazó el payload (se ve el tipo de excepción) |

**F10** vuelca los botones del árbol visible (texto, clases USS y padre) y los últimos eventos.
Con eso se ajustan las etiquetas o la posición sin reiniciar a ciegas.

## Configuración (`config/projectfm.inboxfilter.cfg`)

| Clave | Defecto | Significado |
| --- | --- | --- |
| `Tactics/Enabled` | `true` | Añadir los botones |
| `Tactics/SelectionCount` | `5` | Cuántas selecciones guardadas (A–E) |
| `Tactics/QuickPickLabels` | vacío | Etiquetas del ancla separadas por comas |
| `Tactics/UnpickedLabel` | `Sin usar` | Texto del botón de puestos vacíos |

## Pendiente de verificar en runtime

- Forma exacta del payload de `EventFmxSelectTeamSelection` (el probe lo registra si pulsas
  *Use Selection A* en el menú del juego: así se confirma si es un índice, un id de selección o
  una referencia).
- Que el core acepte `EventFmxQuickPickUnpickedOnly` sin destino distinto del TeamTactic.

---

## Estado (cerrado): First 11 / Second 11 funcionan

La forma exacta del payload de `EventFmxSelectTeamSelection` ya está confirmada (Record de 6
propiedades, índice de selección en la clave `1936077680`) y el destino es la referencia `SpeakTo`
del panel, no la táctica. Detalle completo en `docs/08-handover-selecciones.md` (iteración 3).
