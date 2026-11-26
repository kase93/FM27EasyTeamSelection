using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using ProjectFM.Plugin.Fm;

namespace ProjectFM.Plugin
{
    /// <summary>
    /// ProjectFM · utilidades de interfaz para FM27.
    ///
    /// Dos cosas, ambas solo sobre UI Toolkit (no se toca la simulación):
    ///   · Táctica: añade botones propios junto a "Quick Pick" para cargar las selecciones
    ///     guardadas (A, B, C…) y completar solo los puestos vacíos.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInProcess("fm.exe")]
    public sealed class ProjectFmPlugin : BasePlugin
    {
        public const string PluginGuid = "projectfm.inboxfilter";
        public const string PluginName = "ProjectFM — tácticas y buzón";
        public const string PluginVersion = "1.1.0";

        public override void Load()
        {
            PluginHost.Log = Log;
            Log.LogInfo($"{PluginName} v{PluginVersion}");

            var config = PluginConfig.Bind(Config);

            TacticsBar.Configure(Log, config.TacticsEnabled, config.SelectionCount, config.AnchorLabels, "Complete Squad");
            ProjectFM.Plugin.Fm.Interop.Configure(Log);
            BindingProbe.Configure(Log);
            SelectionProbe.Configure(Log);


            var harmony = new Harmony(PluginGuid);
            harmony.PatchAll(typeof(HotkeyPatch));

            try { harmony.PatchAll(typeof(InteropInitialisePatch)); }
            catch (Exception e) { Log.LogWarning("[Init] InteropInitialisePatch no aplicado: " + e.Message); }

            try { harmony.PatchAll(typeof(SendEventPatch)); }
            catch (Exception e) { Log.LogWarning("[Init] SendEventPatch no aplicado: " + e.Message); }

            try { harmony.PatchAll(typeof(BindingsUpdatePatch)); }
            catch (Exception e) { Log.LogWarning("[Init] BindingsUpdatePatch no aplicado: " + e.Message); }

            try { harmony.PatchAll(typeof(BindingsRootNodePatch)); }
            catch (Exception e) { Log.LogWarning("[Init] BindingsRootNodePatch no aplicado: " + e.Message); }

            Log.LogInfo("[Init] Tick enganchado; F10 = volcado");
        }
    }

    internal static class PluginHost
    {
        public static ManualLogSource? Log { get; set; }
    }
}
