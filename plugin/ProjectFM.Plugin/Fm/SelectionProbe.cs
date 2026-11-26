using System;
using System.Collections.Generic;
using BepInEx.Logging;

namespace ProjectFM.Plugin.Fm
{
    /// <summary>
    /// Lectura/uso de las selecciones guardadas del juego (<c>TeamSelections</c>) tal y como las
    /// expone el árbol de bindings cuando están materializadas (panel "Manage Team Selection").
    ///
    /// El valor del nodo es un <c>List&lt;TypedValue&gt;</c> con una <c>DynamicReference</c> por
    /// selección (A, B, …). Se usa el <c>TypedValue</c> **vivo** (sin copiarlo) y se envía como
    /// payload de <c>EventFmxSelectTeamSelection</c>.
    /// </summary>
    internal static class SelectionProbe
    {
        private static ManualLogSource? _log;

        public static void Configure(ManualLogSource log) => _log = log;

        private static ManualLogSource? Log => _log ?? ProjectFM.Plugin.PluginHost.Log;

        /// <summary>Describe las selecciones encontradas (índice, propiedades, nombres).</summary>
        public static void List()
        {
            var log = Log;
            if (!TryGetSelections(out var list, out var path))
            {
                log?.LogWarning("[Sel] no hay nodo TeamSelections materializado " +
                                "(abre una vez Manage Team Selection con el botón First 11)");
                return;
            }

            log?.LogInfo($"[Sel] encontrado en \"{path}\" items={Count(list)}");
            for (var i = 0; i < Count(list) && i < 12; i++)
            {
                var item = Item(list, i);
                log?.LogInfo($"[Sel]   [{i}] {Interop.DescribeDeep(item)}");
            }
        }

        /// <summary>Envía la selección guardada <paramref name="index"/> con el payload vivo.</summary>
        public static bool Select(int index)
        {
            var log = Log;
            if (!TryGetSelections(out var list, out var path))
            {
                log?.LogWarning("[Sel] sin TeamSelections materializado: pulsa First 11 para abrir Manage Team Selection");
                return false;
            }

            var total = Count(list);
            if (index < 0 || index >= total)
            {
                log?.LogWarning($"[Sel] índice {index} fuera de rango (items={total})");
                return false;
            }

            var payload = Item(list, index);
            log?.LogInfo($"[Sel] payload [{index}]: {Interop.DescribeDeep(payload)}");
            log?.LogInfo($"[Sel] payload [{index}] bytes: {Interop.RecordBytes(payload)}");

            var saved = Interop.Suppress;
            Interop.Suppress = false;
            var ok = Interop.Send("EventFmxSelectTeamSelection", payload);
            Interop.Suppress = saved;
            log?.LogInfo($"[Sel] envío {(ok ? "ok" : "falló")}");
            return ok;
        }

        /// <summary>
        /// Envía <c>EventFmxSelectTeamSelection</c> con el <c>Record</c> exacto que usa el juego
        /// (capturado del menú real, 49 bytes / 6 propiedades). El destino es la referencia
        /// <c>SpeakTo</c> del panel, no la táctica.
        /// </summary>
        public static bool SendBuilt(int index)
        {
            var log = Log;
            var letter = ((char)('A' + index)).ToString();

            // Paso 1: payload (se construye en cada pulsación: los TypedValue son *pooled* y
            // reutilizar uno que el juego ya liberó sería un AccessViolation).
            SI.Core.TypedValue payload;
            try
            {
                payload = BuildPayload(index);
                log?.LogInfo($"[Sel] paso 1: payload {letter} construido");
            }
            catch (Exception e)
            {
                log?.LogWarning("[Sel] no pude construir el Record: " + e.GetType().Name + ": " + e.Message);
                return false;
            }

            // Paso 2: destino. Se resuelve en cada pulsación, con búsqueda muy superficial
            // (SpeakTo está a profundidad 2) para no tocar nodos que el core pueda haber liberado.
            var target = ResolveTarget(out var targetName);
            if (target == null)
            {
                log?.LogWarning("[Sel] paso 2: sin destino SpeakTo todavía (prueba otra vez en un segundo)");
                return false;
            }

            log?.LogInfo($"[Sel] paso 2: destino {targetName} = {Interop.IdentityOf(target)}");

            // Paso 3: envío.
            log?.LogInfo("[Sel] paso 3: enviando EventFmxSelectTeamSelection");
            var ok = Interop.SendTo("EventFmxSelectTeamSelection", target, payload);
            if (!ok) ResetTarget();
            return ok;
        }

        /// <summary>
        /// Record exacto del evento real:
        ///   { 541733224: null, 2053337174: (sbyte)-1, 1936073584: índice, 1114788208: 0,
        ///     1114788214: null, 1633907828: null }
        /// (descifrado de los 49 bytes capturados al pulsar "Use Selection A/B" a mano).
        /// </summary>
        public static SI.Core.TypedValue BuildPayload(int index)
        {
            // Claves exactas descifradas de los 49 bytes del evento real (ver work/decode.js).
            // ¡Ojo!: `SI.Core.Record` deriva de `Dictionary<uint, TypedValue>`, así que se rellena con
            // el indexador (los genéricos `InsertOrAssign<T>` con tipos valor no respetan el tipo).
            var record = new SI.Core.Record();
            record[541733224u] = SI.Core.TypedValue.Null;
            record[2053337174u] = SI.Core.TypedValue.Create((sbyte)-1);
            record[1936077680u] = SI.Core.TypedValue.Create(index);
            record[1114984816u] = SI.Core.TypedValue.Create(0);
            record[1114984822u] = SI.Core.TypedValue.Null;
            record[1633903732u] = SI.Core.TypedValue.Null;

            return SI.Core.TypedValue.Create<SI.Core.Record>(record);
        }

        private static SI.Interop.InteropReference? _target;
        private static string _targetName = "";

        /// <summary>
        /// Resuelve el destino de las selecciones: nodo <c>SpeakTo</c> del panel, con búsqueda
        /// superficial (≤ 4 niveles). Es la versión que estuvo funcionando en partido.
        /// </summary>
        public static SI.Interop.InteropReference? ResolveTarget(out string name)
        {
            name = "";
            if (!BindingProbe.TryFindValue("SpeakTo", out var value, out _, 4)) return null;

            var reference = ReferenceOf(value);
            if (reference == null) return null;

            _target = reference;
            _targetName = "SpeakTo";
            name = _targetName;
            return reference;
        }

        /// <summary>Busca (y cachea) la referencia que el juego usa como destino: <c>SpeakTo</c>.</summary>
        public static SI.Interop.InteropReference? FindSelectTarget(out string name)
        {
            if (_target != null)
            {
                name = _targetName;
                return _target;
            }

            // SpeakTo vive a poca profundidad bajo la raíz del panel: búsqueda superficial para
            // no recorrer miles de nodos (menos exposición a nodos liberados por el core).
            if (BindingProbe.TryFindValue("SpeakTo", out var value, out _, 4))
            {
                var reference = ReferenceOf(value);
                if (reference != null)
                {
                    _target = reference;
                    _targetName = "SpeakTo";
                    name = _targetName;
                    return reference;
                }
            }

            name = "";
            return null;
        }

        /// <summary>Olvida el destino cacheado (si el juego cambia de táctica/equipo).</summary>
        public static void ResetTarget()
        {
            _target = null;
            _targetName = "";
        }

        private static SI.Interop.InteropReference? ReferenceOf(SI.Core.TypedValue? value)
        {
            try
            {
                var boxed = value?.Get() as Il2CppSystem.Object;
                return boxed?.TryCast<SI.Interop.InteropReference>();
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Identidades de los nodos candidatos (para emparejar con el destino real).</summary>
        public static void Identities()
        {
            var log = Log;
            foreach (var candidate in new[] { "SpeakTo", "Tactic", "_remap0", "Actions", "TeamSelections" })
            {
                if (!BindingProbe.TryFindValue(candidate, out var value, out var path))
                {
                    log?.LogInfo($"[Sel] {candidate}: no encontrado");
                    continue;
                }

                var reference = ReferenceOf(value);
                log?.LogInfo(reference != null
                    ? $"[Sel] {candidate} -> {Interop.IdentityOf(reference)}   ({path})"
                    : $"[Sel] {candidate} -> no es InteropReference ({Interop.DescribeDeep(value)})");
            }
        }

        private static bool TryGetSelections(out Il2CppSystem.Collections.Generic.List<SI.Core.TypedValue> list, out string path)
        {
            list = null!;
            path = "";

            if (!BindingProbe.TryFindValue("TeamSelections", out var value, out path)) return false;
            if (value == null) return false;

            try
            {
                var boxed = value.Get() as Il2CppSystem.Object;
                var found = boxed?.TryCast<Il2CppSystem.Collections.Generic.List<SI.Core.TypedValue>>();
                if (found == null) return false;
                list = found;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static int Count(Il2CppSystem.Collections.Generic.List<SI.Core.TypedValue> list)
        {
            try { return list.Count; } catch { return 0; }
        }

        private static SI.Core.TypedValue? Item(Il2CppSystem.Collections.Generic.List<SI.Core.TypedValue> list, int index)
        {
            try { return index < list.Count ? list[index] : null; } catch { return null; }
        }

        /// <summary>Descripción corta de un payload (para el log de la acción).</summary>
        private static string Short(SI.Core.TypedValue? value)
        {
            if (value == null) return "<null>";
            try { return value.AsString() ?? ""; } catch { return "?"; }
        }
    }
}
