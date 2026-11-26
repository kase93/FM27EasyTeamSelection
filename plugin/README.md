# plugin/ — plugin BepInEx (filtro del buzón) y motor de escritorio

## `ProjectFM.Plugin` — lo único que se instala en el juego

Plugin BepInEx 6 IL2CPP para FM27. Hace **una sola cosa**: dejar el panel de Messages
mostrando únicamente los mensajes que requieren contestación, activando la pestaña **Tasks**
que ya trae el juego.

- No envía eventos al core ni toca la simulación: opera sobre UI Toolkit
  (`SI.Bindable.TabGroup` / `ButtonGroup`).
- Único enganche: `GameInteropSubsystem.Tick()` (por frame) + tecla **F10** para una pasada
  manual con volcado en el log.
- Sin dependencias propias: `ProjectFM.Plugin.dll` es autosuficiente (ya no necesita
  `ProjectFM.Core.dll`).

Detalles y evidencia: `docs/06-auto-read.md`.

### Instalar / compilar

```bash
# requiere .NET SDK 8 y las DLL de BepInEx + interop del juego en plugin/lib/
dotnet build plugin/ProjectFM.Plugin -c Release \
  -p:BepInExPluginsDir="C:/Program Files (x86)/Steam/steamapps/common/Football Manager 27/BepInEx/plugins"
```

Layout en el juego:

```
<BepInEx>/plugins/ProjectFM.Plugin.dll
<BepInEx>/config/projectfm.inboxfilter.cfg
```

### Configuración (`config/projectfm.inboxfilter.cfg`)

| Clave | Defecto | Significado |
| --- | --- | --- |
| `Filter/Enabled` | `true` | Mantener el panel en la pestaña Tasks. |
| `Filter/IntervalSeconds` | `2` | Segundos entre comprobaciones; `0` = solo F10. |
| `Filter/ExtraLabels` | vacío | Etiquetas extra de la pestaña (coma), si tu idioma no está en la lista. |

| Tecla | Acción |
| --- | --- |
| `F10` | Fija la pestaña Tasks y vuelca en el log los `TabGroup`/botones vistos |

### Log

```
[Filter] activo: fijando la pestaña Tasks cada 2s (+ F10 manual)
[Filter] Tasks activado por TabGroup (índice 2, 1 en total)
```

Si no la encuentra, F10 escribe `raíces/nodos/prof`, los `ids=[…]` de cada `TabGroup` y los
botones con su texto, que es lo necesario para ajustar `Filter/ExtraLabels`.

## Herramientas de escritorio (no se instalan en el juego)

| Proyecto | Para qué |
| --- | --- |
| `ProjectFM.Core` | Motor de selección (port de `engine/picker.mjs`): filtros, scoring, húngaro, banquillo. |
| `ProjectFM.Core.Tests` | Invariantes del motor y del plan de aplicación. |
| `ProjectFM.Cli` | Demo por consola con `data/*`, perfiles y paridad con el motor JS. |

```bash
dotnet build plugin/ProjectFM.sln
dotnet run --project plugin/ProjectFM.Core.Tests
dotnet run --project plugin/ProjectFM.Cli -- --profile examples/profile.rotacion.json
```
