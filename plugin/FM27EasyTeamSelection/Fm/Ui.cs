using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine.UIElements;

namespace FM27EasyTeamSelection.Fm
{
    /// <summary>UI Toolkit helpers: roots, insertion point, styling and text.</summary>
    internal static class Ui
    {
        /// <summary>Active roots (UIDocument and the panel tree as a fallback).</summary>
        public static IEnumerable<VisualElement> Roots()
        {
            var result = new List<VisualElement>();
            var seen = new HashSet<IntPtr>();

            void Add(VisualElement? element)
            {
                if (element == null) return;
                try
                {
                    if (!seen.Add(element.Pointer)) return;
                }
                catch { return; }
                result.Add(element);
            }

            UIDocument[]? docs = null;
            try { docs = UnityEngine.Object.FindObjectsOfType<UIDocument>(); } catch { }
            if (docs == null) return result;

            foreach (var doc in docs)
            {
                VisualElement? root = null;
                try { root = doc.rootVisualElement; } catch { }
                Add(root);

                try
                {
                    var panel = root?.panel;
                    if (panel != null) Add(panel.visualTree);
                }
                catch { }
            }

            return result;
        }

        /// <summary>
        /// Where to insert next to the anchor: the bar row (class <c>justify-content-end</c>,
        /// then a horizontal row) and, if there is none, the direct parent.
        /// </summary>
        public static bool TryFindSlot(VisualElement match, out VisualElement parent, out int index)
        {
            parent = null!;
            index = -1;

            var path = new List<VisualElement>();
            var cursor = match;
            for (var i = 0; i < 8 && cursor != null; i++)
            {
                path.Add(cursor);
                try { cursor = cursor.parent; } catch { break; }
            }
            if (path.Count < 2) return false;

            for (var i = 1; i < path.Count; i++)
            {
                var candidate = path[i];
                if (Classes(candidate).IndexOf("justify-content-end", StringComparison.Ordinal) < 0) continue;
                if (ChildCount(candidate) < 2) continue;
                parent = candidate;
                index = IndexOf(candidate, path[i - 1]);
                return index >= 0;
            }

            for (var i = 1; i < path.Count; i++)
            {
                var candidate = path[i];
                if (Classes(candidate).IndexOf("row-direction", StringComparison.Ordinal) < 0) continue;
                if (ChildCount(candidate) < 3) continue;
                parent = candidate;
                index = IndexOf(candidate, path[i - 1]);
                return index >= 0;
            }

            var direct = Parent(match);
            if (direct == null) return false;
            parent = direct;
            index = IndexOf(direct, match);
            return index >= 0;
        }

        /// <summary>
        /// Real button to copy the skin from. The row is checked first (that is the Quick Pick
        /// button itself); if the row holds no button we climb out of the anchor and, as a last
        /// resort, take any button on screen. Without these fallbacks the buttons render with the
        /// bare UI Toolkit look instead of the game skin.
        /// </summary>
        public static Button? StyleSource(VisualElement parent, VisualElement anchor)
        {
            var inRow = FirstButtonIn(parent, anchor, 0, 12);
            if (inRow != null) return inRow;

            // The anchor may be a label living inside the real button: climb to the button itself.
            var cursor = anchor;
            for (var i = 0; i < 8 && cursor != null; i++)
            {
                var own = cursor.TryCast<Button>();
                if (own != null) return own;
                try { cursor = cursor.parent; } catch { break; }
            }

            foreach (var root in Roots())
            {
                var any = FirstButtonIn(root, null, 0, 40);
                if (any != null) return any;
            }
            return null;
        }

        /// <summary>First real Button in the subtree, skipping <paramref name="exclude"/>.</summary>
        private static Button? FirstButtonIn(VisualElement element, VisualElement? exclude, int depth, int maxDepth)
        {
            if (depth > maxDepth) return null;

            var count = ChildCount(element);
            for (var i = 0; i < count && i < 400; i++)
            {
                VisualElement child;
                try { child = element.ElementAt(i); } catch { break; }
                if (child == null) continue;
                if (exclude != null && Same(child, exclude)) continue;

                var button = child.TryCast<Button>();
                if (button != null) return button;

                var inner = FirstButtonIn(child, exclude, depth + 1, maxDepth);
                if (inner != null) return inner;
            }
            return null;
        }

        /// <summary>Element text (label or tooltip, which is where FM27 sometimes puts it).</summary>
        public static string TextOf(VisualElement element)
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

            try
            {
                var tooltip = element.tooltip;
                if (!string.IsNullOrEmpty(tooltip)) return Clean(tooltip);
            }
            catch { }

            return "";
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
            catch { return ""; }
        }

        /// <summary>Lowercase, no accents; only letters, digits and spaces.</summary>
        public static string Normalise(string? value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            var sb = new StringBuilder(value!.Length);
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
                        else if (char.IsWhiteSpace(c)) sb.Append(' ');
                        break;
                }
            }
            return sb.ToString().Trim();
        }

        public static int ChildCount(VisualElement element)
        {
            try { return element.childCount; } catch { return 0; }
        }

        public static VisualElement? Parent(VisualElement element)
        {
            try { return element.parent; } catch { return null; }
        }

        public static int IndexOf(VisualElement parent, VisualElement child)
        {
            try { return parent.IndexOf(child); } catch { return -1; }
        }

        public static bool Same(VisualElement a, VisualElement b)
        {
            try { return a.Pointer == b.Pointer; } catch { return false; }
        }

        private static string Clean(string text)
        {
            return text.Replace("\r", " ").Replace("\n", " ").Trim();
        }
    }
}
