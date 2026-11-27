using System;
using System.Reflection;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using FM27EasyTeamSelection.Fm;

namespace FM27EasyTeamSelection
{
    /// <summary>
    /// FM27EasyTeamSelection · three extra buttons on the Tactics screen bar.
    ///
    /// UI Toolkit only, the simulation is never touched: next to "Quick Pick" the plugin adds
    /// buttons to load saved selections A/B and to fill only the empty slots.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInProcess("fm.exe")]
    public sealed class EasyTeamSelectionPlugin : BasePlugin
    {
        public const string PluginGuid = "fm27easyteamselection.tactics";
        public const string PluginName = "FM27EasyTeamSelection — Tactics buttons";
        public const string PluginVersion = "1.2.0";

        public override void Load()
        {
            Log.LogInfo($"{PluginName} v{PluginVersion}");

            var config = PluginConfig.Bind(Config);

            Fm.Interop.Configure(Log);
            Fm.Selection.Configure(Log);
            Fm.TacticsBar.Configure(Log, config.TacticsEnabled, config.AnchorLabels);

            try
            {
                // Harmony.PatchAll(Type) only reads [HarmonyPatch] from the methods declared on
                // *that* type: it does not descend into nested classes. GamePatches is a plain
                // container, so each nested patch class has to be registered on its own.
                var harmony = new Harmony(PluginGuid);
                var patched = 0;
                foreach (var type in typeof(Fm.GamePatches).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                {
                    harmony.PatchAll(type);
                    patched++;
                }
                Log.LogInfo($"[Init] {patched} patch classes registered");
            }
            catch (Exception e)
            {
                Log.LogError("[Init] patches failed: " + e.GetType().Name + ": " + e.Message);
                return;
            }

            Log.LogInfo("[Init] patches applied; buttons appear on the Tactics screen");
        }
    }
}
