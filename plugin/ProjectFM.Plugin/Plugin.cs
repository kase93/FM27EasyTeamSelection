using System;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using ProjectFM.Plugin.Fm;

namespace ProjectFM.Plugin
{
    /// <summary>
    /// ProjectFM27Skin · three extra buttons on the Tactics screen bar.
    ///
    /// UI Toolkit only, the simulation is never touched: next to "Quick Pick" the plugin adds
    /// buttons to load saved selections A/B and to fill only the empty slots.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInProcess("fm.exe")]
    public sealed class ProjectFmPlugin : BasePlugin
    {
        public const string PluginGuid = "projectfm27skin.tactics";
        public const string PluginName = "ProjectFM27Skin — Tactics buttons";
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
                new Harmony(PluginGuid).PatchAll(typeof(Fm.GamePatches));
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
