using HarmonyLib;

namespace ProjectFM.Plugin.Fm
{
    /// <summary>
    /// Captura la instancia real de <c>GameInteropSubsystem</c>.
    /// <c>Initialise()</c> no tiene parámetros ni structs: es seguro de parchear.
    /// </summary>
    [HarmonyPatch(typeof(FM.GamePlugin.GameInteropSubsystem), "Initialise")]
    internal static class InteropInitialisePatch
    {
        private static void Postfix(FM.GamePlugin.GameInteropSubsystem __instance)
        {
            try { Interop.Initialise(__instance); } catch { }
        }
    }

    /// <summary>
    /// Observa todo evento UI→core. Los tres parámetros son referencias (clases), así que el
    /// patch no sufre el problema de structs por valor descrito en docs/03 §7.6.
    /// </summary>
    [HarmonyPatch(typeof(FM.GamePlugin.GameInteropSubsystem), "SendEvent")]
    internal static class SendEventPatch
    {
        private static void Prefix(uint __0, SI.Interop.InteropReference __1, SI.Core.TypedValue __2)
        {
            try { Interop.OnSend(__0, __1, __2); } catch { }
        }
    }

    /// <summary>
    /// Registra instancias vivas de <c>SI.Bindable.Bindings</c>. Los dos métodos no tienen
    /// parámetros: seguros de parchear (ver docs/03 §7.6). Sólo se guardan como "vistas hace
    /// poco" para que la sonda de F10 no toque árboles ya liberados.
    /// </summary>
    [HarmonyPatch(typeof(SI.Bindable.Bindings), "Update")]
    internal static class BindingsUpdatePatch
    {
        private static void Postfix(SI.Bindable.Bindings __instance)
        {
            try { BindingProbe.Seen(__instance); } catch { }
        }
    }

    [HarmonyPatch(typeof(SI.Bindable.Bindings), "get_RootNode")]
    internal static class BindingsRootNodePatch
    {
        private static void Postfix(SI.Bindable.Bindings __instance)
        {
            try { BindingProbe.Seen(__instance); } catch { }
        }
    }
}
