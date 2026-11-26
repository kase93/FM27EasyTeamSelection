using System;
using System.Collections.Generic;
using BepInEx.Logging;

namespace ProjectFM.Plugin.Fm
{
    /// <summary>
    /// Añade botones propios a la barra de la pantalla de Táctica, junto a "Quick Pick":
    ///
    ///   [ First 11 ] [ Second 11 ] [ Complete Squad ]
    ///
    /// · Las selecciones cargan las guardadas del juego (EventFmxSelectTeamSelection, destino SpeakTo).
    /// · "Complete Squad" completa sólo los puestos vacíos (EventFmxQuickPickUnpickedOnly).
    ///
    /// Los botones se crean con UI Toolkit clonando las clases USS del propio botón "Quick Pick",
    /// así que heredan el aspecto de la skin sin tocar ningún bundle.
    /// </summary>
    internal static class TacticsBar
    {
        private const string BarPrefix = "projectfm-tactics";

        private static ManualLogSource? _log;
        private static bool _enabled;
        private static int _selectionCount = 2;
        private static string[] _anchorLabels = { "quick pick", "eleccion rapida", "seleccion rapida", "accion rapida", "pickoptions" };

        private static readonly List<UnityEngine.UIElements.Button> Buttons = new List<UnityEngine.UIElements.Button>();
        private static int _frame;
        private static int _checks;
        private static bool _warnedNoAnchor;

        public static void Configure(
            ManualLogSource log,
            bool enabled,
            int selectionCount,
            string anchorLabels,
            string unpickedLabel)
        {
            _log = log;
            _enabled = enabled;
            if (selectionCount > 0) _selectionCount = Math.Min(selectionCount, 9);

            var parts = new List<string>();
            foreach (var raw in (anchorLabels ?? "").Split(','))
            {
                var label = Normalise(raw);
                if (label.Length > 0) parts.Add(label);
            }
            if (parts.Count > 0) _anchorLabels = parts.ToArray();

            if (!enabled) log.LogInfo("[Tactics] botones desactivados en config");
        }

        public static void Tick()
        {
            if (!_enabled) return;
            _frame++;
            if (_frame % 45 != 0) return;
            try { EnsureButtons(); } catch (Exception e) { _log?.LogWarning("[Tactics] " + e.GetType().Name + ": " + e.Message); }
        }

        // ---------- creación ----------

        private static void EnsureButtons()
        {
            // ¿siguen puestas? (al cambiar de pantalla el elemento se desprende del árbol)
            for (var i = 0; i < Buttons.Count; i++)
            {
                try
                {
                    if (Buttons[i] != null && Buttons[i].parent != null && Buttons[i].panel != null) return;
                }
                catch { }
            }
            Buttons.Clear();

            var slot = FindAnchorSlot();
            if (slot == null)
            {
                if (!_warnedNoAnchor && _checks++ > 3)
                {
                    _warnedNoAnchor = true;
                    _log?.LogInfo("[Tactics] no encontré el botón Quick Pick en esta pantalla " +
                                  "(normal fuera de Tácticas). Etiquetas: " + string.Join(" | ", _anchorLabels));
                    _log?.LogInfo("[Tactics] árbol visible: " + UiDump.Brief());
                }
                return;
            }

            if (!UiLayout.TryFindSlot(slot, out var parent, out var index, out var reason))
            {
                _log?.LogWarning("[Tactics] no pude calcular el punto de inserción del ancla");
                return;
            }

            BuildButtons(parent, index, UiLayout.StyleSource(parent, slot));
            _log?.LogInfo($"[Tactics] inserción: {reason} (índice {index} en {UiDump.Chain(parent, 1)})");
        }

        /// <summary>Elemento junto al que insertar: el control real del ancla.</summary>
        private static UnityEngine.UIElements.VisualElement? FindAnchorSlot()
        {
            foreach (var root in UiTree.GatherRoots())
            {
                var match = SearchText(root, 0);
                if (match == null) continue;

                _log?.LogInfo($"[Tactics] ancla {(MatchesName(match) ? "por name" : "por texto")}: {UiDump.Chain(match, 4)}");
                return match;
            }
            return null;
        }

        private static void BuildButtons(
            UnityEngine.UIElements.VisualElement parent,
            int index,
            UnityEngine.UIElements.Button? styleSource)
        {
            if (index < 0) return;

            for (var i = 0; i < _selectionCount; i++)
            {
                var letter = ((char)('A' + i)).ToString();
                var slot = i;
                var label = i == 0 ? "First 11" : i == 1 ? "Second 11" : "Use Selection " + letter;
                var button = CreateStyledButton(styleSource, label);
                Attach(button, () => ApplySavedSelection(slot, letter));
                Insert(parent, index++, button);
            }

            var unpicked = CreateStyledButton(styleSource, "Complete Squad");
            Attach(unpicked, ApplyUnpicked);
            Insert(parent, index, unpicked);

            _log?.LogInfo($"[Tactics] {Buttons.Count} botones añadidos (estilo de {DescribeStyle(styleSource)})");
            StyleEdges();
        }

        private static UnityEngine.UIElements.Button? FindStyledSource()
        {
            foreach (var root in UiTree.GatherRoots())
            {
                var hit = FindByName(root, "quickpick", 0);
                if (hit == null) continue;
                var button = hit.TryCast<UnityEngine.UIElements.Button>();
                if (button != null) return button;
                var inner = FindAnyButtonIn(hit, 0);
                if (inner != null) return inner;
            }
            return null;
        }

        private static UnityEngine.UIElements.VisualElement? FindByName(
            UnityEngine.UIElements.VisualElement element,
            string token,
            int depth)
        {
            if (depth > 60) return null;
            try
            {
                var name = element.name ?? "";
                if (name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0) return element;
            }
            catch { }

            var count = UiLayout.ChildCount(element);
            for (var i = 0; i < count && i < 200; i++)
            {
                UnityEngine.UIElements.VisualElement child;
                try { child = element.ElementAt(i); } catch { break; }
                if (child == null) continue;
                var hit = FindByName(child, token, depth + 1);
                if (hit != null) return hit;
            }
            return null;
        }

        private static UnityEngine.UIElements.Button? FindAnyButtonIn(UnityEngine.UIElements.VisualElement element, int depth)
        {
            if (depth > 20) return null;
            var button = element.TryCast<UnityEngine.UIElements.Button>();
            if (button != null) return button;

            var count = UiLayout.ChildCount(element);
            for (var i = 0; i < count && i < 20; i++)
            {
                UnityEngine.UIElements.VisualElement child;
                try { child = element.ElementAt(i); } catch { break; }
                if (child == null) continue;
                var hit = FindAnyButtonIn(child, depth + 1);
                if (hit != null) return hit;
            }
            return null;
        }

        /// <summary>Pegados entre sí, con aire a los lados.</summary>
        private static void StyleEdges()
        {
            for (var i = 0; i < Buttons.Count; i++)
            {
                try
                {
                    var st = Buttons[i].style;
                    st.alignSelf = UnityEngine.UIElements.Align.Center;
                    st.marginLeft = i == 0 ? 12f : 0f;
                    st.marginRight = i == Buttons.Count - 1 ? 14f : 0f;
                }
                catch { }
            }
        }

        private static string DescribeStyle(UnityEngine.UIElements.VisualElement? element)
        {
            return element == null ? "<sin estilo>" : UiDump.Chain(element, 1);
        }

        private static UnityEngine.UIElements.Button CreateStyledButton(
            UnityEngine.UIElements.Button? anchor,
            string text)
        {
            anchor ??= FindStyledSource();
            var button = new UnityEngine.UIElements.Button();
            try { button.text = text; } catch { }
            try { button.name = BarPrefix + "-" + text; } catch { }

            try
            {
                if (anchor != null)
                {
                    var classes = anchor.GetClassesForIteration();
                    var count = classes?.Count ?? 0;
                    for (var i = 0; i < count; i++)
                    {
                        var cls = classes![i];
                        if (string.IsNullOrEmpty(cls) || cls == UnityEngine.UIElements.Button.ussClassName) continue;
                        button.AddToClassList(cls);
                    }
                }
            }
            catch { }

            try
            {
                var st = button.style;
                st.marginLeft = 0f;
                st.marginRight = 0f;
                st.borderTopLeftRadius = 0f;
                st.borderTopRightRadius = 0f;
                st.borderBottomLeftRadius = 0f;
                st.borderBottomRightRadius = 0f;
            }
            catch { }
            return button;
        }

        private static void Attach(UnityEngine.UIElements.Button button, Action handler)
        {
            try
            {
                var clickable = button.clickable;
                clickable.clicked = Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(handler);
            }
            catch (Exception e)
            {
                _log?.LogWarning("[Tactics] no pude enganchar el clic: " + e.GetType().Name + ": " + e.Message);
            }
        }

        private static void Insert(UnityEngine.UIElements.VisualElement parent, int index, UnityEngine.UIElements.Button button)
        {
            try
            {
                parent.Insert(index, button);
                Buttons.Add(button);
            }
            catch (Exception e)
            {
                _log?.LogWarning("[Tactics] no pude insertar el botón: " + e.GetType().Name + ": " + e.Message);
            }
        }

        // ---------- acciones ----------

        /// <summary>
        /// Carga la selección guardada A/B… sin menús ni ratón: `SelectionProbe` envía
        /// `EventFmxSelectTeamSelection` con el `Record` de 6 propiedades y el destino `SpeakTo`.
        /// </summary>
        private static void ApplySavedSelection(int slot, string letter)
        {
            try
            {
                if (SelectionProbe.SendBuilt(slot))
                {
                    _log?.LogInfo($"[Tactics] selección {letter} cargada (EventFmxSelectTeamSelection, destino SpeakTo)");
                    return;
                }

                _log?.LogWarning($"[Tactics] no pude cargar la selección {letter} (sin destino SpeakTo todavía); " +
                                 "prueba otra vez en un segundo");
            }
            catch (Exception e)
            {
                _log?.LogError($"[Tactics] excepción cargando {letter}: {e.GetType().Name}: {e.Message}");
            }
        }

        /// <summary>Completa sólo los puestos vacíos (mismo destino que las selecciones).</summary>
        private static void ApplyUnpicked()
        {
            _log?.LogInfo("[Tactics] Complete Squad");
            var payload = SI.Core.TypedValue.Create(true);

            // 1) Destino ya observado: no toca el árbol de bindings (el recorrido murió con
            //    AccessViolation en `Node.get_m_firstChild` en día de partido — ErrorLog 24/11).
            if (Interop.Send("EventFmxQuickPickUnpickedOnly", payload))
            {
                _log?.LogInfo("[Tactics] completo los puestos vacíos (destino observado)");
                return;
            }

            // 2) Sólo si no hay destino observado, se resuelve `SpeakTo` (búsqueda superficial).
            try
            {
                var target = SelectionProbe.ResolveTarget(out var targetName);
                if (target != null && Interop.SendTo("EventFmxQuickPickUnpickedOnly", target, payload))
                {
                    _log?.LogInfo($"[Tactics] completo los puestos vacíos (destino {targetName})");
                    return;
                }
            }
            catch (Exception e)
            {
                _log?.LogWarning("[Tactics] Complete Squad: sonda de bindings falló (" + e.GetType().Name + ")");
            }

            _log?.LogWarning("[Tactics] Complete Squad: sin destino disponible, prueba otra vez en un segundo");
        }

        // ---------- búsqueda del ancla ----------

        private static UnityEngine.UIElements.VisualElement? SearchText(UnityEngine.UIElements.VisualElement element, int depth)
        {
            if (depth > 70) return null;

            if (Matches(Texts.Of(element))) return element;
            if (MatchesName(element)) return element;

            int count;
            try { count = element.childCount; } catch { return null; }
            for (var i = 0; i < count && i < 400; i++)
            {
                UnityEngine.UIElements.VisualElement child;
                try { child = element.ElementAt(i); } catch { break; }
                if (child == null) continue;
                var hit = SearchText(child, depth + 1);
                if (hit != null) return hit;
            }
            return null;
        }

        private static bool Matches(string text)
        {
            var value = Normalise(text);
            if (value.Length == 0) return false;
            foreach (var label in _anchorLabels)
            {
                if (value == label || value.IndexOf(label, StringComparison.Ordinal) >= 0) return true;
                // "quick pick" también como "quickpick" en nombres de UXML
                if (label.Replace(" ", "").Length > 0 &&
                    value.Replace(" ", "").IndexOf(label.Replace(" ", ""), StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private static bool MatchesName(UnityEngine.UIElements.VisualElement element)
        {
            try { return Matches(element.name); } catch { return false; }
        }

        private static string Normalise(string? text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var lowered = text!.ToLowerInvariant();
            var parts = new System.Text.StringBuilder(lowered.Length);
            var space = false;
            foreach (var c in lowered)
            {
                var isSpace = char.IsWhiteSpace(c);
                if (isSpace)
                {
                    if (!space && parts.Length > 0) parts.Append(' ');
                    space = true;
                    continue;
                }
                space = false;
                parts.Append(c switch
                {
                    'á' or 'à' or 'ä' or 'â' => 'a',
                    'é' or 'è' or 'ë' or 'ê' => 'e',
                    'í' or 'ì' or 'ï' or 'î' => 'i',
                    'ó' or 'ò' or 'ö' or 'ô' => 'o',
                    'ú' or 'ù' or 'ü' or 'û' => 'u',
                    _ => c,
                });
            }
            return parts.ToString().Trim();
        }

        // ---------- volcado (F10) ----------

        public static void Dump()
        {
            if (!_enabled) return;

            _log?.LogInfo($"[Tactics] botones={Buttons.Count} (config={_selectionCount}) " +
                          $"anclas={string.Join("|", _anchorLabels)}");

            var anchor = FindAnchorSlot();
            if (anchor == null)
            {
                _log?.LogInfo("[Tactics] sin ancla (no estamos en Tácticas con Quick Pick visible)");
                return;
            }

            var lines = new List<string>();
            Walk(anchor.parent!, 0, lines);
            foreach (var line in lines) _log?.LogInfo("   " + line);
        }

        private static void Walk(UnityEngine.UIElements.VisualElement element, int depth, List<string> lines)
        {
            if (depth > 4 || lines.Count > 60) return;

            var classes = "";
            try { classes = Texts.Classes(element); } catch { }
            var text = "";
            try { text = Texts.Of(element); } catch { }
            lines.Add($"{new string(' ', depth * 2)}{element.GetType().Name}[{classes}] \"{text}\"");

            var count = UiLayout.ChildCount(element);
            for (var i = 0; i < count && i < 20; i++)
            {
                UnityEngine.UIElements.VisualElement child;
                try { child = element.ElementAt(i); } catch { break; }
                if (child != null) Walk(child, depth + 1, lines);
            }
        }

    }
}
