using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine.UIElements;

namespace ProjectFM.Plugin.Fm
{
    /// <summary>
    /// Volcado legible del árbol de UI Toolkit para diagnóstico (F10 / F8).
    ///
    /// Clave: en FM27 los botones y celdas **no** llevan texto propio; la etiqueta es un
    /// <c>Label</c> hijo. Por eso el volcado enseña cada texto con su cadena de ancestros
    /// (tipo, name y clases USS), que es lo que permite localizar el ancla y las filas.
    /// </summary>
    internal static class UiDump
    {
        public static void All(ManualLogSource? log, int maxLines = 240)
        {
            var lines = new List<string>();
            var stats = new Stats();
            foreach (var root in UiTree.GatherRoots())
            {
                stats.Roots++;
                Walk(root, 0, lines, maxLines, stats);
                if (lines.Count >= maxLines) break;
            }

            log?.LogInfo($"[Ui] raices={stats.Roots} nodos={stats.Nodes} textElements={stats.TextElements} " +
                         $"conTexto={stats.WithText} tooltips={stats.WithTooltip} siText={stats.SiText}");
            log?.LogInfo("[Ui] tipos: " + stats.Types());
            log?.LogInfo($"[Ui] {lines.Count} textos visibles:");
            foreach (var line in lines) log?.LogInfo("   " + line);
            log?.LogInfo($"[Ui] {stats.Named.Count} elementos con name (UXML):");
            foreach (var line in stats.Named) log?.LogInfo("   " + line);
            foreach (var line in stats.Samples) log?.LogInfo("   " + line);
        }

        private sealed class Stats
        {
            public int Roots;
            public int Nodes;
            public int TextElements;
            public int WithText;
            public int WithTooltip;
            public int SiText;
            public readonly List<string> Samples = new List<string>();
            public readonly List<string> Named = new List<string>();
            private readonly Dictionary<string, int> _types = new Dictionary<string, int>();

            public void Count(string type)
            {
                _types.TryGetValue(type, out var n);
                _types[type] = n + 1;
            }

            public string Types()
            {
                var parts = new List<string>();
                foreach (var pair in _types)
                {
                    if (pair.Value >= 3) parts.Add(pair.Key + "=" + pair.Value);
                }
                parts.Sort();
                return string.Join(", ", parts);
            }
        }

        private static void Walk(VisualElement element, int depth, List<string> lines, int maxLines, Stats stats)
        {
            if (depth > 70 || lines.Count >= maxLines) return;
            stats.Nodes++;

            string type = "?";
            try
            {
                // Il2CppInterop entrega el tipo *declarado* (VisualElement): el tipo real se
                // obtiene con TryCast<T>().
                var siText = element.TryCast<SI.Bindable.SIText>();
                if (siText != null)
                {
                    type = "SIText";
                    stats.SiText++;
                    stats.TextElements++;
                }
                else
                {
                    var label = element.TryCast<Label>();
                    if (label != null) { type = "Label"; stats.TextElements++; }
                    else
                    {
                        var button = element.TryCast<Button>();
                        if (button != null) type = "Button";
                        else
                        {
                            var textElement = element.TryCast<TextElement>();
                            if (textElement != null) { type = "TextElement"; stats.TextElements++; }
                            else
                            {
                                var scroll = element.TryCast<ScrollView>();
                                if (scroll != null) type = "ScrollView";
                                else
                                {
                                    var list = element.TryCast<ListView>();
                                    type = list != null ? "ListView" : "VisualElement";
                                }
                            }
                        }
                    }
                }
                stats.Count(type);

                var raw = "";
                try { raw = Texts.Raw(element); }
                catch (Exception e)
                {
                    if (stats.Samples.Count < 40) stats.Samples.Add($"text-throw {type}: {e.GetType().Name}: {e.Message}");
                }
                var tooltip = Texts.Tooltip(element);
                if (raw.Length > 0) stats.WithText++;
                if (tooltip.Length > 0) stats.WithTooltip++;

                if (stats.Samples.Count < 20 && (raw.Length > 0 || tooltip.Length > 0))
                {
                    stats.Samples.Add($"muestra {type}: text=\"{Short(raw)}\" tooltip=\"{Short(tooltip)}\" {Chain(element, 2)}");
                }
                else if (stats.Samples.Count < 40 && type != "VisualElement" && raw.Length == 0)
                {
                    stats.Samples.Add($"vacio {type}: {Chain(element, 2)}");
                }
            }
            catch (Exception e)
            {
                if (stats.Samples.Count < 40) stats.Samples.Add("error " + e.GetType().Name + " en " + type);
            }

                var text = Texts.Of(element);
                var elementName = "";
                try { elementName = element.name ?? ""; } catch { }
                if (elementName.Length > 0 && stats.Named.Count < 250)
                {
                    stats.Named.Add($"{elementName}  {Chain(element, 2)}");
                }

                if (text.Length > 0)
                {
                    lines.Add($"d{depth} \"{Short(text)}\"  {Chain(element)}");
                }

            int count;
            try { count = element.childCount; } catch { return; }
            for (var i = 0; i < count && i < 300; i++)
            {
                VisualElement child;
                try { child = element.ElementAt(i); } catch { break; }
                if (child != null) Walk(child, depth + 1, lines, maxLines, stats);
            }
        }

        /// <summary>cadena elemento &lt; padre &lt; abuelo … (tipo, name, clases USS).</summary>
        public static string Chain(VisualElement? element, int levels = 4)
        {
            var parts = new List<string>();
            var cursor = element;
            for (var i = 0; i < levels && cursor != null; i++)
            {
                try
                {
                    var name = cursor.name;
                    var classes = Texts.Classes(cursor);
                    var label = cursor.GetType().Name;
                    if (!string.IsNullOrEmpty(name)) label += "(" + name + ")";
                    if (classes.Length > 0) label += "[" + classes + "]";
                    parts.Add(label);
                }
                catch { parts.Add("?"); }
                try { cursor = cursor.parent; } catch { break; }
            }
            return string.Join(" < ", parts);
        }

        /// <summary>Resumen de una línea (para logs que no deben volcar todo el árbol).</summary>
        public static string Brief()
        {
            var roots = 0;
            var nodes = 0;
            var texts = 0;
            var tips = 0;
            foreach (var root in UiTree.GatherRoots())
            {
                roots++;
                Count(root, 0, ref nodes, ref texts, ref tips);
            }
            return $"raices={roots} nodos={nodes} conTexto={texts} conTooltip={tips}";
        }

        private static void Count(VisualElement element, int depth, ref int nodes, ref int texts, ref int tips)
        {
            if (depth > 70 || nodes > 20000) return;
            nodes++;
            if (Texts.Of(element).Length > 0) texts++;
            if (Texts.Tooltip(element).Length > 0) tips++;

            int count;
            try { count = element.childCount; } catch { return; }
            for (var i = 0; i < count && i < 300; i++)
            {
                VisualElement child;
                try { child = element.ElementAt(i); } catch { break; }
                if (child != null) Count(child, depth + 1, ref nodes, ref texts, ref tips);
            }
        }

        private static string Short(string text)
        {
            text = text.Replace("\r", " ").Replace("\n", " ").Trim();
            return text.Length > 48 ? text.Substring(0, 48) + "…" : text;
        }
    }
}
