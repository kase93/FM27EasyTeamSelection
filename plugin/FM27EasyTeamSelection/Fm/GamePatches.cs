using FM.GamePlugin;
using HarmonyLib;
using SI.Interop;

namespace FM27EasyTeamSelection.Fm
{
    /// <summary>
    /// The four game entry points we observe. All of them are postfixes with no parameters and
    /// no by-value structs, which is the only safe way to patch this build: a patch on a method
    /// taking a struct by value crashes the game with an Application Error.
    /// </summary>
    internal static class GamePatches
    {
        [HarmonyPatch(typeof(GameInteropSubsystem), nameof(GameInteropSubsystem.Tick))]
        private static class TickPatch
        {
            private static void Postfix(GameInteropSubsystem __instance)
            {
                try { Interop.Capture(__instance); } catch { }
                try { TacticsBar.Tick(); } catch { }
            }
        }

        [HarmonyPatch(typeof(GameInteropSubsystem), nameof(GameInteropSubsystem.Initialise))]
        private static class InitialisePatch
        {
            private static void Postfix(GameInteropSubsystem __instance)
            {
                try { Interop.Capture(__instance); } catch { }
            }
        }

        [HarmonyPatch(typeof(GameInteropSubsystem), nameof(GameInteropSubsystem.SendEvent))]
        private static class SendEventPatch
        {
            private static void Postfix(uint __0, InteropReference __1, SI.Core.TypedValue __2)
            {
                try { Interop.OnSend(__0, __1, __2); } catch { }
            }
        }

        [HarmonyPatch(typeof(SI.Bindable.Bindings), "Update")]
        private static class BindingsUpdatePatch
        {
            private static void Postfix(SI.Bindable.Bindings __instance)
            {
                try { BindingTree.Seen(__instance); } catch { }
            }
        }

        [HarmonyPatch(typeof(SI.Bindable.Bindings), "get_RootNode")]
        private static class BindingsRootNodePatch
        {
            private static void Postfix(SI.Bindable.Bindings __instance)
            {
                try { BindingTree.Seen(__instance); } catch { }
            }
        }
    }
}
