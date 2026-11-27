using BepInEx.Configuration;

namespace FM27EasyTeamSelection
{
    /// <summary>Plugin settings (`config/fm27easyteamselection.tactics.cfg`).</summary>
    public sealed class PluginConfig
    {
        public bool TacticsEnabled { get; private set; }
        public string AnchorLabels { get; private set; } = "";

        public static PluginConfig Bind(ConfigFile config)
        {
            var tactics = config.Bind(
                "Tactics", "Enabled", true,
                "Add three buttons to the Tactics screen bar: First 11, Second 11 and Complete Squad " +
                "(equal to Use Selection A/B and picking only the empty slots).");

            var anchors = config.Bind(
                "Tactics", "QuickPickLabels", "",
                "Comma-separated labels of the button used as anchor in the Tactics bar. " +
                "Empty = built-in list: Quick Pick, Eleccion rapida, Seleccion rapida, Accion rapida, PickOptions.");

            return new PluginConfig
            {
                TacticsEnabled = tactics.Value,
                AnchorLabels = anchors.Value ?? "",
            };
        }
    }
}
