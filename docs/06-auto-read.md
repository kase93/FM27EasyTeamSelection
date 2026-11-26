> **Nota:** el código de esta función vive ahora en su propio proyecto:
> <https://github.com/kase93/FM27AutoReadMessages> (plugin `Fm27AutoReadMessages.dll`).
> Este documento se queda aquí como referencia técnica (vías descartadas, cicatrices de interop).

# 06 · Buzón: marcar todo como leído automáticamente

Objetivo: que los mensajes informativos no bloqueen el botón Continue. Los que requieren
respuesta siguen disponibles (marcar como leído no los borra).

## 1. Solución final (verificada en runtime)

Se **repite el evento que genera el propio botón ✓**, sin tocar la UI:

```
EventFmxMarkAllHumanMessagesAsRead (99)
    objectTo = InteropReference "person:<humano>"
    data     = TypedValue con FM.UI.TeamReference (contexto del manager)
```

Implementación: `Fm/InboxMarkAll.cs`.

- Captura la referencia del humano de los eventos que el juego ya emite
  (`EventFmxStoreLastOpenedMessage`) y un `TeamReference` de cualquier evento que lo lleve.
- Si el ✓ nativo llega a emitirse (pulsación manual), guarda target + copia del payload
  (`TypedValue.CreateCopyFrom`) y a partir de ahí repite ese payload exacto.
- Reemite el evento cada `AutoRead/IntervalSeconds` (defecto **1 s**).

Evidencia de que funciona (`BepInEx/LogOutput.log`, sesión del 2026-11-16):

```
[AutoRead] payload del ✓ nativo capturado
[AutoRead] EventFmxMarkAllHumanMessagesAsRead enviado (1) target=person:1145176065 data=master
[AutoRead] ... enviado (150) ...            ← 150+ envíos, sin crash
```

## 2. Vías descartadas (con evidencia, por orden en que se probaron)

| Vía | Resultado |
| --- | --- |
| Opciones de mensajes del juego / suscripciones | solo suscriben **entidades** (`Person/Team/Competition/Award/…`), no categorías de noticia |
| Editar datos (`.fmf`/`.xml`) | los `.fmf` son frames **zstd**; no hay fichero de pesos de noticias editable |
| `EventFmxMarkAllHumanMessagesAsRead` con `objectTo=null` | `NullReferenceException` en `GamePlugin.SendEvent`; no marca nada |
| `EventFmxMarkPortalMessageAsRead` (75) por newsitem | payload correcto (identidad `newsitem:…`, `data` nulo) pero la UI no expone esas referencias: el árbol de bindings solo tenía 1 newsitem y `m_unreadMessages` llegaba vacío |
| Forzar la pestaña **Tasks** | funciona (`TabGroup.m_buttons.Select`), pero arrastra al usuario a Tasks en bucle; queda como opción (`Filter/ForceTasksTab=false`) |
| Pulsar el botón ✓ por código (`Clickable.SimulateSingleClick`) | no dispara nada: FM no usa `Clickable` |
| Despachar `ClickEvent`/`PointerDown`/`PointerUp` al botón | **crashea**: `AccessViolationException` en `VisualElement.SendEvent` (FM reconstruye la barra durante el dispatch y el elemento queda liberado) |

## 3. Cicatrices técnicas

- **Il2CppInterop devuelve el tipo declarado**: `ElementAt()` da `VisualElement`, así que
  `element is Button` / `is TabGroup` / `is TextElement` es **siempre false**. Hay que usar
  `TryCast<T>()`. Esto costó varios intentos (0 botones, 0 textos, 0 pestañas).
- Un `null` de Harmony no es `null` de C#: es un proxy con `Pointer == 0`. Desreferenciarlo
  produce `AccessViolationException` **no capturable**: hay que comprobar `Pointer != IntPtr.Zero`.
- El tooltip del ✓ no está en `VisualElement.tooltip` (lo pinta otro componente); el botón se
  identifica por `name` (`MarkAllReadButton`).

## 4. Configuración

| Clave | Defecto | Significado |
| --- | --- | --- |
| `AutoRead/Enabled` | `true` | repetir el evento "marcar todo como leído" |
| `AutoRead/IntervalSeconds` | `1` | segundos entre envíos; `0` = solo F10 |
| `Filter/ForceTasksTab` | `false` | dejar el panel en la pestaña Tasks (desactivado: molesta) |
| `Filter/MarkAllAsRead` | `false` | obsoleto: el clic por UI se retiró por el AV |

## 5. Límites

- No reduce la generación de noticias (vive en `game_plugin.dll`, nativo).
- Envía el evento también cuando no hay nada sin leer (inofensivo, pero es tráfico cada
  segundo). Mejora posible: leer el chip `Unread (N)` como texto y enviar solo si `N > 0`.
- Si en una partida nueva no se captura ninguna referencia de humano, el log lo dice
  (`[AutoRead] sin referencia del humano todavía`) y basta abrir Messages una vez.
