using System;
using BepInEx.Logging;

namespace FM27EasyTeamSelection.Fm
{
    /// <summary>
    /// Loads the game's saved selections A/B.
    ///
    /// The real event is <c>EventFmxSelectTeamSelection</c>: its target is the <c>SpeakTo</c>
    /// reference of the panel and its payload is a 6-property <c>Record</c> (49 bytes),
    /// verified in game.
    /// </summary>
    internal static class Selection
    {
        private const string SelectEvent = "EventFmxSelectTeamSelection";

        private static ManualLogSource? _log;
        private static SI.Interop.InteropReference? _target;

        public static void Configure(ManualLogSource log) => _log = log;

        /// <summary>The cached target stops being valid when the screen changes.</summary>
        public static void Invalidate() => _target = null;

        /// <summary>Loads saved selection <paramref name="index"/> (0 = A, 1 = B).</summary>
        public static bool Load(int index)
        {
            var letter = ((char)('A' + index)).ToString();

            for (var attempt = 0; attempt < 2; attempt++)
            {
                // The payload is rebuilt on every attempt: TypedValues are pooled and
                // reusing one the game already released causes an AccessViolation.
                SI.Core.TypedValue payload;
                try
                {
                    payload = BuildPayload(index);
                }
                catch (Exception e)
                {
                    _log?.LogWarning($"[Sel] payload {letter}: {e.GetType().Name}: {e.Message}");
                    return false;
                }

                var target = Target(force: attempt > 0);
                if (target == null)
                {
                    _log?.LogWarning($"[Sel] {letter}: no SpeakTo target yet");
                    return false;
                }

                if (Interop.SendTo(SelectEvent, target, payload)) return true;

                _target = null;
                _log?.LogInfo($"[Sel] {letter}: send failed, retrying with a fresh target");
            }

            return false;
        }

        /// <summary>Sends an event to the panel (SpeakTo target), not to the tactic.</summary>
        public static bool SendToPanel(string eventName, SI.Core.TypedValue? payload)
        {
            var target = Target(force: false);
            return target != null && Interop.SendTo(eventName, target, payload);
        }

        /// <summary>
        /// Exact record of the real event (decoded from the 49 bytes the game sends):
        ///   { 541733224: null, 2053337174: (sbyte)-1, 1936077680: index,
        ///     1114984816: 0, 1114984822: null, 1633903732: null }
        ///
        /// <c>SI.Core.Record</c> derives from <c>Dictionary&lt;uint, TypedValue&gt;</c>, so it is
        /// filled through the indexer: <c>InsertOrAssign&lt;T&gt;</c> does not honour the value type.
        /// </summary>
        public static SI.Core.TypedValue BuildPayload(int index)
        {
            var record = new SI.Core.Record();
            record[541733224u] = SI.Core.TypedValue.Null;
            record[2053337174u] = SI.Core.TypedValue.Create((sbyte)-1);
            record[1936077680u] = SI.Core.TypedValue.Create(index);
            record[1114984816u] = SI.Core.TypedValue.Create(0);
            record[1114984822u] = SI.Core.TypedValue.Null;
            record[1633903732u] = SI.Core.TypedValue.Null;

            return SI.Core.TypedValue.Create<SI.Core.Record>(record);
        }

        private static SI.Interop.InteropReference? Target(bool force)
        {
            if (!force && _target != null) return _target;

            _target = null;
            if (!BindingTree.TryFindValue("SpeakTo", out var value)) return null;

            _target = ReferenceOf(value);
            if (_target != null) _log?.LogInfo($"[Sel] SpeakTo target = {Interop.IdentityOf(_target)}");
            return _target;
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
    }
}
