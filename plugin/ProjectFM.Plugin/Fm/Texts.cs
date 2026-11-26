using System.Collections.Generic;
using System.Text;
using UnityEngine.UIElements;

namespace ProjectFM.Plugin.Fm
{
    /// <summary>Utilidades de texto sobre UI Toolkit (compartidas por las features del plugin).</summary>
    internal static class Texts
    {
        /// <summary>Texto propio del elemento (Label, Button, TextElement…) sin adornos.</summary>
        public static string Of(VisualElement element)
        {
            try
            {
                var textElement = element.TryCast<TextElement>();
                if (textElement != null)
                {
                    var text = textElement.text;
                    if (!string.IsNullOrEmpty(text)) return Clean(text);

                    // Algunos textos de FM se escriben por `value` y no por `text`.
                    var value = textElement.value;
                    if (!string.IsNullOrEmpty(value)) return Clean(value);
                }
            }
            catch { }

            // En FM27 muchos textos visibles los pinta un elemento propio y el botón que los
            // contiene solo lleva el texto en el tooltip: se usa como respaldo.
            return Tooltip(element);
        }

        /// <summary>Texto tal cual, sin respaldo por tooltip (para diagnóstico).</summary>
        public static string Raw(VisualElement element)
        {
            try
            {
                var textElement = element.TryCast<TextElement>();
                if (textElement != null)
                {
                    var text = textElement.text;
                    if (!string.IsNullOrEmpty(text)) return Clean(text);
                    var value = textElement.value;
                    if (!string.IsNullOrEmpty(value)) return Clean(value);
                }
            }
            catch { }
            return "";
        }

        public static string Tooltip(VisualElement element)
        {
            try
            {
                var tooltip = element.tooltip;
                if (!string.IsNullOrEmpty(tooltip)) return Clean(tooltip);
            }
            catch { }
            return "";
        }

        private static string Clean(string text)
        {
            return text.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        public static string Classes(VisualElement element)
        {
            try
            {
                var classes = element.GetClassesForIteration();
                var count = classes?.Count ?? 0;
                var parts = new List<string>(count);
                for (var i = 0; i < count; i++)
                {
                    var cls = classes![i];
                    if (!string.IsNullOrEmpty(cls)) parts.Add(cls);
                }
                return string.Join(" ", parts);
            }
            catch { return "?"; }
        }

        /// <summary>Minúsculas, sin acentos; el espacio se conserva y el resto de signos se descarta.</summary>
        public static string Normalise(string? value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            var sb = new StringBuilder(value.Length);
            foreach (var c in value)
            {
                switch (c)
                {
                    case 'á': case 'à': case 'ä': case 'â': case 'ã': sb.Append('a'); break;
                    case 'é': case 'è': case 'ë': case 'ê': sb.Append('e'); break;
                    case 'í': case 'ì': case 'ï': case 'î': sb.Append('i'); break;
                    case 'ó': case 'ò': case 'ö': case 'ô': case 'õ': sb.Append('o'); break;
                    case 'ú': case 'ù': case 'ü': case 'û': sb.Append('u'); break;
                    case 'ñ': sb.Append('n'); break;
                    default:
                        if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
                        else if (c == ' ') sb.Append(' ');
                        break;
                }
            }
            return sb.ToString().Trim();
        }
    }
}
