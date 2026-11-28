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
        public static Button? StyleSource(VisualElement parent, VisualElement anchor, out int score)
        {
            // Score the row and, if it has nothing good (it can be a plain table cell row), the whole
            // screen. The best-scoring button wins, so the bar no longer picks up whatever style
            // happens to come first in the row on a given screen.
            var best = BestButtonIn(parent, anchor, 0, 12, out var bestScore);

            if (bestScore < SegmentedRegularScore)
            {
                foreach (var root in Roots())
                {
                    var any = BestButtonIn(root, null, 0, 40, out var anyScore);
                    if (any != null && anyScore > bestScore)
                    {
                        best = any;
                        bestScore = anyScore;
                    }
                }
            }
            if (best != null)
            {
                score = Math.Max(bestScore, 0);
                return best;
            }

            // The anchor may be a label living inside the real button: climb to the button itself.
            var cursor = anchor;
            for (var i = 0; i < 8 && cursor != null; i++)
            {
                try
                {
                    var own = cursor.TryCast<Button>();
                    if (own != null)
                    {
                        score = Score(own);
                        return own;
                    }
                    cursor = cursor.parent;
                }
                catch { break; }
            }
            score = int.MinValue;
            return null;
        }

        /// <summary>Score of the style the bar aims for: the game's segmented tab button, not selected.</summary>
        public const int SegmentedRegularScore = 8;

        /// <summary>
        /// Highest-scoring real Button in the subtree. Picking the first button instead made the
        /// style depend on child order, so the bar came out small on one screen (combo-button, a
        /// ~53/68/105 px label row) and large on the other (segmented-button-row, ~74/81/116 px).
        /// Scoring pins the bar to the segmented tab style everywhere.
        /// </summary>
        private static Button? BestButtonIn(VisualElement element, VisualElement? exclude, int depth, int maxDepth,
            out int bestScore)
        {
            bestScore = int.MinValue;
            if (depth > maxDepth) return null;

            Button? best = null;
            var count = ChildCount(element);
            for (var i = 0; i < count && i < 400; i++)
            {
                VisualElement child;
                try { child = element.ElementAt(i); } catch { break; }
                if (child == null) continue;
                if (exclude != null && Same(child, exclude)) continue;
                if (IsOurs(child)) continue;

                var button = child.TryCast<Button>();
                if (button != null)
                {
                    var score = Score(button);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = button;
                    }
                }

                var inner = BestButtonIn(child, exclude, depth + 1, maxDepth, out var innerScore);
                if (inner != null && innerScore > bestScore)
                {
                    bestScore = innerScore;
                    best = inner;
                }
            }
            return best;
        }

        private static int Score(Button button)
        {
            var classes = Classes(button);
            var score = 0;

            // Segmented tab first, then the Quick Pick combo; anything else (table cells, icons)
            // stays below them so it can only win when the screen has neither. Substring on
            // purpose: FM27's token is "buttons-tactics-segmented-button-row-active-small-…".
            if (classes.IndexOf("segmented-button", StringComparison.Ordinal) >= 0) score += 5;
            else if (classes.IndexOf("combo-button", StringComparison.Ordinal) >= 0) score += 3;

            if (classes.IndexOf("-regular-", StringComparison.Ordinal) >= 0) score += 2;
            if (classes.IndexOf("-active-", StringComparison.Ordinal) >= 0) score -= 2;
            if (TextOf(button).Length > 0) score += 1;

            return score;
        }

        /// <summary>True for the buttons this plugin adds itself.</summary>
        private static bool IsOurs(VisualElement element)
        {
            try { return (element.name ?? "").StartsWith("fm27ets-", StringComparison.Ordinal); }
            catch { return false; }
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
            return string.Join(" ", ClassList(element));
        }

        /// <summary>Copy of the element's USS classes, empty when the element is gone.</summary>
        public static List<string> ClassList(VisualElement element)
        {
            var parts = new List<string>();
            try
            {
                var classes = element.GetClassesForIteration();
                var count = classes?.Count ?? 0;
                for (var i = 0; i < count; i++)
                {
                    var cls = classes![i];
                    if (!string.IsNullOrEmpty(cls)) parts.Add(cls);
                }
            }
            catch { }
            return parts;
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
