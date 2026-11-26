using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Logging;

namespace ProjectFM.Plugin.Fm
{
    /// <summary>
    /// Puente de eventos UI→core. Toda acción de la UI viaja por
    /// <c>FM.GamePlugin.GameInteropSubsystem.SendEvent(uint, InteropReference, TypedValue)</c>
    /// (ver docs/03 §1). Aquí solo se observa y se reenvía: no se toca la simulación.
    ///
    /// Uso:
    ///   · <see cref="Initialise"/> captura la instancia real (patch a <c>Initialise()</c>).
    ///   · <see cref="OnSend"/> registra nombre del evento, destino y forma del payload.
    ///   · <see cref="Send"/> reenvía un evento con el último destino de táctica conocido,
    ///     que es lo que usan los botones de la barra de táctica.
    /// </summary>
    internal static class Interop
    {
        private static readonly Dictionary<uint, string> Names = new Dictionary<uint, string>();
        private static readonly Dictionary<uint, string> ActionNames = new Dictionary<uint, string>();
        private static readonly List<string> Recent = new List<string>();
        private static readonly List<string> RecentActions = new List<string>();
        private static ManualLogSource? _log;
        private static int _budget = 600;

        public static bool Suppress { get; set; }
        public static FM.GamePlugin.GameInteropSubsystem? Subsystem { get; private set; }
        public static int Seen { get; private set; }

        /// <summary>Último destino observado en un evento de táctica/selección.</summary>
        public static SI.Interop.InteropReference? LastTacticTarget { get; private set; }
        public static string LastTacticTargetIdentity { get; private set; } = "";
        public static string LastTacticEvent { get; private set; } = "";


        /// <summary>Un evento observado, listo para repetirse ("aprender del clic real").</summary>
        public sealed class Replayable
        {
            public string Name = "";
            public string Identity = "";
            public SI.Interop.InteropReference? Target;
            public SI.Core.TypedValue? Data;
            public bool IsNullData;
            public IntPtr DataPointer;
        }

        /// <summary>Payloads de "Use Selection A/B/…" en orden de captura (uno por letra).</summary>
        public static readonly List<Replayable> Selections = new List<Replayable>();
        /// <summary>Último evento de la familia Quick Pick (para "sin restricción", etc.).</summary>
        public static Replayable? LastQuickPick { get; private set; }

        public static void Configure(ManualLogSource log)
        {
            _log = log;
        }

        public static void Initialise(FM.GamePlugin.GameInteropSubsystem instance)
        {
            if (Subsystem == null)
            {
                Subsystem = instance;
                EnsureNames();
                _log?.LogInfo($"[Evt] GameInteropSubsystem capturado (Initialise); {Names.Count} IDs de evento resueltos");
                LogKnownQuickPickIds();
            }
        }

        /// <summary>Respaldo: la instancia también se puede tomar del Tick por frame.</summary>
        public static void Capture(FM.GamePlugin.GameInteropSubsystem instance)
        {
            if (Subsystem != null) return;
            Subsystem = instance;
            EnsureNames();
            _log?.LogInfo($"[Evt] GameInteropSubsystem capturado (Tick); {Names.Count} IDs de evento resueltos");
            LogKnownQuickPickIds();
        }

        private static void EnsureNames()
        {
            if (Names.Count == 0) FillNames(typeof(FM.GamePlugin.InteropEventIDs), Names);
            if (ActionNames.Count == 0) FillNames(typeof(FM.GamePlugin.ActionID), ActionNames);
        }

        private static void FillNames(Type enumType, Dictionary<uint, string> into)
        {
            try
            {
                foreach (var value in Enum.GetValues(enumType))
                {
                    var id = Convert.ToUInt32(value);
                    var name = value.ToString() ?? "";
                    if (!into.ContainsKey(id)) into[id] = name;
                }
            }
            catch (Exception e)
            {
                _log?.LogWarning($"[Evt] no pude enumerar {enumType.Name}: {e.GetType().Name}: {e.Message}");
            }
        }

        private static void LogKnownQuickPickIds()
        {
            foreach (var pair in Names)
            {
                var n = pair.Value;
                if (n.StartsWith("EventFmxQuickPick", StringComparison.Ordinal)
                    || n.StartsWith("EventFmxSelectTeamSelection", StringComparison.Ordinal)
                    || n.StartsWith("EventFmxManageTeamSelection", StringComparison.Ordinal)
                    || n.StartsWith("EventFmxSaveTeamSelection", StringComparison.Ordinal)
                    || n.StartsWith("EventFmxUnpickedPositions", StringComparison.Ordinal)
                    || n.StartsWith("EventFmxClearSquad", StringComparison.Ordinal)
                    || n.StartsWith("EventFmxPickSuggestedTeam", StringComparison.Ordinal))
                {
                    _log?.LogInfo($"[Evt] {n.PadRight(42)} = {pair.Key}");
                }
            }
        }

        public static bool TryGetId(string eventName, out uint id)
        {
            EnsureNames();
            foreach (var pair in Names)
            {
                if (!string.Equals(pair.Value, eventName, StringComparison.Ordinal)) continue;
                id = pair.Key;
                return true;
            }
            id = 0;
            return false;
        }

        /// <summary>Registra un envío observado. Llamado desde el patch de SendEvent.</summary>
        public static void OnSend(uint eventID, SI.Interop.InteropReference? objectTo, SI.Core.TypedValue? data)
        {
            Seen++;
            if (Suppress) return;

            EnsureNames();
            var name = Names.TryGetValue(eventID, out var n) ? n : "?";
            var identity = IdentityOf(objectTo);

            if (LooksTactic(name))
            {
                LastTacticTarget = objectTo;
                LastTacticTargetIdentity = identity;
                LastTacticEvent = name;
            }

            Remember(name, objectTo, data, identity);

            if (_budget <= 0) return;
            _budget--;

            var line = $"[Evt] #{Seen} {name} ({eventID}) target={identity} data={Describe(data)}";
            _log?.LogInfo(line);
            Recent.Add(line);
            if (Recent.Count > 40) Recent.RemoveAt(0);
        }

        private static void Remember(string name, SI.Interop.InteropReference? target, SI.Core.TypedValue? data, string identity)
        {
            if (target == null) return;

            if (string.Equals(name, "EventFmxSelectTeamSelection", StringComparison.Ordinal))
            {
                // Sonda: describir el payload REAL mientras está vivo (sin copiarlo) y guardarlo
                // en disco, para poder reconstruirlo después aunque el juego se cierre.
                _log?.LogInfo($"[Evt] selección: fuerza={ForcePeek(data)}");
                _log?.LogInfo($"[Evt] selección: bytes={RecordBytes(data)}");
                AppendCapture(name, identity, data);

                foreach (var existing in Selections)
                {
                    if (existing.Identity == identity && existing.DataPointer == (data == null ? IntPtr.Zero : data.Pointer)) return;
                }
                if (Selections.Count >= 6) return;

                var capture = new Replayable
                {
                    Name = name,
                    Identity = identity,
                    Target = target,
                    Data = Copy(data),
                    IsNullData = data == null,
                    DataPointer = data == null ? IntPtr.Zero : data.Pointer,
                };
                Selections.Add(capture);
                _log?.LogInfo($"[Learn] Use Selection {(char)('A' + Selections.Count - 1)} memorizada (target={identity})");
            }
        }

        private static SI.Core.TypedValue? Copy(SI.Core.TypedValue? data)
        {
            if (data == null) return null;
            try { return SI.Core.TypedValue.CreateCopyFrom(data); }
            catch (Exception e)
            {
                _log?.LogWarning("[Learn] no pude copiar el payload: " + e.GetType().Name + ": " + e.Message);
                return data;
            }
        }

        /// <summary>Repite un evento capturado (mismo target y mismo payload).</summary>
        public static bool Replay(Replayable capture)
        {
            if (Subsystem == null) return false;
            if (!TryGetId(capture.Name, out var id)) return false;
            if (capture.Target == null) return false;

            // Si el payload copiado ya no está vivo (TypedValue liberado por el juego),
            // reenviarlo provoca AccessViolation: se descarta y se avisa.
            if (capture.Data != null)
            {
                try
                {
                    if (!capture.Data.IsAlive)
                    {
                        _log?.LogWarning("[Learn] payload caducado: vuelve a pulsar la selección en el menú del juego");
                        return false;
                    }
                }
                catch { }
            }

            Suppress = true;
            try
            {
                Subsystem.SendEvent(id, capture.Target, capture.Data ?? SI.Core.TypedValue.Null);
                _log?.LogInfo($"[Act] repetido {capture.Name} target={capture.Identity}");
                return true;
            }
            catch (Exception e)
            {
                _log?.LogWarning($"[Act] repetir {capture.Name} falló: {e.GetType().Name}: {e.Message}");
                return false;
            }
            finally { Suppress = false; }
        }

        /// <summary>Reenvía un evento con el último destino de táctica.</summary>
        public static bool Send(string eventName, SI.Core.TypedValue? data)
        {
            if (Subsystem == null)
            {
                _log?.LogWarning($"[Act] {eventName}: sin instancia de GameInteropSubsystem todavía");
                return false;
            }
            if (!TryGetId(eventName, out var id))
            {
                _log?.LogWarning($"[Act] {eventName}: no existe ese miembro en InteropEventIDs");
                return false;
            }
            var target = LastTacticTarget;
            if (target == null)
            {
                _log?.LogWarning($"[Act] {eventName}: aún no hay destino de táctica observado " +
                                 "(entra en Tácticas y usa una vez Quick Pick para fijarlo)");
                return false;
            }

            Suppress = true;
            try
            {
                Subsystem.SendEvent(id, target, data ?? SI.Core.TypedValue.Null);
                _log?.LogInfo($"[Act] enviado {eventName} ({id}) target={LastTacticTargetIdentity} data={Describe(data)}");
                return true;
            }
            catch (Exception e)
            {
                _log?.LogWarning($"[Act] {eventName} falló: {e.GetType().Name}: {e.Message}");
                return false;
            }
            finally
            {
                Suppress = false;
            }
        }

        public static void Dump()
        {
            EnsureNames();
            _log?.LogInfo($"[Evt] vistos={Seen} eventos; últimos:");
            foreach (var line in Recent) _log?.LogInfo("   " + line);
            if (LastTacticTarget != null)
                _log?.LogInfo($"[Evt] destino de táctica actual: {LastTacticEvent} → {LastTacticTargetIdentity}");

        }

        /// <summary>Registra una acción de menú (PluginContextActionsModule.HandleActionEvent).</summary>
        public static void OnAction(
            FM.GamePlugin.ActionID actionID,
            uint eventID,
            SI.Interop.InteropReference? action,
            SI.Core.TypedValue? data)
        {
            EnsureNames();
            if (Suppress) return;

            var actionName = ActionNames.TryGetValue(Convert.ToUInt32(actionID), out var n) ? n : actionID.ToString();
            var line = $"[Act] {actionName} eventID={eventID} target={IdentityOf(action)} data={Describe(data)}";
            _log?.LogInfo(line);
            RecentActions.Add(line);
            if (RecentActions.Count > 40) RecentActions.RemoveAt(0);
        }

        // ---------- utilidades ----------

        private static bool LooksTactic(string name)
        {
            return name.IndexOf("Tactic", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("TeamSelection", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("QuickPick", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Squad", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Envía un evento a un destino explícito (no necesariamente la táctica).</summary>
        public static bool SendTo(string eventName, SI.Interop.InteropReference? target, SI.Core.TypedValue? data)
        {
            if (Subsystem == null)
            {
                _log?.LogWarning($"[Act] {eventName}: sin instancia de GameInteropSubsystem todavía");
                return false;
            }
            if (!TryGetId(eventName, out var id))
            {
                _log?.LogWarning($"[Act] {eventName}: no existe ese miembro en InteropEventIDs");
                return false;
            }
            if (target == null)
            {
                _log?.LogWarning($"[Act] {eventName}: destino nulo");
                return false;
            }

            var identity = IdentityOf(target);
            Suppress = true;
            try
            {
                Subsystem.SendEvent(id, target, data ?? SI.Core.TypedValue.Null);
                _log?.LogInfo($"[Act] enviado {eventName} ({id}) target={identity} data={Describe(data)}");
                return true;
            }
            catch (Exception e)
            {
                _log?.LogWarning($"[Act] {eventName} falló: {e.GetType().Name}: {e.Message}");
                return false;
            }
            finally
            {
                Suppress = false;
            }
        }

        /// <summary>Identidad persistente de una referencia (para comparar destinos).</summary>
        public static string IdentityOf(SI.Interop.InteropReference? reference)
        {
            if (reference == null) return "<null>";
            try
            {
                var id = reference.GetPersistentIdentity();
                if (!string.IsNullOrEmpty(id)) return id;
            }
            catch { }
            try { return "id=" + reference.ID; } catch { }
            return "<sin identidad>";
        }

        public static string Describe(SI.Core.TypedValue? data)
        {
            if (data == null) return "<null>";
            try { if (data.IsNull) return "Null"; } catch { }

            var type = "?";
            try { type = data.DataType?.Name ?? "?"; } catch { }

            var text = "";
            try { text = data.AsString() ?? ""; } catch (Exception e) { text = "<AsString " + e.GetType().Name + ">"; }

            return $"type={type} asString=\"{text}\"";
        }

        /// <summary>
        /// Describe un payload mirando el objeto real (no sólo el tipo declarado): si es
        /// <c>DynamicReference</c> enumera sus PropertyID; si es <c>Record</c> lo dice.
        /// Sólo lectura y con todo envuelto en try/catch.
        /// </summary>
        public static string DescribeDeep(SI.Core.TypedValue? data)
        {
            var basis = Describe(data);
            if (data == null) return basis;

            _depth++;
            try
            {
                var extra = new StringBuilder();
                var boxed = data.Get() as Il2CppSystem.Object;
                if (boxed == null)
                {
                    extra.Append(" boxed=null");
                }
                else
                {
                    var dyn = boxed.TryCast<SI.Bindable.DynamicReference>();
                    if (dyn != null)
                    {
                        extra.Append(" DynamicReference props=[");
                        var props = new Il2CppSystem.Collections.Generic.List<SI.Bindable.Reference.Core.PropertyID>();
                        dyn.GetProperties(props);
                        for (var i = 0; i < props.Count && i < 40; i++)
                        {
                            if (i > 0) extra.Append(',');
                            var id = props[i];
                            var value = 0u;
                            try { value = id.id; } catch { }
                            extra.Append(value);
                        }
                        extra.Append(']');
                    }

                    var rec = boxed.TryCast<SI.Core.Record>();
                    if (rec != null) extra.Append(" Record");

                    var list = boxed.TryCast<Il2CppSystem.Collections.Generic.List<SI.Core.TypedValue>>();
                    if (list != null)
                    {
                        extra.Append(" items=");
                        var count = 0;
                        try { count = list.Count; } catch { }
                        extra.Append(count).Append('[');
                        for (var i = 0; i < count && i < 24; i++)
                        {
                            if (i > 0) extra.Append("; ");
                            extra.Append(_depth < 2 ? DescribeDeep(list[i]) : Describe(list[i]));
                        }
                        extra.Append(']');
                    }

                    if (dyn == null && rec == null) extra.Append(" objeto=" + boxed.GetType().Name);
                }

                return basis + extra;
            }
            catch (Exception e)
            {
                return basis + " deep!" + e.GetType().Name + ':' + e.Message;
            }
            finally
            {
                _depth--;
            }
        }

        [ThreadStatic] private static int _depth;

        /// <summary>
        /// Intenta serializar el <c>Record</c> del payload con la propia serialización del juego
        /// para poder leer sus PropertyID. Es una lectura: no se guarda ni se reenvía nada.
        /// </summary>
        public static string RecordBytes(SI.Core.TypedValue? data)
        {
            try
            {
                var boxed = data?.Get() as Il2CppSystem.Object;
                if (boxed == null) return "<sin objeto>";
                var record = boxed.TryCast<SI.Core.Record>();
                if (record == null) return "<no es Record>";

                var stream = new Il2CppSystem.IO.MemoryStream();
                var writer = new Il2CppSystem.IO.BinaryWriter(stream);
                var serialisation = new SI.Core.RecordSerialisation();
                serialisation.WriteRecord(writer, record);
                writer.Flush();
                var raw = stream.ToArray();
                var length = raw == null ? 0 : raw.Length;
                var bytes = new byte[length];
                for (var i = 0; i < length; i++) bytes[i] = raw![i];

                var shown = Math.Min(bytes.Length, 160);
                var hex = new StringBuilder(shown * 3);
                for (var i = 0; i < shown; i++)
                {
                    if (i > 0) hex.Append(' ');
                    hex.Append(bytes[i].ToString("x2"));
                }
                if (bytes.Length > shown) hex.Append(" …");

                var words = new StringBuilder();
                for (var i = 0; i + 3 < bytes.Length && i < 240; i += 4)
                {
                    var word = (uint)(bytes[i] | (bytes[i + 1] << 8) | (bytes[i + 2] << 16) | (bytes[i + 3] << 24));
                    if (word < 1000) continue;
                    if (words.Length > 0) words.Append(' ');
                    words.Append('+').Append(i).Append('=').Append(word);
                }

                return $"len={bytes.Length} hex=\"{hex}\" u32={words}";
            }
            catch (Exception e)
            {
                return "<" + e.GetType().Name + ": " + e.Message + ">";
            }
        }

        /// <summary>Guarda en disco el payload capturado (para reconstruirlo sin depender del juego).</summary>
        private static void AppendCapture(string name, string identity, SI.Core.TypedValue? data)
        {
            try
            {
                var line = $"{DateTime.Now:HH:mm:ss} {name} target={identity} " +
                           $"{DescribeDeep(data)} | bytes: {RecordBytes(data)}";
                System.IO.File.AppendAllText(
                    CapturePath,
                    line + System.Environment.NewLine);
            }
            catch { }
        }

        /// <summary>Ruta del volcado de payloads capturados (sólo diagnóstico).</summary>
        public static string CapturePath => Fm.ProbePaths.In("payload.txt");

        private static string ForcePeek(SI.Core.TypedValue? data)
        {
            try { return DescribeDeep(data); }
            catch (Exception e) { return "<" + e.GetType().Name + ">"; }
        }
    }
}
