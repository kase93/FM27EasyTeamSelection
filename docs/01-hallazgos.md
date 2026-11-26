# 01 · Hallazgos sobre FM27 (reconocimiento del binario)

Todo lo que sigue está verificado sobre la instalación local el **2025-11-14**, no es
especulación. Cada dato indica de dónde sale para que se pueda reproducir.

## 1. Qué es FM27 técnicamente

| Elemento | Valor |
| --- | --- |
| Instalación | `C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27` |
| Datos de usuario | `%USERPROFILE%\Documents\Sports Interactive\Football Manager 27` |
| Motor | **Unity 6.3** (`6000.3.18f1`), backend **IL2CPP** |
| Qué hay en la raíz | `fm.exe` (1 MB, launcher), `UnityPlayer.dll` (36 MB), **`GameAssembly.dll` (59 MB, todo el C# del juego compilado AOT)**, `fm_Data\` (5,9 GB) |
| Core nativo | `fm_Data\Plugins\x86_64\game_plugin.dll` (**408 MB**, C++ del juego/simulación) |
| Datos del juego | `shared\data\*.fmf` (1,9 GB), `data\game_simulation\*.fmf` (354 MB) |
| Metadata IL2CPP | `fm_Data\il2cpp_data\Metadata\global-metadata.dat` (15,7 MB, **versión 39**) |
| Símbolos | `fm_Data\il2cpp_data\il2cpp.usym` (87 MB, con **rutas de código fuente internas**) |
| DRM / online | `steam_api64.dll` (Steam), EOS SDK y PlayFab (online), Backtrace (crash reporting) |

Dos piezas de código de juego distintas:

1. **`GameAssembly.dll`** → capa C# (UI y lógica de presentación), compilada con IL2CPP.
2. **`game_plugin.dll`** → núcleo nativo (simulación, base de datos, reglas). Exporta
   `i_game_plugin_get_instance` y cientos de símbolos `simatchplayback__si__match__i_plugin_match_interface_*`.

La app Unity habla con el core nativo a través de un puente marshaled que internamente
se llama `IGamePlugin` (`FM.GamePlugin.dll`, `GameInteropSubsystem`, `EventToPlugin`,
`EventFromPlugin`).

> ⚠️ Corrección importante: en una primera lectura parecía un sistema de plugins de
> terceros. **No lo es.** `IGamePlugin` es el contrato interno Unity↔core. Además
> `GetPluginDirectoryPath` pertenece a Backtrace/crashpad (nombres de crash handlers:
> `GetDefaultPathToCrashpadHandler`), no al juego. No hay evidencia de carga de DLLs de
> mods por parte del juego.

## 2. Código fuente interno filtrado (rutas completas)

`il2cpp.usym` contiene rutas de compilación de **6.184 ficheros `.cs`**, p. ej.:

```
/TeamCity/work/fm27-6000.3.18f1-custom-xcode-26.2/apps/game/packages/com.fm.gameplugin/Runtime/GamePlugin.cs
/TeamCity/work/fm27-6000.3.18f1-custom-xcode-26.2/shared/packages/com.si.lattice/...
/TeamCity/work/fm27-6000.3.18f1-custom-xcode-26.2/shared/packages/com.si.ui/...
Unity/Assets/Scripts/UI/GameModules/TacticTeamSelectionDropdownHandlerModule.cs
Unity/Assets/Scripts/UI/Events/TacticTeamSelectionDropdownEvent.cs
```

Paquetes internos por número de ficheros: `com.si.lattice` (372), `com.si.bindable` (313),
`com.si.core` (144), `com.si.ui` (143), `com.si.citygen` (68), `com.fm.gameplugin` (14).

La UI está organizada en `Unity/Assets/Scripts/UI/{Events,GameModules,DataProviders,DataReferences}`,
y **usa Unity UI Toolkit** (clases USS reales: `plugin-context-menu-entry-container`,
`plugin-context-menu-entry-text`, `plugin-context-menu-bindings`).

## 3. El Quick Pick tal como existe hoy

En `global-metadata.dat` aparecen los identificadores de las acciones del menú Quick Pick:

```
EventFmxQuickPick                  EventFmxQuickPickBestXI
EventFmxQuickPickEntireTeam        EventFmxQuickPickRolesIP
EventFmxQuickPickRolesOOP          EventFmxQuickPickRotatedSlight
EventFmxQuickPickRotatedMore       EventFmxQuickPickRotatedFull
EventFmxQuickPickUnpickedOnly      EventFmxQuickPickYoungsters
EventFmxCaptainQuickPick           EventFmxPenaltyTakerQuickPick
```

Y el mecanismo por-slot con el que se asigna/limpia cada puesto:

```
EventFmxTeamSelectionPickPlayer               EventFmxTeamSelectionClearPlayer
EventFmxTeamSelectionClearOrPickPlayerAuto    EventFmxTeamSelectionCheckBoxClicked
TacticSelectPlayerForPositionDropdownEventContext
SelectPlayerEvent / SelectPlayerEventContext
ConfirmTeamSelectionEvent / TeamSelectionIndex / TeamSelectionIndiciesInFormation
```

Conclusión de ingeniería: **el Quick Pick es una acción de UI que produce eventos con
nombre, y la asignación de cada slot es otro evento independiente.** Es decir, se puede
interceptar el botón y emitir nuestras propias asignaciones sin tocar la simulación.

Lo que **no** existe: ningún fichero de configuración del quick pick en
`Documents\Sports Interactive\Football Manager 27\` (allí solo hay `tactics`, `views`,
`filters` de búsqueda, `graphics`, `editor data`, `games`, `matches`…).

## 4. Consecuencia práctica

| Camino | Viabilidad | Notas |
| --- | --- | --- |
| Datos (`.fmf`, `editor data`) | ❌ | permite editar base de datos, no la lógica de selección |
| UI Toolkit (UXML/USS) | ⚠️ parcial | cambiar textos/layout sí; la lógica de pick no está en la UI declarativa |
| **Hook C# en runtime (BepInEx 6 IL2CPP)** | ✅ recomendado | interceptar `EventFmxQuickPick*`/`PickPlayer` y emitir nuestra selección |
| Hook nativo en `game_plugin.dll` | ⚠️ posible pero caro | 408 MB de C++, sin símbolos públicos, mucho riesgo |
| App externa tipo editor (FMRTE) | ❌ para esto | no puede reordenar la alineación en vivo |

## 5. Riesgos y límites a tener en cuenta

- **BepInEx 6 para Unity 6.3 IL2CPP** es el eslabón más frágil: hay que verificar que
  el interop IL2CPP reconocimiento la metadata v39 de este build.
- Steam + EOS + PlayFab: usar el mod **solo en partidas offline**. Un plugin inyectado en
  un modo online puede considerarse manipulación; no lo hagamos.
- Cada parche de SI (GameAssembly y metadata cambian de build) obliga a revalidar hooks.
  Por eso el motor de decisión debe vivir **fuera** de los hooks, en su propia capa
  testeable (lo que ya está hecho en `engine/`).
- Sin anti-cheat de kernel detectado en la carpeta del juego, pero eso no garantiza nada
  a futuro.

## 6. Herramientas usadas (en `tools/`)

| Script | Para qué |
| --- | --- |
| `meta_header.js` | lee cabecera de `global-metadata.dat` (sanity, versión, secciones) |
| `extract_sources.js` | saca las rutas `.cs` de `il2cpp.usym` |
| `tree.js` | agrupa rutas por directorio para explorar la arquitectura |
| `rea_signatures.js` | firmas C#-like (campos, métodos, parámetros, RVA) desde el Evidence de REA |
| `dump_cs.js` | volcado completo tipo `dump.cs` (20 024 tipos, 142 810 métodos) |
| `install-bepinex.ps1` | instala BepInEx 6 en FM27 y prepara `plugin/lib` (dry-run por defecto) |
| `fm27_tokens.txt` / `si_sources.txt` | volcados ya generados para grepear rápido |

Ejemplo:

```bash
node tools/tokens.js "…/global-metadata.dat" "quickpick" 6
grep -i teamselection tools/si_sources.txt
```
