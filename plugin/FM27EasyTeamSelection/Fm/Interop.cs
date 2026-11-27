using System;
using System.Collections.Generic;
using BepInEx.Logging;

namespace FM27EasyTeamSelection.Fm
{
    /// <summary>
    /// UI→core bridge over <c>FM.GamePlugin.GameInteropSubsystem.SendEvent(uint, InteropReference, TypedValue)</c>.
    /// The subsystem is only observed (patch on <c>SendEvent</c>) and events are forwarded;
    /// the simulation is never touched.
    /// </summary>
    internal static class Interop
    {
        private const string SelectEvent = "EventFmxSelectTeamSelection";

        private static ManualLogSource? _log;
        private static FM.GamePlugin.GameInteropSubsystem? _subsystem;
        private static readonly Dictionary<uint, string> Names = new Dictionary<uint, string>();

        /// <summary>Keeps our own sends from being observed again.</summary>
        public static bool Suppress { get; set; }

        /// <summary>Last tactic target used by the game (Quick Pick, instructions…).</summary>
        public static SI.Interop.InteropReference? TacticTarget { get; private set; }

        public static void Configure(ManualLogSource log) => _log = log;

        public static void Capture(FM.GamePlugin.GameInteropSubsystem instance)
        {
            _subsystem = instance;
            EnsureNames();
        }

        /// <summary>Records an observed send. Called from the <c>SendEvent</c> patch.</summary>
        public static void OnSend(uint eventId, SI.Interop.InteropReference? target, SI.Core.TypedValue? data)
        {
            if (Suppress || target == null) return;

            var name = NameOf(eventId);
            if (!LooksTactic(name)) return;

            // Selections really go to SpeakTo, not to the tactic: do not cache it here.
            if (string.Equals(name, SelectEvent, StringComparison.Ordinal)) return;

            TacticTarget = target;
        }

        /// <summary>Re-sends an event to the last observed tactic target.</summary>
        public static bool Send(string eventName, SI.Core.TypedValue? data)
        {
            var target = TacticTarget;
            if (target == null)
            {
                _log?.LogWarning($"[Act] {eventName}: no tactic target observed yet");
                return false;
            }
            return SendTo(eventName, target, data);
        }

        public static bool SendTo(
            string eventName,
            SI.Interop.InteropReference? target,
            SI.Core.TypedValue? data)
        {
            if (_subsystem == null)
            {
                _log?.LogWarning($"[Act] {eventName}: no GameInteropSubsystem yet");
                return false;
            }
            if (target == null)
            {
                _log?.LogWarning($"[Act] {eventName}: null target");
                return false;
            }
            if (!TryGetId(eventName, out var id))
            {
                _log?.LogWarning($"[Act] {eventName}: not present in InteropEventIDs");
                return false;
            }

            Suppress = true;
            try
            {
                _subsystem.SendEvent(id, target, data ?? SI.Core.TypedValue.Null);
                _log?.LogInfo($"[Act] {eventName} ({id}) -> {IdentityOf(target)}");
                return true;
            }
            catch (Exception e)
            {
                _log?.LogWarning($"[Act] {eventName}: {e.GetType().Name}: {e.Message}");
                return false;
            }
            finally
            {
                Suppress = false;
            }
        }

        /// <summary>Persistent identity of a reference (log only).</summary>
        public static string IdentityOf(SI.Interop.InteropReference? reference)
        {
            if (reference == null) return "<null>";
            try
            {
                var id = reference.GetPersistentIdentity();
                if (!string.IsNullOrEmpty(id)) return id;
            }
            catch { }
            return "<no identity>";
        }

        private static bool TryGetId(string eventName, out uint id)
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

        private static string NameOf(uint id)
        {
            EnsureNames();
            return Names.TryGetValue(id, out var name) ? name : "";
        }

        private static bool LooksTactic(string name)
        {
            return name.IndexOf("Tactic", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("TeamSelection", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("QuickPick", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Squad", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void EnsureNames()
        {
            if (Names.Count > 0) return;
            try
            {
                foreach (var value in Enum.GetValues(typeof(FM.GamePlugin.InteropEventIDs)))
                {
                    var id = Convert.ToUInt32(value);
                    var name = value.ToString() ?? "";
                    if (name.Length > 0 && !Names.ContainsKey(id)) Names[id] = name;
                }
            }
            catch (Exception e)
            {
                _log?.LogWarning("[Evt] could not enumerate InteropEventIDs: " + e.Message);
            }
        }
    }
}
