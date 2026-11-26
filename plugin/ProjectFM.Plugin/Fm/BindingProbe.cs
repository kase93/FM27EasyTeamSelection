using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Logging;

namespace ProjectFM.Plugin.Fm
{
    /// <summary>
    /// Sonda **de sólo lectura** sobre el árbol <c>SI.Bindable.Bindings</c>.
    ///
    /// Las instancias de <c>Bindings</c> se capturan en <see cref="Seen"/> (patch a <c>Update()</c>
    /// y a <c>get_RootNode()</c>: los dos sin parámetros ni structs). El árbol se recorre por los
    /// campos públicos del nodo (<c>m_name</c>, <c>m_firstChild</c>, <c>m_nextSibling</c>,
    /// <c>m_propID</c>, <c>Value</c>): no hace falta construir <c>Bindings+Key</c> ni usar
    /// <c>ReadOnlySpan</c>.
    ///
    /// Reglas aprendidas a base de crashes:
    ///  · sólo instancias vistas en los últimos frames (tocar una liberada = AccessViolation);
    ///  · **una sola pasada** por árbol (contar y luego recorrer dejó nodos liberados por el camino);
    ///  · el recorrido se hace sobre una copia en memoria y sólo se escribe si el árbol tiene datos.
    /// </summary>
    internal static class BindingProbe
    {
        private const int FreshFrames = 400;
        private const int SnapshotFreshFrames = 90;
        /// <summary>Fotogramas de gracia para un recorrido en profundidad (pulsación de botón).
        /// Con 90 el árbol podía estar liberado y el recorrido moría con AccessViolation
        /// (`Node.get_m_firstChild`) en día de partido: 10 frames siguen siendo "vivo".</summary>
        private const int WalkFreshFrames = 10;
        private const int MaxNodesPerInstance = 12000;
        private const int MaxMatches = 120;
        private const int MinSnapshotNodes = 50;

        private static ManualLogSource? _log;

        private sealed class Hit
        {
            public SI.Bindable.Bindings B = null!;
            public int Frame;
        }

        private static readonly Dictionary<IntPtr, Hit> Instances = new Dictionary<IntPtr, Hit>();
        private static readonly Dictionary<IntPtr, int> SnapshotCounts = new Dictionary<IntPtr, int>();

        public static void Configure(ManualLogSource log) => _log = log;

        public static int Captured => Instances.Count;

        /// <summary>Llamado desde los postfix de <c>Bindings.Update</c> / <c>get_RootNode</c>.</summary>
        public static void Seen(SI.Bindable.Bindings? bindings)
        {
            if (bindings == null) return;
            try
            {
                Instances[bindings.Pointer] = new Hit { B = bindings, Frame = UnityEngine.Time.frameCount };
            }
            catch { }
        }

        /// <summary>
        /// Antes volcaba periódicamente; se desactivó porque recorrer el árbol mientras el core lo
        /// actualiza puede dar `AccessViolation` (ver docs/08). Ahora el volcado es sólo por orden
        /// explícita (<c>work/cmd.txt</c> → <c>dump</c>) o por F10.
        /// </summary>
        public static void Tick()
        {
        }

        private static readonly string SnapshotPath = ProbePaths.In("bindings.txt");

        /// <summary>Snapshot inmediato (canal de comandos).</summary>
        public static void SnapshotNow()
        {
            var log = _log ?? ProjectFM.Plugin.PluginHost.Log;
            if (log == null) return;
            Snapshot(log, true);
        }

        /// <summary>
        /// Busca un nodo por nombre (sin distinguir mayúsculas) en los árboles vivos y devuelve su
        /// valor tal cual: el <c>TypedValue</c> vivo del binding (no se copia).
        /// </summary>
        /// <summary>¿Es la instancia "grande" del panel (raíz llamada ".")? Se llama en vivo.</summary>
        public static bool IsPanelRoot(SI.Bindable.Bindings bindings)
        {
            try
            {
                var root = bindings.m_root;
                return root != null && string.Equals(SafeName(root), ".", StringComparison.Ordinal);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Ruta exacta sobre UNA instancia concreta (usado en vivo, dentro del patch).</summary>
        public static bool TryGetByPath(SI.Bindable.Bindings bindings, string[] path, out SI.Core.TypedValue? value)
        {
            value = null;

            SI.Bindable.Bindings.Node? node;
            try { node = bindings.m_root; } catch { return false; }
            if (node == null) return false;

            foreach (var step in path)
            {
                node = Child(node!, step);
                if (node == null) return false;
            }

            var candidate = Safe(() => node!.Value);
            if (candidate == null || IsNull(candidate)) return false;
            value = candidate;
            return true;
        }

        /// <summary>
        /// Lee un nodo por **ruta exacta** (`raíz → E → nodo`), sin recorrer el árbol: sólo se leen
        /// los hermanos de cada nivel (decenas de nodos, todos de vida larga). Recorrer en
        /// profundidad mata el juego por `AccessViolation` cuando el core libera nodos.
        /// </summary>
        public static bool TryGetByPath(string[] path, out SI.Core.TypedValue? value, out string foundPath)
        {
            value = null;
            foundPath = "";
            var now = UnityEngine.Time.frameCount;

            foreach (var pair in Instances)
            {
                if (now - pair.Value.Frame > WalkFreshFrames) continue;

                SI.Bindable.Bindings.Node? node = null;
                try { node = pair.Value.B.m_root; } catch { }
                if (node == null) continue;

                var walked = new List<string>();
                var ok = true;
                foreach (var step in path)
                {
                    node = Child(node!, step);
                    if (node == null) { ok = false; break; }
                    walked.Add(step);
                }

                if (!ok || node == null) continue;

                var candidate = Safe(() => node!.Value);
                if (candidate == null || IsNull(candidate)) continue;

                value = candidate;
                foundPath = string.Join("/", walked);
                return true;
            }

            return false;
        }

        /// <summary>Primer hijo con ese nombre (sin distinguir mayúsculas).</summary>
        private static SI.Bindable.Bindings.Node? Child(SI.Bindable.Bindings.Node node, string name)
        {
            var cursor = SafeChild(node);
            var guard = 0;
            while (cursor != null && guard++ < 500)
            {
                if (string.Equals(SafeName(cursor), name, StringComparison.OrdinalIgnoreCase)) return cursor;
                cursor = SafeSibling(cursor);
            }
            return null;
        }

        public static bool TryFindValue(string wanted, out SI.Core.TypedValue? value, out string path, int maxDepth = 70)
        {
            value = null;
            path = "";
            var now = UnityEngine.Time.frameCount;

            foreach (var pair in Instances)
            {
                if (now - pair.Value.Frame > SnapshotFreshFrames) continue;

                SI.Bindable.Bindings.Node? root = null;
                try { root = pair.Value.B.m_root; } catch { }
                if (root == null) continue;

                var found = false;
                var visited = 0;
                try
                {
                    found = FindIn(root, "", 0, wanted, maxDepth, ref value, ref path, ref visited);
                }
                catch
                {
                    found = false;
                }
                if (found) return true;
            }
            return false;
        }

        private static bool FindIn(
            SI.Bindable.Bindings.Node node,
            string path,
            int depth,
            string wanted,
            int maxDepth,
            ref SI.Core.TypedValue? value,
            ref string foundPath,
            ref int visited)
        {
            if (depth > maxDepth || visited > MaxNodesPerInstance) return false;
            visited++;

            var name = SafeName(node);
            var full = path.Length == 0 ? name : path + "/" + name;

            if (string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase))
            {
                var candidate = Safe(() => node.Value);
                if (candidate != null && !IsNull(candidate))
                {
                    value = candidate;
                    foundPath = full;
                    return true;
                }
            }

            var cursor = SafeChild(node);
            var guard = 0;
            while (cursor != null && guard++ < 500 && visited <= MaxNodesPerInstance)
            {
                if (FindIn(cursor, full, depth + 1, wanted, maxDepth, ref value, ref foundPath, ref visited)) return true;
                cursor = SafeSibling(cursor);
            }
            return false;
        }

        private static bool IsNull(SI.Core.TypedValue value)
        {
            try { return value.IsNull; } catch { return false; }
        }

        /// <summary>Escribe a fichero los árboles con datos (una sola pasada, en memoria).</summary>
        private static void Snapshot(ManualLogSource log, bool force = false)
        {
            var now = UnityEngine.Time.frameCount;
            var written = 0;
            var instances = 0;

            var lines = new List<string>();
            lines.Add($"# frame={now} instancias={Instances.Count}");

            foreach (var pair in Instances)
            {
                if (now - pair.Value.Frame > SnapshotFreshFrames) continue;

                var buffer = new List<string>();
                var count = 0;
                try
                {
                    SI.Bindable.Bindings.Node? root = pair.Value.B.m_root;
                    if (root == null) continue;
                    WriteNode(buffer, root, "", 0, ref count);
                }
                catch
                {
                    // árbol a medio liberar: se descarta el buffer y se sigue
                    continue;
                }

                if (count < MinSnapshotNodes) continue;

                IntPtr pointer;
                try { pointer = pair.Value.B.Pointer; } catch { continue; }
                if (!force && SnapshotCounts.TryGetValue(pointer, out var previous) && previous == count) continue;
                SnapshotCounts[pointer] = count;

                instances++;
                lines.Add($"# instancia nodos={count}");
                lines.AddRange(buffer);
                written += count;
            }

            if (instances == 0) return;

            try
            {
                using (var writer = new System.IO.StreamWriter(SnapshotPath, true, Encoding.UTF8))
                {
                    foreach (var line in lines) writer.WriteLine(line);
                }
                log.LogInfo($"[Bind] snapshot -> {SnapshotPath} (arboles={instances}, nodos={written})");
            }
            catch (Exception e)
            {
                log.LogWarning("[Bind] no pude escribir el snapshot: " + e.Message);
            }
        }

        private static void WriteNode(
            List<string> buffer,
            SI.Bindable.Bindings.Node node,
            string path,
            int depth,
            ref int count)
        {
            if (depth > 70 || count > MaxNodesPerInstance) return;

            var name = SafeName(node);
            var full = path.Length == 0 ? name : path + "/" + name;
            var prop = 0u;
            try { prop = node.m_propID.id; } catch { }
            var value = Safe(() => node.Value);
            buffer.Add($"{depth}\t{full}\t{prop}\t{Interop.DescribeDeep(value)}");
            count++;

            var cursor = SafeChild(node);
            var guard = 0;
            while (cursor != null && guard++ < 500 && count <= MaxNodesPerInstance)
            {
                WriteNode(buffer, cursor, full, depth + 1, ref count);
                cursor = SafeSibling(cursor);
            }
        }

        /// <summary>Volcado filtrado al log (F10).</summary>
        public static void Dump(bool all = false)
        {
            var log = _log ?? ProjectFM.Plugin.PluginHost.Log;
            if (log == null) return;

            var now = UnityEngine.Time.frameCount;
            var fresh = new List<Hit>();
            foreach (var pair in Instances)
            {
                if (now - pair.Value.Frame <= FreshFrames) fresh.Add(pair.Value);
            }

            log.LogInfo($"[Bind] instancias={Instances.Count} vivas={fresh.Count} frame={now}");
            if (fresh.Count == 0)
            {
                log.LogInfo("[Bind] ninguna instancia reciente todavía");
                return;
            }

            var matches = 0;
            for (var i = 0; i < fresh.Count && matches < MaxMatches; i++)
            {
                SI.Bindable.Bindings.Node? root = null;
                try { root = fresh[i].B.m_root; } catch { }
                if (root == null) continue;

                var nodes = 0;
                var withValue = 0;
                var mine = 0;
                var top = new List<string>();
                try
                {
                    Walk(root, "", 0, all, ref nodes, ref withValue, ref mine, ref matches, top, log, (i + 1).ToString());
                }
                catch
                {
                    log.LogWarning("[Bind] recorrido abortado (árbol liberado)");
                    return;
                }

                if (mine > 0)
                {
                    log.LogInfo($"[Bind] #{i + 1} nodos={nodes} conValor={withValue} coincidencias={mine} " +
                                $"raiz=\"{SafeName(root)}\" hijos={string.Join(",", top)}");
                }
            }

            log.LogInfo($"[Bind] fin (coincidencias={matches})");
        }

        private static void Walk(
            SI.Bindable.Bindings.Node node,
            string path,
            int depth,
            bool all,
            ref int nodes,
            ref int withValue,
            ref int mine,
            ref int matches,
            List<string> top,
            ManualLogSource log,
            string index)
        {
            if (depth > 70 || nodes > MaxNodesPerInstance || matches >= MaxMatches) return;
            nodes++;

            var name = SafeName(node);
            var full = path.Length == 0 ? name : path + "/" + name;

            if (depth == 0)
            {
                var child = SafeChild(node);
                var count = 0;
                while (child != null && count < 16)
                {
                    top.Add(SafeName(child));
                    child = SafeSibling(child);
                    count++;
                }
            }

            var value = Safe(() => node.Value);
            if (value != null) withValue++;

            if ((all || Matches(full)) && matches < MaxMatches)
            {
                matches++;
                mine++;
                var prop = 0u;
                try { prop = node.m_propID.id; } catch { }
                var tail = full.Length > 220 ? "…" + full.Substring(full.Length - 220) : full;
                log.LogInfo($"[Bind] #{index}  \"{tail}\" prop={prop} valor={Interop.DescribeDeep(value)}");
            }

            var cursor = SafeChild(node);
            var guard = 0;
            while (cursor != null && guard++ < 500 && matches < MaxMatches)
            {
                Walk(cursor, full, depth + 1, all, ref nodes, ref withValue, ref mine, ref matches, top, log, index);
                cursor = SafeSibling(cursor);
            }
        }

        private static SI.Bindable.Bindings.Node? SafeChild(SI.Bindable.Bindings.Node node)
        {
            try { return node.m_firstChild; } catch { return null; }
        }

        private static SI.Bindable.Bindings.Node? SafeSibling(SI.Bindable.Bindings.Node node)
        {
            try { return node.m_nextSibling; } catch { return null; }
        }

        private static string SafeName(SI.Bindable.Bindings.Node node)
        {
            try { return node.m_name ?? ""; } catch { return "?"; }
        }

        private static bool Matches(string path)
        {
            return path.IndexOf("selection", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("tactic", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("lineup", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("line-up", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("squad", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("quick", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("action", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("menu", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static T? Safe<T>(Func<T> get) where T : class
        {
            try { return get(); } catch { return null; }
        }
    }
}
