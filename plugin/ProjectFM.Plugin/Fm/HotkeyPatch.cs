using System;
using HarmonyLib;

namespace ProjectFM.Plugin.Fm
{
    /// <summary>
    /// Único enganche periódico al juego: <c>GameInteropSubsystem.Tick()</c> corre por frame, no
    /// tiene parámetros ni structs (seguro de parchear). Desde ahí se mantienen el filtro del
    /// buzón y los botones de la pantalla de táctica.
    /// F10 ejecuta una pasada con volcado detallado en el log.
    /// </summary>
    [HarmonyPatch(typeof(FM.GamePlugin.GameInteropSubsystem), nameof(FM.GamePlugin.GameInteropSubsystem.Tick))]
    internal static class HotkeyPatch
    {
        private static void Postfix(FM.GamePlugin.GameInteropSubsystem __instance)
        {
            try { Interop.Capture(__instance); } catch { }
            try { TacticsBar.Tick(); } catch { }
            try { BindingProbe.Tick(); } catch { }

            try
            {
                var keyboard = UnityEngine.InputSystem.Keyboard.current;

                if (keyboard != null && keyboard.f10Key.wasPressedThisFrame)
                {
                    Dump();
                }

                // Respaldo legacy (puede no responder en este juego)
                if (UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.F10))
                {
                    Dump();
                }
            }
            catch { }
        }

        private static void Dump()
        {
            try { TacticsBar.Dump(); } catch { }
            try { Interop.Dump(); } catch { }
            try { BindingProbe.Dump(); } catch (Exception e) { PluginHost.Log?.LogWarning("[Bind] volcado falló: " + e.GetType().Name + ": " + e.Message); }
        }
    }
}
