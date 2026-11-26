# 02 · Arquitectura del mod "Quick Pick con condiciones"

## Idea

No reimplementamos el juego: **sustituimos la decisión** del Quick Pick y dejamos que el
juego ejecute la asignación con sus propios eventos (`EventFmxTeamSelectionPickPlayer`).

```
                      ┌──────────────────────────────────────────┐
   perfil del usuario │  Motor de selección (reglas + scoring)   │  ← testeable, sin juego
   (JSON)  ──────────►│  engine/picker.mjs  →  port a C#         │
                      └───────────────┬──────────────────────────┘
                                      │  XI + banquillo + explicación
                                      ▼
   ┌───────────────────────────────────────────────────────────────┐
   │ Plugin BepInEx (C#) dentro de FM27                            │
   │  · hook al botón/menú Quick Pick                              │
   │  · lee plantilla (atributos, forma, condición, minutos, …)     │
   │  · llama al motor                                             │
   │  · emite PickPlayer por cada slot (1..11) y banquillo         │
   │  · panel de UI Toolkit con el desglose de cada decisión       │
   └───────────────────────────────────────────────────────────────┘
```

## Capas

### 1. Capa de datos (`SquadSnapshot`)

Contrato estable, independiente del juego. Un jugador:

```jsonc
{
  "id": "p17", "name": "C. Duarte", "age": 29,
  "positions": { "ST (C)": 20, "AM (C)": 15 },   // familiaridad 0..20 por posición
  "ability": 82, "potential": 85,
  "form": 66, "conditionPct": 91, "sharpness": 88, "morale": 0,
  "minutesLast14d": 660, "minutesLast7d": 180,
  "injured": false, "banned": false, "registered": true,
  "clubTrained": false, "homeGrown": false,
  "preferredRole": "AF", "traits": ["Plays With Back To Goal"]
}
```

En el juego esto se rellena desde la API C# existente. Las firmas ya están volcadas
(`TacticsTeamSelectionTableReference`, `TacticsTeamSelectionIndexReference`, `RolesData.GetEntry`,
`RoleDataEntry`, y las claves `TacticsSlot`/`TacticsSlotValue`/`TacticsPositionID`/`TacticsRoleID`),
ver `docs/03-firmas-il2cpp.md` §2.7–§2.10. Falta confirmar en runtime la ruta exacta por jugador
dentro del árbol `SI.Bindable.Bindings`; mientras tanto el motor se alimenta de un snapshot JSON
con este mismo contrato (`plugin/README.md`).

### 2. Motor de decisión (`engine/picker.mjs` → C#)

1. **Filtros duros** — lesionado, sancionado, no inscrito, familiaridad < mínimo,
   condición < mínimo, vetado por el usuario.2. **Score por slot** — media ponderada de calidad, forma, condición, ritmo, moral y
   encaje de rol + ajuste fino por familiaridad − penalización por carga acumulada.
3. **Asignación global óptima** — algoritmo húngaro (Kuhn-Munkres) sobre la matriz
   jugadores×slots: evita el error clásico de "el mejor jugador para cada puesto" cuando
   dos puestos compiten por el mismo futbolista.
4. **Reparación de reglas de plantilla** — mínimo de sub-21 y de formados en club, con
   intercambios 1×1 de coste mínimo (penalizando tocar portero y delantero).
5. **Banquillo** — portero suplente + cobertura de cada línea + mejores disponibles.
6. **Traza explicable** — por qué entra cada uno, alternativas y ajustes aplicados.

Todo esto ya está implementado y con pruebas (`node engine/picker.test.mjs`).

### 3. Integración con el juego (pendiente de verificar en runtime)

Dos puntos de enganche, en orden de preferencia:

**A. Hook de la acción de UI (preferido, y ya localizado)**

- El botón/menú del Quick Pick está en FMX (UXML/USS) y su acción desemboca siempre en
  `FM.GamePlugin.GameInteropSubsystem.SendEvent(uint eventID, InteropReference objectTo, TypedValue data)`,
  con `eventID` tomado del enum `FM.GamePlugin.InteropEventIDs` (`EventFmxQuickPick*`).
  Ver `docs/03-firmas-il2cpp.md` §1–§3.
- El plugin parchea esa función: si el ID es un Quick Pick, ejecuta su motor y emite
  `EventFmxTeamSelectionPickPlayer` por slot; el juego sigue validando todo (inscripciones,
  reglas de competición) al aplicar los picks.
- Ventaja: no se toca el algoritmo original ni el core nativo.

**B. Sustituir el resultado (fallback)**

- Dejar que el juego haga su Quick Pick y reescribir la alineación inmediatamente después,
  slot por slot, con nuestros picks. Más feo visualmente pero mucho más simple de
  enganchar si A no se localiza rápido.

## Formato de configuración del usuario

`spec/profile.schema.json` + ejemplo `examples/profile.liga-esports.json`.

```jsonc
{
  "version": 1,
  "name": "Liga — rotación por carga con cantera",
  "weights": { "ability": 0.40, "form": 0.24, "condition": 0.16, "sharpness": 0.08, "morale": 0.04, "roleFit": 0.08 },
  "rules": {
    "minFamiliarity": 15, "minConditionPct": 70,
    "maxMinutesLast14d": 540, "rotationPenaltyPer10Min": 0.8,
    "minYoungstersInXI": 1, "maxAgeYoungster": 21, "minClubTrainedInXI": 4
  },
  "pins": { "st": "p17" },          // "este sí o sí"
  "vetos": ["p10"]                  // "este ni convocado"
}
```

Extensiones naturales (siguiente iteración, ya previstas en el esquema):

- `presets`: "partido importante", "rotación total", "copa con suplentes", "derbi".
- condiciones por rival: `si rival juega con extremos rápidos → laterales defensivos`.
- condiciones de mercado: `no alinear a quien está en negociación de traspaso`.
- condiciones de trayectoria: `minutos para jóvenes promesas` (cuota por promesa).

## Hitos

| # | Hito | Estado |
| --- | --- | --- |
| 1 | Reconocimiento del binario, arquitectura y puntos de enganche | ✅ hecho (`docs/01-hallazgos.md`) |
| 2 | Motor de condiciones + esquema + pruebas (+ port C# con paridad exacta) | ✅ hecho (`engine/`, `plugin/ProjectFM.Core`) |
| 3 | Volcado IL2CPP con firmas (REA 6.9.0, metadata v39) | ✅ hecho (`docs/03-firmas-il2cpp.md`) |
| 4 | Entorno de mod: BepInEx 6 IL2CPP cargando en FM27 | ⏳ falta instalar BepInEx y compilar `plugin/ProjectFM.Plugin` |
| 5 | Plugin MVP: leer plantilla → motor → aplicar picks | ⏳ source hecho; falta payload y lectura de datos en runtime |
| 6 | Panel UI Toolkit con explicación del XI | pendiente |
| 7 | Perfiles por competición y presets | pendiente |

### Lo que cambió con el hito 3

El punto de enganche ya no es "buscar el VisualElement del botón": **toda la UI habla con el
core a través de `FM.GamePlugin.GameInteropSubsystem.SendEvent(uint eventID, InteropReference, TypedValue)`**
y los `EventFmxQuickPick*` son miembros del enum `FM.GamePlugin.InteropEventIDs`, no clases de
evento. El plugin parchea esa función, detecta el ID y sustituye la decisión. Ver
`docs/03-firmas-il2cpp.md` §1–§3.

### Lo que queda por confirmar en runtime (no se inventa)

1. Valor numérico de cada `EventFmx*` (se resuelve con `Enum.GetNames/GetValues` en el plugin).
2. Forma del `TypedValue` de `EventFmxTeamSelectionPickPlayer` y qué `InteropReference` lleva.
3. Ruta de lectura de la plantilla en el árbol `SI.Bindable.Bindings`.

El plugin arranca en `Mode=Probe` y con `EmitPicks=false` justo por eso: registra evidencia en
`BepInEx/LogOutput.log` sin tocar la alineación.
