using BepInEx.Configuration;

namespace ProjectFM.Plugin
{
    /// <summary>Configuración del plugin (`config/projectfm.inboxfilter.cfg`).</summary>
    public sealed class PluginConfig
    {
        public bool TacticsEnabled { get; private set; }
        public int SelectionCount { get; private set; }
        public string AnchorLabels { get; private set; } = "";
        public bool DebugCommands { get; private set; }

        public static PluginConfig Bind(ConfigFile config)
        {
            var tactics = config.Bind(
                "Tactics", "Enabled", true,
                "Anadir botones propios a la barra de la pantalla de Tactica: First 11, Second 11 y " +
                "Complete Squad (equivalen a Use Selection A/B y al pick de puestos vacios).");

            var count = config.Bind(
                "Tactics", "SelectionCount", 2,
                "Cuantos botones de seleccion guardada crear (1-9). El juego guarda hasta 5 (A-E).");

            var anchors = config.Bind(
                "Tactics", "QuickPickLabels", "",
                "Etiquetas (separadas por comas) del boton que sirve de ancla en la barra de tactica. " +
                "Vacio = lista interna: Quick Pick, Eleccion rapida, Seleccion rapida, Accion rapida, PickOptions.");

            var debug = config.Bind(
                "Debug", "Commands", false,
                "Sonda de desarrollo: lee work/cmd.txt y ejecuta ordenes (dump, ident, build, press...). " +
                "Dejarlo desactivado en uso normal.");

            return new PluginConfig
            {
                TacticsEnabled = tactics.Value,
                SelectionCount = count.Value,
                AnchorLabels = anchors.Value ?? "",
                DebugCommands = debug.Value,
            };
        }
    }
}
