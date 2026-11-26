using System;
using System.IO;

namespace ProjectFM.Plugin.Fm
{
    /// <summary>
    /// Rutas de los ficheros de diagnóstico (canal de comandos, snapshots, payloads).
    /// Van a la carpeta temporal del usuario: nada fuera del juego ni del proyecto, y el plugin
    /// sigue funcionando aunque el repo se mueva o se borre.
    /// </summary>
    internal static class ProbePaths
    {
        private static string? _dir;

        public static string Dir
        {
            get
            {
                if (_dir != null) return _dir;
                try
                {
                    _dir = Path.Combine(Path.GetTempPath(), "projectfm");
                    Directory.CreateDirectory(_dir);
                }
                catch
                {
                    _dir = Path.GetTempPath();
                }
                return _dir;
            }
        }

        public static string In(string fileName) => Path.Combine(Dir, fileName);
    }
}
